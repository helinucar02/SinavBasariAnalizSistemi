using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using SinavBasariAnalizSistemi.Data;
using SinavBasariAnalizSistemi.Models;

namespace SinavBasariAnalizSistemi.Services
{
    public sealed class OgrenciDonemSatiri
    {
        public Ogrenci Ogrenci { get; set; } = null!;
        public decimal? VizePuan { get; set; }
        public decimal? FinalHamPuan { get; set; }
        public decimal? ButunlemePuan { get; set; }
        public decimal EtkinFinalPuan { get; set; }
        public bool ButunlemeKullanildiMi { get; set; }
        public decimal DonemSonuPuan { get; set; }
        public string HarfNotu { get; set; } = "FF";
        public bool GectiMi { get; set; }
    }

    public sealed class DonemCiktiOzetSatiri
    {
        public OgrenmeCiktisi Cikti { get; set; } = null!;
        public int ToplamSoruSayisi { get; set; }
        public double VizeBasariOrani { get; set; }
        public double FinalBasariOrani { get; set; }
        public double BirlesikBasariOrani { get; set; }
        public bool EsigiGectiMi { get; set; }
    }

    public sealed class OncekiDonemOcKarsilastirmaSatiri
    {
        public string Kod { get; set; } = string.Empty;
        public string MevcutAciklama { get; set; } = string.Empty;
        public string? OncekiAciklama { get; set; }
        public double? MevcutBasariOrani { get; set; }
        public double? OncekiBasariOrani { get; set; }
        public double? FarkPuani { get; set; }
        public string DegisiklikDurumu { get; set; } = "Sabit";
    }

    public sealed class OncekiDonemKarsilastirmaVerisi
    {
        public bool OncekiDonemBulunduMu { get; set; }
        public string OncekiDonemEtiketi { get; set; } = string.Empty;
        public string DurumOzeti { get; set; } = string.Empty;
        public double? OncekiSinifOrtalamasi { get; set; }
        public double? MevcutSinifOrtalamasi { get; set; }
        public double? OrtalamaFarki { get; set; }
        public double? OncekiGecmeOrani { get; set; }
        public double? MevcutGecmeOrani { get; set; }
        public double? GecmeOraniFarki { get; set; }
        public List<OncekiDonemOcKarsilastirmaSatiri> CiktiKarsilastirmalari { get; set; } = new();
    }

    public sealed class DonemSonuRaporVerisi
    {
        public Ders Ders { get; set; } = null!;
        public NotlandirmaKurali Kural { get; set; } = null!;
        public List<Sinav> DersSinavlari { get; set; } = new();
        public List<OgrenciDonemSatiri> OgrenciSonuclari { get; set; } = new();
        public List<DonemCiktiOzetSatiri> CiktiOzetleri { get; set; } = new();
        public Dictionary<string, int> HarfNotuDagilimi { get; set; } = new();
        public OncekiDonemKarsilastirmaVerisi OncekiDonemKarsilastirmasi { get; set; } = new();

        public double SinifOrtalamasi { get; set; }
        public double Medyan { get; set; }
        public double StandartSapma { get; set; }
        public double GecmeOrani { get; set; }
        public int ButunlemeyeGirenSayisi { get; set; }
    }

    public class DonemSonuDegerlendirmeServisi
    {
        private readonly AppDbContext _context;

        public DonemSonuDegerlendirmeServisi(AppDbContext context)
        {
            _context = context;
        }

        public async Task<NotlandirmaKurali> KuralGetirVeyaVarsayilanOlusturAsync(
            Ders ders,
            CancellationToken cancellationToken = default)
        {
            var aktifKural = await _context.NotlandirmaKurallari
                .Include(k => k.Araliklari)
                .Where(k => k.AktifMi)
                .OrderByDescending(k => k.Versiyon)
                .ThenByDescending(k => k.Id)
                .FirstOrDefaultAsync(cancellationToken);

            if (aktifKural != null)
            {
                if (ders.NotlandirmaKuraliId != aktifKural.Id)
                {
                    ders.NotlandirmaKuraliId = aktifKural.Id;
                    await _context.SaveChangesAsync(cancellationToken);
                }
                return aktifKural;
            }

            if (ders.NotlandirmaKuraliId.HasValue)
            {
                var mevcut = await _context.NotlandirmaKurallari
                    .Include(k => k.Araliklari)
                    .FirstOrDefaultAsync(k => k.Id == ders.NotlandirmaKuraliId.Value, cancellationToken);
                if (mevcut != null) return mevcut;
            }

            var yeniKural = new NotlandirmaKurali
            {
                Ad = "Selçuk Üniversitesi Mutlak Değerlendirme (%40 Vize + %60 Final)",
                VizeAgirlik = 40m,
                FinalAgirlik = 60m,
                ButunlemeFinaleYerGecer = true,
                Versiyon = 1,
                AktifMi = true,
                YururlukTarihi = DateTime.Now,
                Araliklari = new List<HarfNotuAraligi>
                {
                    new() { HarfNotu = "AA", AltSinir = 88m, UstSinir = 100m },
                    new() { HarfNotu = "BA", AltSinir = 80m, UstSinir = 87.99m },
                    new() { HarfNotu = "BB", AltSinir = 73m, UstSinir = 79.99m },
                    new() { HarfNotu = "CB", AltSinir = 66m, UstSinir = 72.99m },
                    new() { HarfNotu = "CC", AltSinir = 60m, UstSinir = 65.99m },
                    new() { HarfNotu = "DC", AltSinir = 50m, UstSinir = 59.99m },
                    new() { HarfNotu = "FF", AltSinir = 0m, UstSinir = 49.99m }
                }
            };

            _context.NotlandirmaKurallari.Add(yeniKural);
            await _context.SaveChangesAsync(cancellationToken);

            ders.NotlandirmaKuraliId = yeniKural.Id;
            await _context.SaveChangesAsync(cancellationToken);

            return yeniKural;
        }

        public async Task<DonemSonuRaporVerisi?> HesaplaVeKaydetAsync(
            int dersId,
            decimal? ozelVizeAgirlik = null,
            decimal? ozelFinalAgirlik = null,
            bool? butunlemeFinaleYerGecer = null,
            bool veritabaninaKaydet = true,
            CancellationToken cancellationToken = default)
        {
            var ders = await _context.Dersler
                .Include(d => d.Bolum)
                .Include(d => d.AkademikDonem)
                .FirstOrDefaultAsync(d => d.Id == dersId, cancellationToken);
            if (ders == null) return null;

            var kural = await KuralGetirVeyaVarsayilanOlusturAsync(ders, cancellationToken);

            decimal vizeOran = ozelVizeAgirlik ?? kural.VizeAgirlik;
            decimal finalOran = ozelFinalAgirlik ?? kural.FinalAgirlik;
            bool butunlemeGecer = butunlemeFinaleYerGecer ?? kural.ButunlemeFinaleYerGecer;

            var sinavlar = await _context.Sinavlar
                .Where(s => s.DersId == dersId)
                .OrderBy(s => s.Tur)
                .ThenBy(s => s.Tarih)
                .ToListAsync(cancellationToken);

            var sinavIdleri = sinavlar.Select(s => s.Id).ToList();

            var ogrenciSinavlar = await _context.OgrenciSinavlar
                .Include(os => os.Ogrenci)
                .Where(os => sinavIdleri.Contains(os.SinavId))
                .ToListAsync(cancellationToken);

            var kayitliOgrenciler = await _context.DersOgrenciler
                .Include(doKayit => doKayit.Ogrenci)
                .Where(doKayit => doKayit.DersId == dersId)
                .Select(doKayit => doKayit.Ogrenci)
                .ToListAsync(cancellationToken);

            var tumOgrenciler = kayitliOgrenciler
                .Concat(ogrenciSinavlar.Select(os => os.Ogrenci))
                .Where(o => o != null)
                .GroupBy(o => o.Id)
                .Select(g => g.First())
                .OrderBy(o => o.OgrenciNo)
                .ToList();

            var vizeSinavIds = sinavlar.Where(s => s.Tur == SinavTuru.Vize).Select(s => s.Id).ToHashSet();
            var finalSinavIds = sinavlar.Where(s => s.Tur == SinavTuru.Final).Select(s => s.Id).ToHashSet();
            var butSinavIds = sinavlar.Where(s => s.Tur == SinavTuru.Butunleme).Select(s => s.Id).ToHashSet();

            // Derse henüz hiç Final veya Bütünleme sınavı girilmemiş mi kontrol et
            bool finalVeyaButSinaviTanimli = finalSinavIds.Count > 0 || (butunlemeGecer && butSinavIds.Count > 0);
            bool vizeSinaviTanimli = vizeSinavIds.Count > 0;

            var mevcutKayitlar = await _context.DonemDegerlendirmeler
                .Where(dd => dd.DersId == dersId)
                .ToDictionaryAsync(dd => dd.OgrenciId, cancellationToken);

            var araliklarSirali = kural.Araliklari
                .OrderByDescending(a => a.AltSinir)
                .ToList();

            var harfSirasi = araliklarSirali.Any()
                ? araliklarSirali.Select(a => a.HarfNotu.Trim().ToUpperInvariant()).Distinct().ToArray()
                : new[] { "AA", "BA", "BB", "CB", "CC", "DC", "FF" };
            var harfDagilimi = harfSirasi.ToDictionary(h => h, _ => 0);
            var satirlar = new List<OgrenciDonemSatiri>();

            foreach (var ogr in tumOgrenciler)
            {
                var ogrNotlari = ogrenciSinavlar.Where(os => os.OgrenciId == ogr.Id).ToList();

                var vizeNotlari = ogrNotlari.Where(x => vizeSinavIds.Contains(x.SinavId)).ToList();
                decimal? vizePuan = vizeNotlari.Any() ? Math.Round(vizeNotlari.Average(x => x.NihaiPuan), 2) : null;

                var finalNotlari = ogrNotlari.Where(x => finalSinavIds.Contains(x.SinavId)).ToList();
                decimal? finalHam = finalNotlari.Any() ? Math.Round(finalNotlari.Average(x => x.NihaiPuan), 2) : null;

                var butNotlari = ogrNotlari.Where(x => butSinavIds.Contains(x.SinavId)).ToList();
                decimal? butPuan = butNotlari.Any() ? Math.Round(butNotlari.Average(x => x.NihaiPuan), 2) : null;

                bool butKullanildi = butunlemeGecer && butPuan.HasValue;
                decimal etkinFinal = butKullanildi ? butPuan!.Value : (finalHam ?? 0m);
                decimal etkinVize = vizePuan ?? 0m;

                decimal donemSonuPuan;
                if (vizeSinaviTanimli && !finalVeyaButSinaviTanimli)
                {
                    // Yalnızca Vize girilmiş, Final henüz yapılmamışsa sıfırla çarpma
                    donemSonuPuan = etkinVize;
                }
                else if (!vizeSinaviTanimli && finalVeyaButSinaviTanimli)
                {
                    donemSonuPuan = etkinFinal;
                }
                else
                {
                    donemSonuPuan = Math.Round((etkinVize * vizeOran / 100m) + (etkinFinal * finalOran / 100m), 2);
                }

                string harfNotu = HarfNotuBul(donemSonuPuan, kural.Araliklari);

                if (harfDagilimi.ContainsKey(harfNotu)) harfDagilimi[harfNotu]++;

                satirlar.Add(new OgrenciDonemSatiri
                {
                    Ogrenci = ogr,
                    VizePuan = vizePuan,
                    FinalHamPuan = finalHam,
                    ButunlemePuan = butPuan,
                    EtkinFinalPuan = etkinFinal,
                    ButunlemeKullanildiMi = butKullanildi,
                    DonemSonuPuan = donemSonuPuan,
                    HarfNotu = harfNotu,
                    GectiMi = harfNotu is "AA" or "BA" or "BB" or "CB" or "CC" or "DC"
                });

                if (veritabaninaKaydet)
                {
                    if (mevcutKayitlar.TryGetValue(ogr.Id, out var kayit))
                    {
                        kayit.NotlandirmaKuraliId = kural.Id;
                        kayit.VizePuan = etkinVize;
                        kayit.FinalPuan = etkinFinal;
                        kayit.DonemSonuPuan = donemSonuPuan;
                        kayit.HarfNotu = harfNotu;
                    }
                    else
                    {
                        _context.DonemDegerlendirmeler.Add(new DonemDegerlendirme
                        {
                            DersId = dersId,
                            OgrenciId = ogr.Id,
                            NotlandirmaKuraliId = kural.Id,
                            VizePuan = etkinVize,
                            FinalPuan = etkinFinal,
                            DonemSonuPuan = donemSonuPuan,
                            HarfNotu = harfNotu
                        });
                    }
                }
            }

            if (veritabaninaKaydet)
            {
                await _context.SaveChangesAsync(cancellationToken);
            }

            var ciktiOzetleri = await BirlesikOcHesaplaAsync(
                dersId, sinavlar, vizeOran, finalOran, butunlemeGecer, cancellationToken);

            var puanlar = satirlar.Select(s => (double)s.DonemSonuPuan).OrderBy(x => x).ToList();
            double ort = puanlar.Count > 0 ? Math.Round(puanlar.Average(), 2) : 0.0;
            double medyan = 0.0;
            if (puanlar.Count > 0)
            {
                int mid = puanlar.Count / 2;
                medyan = puanlar.Count % 2 == 0
                    ? Math.Round((puanlar[mid - 1] + puanlar[mid]) / 2.0, 2)
                    : Math.Round(puanlar[mid], 2);
            }

            double stdSapma = 0.0;
            if (puanlar.Count > 1)
            {
                double varyans = puanlar.Sum(p => Math.Pow(p - ort, 2)) / (puanlar.Count - 1);
                stdSapma = Math.Round(Math.Sqrt(varyans), 2);
            }

            int gecenSayisi = satirlar.Count(s => s.GectiMi);
            double gecmeOrani = satirlar.Count > 0 ? Math.Round((double)gecenSayisi / satirlar.Count * 100.0, 1) : 0.0;

            var oncekiKarsilastirma = await OncekiDonemKarsilastirAsync(
                ders, ort, gecmeOrani, ciktiOzetleri, cancellationToken);

            return new DonemSonuRaporVerisi
            {
                Ders = ders,
                Kural = kural,
                DersSinavlari = sinavlar,
                OgrenciSonuclari = satirlar.OrderByDescending(s => s.DonemSonuPuan).ToList(),
                CiktiOzetleri = ciktiOzetleri,
                HarfNotuDagilimi = harfDagilimi,
                OncekiDonemKarsilastirmasi = oncekiKarsilastirma,
                SinifOrtalamasi = ort,
                Medyan = medyan,
                StandartSapma = stdSapma,
                GecmeOrani = gecmeOrani,
                ButunlemeyeGirenSayisi = satirlar.Count(s => s.ButunlemeKullanildiMi)
            };
        }

        private async Task<OncekiDonemKarsilastirmaVerisi> OncekiDonemKarsilastirAsync(
            Ders mevcutDers,
            double mevcutOrtalama,
            double mevcutGecmeOrani,
            List<DonemCiktiOzetSatiri> mevcutCiktilar,
            CancellationToken cancellationToken)
        {
            var oncekiDers = await _context.Dersler
                .Include(d => d.AkademikDonem)
                .Where(d => d.Id != mevcutDers.Id
                    && d.DersKodu == mevcutDers.DersKodu
                    && d.Id < mevcutDers.Id)
                .OrderByDescending(d => d.AkademikDonemId)
                .ThenByDescending(d => d.Id)
                .FirstOrDefaultAsync(cancellationToken);

            if (oncekiDers == null)
            {
                return new OncekiDonemKarsilastirmaVerisi
                {
                    OncekiDonemBulunduMu = false,
                    MevcutSinifOrtalamasi = mevcutOrtalama,
                    MevcutGecmeOrani = mevcutGecmeOrani,
                    DurumOzeti = $"{mevcutDers.DersKodu} dersi için sistemde kayıtlı önceki dönem verisi bulunmamaktadır. Bu dönem ilk baz çizgisi olarak değerlendirilmiştir; yeni dönem kaydı eklendiğinde otomatik karşılaştırma ve çıktı fark analizi yapılacaktır."
                };
            }

            var oncekiDegerlendirmeler = await _context.DonemDegerlendirmeler
                .Where(dd => dd.DersId == oncekiDers.Id)
                .ToListAsync(cancellationToken);

            double? oncekiOrt = null;
            double? oncekiGecme = null;
            if (oncekiDegerlendirmeler.Count > 0)
            {
                oncekiOrt = Math.Round(oncekiDegerlendirmeler.Average(x => (double)x.DonemSonuPuan), 2);
                int gecen = oncekiDegerlendirmeler.Count(x =>
                    x.HarfNotu is "AA" or "BA" or "BB" or "CB" or "CC" or "DC");
                oncekiGecme = Math.Round((double)gecen / oncekiDegerlendirmeler.Count * 100.0, 1);
            }

            var oncekiCiktilar = await _context.OgrenmeCiktilari
                .Where(oc => oc.DersId == oncekiDers.Id && oc.AktifMi)
                .ToListAsync(cancellationToken);

            var oncekiSinavIds = await _context.Sinavlar
                .Where(s => s.DersId == oncekiDers.Id)
                .Select(s => s.Id)
                .ToListAsync(cancellationToken);

            var oncekiSoruIds = await _context.Sorular
                .Where(s => oncekiSinavIds.Contains(s.SinavId))
                .Select(s => s.Id)
                .ToListAsync(cancellationToken);

            var oncekiEslesmeler = await _context.SoruOgrenmeCiktilari
                .Where(soc => oncekiSoruIds.Contains(soc.SoruId))
                .ToListAsync(cancellationToken);

            var oncekiCevaplar = await _context.OgrenciCevaplar
                .Where(c => oncekiSoruIds.Contains(c.SoruId))
                .ToListAsync(cancellationToken);

            var oncekiBasariSozlugu = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            foreach (var oc in oncekiCiktilar)
            {
                var soruSet = oncekiEslesmeler
                    .Where(e => e.OgrenmeCiktisiId == oc.Id)
                    .Select(e => e.SoruId)
                    .ToHashSet();
                var ilgiliCevaplar = oncekiCevaplar.Where(c => soruSet.Contains(c.SoruId)).ToList();
                if (ilgiliCevaplar.Count > 0)
                {
                    oncekiBasariSozlugu[oc.Kod.Trim()] = Math.Round(
                        (double)ilgiliCevaplar.Count(c => c.DogruMu == true) / ilgiliCevaplar.Count * 100.0, 1);
                }
            }

            var karsilastirmaSatirlari = new List<OncekiDonemOcKarsilastirmaSatiri>();
            var tumKodlar = mevcutCiktilar.Select(c => c.Cikti.Kod.Trim())
                .Union(oncekiCiktilar.Select(o => o.Kod.Trim()), StringComparer.OrdinalIgnoreCase)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            foreach (var kod in tumKodlar)
            {
                var mevcutSatir = mevcutCiktilar.FirstOrDefault(c => string.Equals(c.Cikti.Kod.Trim(), kod, StringComparison.OrdinalIgnoreCase));
                var oncekiSatir = oncekiCiktilar.FirstOrDefault(o => string.Equals(o.Kod.Trim(), kod, StringComparison.OrdinalIgnoreCase));

                string durum = "Sabit";
                if (mevcutSatir != null && oncekiSatir == null)
                {
                    durum = "Yeni Eklendi";
                }
                else if (mevcutSatir == null && oncekiSatir != null)
                {
                    durum = "Kaldırıldı";
                }
                else if (mevcutSatir != null && oncekiSatir != null &&
                         !string.Equals(mevcutSatir.Cikti.Aciklama.Trim(), oncekiSatir.Aciklama.Trim(), StringComparison.Ordinal))
                {
                    durum = "Tanım Değişti";
                }

                double? mBasari = mevcutSatir != null ? mevcutSatir.BirlesikBasariOrani : null;
                double? oBasari = oncekiBasariSozlugu.TryGetValue(kod, out var ob) ? ob : null;
                double? fark = (mBasari.HasValue && oBasari.HasValue)
                    ? Math.Round(mBasari.Value - oBasari.Value, 1)
                    : null;

                karsilastirmaSatirlari.Add(new OncekiDonemOcKarsilastirmaSatiri
                {
                    Kod = kod,
                    MevcutAciklama = mevcutSatir?.Cikti.Aciklama ?? "-",
                    OncekiAciklama = oncekiSatir?.Aciklama,
                    MevcutBasariOrani = mBasari,
                    OncekiBasariOrani = oBasari,
                    FarkPuani = fark,
                    DegisiklikDurumu = durum
                });
            }

            string oncekiEtiket = oncekiDers.AkademikDonem != null
                ? $"{oncekiDers.AkademikDonem.AkademikYil} {oncekiDers.AkademikDonem.Donem} ({oncekiDers.DersAdi})"
                : $"{oncekiDers.AkademikYil} ({oncekiDers.DersAdi})";

            int degisenSayisi = karsilastirmaSatirlari.Count(x => x.DegisiklikDurumu != "Sabit");

            return new OncekiDonemKarsilastirmaVerisi
            {
                OncekiDonemBulunduMu = true,
                OncekiDonemEtiketi = oncekiEtiket,
                OncekiSinifOrtalamasi = oncekiOrt,
                MevcutSinifOrtalamasi = mevcutOrtalama,
                OrtalamaFarki = oncekiOrt.HasValue ? Math.Round(mevcutOrtalama - oncekiOrt.Value, 2) : null,
                OncekiGecmeOrani = oncekiGecme,
                MevcutGecmeOrani = mevcutGecmeOrani,
                GecmeOraniFarki = oncekiGecme.HasValue ? Math.Round(mevcutGecmeOrani - oncekiGecme.Value, 1) : null,
                CiktiKarsilastirmalari = karsilastirmaSatirlari,
                DurumOzeti = $"{oncekiEtiket} ile karşılaştırıldı ({degisenSayisi} öğrenme çıktısında tanım/kapsam değişikliği tespit edildi)."
            };
        }

        private async Task<List<DonemCiktiOzetSatiri>> BirlesikOcHesaplaAsync(
            int dersId,
            List<Sinav> sinavlar,
            decimal vizeOran,
            decimal finalOran,
            bool butunlemeGecer,
            CancellationToken cancellationToken)
        {
            var ciktilar = (await _context.OgrenmeCiktilari
                .Where(oc => oc.DersId == dersId && oc.AktifMi)
                .ToListAsync(cancellationToken))
                .OrderBy(oc =>
                {
                    var rakamlar = new string(oc.Kod.Where(char.IsDigit).ToArray());
                    return int.TryParse(rakamlar, out int sira) ? sira : int.MaxValue;
                })
                .ThenBy(oc => oc.Kod)
                .ToList();

            var sinavIdleri = sinavlar.Select(s => s.Id).ToList();
            var sorular = await _context.Sorular.Where(s => sinavIdleri.Contains(s.SinavId)).ToListAsync(cancellationToken);
            var soruIds = sorular.Select(s => s.Id).ToList();

            var eslesmeler = await _context.SoruOgrenmeCiktilari
                .Where(soc => soruIds.Contains(soc.SoruId))
                .ToListAsync(cancellationToken);

            var cevaplar = await _context.OgrenciCevaplar
                .Where(c => soruIds.Contains(c.SoruId))
                .ToListAsync(cancellationToken);

            var vizeIds = sinavlar.Where(s => s.Tur == SinavTuru.Vize).Select(s => s.Id).ToHashSet();
            var finalIds = sinavlar.Where(s => s.Tur == SinavTuru.Final).Select(s => s.Id).ToHashSet();
            var butIds = sinavlar.Where(s => s.Tur == SinavTuru.Butunleme).Select(s => s.Id).ToHashSet();

            var etkinFinalSinavIds = (butunlemeGecer && butIds.Any())
                ? finalIds.Union(butIds).ToHashSet()
                : finalIds;

            var sonuc = new List<DonemCiktiOzetSatiri>();

            foreach (var oc in ciktilar)
            {
                var ocSoruIds = eslesmeler
                    .Where(e => e.OgrenmeCiktisiId == oc.Id)
                    .Select(e => e.SoruId)
                    .ToHashSet();

                var ilgiliSorular = sorular.Where(s => ocSoruIds.Contains(s.Id)).ToList();
                var vizeSorular = ilgiliSorular.Where(s => vizeIds.Contains(s.SinavId)).Select(s => s.Id).ToHashSet();
                var finalSorular = ilgiliSorular.Where(s => etkinFinalSinavIds.Contains(s.SinavId)).Select(s => s.Id).ToHashSet();

                var vizeCevaplar = cevaplar.Where(c => vizeSorular.Contains(c.SoruId)).ToList();
                double vizeBasari = vizeCevaplar.Count > 0
                    ? Math.Round((double)vizeCevaplar.Count(c => c.DogruMu == true) / vizeCevaplar.Count * 100.0, 1)
                    : 0.0;

                var finalCevaplar = cevaplar.Where(c => finalSorular.Contains(c.SoruId)).ToList();
                double finalBasari = finalCevaplar.Count > 0
                    ? Math.Round((double)finalCevaplar.Count(c => c.DogruMu == true) / finalCevaplar.Count * 100.0, 1)
                    : 0.0;

                double birlesik = 0.0;
                if (vizeCevaplar.Count > 0 && finalCevaplar.Count > 0)
                {
                    birlesik = Math.Round((vizeBasari * (double)vizeOran + finalBasari * (double)finalOran) / (double)(vizeOran + finalOran), 1);
                }
                else if (vizeCevaplar.Count > 0)
                {
                    birlesik = vizeBasari;
                }
                else if (finalCevaplar.Count > 0)
                {
                    birlesik = finalBasari;
                }

                double esik = oc.BasariEsigi > 0 ? (double)oc.BasariEsigi : 50.0;

                sonuc.Add(new DonemCiktiOzetSatiri
                {
                    Cikti = oc,
                    ToplamSoruSayisi = ilgiliSorular.Count,
                    VizeBasariOrani = vizeBasari,
                    FinalBasariOrani = finalBasari,
                    BirlesikBasariOrani = birlesik,
                    EsigiGectiMi = ilgiliSorular.Count > 0 && birlesik >= esik
                });
            }

            return sonuc;
        }

        private static string HarfNotuBul(decimal puan, List<HarfNotuAraligi> araliklar)
        {
            if (araliklar != null && araliklar.Any())
            {
                var eslesen = araliklar
                    .OrderByDescending(a => a.AltSinir)
                    .FirstOrDefault(a => puan >= a.AltSinir && puan <= a.UstSinir);
                if (eslesen != null) return eslesen.HarfNotu.Trim().ToUpperInvariant();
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

        public async Task<(byte[] Icerik, string DosyaAdi)?> DonemSonuObsExcelOlusturAsync(
            int dersId,
            CancellationToken cancellationToken = default)
        {
            var rapor = await HesaplaVeKaydetAsync(dersId, veritabaninaKaydet: false, cancellationToken: cancellationToken);
            if (rapor == null) return null;

            using var workbook = new XLWorkbook();
            var ws = workbook.Worksheets.Add("DonemSonuNotlari");

            ws.Cell(1, 1).Value = "OgrenciNo";
            ws.Cell(1, 2).Value = "AdSoyad";
            ws.Cell(1, 3).Value = "VizePuan";
            ws.Cell(1, 4).Value = "FinalPuan";
            ws.Cell(1, 5).Value = "ButunlemePuan";
            ws.Cell(1, 6).Value = "DonemSonuPuan";
            ws.Cell(1, 7).Value = "HarfNotu";

            var header = ws.Range(1, 1, 1, 7);
            header.Style.Font.Bold = true;
            header.Style.Fill.BackgroundColor = XLColor.FromHtml("#E9ECEF");

            int row = 2;
            foreach (var item in rapor.OgrenciSonuclari.OrderBy(x => x.Ogrenci.OgrenciNo))
            {
                ws.Cell(row, 1).Value = item.Ogrenci.OgrenciNo;
                ws.Cell(row, 2).Value = item.Ogrenci.AdSoyad;
                ws.Cell(row, 3).Value = item.VizePuan ?? 0m;
                ws.Cell(row, 4).Value = item.FinalHamPuan ?? 0m;
                ws.Cell(row, 5).Value = item.ButunlemePuan.HasValue ? item.ButunlemePuan.Value : "-";
                ws.Cell(row, 6).Value = item.DonemSonuPuan;
                ws.Cell(row, 7).Value = item.HarfNotu;
                row++;
            }

            ws.Columns().AdjustToContents();

            using var ms = new MemoryStream();
            workbook.SaveAs(ms);
            return (ms.ToArray(), $"{rapor.Ders.DersKodu}_Donem_Sonu_OBS.xlsx");
        }
    }
}