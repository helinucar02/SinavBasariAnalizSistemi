using Microsoft.EntityFrameworkCore;
using SinavBasariAnalizSistemi.Data;
using SinavBasariAnalizSistemi.Models;

namespace SinavBasariAnalizSistemi.Services
{
    public sealed class OgrenciSoruDetayDto
    {
        public int SoruNo { get; set; }
        public string SoruMetni { get; set; } = string.Empty;
        public string VerilenCevap { get; set; } = "-";
        public string DogruCevap { get; set; } = "-";
        public bool DogruMu { get; set; }
        public decimal AlinanPuan { get; set; }
        public decimal MaksPuan { get; set; }
        public string OcKodlari { get; set; } = "-";
    }

    public sealed class OgrenciOcBasariDto
    {
        public string Kod { get; set; } = string.Empty;
        public string Aciklama { get; set; } = string.Empty;
        public double BasariOrani { get; set; }
        public double Esik { get; set; }
        public bool GectiMi { get; set; }
    }

    public sealed class OgrenciKarneDto
    {
        public string OgrenciNo { get; set; } = string.Empty;
        public string AdSoyad { get; set; } = string.Empty;
        public string Kitapcik { get; set; } = "A";
        public decimal HamPuan { get; set; }
        public decimal BonusPuan { get; set; }
        public decimal NihaiPuan { get; set; }
        public int DogruSayisi { get; set; }
        public int YanlisSayisi { get; set; }
        public int BosSayisi { get; set; }
        public List<OgrenciOcBasariDto> OcBasarilari { get; set; } = new();
        public List<OgrenciSoruDetayDto> SoruDetaylari { get; set; } = new();
    }

    public class OgrenciKarneServisi
    {
        private readonly AppDbContext _context;

        public OgrenciKarneServisi(AppDbContext context)
        {
            _context = context;
        }

        public async Task<OgrenciKarneDto?> KarneGetirAsync(int ogrenciSinavId, CancellationToken ct = default)
        {
            var os = await _context.OgrenciSinavlar
                .Include(x => x.Ogrenci)
                .Include(x => x.Sinav)
                .FirstOrDefaultAsync(x => x.Id == ogrenciSinavId, ct);

            if (os == null || os.Sinav == null) return null;

            var sorular = await _context.Sorular
                .Include(s => s.CevapAnahtarlari)
                .Where(s => s.SinavId == os.SinavId)
                .OrderBy(s => s.SoruNo)
                .ToListAsync(ct);

            var soruIds = sorular.Select(s => s.Id).ToList();

            var cevaplar = await _context.OgrenciCevaplar
                .Where(c => c.OgrenciSinavId == os.Id)
                .ToDictionaryAsync(c => c.SoruId, ct);

            var ciktilar = await _context.OgrenmeCiktilari
                .Where(o => o.DersId == os.Sinav.DersId && o.AktifMi)
                .ToListAsync(ct);

            var ciktiSozlugu = ciktilar.ToDictionary(o => o.Id);

            var eslesmeler = await _context.SoruOgrenmeCiktilari
                .Where(e => soruIds.Contains(e.SoruId))
                .ToListAsync(ct);

            string kitapcik = string.IsNullOrWhiteSpace(os.Kitapcik) ? "A" : os.Kitapcik.Trim().ToUpperInvariant();
            var soruDetaylari = new List<OgrenciSoruDetayDto>();
            var soruYuzdeleri = new Dictionary<int, double>();
            int dogru = 0, yanlis = 0, bos = 0;

            foreach (var s in sorular)
            {
                cevaplar.TryGetValue(s.Id, out var cvp);
                bool acikUclu = s.SoruTipi == SinavSekli.AcikUclu;

                string dogruCevap = acikUclu
                    ? $"{s.Puan:0.##} Tam Puan"
                    : (s.CevapAnahtarlari.FirstOrDefault(a => a.Kitapcik == kitapcik)?.DogruSiklar
                       ?? s.CevapAnahtarlari.FirstOrDefault(a => a.Kitapcik == "A")?.DogruSiklar
                       ?? "-");

                string verilenCevap = acikUclu
                    ? (cvp != null ? $"{cvp.AlinanPuan:0.##} p" : "0 p")
                    : (string.IsNullOrWhiteSpace(cvp?.VerilenSik) ? "Boş" : cvp.VerilenSik.Trim().ToUpperInvariant());

                bool soruDogruMu = cvp?.DogruMu == true;
                decimal alinan = cvp?.AlinanPuan ?? 0m;

                if (!acikUclu && verilenCevap == "Boş") bos++;
                else if (soruDogruMu) dogru++;
                else yanlis++;

                double yuzde = s.Puan > 0 ? Math.Clamp((double)(alinan / s.Puan) * 100.0, 0.0, 100.0) : (soruDogruMu ? 100.0 : 0.0);
                soruYuzdeleri[s.Id] = yuzde;

                var ocEtiketleri = eslesmeler
                    .Where(e => e.SoruId == s.Id && ciktiSozlugu.ContainsKey(e.OgrenmeCiktisiId))
                    .Select(e => ciktiSozlugu[e.OgrenmeCiktisiId].Kod)
                    .ToList();

                soruDetaylari.Add(new OgrenciSoruDetayDto
                {
                    SoruNo = s.SoruNo,
                    SoruMetni = string.IsNullOrWhiteSpace(s.Metin) ? $"Soru {s.SoruNo}" : s.Metin,
                    VerilenCevap = verilenCevap,
                    DogruCevap = dogruCevap,
                    DogruMu = soruDogruMu,
                    AlinanPuan = alinan,
                    MaksPuan = s.Puan,
                    OcKodlari = ocEtiketleri.Count > 0 ? string.Join(", ", ocEtiketleri) : "-"
                });
            }

            var ocBasarilari = new List<OgrenciOcBasariDto>();
            foreach (var oc in ciktilar.OrderBy(o => o.Kod))
            {
                var iliskili = eslesmeler.Where(e => e.OgrenmeCiktisiId == oc.Id && soruYuzdeleri.ContainsKey(e.SoruId)).ToList();
                if (iliskili.Count == 0) continue;

                double agirlikliToplam = 0, toplamAgirlik = 0;
                foreach (var e in iliskili)
                {
                    double w = e.KatkiAgirligi > 0 ? (double)e.KatkiAgirligi : 100.0;
                    agirlikliToplam += soruYuzdeleri[e.SoruId] * w;
                    toplamAgirlik += w;
                }

                double oran = toplamAgirlik > 0 ? Math.Round(agirlikliToplam / toplamAgirlik, 1) : 0.0;
                double esik = oc.BasariEsigi > 0 ? (double)oc.BasariEsigi : 50.0;

                ocBasarilari.Add(new OgrenciOcBasariDto
                {
                    Kod = oc.Kod,
                    Aciklama = oc.Aciklama,
                    BasariOrani = oran,
                    Esik = esik,
                    GectiMi = oran >= esik
                });
            }

            return new OgrenciKarneDto
            {
                OgrenciNo = os.Ogrenci?.OgrenciNo ?? "-",
                AdSoyad = os.Ogrenci?.AdSoyad ?? "-",
                Kitapcik = kitapcik,
                HamPuan = os.HamPuan,
                BonusPuan = os.BonusPuan,
                NihaiPuan = os.NihaiPuan,
                DogruSayisi = dogru,
                YanlisSayisi = yanlis,
                BosSayisi = bos,
                OcBasarilari = ocBasarilari,
                SoruDetaylari = soruDetaylari
            };
        }
    }
}