using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using SinavBasariAnalizSistemi.Data;
using SinavBasariAnalizSistemi.Models;

namespace SinavBasariAnalizSistemi.Services
{
    public sealed class CiktiOzetSatiri
    {
        public OgrenmeCiktisi Cikti { get; set; } = null!;
        public int SoruSayisi { get; set; }
        public decimal ToplamPuan { get; set; }
        public int IliskiliOgrenciSayisi { get; set; }
        public double BasariOrani { get; set; }
        public bool EsigiGectiMi { get; set; }
    }

    public sealed class SoruAnalizSatiri
    {
        public Soru Soru { get; set; } = null!;
        public SoruOgrenmeCiktisi? Eslesme { get; set; }
        public OgrenmeCiktisi? OgrenmeCiktisi { get; set; }
        public int DogruSayisi { get; set; }
        public int YanlisSayisi { get; set; }
        public int BosSayisi { get; set; }
        public int ToplamOgrenci { get; set; }
        public double BasariOrani { get; set; }
        public double MaddeGucluk { get; set; }
        public double AyirtEdicilik { get; set; }
        public Dictionary<string, int> SikDagilimi { get; set; } = new();
    }

    public sealed class OrnekKagitSatiri
    {
        public string Kategori { get; set; } = string.Empty;
        public string OgrenciNo { get; set; } = string.Empty;
        public string AdSoyad { get; set; } = string.Empty;
        public decimal NihaiPuan { get; set; }
        public string HarfNotu { get; set; } = string.Empty;
        public int DogruSayisi { get; set; }
        public int ToplamSoru { get; set; }
    }

    public sealed class SinavAnalizRaporVerisi
    {
        public Ders Ders { get; set; } = null!;
        public Sinav Sinav { get; set; } = null!;
        public string BolumAdi { get; set; } = string.Empty;
        public string SorumluOgretimElemani { get; set; } = string.Empty;
        public DateTime RaporTarihi { get; set; } = DateTime.Now;

        public double BasariEsigi { get; set; } = 50.0;
        public int KayitliOgrenciSayisi { get; set; }
        public double KatilimOrani { get; set; }
        public double SinifOrtalamasi { get; set; }
        public double Medyan { get; set; }
        public double StandartSapma { get; set; }
        public decimal EnDusukPuan { get; set; }
        public decimal EnYuksekPuan { get; set; }
        public double GecmeOrani { get; set; }
        public Dictionary<string, int> HarfNotuDagilimi { get; set; } = new();

        public int AiOnayliSayisi { get; set; }
        public int ElleEslesenSayisi { get; set; }
        public int EslesmeyenSoruSayisi { get; set; }

        public List<CiktiOzetSatiri> CiktiOzetleri { get; set; } = new();
        public List<SoruAnalizSatiri> SoruAnalizleri { get; set; } = new();
        public List<OgrenciSinav> OgrenciSinavlar { get; set; } = new();
        public Dictionary<int, int> OgrenciDogruSayilari { get; set; } = new();
        public Dictionary<int, string> OgrenciHarfNotlari { get; set; } = new();
        public List<OrnekKagitSatiri> OrnekKagitlar { get; set; } = new();
    }

    public class SinavAnalizRaporServisi
    {
        private readonly AppDbContext _context;

        public SinavAnalizRaporServisi(AppDbContext context)
        {
            _context = context;
        }

        public async Task<SinavAnalizRaporVerisi?> RaporVerisiHazirlaAsync(
            int dersId,
            int? sinavId = null,
            CancellationToken cancellationToken = default)
        {
            var ders = await _context.Dersler
                .Include(d => d.Bolum)
                .FirstOrDefaultAsync(d => d.Id == dersId, cancellationToken);

            if (ders == null) return null;

            var sinav = sinavId.HasValue
                ? await _context.Sinavlar.FirstOrDefaultAsync(
                    s => s.Id == sinavId.Value && s.DersId == dersId, cancellationToken)
                : await _context.Sinavlar
                    .Where(s => s.DersId == dersId)
                    .OrderByDescending(s => s.Id)
                    .FirstOrDefaultAsync(cancellationToken);

            if (sinav == null) return null;

            // Dekanlık panelinden tanımlanan aktif notlandırma kuralı ve harf notu aralıkları
            var aktifKural = await _context.NotlandirmaKurallari
                .Include(k => k.Araliklari)
                .Where(k => k.AktifMi)
                .OrderByDescending(k => k.Versiyon)
                .ThenByDescending(k => k.Id)
                .FirstOrDefaultAsync(cancellationToken);

            var araliklar = aktifKural?.Araliklari
                .OrderByDescending(a => a.AltSinir)
                .ToList() ?? new List<HarfNotuAraligi>();

            var sorumlu = await _context.DersEgitmenler
                .Include(de => de.Kullanici)
                .Where(de => de.DersId == dersId && !de.YardimciMi)
                .Select(de => de.Kullanici != null ? de.Kullanici.AdSoyad : "")
                .FirstOrDefaultAsync(cancellationToken) ?? "-";

            int kayitliOgrenciSayisi = await _context.DersOgrenciler
                .CountAsync(doKayit => doKayit.DersId == dersId, cancellationToken);

            var ogrenmeCiktilari = (await _context.OgrenmeCiktilari
                .Where(oc => oc.DersId == dersId && oc.AktifMi)
                .ToListAsync(cancellationToken))
                .OrderBy(oc =>
                {
                    var rakamlar = new string(oc.Kod.Where(char.IsDigit).ToArray());
                    return int.TryParse(rakamlar, out int siraNo) ? siraNo : int.MaxValue;
                })
                .ThenBy(oc => oc.Kod)
                .ToList();

            var sorular = await _context.Sorular
                .Where(s => s.SinavId == sinav.Id)
                .OrderBy(s => s.SoruNo)
                .ToListAsync(cancellationToken);

            var soruIdleri = sorular.Select(s => s.Id).ToList();

            var eslesmeler = await _context.SoruOgrenmeCiktilari
                .Where(soc => soruIdleri.Contains(soc.SoruId))
                .ToListAsync(cancellationToken);

            var ogrenciSinavlar = await _context.OgrenciSinavlar
                .Include(os => os.Ogrenci)
                .Where(os => os.SinavId == sinav.Id)
                .OrderByDescending(os => os.NihaiPuan)
                .ToListAsync(cancellationToken);

            var ogrenciSinavIdleri = ogrenciSinavlar.Select(os => os.Id).ToList();

            var cevaplar = await _context.OgrenciCevaplar
                .Where(c => ogrenciSinavIdleri.Contains(c.OgrenciSinavId))
                .ToListAsync(cancellationToken);

            var cevapSozlugu = cevaplar
                .GroupBy(c => (c.OgrenciSinavId, c.SoruId))
                .ToDictionary(g => g.Key, g => g.First());

            int toplamOgrenci = ogrenciSinavlar.Count;

            int grupBoyutu = Math.Max(1, (int)Math.Round(toplamOgrenci * 0.27));
            var ustGrupIds = ogrenciSinavlar.Take(grupBoyutu).Select(x => x.Id).ToHashSet();
            var altGrupIds = ogrenciSinavlar.TakeLast(grupBoyutu).Select(x => x.Id).ToHashSet();

            var soruBasariListesi = sorular.Select(s =>
            {
                int dogruSayisi = 0;
                int bosSayisi = 0;
                int ustDogru = 0;
                int altDogru = 0;

                var sikSayilari = new Dictionary<string, int>
                {
                    ["A"] = 0,
                    ["B"] = 0,
                    ["C"] = 0,
                    ["D"] = 0,
                    ["E"] = 0
                };

                foreach (var os in ogrenciSinavlar)
                {
                    if (cevapSozlugu.TryGetValue((os.Id, s.Id), out var cvp))
                    {
                        string isaret = (cvp.VerilenSik ?? string.Empty).Trim().ToUpperInvariant();
                        if (string.IsNullOrEmpty(isaret) || isaret == "-" || isaret == " ")
                        {
                            bosSayisi++;
                        }
                        else if (sikSayilari.ContainsKey(isaret))
                        {
                            sikSayilari[isaret]++;
                        }

                        if (cvp.DogruMu == true)
                        {
                            dogruSayisi++;
                            if (ustGrupIds.Contains(os.Id)) ustDogru++;
                            if (altGrupIds.Contains(os.Id)) altDogru++;
                        }
                    }
                    else
                    {
                        bosSayisi++;
                    }
                }

                int yanlisSayisi = Math.Max(0, toplamOgrenci - dogruSayisi - bosSayisi);

                double basariOrani = toplamOgrenci > 0
                    ? Math.Round((double)dogruSayisi / toplamOgrenci * 100.0, 1)
                    : 0.0;

                double maddeGucluk = toplamOgrenci > 0
                    ? Math.Round((double)dogruSayisi / toplamOgrenci, 2)
                    : 0.0;

                double ayirtEdicilik = (toplamOgrenci >= 2 && grupBoyutu > 0)
                    ? Math.Round((double)(ustDogru - altDogru) / grupBoyutu, 2)
                    : 0.0;

                var soruEslesme = eslesmeler
                    .Where(e => e.SoruId == s.Id)
                    .OrderByDescending(e => e.BirincilMi)
                    .FirstOrDefault();

                var ilgiliOc = soruEslesme != null
                    ? ogrenmeCiktilari.FirstOrDefault(o => o.Id == soruEslesme.OgrenmeCiktisiId)
                    : null;

                return new SoruAnalizSatiri
                {
                    Soru = s,
                    Eslesme = soruEslesme,
                    OgrenmeCiktisi = ilgiliOc,
                    DogruSayisi = dogruSayisi,
                    YanlisSayisi = yanlisSayisi,
                    BosSayisi = bosSayisi,
                    ToplamOgrenci = toplamOgrenci,
                    BasariOrani = basariOrani,
                    MaddeGucluk = maddeGucluk,
                    AyirtEdicilik = ayirtEdicilik,
                    SikDagilimi = sikSayilari
                };
            }).ToList();

            double basariEsigi = 50.0;

            var ciktiOzetleri = ogrenmeCiktilari.Select(oc =>
            {
                var bagliSorular = soruBasariListesi
                    .Where(x => x.OgrenmeCiktisi != null && x.OgrenmeCiktisi.Id == oc.Id)
                    .ToList();

                double ortBasari = bagliSorular.Count > 0
                    ? Math.Round(bagliSorular.Average(x => x.BasariOrani), 1)
                    : 0.0;

                decimal toplamOcPuan = bagliSorular.Sum(x => x.Soru.Puan);
                double esik = oc.BasariEsigi > 0 ? (double)oc.BasariEsigi : basariEsigi;

                return new CiktiOzetSatiri
                {
                    Cikti = oc,
                    SoruSayisi = bagliSorular.Count,
                    ToplamPuan = toplamOcPuan,
                    IliskiliOgrenciSayisi = bagliSorular.Count > 0 ? toplamOgrenci : 0,
                    BasariOrani = ortBasari,
                    EsigiGectiMi = bagliSorular.Count > 0 && ortBasari >= esik
                };
            }).ToList();

            var puanlar = ogrenciSinavlar.Select(o => (double)o.NihaiPuan).OrderBy(x => x).ToList();
            double sinifOrtalamasi = puanlar.Count > 0 ? Math.Round(puanlar.Average(), 2) : 0.0;
            double medyan = 0.0;
            if (puanlar.Count > 0)
            {
                int orta = puanlar.Count / 2;
                medyan = puanlar.Count % 2 == 0
                    ? Math.Round((puanlar[orta - 1] + puanlar[orta]) / 2.0, 2)
                    : Math.Round(puanlar[orta], 2);
            }

            double standartSapma = 0.0;
            if (puanlar.Count > 1)
            {
                double varyans = puanlar.Sum(p => Math.Pow(p - sinifOrtalamasi, 2)) / (puanlar.Count - 1);
                standartSapma = Math.Round(Math.Sqrt(varyans), 2);
            }

            decimal enDusukPuan = ogrenciSinavlar.Count > 0 ? ogrenciSinavlar.Min(o => o.NihaiPuan) : 0m;
            decimal enYuksekPuan = ogrenciSinavlar.Count > 0 ? ogrenciSinavlar.Max(o => o.NihaiPuan) : 0m;
            int gecenSayisi = ogrenciSinavlar.Count(o => o.NihaiPuan >= 50m);
            double gecmeOrani = toplamOgrenci > 0 ? Math.Round((double)gecenSayisi / toplamOgrenci * 100.0, 1) : 0.0;

            int referansKayitli = kayitliOgrenciSayisi > 0 ? kayitliOgrenciSayisi : toplamOgrenci;
            double katilimOrani = referansKayitli > 0 ? Math.Round((double)toplamOgrenci / referansKayitli * 100.0, 1) : 0.0;

            var harfSirasi = araliklar.Any()
                ? araliklar.Select(a => a.HarfNotu.Trim().ToUpperInvariant()).Distinct().ToArray()
                : new[] { "AA", "BA", "BB", "CB", "CC", "DC", "FF" };

            var harfDagilimi = harfSirasi.ToDictionary(h => h, _ => 0);
            var ogrenciDogruSayilari = new Dictionary<int, int>();
            var ogrenciHarfNotlari = new Dictionary<int, string>();

            foreach (var os in ogrenciSinavlar)
            {
                int dSayi = sorular.Count(s =>
                    cevapSozlugu.TryGetValue((os.Id, s.Id), out var c) && c.DogruMu == true);
                ogrenciDogruSayilari[os.Id] = dSayi;

                string harf = HarfNotuHesapla(os.NihaiPuan, araliklar);
                ogrenciHarfNotlari[os.Id] = harf;
                if (harfDagilimi.ContainsKey(harf)) harfDagilimi[harf]++;
                else harfDagilimi[harf] = 1;
            }

            var ornekKagitlar = new List<OrnekKagitSatiri>();
            if (ogrenciSinavlar.Count > 0)
            {
                var adaylar = new List<(string Etiket, OgrenciSinav Kayit)>
                {
                    ("Yüksek Başarı Örneği", ogrenciSinavlar.First()),
                    ("Orta Başarı Örneği", ogrenciSinavlar[ogrenciSinavlar.Count / 2]),
                    ("Düşük Başarı Örneği", ogrenciSinavlar.Last())
                };

                foreach (var (etiket, kayit) in adaylar)
                {
                    ornekKagitlar.Add(new OrnekKagitSatiri
                    {
                        Kategori = etiket,
                        OgrenciNo = kayit.Ogrenci?.OgrenciNo ?? "-",
                        AdSoyad = kayit.Ogrenci?.AdSoyad ?? "-",
                        NihaiPuan = kayit.NihaiPuan,
                        HarfNotu = ogrenciHarfNotlari.GetValueOrDefault(kayit.Id, "-"),
                        DogruSayisi = ogrenciDogruSayilari.GetValueOrDefault(kayit.Id, 0),
                        ToplamSoru = sorular.Count
                    });
                }
            }

            return new SinavAnalizRaporVerisi
            {
                Ders = ders,
                Sinav = sinav,
                BolumAdi = ders.Bolum?.Ad ?? "Bilgisayar Mühendisliği",
                SorumluOgretimElemani = sorumlu,
                RaporTarihi = DateTime.Now,
                BasariEsigi = basariEsigi,
                KayitliOgrenciSayisi = referansKayitli,
                KatilimOrani = katilimOrani,
                SinifOrtalamasi = sinifOrtalamasi,
                Medyan = medyan,
                StandartSapma = standartSapma,
                EnDusukPuan = enDusukPuan,
                EnYuksekPuan = enYuksekPuan,
                GecmeOrani = gecmeOrani,
                HarfNotuDagilimi = harfDagilimi,
                AiOnayliSayisi = eslesmeler.Count(e => e.EslesmeKaynagi == EslesmeKaynagi.YapayZeka && e.Onaylandi),
                ElleEslesenSayisi = eslesmeler.Count(e => e.EslesmeKaynagi == EslesmeKaynagi.Elle),
                EslesmeyenSoruSayisi = sorular.Count(s => eslesmeler.All(e => e.SoruId != s.Id)),
                CiktiOzetleri = ciktiOzetleri,
                SoruAnalizleri = soruBasariListesi,
                OgrenciSinavlar = ogrenciSinavlar,
                OgrenciDogruSayilari = ogrenciDogruSayilari,
                OgrenciHarfNotlari = ogrenciHarfNotlari,
                OrnekKagitlar = ornekKagitlar
            };
        }

        private static string HarfNotuHesapla(decimal puan, List<HarfNotuAraligi> araliklar)
        {
            if (araliklar != null && araliklar.Any())
            {
                var eslesen = araliklar
                    .OrderByDescending(a => a.AltSinir)
                    .FirstOrDefault(a => puan >= a.AltSinir && puan <= a.UstSinir);

                if (eslesen != null)
                    return eslesen.HarfNotu.Trim().ToUpperInvariant();
            }

            // Selçuk Üniversitesi varsayılan mutlak değerlendirme skalası
            return puan switch
            {
                >= 88m => "AA",
                >= 80m => "BA",
                >= 73m => "BB",
                >= 66m => "CB",
                >= 60m => "CC",
                >= 50m => "DC",
                _ => "FF"
            };
        }

        public async Task<(byte[] Icerik, string DosyaAdi)?> ObsSinifListesiXlsxOlusturAsync(
            int dersId,
            int? sinavId = null,
            CancellationToken cancellationToken = default)
        {
            var rapor = await RaporVerisiHazirlaAsync(dersId, sinavId, cancellationToken);
            if (rapor == null) return null;

            using var workbook = new XLWorkbook();
            var ws = workbook.Worksheets.Add("SinifListesi");

            ws.Cell(1, 1).Value = "OgrenciNo";
            ws.Cell(1, 2).Value = "AdSoyad";
            ws.Cell(1, 3).Value = "HamPuan";
            ws.Cell(1, 4).Value = "BonusPuan";
            ws.Cell(1, 5).Value = "NihaiPuan";

            var headerRange = ws.Range(1, 1, 1, 5);
            headerRange.Style.Font.Bold = true;
            headerRange.Style.Fill.BackgroundColor = XLColor.FromHtml("#E9ECEF");
            headerRange.Style.Border.BottomBorder = XLBorderStyleValues.Thin;

            int row = 2;
            foreach (var os in rapor.OgrenciSinavlar.OrderBy(x => x.Ogrenci?.OgrenciNo))
            {
                ws.Cell(row, 1).Value = os.Ogrenci?.OgrenciNo ?? string.Empty;
                ws.Cell(row, 2).Value = os.Ogrenci?.AdSoyad ?? string.Empty;
                ws.Cell(row, 3).Value = os.HamPuan;
                ws.Cell(row, 4).Value = os.BonusPuan;
                ws.Cell(row, 5).Value = os.NihaiPuan;

                ws.Cell(row, 3).Style.NumberFormat.Format = "0.00";
                ws.Cell(row, 4).Style.NumberFormat.Format = "0.00";
                ws.Cell(row, 5).Style.NumberFormat.Format = "0.00";

                row++;
            }

            ws.Columns().AdjustToContents();

            using var ms = new MemoryStream();
            workbook.SaveAs(ms);

            string dosyaAdi = $"{rapor.Ders.DersKodu}_OBS_Sinif_Listesi.xlsx";
            return (ms.ToArray(), dosyaAdi);
        }
    }
}