using Microsoft.EntityFrameworkCore;
using SinavBasariAnalizSistemi.Data;
using SinavBasariAnalizSistemi.Models;

namespace SinavBasariAnalizSistemi.Services
{
    public sealed class DonemSonuOgrenciSinavOzetDto
    {
        public int OgrenciSinavId { get; set; }
        public string SinavAdi { get; set; } = string.Empty;
        public decimal NihaiPuan { get; set; }
        public int DogruSayisi { get; set; }
        public int ToplamSoru { get; set; }
    }

    public sealed class DonemSonuOgrenciOcDto
    {
        public string Kod { get; set; } = string.Empty;
        public string Aciklama { get; set; } = string.Empty;
        public double BasariOrani { get; set; }
        public double Esik { get; set; }
        public bool GectiMi { get; set; }
    }

    public sealed class DonemSonuOgrenciKarneDto
    {
        public string OgrenciNo { get; set; } = string.Empty;
        public string AdSoyad { get; set; } = string.Empty;
        public List<DonemSonuOgrenciSinavOzetDto> Sinavlar { get; set; } = new();
        public List<DonemSonuOgrenciOcDto> OcBasarilari { get; set; } = new();
    }

    public class DonemSonuKarneServisi
    {
        private readonly AppDbContext _context;
        private readonly OgrenciKarneServisi _ogrenciKarneServisi;

        public DonemSonuKarneServisi(AppDbContext context, OgrenciKarneServisi ogrenciKarneServisi)
        {
            _context = context;
            _ogrenciKarneServisi = ogrenciKarneServisi;
        }

        public async Task<DonemSonuOgrenciKarneDto?> OgrenciDonemKarnesiGetirAsync(
    int dersId,
    string ogrenciNo,
    CancellationToken ct = default)
        {
            var ogrenciSinavlar = await _context.OgrenciSinavlar
                .Include(os => os.Ogrenci)
                .Include(os => os.Sinav)
                .Where(os => os.Sinav.DersId == dersId && os.Ogrenci.OgrenciNo == ogrenciNo)
                .OrderBy(os => os.Sinav.Tur)
                .ToListAsync(ct);

            if (ogrenciSinavlar.Count == 0) return null;

            var ogrenci = ogrenciSinavlar.First().Ogrenci!;

            var sinavOzetleri = new List<DonemSonuOgrenciSinavOzetDto>();
            var ocPuanHavuzu = new Dictionary<string, (string Aciklama, double Esik, List<double> Oranlar)>();

            foreach (var os in ogrenciSinavlar)
            {
                var karne = await _ogrenciKarneServisi.KarneGetirAsync(os.Id, ct);
                if (karne == null) continue;

                sinavOzetleri.Add(new DonemSonuOgrenciSinavOzetDto
                {
                    OgrenciSinavId = os.Id,
                    SinavAdi = !string.IsNullOrWhiteSpace(os.Sinav?.Baslik) ? os.Sinav.Baslik : os.Sinav?.Tur.ToString() ?? "Sınav",
                    NihaiPuan = karne.NihaiPuan,
                    DogruSayisi = karne.DogruSayisi,
                    ToplamSoru = karne.SoruDetaylari.Count
                });

                foreach (var oc in karne.OcBasarilari)
                {
                    if (!ocPuanHavuzu.ContainsKey(oc.Kod))
                        ocPuanHavuzu[oc.Kod] = (oc.Aciklama, oc.Esik, new List<double>());

                    ocPuanHavuzu[oc.Kod].Oranlar.Add(oc.BasariOrani);
                }
            }

            var ocBasarilari = ocPuanHavuzu
                .OrderBy(kv => kv.Key)
                .Select(kv =>
                {
                    double ort = kv.Value.Oranlar.Count > 0 ? Math.Round(kv.Value.Oranlar.Average(), 1) : 0;
                    return new DonemSonuOgrenciOcDto
                    {
                        Kod = kv.Key,
                        Aciklama = kv.Value.Aciklama,
                        BasariOrani = ort,
                        Esik = kv.Value.Esik,
                        GectiMi = ort >= kv.Value.Esik
                    };
                })
                .ToList();

            return new DonemSonuOgrenciKarneDto
            {
                OgrenciNo = ogrenci.OgrenciNo,
                AdSoyad = ogrenci.AdSoyad,
                Sinavlar = sinavOzetleri,
                OcBasarilari = ocBasarilari
            };
        }
    }
}