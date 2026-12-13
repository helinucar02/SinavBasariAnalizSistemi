using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using SinavBasariAnalizSistemi.Data;
using SinavBasariAnalizSistemi.Models;
using System.Globalization;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace SinavBasariAnalizSistemi.Controllers
{
    [Authorize(Roles = "BolumBaskani,Dekanlik,Admin")]
    public class BolumYonetimController : Controller
    {
        private readonly AppDbContext _context;
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly IMemoryCache _cache;

        private const string VarsayilanBolognaUrl =
            "https://bolognayeni.selcuk.edu.tr/teknoloji_fakultesi-bilgisayar_muhendisligi/dersler";

        private static readonly HttpClient _httpClient = new(new HttpClientHandler
        {
            ServerCertificateCustomValidationCallback = HttpClientHandler.DangerousAcceptAnyServerCertificateValidator,
            AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate,
            CookieContainer = new CookieContainer(),
            UseCookies = true
        })
        {
            Timeout = TimeSpan.FromSeconds(25)
        };

        public BolumYonetimController(
            AppDbContext context,
            UserManager<ApplicationUser> userManager,
            IMemoryCache cache)
        {
            _context = context;
            _userManager = userManager;
            _cache = cache;

            if (!_httpClient.DefaultRequestHeaders.UserAgent.Any())
            {
                _httpClient.DefaultRequestHeaders.UserAgent.ParseAdd(
                    "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/124.0.0.0 Safari/537.36");
            }
        }

        private string GetCacheKey(string userId, int bolumId) => $"bologna_dersler_{userId}_{bolumId}";

        private async Task<(ApplicationUser? user, int? bolumId)> GetYetkiliBolumAsync()
        {
            var user = await _userManager.GetUserAsync(User);
            if (user == null)
                return (null, null);

            var bolumId = user.BolumId ?? await _context.Bolumler.Select(b => (int?)b.Id).FirstOrDefaultAsync();
            return (user, bolumId);
        }

        [HttpGet]
        public async Task<IActionResult> Index(
            bool bolognaGetir = false,
            string? bolognaUrl = null,
            string aktifSekme = "bologna",
            string? seciliDonem = null,
            string? logArama = null,
            string? logIslemTuru = null,
            bool logTumunuGoster = false)
        {
            var (user, bolumId) = await GetYetkiliBolumAsync();
            if (user == null || bolumId == null)
                return Forbid();

            var hedefUrl = string.IsNullOrWhiteSpace(bolognaUrl) ? VarsayilanBolognaUrl : bolognaUrl.Trim();
            var bolum = await _context.Bolumler.FindAsync(bolumId);
            var tumKullanicilar = await _userManager.Users.ToListAsync();

            var kullaniciListesi = new List<KullaniciRolItem>();
            foreach (var k in tumKullanicilar)
            {
                var roller = await _userManager.GetRolesAsync(k);
                if (roller.Count == 0 || k.BolumId == bolumId)
                {
                    kullaniciListesi.Add(new KullaniciRolItem
                    {
                        Id = k.Id,
                        AdSoyad = k.AdSoyad,
                        Email = k.Email ?? string.Empty,
                        PersonelNo = k.PersonelNo,
                        MevcutRol = roller.FirstOrDefault() ?? "Onay Bekliyor"
                    });
                }
            }

            var dersler = await _context.Dersler
                .Where(d => d.BolumId == bolumId)
                .Include(d => d.AkademikDonem)
                .Include(d => d.OgrenmeCiktilari.Where(o => o.AktifMi))
                .OrderByDescending(d => d.AkademikYil)
                .ThenBy(d => d.Yariyil)
                .ThenBy(d => d.DersKodu)
                .ToListAsync();

            var dersIds = dersler.Select(d => d.Id).ToList();
            var atamalar = await _context.DersEgitmenler
                .Where(de => dersIds.Contains(de.DersId))
                .Include(de => de.Kullanici)
                .ToListAsync();

            var aktifDonem = await _context.AkademikDonemler
                .FirstOrDefaultAsync(ad => ad.AktifMi && !ad.ArsivlendiMi);
            string yil = aktifDonem?.AkademikYil ?? "2026-2027";
            string varsayilanDonemAdi = aktifDonem != null ? $"{yil} - {aktifDonem.Donem}" : $"{yil} - Guz";

            var tumDonemSecenekleri = dersler
                .Select(d => $"{d.AkademikYil}|{d.Donem}")
                .Distinct()
                .OrderByDescending(x => x)
                .ToList();

            string varsayilanSecim = aktifDonem != null && tumDonemSecenekleri.Contains($"{aktifDonem.AkademikYil}|{aktifDonem.Donem}")
                ? $"{aktifDonem.AkademikYil}|{aktifDonem.Donem}"
                : (tumDonemSecenekleri.FirstOrDefault() ?? "TUMU");

            string etkinDonemFiltresi = string.IsNullOrWhiteSpace(seciliDonem) ? varsayilanSecim : seciliDonem;

            var filtrelenmisDersler = etkinDonemFiltresi == "TUMU"
                ? dersler
                : dersler.Where(d => $"{d.AkademikYil}|{d.Donem}" == etkinDonemFiltresi).ToList();

            var aktifDonemBolumDersleri = aktifDonem != null
                ? dersler.Where(d => d.AkademikYil == aktifDonem.AkademikYil && d.Donem == aktifDonem.Donem).ToList()
                : dersler;

            var raporDurumLoglari = await _context.DenetimKayitlari
                .Where(d => d.IslemTuru.StartsWith("RAPOR_DURUM_") || d.IslemTuru.StartsWith("SinavRaporDurum_"))
                .OrderByDescending(d => d.Tarih)
                .ToListAsync();

            var raporTalepLoglari = await _context.DenetimKayitlari
                .Where(d => d.IslemTuru.StartsWith("RAPOR_TALEP_"))
                .OrderByDescending(d => d.Tarih)
                .ToListAsync();

            var aktifBolumDersIds = aktifDonemBolumDersleri.Select(d => d.Id).ToList();
            var tumSinavlar = await _context.Sinavlar
                .Where(s => aktifBolumDersIds.Contains(s.DersId))
                .ToListAsync();

            var bolumRaporDurumlari = new List<BolumDersRaporDurumItem>();
            foreach (var d in aktifDonemBolumDersleri.OrderBy(x => x.DersKodu))
            {
                var egitmenler = atamalar
                    .Where(a => a.DersId == d.Id && !a.YardimciMi && a.Kullanici != null)
                    .Select(a => a.Kullanici!.AdSoyad)
                    .ToList();
                string hocaMetni = egitmenler.Any() ? string.Join(", ", egitmenler) : "Atanmamış";

                var sonTalepLog = raporTalepLoglari.FirstOrDefault(l => l.IslemTuru == $"RAPOR_TALEP_{d.Id}");

                var dersinSinavlari = tumSinavlar.Where(s => s.DersId == d.Id).ToList();
                bool sinavRaporuEklendi = false;

                foreach (var sinav in dersinSinavlari)
                {
                    var sonSinavLog = raporDurumLoglari.FirstOrDefault(l => l.IslemTuru == $"SinavRaporDurum_{sinav.Id}");
                    if (sonSinavLog != null && !string.IsNullOrWhiteSpace(sonSinavLog.Aciklama))
                    {
                        string sDurum = sonSinavLog.Aciklama.Contains("RevizyonIstendi", StringComparison.OrdinalIgnoreCase)
                            ? "RevizyonIstendi"
                            : (sonSinavLog.Aciklama.Contains("Gonderildi", StringComparison.OrdinalIgnoreCase) ? "Gonderildi" : "Taslak");

                        bolumRaporDurumlari.Add(new BolumDersRaporDurumItem
                        {
                            DersId = d.Id,
                            DersKodu = d.DersKodu,
                            DersAdi = $"{d.DersAdi} [{sinav.Tur} Raporu]",
                            OgretimElemani = hocaMetni,
                            RaporDurumu = sDurum,
                            GonderimTarihi = sonSinavLog.Tarih,
                            SonTalepTarihi = sonTalepLog?.Tarih,
                            GonderilenSinavId = sinav.Id
                        });
                        sinavRaporuEklendi = true;
                    }
                }

                var sonRaporLog = raporDurumLoglari.FirstOrDefault(l => l.IslemTuru == $"RAPOR_DURUM_{d.Id}");
                string durum = "Taslak";
                DateTime? gonderimTarihi = null;

                if (sonRaporLog != null && !string.IsNullOrWhiteSpace(sonRaporLog.Aciklama))
                {
                    durum = sonRaporLog.Aciklama.Split('|')[0].Trim();
                    gonderimTarihi = sonRaporLog.Tarih;
                }

                if (!sinavRaporuEklendi || sonRaporLog != null)
                {
                    bolumRaporDurumlari.Add(new BolumDersRaporDurumItem
                    {
                        DersId = d.Id,
                        DersKodu = d.DersKodu,
                        DersAdi = sonRaporLog != null ? $"{d.DersAdi} [Dönem Sonu]" : d.DersAdi,
                        OgretimElemani = hocaMetni,
                        RaporDurumu = durum,
                        GonderimTarihi = gonderimTarihi,
                        SonTalepTarihi = sonTalepLog?.Tarih,
                        GonderilenSinavId = null
                    });
                }
            }

            var bekleyenHocaMap = new Dictionary<int, string>();
            var bekleyenLoglar = await _context.DenetimKayitlari
                .Where(dk => dk.IslemTuru.StartsWith("BOLOGNA_BEKLEYEN_HOCA_"))
                .ToListAsync();

            foreach (var bl in bekleyenLoglar)
            {
                string idStr = bl.IslemTuru.Replace("BOLOGNA_BEKLEYEN_HOCA_", "");
                if (int.TryParse(idStr, out int dId))
                {
                    bekleyenHocaMap[dId] = bl.Aciklama ?? string.Empty;
                }
            }

            var bekleyenTalepler = new List<DisFakulteTalepItem>();
            var talepLoglari = await _context.DenetimKayitlari
                .Where(dk => dk.IslemTuru == "DIS_FAKULTE_DERS_TALEBI" && dk.Aciklama != null && dk.Aciklama.StartsWith("BEKLIYOR|"))
                .OrderByDescending(dk => dk.Tarih)
                .ToListAsync();

            foreach (var t in talepLoglari)
            {
                var p = t.Aciklama!.Split('|');
                if (p.Length >= 8)
                {
                    bekleyenTalepler.Add(new DisFakulteTalepItem
                    {
                        LogId = t.Id,
                        KullaniciId = t.KullaniciId ?? "",
                        FakulteAdi = p[1],
                        BolumAdi = p[2],
                        DersKodu = p[3],
                        DersAdi = p[4],
                        Kredi = int.TryParse(p[5], out int kr) ? kr : 3,
                        Akts = int.TryParse(p[6], out int ak) ? ak : 5,
                        TalepEdenAdSoyad = p[7],
                        Tarih = t.Tarih
                    });
                }
            }

            var bolumKullaniciIdleri = tumKullanicilar
                .Where(k => k.BolumId == bolumId || k.Id == user.Id)
                .Select(k => k.Id)
                .Union(atamalar.Select(a => a.KullaniciId))
                .ToHashSet();

            var bolumDersRaporTurleri = dersIds
                .SelectMany(id => new[] { $"RAPOR_DURUM_{id}", $"RAPOR_TALEP_{id}" })
                .ToHashSet();

            var temelBolumLogSorgu = _context.DenetimKayitlari
                .Include(dk => dk.Kullanici)
                .Where(dk =>
                    !dk.IslemTuru.StartsWith("BOLOGNA_BEKLEYEN_HOCA_") &&
                    ((dk.KullaniciId != null && bolumKullaniciIdleri.Contains(dk.KullaniciId)) ||
                     bolumDersRaporTurleri.Contains(dk.IslemTuru)));

            var kendiIslemTurleri = await temelBolumLogSorgu
                .Select(dk => dk.IslemTuru)
                .Distinct()
                .OrderBy(x => x)
                .ToListAsync();

            var kendiLogSorgu = temelBolumLogSorgu.AsQueryable();

            if (!string.IsNullOrWhiteSpace(logIslemTuru))
                kendiLogSorgu = kendiLogSorgu.Where(dk => dk.IslemTuru == logIslemTuru);

            if (!string.IsNullOrWhiteSpace(logArama))
            {
                string q = logArama.Trim().ToLower();
                kendiLogSorgu = kendiLogSorgu.Where(dk =>
                    (dk.Aciklama != null && dk.Aciklama.ToLower().Contains(q)) ||
                    (dk.Kullanici != null && dk.Kullanici.AdSoyad.ToLower().Contains(q)));
            }

            int kendiToplamLog = await kendiLogSorgu.CountAsync();
            var siraliKendiLoglar = kendiLogSorgu.OrderByDescending(dk => dk.Tarih);
            var kendiLoglari = logTumunuGoster
                ? await siraliKendiLoglar.ToListAsync()
                : await siraliKendiLoglar.Take(30).ToListAsync();

            var model = new BolumYonetimViewModel
            {
                BolumAdi = bolum?.Ad ?? "Bölüm",
                AktifDonemEtiketi = varsayilanDonemAdi,
                BolognaUrl = hedefUrl,
                AktifSekme = bolognaGetir ? "bologna" : aktifSekme,
                Kullanicilar = kullaniciListesi,
                Dersler = filtrelenmisDersler,
                DonemSecenekleri = tumDonemSecenekleri,
                SeciliDonemFiltresi = etkinDonemFiltresi,
                Atamalar = atamalar,
                DersRaporDurumlari = bolumRaporDurumlari,
                BekleyenBolognaHocalari = bekleyenHocaMap,
                DisFakulteTalepleri = bekleyenTalepler,
                KendiLoglari = kendiLoglari,
                KendiIslemTurleri = kendiIslemTurleri,
                LogSeciliIslemTuru = logIslemTuru ?? string.Empty,
                LogAramaMetni = logArama ?? string.Empty,
                LogTumunuGoster = logTumunuGoster,
                KendiToplamLogSayisi = kendiToplamLog,
                BolognaOnizlemeAktif = bolognaGetir
            };

            if (bolognaGetir)
            {
                var (bolognaDersleri, canliMi, kaynakMesaji) = await BolognaVerisiCekAsync(hedefUrl);
                model.BolognaCanliMi = canliMi;
                model.BolognaKaynakMesaji = kaynakMesaji;

                _cache.Set(GetCacheKey(user.Id, bolumId.Value), bolognaDersleri, TimeSpan.FromMinutes(15));

                foreach (var bDers in bolognaDersleri)
                {
                    Donem hedefDonem = bDers.Yariyil % 2 == 0 ? Donem.Bahar : Donem.Guz;
                    var mevcut = dersler.FirstOrDefault(d =>
                        d.DersKodu == bDers.DersKodu &&
                        d.AkademikYil == yil &&
                        d.Donem == hedefDonem);

                    var yeniCiktiMetinleri = bDers.Ciktilar
                        .Select(c => c.Aciklama.Trim())
                        .Where(a => !string.IsNullOrWhiteSpace(a))
                        .ToList();

                    var eskiCiktiMetinleri = mevcut != null
                        ? mevcut.OgrenmeCiktilari
                            .Where(o => o.AktifMi && !string.IsNullOrWhiteSpace(o.Aciklama))
                            .Select(o => o.Aciklama.Trim())
                            .ToList()
                        : new List<string>();

                    var eslesenKullanici = KullaniciIsimleBul(tumKullanicilar, bDers.OgretimElemaniAdi);

                    model.BolognaKarsilastirma.Add(new BolognaKarsilastirmaItem
                    {
                        DersKodu = bDers.DersKodu,
                        YeniDersAdi = bDers.DersAdi,
                        EskiDersAdi = mevcut?.DersAdi ?? "-",
                        Yariyil = bDers.Yariyil,
                        HedefDonemEtiketi = $"{yil} ({hedefDonem})",
                        Akts = bDers.Akts,
                        OgretimElemaniAdi = string.IsNullOrWhiteSpace(bDers.OgretimElemaniAdi) ? "Bologna'da Belirtilmemiş" : bDers.OgretimElemaniAdi,
                        SistemdeEslestiMi = eslesenKullanici != null,
                        EslesenKullaniciAdi = eslesenKullanici?.AdSoyad ?? "",
                        YeniCiktilar = yeniCiktiMetinleri.Any()
                            ? string.Join(" | ", yeniCiktiMetinleri)
                            : "Çıktı ayrıştırılamadı (onay sonrası manuel eklenebilir)",
                        EskiCiktilar = eskiCiktiMetinleri.Any()
                            ? string.Join(" | ", eskiCiktiMetinleri)
                            : "-",
                        Durum = mevcut == null ? "Yeni" : "Güncel"
                    });
                }
            }

            return View(model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RaporTalepEt(int dersId, string? talepNotu)
        {
            var (yetkili, bolumId) = await GetYetkiliBolumAsync();
            if (yetkili == null || bolumId == null) return Forbid();

            var ders = await _context.Dersler
                .Include(d => d.Bolum)
                .FirstOrDefaultAsync(d => d.Id == dersId && d.BolumId == bolumId);

            if (ders == null) return Forbid();

            string aciklama = string.IsNullOrWhiteSpace(talepNotu)
                ? $"{ders.DersKodu} - {ders.DersAdi} ({ders.Bolum?.Ad ?? "-"}) dersi için Bölüm Başkanlığı tarafından değerlendirme raporu talep edildi."
                : $"{ders.DersKodu} - {ders.DersAdi} ({ders.Bolum?.Ad ?? "-"}) dersi için Bölüm Başkanlığı rapor talebi: {talepNotu.Trim()}";

            _context.DenetimKayitlari.Add(new DenetimKaydi
            {
                KullaniciId = yetkili.Id,
                IslemTuru = $"RAPOR_TALEP_{dersId}",
                Aciklama = aciklama,
                Tarih = DateTime.Now
            });
            await _context.SaveChangesAsync();

            TempData["Basari"] = $"{ders.DersKodu} dersi için rapor talebi öğretim elemanına iletildi.";
            return RedirectToAction(nameof(Index), new { aktifSekme = "raporlar" });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RaporRevizyonIste(int dersId, int? sinavId, string? revizyonNotu)
        {
            var (yetkili, bolumId) = await GetYetkiliBolumAsync();
            if (yetkili == null || bolumId == null) return Forbid();

            var ders = await _context.Dersler
                .Include(d => d.Bolum)
                .FirstOrDefaultAsync(d => d.Id == dersId && d.BolumId == bolumId);

            if (ders == null) return Forbid();

            string islemKodu = sinavId.HasValue
                ? $"SinavRaporDurum_{sinavId.Value}"
                : $"RAPOR_DURUM_{dersId}";

            string aciklama = string.IsNullOrWhiteSpace(revizyonNotu)
                ? $"RevizyonIstendi | {ders.DersKodu} - {ders.DersAdi} raporu için Bölüm Başkanlığı tarafından revizyon istendi."
                : $"RevizyonIstendi | {ders.DersKodu} - {ders.DersAdi} revizyon notu: {revizyonNotu.Trim()}";

            _context.DenetimKayitlari.Add(new DenetimKaydi
            {
                KullaniciId = yetkili.Id,
                IslemTuru = islemKodu,
                Aciklama = aciklama,
                Tarih = DateTime.Now
            });
            await _context.SaveChangesAsync();

            TempData["Basari"] = $"{ders.DersKodu} dersi raporu için revizyon talebi gönderildi.";
            return RedirectToAction(nameof(Index), new { aktifSekme = "raporlar" });
        }

        [HttpGet]
        public async Task<IActionResult> KendiLoglariPdf(string? logArama = null, string? logIslemTuru = null)
        {
            var (user, bolumId) = await GetYetkiliBolumAsync();
            if (user == null || bolumId == null) return Forbid();

            var dersIds = await _context.Dersler
                .Where(d => d.BolumId == bolumId)
                .Select(d => d.Id)
                .ToListAsync();

            var bolumKullaniciIdleri = await _userManager.Users
                .Where(k => k.BolumId == bolumId || k.Id == user.Id)
                .Select(k => k.Id)
                .ToListAsync();

            var atananIds = await _context.DersEgitmenler
                .Where(de => dersIds.Contains(de.DersId))
                .Select(de => de.KullaniciId)
                .ToListAsync();

            var yetkiliKullaniciSet = bolumKullaniciIdleri.Union(atananIds).ToHashSet();
            var bolumDersRaporTurleri = dersIds
                .SelectMany(id => new[] { $"RAPOR_DURUM_{id}", $"RAPOR_TALEP_{id}" })
                .ToHashSet();

            var sorgu = _context.DenetimKayitlari
                .Include(dk => dk.Kullanici)
                .Where(dk =>
                    !dk.IslemTuru.StartsWith("BOLOGNA_BEKLEYEN_HOCA_") &&
                    ((dk.KullaniciId != null && yetkiliKullaniciSet.Contains(dk.KullaniciId)) ||
                     bolumDersRaporTurleri.Contains(dk.IslemTuru)))
                .AsQueryable();

            if (!string.IsNullOrWhiteSpace(logIslemTuru))
                sorgu = sorgu.Where(dk => dk.IslemTuru == logIslemTuru);

            if (!string.IsNullOrWhiteSpace(logArama))
            {
                string q = logArama.Trim().ToLower();
                sorgu = sorgu.Where(dk =>
                    (dk.Aciklama != null && dk.Aciklama.ToLower().Contains(q)) ||
                    (dk.Kullanici != null && dk.Kullanici.AdSoyad.ToLower().Contains(q)));
            }

            var kayitlar = await sorgu.OrderByDescending(dk => dk.Tarih).ToListAsync();
            var pdfBytes = LoglarPdfOlustur(kayitlar, user.AdSoyad, logIslemTuru, logArama);
            return File(pdfBytes, "application/pdf", $"BolumBaskanligi_IslemKayitlari_{DateTime.Now:yyyyMMdd_HHmm}.pdf");
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DisFakulteTalepIslem(int logId, bool onayla)
        {
            var (yetkili, bolumId) = await GetYetkiliBolumAsync();
            if (yetkili == null || bolumId == null) return Forbid();

            var kayit = await _context.DenetimKayitlari.FindAsync(logId);
            if (kayit == null || string.IsNullOrWhiteSpace(kayit.Aciklama) || !kayit.Aciklama.StartsWith("BEKLIYOR|"))
            {
                TempData["Hata"] = "Talep kaydı bulunamadı veya daha önce işleme alınmış.";
                return RedirectToAction(nameof(Index), new { aktifSekme = "dersler" });
            }

            var p = kayit.Aciklama.Split('|');
            if (p.Length < 8) return BadRequest();

            string fakulteAdi = p[1];
            string bolumAdi = p[2];
            string dersKodu = p[3];
            string dersAdi = p[4];
            int kredi = int.TryParse(p[5], out int kr) ? kr : 3;
            int akts = int.TryParse(p[6], out int ak) ? ak : 5;

            if (onayla)
            {
                var aktifDonem = await _context.AkademikDonemler.FirstOrDefaultAsync(ad => ad.AktifMi && !ad.ArsivlendiMi);
                string yil = aktifDonem?.AkademikYil ?? "2026-2027";
                Donem donem = aktifDonem?.Donem ?? Donem.Guz;

                var mevcutDers = await _context.Dersler.FirstOrDefaultAsync(d =>
                    d.DersKodu == dersKodu && d.AkademikYil == yil && d.Donem == donem);

                if (mevcutDers == null)
                {
                    mevcutDers = new Ders
                    {
                        DersKodu = dersKodu,
                        DersAdi = $"{dersAdi} ({fakulteAdi} - {bolumAdi})",
                        AkademikYil = yil,
                        Donem = donem,
                        Yariyil = donem == Donem.Bahar ? 2 : 1,
                        Kredi = kredi,
                        Akts = akts,
                        BolumId = bolumId,
                        AkademikDonemId = aktifDonem?.Id
                    };
                    _context.Dersler.Add(mevcutDers);
                    await _context.SaveChangesAsync();
                }

                if (!string.IsNullOrWhiteSpace(kayit.KullaniciId))
                {
                    bool zatenAtanmis = await _context.DersEgitmenler.AnyAsync(de =>
                        de.DersId == mevcutDers.Id && de.KullaniciId == kayit.KullaniciId);
                    if (!zatenAtanmis)
                    {
                        _context.DersEgitmenler.Add(new DersEgitmen
                        {
                            DersId = mevcutDers.Id,
                            KullaniciId = kayit.KullaniciId,
                            YardimciMi = false,
                            AtamaTarihi = DateTime.Now
                        });
                    }
                }

                kayit.Aciklama = "ONAYLANDI|" + string.Join("|", p.Skip(1));
                _context.DenetimKayitlari.Add(new DenetimKaydi
                {
                    KullaniciId = yetkili.Id,
                    IslemTuru = "DisFakulteDersOnay",
                    Aciklama = $"{dersKodu} - {dersAdi} ({fakulteAdi}) dış fakülte ders talebi onaylandı ve öğretim üyesine atandı."
                });
                TempData["Basari"] = $"{dersKodu} dış fakülte ders talebi onaylandı.";
            }
            else
            {
                kayit.Aciklama = "REDDEDILDI|" + string.Join("|", p.Skip(1));
                TempData["Basari"] = $"{dersKodu} dış fakülte ders talebi reddedildi.";
            }

            await _context.SaveChangesAsync();
            return RedirectToAction(nameof(Index), new { aktifSekme = "dersler" });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> KullaniciOnayla(string targetUserId, string rol, string? geciciSifre)
        {
            var (yetkili, bolumId) = await GetYetkiliBolumAsync();
            if (yetkili == null || bolumId == null)
                return Forbid();

            string[] izinliRoller = { "OgretimUyesi", "YardimciOgretimElemani", "BolumBaskani" };
            if (!izinliRoller.Contains(rol))
            {
                TempData["Hata"] = "Geçersiz rol seçimi.";
                return RedirectToAction(nameof(Index), new { aktifSekme = "kullanicilar" });
            }

            var hedef = await _userManager.FindByIdAsync(targetUserId);
            if (hedef == null)
                return NotFound();

            var eskiRoller = await _userManager.GetRolesAsync(hedef);

            if (eskiRoller.Count == 0 && string.IsNullOrWhiteSpace(geciciSifre))
            {
                TempData["Hata"] = "İlk kez onaylanan kullanıcı için geçici şifre tanımlanması zorunludur.";
                return RedirectToAction(nameof(Index), new { aktifSekme = "kullanicilar" });
            }

            await _userManager.RemoveFromRolesAsync(hedef, eskiRoller);
            await _userManager.AddToRoleAsync(hedef, rol);

            hedef.BolumId = bolumId;

            if (!string.IsNullOrWhiteSpace(geciciSifre))
            {
                var token = await _userManager.GeneratePasswordResetTokenAsync(hedef);
                var sifreSonuc = await _userManager.ResetPasswordAsync(hedef, token, geciciSifre.Trim());
                if (!sifreSonuc.Succeeded)
                {
                    TempData["Hata"] = string.Join(", ", sifreSonuc.Errors.Select(e => e.Description));
                    return RedirectToAction(nameof(Index), new { aktifSekme = "kullanicilar" });
                }

                hedef.SifreDegistirmeli = true;
            }

            await _userManager.UpdateAsync(hedef);

            var bekleyenBolognaKayitlari = await _context.DenetimKayitlari
                .Where(dk => dk.IslemTuru.StartsWith("BOLOGNA_BEKLEYEN_HOCA_"))
                .ToListAsync();

            int otomatikBaglananDers = 0;
            foreach (var bk in bekleyenBolognaKayitlari)
            {
                if (KullaniciIsimleBul(new List<ApplicationUser> { hedef }, bk.Aciklama) != null)
                {
                    string idStr = bk.IslemTuru.Replace("BOLOGNA_BEKLEYEN_HOCA_", "");
                    if (int.TryParse(idStr, out int dId))
                    {
                        bool varMi = await _context.DersEgitmenler.AnyAsync(de => de.DersId == dId && de.KullaniciId == hedef.Id);
                        if (!varMi)
                        {
                            _context.DersEgitmenler.Add(new DersEgitmen
                            {
                                DersId = dId,
                                KullaniciId = hedef.Id,
                                YardimciMi = false,
                                AtamaTarihi = DateTime.Now
                            });
                            otomatikBaglananDers++;
                        }
                        _context.DenetimKayitlari.Remove(bk);
                    }
                }
            }

            _context.DenetimKayitlari.Add(new DenetimKaydi
            {
                KullaniciId = yetkili.Id,
                IslemTuru = "RolAtama",
                Aciklama = $"{hedef.AdSoyad} ({hedef.Email}) kullanıcısına {rol} rolü atandı." +
                           (otomatikBaglananDers > 0 ? $" Bologna eşleşmesiyle {otomatikBaglananDers} ders otomatik bağlandı." : "")
            });
            await _context.SaveChangesAsync();

            TempData["Basari"] = otomatikBaglananDers > 0
                ? $"{hedef.AdSoyad} için rol güncellendi ve Bologna'daki {otomatikBaglananDers} dersi otomatik atandı."
                : $"{hedef.AdSoyad} için rol güncellendi.";
            return RedirectToAction(nameof(Index), new { aktifSekme = "kullanicilar" });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> KullaniciSil(string targetUserId)
        {
            var (yetkili, bolumId) = await GetYetkiliBolumAsync();
            if (yetkili == null || bolumId == null)
                return Forbid();

            if (yetkili.Id == targetUserId)
            {
                TempData["Hata"] = "Kendi hesabınızı silemezsiniz.";
                return RedirectToAction(nameof(Index), new { aktifSekme = "kullanicilar" });
            }

            var hedef = await _userManager.FindByIdAsync(targetUserId);
            if (hedef == null)
            {
                TempData["Hata"] = "Silinecek kullanıcı bulunamadı.";
                return RedirectToAction(nameof(Index), new { aktifSekme = "kullanicilar" });
            }

            var hedefRoller = await _userManager.GetRolesAsync(hedef);
            if (hedefRoller.Count > 0 && hedef.BolumId != bolumId)
                return Forbid();

            var atamalar = await _context.DersEgitmenler
                .Where(de => de.KullaniciId == hedef.Id)
                .ToListAsync();
            if (atamalar.Any())
                _context.DersEgitmenler.RemoveRange(atamalar);

            var eskiLoglar = await _context.DenetimKayitlari
                .Where(dk => dk.KullaniciId == hedef.Id)
                .ToListAsync();
            foreach (var log in eskiLoglar)
                log.KullaniciId = null;

            await _context.SaveChangesAsync();

            string silinenBilgi = $"{hedef.AdSoyad} ({hedef.Email})";
            var sonuc = await _userManager.DeleteAsync(hedef);
            if (!sonuc.Succeeded)
            {
                TempData["Hata"] = string.Join(", ", sonuc.Errors.Select(e => e.Description));
                return RedirectToAction(nameof(Index), new { aktifSekme = "kullanicilar" });
            }

            _context.DenetimKayitlari.Add(new DenetimKaydi
            {
                KullaniciId = yetkili.Id,
                IslemTuru = "KullaniciSilme",
                Aciklama = $"{silinenBilgi} kullanıcısı Bölüm Başkanlığı tarafından sistemden silindi."
            });
            await _context.SaveChangesAsync();

            TempData["Basari"] = $"{silinenBilgi} kullanıcısı silindi.";
            return RedirectToAction(nameof(Index), new { aktifSekme = "kullanicilar" });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> EgitmenAta(int dersId, string egitmenId, bool yardimciMi)
        {
            var (yetkili, bolumId) = await GetYetkiliBolumAsync();
            if (yetkili == null || bolumId == null)
                return Forbid();

            var ders = await _context.Dersler.FirstOrDefaultAsync(d => d.Id == dersId && d.BolumId == bolumId);
            if (ders == null)
                return Forbid();

            bool bolognaHocasiVar = await _context.DenetimKayitlari
                .AnyAsync(dk => dk.IslemTuru == $"BOLOGNA_BEKLEYEN_HOCA_{dersId}");

            if (bolognaHocasiVar && !yardimciMi)
            {
                TempData["Hata"] = "Bu dersin sorumlu öğretim elemanı Bologna bilgi paketinde tanımlıdır; elle sorumlu ataması yapılamaz.";
                return RedirectToAction(nameof(Index), new { aktifSekme = "dersler" });
            }

            var mevcut = await _context.DersEgitmenler
                .FirstOrDefaultAsync(de => de.DersId == dersId && de.KullaniciId == egitmenId);

            if (mevcut == null)
            {
                _context.DersEgitmenler.Add(new DersEgitmen
                {
                    DersId = dersId,
                    KullaniciId = egitmenId,
                    YardimciMi = yardimciMi,
                    AtamaTarihi = DateTime.Now
                });
            }
            else
            {
                mevcut.YardimciMi = yardimciMi;
            }

            _context.DenetimKayitlari.Add(new DenetimKaydi
            {
                KullaniciId = yetkili.Id,
                IslemTuru = "EgitmenAtama",
                Aciklama = $"{ders.DersKodu} dersine eğitmen atandı (Yardımcı: {yardimciMi})."
            });
            await _context.SaveChangesAsync();

            TempData["Basari"] = "Eğitmen ataması kaydedildi.";
            return RedirectToAction(nameof(Index), new { aktifSekme = "dersler" });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> EgitmenKaldir(int dersId, string egitmenId)
        {
            var (yetkili, bolumId) = await GetYetkiliBolumAsync();
            if (yetkili == null || bolumId == null)
                return Forbid();

            var ders = await _context.Dersler.FirstOrDefaultAsync(d => d.Id == dersId && d.BolumId == bolumId);
            if (ders == null)
                return Forbid();

            var kayit = await _context.DersEgitmenler
                .FirstOrDefaultAsync(de => de.DersId == dersId && de.KullaniciId == egitmenId);

            if (kayit != null)
            {
                _context.DersEgitmenler.Remove(kayit);
                _context.DenetimKayitlari.Add(new DenetimKaydi
                {
                    KullaniciId = yetkili.Id,
                    IslemTuru = "EgitmenKaldirma",
                    Aciklama = $"{ders.DersKodu} dersinden eğitmen yetkisi kaldırıldı."
                });
                await _context.SaveChangesAsync();
            }

            TempData["Basari"] = "Eğitmen ataması kaldırıldı.";
            return RedirectToAction(nameof(Index), new { aktifSekme = "dersler" });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> BolognaOnayla(string? bolognaUrl)
        {
            var (yetkili, bolumId) = await GetYetkiliBolumAsync();
            if (yetkili == null || bolumId == null)
                return Forbid();

            try
            {
                if (!_cache.TryGetValue(GetCacheKey(yetkili.Id, bolumId.Value), out List<BolognaKaynakDers>? bolognaDersleri) ||
                    bolognaDersleri == null ||
                    !bolognaDersleri.Any())
                {
                    var hedefUrl = string.IsNullOrWhiteSpace(bolognaUrl) ? VarsayilanBolognaUrl : bolognaUrl.Trim();
                    (bolognaDersleri, _, _) = await BolognaVerisiCekAsync(hedefUrl);
                }

                if (bolognaDersleri == null || !bolognaDersleri.Any())
                {
                    TempData["Hata"] = "Aktarılacak Bologna dersi bulunamadı.";
                    return RedirectToAction(nameof(Index), new { aktifSekme = "bologna" });
                }

                using var transaction = await _context.Database.BeginTransactionAsync();

                var aktifDonem = await _context.AkademikDonemler
                    .FirstOrDefaultAsync(ad => ad.AktifMi && !ad.ArsivlendiMi);
                string yil = aktifDonem?.AkademikYil ?? "2026-2027";

                var yilDonemleri = await _context.AkademikDonemler
                    .Where(ad => ad.AkademikYil == yil)
                    .ToListAsync();

                var tumKullanicilar = await _userManager.Users.ToListAsync();

                int otomatikAtananHocaSayisi = 0;
                int kayitBekleyenHocaSayisi = 0;
                int yeniEklenenDersSayisi = 0;
                int guncellenenDersSayisi = 0;

                foreach (var bDers in bolognaDersleri)
                {
                    Donem donem = bDers.Yariyil % 2 == 0 ? Donem.Bahar : Donem.Guz;
                    var hedefAkademikDonemId = yilDonemleri.FirstOrDefault(ad => ad.Donem == donem)?.Id
                                               ?? (aktifDonem?.Donem == donem ? aktifDonem.Id : (int?)null);

                    var ders = await _context.Dersler
                        .Include(d => d.OgrenmeCiktilari)
                        .FirstOrDefaultAsync(d =>
                            d.BolumId == bolumId &&
                            d.DersKodu == bDers.DersKodu &&
                            d.AkademikYil == yil &&
                            d.Donem == donem);

                    if (ders == null)
                    {
                        ders = new Ders
                        {
                            DersKodu = bDers.DersKodu,
                            DersAdi = bDers.DersAdi,
                            AkademikYil = yil,
                            Donem = donem,
                            Yariyil = bDers.Yariyil,
                            Akts = bDers.Akts,
                            BolumId = bolumId,
                            AkademikDonemId = hedefAkademikDonemId
                        };
                        _context.Dersler.Add(ders);
                        await _context.SaveChangesAsync();
                        yeniEklenenDersSayisi++;
                    }
                    else
                    {
                        ders.DersAdi = bDers.DersAdi;
                        ders.Yariyil = bDers.Yariyil;
                        ders.Akts = bDers.Akts;
                        ders.BolumId = bolumId;
                        if (hedefAkademikDonemId.HasValue)
                            ders.AkademikDonemId = hedefAkademikDonemId;
                        guncellenenDersSayisi++;
                    }

                    string bekleyenTur = $"BOLOGNA_BEKLEYEN_HOCA_{ders.Id}";
                    var mevcutBekleyen = await _context.DenetimKayitlari
                        .FirstOrDefaultAsync(dk => dk.IslemTuru == bekleyenTur);

                    var eslesenKullanici = KullaniciIsimleBul(tumKullanicilar, bDers.OgretimElemaniAdi);
                    if (eslesenKullanici != null)
                    {
                        bool zatenAtanmis = await _context.DersEgitmenler.AnyAsync(de =>
                            de.DersId == ders.Id && de.KullaniciId == eslesenKullanici.Id);
                        if (!zatenAtanmis)
                        {
                            _context.DersEgitmenler.Add(new DersEgitmen
                            {
                                DersId = ders.Id,
                                KullaniciId = eslesenKullanici.Id,
                                YardimciMi = false,
                                AtamaTarihi = DateTime.Now
                            });
                            otomatikAtananHocaSayisi++;
                        }
                        if (mevcutBekleyen != null)
                        {
                            _context.DenetimKayitlari.Remove(mevcutBekleyen);
                        }
                    }
                    else if (!string.IsNullOrWhiteSpace(bDers.OgretimElemaniAdi))
                    {
                        if (mevcutBekleyen == null)
                        {
                            _context.DenetimKayitlari.Add(new DenetimKaydi
                            {
                                KullaniciId = yetkili.Id,
                                IslemTuru = bekleyenTur,
                                Aciklama = bDers.OgretimElemaniAdi.Trim(),
                                Tarih = DateTime.Now
                            });
                        }
                        else
                        {
                            mevcutBekleyen.Aciklama = bDers.OgretimElemaniAdi.Trim();
                        }
                        kayitBekleyenHocaSayisi++;
                    }

                    var pasifCiktilar = ders.OgrenmeCiktilari.Where(o => !o.AktifMi).ToList();
                    if (pasifCiktilar.Any())
                    {
                        _context.OgrenmeCiktilari.RemoveRange(pasifCiktilar);
                    }

                    var mevcutAktifCiktilar = ders.OgrenmeCiktilari.Where(o => o.AktifMi).ToList();

                    foreach (var eskiAktif in mevcutAktifCiktilar)
                    {
                        var eslesenYeni = bDers.Ciktilar.FirstOrDefault(c =>
                            c.Kod.Equals(eskiAktif.Kod, StringComparison.OrdinalIgnoreCase) &&
                            c.Aciklama.Trim() == eskiAktif.Aciklama.Trim());

                        if (eslesenYeni == null)
                        {
                            eskiAktif.AktifMi = false;
                        }
                    }

                    foreach (var c in bDers.Ciktilar)
                    {
                        string temizAciklama = c.Aciklama.Trim();
                        var ayniAktif = mevcutAktifCiktilar.FirstOrDefault(o =>
                            o.Kod.Equals(c.Kod, StringComparison.OrdinalIgnoreCase) &&
                            o.AktifMi &&
                            o.Aciklama.Trim() == temizAciklama);

                        if (ayniAktif == null)
                        {
                            var oncekiVersiyon = mevcutAktifCiktilar
                                .Where(o => o.Kod.Equals(c.Kod, StringComparison.OrdinalIgnoreCase))
                                .Select(o => o.Versiyon)
                                .DefaultIfEmpty(0)
                                .Max();

                            _context.OgrenmeCiktilari.Add(new OgrenmeCiktisi
                            {
                                DersId = ders.Id,
                                Kod = c.Kod,
                                Aciklama = temizAciklama,
                                Versiyon = oncekiVersiyon + 1,
                                AktifMi = true
                            });
                        }
                    }
                }

                _context.DenetimKayitlari.Add(new DenetimKaydi
                {
                    KullaniciId = yetkili.Id,
                    IslemTuru = "BolognaAktarim",
                    Aciklama = $"Bologna'dan {bolognaDersleri.Count} ders ({yil}) onaylanarak aktarıldı ({yeniEklenenDersSayisi} yeni, {guncellenenDersSayisi} güncel; {otomatikAtananHocaSayisi} doğrudan atandı, {kayitBekleyenHocaSayisi} kayıt bekliyor)."
                });

                await _context.SaveChangesAsync();
                await transaction.CommitAsync();

                _cache.Remove(GetCacheKey(yetkili.Id, bolumId.Value));

                TempData["Basari"] = $"{bolognaDersleri.Count} ders ({yil}) kaydedildi ({yeniEklenenDersSayisi} yeni eklendi, {guncellenenDersSayisi} güncellendi). {otomatikAtananHocaSayisi} derse öğretim elemanı doğrudan atandı; {kayitBekleyenHocaSayisi} dersin hocası kayıt olduğunda otomatik eşleşecek.";
                return RedirectToAction(nameof(Index), new { aktifSekme = "dersler", seciliDonem = "TUMU" });
            }
            catch (Exception ex)
            {
                TempData["Hata"] = $"Bologna dersleri kaydedilirken hata oluştu: {ex.InnerException?.Message ?? ex.Message}";
                return RedirectToAction(nameof(Index), new { aktifSekme = "bologna" });
            }
        }

        private static byte[] LoglarPdfOlustur(List<DenetimKaydi> kayitlar, string kullaniciAdSoyad, string? islemTuru, string? arama)
        {
            var satirlar = new List<string>
            {
                "SELCUK UNIVERSITESI TEKNOLOJI FAKULTESI",
                "BOLUM BASKANLIGI VE BOLUM ISLEM KAYITLARI RAPORU",
                $"Yetkili: {PdfTemizle(kullaniciAdSoyad)} | Tarih: {DateTime.Now:dd.MM.yyyy HH:mm} | Toplam: {kayitlar.Count}",
                $"Filtre: Islem={(string.IsNullOrWhiteSpace(islemTuru) ? "Tumu" : islemTuru)}, Arama={(string.IsNullOrWhiteSpace(arama) ? "-" : PdfTemizle(arama))}",
                new string('-', 95)
            };

            foreach (var k in kayitlar)
            {
                string kullanici = PdfTemizle(k.Kullanici?.AdSoyad ?? "Sistem");
                string tur = PdfTemizle(k.IslemTuru);
                string aciklama = PdfTemizle(k.Aciklama);
                string tam = $"{k.Tarih:dd.MM.yyyy HH:mm} | {kullanici} | [{tur}] {aciklama}";

                for (int i = 0; i < tam.Length; i += 95)
                {
                    int len = Math.Min(95, tam.Length - i);
                    satirlar.Add((i == 0 ? "" : "   ") + tam.Substring(i, len));
                }
            }

            if (kayitlar.Count == 0)
                satirlar.Add("Secili filtreye uygun islem kaydi bulunamadi.");

            const int sayfaBasinaSatir = 46;
            var sayfalar = satirlar
                .Select((s, idx) => new { s, idx })
                .GroupBy(x => x.idx / sayfaBasinaSatir)
                .Select(g => g.Select(x => x.s).ToList())
                .ToList();

            var objeler = new List<string>();
            int pageCount = sayfalar.Count;
            int firstPageObj = 3;
            int fontObj = firstPageObj + pageCount * 2;

            objeler.Add("<< /Type /Catalog /Pages 2 0 R >>");
            var kids = string.Join(" ", Enumerable.Range(0, pageCount).Select(i => $"{firstPageObj + i * 2} 0 R"));
            objeler.Add($"<< /Type /Pages /Kids [ {kids} ] /Count {pageCount} >>");

            for (int i = 0; i < pageCount; i++)
            {
                int pageObjId = firstPageObj + i * 2;
                int contentObjId = pageObjId + 1;
                objeler.Add($"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << /Font << /F1 {fontObj} 0 R >> >> /Contents {contentObjId} 0 R >>");

                var sb = new StringBuilder();
                sb.AppendLine("BT\n/F1 9 Tf\n36 804 Td\n15 TL");
                foreach (var line in sayfalar[i])
                {
                    string escaped = line.Replace("\\", "\\\\").Replace("(", "\\(").Replace(")", "\\)");
                    sb.AppendLine($"({escaped}) Tj\nT*");
                }
                sb.AppendLine($"(Sayfa {i + 1} / {pageCount}) Tj\nET");

                byte[] streamBytes = Encoding.ASCII.GetBytes(sb.ToString());
                objeler.Add($"<< /Length {streamBytes.Length} >>\nstream\n{sb}endstream");
            }

            objeler.Add("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>");

            using var ms = new MemoryStream();
            void WriteAscii(string text)
            {
                var b = Encoding.ASCII.GetBytes(text);
                ms.Write(b, 0, b.Length);
            }

            WriteAscii("%PDF-1.4\n");
            var offsets = new List<long> { 0 };
            for (int i = 0; i < objeler.Count; i++)
            {
                offsets.Add(ms.Position);
                WriteAscii($"{i + 1} 0 obj\n{objeler[i]}\nendobj\n");
            }

            long xrefPos = ms.Position;
            WriteAscii($"xref\n0 {objeler.Count + 1}\n0000000000 65535 f \n");
            for (int i = 1; i <= objeler.Count; i++)
                WriteAscii($"{offsets[i]:D10} 00000 n \n");

            WriteAscii($"trailer\n<< /Size {objeler.Count + 1} /Root 1 0 R >>\nstartxref\n{xrefPos}\n%%EOF");
            return ms.ToArray();
        }

        private static string PdfTemizle(string? metin)
        {
            if (string.IsNullOrWhiteSpace(metin)) return "-";
            return metin
                .Replace('ğ', 'g').Replace('Ğ', 'G')
                .Replace('ü', 'u').Replace('Ü', 'U')
                .Replace('ş', 's').Replace('Ş', 'S')
                .Replace('ı', 'i').Replace('İ', 'I')
                .Replace('ö', 'o').Replace('Ö', 'O')
                .Replace('ç', 'c').Replace('Ç', 'C');
        }

        private static ApplicationUser? KullaniciIsimleBul(List<ApplicationUser> kullanicilar, string? bolognaHocaAdi)
        {
            if (string.IsNullOrWhiteSpace(bolognaHocaAdi)) return null;

            string temizBologna = UnvanTemizle(bolognaHocaAdi);
            if (temizBologna.Length < 4) return null;

            return kullanicilar.FirstOrDefault(u =>
            {
                string temizUser = UnvanTemizle(u.AdSoyad);
                return !string.IsNullOrWhiteSpace(temizUser) &&
                       (temizUser.Equals(temizBologna, StringComparison.OrdinalIgnoreCase) ||
                        temizBologna.Contains(temizUser, StringComparison.OrdinalIgnoreCase) ||
                        temizUser.Contains(temizBologna, StringComparison.OrdinalIgnoreCase));
            });
        }

        private static string UnvanTemizle(string? ad)
        {
            if (string.IsNullOrWhiteSpace(ad)) return string.Empty;
            string s = Regex.Replace(ad, @"\b(Prof\.|Doç\.|Dr\.|Öğr\.|Gör\.|Arş\.|Üyesi|Yrd\.)\b", " ", RegexOptions.IgnoreCase);
            s = s.Replace(".", " ").Replace(",", " ");
            return Regex.Replace(s, @"\s+", " ").Trim().ToLower(new CultureInfo("tr-TR"));
        }

        private static async Task<(List<BolognaKaynakDers> dersler, bool canliMi, string mesaj)> BolognaVerisiCekAsync(string anaUrl)
        {
            try
            {
                var uri = new Uri(anaUrl);
                var baseUrl = $"{uri.Scheme}://{uri.Host}";

                var anaHtml = await _httpClient.GetStringAsync(anaUrl);
                var dersler = ListeTablosundanDersleriAyristir(anaHtml, baseUrl);

                if (!dersler.Any())
                    return (new List<BolognaKaynakDers>(), false, "Bologna ders tablosu okunamadı.");

                int ciktiBulunanDers = 0;
                int hocaBulunanDers = 0;
                using var semaphore = new SemaphoreSlim(6);

                var gorevler = dersler.Select(async d =>
                {
                    await semaphore.WaitAsync();
                    try
                    {
                        var detayHtml = await DersDetayHtmlGetirAsync(baseUrl, anaUrl, d);
                        bool detayDonemBulundu = false;

                        if (!string.IsNullOrWhiteSpace(detayHtml))
                        {
                            d.Ciktilar = DetayHtmlindenCiktilariAyristir(detayHtml);
                            d.OgretimElemaniAdi = DetayHtmlindenHocaAyristir(detayHtml);

                            var donemMatch = Regex.Match(
                                detayHtml,
                                @"Dönem\s*</th>.*?<tr[^>]*>\s*<td[^>]*>(.*?)</td>",
                                RegexOptions.Singleline | RegexOptions.IgnoreCase);

                            if (donemMatch.Success)
                            {
                                string donemMetni = Temizle(donemMatch.Groups[1].Value);
                                var sayiMatch = Regex.Match(donemMetni, @"\d+");
                                if (sayiMatch.Success && int.TryParse(sayiMatch.Value, out int dNo) && dNo is >= 1 and <= 8)
                                {
                                    d.Yariyil = dNo;
                                    detayDonemBulundu = true;
                                }
                            }
                        }

                        if (!detayDonemBulundu && d.DersKodu.Length >= 5 && char.IsDigit(d.DersKodu[4]))
                        {
                            int kodDonem = d.DersKodu[4] - '0';
                            if (kodDonem is >= 1 and <= 8)
                                d.Yariyil = kodDonem;
                        }

                        if (d.Ciktilar.Any())
                            Interlocked.Increment(ref ciktiBulunanDers);
                        if (!string.IsNullOrWhiteSpace(d.OgretimElemaniAdi))
                            Interlocked.Increment(ref hocaBulunanDers);
                    }
                    catch
                    {
                    }
                    finally
                    {
                        semaphore.Release();
                    }
                });

                await Task.WhenAll(gorevler);
                return (dersler, true, $"{dersler.Count} ders çekildi ({ciktiBulunanDers} derste çıktı, {hocaBulunanDers} derste öğretim elemanı bilgisi bulundu).");
            }
            catch (Exception ex)
            {
                return (new List<BolognaKaynakDers>(), false, $"Bağlantı hatası: {ex.Message}");
            }
        }

        private static string DetayHtmlindenHocaAyristir(string detayHtml)
        {
            if (string.IsNullOrWhiteSpace(detayHtml)) return string.Empty;

            var baslikMatch = Regex.Match(
                detayHtml,
                @"DERS\s*(?:ÖĞRETİM|OGRETIM)\s*(?:ÜYELERİ|UYELERI|ELEMANLARI|ELEMANI)",
                RegexOptions.IgnoreCase);

            if (!baslikMatch.Success) return string.Empty;

            var sonrakiHtml = detayHtml[(baslikMatch.Index + baslikMatch.Length)..];
            var tbodyMatch = Regex.Match(
                sonrakiHtml,
                @"<tbody[^>]*>(.*?)</tbody>",
                RegexOptions.Singleline | RegexOptions.IgnoreCase);

            if (!tbodyMatch.Success) return string.Empty;

            var hocalar = new List<string>();
            var satirlar = Regex.Matches(
                tbodyMatch.Groups[1].Value,
                @"<tr[^>]*>(.*?)</tr>",
                RegexOptions.Singleline | RegexOptions.IgnoreCase);

            foreach (Match tr in satirlar)
            {
                var hucreler = Regex.Matches(
                    tr.Groups[1].Value,
                    @"<td[^>]*>(.*?)</td>",
                    RegexOptions.Singleline | RegexOptions.IgnoreCase);

                if (hucreler.Count == 0) continue;

                string hamAd = Temizle(hucreler[^1].Groups[1].Value);
                if (!string.IsNullOrWhiteSpace(hamAd) &&
                    hamAd != "-" &&
                    !hamAd.Contains("Bulunmamaktadır", StringComparison.OrdinalIgnoreCase) &&
                    !hamAd.Contains("Belirtilmemiş", StringComparison.OrdinalIgnoreCase))
                {
                    if (!hocalar.Contains(hamAd, StringComparer.OrdinalIgnoreCase))
                        hocalar.Add(hamAd);
                }
            }

            return string.Join(", ", hocalar);
        }

        private static async Task<string?> DersDetayHtmlGetirAsync(string baseUrl, string refererUrl, BolognaKaynakDers ders)
        {
            if (string.IsNullOrWhiteSpace(ders.BolognaDersId))
                return null;

            var detayUrl = $"{baseUrl}/ajax/ajax_course_details.php?hash={Uri.EscapeDataString(ders.BolognaDersId)}";

            for (int deneme = 0; deneme < 2; deneme++)
            {
                try
                {
                    using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(12));
                    using var req = new HttpRequestMessage(HttpMethod.Get, detayUrl);
                    req.Headers.Referrer = new Uri(refererUrl);
                    req.Headers.Add("X-Requested-With", "XMLHttpRequest");

                    using var resp = await _httpClient.SendAsync(req, cts.Token);
                    if (resp.IsSuccessStatusCode)
                    {
                        var icerik = await resp.Content.ReadAsStringAsync(cts.Token);
                        if (!string.IsNullOrWhiteSpace(icerik) && icerik.Length > 100)
                            return icerik;
                    }
                }
                catch
                {
                    await Task.Delay(200 * (deneme + 1));
                }
            }

            return null;
        }

        private static List<BolognaKaynakDers> ListeTablosundanDersleriAyristir(string html, string baseUrl)
        {
            var sonuc = new List<BolognaKaynakDers>();

            var sinifBloklari = Regex.Matches(
                html,
                @"<div\s+class\s*=\s*[""']card\s+mb-4\b[^""']*[""'][^>]*>(.*?)</div>\s*</div>\s*</div>",
                RegexOptions.Singleline | RegexOptions.IgnoreCase);

            foreach (Match sinifMatch in sinifBloklari)
            {
                string sinifHtml = sinifMatch.Groups[1].Value;

                var sinifNoMatch = Regex.Match(sinifHtml, @"(\d+)\.\s*Sınıf", RegexOptions.IgnoreCase);
                int sinifNo = sinifNoMatch.Success && int.TryParse(sinifNoMatch.Groups[1].Value, out int sNo)
                    ? sNo
                    : 1;

                var donemBolumleri = Regex.Matches(
                    sinifHtml,
                    @"(Güz|Bahar)\s*Dönemi.*?<tbody[^>]*>(.*?)</tbody>",
                    RegexOptions.Singleline | RegexOptions.IgnoreCase);

                foreach (Match bolum in donemBolumleri)
                {
                    string donemTuru = bolum.Groups[1].Value.Trim();
                    string tbodyHtml = bolum.Groups[2].Value;

                    int yariyil = donemTuru.Equals("Bahar", StringComparison.OrdinalIgnoreCase)
                        ? (sinifNo - 1) * 2 + 2
                        : (sinifNo - 1) * 2 + 1;

                    var satirlar = Regex.Matches(tbodyHtml, @"<tr[^>]*>(.*?)</tr>", RegexOptions.Singleline | RegexOptions.IgnoreCase);
                    foreach (Match tr in satirlar)
                    {
                        var hucreler = Regex.Matches(tr.Groups[1].Value, @"<td[^>]*>(.*?)</td>", RegexOptions.Singleline | RegexOptions.IgnoreCase)
                            .Select(td => td.Groups[1].Value)
                            .ToList();

                        if (hucreler.Count < 4)
                            continue;

                        string kod = Temizle(hucreler[0]).Replace(" ", "").ToUpperInvariant();
                        string dersAdi = Temizle(hucreler[1]);

                        if (string.IsNullOrWhiteSpace(kod) || string.IsNullOrWhiteSpace(dersAdi))
                            continue;

                        if (sonuc.Any(s => s.DersKodu == kod && s.Yariyil == yariyil))
                            continue;

                        var hashMatch = Regex.Match(
                            hucreler[1],
                            @"data-hash\s*=\s*[""']([^""']+)[""']",
                            RegexOptions.IgnoreCase);
                        string hashId = hashMatch.Success ? hashMatch.Groups[1].Value.Trim() : string.Empty;

                        string aktsMetni = Temizle(hucreler[3]).Replace(",", ".");
                        int akts = int.TryParse(aktsMetni, NumberStyles.Any, CultureInfo.InvariantCulture, out int parsedAkts) && parsedAkts > 0
                            ? parsedAkts
                            : 5;

                        sonuc.Add(new BolognaKaynakDers
                        {
                            DersKodu = kod,
                            DersAdi = dersAdi,
                            Yariyil = yariyil,
                            Akts = akts,
                            BolognaDersId = hashId,
                            DetayUrl = !string.IsNullOrWhiteSpace(hashId)
                                ? $"{baseUrl}/ajax/ajax_course_details.php?hash={Uri.EscapeDataString(hashId)}"
                                : string.Empty
                        });
                    }
                }
            }

            return sonuc;
        }

        private static List<BolognaCiktiItem> DetayHtmlindenCiktilariAyristir(string detayHtml)
        {
            var ciktilar = new List<BolognaCiktiItem>();
            if (string.IsNullOrWhiteSpace(detayHtml))
                return ciktilar;

            var baslikMatch = Regex.Match(
                detayHtml,
                @"DERS\s*(?:ÖĞRENİM|OGRENIM)\s*(?:ÇIKTILARI|CIKTILARI)",
                RegexOptions.IgnoreCase);

            if (!baslikMatch.Success)
                return ciktilar;

            var sonrakiHtml = detayHtml[(baslikMatch.Index + baslikMatch.Length)..];
            var tbodyMatch = Regex.Match(
                sonrakiHtml,
                @"<tbody[^>]*>(.*?)</tbody>",
                RegexOptions.Singleline | RegexOptions.IgnoreCase);

            if (!tbodyMatch.Success)
                return ciktilar;

            var satirMatches = Regex.Matches(
                tbodyMatch.Groups[1].Value,
                @"<tr[^>]*>(.*?)</tr>",
                RegexOptions.Singleline | RegexOptions.IgnoreCase);

            foreach (Match satir in satirMatches)
            {
                var hucreMatches = Regex.Matches(
                    satir.Groups[1].Value,
                    @"<td[^>]*>(.*?)</td>",
                    RegexOptions.Singleline | RegexOptions.IgnoreCase);

                if (hucreMatches.Count < 2)
                    continue;

                string noMetni = Temizle(hucreMatches[0].Groups[1].Value);
                string metin = Temizle(hucreMatches[1].Groups[1].Value);

                if (string.IsNullOrWhiteSpace(metin) ||
                    metin == "-" ||
                    metin.Contains("Öğrenim Çıktısı Bulunmamaktadır", StringComparison.OrdinalIgnoreCase) ||
                    metin.Contains("Ogrenim Ciktisi Bulunmamaktadir", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                string kod = int.TryParse(noMetni, out int no)
                    ? $"ÖÇ{no}"
                    : (!string.IsNullOrWhiteSpace(noMetni) ? noMetni : $"ÖÇ{ciktilar.Count + 1}");

                if (!ciktilar.Any(x =>
                    x.Kod.Equals(kod, StringComparison.OrdinalIgnoreCase) &&
                    x.Aciklama.Equals(metin, StringComparison.OrdinalIgnoreCase)))
                {
                    ciktilar.Add(new BolognaCiktiItem
                    {
                        Kod = kod,
                        Aciklama = metin
                    });
                }
            }

            return ciktilar;
        }

        private static string Temizle(string htmlParcasi)
        {
            var etiketSiz = Regex.Replace(htmlParcasi, @"<[^>]+>", " ");
            var cozulmus = WebUtility.HtmlDecode(etiketSiz);
            return Regex.Replace(cozulmus, @"\s+", " ").Trim();
        }
    }

    public class BolumYonetimViewModel
    {
        public string BolumAdi { get; set; } = string.Empty;
        public string AktifDonemEtiketi { get; set; } = string.Empty;
        public string BolognaUrl { get; set; } = string.Empty;
        public string AktifSekme { get; set; } = "bologna";
        public bool BolognaCanliMi { get; set; }
        public string BolognaKaynakMesaji { get; set; } = string.Empty;
        public List<KullaniciRolItem> Kullanicilar { get; set; } = new();
        public List<Ders> Dersler { get; set; } = new();
        public List<string> DonemSecenekleri { get; set; } = new();
        public string SeciliDonemFiltresi { get; set; } = string.Empty;
        public List<DersEgitmen> Atamalar { get; set; } = new();
        public List<BolumDersRaporDurumItem> DersRaporDurumlari { get; set; } = new();
        public Dictionary<int, string> BekleyenBolognaHocalari { get; set; } = new();
        public List<DisFakulteTalepItem> DisFakulteTalepleri { get; set; } = new();
        public List<DenetimKaydi> KendiLoglari { get; set; } = new();
        public List<string> KendiIslemTurleri { get; set; } = new();
        public string LogSeciliIslemTuru { get; set; } = string.Empty;
        public string LogAramaMetni { get; set; } = string.Empty;
        public bool LogTumunuGoster { get; set; }
        public int KendiToplamLogSayisi { get; set; }
        public bool BolognaOnizlemeAktif { get; set; }
        public List<BolognaKarsilastirmaItem> BolognaKarsilastirma { get; set; } = new();
    }

    public class BolumDersRaporDurumItem
    {
        public int DersId { get; set; }
        public string DersKodu { get; set; } = string.Empty;
        public string DersAdi { get; set; } = string.Empty;
        public string OgretimElemani { get; set; } = string.Empty;
        public string RaporDurumu { get; set; } = "Taslak";
        public DateTime? GonderimTarihi { get; set; }
        public DateTime? SonTalepTarihi { get; set; }
        public int? GonderilenSinavId { get; set; }
    }

    public class KullaniciRolItem
    {
        public string Id { get; set; } = string.Empty;
        public string AdSoyad { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public string PersonelNo { get; set; } = string.Empty;
        public string MevcutRol { get; set; } = string.Empty;
    }

    public class DisFakulteTalepItem
    {
        public int LogId { get; set; }
        public string KullaniciId { get; set; } = string.Empty;
        public string FakulteAdi { get; set; } = string.Empty;
        public string BolumAdi { get; set; } = string.Empty;
        public string DersKodu { get; set; } = string.Empty;
        public string DersAdi { get; set; } = string.Empty;
        public int Kredi { get; set; }
        public int Akts { get; set; }
        public string TalepEdenAdSoyad { get; set; } = string.Empty;
        public DateTime Tarih { get; set; }
    }

    public class BolognaKarsilastirmaItem
    {
        public string DersKodu { get; set; } = string.Empty;
        public string EskiDersAdi { get; set; } = string.Empty;
        public string YeniDersAdi { get; set; } = string.Empty;
        public int Yariyil { get; set; }
        public string HedefDonemEtiketi { get; set; } = string.Empty;
        public int Akts { get; set; }
        public string OgretimElemaniAdi { get; set; } = string.Empty;
        public bool SistemdeEslestiMi { get; set; }
        public string EslesenKullaniciAdi { get; set; } = string.Empty;
        public string EskiCiktilar { get; set; } = string.Empty;
        public string YeniCiktilar { get; set; } = string.Empty;
        public string Durum { get; set; } = string.Empty;
    }

    public class BolognaKaynakDers
    {
        public string DersKodu { get; set; } = string.Empty;
        public string DersAdi { get; set; } = string.Empty;
        public int Yariyil { get; set; }
        public int Akts { get; set; }
        public string OgretimElemaniAdi { get; set; } = string.Empty;
        public string BolognaDersId { get; set; } = string.Empty;
        public string DetayUrl { get; set; } = string.Empty;
        public List<BolognaCiktiItem> Ciktilar { get; set; } = new();
    }

    public class BolognaCiktiItem
    {
        public string Kod { get; set; } = string.Empty;
        public string Aciklama { get; set; } = string.Empty;
    }
}