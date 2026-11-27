using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SinavBasariAnalizSistemi.Data;
using SinavBasariAnalizSistemi.Models;

namespace SinavBasariAnalizSistemi.Controllers
{
    [Authorize]
    public class OptikController : Controller
    {
        private readonly AppDbContext _context;
        private readonly UserManager<ApplicationUser> _userManager;

        public OptikController(AppDbContext context, UserManager<ApplicationUser> userManager)
        {
            _context = context;
            _userManager = userManager;
        }

        // Yönerge gereği optik/sınıf listesi yükleme ve not düzenleme yalnızca derse atanmış Öğretim Elemanı / Yardımcı içindir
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

        // 1. ADIM: DOSYA YÜKLEME EKRANI (GET)
        [HttpGet]
        public async Task<IActionResult> DosyaYukle(int id)
        {
            if (!await DerseIslemYetkiliMiAsync(id)) return Forbid();

            var ders = await _context.Dersler.FindAsync(id);
            if (ders == null) return NotFound();

            ViewBag.Ders = ders;
            return View();
        }

        // 1. ADIM: DOSYA YÜKLEME (POST)
        [HttpPost]
        public async Task<IActionResult> DosyaYukle(int id, IFormFile? optikDosya, IFormFile? sinifListesiDosya)
        {
            if (!await DerseIslemYetkiliMiAsync(id)) return Forbid();

            var ders = await _context.Dersler.FindAsync(id);
            if (ders == null) return NotFound();

            int ogretimTuru = 0;
            if (Request.Form.ContainsKey("ogretimTuru") && int.TryParse(Request.Form["ogretimTuru"], out int parsedTur))
            {
                ogretimTuru = parsedTur;
            }

            var optikFile = optikDosya ?? Request.Form.Files["optikDosya"];
            var sinifFile = sinifListesiDosya ?? Request.Form.Files["sinifListesiDosya"];

            if (optikFile == null && sinifFile == null)
            {
                TempData["Hata"] = "Lütfen ilerlemek için en az bir dosya seçin.";
                return RedirectToAction(nameof(DosyaYukle), new { id });
            }

            // 1. SINIF LİSTESİ (.xlsx) OKUMA VE VERİTABANINA KAYDETME
            if (sinifFile != null && sinifFile.Length > 0)
            {
                using var stream = new MemoryStream();
                await sinifFile.CopyToAsync(stream);
                using var workbook = new ClosedXML.Excel.XLWorkbook(stream);
                var worksheet = workbook.Worksheet(1);
                var rows = worksheet.RowsUsed().Skip(1);

                var eskiDersOgrenciler = await _context.DersOgrenciler.Where(d => d.DersId == id).ToListAsync();
                if (eskiDersOgrenciler.Any())
                {
                    _context.DersOgrenciler.RemoveRange(eskiDersOgrenciler);

                    var buDersinSinavlari = await _context.Sinavlar.Where(s => s.DersId == id).Select(s => s.Id).ToListAsync();
                    var eskiSinavSonuclari = await _context.OgrenciSinavlar.Where(os => buDersinSinavlari.Contains(os.SinavId)).ToListAsync();
                    if (eskiSinavSonuclari.Any())
                    {
                        _context.OgrenciSinavlar.RemoveRange(eskiSinavSonuclari);
                    }

                    await _context.SaveChangesAsync();
                }

                var eklenenNumaralar = new HashSet<string>();

                foreach (var row in rows)
                {
                    string ogrenciNo = row.Cell(1).GetString().Trim();
                    string adSoyad = row.Cell(2).GetString().Trim();

                    if (string.IsNullOrEmpty(ogrenciNo) || string.IsNullOrEmpty(adSoyad)) continue;
                    if (!eklenenNumaralar.Add(ogrenciNo)) continue;

                    var ogrenci = await _context.Ogrenciler.FirstOrDefaultAsync(o => o.OgrenciNo == ogrenciNo);
                    if (ogrenci == null)
                    {
                        ogrenci = new Ogrenci
                        {
                            OgrenciNo = ogrenciNo,
                            AdSoyad = adSoyad,
                            OgretimTuru = (OgretimTuru)ogretimTuru
                        };
                        _context.Ogrenciler.Add(ogrenci);
                        await _context.SaveChangesAsync();
                    }
                    else
                    {
                        ogrenci.OgretimTuru = (OgretimTuru)ogretimTuru;
                    }

                    bool kayitVarMi = await _context.DersOgrenciler.AnyAsync(d => d.DersId == id && d.OgrenciId == ogrenci.Id);
                    if (!kayitVarMi)
                    {
                        _context.DersOgrenciler.Add(new DersOgrenci { DersId = id, OgrenciId = ogrenci.Id });
                    }
                }
                await _context.SaveChangesAsync();
            }

            // 2. OPTİK DOSYASI (.txt) OKUMA VE EŞLEŞTİRME
            if (optikFile != null && optikFile.Length > 0)
            {
                using var reader = new StreamReader(optikFile.OpenReadStream());
                var sinifOgrencileri = await _context.DersOgrenciler
                    .Where(d => d.DersId == id)
                    .Include(d => d.Ogrenci)
                    .ToListAsync();

                string cevapAnahtariA = "AABCBDCAACDBADCBDACBDCABD";

                while (!reader.EndOfStream)
                {
                    var satir = await reader.ReadLineAsync();
                    if (string.IsNullOrWhiteSpace(satir)) continue;

                    var parcalar = satir.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                    if (parcalar.Length < 4) continue;

                    string ogrenciNo = parcalar[0].Trim();
                    string cevaplar = parcalar.Last().Trim();

                    var ogrenciKaydi = sinifOgrencileri
                        .FirstOrDefault(s => s.Ogrenci.OgrenciNo != null && s.Ogrenci.OgrenciNo.Trim().Replace(" ", "") == ogrenciNo.Replace(" ", ""));
                    if (ogrenciKaydi != null)
                    {
                        int dogru = 0;
                        string aktifAnahtar = cevapAnahtariA;

                        for (int i = 0; i < Math.Min(cevaplar.Length, aktifAnahtar.Length); i++)
                        {
                            if (cevaplar[i] == ' ') continue;
                            if (cevaplar[i] == aktifAnahtar[i]) dogru++;
                        }

                        decimal hamPuan = (decimal)(dogru * (100.0 / aktifAnahtar.Length));

                        var aktifSinav = await _context.Sinavlar.FirstOrDefaultAsync(s => s.DersId == id);
                        if (aktifSinav == null)
                        {
                            aktifSinav = new Sinav
                            {
                                DersId = id,
                                Tarih = DateTime.Now,
                                ToplamPuan = 100,
                                KitapcikSayisi = 1,
                                SoruSayisi = 25
                            };
                            _context.Sinavlar.Add(aktifSinav);
                            await _context.SaveChangesAsync();
                        }

                        var ogrenciSinav = await _context.OgrenciSinavlar
                            .FirstOrDefaultAsync(os => os.OgrenciId == ogrenciKaydi.OgrenciId && os.SinavId == aktifSinav.Id);

                        if (ogrenciSinav == null)
                        {
                            ogrenciSinav = new OgrenciSinav
                            {
                                OgrenciId = ogrenciKaydi.OgrenciId,
                                SinavId = aktifSinav.Id
                            };
                            _context.OgrenciSinavlar.Add(ogrenciSinav);
                        }

                        ogrenciSinav.Kitapcik = "A";
                        ogrenciSinav.HamPuan = hamPuan;
                        ogrenciSinav.NihaiPuan = hamPuan + ogrenciSinav.BonusPuan;
                    }
                }
                await _context.SaveChangesAsync();
            }

            return RedirectToAction("CevapAnahtari", new { id });
        }

        // 2. ADIM: CEVAP ANAHTARI
        [HttpGet]
        public async Task<IActionResult> CevapAnahtari(int id)
        {
            if (!await DerseIslemYetkiliMiAsync(id)) return Forbid();

            var ders = await _context.Dersler.FindAsync(id);
            if (ders == null) return NotFound();

            ViewBag.Ders = ders;
            return View();
        }

        [HttpGet]
        public IActionResult SablonIndir()
        {
            using var workbook = new ClosedXML.Excel.XLWorkbook();
            var worksheet = workbook.Worksheets.Add("SinifListesi");

            worksheet.Cell(1, 1).Value = "Ogrenci No";
            worksheet.Cell(1, 2).Value = "Ad Soyad";
            worksheet.Cell(1, 1).Style.Font.Bold = true;
            worksheet.Cell(1, 2).Style.Font.Bold = true;

            worksheet.Cell(2, 1).Value = "233301003";
            worksheet.Cell(2, 2).Value = "Helin Uçar";
            worksheet.Cell(3, 1).Value = "233301011";
            worksheet.Cell(3, 2).Value = "Merve Öztürk";
            worksheet.Cell(4, 1).Value = "233301031";
            worksheet.Cell(4, 2).Value = "Zelal Yılmaz";
            worksheet.Cell(5, 1).Value = "233301039";
            worksheet.Cell(5, 2).Value = "Sariye Arıcı";

            worksheet.Columns().AdjustToContents();

            using var stream = new MemoryStream();
            workbook.SaveAs(stream);
            var content = stream.ToArray();

            return File(content, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "OBS_Ornek_Sinif_Listesi.xlsx");
        }

        // 3. ADIM: AKILLI VERİ EŞLEŞTİRME VE ANOMALİ TESPİTİ
        [HttpGet]
        [HttpPost]
        public async Task<IActionResult> VeriEslestirme(int id)
        {
            if (!await DerseIslemYetkiliMiAsync(id)) return Forbid();

            var ders = await _context.Dersler.FindAsync(id);
            if (ders == null) return NotFound();

            var sinifListesi = await _context.DersOgrenciler
                .Where(d => d.DersId == id)
                .Include(d => d.Ogrenci)
                .ToListAsync();

            var ogrenciSinavlari = await _context.OgrenciSinavlar
                .Include(os => os.Ogrenci)
                .Include(os => os.Sinav)
                .Where(os => os.Sinav.DersId == id)
                .ToListAsync();

            var tamEslesenler = new List<DersOgrenci>();
            var benzerEslesenler = new List<object>();
            var eslesmeyenler = new List<DersOgrenci>();

            foreach (var kayit in sinifListesi)
            {
                bool tamVarMi = ogrenciSinavlari.Any(os => os.Ogrenci.OgrenciNo.Trim() == kayit.Ogrenci.OgrenciNo.Trim());
                if (tamVarMi)
                {
                    tamEslesenler.Add(kayit);
                    continue;
                }

                var adBenzeriOptik = ogrenciSinavlari.FirstOrDefault(os =>
                    os.Ogrenci.AdSoyad.Trim().ToLower() == kayit.Ogrenci.AdSoyad.Trim().ToLower()
                );

                if (adBenzeriOptik != null)
                {
                    benzerEslesenler.Add(new
                    {
                        OgrenciNo = kayit.Ogrenci.OgrenciNo,
                        AdSoyad = kayit.Ogrenci.AdSoyad,
                        OptikBilgi = $"{adBenzeriOptik.Ogrenci.OgrenciNo} - {adBenzeriOptik.Ogrenci.AdSoyad} (Numara Farklı)"
                    });
                }
                else
                {
                    eslesmeyenler.Add(kayit);
                }
            }

            ViewBag.Ders = ders;
            ViewBag.ToplamOgrenci = sinifListesi.Count;
            ViewBag.TamEslesenSayisi = tamEslesenler.Count;
            ViewBag.BenzerEslesenler = benzerEslesenler;
            ViewBag.EslesmeyenOgrenciler = eslesmeyenler;

            return View();
        }

        [HttpPost]
        public async Task<IActionResult> VeriEslestirmeIlerle(int id)
        {
            if (!await DerseIslemYetkiliMiAsync(id)) return Forbid();
            return RedirectToAction("NotDuzenleme", new { id });
        }

        // 4. ADIM: NOT DÜZENLEME VE NİHAİ PUANLAR (GET)
        [HttpGet]
        public async Task<IActionResult> NotDuzenleme(int id)
        {
            if (!await DerseIslemYetkiliMiAsync(id)) return Forbid();

            var ders = await _context.Dersler.FindAsync(id);
            if (ders == null) return NotFound();

            var ogrenciSinavlari = await _context.OgrenciSinavlar
                .Include(os => os.Ogrenci)
                .Include(os => os.Sinav)
                .Where(os => os.Sinav.DersId == id)
                .ToListAsync();

            var tekilSinavlar = ogrenciSinavlari
                .GroupBy(os => os.OgrenciId)
                .Select(g => g.OrderByDescending(os => os.HamPuan).First())
                .ToList();

            ViewBag.Ders = ders;
            ViewBag.OgrenciSinavlari = tekilSinavlar;

            return View();
        }

        [HttpPost]
        public async Task<IActionResult> NotDuzenlemeIlerle(int id)
        {
            if (!await DerseIslemYetkiliMiAsync(id)) return Forbid();
            return RedirectToAction("OgrenmeCiktilari", new { id });
        }
    }
}