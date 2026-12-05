using System.Globalization;
using System.IO.Compression;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace SinavBasariAnalizSistemi.Services
{
    public static class SoruDosyaOkuyucu
    {
        public static Dictionary<int, (string SoruMetni, Dictionary<string, string> Secenekler)> DocxSorulariniAyristir(string docxYolu)
        {
            var sonuc = new Dictionary<int, (string SoruMetni, Dictionary<string, string> Secenekler)>();
            if (!File.Exists(docxYolu)) return sonuc;

            using var archive = ZipFile.OpenRead(docxYolu);
            var docEntry = archive.GetEntry("word/document.xml");
            if (docEntry == null) return sonuc;

            using var stream = docEntry.Open();
            var xdoc = XDocument.Load(stream);
            XNamespace w = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";

            var satirlar = xdoc.Descendants(w + "p")
                .Select(p => string.Concat(p.Descendants(w + "t").Select(t => t.Value)).Trim())
                .Where(s => !string.IsNullOrWhiteSpace(s))
                .ToList();

            int? aktifSoruNo = null;
            var aktifMetinParcalari = new List<string>();
            var aktifSecenekler = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            void MevcutSoruyuKaydet()
            {
                if (aktifSoruNo.HasValue)
                {
                    string birlesikMetin = Regex.Replace(string.Join(" ", aktifMetinParcalari).Trim(), @"\s+", " ");
                    sonuc[aktifSoruNo.Value] = (
                        birlesikMetin,
                        new Dictionary<string, string>(aktifSecenekler, StringComparer.OrdinalIgnoreCase)
                    );
                }
            }

            foreach (var satir in satirlar)
            {
                var soruBaslangic = Regex.Match(satir, @"^(\d{1,3})\.\s+(.+)$");
                if (soruBaslangic.Success)
                {
                    MevcutSoruyuKaydet();
                    aktifSoruNo = int.Parse(soruBaslangic.Groups[1].Value, CultureInfo.InvariantCulture);
                    aktifMetinParcalari = new List<string> { soruBaslangic.Groups[2].Value.Trim() };
                    aktifSecenekler = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    continue;
                }

                if (!aktifSoruNo.HasValue) continue;

                // Satır içinde A) ... B) ... gibi şıklar varsa yakala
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

            MevcutSoruyuKaydet();
            return sonuc;
        }
    }
}