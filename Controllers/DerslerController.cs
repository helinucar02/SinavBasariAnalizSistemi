using ClosedXML.Excel;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SinavBasariAnalizSistemi.Data;
using SinavBasariAnalizSistemi.Models;

namespace SinavBasariAnalizSistemi.Controllers
{
    [Authorize]
    public class DerslerController : Controller
    {
        private readonly AppDbContext _context;
        private readonly UserManager<ApplicationUser> _userManager;

        public DerslerController(AppDbContext context, UserManager<ApplicationUser> userManager)
        {
            _context = context;
            _userManager = userManager;
        }

        // İzleme ve rapor görüntüleme yetkisi (Dekanlık: tüm fakülte, Bölüm Başkanı: kendi bölümü, Eğitmen: atandığı dersler)
        private async Task<bool> DerseGoruntulemeYetkiliMiAsync(int dersId)
        {
            var user = await _userManager.GetUserAsync(User);
            if (user == null) return false;

            if (User.IsInRole("Dekanlik") || User.IsInRole("Admin"))
                return true;

            if (User.IsInRole("BolumBaskani"))
                return await _context.Dersler.AnyAsync(d => d.Id == dersId && d.BolumId == user.BolumId);

            return await _context.DersEgitmenler.AnyAsync(de => de.DersId == dersId && de.KullaniciId == user.Id);
        }

        // Sınav oluşturma, öğrenci listesi yükleme ve not düzenleme yetkisi (Yalnızca o derse atanmış eğitmenler ve arşivlenmemiş dönem)
        private async Task<bool> DerseIslemYetkiliMiAsync(int dersId)
        {
            var user = await _userManager.GetUserAsync(User);
            if (user == null) return false;

            var ders = await _context.Dersler
                .Include(d => d.AkademikDonem)
                .FirstOrDefaultAsync(d => d.Id == dersId);

            if (ders == null) return false;
            if (ders.AkademikDonem != null && ders.AkademikDonem.ArsivlendiMi)
                return false;

            return await _context.DersEgitmenler.AnyAsync(de => de.DersId == dersId && de.KullaniciId == user.Id);
        }

        // GET: Dersler
        public async Task<IActionResult> Index()
        {
            var user = await _userManager.GetUserAsync(User);
            if (user == null) return RedirectToAction("Login", "Account");

            List<Ders> dersler;

            if (User.IsInRole("Dekanlik") || User.IsInRole("Admin"))
            {
                dersler = await _context.Dersler
                    .Include(d => d.Bolum)
                    .OrderByDescending(d => d.AkademikYil)
                    .ThenBy(d => d.DersKodu)
                    .ToListAsync();
            }
            else if (User.IsInRole("BolumBaskani"))
            {
                dersler = await _context.Dersler
                    .Where(d => d.BolumId == user.BolumId)
                    .OrderByDescending(d => d.AkademikYil)
                    .ThenBy(d => d.DersKodu)
                    .ToListAsync();
            }
            else
            {
                dersler = await _context.DersEgitmenler
                    .Where(de => de.KullaniciId == user.Id)
                    .Include(de => de.Ders)
                    .Select(de => de.Ders)
                    .OrderByDescending(d => d.AkademikYil)
                    .ThenBy(d => d.DersKodu)
                    .ToListAsync();
            }

            // Kullanıcının doğrudan eğitmen olarak atandığı derslerin Id listesi
            ViewBag.AtanmisDersIdler = await _context.DersEgitmenler
                .Where(de => de.KullaniciId == user.Id)
                .Select(de => de.DersId)
                .ToListAsync();

            // Yönergeye göre tekil ders ekleme/düzenleme yetkisi yalnızca Bölüm Başkanlığındadır
            ViewBag.DersEkleyebilirMi = User.IsInRole("BolumBaskani") || User.IsInRole("Admin");

            return View(dersler);
        }

        // GET: Dersler/Details/5
        public async Task<IActionResult> Details(int? id)
        {
            if (id == null) return NotFound();
            if (!await DerseGoruntulemeYetkiliMiAsync(id.Value)) return Forbid();

            var ders = await _context.Dersler.FirstOrDefaultAsync(m => m.Id == id);
            if (ders == null) return NotFound();

            ViewBag.IslemYetkiliMi = await DerseIslemYetkiliMiAsync(id.Value);
            return View(ders);
        }

        // GET: Dersler/Create (Yalnızca Bölüm Başkanlığı)
        [Authorize(Roles = "BolumBaskani,Admin")]
        public IActionResult Create()
        {
            return View();
        }

        // POST: Dersler/Create
        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Roles = "BolumBaskani,Admin")]
        public async Task<IActionResult> Create([Bind("Id,DersAdi,DersKodu,AkademikYil,Donem,Yariyil,Kredi,Akts")] Ders ders)
        {
            var user = await _userManager.GetUserAsync(User);
            if (user == null) return RedirectToAction("Login", "Account");

            ders.DersKodu = ders.DersKodu.Trim().ToUpper();
            ders.AkademikYil = ders.AkademikYil.Trim();

            bool ayniDersVar = await _context.Dersler.AnyAsync(d =>
                d.DersKodu == ders.DersKodu &&
                d.AkademikYil == ders.AkademikYil &&
                d.Donem == ders.Donem);

            if (ayniDersVar)
            {
                ModelState.AddModelError("DersKodu", "Bu akademik yıl ve dönemde aynı ders kodu zaten mevcut.");
                return View(ders);
            }

            if (ModelState.IsValid)
            {
                ders.BolumId = user.BolumId ?? await _context.Bolumler.Select(b => (int?)b.Id).FirstOrDefaultAsync();
                ders.AkademikDonemId = await _context.AkademikDonemler
                    .Where(ad => ad.AktifMi && !ad.ArsivlendiMi)
                    .Select(ad => (int?)ad.Id)
                    .FirstOrDefaultAsync();

                _context.Add(ders);
                await _context.SaveChangesAsync();
                return RedirectToAction(nameof(Index));
            }
            return View(ders);
        }

        // GET: Dersler/Edit/5 (Yalnızca Bölüm Başkanlığı)
        [Authorize(Roles = "BolumBaskani,Admin")]
        public async Task<IActionResult> Edit(int? id)
        {
            if (id == null) return NotFound();
            if (!await DerseGoruntulemeYetkiliMiAsync(id.Value)) return Forbid();

            var ders = await _context.Dersler.FindAsync(id);
            if (ders == null) return NotFound();
            return View(ders);
        }

        // POST: Dersler/Edit/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Roles = "BolumBaskani,Admin")]
        public async Task<IActionResult> Edit(int id, [Bind("Id,DersAdi,DersKodu,AkademikYil,Donem,Yariyil,Kredi,Akts")] Ders ders)
        {
            if (id != ders.Id) return NotFound();
            if (!await DerseGoruntulemeYetkiliMiAsync(id)) return Forbid();

            if (ModelState.IsValid)
            {
                var mevcut = await _context.Dersler.FindAsync(id);
                if (mevcut == null) return NotFound();

                mevcut.DersAdi = ders.DersAdi;
                mevcut.DersKodu = ders.DersKodu.Trim().ToUpper();
                mevcut.AkademikYil = ders.AkademikYil.Trim();
                mevcut.Donem = ders.Donem;
                mevcut.Yariyil = ders.Yariyil;
                mevcut.Kredi = ders.Kredi;
                mevcut.Akts = ders.Akts;

                await _context.SaveChangesAsync();
                return RedirectToAction(nameof(Index));
            }
            return View(ders);
        }

        // GET: Dersler/SinifListesiYukle/5 (Yalnızca derse atanmış Öğretim Elemanı / Yardımcı)
        [HttpGet]
        public async Task<IActionResult> SinifListesiYukle(int id)
        {
            if (!await DerseIslemYetkiliMiAsync(id)) return Forbid();

            var ders = await _context.Dersler.FindAsync(id);
            if (ders == null) return NotFound();
            return View(ders);
        }

        // POST: Dersler/SinifListesiYukle/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SinifListesiYukle(int id, IFormFile excelDosyasi)
        {
            if (!await DerseIslemYetkiliMiAsync(id)) return Forbid();

            if (excelDosyasi == null || excelDosyasi.Length == 0)
            {
                TempData["Hata"] = "Lütfen geçerli bir Excel dosyası seçin.";
                return RedirectToAction(nameof(SinifListesiYukle), new { id });
            }

            using var transaction = await _context.Database.BeginTransactionAsync();
            using var stream = new MemoryStream();
            await excelDosyasi.CopyToAsync(stream);
            using var workbook = new XLWorkbook(stream);
            var worksheet = workbook.Worksheet(1);
            var rows = worksheet.RangeUsed().RowsUsed().Skip(1);

            int eklenenSayi = 0;

            foreach (var row in rows)
            {
                string ogrenciNo = row.Cell(1).GetValue<string>().Trim();
                string adSoyad = row.Cell(2).GetValue<string>().Trim();

                if (string.IsNullOrEmpty(ogrenciNo)) continue;

                var ogrenci = await _context.Ogrenciler.FirstOrDefaultAsync(o => o.OgrenciNo == ogrenciNo);
                if (ogrenci == null)
                {
                    ogrenci = new Ogrenci { OgrenciNo = ogrenciNo, AdSoyad = adSoyad, OgretimTuru = OgretimTuru.NormalOgretim };
                    _context.Ogrenciler.Add(ogrenci);
                    await _context.SaveChangesAsync();
                }

                bool kayitliMi = await _context.DersOgrenciler.AnyAsync(d => d.DersId == id && d.OgrenciId == ogrenci.Id);
                if (!kayitliMi)
                {
                    _context.DersOgrenciler.Add(new DersOgrenci { DersId = id, OgrenciId = ogrenci.Id });
                    eklenenSayi++;
                }
            }

            await _context.SaveChangesAsync();
            await transaction.CommitAsync();

            TempData["Basari"] = $"{eklenenSayi} öğrenci listeye başarıyla eklendi.";
            return RedirectToAction("Index");
        }
    }
}