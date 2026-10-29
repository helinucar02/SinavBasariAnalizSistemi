using System;
using ClosedXML.Excel;
using System.IO;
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
    public class DerslerController : Controller
    {
        private readonly AppDbContext _context;

        public DerslerController(AppDbContext context)
        {
            _context = context;
        }

        // GET: Dersiler
        public async Task<IActionResult> Index()
        {
            return View(await _context.Dersler.ToListAsync());
        }

        // GET: Dersiler/Details/5
        public async Task<IActionResult> Details(int? id)
        {
            if (id == null)
            {
                return NotFound();
            }

            var ders = await _context.Dersler
                .FirstOrDefaultAsync(m => m.Id == id);
            if (ders == null)
            {
                return NotFound();
            }

            return View(ders);
        }

        // GET: Dersiler/Create
        public IActionResult Create()
        {
            return View();
        }

        // POST: Dersiler/Create
        // To protect from overposting attacks, enable the specific properties you want to bind to.
        // For more details, see http://go.microsoft.com/fwlink/?LinkId=317598.
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create([Bind("Id,DersAdi,DersKodu,AkademikYil,Donem")] Ders ders)
        {
            if (ModelState.IsValid)
            {
                _context.Add(ders);
                await _context.SaveChangesAsync();
                return RedirectToAction(nameof(Index));
            }
            return View(ders);
        }

        // GET: Dersiler/Edit/5
        public async Task<IActionResult> Edit(int? id)
        {
            if (id == null)
            {
                return NotFound();
            }

            var ders = await _context.Dersler.FindAsync(id);
            if (ders == null)
            {
                return NotFound();
            }
            return View(ders);
        }

        // POST: Dersiler/Edit/5
        // To protect from overposting attacks, enable the specific properties you want to bind to.
        // For more details, see http://go.microsoft.com/fwlink/?LinkId=317598.
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(int id, [Bind("Id,DersAdi,DersKodu,AkademikYil,Donem")] Ders ders)
        {
            if (id != ders.Id)
            {
                return NotFound();
            }

            if (ModelState.IsValid)
            {
                try
                {
                    _context.Update(ders);
                    await _context.SaveChangesAsync();
                }
                catch (DbUpdateConcurrencyException)
                {
                    if (!DersExists(ders.Id))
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
            return View(ders);
        }

        // GET: Dersiler/Delete/5
        public async Task<IActionResult> Delete(int? id)
        {
            if (id == null)
            {
                return NotFound();
            }

            var ders = await _context.Dersler
                .FirstOrDefaultAsync(m => m.Id == id);
            if (ders == null)
            {
                return NotFound();
            }

            return View(ders);
        }

        // POST: Dersiler/Delete/5
        [HttpPost, ActionName("Delete")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteConfirmed(int id)
        {
            var ders = await _context.Dersler.FindAsync(id);
            if (ders != null)
            {
                _context.Dersler.Remove(ders);
            }

            await _context.SaveChangesAsync();
            return RedirectToAction(nameof(Index));
        }

        private bool DersExists(int id)
        {
            return _context.Dersler.Any(e => e.Id == id);
        }

        // GET: Dersler/SinifListesiYukle/5
        [HttpGet]
        public IActionResult SinifListesiYukle(int id)
        {
            var ders = _context.Dersler.Find(id);
            if (ders == null) return NotFound();
            return View(ders); // Sayfaya dersin bilgisini gönderiyoruz
        }

        // POST: Dersler/SinifListesiYukle/5
        [HttpPost]
        public async Task<IActionResult> SinifListesiYukle(int id, IFormFile excelDosyasi)
        {
            if (excelDosyasi == null || excelDosyasi.Length == 0)
            {
                TempData["Hata"] = "Lütfen geçerli bir Excel dosyası seçin.";
                return RedirectToAction(nameof(SinifListesiYukle), new { id });
            }

            using var stream = new MemoryStream();
            await excelDosyasi.CopyToAsync(stream); // Dosyayı RAM'e alıyoruz
            using var workbook = new XLWorkbook(stream); // ClosedXML ile açıyoruz
            var worksheet = workbook.Worksheet(1); // 1. Sayfayı seç
            var rows = worksheet.RangeUsed().RowsUsed().Skip(1); // 1. satırı (başlık) atla

            int eklenenSayi = 0;

            foreach (var row in rows)
            {
                // A sütunu (1) Öğrenci No, B sütunu (2) Ad Soyad
                string ogrenciNo = row.Cell(1).GetValue<string>().Trim();
                string adSoyad = row.Cell(2).GetValue<string>().Trim();

                if (string.IsNullOrEmpty(ogrenciNo)) continue;

                // 1. Öğrenci sistemde var mı? Yoksa ekle.
                var ogrenci = _context.Ogrenciler.FirstOrDefault(o => o.OgrenciNo == ogrenciNo);
                if (ogrenci == null)
                {
                    ogrenci = new Ogrenci { OgrenciNo = ogrenciNo, AdSoyad = adSoyad, OgretimTuru = (OgretimTuru)1 };
                    _context.Ogrenciler.Add(ogrenci);
                    _context.SaveChanges(); // ID'sini almak için hemen veritabanına yazıyoruz
                }

                // 2. Bu öğrenci BU DERSE zaten kayıtlı mı?
                bool kayitliMi = _context.DersOgrenciler.Any(d => d.DersId == id && d.OgrenciId == ogrenci.Id);
                if (!kayitliMi)
                {
                    _context.DersOgrenciler.Add(new DersOgrenci { DersId = id, OgrenciId = ogrenci.Id });
                    eklenenSayi++;
                }
            }

            _context.SaveChanges(); // Ders kayıtlarını topluca kaydet
            TempData["Basari"] = $"{eklenenSayi} öğrenci listeye başarıyla eklendi.";
            return RedirectToAction("Index");
        }


    }
}
