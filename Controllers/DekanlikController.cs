using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SinavBasariAnalizSistemi.Data;
using SinavBasariAnalizSistemi.Models;
using System.Globalization;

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
        public async Task<IActionResult> Index()
        {
            var model = new DekanlikViewModel
            {
                Fakulteler = await _context.Fakulteler
                    .Include(f => f.Bolumler)
                    .OrderBy(f => f.Ad)
                    .ToListAsync(),
                Bolumler = await _context.Bolumler
                    .Include(b => b.Fakulte)
                    .Include(b => b.Kullanicilar)
                    .OrderBy(b => b.Ad)
                    .ToListAsync(),
                AkademikDonemler = await _context.AkademikDonemler
                    .OrderByDescending(d => d.AkademikYil)
                    .ThenByDescending(d => d.Donem)
                    .ToListAsync(),
                OptikSablonlar = await _context.OptikFormAyarlari
                    .OrderByDescending(o => o.AktifMi)
                    .ThenByDescending(o => o.Versiyon)
                    .ToListAsync(),
                NotKurallari = await _context.NotlandirmaKurallari
                    .Include(n => n.Araliklari)
                    .OrderByDescending(n => n.AktifMi)
                    .ThenByDescending(n => n.Versiyon)
                    .ToListAsync(),
                DenetimKayitlari = await _context.DenetimKayitlari
                    .Include(dk => dk.Kullanici)
                    .OrderByDescending(dk => dk.Tarih)
                    .Take(30)
                    .ToListAsync(),
                Kullanicilar = await _userManager.Users
                    .OrderBy(u => u.AdSoyad)
                    .ToListAsync()
            };

            return View(model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> FakulteEkle(string ad, string kod)
        {
            if (string.IsNullOrWhiteSpace(ad) || string.IsNullOrWhiteSpace(kod))
            {
                TempData["Hata"] = "Fakülte adı ve kodu zorunludur.";
                return RedirectToAction(nameof(Index));
            }

            var fakulte = new Fakulte
            {
                Ad = ad.Trim(),
                Kod = kod.Trim().ToUpperInvariant(),
                AktifMi = true
            };
            _context.Fakulteler.Add(fakulte);
            await LogYazAsync("FakulteEkleme", $"{fakulte.Ad} ({fakulte.Kod}) fakültesi tanımlandı.");
            await _context.SaveChangesAsync();

            TempData["Basari"] = "Yeni fakülte eklendi.";
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> BolumEkle(int fakulteId, string ad, string kod)
        {
            if (fakulteId <= 0 || string.IsNullOrWhiteSpace(ad) || string.IsNullOrWhiteSpace(kod))
            {
                TempData["Hata"] = "Fakülte, bölüm adı ve kodu zorunludur.";
                return RedirectToAction(nameof(Index));
            }

            var bolum = new Bolum
            {
                FakulteId = fakulteId,
                Ad = ad.Trim(),
                Kod = kod.Trim().ToUpperInvariant(),
                AktifMi = true
            };
            _context.Bolumler.Add(bolum);
            await LogYazAsync("BolumEkleme", $"{bolum.Ad} ({bolum.Kod}) bölümü tanımlandı.");
            await _context.SaveChangesAsync();

            TempData["Basari"] = "Yeni bölüm eklendi.";
            return RedirectToAction(nameof(Index));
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
                return RedirectToAction(nameof(Index));
            }

            var eskiRoller = await _userManager.GetRolesAsync(hedef);
            await _userManager.RemoveFromRolesAsync(hedef, eskiRoller);
            await _userManager.AddToRoleAsync(hedef, "BolumBaskani");

            hedef.BolumId = bolumId;
            await _userManager.UpdateAsync(hedef);

            await LogYazAsync("BolumBaskaniAtama", $"{bolum.Ad} bölümüne {hedef.AdSoyad} Bölüm Başkanı olarak atandı.");
            await _context.SaveChangesAsync();

            TempData["Basari"] = $"{hedef.AdSoyad}, {bolum.Ad} Bölüm Başkanı olarak atandı.";
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DonemAc(string akademikYil, Donem donem, bool aktifYap)
        {
            if (string.IsNullOrWhiteSpace(akademikYil))
            {
                TempData["Hata"] = "Akademik yıl bilgisi zorunludur (Örn: 2026-2027).";
                return RedirectToAction(nameof(Index));
            }

            string temizYil = akademikYil.Trim();
            var mevcut = await _context.AkademikDonemler
                .FirstOrDefaultAsync(d => d.AkademikYil == temizYil && d.Donem == donem);

            if (mevcut != null)
            {
                if (mevcut.ArsivlendiMi)
                {
                    TempData["Hata"] = $"{temizYil} {donem} dönemi arşivlenmiştir; tekrar açılamaz veya değiştirilemez.";
                    return RedirectToAction(nameof(Index));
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

                return RedirectToAction(nameof(Index));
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
            return RedirectToAction(nameof(Index));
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
                return RedirectToAction(nameof(Index));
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
            return RedirectToAction(nameof(Index));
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
                return RedirectToAction(nameof(Index));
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

            TempData["Basari"] = $"Yeni optik form şablonu (v{yeniSablon.Versiyon}) tanımlandı; eski sınavlar önceki şablonla korunuyor.";
            return RedirectToAction(nameof(Index));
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
                return RedirectToAction(nameof(Index));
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
                return RedirectToAction(nameof(Index));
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

            TempData["Basari"] = $"Yeni notlandırma kuralı (v{yeniKural.Versiyon}) aktif edildi; arşivdeki dönemler etkilenmeyecek.";
            return RedirectToAction(nameof(Index));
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
    }

    public class DekanlikViewModel
    {
        public List<Fakulte> Fakulteler { get; set; } = new();
        public List<Bolum> Bolumler { get; set; } = new();
        public List<AkademikDonem> AkademikDonemler { get; set; } = new();
        public List<OptikFormAyari> OptikSablonlar { get; set; } = new();
        public List<NotlandirmaKurali> NotKurallari { get; set; } = new();
        public List<DenetimKaydi> DenetimKayitlari { get; set; } = new();
        public List<ApplicationUser> Kullanicilar { get; set; } = new();
    }
}