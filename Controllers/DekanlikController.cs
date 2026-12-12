using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SinavBasariAnalizSistemi.Data;
using SinavBasariAnalizSistemi.Models;
using System.Globalization;
using System.Text;

namespace SinavBasariAnalizSistemi.Controllers
{
    [Authorize(Roles = "Dekanlik,Admin")]
    public class DekanlikController : Controller
    {
        private readonly AppDbContext _context;
        private readonly UserManager<ApplicationUser> _userManager;

        public DekanlikController(AppDbContext context, UserManager<ApplicationUser> userManager)
        {
            _context = context;
            _userManager = userManager;
        }

        [HttpGet]
        public async Task<IActionResult> Index(
        string aktifSekme = "bolumler",
        string? arama = null,
        string? islemTuru = null,
        bool tumunuGoster = false)
        {
            // Sistemde tanımlı fakülteyi al (yoksa varsayılan Teknoloji Fakültesi tanımla)
            var fakulte = await _context.Fakulteler.OrderBy(f => f.Id).FirstOrDefaultAsync();
            if (fakulte == null)
            {
                fakulte = new Fakulte
                {
                    Ad = "Teknoloji Fakültesi",
                    Kod = "TF",
                    AktifMi = true
                };
                _context.Fakulteler.Add(fakulte);
                await _context.SaveChangesAsync();
            }

            var akademikDonemler = await _context.AkademikDonemler
            .OrderByDescending(d => d.AkademikYil)
            .ThenByDescending(d => d.Donem)
            .ToListAsync();

            var aktifDonem = akademikDonemler.FirstOrDefault(d => d.AktifMi && !d.ArsivlendiMi);

            var raporDurumLoglari = await _context.DenetimKayitlari
                .Where(d => d.IslemTuru.StartsWith("RAPOR_DURUM_") || d.IslemTuru.StartsWith("SinavRaporDurum_"))
                .OrderByDescending(d => d.Tarih)
                .ToListAsync();

            var talepLoglari = await _context.DenetimKayitlari
                .Where(d => d.IslemTuru.StartsWith("RAPOR_TALEP_"))
                .OrderByDescending(d => d.Tarih)
                .ToListAsync();

            var aktifDerslerQuery = _context.Dersler
                .Include(d => d.Bolum)
                .AsQueryable();

            if (aktifDonem != null)
            {
                aktifDerslerQuery = aktifDerslerQuery.Where(d =>
                    d.AkademikYil == aktifDonem.AkademikYil &&
                    d.Donem == aktifDonem.Donem);
            }

            var aktifDersler = await aktifDerslerQuery
                .OrderBy(d => d.Bolum != null ? d.Bolum.Ad : "")
                .ThenBy(d => d.DersKodu)
                .ToListAsync();

            var aktifDersIdler = aktifDersler.Select(d => d.Id).ToList();
            var egitmenAtamalari = await _context.DersEgitmenler
                .Where(de => aktifDersIdler.Contains(de.DersId) && !de.YardimciMi)
                .Include(de => de.Kullanici)
                .ToListAsync();

            var tumSinavlar = await _context.Sinavlar
                .Where(s => aktifDersIdler.Contains(s.DersId))
                .ToListAsync();

            var dersRaporDurumlari = new List<DekanlikDersRaporDurumItem>();
            foreach (var ders in aktifDersler)
            {
                var egitmenler = egitmenAtamalari
                    .Where(a => a.DersId == ders.Id && a.Kullanici != null)
                    .Select(a => a.Kullanici!.AdSoyad)
                    .ToList();
                string hocaMetni = egitmenler.Any() ? string.Join(", ", egitmenler) : "Atanmamış";

                var sonTalepLog = talepLoglari.FirstOrDefault(l => l.IslemTuru == $"RAPOR_TALEP_{ders.Id}");

                // 1) Sınav bazlı raporlar (SinavRaporDurum_{sinavId})
                var dersinSinavlari = tumSinavlar.Where(s => s.DersId == ders.Id).ToList();
                bool sinavRaporuEklendi = false;

                foreach (var sinav in dersinSinavlari)
                {
                    var sonSinavLog = raporDurumLoglari.FirstOrDefault(l => l.IslemTuru == $"SinavRaporDurum_{sinav.Id}");
                    if (sonSinavLog != null && !string.IsNullOrWhiteSpace(sonSinavLog.Aciklama))
                    {
                        string sDurum = sonSinavLog.Aciklama.Contains("RevizyonIstendi", StringComparison.OrdinalIgnoreCase)
                            ? "RevizyonIstendi"
                            : (sonSinavLog.Aciklama.Contains("Gonderildi", StringComparison.OrdinalIgnoreCase) ? "Gonderildi" : "Taslak");

                        dersRaporDurumlari.Add(new DekanlikDersRaporDurumItem
                        {
                            DersId = ders.Id,
                            BolumAdi = ders.Bolum?.Ad ?? "-",
                            DersKodu = ders.DersKodu,
                            DersAdi = $"{ders.DersAdi} [{sinav.Tur} Raporu]",
                            OgretimElemani = hocaMetni,
                            RaporDurumu = sDurum,
                            GonderimTarihi = sonSinavLog.Tarih,
                            SonTalepTarihi = sonTalepLog?.Tarih,
                            GonderilenSinavId = sinav.Id
                        });
                        sinavRaporuEklendi = true;
                    }
                }

                // 2) Dönem sonu raporu (RAPOR_DURUM_{dersId})
                var sonRaporLog = raporDurumLoglari.FirstOrDefault(l => l.IslemTuru == $"RAPOR_DURUM_{ders.Id}");
                string durum = "Taslak";
                DateTime? gonderimTarihi = null;

                if (sonRaporLog != null && !string.IsNullOrWhiteSpace(sonRaporLog.Aciklama))
                {
                    durum = sonRaporLog.Aciklama.Split('|')[0].Trim();
                    gonderimTarihi = sonRaporLog.Tarih;
                }

                if (!sinavRaporuEklendi || sonRaporLog != null)
                {
                    dersRaporDurumlari.Add(new DekanlikDersRaporDurumItem
                    {
                        DersId = ders.Id,
                        BolumAdi = ders.Bolum?.Ad ?? "-",
                        DersKodu = ders.DersKodu,
                        DersAdi = sonRaporLog != null ? $"{ders.DersAdi} [Dönem Sonu]" : ders.DersAdi,
                        OgretimElemani = hocaMetni,
                        RaporDurumu = durum,
                        GonderimTarihi = gonderimTarihi,
                        SonTalepTarihi = sonTalepLog?.Tarih,
                        GonderilenSinavId = null
                    });
                }
            }

            var islemTurleri = await _context.DenetimKayitlari
            .Select(d => d.IslemTuru)
            .Distinct()
            .OrderBy(x => x)
            .ToListAsync();

            var logSorgu = _context.DenetimKayitlari
            .Include(dk => dk.Kullanici)
            .AsQueryable();

            if (!string.IsNullOrWhiteSpace(islemTuru))
                logSorgu = logSorgu.Where(dk => dk.IslemTuru == islemTuru);

            if (!string.IsNullOrWhiteSpace(arama))
            {
                string q = arama.Trim().ToLower();
                logSorgu = logSorgu.Where(dk =>
                (dk.Aciklama != null && dk.Aciklama.ToLower().Contains(q)) ||
                (dk.Kullanici != null && dk.Kullanici.AdSoyad.ToLower().Contains(q)));
            }

            int toplamLogSayisi = await logSorgu.CountAsync();
            var siraliLoglar = logSorgu.OrderByDescending(dk => dk.Tarih);
            var denetimKayitlari = tumunuGoster
            ? await siraliLoglar.ToListAsync()
            : await siraliLoglar.Take(30).ToListAsync();

            var model = new DekanlikViewModel
            {
                AktifSekme = string.IsNullOrWhiteSpace(aktifSekme) ? "bolumler" : aktifSekme,
                TanimliFakulteId = fakulte.Id,
                TanimliFakulteAdi = fakulte.Ad,
                TanimliFakulteKodu = fakulte.Kod,
                Bolumler = await _context.Bolumler
            .Where(b => b.FakulteId == fakulte.Id)
            .Include(b => b.Kullanicilar)
            .OrderBy(b => b.Ad)
            .ToListAsync(),
                AkademikDonemler = akademikDonemler,
                OptikSablonlar = await _context.OptikFormAyarlari
            .OrderByDescending(o => o.AktifMi)
            .ThenByDescending(o => o.Versiyon)
            .ToListAsync(),
                NotKurallari = await _context.NotlandirmaKurallari
            .Include(n => n.Araliklari)
            .OrderByDescending(n => n.AktifMi)
            .ThenByDescending(n => n.Versiyon)
            .ToListAsync(),
                DenetimKayitlari = denetimKayitlari,
                Kullanicilar = await _userManager.Users
            .OrderBy(u => u.AdSoyad)
            .ToListAsync(),
                DersRaporDurumlari = dersRaporDurumlari,
                IslemTurleri = islemTurleri,
                SeciliIslemTuru = islemTuru ?? string.Empty,
                AramaMetni = arama ?? string.Empty,
                TumunuGoster = tumunuGoster,
                ToplamLogSayisi = toplamLogSayisi
            };

            return View(model);
        }

        [HttpGet]
        public async Task<IActionResult> DenetimKayitlariPdf(string? arama = null, string? islemTuru = null)
        {
            var logSorgu = _context.DenetimKayitlari
            .Include(dk => dk.Kullanici)
            .AsQueryable();

            if (!string.IsNullOrWhiteSpace(islemTuru))
                logSorgu = logSorgu.Where(dk => dk.IslemTuru == islemTuru);

            if (!string.IsNullOrWhiteSpace(arama))
            {
                string q = arama.Trim().ToLower();
                logSorgu = logSorgu.Where(dk =>
                (dk.Aciklama != null && dk.Aciklama.ToLower().Contains(q)) ||
                (dk.Kullanici != null && dk.Kullanici.AdSoyad.ToLower().Contains(q)));
            }

            var kayitlar = await logSorgu.OrderByDescending(dk => dk.Tarih).ToListAsync();
            var pdfBytes = DenetimKayitlariPdfOlustur(kayitlar, islemTuru, arama);
            return File(pdfBytes, "application/pdf", $"Denetim_Kayitlari_{DateTime.Now:yyyyMMdd_HHmm}.pdf");
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RaporTalepEt(int dersId, string? talepNotu)
        {
            var ders = await _context.Dersler
            .Include(d => d.Bolum)
            .FirstOrDefaultAsync(d => d.Id == dersId);

            if (ders == null) return NotFound();

            string aciklama = string.IsNullOrWhiteSpace(talepNotu)
            ? $"{ders.DersKodu} - {ders.DersAdi} ({ders.Bolum?.Ad ?? "-"}) dersi için Dekanlık tarafından değerlendirme raporu talep edildi."
            : $"{ders.DersKodu} - {ders.DersAdi} ({ders.Bolum?.Ad ?? "-"}) dersi için Dekanlık rapor talebi: {talepNotu.Trim()}";

            // Tek bir denetim kaydı oluştur
            await LogYazAsync($"RAPOR_TALEP_{dersId}", aciklama);
            await _context.SaveChangesAsync();

            TempData["Basari"] = $"{ders.DersKodu} dersi için rapor talebi öğretim elemanına ve bölüm başkanlığına iletildi.";
            return RedirectToAction(nameof(Index), new { aktifSekme = "raporlar" });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> BolumEkle(string ad, string kod)
        {
            var fakulte = await _context.Fakulteler.OrderBy(f => f.Id).FirstOrDefaultAsync();
            if (fakulte == null || string.IsNullOrWhiteSpace(ad) || string.IsNullOrWhiteSpace(kod))
            {
                TempData["Hata"] = "Bölüm adı ve kodu zorunludur.";
                return RedirectToAction(nameof(Index), new { aktifSekme = "bolumler" });
            }

            var bolum = new Bolum
            {
                FakulteId = fakulte.Id,
                Ad = ad.Trim(),
                Kod = kod.Trim().ToUpperInvariant(),
                AktifMi = true
            };
            _context.Bolumler.Add(bolum);
            await LogYazAsync("BolumEkleme", $"{fakulte.Ad} bünyesine {bolum.Ad} ({bolum.Kod}) bölümü tanımlandı.");
            await _context.SaveChangesAsync();

            TempData["Basari"] = "Yeni bölüm eklendi.";
            return RedirectToAction(nameof(Index), new { aktifSekme = "bolumler" });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> BolumBaskaniAta(int bolumId, string kullaniciId)
        {
            var bolum = await _context.Bolumler.FindAsync(bolumId);
            var hedef = await _userManager.FindByIdAsync(kullaniciId);
            if (bolum == null || hedef == null)
            {
                TempData["Hata"] = "Bölüm veya kullanıcı bulunamadı.";
                return RedirectToAction(nameof(Index), new { aktifSekme = "bolumler" });
            }

            var eskiRoller = await _userManager.GetRolesAsync(hedef);
            await _userManager.RemoveFromRolesAsync(hedef, eskiRoller);
            await _userManager.AddToRoleAsync(hedef, "BolumBaskani");

            hedef.BolumId = bolumId;
            await _userManager.UpdateAsync(hedef);

            await LogYazAsync("BolumBaskaniAtama", $"{bolum.Ad} bölümüne {hedef.AdSoyad} Bölüm Başkanı olarak atandı.");
            await _context.SaveChangesAsync();

            TempData["Basari"] = $"{hedef.AdSoyad}, {bolum.Ad} Bölüm Başkanı olarak atandı.";
            return RedirectToAction(nameof(Index), new { aktifSekme = "bolumler" });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DonemAc(string akademikYil, Donem donem, bool aktifYap)
        {
            if (string.IsNullOrWhiteSpace(akademikYil))
            {
                TempData["Hata"] = "Akademik yıl bilgisi zorunludur (Örn: 2026-2027).";
                return RedirectToAction(nameof(Index), new { aktifSekme = "donemler" });
            }

            string temizYil = akademikYil.Trim();
            var mevcut = await _context.AkademikDonemler
            .FirstOrDefaultAsync(d => d.AkademikYil == temizYil && d.Donem == donem);

            if (mevcut != null)
            {
                if (mevcut.ArsivlendiMi)
                {
                    TempData["Hata"] = $"{temizYil} {donem} dönemi arşivlenmiştir; tekrar açılamaz veya değiştirilemez.";
                    return RedirectToAction(nameof(Index), new { aktifSekme = "donemler" });
                }

                if (aktifYap)
                {
                    var oncekiler = await _context.AkademikDonemler.Where(d => d.AktifMi && d.Id != mevcut.Id).ToListAsync();
                    foreach (var d in oncekiler) d.AktifMi = false;
                    mevcut.AktifMi = true;
                    await LogYazAsync("DonemAktiflestirme", $"{temizYil} {donem} dönemi tekrar aktif edildi.");
                    await _context.SaveChangesAsync();
                    TempData["Basari"] = $"{temizYil} {donem} dönemi aktif hale getirildi.";
                }
                else
                {
                    TempData["Hata"] = $"{temizYil} {donem} dönemi zaten tanımlı.";
                }

                return RedirectToAction(nameof(Index), new { aktifSekme = "donemler" });
            }

            if (aktifYap)
            {
                var oncekiler = await _context.AkademikDonemler.Where(d => d.AktifMi).ToListAsync();
                foreach (var d in oncekiler) d.AktifMi = false;
            }

            var yeniDonem = new AkademikDonem
            {
                AkademikYil = temizYil,
                Donem = donem,
                AktifMi = aktifYap,
                ArsivlendiMi = false,
                OlusturmaTarihi = DateTime.Now
            };
            _context.AkademikDonemler.Add(yeniDonem);

            await LogYazAsync("DonemAcma", $"{yeniDonem.AkademikYil} {yeniDonem.Donem} dönemi açıldı.");
            await _context.SaveChangesAsync();

            TempData["Basari"] = "Yeni akademik dönem oluşturuldu.";
            return RedirectToAction(nameof(Index), new { aktifSekme = "donemler" });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DonemDurumDegistir(int id, string islem)
        {
            var donem = await _context.AkademikDonemler.FindAsync(id);
            if (donem == null) return NotFound();

            if (donem.ArsivlendiMi)
            {
                TempData["Hata"] = "Arşivlenmiş dönemler salt okunurdur ve tekrar değiştirilemez.";
                return RedirectToAction(nameof(Index), new { aktifSekme = "donemler" });
            }

            if (islem == "aktif")
            {
                var oncekiler = await _context.AkademikDonemler.Where(d => d.AktifMi && d.Id != id).ToListAsync();
                foreach (var d in oncekiler) d.AktifMi = false;
                donem.AktifMi = true;
                await LogYazAsync("DonemAktiflestirme", $"{donem.AkademikYil} {donem.Donem} dönemi aktif edildi.");
                TempData["Basari"] = "Dönem aktif hale getirildi.";
            }
            else if (islem == "kapat")
            {
                donem.AktifMi = false;
                await LogYazAsync("DonemKapatma", $"{donem.AkademikYil} {donem.Donem} dönemi kapatıldı.");
                TempData["Basari"] = "Dönem kapatıldı.";
            }
            else if (islem == "arsivle")
            {
                donem.AktifMi = false;
                donem.ArsivlendiMi = true;
                await LogYazAsync("DonemArsivleme", $"{donem.AkademikYil} {donem.Donem} dönemi arşivlendi ve korumaya alındı.");
                TempData["Basari"] = "Dönem arşivlendi. Geçmiş veriler artık yeni ayarlardan etkilenmeyecek.";
            }

            await _context.SaveChangesAsync();
            return RedirectToAction(nameof(Index), new { aktifSekme = "donemler" });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> OptikSablonEkle(
        string ad,
        int ogrenciNoBaslangic, int ogrenciNoUzunluk,
        int sinavTuruBaslangic, int sinavTuruUzunluk,
        int kitapcikBaslangic, int kitapcikUzunluk,
        int adSoyadBaslangic, int adSoyadUzunluk,
        int cevapBaslangic, string kodlama)
        {
            if (string.IsNullOrWhiteSpace(ad))
            {
                TempData["Hata"] = "Şablon adı zorunludur.";
                return RedirectToAction(nameof(Index), new { aktifSekme = "kurallar" });
            }

            int sonVersiyon = await _context.OptikFormAyarlari.MaxAsync(o => (int?)o.Versiyon) ?? 0;
            var aktifler = await _context.OptikFormAyarlari.Where(o => o.AktifMi).ToListAsync();
            foreach (var a in aktifler) a.AktifMi = false;

            var yeniSablon = new OptikFormAyari
            {
                Ad = ad.Trim(),
                OgrenciNoBaslangic = ogrenciNoBaslangic,
                OgrenciNoUzunluk = ogrenciNoUzunluk,
                SinavTuruBaslangic = sinavTuruBaslangic,
                SinavTuruUzunluk = sinavTuruUzunluk,
                KitapcikBaslangic = kitapcikBaslangic,
                KitapcikUzunluk = kitapcikUzunluk,
                AdSoyadBaslangic = adSoyadBaslangic,
                AdSoyadUzunluk = adSoyadUzunluk,
                CevapBaslangic = cevapBaslangic,
                Kodlama = string.IsNullOrWhiteSpace(kodlama) ? "UTF-8" : kodlama.Trim(),
                Versiyon = sonVersiyon + 1,
                AktifMi = true,
                YururlukTarihi = DateTime.Now
            };
            _context.OptikFormAyarlari.Add(yeniSablon);

            await LogYazAsync("OptikSablonGuncelleme", $"{yeniSablon.Ad} (v{yeniSablon.Versiyon}) yürürlüğe alındı.");
            await _context.SaveChangesAsync();

            TempData["Basari"] = $"Yeni optik form şablonu (v{yeniSablon.Versiyon}) tanımlandı.";
            return RedirectToAction(nameof(Index), new { aktifSekme = "kurallar" });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> NotKuraliEkle(
        string ad,
        decimal vizeAgirlik,
        decimal finalAgirlik,
        bool butunlemeFinaleYerGecer,
        string harfAraliklari)
        {
            if (string.IsNullOrWhiteSpace(ad) || vizeAgirlik + finalAgirlik != 100)
            {
                TempData["Hata"] = "Kural adı girilmeli ve Vize + Final ağırlıkları toplamı 100 olmalıdır.";
                return RedirectToAction(nameof(Index), new { aktifSekme = "kurallar" });
            }

            var aralikListesi = new List<HarfNotuAraligi>();
            foreach (var parca in (harfAraliklari ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries))
            {
                var bolumler = parca.Trim().Split(':');
                if (bolumler.Length == 2)
                {
                    var sinirlar = bolumler[1].Split('-');
                    if (sinirlar.Length == 2 &&
                    decimal.TryParse(sinirlar[0], NumberStyles.Any, CultureInfo.InvariantCulture, out decimal alt) &&
                    decimal.TryParse(sinirlar[1], NumberStyles.Any, CultureInfo.InvariantCulture, out decimal ust))
                    {
                        aralikListesi.Add(new HarfNotuAraligi
                        {
                            HarfNotu = bolumler[0].Trim().ToUpperInvariant(),
                            AltSinir = alt,
                            UstSinir = ust
                        });
                    }
                }
            }

            if (!aralikListesi.Any())
            {
                TempData["Hata"] = "Harf notu aralıkları formatı hatalı (Örn: AA:90-100, BA:85-89.99).";
                return RedirectToAction(nameof(Index), new { aktifSekme = "kurallar" });
            }

            int sonVersiyon = await _context.NotlandirmaKurallari.MaxAsync(n => (int?)n.Versiyon) ?? 0;
            var aktifler = await _context.NotlandirmaKurallari.Where(n => n.AktifMi).ToListAsync();
            foreach (var a in aktifler) a.AktifMi = false;

            var yeniKural = new NotlandirmaKurali
            {
                Ad = ad.Trim(),
                VizeAgirlik = vizeAgirlik,
                FinalAgirlik = finalAgirlik,
                ButunlemeFinaleYerGecer = butunlemeFinaleYerGecer,
                Versiyon = sonVersiyon + 1,
                AktifMi = true,
                YururlukTarihi = DateTime.Now,
                Araliklari = aralikListesi
            };
            _context.NotlandirmaKurallari.Add(yeniKural);

            await LogYazAsync("NotKuraliGuncelleme", $"{yeniKural.Ad} (v{yeniKural.Versiyon}) yürürlüğe alındı.");
            await _context.SaveChangesAsync();

            TempData["Basari"] = $"Yeni notlandırma kuralı (v{yeniKural.Versiyon}) aktif edildi.";
            return RedirectToAction(nameof(Index), new { aktifSekme = "kurallar" });
        }

        private async Task LogYazAsync(string islemTuru, string aciklama)
        {
            var user = await _userManager.GetUserAsync(User);
            _context.DenetimKayitlari.Add(new DenetimKaydi
            {
                KullaniciId = user?.Id,
                IslemTuru = islemTuru,
                Aciklama = aciklama,
                Tarih = DateTime.Now
            });
        }

        private static byte[] DenetimKayitlariPdfOlustur(List<DenetimKaydi> kayitlar, string? islemTuru, string? arama)
        {
            var satirlar = new List<string>
            {
                "SELCUK UNIVERSITESI TEKNOLOJI FAKULTESI",
                "SISTEM DENETIM VE ISLEM KAYITLARI RAPORU",
                $"Olusturma Tarihi: {DateTime.Now:dd.MM.yyyy HH:mm} | Toplam Kayit: {kayitlar.Count}",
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
                    satirlar.Add((i == 0 ? "" : " ") + tam.Substring(i, len));
                }
            }

            if (kayitlar.Count == 0)
                satirlar.Add("Secili filtreye uygun denetim kaydi bulunamadi.");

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
    }

    public class DekanlikViewModel
    {
        public string AktifSekme { get; set; } = "bolumler";
        public int TanimliFakulteId { get; set; }
        public string TanimliFakulteAdi { get; set; } = "Teknoloji Fakültesi";
        public string TanimliFakulteKodu { get; set; } = "TF";
        public List<Bolum> Bolumler { get; set; } = new();
        public List<AkademikDonem> AkademikDonemler { get; set; } = new();
        public List<OptikFormAyari> OptikSablonlar { get; set; } = new();
        public List<NotlandirmaKurali> NotKurallari { get; set; } = new();
        public List<DenetimKaydi> DenetimKayitlari { get; set; } = new();
        public List<ApplicationUser> Kullanicilar { get; set; } = new();
        public List<DekanlikDersRaporDurumItem> DersRaporDurumlari { get; set; } = new();
        public List<string> IslemTurleri { get; set; } = new();
        public string SeciliIslemTuru { get; set; } = string.Empty;
        public string AramaMetni { get; set; } = string.Empty;
        public bool TumunuGoster { get; set; }
        public int ToplamLogSayisi { get; set; }
    }

    public class DekanlikDersRaporDurumItem
    {
        public int DersId { get; set; }
        public string BolumAdi { get; set; } = string.Empty;
        public string DersKodu { get; set; } = string.Empty;
        public string DersAdi { get; set; } = string.Empty;
        public string OgretimElemani { get; set; } = string.Empty;
        public string RaporDurumu { get; set; } = "Taslak";
        public DateTime? GonderimTarihi { get; set; }
        public DateTime? SonTalepTarihi { get; set; }
        public int? GonderilenSinavId { get; set; }
    }
}