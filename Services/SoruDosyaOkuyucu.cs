using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace SinavBasariAnalizSistemi.Services
{
    public sealed record SoruGorseli(byte[] Bytes, string MimeType);

    public sealed record AyrismisSoru(
        int SoruNo,
        string SoruMetni,
        Dictionary<string, string> Secenekler,
        List<SoruGorseli> Gorseller
    );

    public static class SoruDosyaOkuyucu
    {
        private static readonly XNamespace W = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
        private static readonly XNamespace A = "http://schemas.openxmlformats.org/drawingml/2006/main";
        private static readonly XNamespace R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

        public static Dictionary<int, (string SoruMetni, Dictionary<string, string> Secenekler)> DocxSorulariniAyristir(string docxYolu)
        {
            var detayli = DocxDetayliAyristir(docxYolu);
            return detayli.ToDictionary(
                kvp => kvp.Key,
                kvp => (kvp.Value.SoruMetni, kvp.Value.Secenekler)
            );
        }

        public static Dictionary<int, AyrismisSoru> DocxDetayliAyristir(string docxYolu)
        {
            var sonuc = new Dictionary<int, AyrismisSoru>();
            if (!File.Exists(docxYolu)) return sonuc;

            using var archive = ZipFile.OpenRead(docxYolu);
            var docEntry = archive.GetEntry("word/document.xml");
            if (docEntry == null) return sonuc;

            var relMap = RelsHaritasiOku(archive);

            using var stream = docEntry.Open();
            var xdoc = XDocument.Load(stream);
            var body = xdoc.Root?.Element(W + "body");
            if (body == null) return sonuc;

            int? aktifSoruNo = null;
            var aktifMetinParcalari = new List<string>();
            var aktifSecenekler = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var aktifGorseller = new List<SoruGorseli>();

            void MevcutSoruyuKaydet()
            {
                if (aktifSoruNo.HasValue)
                {
                    string birlesikMetin = Regex.Replace(
                        string.Join("\n", aktifMetinParcalari).Trim(),
                        @"[ \t]+", " "
                    );

                    sonuc[aktifSoruNo.Value] = new AyrismisSoru(
                        aktifSoruNo.Value,
                        birlesikMetin,
                        new Dictionary<string, string>(aktifSecenekler, StringComparer.OrdinalIgnoreCase),
                        new List<SoruGorseli>(aktifGorseller)
                    );
                }
            }

            foreach (var elem in body.Elements())
            {
                if (elem.Name == W + "p")
                {
                    string satir = Regex.Replace(
                        string.Concat(elem.Descendants(W + "t").Select(t => t.Value)).Trim(),
                        @"\s+", " "
                    );

                    if (!string.IsNullOrWhiteSpace(satir))
                    {
                        var soruBaslangic = Regex.Match(satir, @"^(?:Soru\s+)?(\d{1,3})\.\s+(.+)$", RegexOptions.IgnoreCase);
                        if (soruBaslangic.Success)
                        {
                            MevcutSoruyuKaydet();
                            aktifSoruNo = int.Parse(soruBaslangic.Groups[1].Value, CultureInfo.InvariantCulture);
                            aktifMetinParcalari = new List<string> { soruBaslangic.Groups[2].Value.Trim() };
                            aktifSecenekler = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                            aktifGorseller = new List<SoruGorseli>();
                        }
                        else if (aktifSoruNo.HasValue)
                        {
                            var sikMatches = Regex.Matches(satir, @"([A-Ea-e])\)\s*(.+?)(?=(?:\s+[A-Ea-e]\)\s*)|$)");
                            if (sikMatches.Count > 0)
                            {
                                foreach (Match m in sikMatches)
                                {
                                    string sikHarf = m.Groups[1].Value.ToUpperInvariant();
                                    string sikMetin = Regex.Replace(m.Groups[2].Value.Trim(), @"\s+", " ");
                                    aktifSecenekler[sikHarf] = sikMetin;
                                }
                            }
                            else if (aktifSecenekler.Count == 0)
                            {
                                aktifMetinParcalari.Add(satir);
                            }
                        }
                    }

                    if (aktifSoruNo.HasValue)
                    {
                        GorselleriTopla(elem, archive, relMap, aktifGorseller);
                    }
                }
                else if (elem.Name == W + "tbl" && aktifSoruNo.HasValue)
                {
                    string tabloMetni = TabloMetnineCevir(elem);
                    if (!string.IsNullOrWhiteSpace(tabloMetni) && aktifSecenekler.Count == 0)
                    {
                        aktifMetinParcalari.Add(tabloMetni);
                    }

                    GorselleriTopla(elem, archive, relMap, aktifGorseller);
                }
            }

            MevcutSoruyuKaydet();
            return sonuc;
        }

        private static string TabloMetnineCevir(XElement tbl)
        {
            var sb = new StringBuilder();
            sb.AppendLine("[Tablo]");
            foreach (var tr in tbl.Elements(W + "tr"))
            {
                var hucreler = tr.Elements(W + "tc")
                    .Select(tc => Regex.Replace(
                        string.Join(" ", tc.Descendants(W + "t").Select(t => t.Value)).Trim(),
                        @"\s+", " "
                    ))
                    .ToList();

                if (hucreler.Any(h => !string.IsNullOrWhiteSpace(h)))
                    sb.AppendLine(string.Join(" | ", hucreler));
            }
            return sb.ToString().Trim();
        }

        private static Dictionary<string, string> RelsHaritasiOku(ZipArchive archive)
        {
            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var relsEntry = archive.GetEntry("word/_rels/document.xml.rels");
            if (relsEntry == null) return map;

            using var s = relsEntry.Open();
            var relDoc = XDocument.Load(s);
            foreach (var rel in relDoc.Descendants().Where(x => x.Name.LocalName == "Relationship"))
            {
                string? id = rel.Attribute("Id")?.Value;
                string? target = rel.Attribute("Target")?.Value;
                if (!string.IsNullOrWhiteSpace(id) && !string.IsNullOrWhiteSpace(target))
                {
                    string cleanTarget = target.TrimStart('/');
                    string normalized = cleanTarget.StartsWith("word/", StringComparison.OrdinalIgnoreCase)
                        ? cleanTarget
                        : "word/" + cleanTarget;
                    map[id] = normalized;
                }
            }
            return map;
        }

        private static void GorselleriTopla(
            XElement container,
            ZipArchive archive,
            Dictionary<string, string> relMap,
            List<SoruGorseli> hedef)
        {
            foreach (var blip in container.Descendants(A + "blip"))
            {
                string? embedId = blip.Attribute(R + "embed")?.Value;
                if (string.IsNullOrWhiteSpace(embedId) || !relMap.TryGetValue(embedId, out var mediaPath))
                    continue;

                var entry = archive.GetEntry(mediaPath);
                if (entry == null) continue;

                using var ms = new MemoryStream();
                using var es = entry.Open();
                es.CopyTo(ms);

                string ext = Path.GetExtension(mediaPath).ToLowerInvariant();
                string mime = ext switch
                {
                    ".png" => "image/png",
                    ".jpg" or ".jpeg" => "image/jpeg",
                    ".webp" => "image/webp",
                    _ => "image/png"
                };

                hedef.Add(new SoruGorseli(ms.ToArray(), mime));
            }
        }
    }
}