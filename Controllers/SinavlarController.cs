using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using SinavBasariAnalizSistemi.Data;
using SinavBasariAnalizSistemi.Models;

namespace SinavBasariAnalizSistemi.Controllers
{
    public class SinavlarController : Controller
    {
        private readonly AppDbContext _context;

        public SinavlarController(AppDbContext context)
        {
            _context = context;
        }

        // GET: Sinavlar
        public async Task<IActionResult> Index()
        {
            var appDbContext = _context.Sinavlar.Include(s => s.Ders);
            return View(await appDbContext.ToListAsync());
        }

        // GET: Sinavlar/Details/5
        public async Task<IActionResult> Details(int? id)
        {
            if (id == null)
            {
                return NotFound();
            }

            var sinav = await _context.Sinavlar
                .Include(s => s.Ders)
                .FirstOrDefaultAsync(m => m.Id == id);
            if (sinav == null)
            {
                return NotFound();
            }

            return View(sinav);
        }

        // GET: Sinavlar/Create
        public IActionResult Create()
        {
            ViewData["DersId"] = new SelectList(_context.Dersler, "Id", "DersAdi");
            return View();
        }

        // POST: Sinavlar/Create
        // To protect from overposting attacks, enable the specific properties you want to bind to.
        // For more details, see http://go.microsoft.com/fwlink/?LinkId=317598.
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create([Bind("Id,Tarih,ToplamPuan,KitapcikSayisi,SoruSayisi,Tur,Sekil,DersId")] Sinav sinav)
        {
            // Kural: çoktan seçmelide kitapçık sayısı en az 1 olmalı
            if (sinav.Sekil == SinavSekli.CoktanSecmeli && sinav.KitapcikSayisi < 1)
            {
                ModelState.AddModelError(nameof(sinav.KitapcikSayisi),
                    "Çoktan seçmeli sınavda kitapçık sayısı en az 1 olmalı.");
            }

            if (ModelState.IsValid)
            {
                // Her soru için bir satır oluştur, puanı eşit paylaştır
                decimal soruPuani = Math.Round(sinav.ToplamPuan / sinav.SoruSayisi, 2);
                for (int i = 1; i <= sinav.SoruSayisi; i++)
                {
                    sinav.Sorular.Add(new Soru { SoruNo = i, Puan = soruPuani });
                }

                _context.Add(sinav);
                await _context.SaveChangesAsync();
                return RedirectToAction(nameof(Index));
            }
            ViewData["DersId"] = new SelectList(_context.Dersler, "Id", "DersAdi", sinav.DersId);
            return View(sinav);
        }

        // GET: Sinavlar/Edit/5
        public async Task<IActionResult> Edit(int? id)
        {
            if (id == null)
            {
                return NotFound();
            }

            var sinav = await _context.Sinavlar.FindAsync(id);
            if (sinav == null)
            {
                return NotFound();
            }
            ViewData["DersId"] = new SelectList(_context.Dersler, "Id", "DersAdi", sinav.DersId);
            return View(sinav);
        }

        // POST: Sinavlar/Edit/5
        // To protect from overposting attacks, enable the specific properties you want to bind to.
        // For more details, see http://go.microsoft.com/fwlink/?LinkId=317598.
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(int id, [Bind("Id,Tarih,ToplamPuan,KitapcikSayisi,SoruSayisi,Tur,Sekil,DersId")] Sinav sinav)
        {
            if (id != sinav.Id)
            {
                return NotFound();
            }

            if (ModelState.IsValid)
            {
                try
                {
                    _context.Update(sinav);
                    await _context.SaveChangesAsync();
                }
                catch (DbUpdateConcurrencyException)
                {
                    if (!SinavExists(sinav.Id))
                    {
                        return NotFound();
                    }
                    else
                    {
                        throw;
                    }
                }
                return RedirectToAction(nameof(Index));
            }
            ViewData["DersId"] = new SelectList(_context.Dersler, "Id", "DersAdi", sinav.DersId);
            return View(sinav);
        }

        // GET: Sinavlar/Delete/5
        public async Task<IActionResult> Delete(int? id)
        {
            if (id == null)
            {
                return NotFound();
            }

            var sinav = await _context.Sinavlar
                .Include(s => s.Ders)
                .FirstOrDefaultAsync(m => m.Id == id);
            if (sinav == null)
            {
                return NotFound();
            }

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

            kitapcik = (kitapcik ?? "").Trim().ToUpper();
            anahtarMetni = (anahtarMetni ?? "").Replace(" ", "").Trim().ToUpper();
            var sorular = sinav.Sorular.OrderBy(s => s.SoruNo).ToList();

            // Kontroller: ilk uyan hata mesajı gösterilir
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

            // Bu kitapçık için önceden girilmiş satırlar varsa güncelle, yoksa ekle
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

                        // 1. Adım: Öğrenci sistemde var mı kontrol et
                        var ogrenci = await _context.Ogrenciler.FirstOrDefaultAsync(o => o.OgrenciNo == ogrNo);
                        if (ogrenci == null)
                        {
                            bulunamayanOgrenciler.Add(ogrNo);
                            continue; // Öğrenci yoksa bu satırı atla
                        }

                        // 2. Adım: OgrenciSinav kaydını bul veya oluştur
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
                            await _context.SaveChangesAsync(); // ID oluşması için kaydediyoruz
                        }
                        else
                        {
                            // Eski cevapları temizle (mükerrer okunmayı engellemek için)
                            _context.OgrenciCevaplar.RemoveRange(ogrenciSinav.OgrenciCevaplari);
                            ogrenciSinav.Kitapcik = kitapcik;
                        }

                        // 3. Adım: Öğrencinin harf cevaplarını soru sırasına göre sisteme gir
                        for (int i = 0; i < sorular.Count && i < cevaplar.Length; i++)
                        {
                            string sik = cevaplar[i].ToString();
                            _context.OgrenciCevaplar.Add(new OgrenciCevap
                            {
                                SoruId = sorular[i].Id,
                                OgrenciSinavId = ogrenciSinav.Id,
                                VerilenSik = sik,
                                AlinanPuan = 0 // Puanlama bir sonraki adımda yapılacak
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
                TempData["Hata"] = mesaj; // Uyarı niteliğinde göstermek için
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
