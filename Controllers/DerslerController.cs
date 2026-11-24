using System;
using ClosedXML.Excel;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using System.Security.Claims;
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

        // GET: Dersler (Kullanıcıya özel veya Admin ise tümü)
        public async Task<IActionResult> Index()
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            var isAdmin = User.IsInRole("Admin");

            List<Ders> dersler;

            if (isAdmin)
            {
                dersler = await _context.Dersler.ToListAsync();
            }
            else
            {
                // DersEgitmen tablosu üzerinden sadece giriş yapan hocanın dersleri
                dersler = await _context.DersEgitmenler
                    .Where(de => de.KullaniciId == userId)
                    .Include(de => de.Ders)
                    .Select(de => de.Ders)
                    .ToListAsync();
            }

            return View(dersler);
        }

        // GET: Dersler/Details/5
        public async Task<IActionResult> Details(int? id)
        {
            if (id == null) return NotFound();

            var ders = await _context.Dersler
                .FirstOrDefaultAsync(m => m.Id == id);
            if (ders == null) return NotFound();

            return View(ders);
        }

        // GET: Dersler/Create
        public IActionResult Create()
        {
            return View();
        }

        // POST: Dersler/Create (DersEgitmen tablosuna otomatik kayıt ekler)
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create([Bind("Id,DersAdi,DersKodu,AkademikYil,Donem")] Ders ders)
        {
            if (ModelState.IsValid)
            {
                _context.Add(ders);
                await _context.SaveChangesAsync();

                // Giriş yapan kullanıcıyı bu derse eğitmen olarak bağlıyoruz
                var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
                if (!string.IsNullOrEmpty(userId))
                {
                    var dersEgitmen = new DersEgitmen
                    {
                        DersId = ders.Id,
                        KullaniciId = userId
                    };
                    _context.DersEgitmenler.Add(dersEgitmen);
                    await _context.SaveChangesAsync();
                }

                return RedirectToAction(nameof(Index));
            }
            return View(ders);
        }

        // GET: Dersler/Edit/5
        public async Task<IActionResult> Edit(int? id)
        {
            if (id == null) return NotFound();

            var ders = await _context.Dersler.FindAsync(id);
            if (ders == null) return NotFound();
            return View(ders);
        }

        // POST: Dersler/Edit/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(int id, [Bind("Id,DersAdi,DersKodu,AkademikYil,Donem")] Ders ders)
        {
            if (id != ders.Id) return NotFound();

            if (ModelState.IsValid)
            {
                try
                {
                    _context.Update(ders);
                    await _context.SaveChangesAsync();
                }
                catch (DbUpdateConcurrencyException)
                {
                    if (!DersExists(ders.Id)) return NotFound();
                    else throw;
                }
                return RedirectToAction(nameof(Index));
            }
            return View(ders);
        }

        // GET: Dersler/Delete/5
        public async Task<IActionResult> Delete(int? id)
        {
            if (id == null) return NotFound();

            var ders = await _context.Dersler
                .FirstOrDefaultAsync(m => m.Id == id);
            if (ders == null) return NotFound();

            return View(ders);
        }

        // POST: Dersler/Delete/5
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
            return View(ders);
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

                var ogrenci = _context.Ogrenciler.FirstOrDefault(o => o.OgrenciNo == ogrenciNo);
                if (ogrenci == null)
                {
                    ogrenci = new Ogrenci { OgrenciNo = ogrenciNo, AdSoyad = adSoyad, OgretimTuru = (OgretimTuru)1 };
                    _context.Ogrenciler.Add(ogrenci);
                    _context.SaveChanges();
                }

                bool kayitliMi = _context.DersOgrenciler.Any(d => d.DersId == id && d.OgrenciId == ogrenci.Id);
                if (!kayitliMi)
                {
                    _context.DersOgrenciler.Add(new DersOgrenci { DersId = id, OgrenciId = ogrenci.Id });
                    eklenenSayi++;
                }
            }

            _context.SaveChanges();
            TempData["Basari"] = $"{eklenenSayi} öğrenci listeye başarıyla eklendi.";
            return RedirectToAction("Index");
        }
    }
}