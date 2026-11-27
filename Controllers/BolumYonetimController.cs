using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using SinavBasariAnalizSistemi.Data;
using SinavBasariAnalizSistemi.Models;
using System.Globalization;
using System.Net;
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
            string aktifSekme = "bologna")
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
                .OrderBy(d => d.Yariyil)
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

            var model = new BolumYonetimViewModel
            {
                BolumAdi = bolum?.Ad ?? "Bölüm",
                AktifDonemEtiketi = varsayilanDonemAdi,
                BolognaUrl = hedefUrl,
                AktifSekme = bolognaGetir ? "bologna" : aktifSekme,
                Kullanicilar = kullaniciListesi,
                Dersler = dersler,
                Atamalar = atamalar,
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

                    model.BolognaKarsilastirma.Add(new BolognaKarsilastirmaItem
                    {
                        DersKodu = bDers.DersKodu,
                        YeniDersAdi = bDers.DersAdi,
                        EskiDersAdi = mevcut?.DersAdi ?? "-",
                        Yariyil = bDers.Yariyil,
                        HedefDonemEtiketi = $"{yil} ({hedefDonem})",
                        Akts = bDers.Akts,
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

            _context.DenetimKayitlari.Add(new DenetimKaydi
            {
                KullaniciId = yetkili.Id,
                IslemTuru = "RolAtama",
                Aciklama = $"{hedef.AdSoyad} ({hedef.Email}) kullanıcısına {rol} rolü atandı."
            });
            await _context.SaveChangesAsync();

            TempData["Basari"] = $"{hedef.AdSoyad} için rol güncellendi.";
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

            if (!_cache.TryGetValue(GetCacheKey(yetkili.Id, bolumId.Value), out List<BolognaKaynakDers>? bolognaDersleri) ||
                bolognaDersleri == null ||
                !bolognaDersleri.Any())
            {
                var hedefUrl = string.IsNullOrWhiteSpace(bolognaUrl) ? VarsayilanBolognaUrl : bolognaUrl.Trim();
                (bolognaDersleri, _, _) = await BolognaVerisiCekAsync(hedefUrl);
            }

            if (!bolognaDersleri.Any())
            {
                TempData["Hata"] = "Aktarılacak Bologna dersi bulunamadı.";
                return RedirectToAction(nameof(Index), new { aktifSekme = "bologna" });
            }

            using var transaction = await _context.Database.BeginTransactionAsync();

            var aktifDonem = await _context.AkademikDonemler
                .FirstOrDefaultAsync(ad => ad.AktifMi && !ad.ArsivlendiMi);
            string yil = aktifDonem?.AkademikYil ?? "2026-2027";

            int temizlenenPasifCiktiSayisi = 0;

            foreach (var bDers in bolognaDersleri)
            {
                Donem donem = bDers.Yariyil % 2 == 0 ? Donem.Bahar : Donem.Guz;

                var ders = await _context.Dersler
                    .Include(d => d.OgrenmeCiktilari)
                    .FirstOrDefaultAsync(d =>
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
                        AkademikDonemId = aktifDonem?.Id
                    };
                    _context.Dersler.Add(ders);
                    await _context.SaveChangesAsync();
                }
                else
                {
                    ders.DersAdi = bDers.DersAdi;
                    ders.Yariyil = bDers.Yariyil;
                    ders.Akts = bDers.Akts;
                    ders.BolumId = bolumId;
                }

                var pasifCiktilar = ders.OgrenmeCiktilari.Where(o => !o.AktifMi).ToList();
                if (pasifCiktilar.Any())
                {
                    temizlenenPasifCiktiSayisi += pasifCiktilar.Count;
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
                Aciklama = $"Bologna'dan {bolognaDersleri.Count} ders ({yil}) onaylanarak aktarıldı ({temizlenenPasifCiktiSayisi} eski pasif çıktı temizlendi)."
            });

            await _context.SaveChangesAsync();
            await transaction.CommitAsync();

            _cache.Remove(GetCacheKey(yetkili.Id, bolumId.Value));

            TempData["Basari"] = $"{bolognaDersleri.Count} ders ve öğrenim çıktıları ({yil}) onaylanarak kaydedildi. ({temizlenenPasifCiktiSayisi} eski pasif kayıt temizlendi)";
            return RedirectToAction(nameof(Index), new { aktifSekme = "dersler" });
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
                    }
                    catch
                    {
                        // Tekil ders detayı çekilemezse ders kaydı korunur
                    }
                    finally
                    {
                        semaphore.Release();
                    }
                });

                await Task.WhenAll(gorevler);
                return (dersler, true, $"{dersler.Count} ders çekildi ({ciktiBulunanDers} derste çıktı bulundu).");
            }
            catch (Exception ex)
            {
                return (new List<BolognaKaynakDers>(), false, $"Bağlantı hatası: {ex.Message}");
            }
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

                        if (hucreler.Count < 3)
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

                        string aktsMetni = Temizle(hucreler[2]).Replace(",", ".");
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
        public List<DersEgitmen> Atamalar { get; set; } = new();
        public bool BolognaOnizlemeAktif { get; set; }
        public List<BolognaKarsilastirmaItem> BolognaKarsilastirma { get; set; } = new();
    }

    public class KullaniciRolItem
    {
        public string Id { get; set; } = string.Empty;
        public string AdSoyad { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public string PersonelNo { get; set; } = string.Empty;
        public string MevcutRol { get; set; } = string.Empty;
    }

    public class BolognaKarsilastirmaItem
    {
        public string DersKodu { get; set; } = string.Empty;
        public string EskiDersAdi { get; set; } = string.Empty;
        public string YeniDersAdi { get; set; } = string.Empty;
        public int Yariyil { get; set; }
        public string HedefDonemEtiketi { get; set; } = string.Empty;
        public int Akts { get; set; }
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