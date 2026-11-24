using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SinavBasariAnalizSistemi.Data;
using SinavBasariAnalizSistemi.Models;
using System.Security.Cryptography;

namespace SinavBasariAnalizSistemi.Controllers
{
    [Authorize]
    public class OptikController : Controller
    {
        private readonly AppDbContext _context;

        public OptikController(AppDbContext context)
        {
            _context = context;
        }
        // 1. ADIM: DOSYA YÜKLEME EKRANI(GET)
        [HttpGet]
        public async Task<IActionResult> DosyaYukle(int id)
        {
            var ders = await _context.Dersler.FindAsync(id);
            if (ders == null) return NotFound();

            ViewBag.Ders = ders;
            return View();
        }
        // 1. ADIM: DOSYA YÜKLEME (POST)
        [HttpPost]
        public async Task<IActionResult> DosyaYukle(int id, IFormFile? optikDosya, IFormFile? sinifListesiDosya)
        {
            var ders = await _context.Dersler.FindAsync(id);
            if (ders == null) return NotFound();

            // Öğretim türünü formdan güvenli bir şekilde okuyoruz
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

                // --- YENİ EKLENEN TEMİZLİK BÖLÜMÜ (ESKİ NOTLARI VE LİSTELERİ SIFIRLAR) ---
                var eskiDersOgrenciler = await _context.DersOgrenciler.Where(d => d.DersId == id).ToListAsync();
                if (eskiDersOgrenciler.Any())
                {
                    _context.DersOgrenciler.RemoveRange(eskiDersOgrenciler);

                    // Öğrenci - Ders ilişkilerini sildiğimiz için, bu dersin sınavlarına ait eski notları da temizlemeliyiz.
                    var buDersinSinavlari = await _context.Sinavlar.Where(s => s.DersId == id).Select(s => s.Id).ToListAsync();
                    var eskiSinavSonuclari = await _context.OgrenciSinavlar.Where(os => buDersinSinavlari.Contains(os.SinavId)).ToListAsync();
                    if (eskiSinavSonuclari.Any())
                    {
                        _context.OgrenciSinavlar.RemoveRange(eskiSinavSonuclari);
                    }

                    await _context.SaveChangesAsync();
                }
                // ------------------------------------------------------------------------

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

            // 2. OPTİK DOSYASI (.txt) OKUMA VE AKILLI EŞLEŞTİRME
            if (optikFile != null && optikFile.Length > 0)
            {
                using var reader = new StreamReader(optikFile.OpenReadStream());
                var sinifOgrencileri = await _context.DersOgrenciler
                    .Where(d => d.DersId == id)
                    .Include(d => d.Ogrenci)
                    .ToListAsync();

                // YENİ VE GERÇEK CEVAP ANAHTARI:
                string cevapAnahtariA = "AABCBDCAACDBADCBDACBDCABD";

                while (!reader.EndOfStream)
                {
                    var satir = await reader.ReadLineAsync();
                    if (string.IsNullOrWhiteSpace(satir)) continue;

                    // SATIRI BOŞLUKLARDAN PARÇALA (İsim uzunluğu veya boşluk sayısı önemsizleşir)
                    var parcalar = satir.Split(' ', StringSplitOptions.RemoveEmptyEntries);

                    // Eğer satırda yeterli veri yoksa (örn: en az No, Kitapçık, İsim, Cevaplar olmalı) atla
                    if (parcalar.Length < 4) continue;

                    // İlk parça her zaman Öğrenci Numarasıdır (Örn: 233301031)
                    string ogrenciNo = parcalar[0].Trim();

                    // Son parça her zaman Cevaplardır (Örn: AABCBDCAAC...)
                    string cevaplar = parcalar.Last().Trim();

                    // YENİ HALİ (Zorunlu ve Kesin Eşleştirme):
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

                        var ogrenciSinav = await _context.OgrenciSinavlar
                            .FirstOrDefaultAsync(os => os.OgrenciId == ogrenciKaydi.OgrenciId);

                        if (ogrenciSinav == null)
                        {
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

        // ==========================================
        // 2. ADIM: CEVAP ANAHTARI (Sıradaki aşama)
        // ==========================================
        [HttpGet]
        public async Task<IActionResult> CevapAnahtari(int id)
        {
            var ders = await _context.Dersler.FindAsync(id);
            if (ders == null) return NotFound();

            ViewBag.Ders = ders;
            return View();
        }
        // Sınıf Listesi İçin Dinamik Örnek Excel Şablonu İndirme
        [HttpGet]
        public IActionResult SablonIndir()
        {
            using var workbook = new ClosedXML.Excel.XLWorkbook();
            var worksheet = workbook.Worksheets.Add("SinifListesi");

            // Başlıklar
            worksheet.Cell(1, 1).Value = "Ogrenci No";
            worksheet.Cell(1, 2).Value = "Ad Soyad";
            worksheet.Cell(1, 1).Style.Font.Bold = true;
            worksheet.Cell(1, 2).Style.Font.Bold = true;

            // İçine senin projedeki arkadaşlarını örnek olarak ekleyelim (Özgünlük)
            worksheet.Cell(2, 1).Value = "233301003";
            worksheet.Cell(2, 2).Value = "Helin Uçar";
            worksheet.Cell(3, 1).Value = "233301011";
            worksheet.Cell(3, 2).Value = "Merve Öztürk";
            worksheet.Cell(4, 1).Value = "233301031";
            worksheet.Cell(4, 2).Value = "Zelal Yılmaz";
            worksheet.Cell(5, 1).Value = "233301039";
            worksheet.Cell(5, 2).Value = "Sariye Arıcı";

            worksheet.Columns().AdjustToContents(); // Sütun genişliklerini otomatik ayarla

            using var stream = new MemoryStream();
            workbook.SaveAs(stream);
            var content = stream.ToArray();

            return File(content, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "OBS_Ornek_Sinif_Listesi.xlsx");
        }
        // ==========================================
        // 3. ADIM: AKILLI VERİ EŞLEŞTİRME VE ANOMALİ TESPİTİ
        // ==========================================
        [HttpGet]
        [HttpPost]
        public async Task<IActionResult> VeriEslestirme(int id)
        {
            var ders = await _context.Dersler.FindAsync(id);
            if (ders == null) return NotFound();

            // 1. Sınıf Listesi (Excel'den derse kayıtlı olanlar)
            var sinifListesi = await _context.DersOgrenciler
                .Where(d => d.DersId == id)
                .Include(d => d.Ogrenci)
                .ToListAsync();

            // 2. Optik Dosyasından Okunup Sınava Girenler
            var ogrenciSinavlari = await _context.OgrenciSinavlar
                .Include(os => os.Ogrenci)
                .ToListAsync();

            var tamEslesenler = new List<DersOgrenci>();
            var benzerEslesenler = new List<object>(); // Benzer / Yapay Zeka eşleşmeleri için dinamik liste
            var eslesmeyenler = new List<DersOgrenci>();

            foreach (var kayit in sinifListesi)
            {
                // A. Numarası birebir eşleşenler
                bool tamVarMi = ogrenciSinavlari.Any(os => os.Ogrenci.OgrenciNo.Trim() == kayit.Ogrenci.OgrenciNo.Trim());
                if (tamVarMi)
                {
                    tamEslesenler.Add(kayit);
                    continue;
                }

                // B. Numarası tutmuyor ama ADI SOYADI birebir aynı olanlar (Örn: Ahmet Yılmaz - Numara kayması / optik okuma hatası)
                var adBenzeriOptik = ogrenciSinavlari.FirstOrDefault(os => 
                    os.Ogrenci.AdSoyad.Trim().ToLower() == kayit.Ogrenci.AdSoyad.Trim().ToLower()
                );

                if (adBenzeriOptik != null)
                {
                    // Yapay Zeka / Akıllı Eşleşme Havuzuna Atıyoruz
                    benzerEslesenler.Add(new {
                        OgrenciNo = kayit.Ogrenci.OgrenciNo,
                        AdSoyad = kayit.Ogrenci.AdSoyad,
                        OptikBilgi = $"{adBenzeriOptik.Ogrenci.OgrenciNo} - {adBenzeriOptik.Ogrenci.AdSoyad} (Numara Farklı)"
                    });
                }
                else
                {
                    // C. Hiçbir şekilde eşleşmeyenler -> Sınava Girmemiş (GİRMEDİ)
                    eslesmeyenler.Add(kayit);
                }
            }

            ViewBag.Ders = ders;
            ViewBag.ToplamOgrenci = sinifListesi.Count;
            ViewBag.TamEslesenSayisi = tamEslesenler.Count;
            ViewBag.BenzerEslesenler = benzerEslesenler;
            ViewBag.EslesmeyenOgrenciler = eslesmeyenler;

            return View(); // Eksik olan return kelimesi eklendi
            
        }
        // 3. Adımdan 4. Adıma Geçiş Metodu
        [HttpPost]
        public IActionResult VeriEslestirmeIlerle(int id)
        {
            return RedirectToAction("NotDuzenleme", new { id });
        }
        // ==========================================
        // 4. ADIM: NOT DÜZENLEME VE NİHAİ PUANLAR (GET)
        // ==========================================
        [HttpGet]
        public async Task<IActionResult> NotDuzenleme(int id)
        {
            var ders = await _context.Dersler.FindAsync(id);
            if (ders == null) return NotFound();

            // Aynı öğrencinin birden fazla sınav kaydı gelmesini engellemek için ÖğrenciId'ye göre tekilleştiriyoruz (GroupBy)
            var ogrenciSinavlari = await _context.OgrenciSinavlar
                .Include(os => os.Ogrenci)
                .ToListAsync();

            // Eğer mükerrer kayıt varsa her öğrenci için en yüksek puanlı veya son kaydı alalım
            var tekilSinavlar = ogrenciSinavlari
                .GroupBy(os => os.OgrenciId)
                .Select(g => g.OrderByDescending(os => os.HamPuan).First())
                .ToList();

            ViewBag.Ders = ders;
            ViewBag.OgrenciSinavlari = tekilSinavlar;

            return View();
        }

        // 4. Adımdan 5. Adıma (Öğrenme Çıktıları) Geçiş (POST)
        [HttpPost]
        public IActionResult NotDuzenlemeIlerle(int id)
        {
            return RedirectToAction("OgrenmeCiktilari", new { id });
        }
    }
}