using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using SinavBasariAnalizSistemi.Data;
using SinavBasariAnalizSistemi.Models;

namespace SinavBasariAnalizSistemi.Controllers
{
    [Authorize]
    public class SinavlarController : Controller
    {
        private readonly AppDbContext _context;
        private readonly UserManager<ApplicationUser> _userManager;

        public SinavlarController(AppDbContext context, UserManager<ApplicationUser> userManager)
        {
            _context = context;
            _userManager = userManager;
        }

        // İzleme/rapor yetkisi (Dekanlık: tüm fakülte, Bölüm Başkanı: kendi bölümü, Eğitmen: atandığı dersler)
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

        // Sınav oluşturma, düzenleme, anahtar ve optik yükleme yetkisi (Yalnızca o derse atanmış eğitmenler + aktif dönem)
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

        // GET: Sinavlar
        public async Task<IActionResult> Index()
        {
            var user = await _userManager.GetUserAsync(User);
            if (user == null) return RedirectToAction("Login", "Account");

            IQueryable<Sinav> sorgu = _context.Sinavlar.Include(s => s.Ders);

            if (User.IsInRole("Dekanlik") || User.IsInRole("Admin"))
            {
                // Fakülte geneli izleme
            }
            else if (User.IsInRole("BolumBaskani"))
            {
                sorgu = sorgu.Where(s => s.Ders.BolumId == user.BolumId);
            }
            else
            {
                var atanmisDersIds = _context.DersEgitmenler
                    .Where(de => de.KullaniciId == user.Id)
                    .Select(de => de.DersId);
                sorgu = sorgu.Where(s => atanmisDersIds.Contains(s.DersId));
            }

            return View(await sorgu.ToListAsync());
        }

        // GET: Sinavlar/Details/5
        public async Task<IActionResult> Details(int? id)
        {
            if (id == null) return NotFound();

            var sinav = await _context.Sinavlar
                .Include(s => s.Ders)
                .FirstOrDefaultAsync(m => m.Id == id);
            if (sinav == null) return NotFound();

            if (!await DerseGoruntulemeYetkiliMiAsync(sinav.DersId)) return Forbid();

            ViewBag.IslemYetkiliMi = await DerseIslemYetkiliMiAsync(sinav.DersId);
            return View(sinav);
        }

        // GET: Sinavlar/Create (Yalnızca derse atanmış Öğretim Elemanı / Yardımcı)
        public async Task<IActionResult> Create()
        {
            var user = await _userManager.GetUserAsync(User);
            if (user == null) return RedirectToAction("Login", "Account");

            var yetkiliDersler = await _context.DersEgitmenler
                .Where(de => de.KullaniciId == user.Id)
                .Include(de => de.Ders)
                    .ThenInclude(d => d.AkademikDonem)
                .Where(de => de.Ders.AkademikDonem == null || !de.Ders.AkademikDonem.ArsivlendiMi)
                .Select(de => de.Ders)
                .ToListAsync();

            if (!yetkiliDersler.Any()) return Forbid();

            ViewData["DersId"] = new SelectList(yetkiliDersler, "Id", "DersAdi");
            return View();
        }

        // POST: Sinavlar/Create
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create([Bind("Id,Tarih,ToplamPuan,KitapcikSayisi,SoruSayisi,Tur,Sekil,DersId")] Sinav sinav)
        {
            if (!await DerseIslemYetkiliMiAsync(sinav.DersId)) return Forbid();

            if (sinav.Sekil == SinavSekli.CoktanSecmeli && sinav.KitapcikSayisi < 1)
            {
                ModelState.AddModelError(nameof(sinav.KitapcikSayisi),
                    "Çoktan seçmeli sınavda kitapçık sayısı en az 1 olmalı.");
            }

            if (ModelState.IsValid)
            {
                decimal soruPuani = Math.Round(sinav.ToplamPuan / sinav.SoruSayisi, 2);
                for (int i = 1; i <= sinav.SoruSayisi; i++)
                {
                    sinav.Sorular.Add(new Soru { SoruNo = i, Puan = soruPuani });
                }

                _context.Add(sinav);
                await _context.SaveChangesAsync();
                return RedirectToAction(nameof(Index));
            }

            var user = await _userManager.GetUserAsync(User);
            var yetkiliDersler = await _context.DersEgitmenler
                .Where(de => de.KullaniciId == user!.Id)
                .Select(de => de.Ders)
                .ToListAsync();
            ViewData["DersId"] = new SelectList(yetkiliDersler, "Id", "DersAdi", sinav.DersId);
            return View(sinav);
        }

        // GET: Sinavlar/Edit/5
        public async Task<IActionResult> Edit(int? id)
        {
            if (id == null) return NotFound();

            var sinav = await _context.Sinavlar.FindAsync(id);
            if (sinav == null) return NotFound();

            if (!await DerseIslemYetkiliMiAsync(sinav.DersId)) return Forbid();

            var user = await _userManager.GetUserAsync(User);
            var yetkiliDersler = await _context.DersEgitmenler
                .Where(de => de.KullaniciId == user!.Id)
                .Select(de => de.Ders)
                .ToListAsync();
            ViewData["DersId"] = new SelectList(yetkiliDersler, "Id", "DersAdi", sinav.DersId);
            return View(sinav);
        }

        // POST: Sinavlar/Edit/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(int id, [Bind("Id,Tarih,ToplamPuan,KitapcikSayisi,SoruSayisi,Tur,Sekil,DersId")] Sinav sinav)
        {
            if (id != sinav.Id) return NotFound();
            if (!await DerseIslemYetkiliMiAsync(sinav.DersId)) return Forbid();

            if (ModelState.IsValid)
            {
                try
                {
                    _context.Update(sinav);
                    await _context.SaveChangesAsync();
                }
                catch (DbUpdateConcurrencyException)
                {
                    if (!SinavExists(sinav.Id)) return NotFound();
                    else throw;
                }
                return RedirectToAction(nameof(Index));
            }
            return View(sinav);
        }

        // GET: Sinavlar/Delete/5
        public async Task<IActionResult> Delete(int? id)
        {
            if (id == null) return NotFound();

            var sinav = await _context.Sinavlar
                .Include(s => s.Ders)
                .FirstOrDefaultAsync(m => m.Id == id);
            if (sinav == null) return NotFound();

            if (!await DerseIslemYetkiliMiAsync(sinav.DersId)) return Forbid();

            return View(sinav);
        }

        // POST: Sinavlar/Delete/5
        [HttpPost, ActionName("Delete")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteConfirmed(int id)
        {
            var sinav = await _context.Sinavlar.FindAsync(id);
            if (sinav != null)
            {
                if (!await DerseIslemYetkiliMiAsync(sinav.DersId)) return Forbid();
                _context.Sinavlar.Remove(sinav);
            }

            await _context.SaveChangesAsync();
            return RedirectToAction(nameof(Index));
        }

        // GET: Sinavlar/AnahtarGir/3
        public async Task<IActionResult> AnahtarGir(int? id)
        {
            if (id == null) return NotFound();

            var sinav = await _context.Sinavlar
                .Include(s => s.Ders)
                .FirstOrDefaultAsync(s => s.Id == id);
            if (sinav == null) return NotFound();

            if (!await DerseIslemYetkiliMiAsync(sinav.DersId)) return Forbid();

            ViewBag.Anahtarlar = await _context.CevapAnahtarlari
                .Include(c => c.Soru)
                .Where(c => c.Soru.SinavId == id)
                .ToListAsync();

            return View(sinav);
        }

        // POST: Sinavlar/AnahtarGir/3
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> AnahtarGir(int id, string? kitapcik, string? anahtarMetni)
        {
            var sinav = await _context.Sinavlar
                .Include(s => s.Sorular)
                .FirstOrDefaultAsync(s => s.Id == id);
            if (sinav == null) return NotFound();

            if (!await DerseIslemYetkiliMiAsync(sinav.DersId)) return Forbid();

            kitapcik = (kitapcik ?? "").Trim().ToUpper();
            anahtarMetni = (anahtarMetni ?? "").Replace(" ", "").Trim().ToUpper();
            var sorular = sinav.Sorular.OrderBy(s => s.SoruNo).ToList();

            string? hata = null;
            if (sinav.Sekil != SinavSekli.CoktanSecmeli)
                hata = "Cevap anahtarı sadece çoktan seçmeli sınavlar için girilir.";
            else if (kitapcik.Length != 1 || kitapcik[0] < 'A' || kitapcik[0] >= 'A' + sinav.KitapcikSayisi)
                hata = $"Kitapçık harfi geçersiz. Bu sınavda {sinav.KitapcikSayisi} kitapçık var (A'dan başlar).";
            else if (anahtarMetni.Length != sorular.Count)
                hata = $"Anahtar {sorular.Count} karakter olmalı, siz {anahtarMetni.Length} karakter girdiniz.";
            else if (anahtarMetni.Any(ch => "ABCDE".IndexOf(ch) < 0))
                hata = "Anahtarda sadece A, B, C, D, E harfleri olabilir.";

            if (hata != null)
            {
                TempData["Hata"] = hata;
                return RedirectToAction(nameof(AnahtarGir), new { id });
            }

            var mevcutlar = await _context.CevapAnahtarlari
                .Where(c => c.Soru.SinavId == id && c.Kitapcik == kitapcik)
                .ToDictionaryAsync(c => c.SoruId);

            for (int i = 0; i < sorular.Count; i++)
            {
                string sik = anahtarMetni[i].ToString();
                if (mevcutlar.TryGetValue(sorular[i].Id, out var kayit))
                {
                    kayit.DogruSiklar = sik;
                }
                else
                {
                    _context.CevapAnahtarlari.Add(new CevapAnahtari
                    {
                        SoruId = sorular[i].Id,
                        Kitapcik = kitapcik,
                        DogruSiklar = sik
                    });
                }
            }

            await _context.SaveChangesAsync();
            TempData["Basari"] = $"Kitapçık {kitapcik} anahtarı kaydedildi.";
            return RedirectToAction(nameof(AnahtarGir), new { id });
        }

        // GET: Sinavlar/OptikYukle/3
        public async Task<IActionResult> OptikYukle(int? id)
        {
            if (id == null) return NotFound();
            var sinav = await _context.Sinavlar
                .Include(s => s.Ders)
                .FirstOrDefaultAsync(s => s.Id == id);

            if (sinav == null) return NotFound();
            if (!await DerseIslemYetkiliMiAsync(sinav.DersId)) return Forbid();

            return View(sinav);
        }

        // POST: Sinavlar/OptikYukle/3
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> OptikYukle(int id, IFormFile? optikDosya)
        {
            var sinav = await _context.Sinavlar
                .Include(s => s.Sorular)
                .FirstOrDefaultAsync(s => s.Id == id);

            if (sinav == null) return NotFound();
            if (!await DerseIslemYetkiliMiAsync(sinav.DersId)) return Forbid();

            if (optikDosya == null || optikDosya.Length == 0)
            {
                TempData["Hata"] = "Lütfen yüklenecek bir .txt dosyası seçin.";
                return RedirectToAction(nameof(OptikYukle), new { id });
            }

            var sorular = sinav.Sorular.OrderBy(s => s.SoruNo).ToList();
            int eklenenOgrenciSayisi = 0;
            List<string> bulunamayanOgrenciler = new List<string>();

            using (var reader = new StreamReader(optikDosya.OpenReadStream()))
            {
                while (reader.Peek() >= 0)
                {
                    var satir = await reader.ReadLineAsync();
                    if (string.IsNullOrWhiteSpace(satir)) continue;

                    var parcalar = satir.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);

                    if (parcalar.Length >= 3)
                    {
                        string ogrNo = parcalar[0].Trim();
                        string kitapcik = parcalar[1].Trim().ToUpper();
                        string cevaplar = parcalar[2].Trim().ToUpper();

                        var ogrenci = await _context.Ogrenciler.FirstOrDefaultAsync(o => o.OgrenciNo == ogrNo);
                        if (ogrenci == null)
                        {
                            bulunamayanOgrenciler.Add(ogrNo);
                            continue;
                        }

                        var ogrenciSinav = await _context.OgrenciSinavlar
                            .Include(os => os.OgrenciCevaplari)
                            .FirstOrDefaultAsync(os => os.SinavId == id && os.OgrenciId == ogrenci.Id);

                        if (ogrenciSinav == null)
                        {
                            ogrenciSinav = new OgrenciSinav
                            {
                                SinavId = id,
                                OgrenciId = ogrenci.Id,
                                Kitapcik = kitapcik,
                                HamPuan = 0,
                                NihaiPuan = 0
                            };
                            _context.OgrenciSinavlar.Add(ogrenciSinav);
                            await _context.SaveChangesAsync();
                        }
                        else
                        {
                            _context.OgrenciCevaplar.RemoveRange(ogrenciSinav.OgrenciCevaplari);
                            ogrenciSinav.Kitapcik = kitapcik;
                        }

                        for (int i = 0; i < sorular.Count && i < cevaplar.Length; i++)
                        {
                            string sik = cevaplar[i].ToString();
                            _context.OgrenciCevaplar.Add(new OgrenciCevap
                            {
                                SoruId = sorular[i].Id,
                                OgrenciSinavId = ogrenciSinav.Id,
                                VerilenSik = sik,
                                AlinanPuan = 0
                            });
                        }
                        eklenenOgrenciSayisi++;
                    }
                }
            }

            await _context.SaveChangesAsync();

            string mesaj = $"{eklenenOgrenciSayisi} öğrencinin optik form verisi başarıyla yüklendi.";
            if (bulunamayanOgrenciler.Any())
            {
                mesaj += $" Sistemde kayıtlı olmayan şu numaralar atlandı: {string.Join(", ", bulunamayanOgrenciler)}";
                TempData["Hata"] = mesaj;
            }
            else
            {
                TempData["Basari"] = mesaj;
            }

            return RedirectToAction(nameof(OptikYukle), new { id });
        }

        private bool SinavExists(int id)
        {
            return _context.Sinavlar.Any(e => e.Id == id);
        }
    }
}