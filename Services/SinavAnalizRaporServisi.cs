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

    public sealed class SoruOcEtiketi
    {
        public string Kod { get; set; } = string.Empty;
        public decimal KatkiAgirligi { get; set; } = 100m;
        public bool BirincilMi { get; set; } = true;
    }

    public sealed class SoruAnalizSatiri
    {
        public Soru Soru { get; set; } = null!;
        public SoruOgrenmeCiktisi? Eslesme { get; set; }
        public OgrenmeCiktisi? OgrenmeCiktisi { get; set; }
        public List<SoruOcEtiketi> OcEtiketleri { get; set; } = new();
        public int DogruSayisi { get; set; }
        public int YanlisSayisi { get; set; }
        public int BosSayisi { get; set; }
        public int ToplamOgrenci { get; set; }
        public double BasariOrani { get; set; }
        public double MaddeGucluk { get; set; }
        public double AyirtEdicilik { get; set; }
        public Dictionary<string, int> SikDagilimi { get; set; } = new();

        public bool AcikUcluMu { get; set; }
        public decimal OrtalamaPuan { get; set; }
        public decimal EnDusukSoruPuani { get; set; }
        public decimal EnYuksekSoruPuani { get; set; }
        public int TamPuanAlanSayisi { get; set; }
        public int SifirAlanSayisi { get; set; }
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

    public sealed class IyilestirmeOnerisiSatiri
    {
        public string Oncelik { get; set; } = "Orta";
        public string Kategori { get; set; } = string.Empty;
        public string Baslik { get; set; } = string.Empty;
        public string KanitOzeti { get; set; } = string.Empty;
        public string AksiyonOnerisi { get; set; } = string.Empty;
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
        public string AnalizMotoruBilgisi { get; set; } = "Gemini AI";

        public List<CiktiOzetSatiri> CiktiOzetleri { get; set; } = new();
        public List<SoruAnalizSatiri> SoruAnalizleri { get; set; } = new();
        public List<IyilestirmeOnerisiSatiri> IyilestirmeOnerileri { get; set; } = new();
        public List<OgrenciSinav> OgrenciSinavlar { get; set; } = new();
        public List<Ogrenci> GirmeyenOgrenciler { get; set; } = new();
        public Dictionary<int, int> OgrenciDogruSayilari { get; set; } = new();
        public Dictionary<int, string> OgrenciHarfNotlari { get; set; } = new();
        public List<OrnekKagitSatiri> OrnekKagitlar { get; set; } = new();
    }

    public class SinavAnalizRaporServisi
    {
        private readonly AppDbContext _context;
        private readonly IYapayZekaEslesmeServisi _yapayZekaServisi;

        public SinavAnalizRaporServisi(AppDbContext context, IYapayZekaEslesmeServisi yapayZekaServisi)
        {
            _context = context;
            _yapayZekaServisi = yapayZekaServisi;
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

            var kayitliOgrenciler = await _context.DersOgrenciler
                .Include(doKayit => doKayit.Ogrenci)
                .Where(doKayit => doKayit.DersId == dersId)
                .Select(doKayit => doKayit.Ogrenci)
                .ToListAsync(cancellationToken);

            int kayitliOgrenciSayisi = kayitliOgrenciler.Count;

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

            var girenOgrenciIds = ogrenciSinavlar.Select(os => os.OgrenciId).ToHashSet();
            var girmeyenOgrenciler = kayitliOgrenciler
                .Where(o => o != null && !girenOgrenciIds.Contains(o.Id))
                .OrderBy(o => o.OgrenciNo)
                .ToList();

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

            var ciktiSozlugu = ogrenmeCiktilari.ToDictionary(o => o.Id);

            var soruBasariListesi = sorular.Select(s =>
            {
                bool acikUcluMu = s.SoruTipi == SinavSekli.AcikUclu;
                int dogruSayisi = 0;
                int bosSayisi = 0;
                int ustDogru = 0;
                int altDogru = 0;

                var alinanPuanlar = new List<decimal>();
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
                        if (acikUcluMu)
                        {
                            alinanPuanlar.Add(cvp.AlinanPuan);
                        }
                        else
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
                        if (acikUcluMu) alinanPuanlar.Add(0m);
                    }
                }

                int yanlisSayisi = Math.Max(0, toplamOgrenci - dogruSayisi - bosSayisi);

                double basariOrani;
                double maddeGucluk;

                if (acikUcluMu && toplamOgrenci > 0 && s.Puan > 0)
                {
                    decimal ortSoruPuan = alinanPuanlar.Average();
                    basariOrani = Math.Round((double)(ortSoruPuan / s.Puan) * 100.0, 1);
                    maddeGucluk = Math.Round((double)(ortSoruPuan / s.Puan), 2);
                }
                else
                {
                    basariOrani = toplamOgrenci > 0
                        ? Math.Round((double)dogruSayisi / toplamOgrenci * 100.0, 1)
                        : 0.0;

                    maddeGucluk = toplamOgrenci > 0
                        ? Math.Round((double)dogruSayisi / toplamOgrenci, 2)
                        : 0.0;
                }

                double ayirtEdicilik = (toplamOgrenci >= 2 && grupBoyutu > 0)
                    ? Math.Round((double)(ustDogru - altDogru) / grupBoyutu, 2)
                    : 0.0;

                var soruTumEslesmeler = eslesmeler
                    .Where(e => e.SoruId == s.Id)
                    .OrderByDescending(e => e.BirincilMi)
                    .ThenByDescending(e => e.KatkiAgirligi)
                    .ToList();

                var soruEslesme = soruTumEslesmeler.FirstOrDefault();

                var ilgiliOc = soruEslesme != null && ciktiSozlugu.TryGetValue(soruEslesme.OgrenmeCiktisiId, out var ocObj)
                    ? ocObj
                    : null;

                var etiketler = soruTumEslesmeler
                    .Where(e => ciktiSozlugu.ContainsKey(e.OgrenmeCiktisiId))
                    .Select(e => new SoruOcEtiketi
                    {
                        Kod = ciktiSozlugu[e.OgrenmeCiktisiId].Kod,
                        KatkiAgirligi = e.KatkiAgirligi > 0 ? Math.Round(e.KatkiAgirligi, 0) : 100m,
                        BirincilMi = e.BirincilMi
                    })
                    .ToList();

                return new SoruAnalizSatiri
                {
                    Soru = s,
                    Eslesme = soruEslesme,
                    OgrenmeCiktisi = ilgiliOc,
                    OcEtiketleri = etiketler,
                    DogruSayisi = dogruSayisi,
                    YanlisSayisi = yanlisSayisi,
                    BosSayisi = bosSayisi,
                    ToplamOgrenci = toplamOgrenci,
                    BasariOrani = basariOrani,
                    MaddeGucluk = maddeGucluk,
                    AyirtEdicilik = ayirtEdicilik,
                    SikDagilimi = sikSayilari,
                    AcikUcluMu = acikUcluMu,
                    OrtalamaPuan = alinanPuanlar.Count > 0 ? Math.Round(alinanPuanlar.Average(), 2) : 0m,
                    EnDusukSoruPuani = alinanPuanlar.Count > 0 ? alinanPuanlar.Min() : 0m,
                    EnYuksekSoruPuani = alinanPuanlar.Count > 0 ? alinanPuanlar.Max() : 0m,
                    TamPuanAlanSayisi = s.Puan > 0 ? alinanPuanlar.Count(p => p >= s.Puan) : 0,
                    SifirAlanSayisi = alinanPuanlar.Count(p => p == 0m)
                };
            }).ToList();

            var soruAnalizSozlugu = soruBasariListesi.ToDictionary(x => x.Soru.Id);

            double basariEsigi = 50.0;

            var ciktiOzetleri = ogrenmeCiktilari.Select(oc =>
            {
                var iliskiliEslesmeler = eslesmeler
                    .Where(e => e.OgrenmeCiktisiId == oc.Id && soruAnalizSozlugu.ContainsKey(e.SoruId))
                    .ToList();

                if (iliskiliEslesmeler.Count == 0)
                {
                    return new CiktiOzetSatiri
                    {
                        Cikti = oc,
                        SoruSayisi = 0,
                        ToplamPuan = 0m,
                        IliskiliOgrenciSayisi = 0,
                        BasariOrani = 0.0,
                        EsigiGectiMi = false
                    };
                }

                double agirlikliBasariToplami = 0.0;
                double agirlikToplami = 0.0;
                decimal paylasimliToplamPuan = 0m;

                foreach (var esl in iliskiliEslesmeler)
                {
                    var sAnaliz = soruAnalizSozlugu[esl.SoruId];
                    decimal payYuzdesi = esl.KatkiAgirligi > 0m ? esl.KatkiAgirligi : 100m;
                    double agirlik = (double)payYuzdesi;

                    agirlikliBasariToplami += sAnaliz.BasariOrani * agirlik;
                    agirlikToplami += agirlik;
                    paylasimliToplamPuan += Math.Round(sAnaliz.Soru.Puan * (payYuzdesi / 100m), 2);
                }

                double ortBasari = agirlikToplami > 0.0
                    ? Math.Round(agirlikliBasariToplami / agirlikToplami, 1)
                    : 0.0;

                double esik = oc.BasariEsigi > 0 ? (double)oc.BasariEsigi : basariEsigi;

                return new CiktiOzetSatiri
                {
                    Cikti = oc,
                    SoruSayisi = iliskiliEslesmeler.Count,
                    ToplamPuan = Math.Round(paylasimliToplamPuan, 2),
                    IliskiliOgrenciSayisi = toplamOgrenci,
                    BasariOrani = ortBasari,
                    EsigiGectiMi = ortBasari >= esik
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

            int eslesmeyenSoruSayisi = sorular.Count(s => eslesmeler.All(e => e.SoruId != s.Id));

            var (iyilestirmeOnerileri, analizMotoru) = await _yapayZekaServisi.IyilestirmeOnerileriUretAsync(
                ders,
                sinav,
                sinifOrtalamasi,
                standartSapma,
                gecmeOrani,
                katilimOrani,
                eslesmeyenSoruSayisi,
                ciktiOzetleri,
                soruBasariListesi,
                cancellationToken);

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
                EslesmeyenSoruSayisi = eslesmeyenSoruSayisi,
                AnalizMotoruBilgisi = analizMotoru,
                CiktiOzetleri = ciktiOzetleri,
                SoruAnalizleri = soruBasariListesi,
                IyilestirmeOnerileri = iyilestirmeOnerileri,
                OgrenciSinavlar = ogrenciSinavlar,
                GirmeyenOgrenciler = girmeyenOgrenciler,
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