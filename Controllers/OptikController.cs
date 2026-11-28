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
    public class OptikController : Controller
    {
        private readonly AppDbContext _context;
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly IWebHostEnvironment _environment;

        public OptikController(
            AppDbContext context,
            UserManager<ApplicationUser> userManager,
            IWebHostEnvironment environment)
        {
            _context = context;
            _userManager = userManager;
            _environment = environment;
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
        public async Task<IActionResult> DosyaYukle(int id, int? sinavId = null)
        {
            if (!await DerseIslemYetkiliMiAsync(id)) return Forbid();

            var ders = await _context.Dersler.FindAsync(id);
            if (ders == null) return NotFound();

            Sinav? mevcutSinav = null;
            if (sinavId.HasValue)
            {
                mevcutSinav = await _context.Sinavlar.FirstOrDefaultAsync(s => s.Id == sinavId.Value && s.DersId == id);
            }

            ViewBag.Ders = ders;
            ViewBag.Sinav = mevcutSinav;
            ViewBag.OptikFormAyarlari = await _context.OptikFormAyarlari
                .Where(o => o.AktifMi)
                .OrderByDescending(o => o.Versiyon)
                .ToListAsync();

            return View();
        }

        // 1. ADIM: DOSYA YÜKLEME (POST)
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DosyaYukle(
            int id,
            int? sinavId,
            IFormFile? optikDosya,
            IFormFile? sinifListesiDosya,
            IFormFile? soruDosyasi)
        {
            if (!await DerseIslemYetkiliMiAsync(id)) return Forbid();

            var ders = await _context.Dersler.FindAsync(id);
            if (ders == null) return NotFound();

            var user = await _userManager.GetUserAsync(User);

            int ogretimTuru = 0;
            if (Request.Form.ContainsKey("ogretimTuru") && int.TryParse(Request.Form["ogretimTuru"], out int parsedTur))
            {
                ogretimTuru = parsedTur;
            }

            SinavTuru sinavBileseni = SinavTuru.Vize;
            if (Request.Form.ContainsKey("sinavTuru") && Enum.TryParse<SinavTuru>(Request.Form["sinavTuru"], true, out var parsedBilesen))
            {
                sinavBileseni = parsedBilesen;
            }

            SinavSekli sinavSekli = SinavSekli.CoktanSecmeli;
            if (Request.Form.ContainsKey("sinavSekli") && Enum.TryParse<SinavSekli>(Request.Form["sinavSekli"], true, out var parsedSekil))
            {
                sinavSekli = parsedSekil;
            }

            string? baslik = Request.Form["baslik"].FirstOrDefault()?.Trim();
            int soruSayisi = int.TryParse(Request.Form["soruSayisi"], out int parsedSoruSayisi) && parsedSoruSayisi is >= 1 and <= 100
                ? parsedSoruSayisi
                : 25;
            int kitapcikSayisi = int.TryParse(Request.Form["kitapcikSayisi"], out int parsedKitapcik) && parsedKitapcik is >= 1 and <= 10
                ? parsedKitapcik
                : 1;
            decimal toplamPuan = decimal.TryParse(Request.Form["toplamPuan"], out decimal parsedToplamPuan) && parsedToplamPuan > 0
                ? parsedToplamPuan
                : 100m;
            decimal agirlikYuzdesi = decimal.TryParse(Request.Form["agirlikYuzdesi"], out decimal parsedAgirlik) && parsedAgirlik >= 0
                ? parsedAgirlik
                : 40m;
            int? optikFormAyariId = int.TryParse(Request.Form["optikFormAyariId"], out int parsedOptikId) && parsedOptikId > 0
                ? parsedOptikId
                : null;

            var optikFile = optikDosya ?? Request.Form.Files["optikDosya"];
            var sinifFile = sinifListesiDosya ?? Request.Form.Files["sinifListesiDosya"];
            var soruFile = soruDosyasi ?? Request.Form.Files["soruDosyasi"];

            if (optikFile == null && sinifFile == null && soruFile == null && !sinavId.HasValue)
            {
                TempData["Hata"] = "Lütfen ilerlemek için en az bir dosya seçin.";
                return RedirectToAction(nameof(DosyaYukle), new { id, sinavId });
            }

            Sinav? aktifSinav = null;
            if (sinavId.HasValue)
            {
                aktifSinav = await _context.Sinavlar
                    .Include(s => s.Sorular)
                    .FirstOrDefaultAsync(s => s.Id == sinavId.Value && s.DersId == id);
            }

            if (aktifSinav == null)
            {
                aktifSinav = new Sinav
                {
                    DersId = id,
                    Baslik = string.IsNullOrWhiteSpace(baslik) ? $"{sinavBileseni} ({ders.DersKodu})" : baslik,
                    Tarih = DateTime.Now,
                    ToplamPuan = toplamPuan,
                    AgirlikYuzdesi = agirlikYuzdesi,
                    KitapcikSayisi = sinavSekli == SinavSekli.AcikUclu ? 1 : kitapcikSayisi,
                    SoruSayisi = soruSayisi,
                    Tur = sinavBileseni,
                    Sekil = sinavSekli,
                    OptikFormAyariId = optikFormAyariId
                };

                decimal soruPuani = Math.Round(toplamPuan / soruSayisi, 2);
                for (int i = 1; i <= soruSayisi; i++)
                {
                    aktifSinav.Sorular.Add(new Soru { SoruNo = i, Puan = soruPuani });
                }

                _context.Sinavlar.Add(aktifSinav);
                await _context.SaveChangesAsync();
            }
            else
            {
                if (!string.IsNullOrWhiteSpace(baslik)) aktifSinav.Baslik = baslik;
                aktifSinav.ToplamPuan = toplamPuan;
                aktifSinav.AgirlikYuzdesi = agirlikYuzdesi;
                aktifSinav.KitapcikSayisi = sinavSekli == SinavSekli.AcikUclu ? 1 : kitapcikSayisi;
                aktifSinav.Tur = sinavBileseni;
                aktifSinav.Sekil = sinavSekli;
                if (optikFormAyariId.HasValue) aktifSinav.OptikFormAyariId = optikFormAyariId;
                await _context.SaveChangesAsync();
            }

            // 0. SORU DOSYASI (PDF / WORD) KAYDI
            if (soruFile != null && soruFile.Length > 0)
            {
                var izinliUzantilar = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".pdf", ".doc", ".docx" };
                var uzanti = Path.GetExtension(soruFile.FileName);
                if (izinliUzantilar.Contains(uzanti))
                {
                    var hedefKlasor = Path.Combine(_environment.WebRootPath, "uploads", "sorular");
                    Directory.CreateDirectory(hedefKlasor);
                    var dosyaAdi = $"sinav_{aktifSinav.Id}_{Guid.NewGuid():N}{uzanti}";
                    var tamYol = Path.Combine(hedefKlasor, dosyaAdi);
                    using var fileStream = new FileStream(tamYol, FileMode.Create);
                    await soruFile.CopyToAsync(fileStream);
                }
            }

            // 1. SINIF LİSTESİ (.xlsx) OKUMA VE VERİTABANINA KAYDETME
            if (sinifFile != null && sinifFile.Length > 0)
            {
                using var stream = new MemoryStream();
                await sinifFile.CopyToAsync(stream);
                using var workbook = new XLWorkbook(stream);
                var worksheet = workbook.Worksheet(1);
                var kullanilanSatirlar = worksheet.RangeUsed()?.RowsUsed();
                var rows = kullanilanSatirlar != null
                    ? kullanilanSatirlar.Skip(1).ToList()
                    : new List<IXLRangeRow>();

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
                var optikAyar = optikFormAyariId.HasValue
                    ? await _context.OptikFormAyarlari.FirstOrDefaultAsync(o => o.Id == optikFormAyariId.Value)
                    : await _context.OptikFormAyarlari.Where(o => o.AktifMi).OrderByDescending(o => o.Versiyon).FirstOrDefaultAsync();

                using var reader = new StreamReader(optikFile.OpenReadStream());
                var sinifOgrencileri = await _context.DersOgrenciler
                    .Where(d => d.DersId == id)
                    .Include(d => d.Ogrenci)
                    .ToListAsync();

                var sorular = await _context.Sorular
                    .Where(s => s.SinavId == aktifSinav.Id)
                    .OrderBy(s => s.SoruNo)
                    .ToListAsync();

                string cevapAnahtariA = "AABCBDCAACDBADCBDACBDCABD";

                while (!reader.EndOfStream)
                {
                    var satir = await reader.ReadLineAsync();
                    if (string.IsNullOrWhiteSpace(satir)) continue;

                    string ogrenciNo;
                    string kitapcik;
                    string cevaplar;

                    if (optikAyar != null && satir.Length >= optikAyar.CevapBaslangic)
                    {
                        ogrenciNo = satir.Length >= optikAyar.OgrenciNoBaslangic + optikAyar.OgrenciNoUzunluk
                            ? satir.Substring(optikAyar.OgrenciNoBaslangic, optikAyar.OgrenciNoUzunluk).Trim()
                            : string.Empty;
                        kitapcik = satir.Length >= optikAyar.KitapcikBaslangic + optikAyar.KitapcikUzunluk
                            ? satir.Substring(optikAyar.KitapcikBaslangic, optikAyar.KitapcikUzunluk).Trim().ToUpper()
                            : "A";
                        cevaplar = satir.Substring(optikAyar.CevapBaslangic).Trim().ToUpper();
                    }
                    else
                    {
                        var parcalar = satir.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                        if (parcalar.Length < 2) continue;
                        ogrenciNo = parcalar[0].Trim();
                        kitapcik = parcalar.Length >= 3 ? parcalar[1].Trim().ToUpper() : "A";
                        cevaplar = parcalar.Last().Trim().ToUpper();
                    }

                    if (string.IsNullOrWhiteSpace(ogrenciNo)) continue;

                    var ogrenciKaydi = sinifOgrencileri
                        .FirstOrDefault(s => s.Ogrenci.OgrenciNo != null &&
                                           s.Ogrenci.OgrenciNo.Trim().Replace(" ", "") == ogrenciNo.Replace(" ", ""));

                    if (ogrenciKaydi != null)
                    {
                        int dogru = 0;
                        int karsilastirmaUzunlugu = Math.Min(Math.Min(cevaplar.Length, cevapAnahtariA.Length), sorular.Count > 0 ? sorular.Count : cevapAnahtariA.Length);

                        for (int i = 0; i < karsilastirmaUzunlugu; i++)
                        {
                            if (cevaplar[i] == ' ') continue;
                            if (cevaplar[i] == cevapAnahtariA[i]) dogru++;
                        }

                        int payda = sorular.Count > 0 ? sorular.Count : cevapAnahtariA.Length;
                        decimal hamPuan = Math.Round((decimal)(dogru * ((double)aktifSinav.ToplamPuan / payda)), 2);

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

                        ogrenciSinav.Kitapcik = string.IsNullOrWhiteSpace(kitapcik) ? "A" : kitapcik;
                        ogrenciSinav.HamPuan = hamPuan;
                        ogrenciSinav.NihaiPuan = hamPuan + ogrenciSinav.BonusPuan;
                    }
                }
                await _context.SaveChangesAsync();
            }

            if (user != null)
            {
                _context.DenetimKayitlari.Add(new DenetimKaydi
                {
                    KullaniciId = user.Id,
                    IslemTuru = "SinavDosyaYukleme",
                    Aciklama = $"{ders.DersKodu} dersinde '{aktifSinav.Baslik}' ({aktifSinav.Tur} / {aktifSinav.Sekil}) için 1. adım dosya yüklemesi tamamlandı."
                });
                await _context.SaveChangesAsync();
            }

            return RedirectToAction("CevapAnahtari", new { id, sinavId = aktifSinav.Id });
        }

        // 2. ADIM: CEVAP ANAHTARI
        [HttpGet]
        public async Task<IActionResult> CevapAnahtari(int id, int? sinavId = null)
        {
            if (!await DerseIslemYetkiliMiAsync(id)) return Forbid();

            var ders = await _context.Dersler.FindAsync(id);
            if (ders == null) return NotFound();

            var sinav = sinavId.HasValue
                ? await _context.Sinavlar.Include(s => s.Sorular).FirstOrDefaultAsync(s => s.Id == sinavId.Value && s.DersId == id)
                : await _context.Sinavlar.Include(s => s.Sorular).FirstOrDefaultAsync(s => s.DersId == id);

            ViewBag.Ders = ders;
            ViewBag.Sinav = sinav;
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
        public async Task<IActionResult> VeriEslestirme(int id, int? sinavId = null)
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
                .Where(os => os.Sinav.DersId == id && (!sinavId.HasValue || os.SinavId == sinavId.Value))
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
            ViewBag.SinavId = sinavId;
            ViewBag.ToplamOgrenci = sinifListesi.Count;
            ViewBag.TamEslesenSayisi = tamEslesenler.Count;
            ViewBag.BenzerEslesenler = benzerEslesenler;
            ViewBag.EslesmeyenOgrenciler = eslesmeyenler;

            return View();
        }

        [HttpPost]
        public async Task<IActionResult> VeriEslestirmeIlerle(int id, int? sinavId = null)
        {
            if (!await DerseIslemYetkiliMiAsync(id)) return Forbid();
            return RedirectToAction("NotDuzenleme", new { id, sinavId });
        }

        // 4. ADIM: NOT DÜZENLEME VE NİHAİ PUANLAR (GET)
        [HttpGet]
        public async Task<IActionResult> NotDuzenleme(int id, int? sinavId = null)
        {
            if (!await DerseIslemYetkiliMiAsync(id)) return Forbid();

            var ders = await _context.Dersler.FindAsync(id);
            if (ders == null) return NotFound();

            var ogrenciSinavlari = await _context.OgrenciSinavlar
                .Include(os => os.Ogrenci)
                .Include(os => os.Sinav)
                .Where(os => os.Sinav.DersId == id && (!sinavId.HasValue || os.SinavId == sinavId.Value))
                .ToListAsync();

            var tekilSinavlar = ogrenciSinavlari
                .GroupBy(os => os.OgrenciId)
                .Select(g => g.OrderByDescending(os => os.HamPuan).First())
                .ToList();

            ViewBag.Ders = ders;
            ViewBag.SinavId = sinavId;
            ViewBag.OgrenciSinavlari = tekilSinavlar;

            return View();
        }

        [HttpPost]
        public async Task<IActionResult> NotDuzenlemeIlerle(int id, int? sinavId = null)
        {
            if (!await DerseIslemYetkiliMiAsync(id)) return Forbid();
            return RedirectToAction("OgrenmeCiktilari", new { id, sinavId });
        }
    }
}