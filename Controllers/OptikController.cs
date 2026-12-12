using ClosedXML.Excel;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SinavBasariAnalizSistemi.Data;
using SinavBasariAnalizSistemi.Models;
using SinavBasariAnalizSistemi.Services;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace SinavBasariAnalizSistemi.Controllers
{
    [Authorize]
    public partial class OptikController : Controller
    {
        private readonly AppDbContext _context;
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly IWebHostEnvironment _environment;
        private readonly IYapayZekaEslesmeServisi _yapayZekaServisi;
        private readonly SinavAnalizRaporServisi _raporServisi;

        public OptikController(
            AppDbContext context,
            UserManager<ApplicationUser> userManager,
            IWebHostEnvironment environment,
            IYapayZekaEslesmeServisi yapayZekaServisi,
            SinavAnalizRaporServisi raporServisi)
        {
            _context = context;
            _userManager = userManager;
            _environment = environment;
            _yapayZekaServisi = yapayZekaServisi;
            _raporServisi = raporServisi;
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

            var optikFile = optikDosya ?? Request.Form.Files["optikDosya"];
            var sinifFile = sinifListesiDosya ?? Request.Form.Files["sinifListesiDosya"];
            var soruFile = soruDosyasi ?? Request.Form.Files["soruDosyasi"];

            if (optikFile == null && sinifFile == null && soruFile == null && !sinavId.HasValue)
            {
                TempData["Hata"] = "Lütfen ilerlemek için en az bir dosya seçin.";
                return RedirectToAction(nameof(DosyaYukle), new { id, sinavId });
            }

            Sinav? aktifSinav = sinavId.HasValue
                ? await _context.Sinavlar.Include(s => s.Sorular).FirstOrDefaultAsync(s => s.Id == sinavId.Value && s.DersId == id)
                : await _context.Sinavlar.Include(s => s.Sorular).FirstOrDefaultAsync(s => s.DersId == id && s.Tur == sinavBileseni);

            SinavSekli varsayilanSoruTipi = sinavSekli == SinavSekli.AcikUclu
                ? SinavSekli.AcikUclu
                : SinavSekli.CoktanSecmeli;

            if (aktifSinav == null)
            {
                aktifSinav = new Sinav
                {
                    DersId = id,
                    Baslik = $"{sinavBileseni} ({ders.DersKodu})",
                    Tarih = DateTime.Now,
                    ToplamPuan = toplamPuan,
                    AgirlikYuzdesi = agirlikYuzdesi,
                    KitapcikSayisi = sinavSekli == SinavSekli.AcikUclu ? 1 : kitapcikSayisi,
                    SoruSayisi = soruSayisi,
                    Tur = sinavBileseni,
                    Sekil = sinavSekli
                };

                decimal soruPuani = Math.Round(toplamPuan / soruSayisi, 2);
                for (int i = 1; i <= soruSayisi; i++)
                {
                    aktifSinav.Sorular.Add(new Soru
                    {
                        SoruNo = i,
                        Puan = soruPuani,
                        SoruTipi = varsayilanSoruTipi
                    });
                }

                _context.Sinavlar.Add(aktifSinav);
                await _context.SaveChangesAsync();
            }
            else
            {
                aktifSinav.Baslik = $"{sinavBileseni} ({ders.DersKodu})";
                aktifSinav.Tarih = DateTime.Now;
                aktifSinav.ToplamPuan = toplamPuan;
                aktifSinav.AgirlikYuzdesi = agirlikYuzdesi;
                aktifSinav.KitapcikSayisi = sinavSekli == SinavSekli.AcikUclu ? 1 : kitapcikSayisi;
                aktifSinav.Tur = sinavBileseni;
                aktifSinav.Sekil = sinavSekli;

                decimal soruPuani = Math.Round(toplamPuan / soruSayisi, 2);
                if (aktifSinav.SoruSayisi != soruSayisi || aktifSinav.Sorular.Count != soruSayisi)
                {
                    _context.Sorular.RemoveRange(aktifSinav.Sorular);
                    aktifSinav.SoruSayisi = soruSayisi;
                    for (int i = 1; i <= soruSayisi; i++)
                    {
                        _context.Sorular.Add(new Soru
                        {
                            SinavId = aktifSinav.Id,
                            SoruNo = i,
                            Puan = soruPuani,
                            SoruTipi = varsayilanSoruTipi
                        });
                    }
                }
                else
                {
                    foreach (var s in aktifSinav.Sorular)
                    {
                        s.Puan = soruPuani;
                        s.SoruTipi = varsayilanSoruTipi;
                    }
                }

                await _context.SaveChangesAsync();
            }

            // 0. SORU DOSYASI (PDF / WORD) KAYDI VE METİN/GÖRSEL AYRIŞTIRMA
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
                    using (var fileStream = new FileStream(tamYol, FileMode.Create))
                    {
                        await soruFile.CopyToAsync(fileStream);
                    }

                    if (uzanti.Equals(".docx", StringComparison.OrdinalIgnoreCase))
                    {
                        var ayrilanSorular = SoruDosyaOkuyucu.DocxDetayliAyristir(tamYol);
                        var dbSorular = await _context.Sorular
                            .Where(s => s.SinavId == aktifSinav.Id)
                            .ToListAsync();

                        foreach (var dbSoru in dbSorular)
                        {
                            if (ayrilanSorular.TryGetValue(dbSoru.SoruNo, out var veri))
                            {
                                string gorselEtiketleri = string.Empty;
                                if (veri.Gorseller.Count > 0)
                                {
                                    var etiketListesi = new List<string>();
                                    for (int gIdx = 0; gIdx < veri.Gorseller.Count; gIdx++)
                                    {
                                        var gorsel = veri.Gorseller[gIdx];
                                        string uz = gorsel.MimeType switch
                                        {
                                            "image/jpeg" => ".jpg",
                                            "image/webp" => ".webp",
                                            _ => ".png"
                                        };
                                        string gDosyaAdi = $"s{aktifSinav.Id}_q{dbSoru.SoruNo}_{gIdx + 1}_{Guid.NewGuid():N}{uz}";
                                        string gTamYol = Path.Combine(hedefKlasor, gDosyaAdi);
                                        await System.IO.File.WriteAllBytesAsync(gTamYol, gorsel.Bytes);
                                        etiketListesi.Add($"[Görsel: /uploads/sorular/{gDosyaAdi}]");
                                    }
                                    gorselEtiketleri = "\n" + string.Join(" ", etiketListesi);
                                }

                                dbSoru.Metin = (veri.SoruMetni + gorselEtiketleri).Trim();
                                if (veri.Secenekler.Count > 0)
                                {
                                    dbSoru.SeceneklerJson = JsonSerializer.Serialize(veri.Secenekler);
                                }
                            }
                        }

                        await _context.SaveChangesAsync();
                    }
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
                            AdSoyad = adSoyad
                        };
                        _context.Ogrenciler.Add(ogrenci);
                        await _context.SaveChangesAsync();
                    }

                    bool kayitVarMi = await _context.DersOgrenciler.AnyAsync(d => d.DersId == id && d.OgrenciId == ogrenci.Id);
                    if (!kayitVarMi)
                    {
                        _context.DersOgrenciler.Add(new DersOgrenci { DersId = id, OgrenciId = ogrenci.Id });
                    }
                }
                await _context.SaveChangesAsync();
            }

            // 2. OPTİK DOSYASI (.txt) OKUMA
            if (optikFile != null && optikFile.Length > 0)
            {
                using var reader = new StreamReader(optikFile.OpenReadStream());
                var sinifOgrencileri = await _context.DersOgrenciler
                    .Where(d => d.DersId == id)
                    .Include(d => d.Ogrenci)
                    .ToListAsync();

                var sorular = await _context.Sorular
                    .Where(s => s.SinavId == aktifSinav.Id)
                    .OrderBy(s => s.SoruNo)
                    .ToListAsync();

                var anahtarSatirlari = new List<string>();

                while (!reader.EndOfStream)
                {
                    var satir = await reader.ReadLineAsync();
                    if (string.IsNullOrWhiteSpace(satir)) continue;

                    if (!OptikAyristirici.OptikSatirAyristir(satir, out bool anahtarMi, out string ogrenciNo, out string kitapcik, out string cevaplar))
                        continue;

                    if (anahtarMi)
                    {
                        anahtarSatirlari.Add($"{ogrenciNo} {kitapcik} {cevaplar}");
                        continue;
                    }

                    var ogrenciKaydi = sinifOgrencileri
                        .FirstOrDefault(s => OptikAyristirici.RakamlariTemizle(s.Ogrenci.OgrenciNo) == ogrenciNo);

                    Ogrenci? hedefOgrenci = ogrenciKaydi?.Ogrenci;

                    if (hedefOgrenci == null && !string.IsNullOrWhiteSpace(ogrenciNo))
                    {
                        hedefOgrenci = await _context.Ogrenciler
                            .FirstOrDefaultAsync(o => o.OgrenciNo == ogrenciNo);

                        if (hedefOgrenci == null)
                        {
                            string temizSatir = Regex.Replace(satir.Trim(), @"\s+", " ");
                            var sonDiziMatch = Regex.Match(temizSatir, @"([A-Ea-e\-]+)$");
                            string solKisim = sonDiziMatch.Success ? temizSatir[..sonDiziMatch.Index].Trim() : temizSatir;
                            string optikAdSoyad = Regex.Replace(solKisim, @"^[\d\s]+(?:\d+\s+)?", "").Trim();

                            hedefOgrenci = new Ogrenci
                            {
                                OgrenciNo = ogrenciNo,
                                AdSoyad = string.IsNullOrWhiteSpace(optikAdSoyad) ? $"Optik Kaydı ({ogrenciNo})" : optikAdSoyad
                            };
                            _context.Ogrenciler.Add(hedefOgrenci);
                            await _context.SaveChangesAsync();
                        }
                    }

                    if (hedefOgrenci != null)
                    {
                        var ogrenciSinav = await _context.OgrenciSinavlar
                            .Include(os => os.OgrenciCevaplari)
                            .FirstOrDefaultAsync(os => os.OgrenciId == hedefOgrenci.Id && os.SinavId == aktifSinav.Id);

                        if (ogrenciSinav == null)
                        {
                            ogrenciSinav = new OgrenciSinav
                            {
                                OgrenciId = hedefOgrenci.Id,
                                SinavId = aktifSinav.Id
                            };
                            _context.OgrenciSinavlar.Add(ogrenciSinav);
                            await _context.SaveChangesAsync();
                        }

                        ogrenciSinav.Kitapcik = kitapcik;

                        for (int i = 0; i < sorular.Count; i++)
                        {
                            string verilenCevap = i < cevaplar.Length && cevaplar[i] != ' ' && cevaplar[i] != '-'
                                ? cevaplar[i].ToString()
                                : string.Empty;

                            var mevcutCevap = ogrenciSinav.OgrenciCevaplari.FirstOrDefault(oc => oc.SoruId == sorular[i].Id);
                            if (mevcutCevap == null)
                            {
                                _context.OgrenciCevaplar.Add(new OgrenciCevap
                                {
                                    OgrenciSinavId = ogrenciSinav.Id,
                                    SoruId = sorular[i].Id,
                                    VerilenSik = verilenCevap
                                });
                            }
                            else
                            {
                                mevcutCevap.VerilenSik = verilenCevap;
                            }
                        }
                    }
                }

                if (anahtarSatirlari.Any())
                {
                    TempData[$"OptikAnahtarSatirlari_{aktifSinav.Id}"] = JsonSerializer.Serialize(anahtarSatirlari);
                }

                await _context.SaveChangesAsync();
            }

            if (user != null)
            {
                _context.DenetimKayitlari.Add(new DenetimKaydi
                {
                    KullaniciId = user.Id,
                    IslemTuru = "SinavDosyaYukleme",
                    Aciklama = $"{ders.DersKodu} dersinde '{aktifSinav.Baslik}' ({aktifSinav.Tur} / {aktifSinav.Sekil}) için 1. adım dosya yüklemesi tamamlandı.",
                    Tarih = DateTime.Now
                });
                await _context.SaveChangesAsync();
            }

            if (aktifSinav.Sekil == SinavSekli.AcikUclu)
            {
                return RedirectToAction("SoruTanimla", "AcikUcluSinav", new { id, sinavId = aktifSinav.Id });
            }

            return RedirectToAction(nameof(CevapAnahtari), new { id, sinavId = aktifSinav.Id });
        }

        // TEST / TASLAK SINAV SİLME
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SinavSil(int id, int sinavId)
        {
            if (!await DerseIslemYetkiliMiAsync(id)) return Forbid();

            var oncekiTimeout = _context.Database.GetCommandTimeout();
            _context.Database.SetCommandTimeout(120);

            try
            {
                var sinavVarMi = await _context.Sinavlar
                    .AnyAsync(s => s.Id == sinavId && s.DersId == id);

                if (sinavVarMi)
                {
                    var ogrenciSinavIdleri = await _context.OgrenciSinavlar
                        .Where(os => os.SinavId == sinavId)
                        .Select(os => os.Id)
                        .ToListAsync();

                    if (ogrenciSinavIdleri.Count > 0)
                    {
                        await _context.OgrenciCevaplar
                            .Where(oc => ogrenciSinavIdleri.Contains(oc.OgrenciSinavId))
                            .ExecuteDeleteAsync();

                        await _context.OgrenciSinavlar
                            .Where(os => os.SinavId == sinavId)
                            .ExecuteDeleteAsync();
                    }

                    var soruIdleri = await _context.Sorular
                        .Where(so => so.SinavId == sinavId)
                        .Select(so => so.Id)
                        .ToListAsync();

                    if (soruIdleri.Count > 0)
                    {
                        await _context.SoruOgrenmeCiktilari
                            .Where(soc => soruIdleri.Contains(soc.SoruId))
                            .ExecuteDeleteAsync();

                        await _context.CevapAnahtarlari
                            .Where(ca => soruIdleri.Contains(ca.SoruId))
                            .ExecuteDeleteAsync();

                        await _context.Sorular
                            .Where(so => so.SinavId == sinavId)
                            .ExecuteDeleteAsync();
                    }

                    await _context.KitapcikSoruEslestirmeleri
                        .Where(k => k.SinavId == sinavId)
                        .ExecuteDeleteAsync();

                    await _context.SupheliOptikKayitlari
                        .Where(sk => sk.SinavId == sinavId)
                        .ExecuteDeleteAsync();

                    await _context.Sinavlar
                        .Where(s => s.Id == sinavId && s.DersId == id)
                        .ExecuteDeleteAsync();

                    TempData["Basari"] = "Sınav kaydı silindi.";
                }
            }
            finally
            {
                _context.Database.SetCommandTimeout(oncekiTimeout);
            }

            return RedirectToAction("Details", "Dersler", new { id });
        }

        // 2. ADIM: CEVAP ANAHTARI (GET)
        [HttpGet]
        [ActionName("CevapAnahtari")]
        public async Task<IActionResult> CevapAnahtariGoruntule(int id, int? sinavId = null)
        {
            if (!await DerseIslemYetkiliMiAsync(id)) return Forbid();

            var ders = await _context.Dersler.FindAsync(id);
            if (ders == null) return NotFound();

            var sinav = sinavId.HasValue
                ? await _context.Sinavlar
                    .Include(s => s.Sorular)
                        .ThenInclude(so => so.CevapAnahtarlari)
                    .FirstOrDefaultAsync(s => s.Id == sinavId.Value && s.DersId == id)
                : await _context.Sinavlar
                    .Include(s => s.Sorular)
                        .ThenInclude(so => so.CevapAnahtarlari)
                    .OrderByDescending(s => s.Id)
                    .FirstOrDefaultAsync(s => s.DersId == id);

            var mevcutAnahtarlar = new Dictionary<string, string>();
            var optikSatirlar = new List<string>();

            if (sinav != null)
            {
                foreach (var soru in sinav.Sorular)
                {
                    foreach (var ca in soru.CevapAnahtarlari)
                    {
                        mevcutAnahtarlar[$"{ca.Kitapcik}_{soru.SoruNo}"] = ca.DogruSiklar;
                    }
                }

                string tempKey = $"OptikAnahtarSatirlari_{sinav.Id}";
                if (TempData.Peek(tempKey) is string jsonSatirlar && !string.IsNullOrWhiteSpace(jsonSatirlar))
                {
                    var kayitliAnahtarSatirlari = JsonSerializer.Deserialize<List<string>>(jsonSatirlar);
                    if (kayitliAnahtarSatirlari != null)
                    {
                        optikSatirlar.AddRange(kayitliAnahtarSatirlari);
                    }
                }

                var ogrenciOptikler = await _context.OgrenciSinavlar
                    .Where(os => os.SinavId == sinav.Id)
                    .Include(os => os.Ogrenci)
                    .Include(os => os.OgrenciCevaplari)
                        .ThenInclude(oc => oc.Soru)
                    .Take(20)
                    .ToListAsync();

                foreach (var os in ogrenciOptikler)
                {
                    var dizi = os.OgrenciCevaplari
                        .OrderBy(oc => oc.Soru.SoruNo)
                        .Select(oc => string.IsNullOrWhiteSpace(oc.VerilenSik) ? "-" : oc.VerilenSik);
                    string cevapStr = string.Join("", dizi);
                    if (!string.IsNullOrWhiteSpace(cevapStr))
                    {
                        optikSatirlar.Add($"{os.Ogrenci.OgrenciNo} {os.Kitapcik} {cevapStr}");
                    }
                }
            }

            ViewBag.Ders = ders;
            ViewBag.Sinav = sinav;
            ViewBag.MevcutAnahtarlar = mevcutAnahtarlar;
            ViewBag.OptikSatirlar = optikSatirlar;
            return View("CevapAnahtari");
        }

        // 2. ADIM: CEVAP ANAHTARI KAYDETME VE PUANLAMA (POST)
        [HttpPost]
        [ValidateAntiForgeryToken]
        [ActionName("CevapAnahtari")]
        public async Task<IActionResult> CevapAnahtariKaydet(int id, int? sinavId = null)
        {
            if (!await DerseIslemYetkiliMiAsync(id)) return Forbid();

            var ders = await _context.Dersler.FindAsync(id);
            if (ders == null) return NotFound();

            var user = await _userManager.GetUserAsync(User);

            int parsedSinavId = sinavId ?? (int.TryParse(Request.Form["sinavId"], out int sId) ? sId : 0);
            var sinav = parsedSinavId > 0
                ? await _context.Sinavlar
                    .Include(s => s.Sorular)
                        .ThenInclude(so => so.CevapAnahtarlari)
                    .FirstOrDefaultAsync(s => s.Id == parsedSinavId && s.DersId == id)
                : await _context.Sinavlar
                    .Include(s => s.Sorular)
                        .ThenInclude(so => so.CevapAnahtarlari)
                    .OrderByDescending(s => s.Id)
                    .FirstOrDefaultAsync(s => s.DersId == id);

            if (sinav == null)
            {
                TempData["Hata"] = "İlgili sınav kaydı bulunamadı. Lütfen önce 1. adımda sınav oluşturun.";
                return RedirectToAction(nameof(DosyaYukle), new { id });
            }

            int soruSayisi = sinav.SoruSayisi > 0 ? sinav.SoruSayisi : 25;
            int kitapcikSayisi = Math.Max(1, sinav.KitapcikSayisi);
            bool cokluSikAktif = Request.Form["CokluSik"].ToString().Contains("true", StringComparison.OrdinalIgnoreCase);
            bool dinamikPuanAktif = Request.Form["DinamikPuan"].ToString().Contains("true", StringComparison.OrdinalIgnoreCase);

            var sorularSirali = sinav.Sorular.OrderBy(s => s.SoruNo).ToList();
            if (sorularSirali.Count != soruSayisi)
            {
                _context.CevapAnahtarlari.RemoveRange(sinav.Sorular.SelectMany(so => so.CevapAnahtarlari));
                _context.Sorular.RemoveRange(sinav.Sorular);
                sorularSirali.Clear();

                decimal varsayilanPuan = Math.Round(sinav.ToplamPuan / soruSayisi, 2);
                for (int i = 1; i <= soruSayisi; i++)
                {
                    var yeniSoru = new Soru
                    {
                        SinavId = sinav.Id,
                        SoruNo = i,
                        Puan = varsayilanPuan
                    };
                    _context.Sorular.Add(yeniSoru);
                    sorularSirali.Add(yeniSoru);
                }
                await _context.SaveChangesAsync();
            }

            var anahtarSozlugu = new Dictionary<string, string>();
            var kitapcikIptalSozlugu = new Dictionary<string, bool>();

            for (int i = 1; i <= soruSayisi; i++)
            {
                var soru = sorularSirali.FirstOrDefault(s => s.SoruNo == i);
                if (soru == null) continue;

                if (sinav.Sekil == SinavSekli.Karma &&
                    Enum.TryParse<SinavSekli>(Request.Form[$"SoruTipi_{i}"], true, out var secilenSoruTipi))
                {
                    soru.SoruTipi = secilenSoruTipi;
                }

                bool aKitapcikIptal = Request.Form[$"Iptal_A_{i}"].ToString().Contains("true", StringComparison.OrdinalIgnoreCase);
                soru.IptalEdildiMi = aKitapcikIptal;
                soru.CokluDogruSik = cokluSikAktif;

                if (decimal.TryParse(
                    Request.Form[$"Puan_A_{i}"].ToString().Replace(",", "."),
                    NumberStyles.Any,
                    CultureInfo.InvariantCulture,
                    out decimal girilenPuan) && girilenPuan >= 0)
                {
                    soru.Puan = Math.Round(girilenPuan, 2);
                }

                for (int k = 0; k < kitapcikSayisi; k++)
                {
                    string kitapcikHarf = ((char)('A' + k)).ToString();
                    bool buKitapciktaIptal = Request.Form[$"Iptal_{kitapcikHarf}_{i}"].ToString().Contains("true", StringComparison.OrdinalIgnoreCase);
                    kitapcikIptalSozlugu[$"{kitapcikHarf}_{soru.Id}"] = buKitapciktaIptal;

                    string rawCevap = Request.Form[$"Cevap_{kitapcikHarf}_{i}"].ToString().Trim().ToUpper();
                    string temizCevap = new string(rawCevap.Where(c => c is >= 'A' and <= 'E').Distinct().OrderBy(c => c).ToArray());
                    string kayitDegeri = buKitapciktaIptal ? "IPTAL" : temizCevap;

                    anahtarSozlugu[$"{kitapcikHarf}_{soru.Id}"] = kayitDegeri;

                    var mevcutKayit = soru.CevapAnahtarlari.FirstOrDefault(ca => ca.Kitapcik == kitapcikHarf);
                    if (mevcutKayit == null)
                    {
                        _context.CevapAnahtarlari.Add(new CevapAnahtari
                        {
                            SoruId = soru.Id,
                            Kitapcik = kitapcikHarf,
                            DogruSiklar = kayitDegeri
                        });
                    }
                    else
                    {
                        mevcutKayit.DogruSiklar = kayitDegeri;
                    }
                }
            }

            await _context.SaveChangesAsync();

            var ogrenciSinavlari = await _context.OgrenciSinavlar
                .Where(os => os.SinavId == sinav.Id)
                .Include(os => os.OgrenciCevaplari)
                .ToListAsync();

            foreach (var os in ogrenciSinavlari)
            {
                string kitapcik = string.IsNullOrWhiteSpace(os.Kitapcik) ? "A" : os.Kitapcik.Trim().ToUpper();
                decimal toplamHamPuan = 0m;

                int aktifSoruSayisiBuKitapcik = sorularSirali.Count(s =>
                    !(kitapcikIptalSozlugu.TryGetValue($"{kitapcik}_{s.Id}", out bool ipt) && ipt));

                decimal dinamikBirimPuan = (dinamikPuanAktif && aktifSoruSayisiBuKitapcik > 0)
                    ? Math.Round(sinav.ToplamPuan / aktifSoruSayisiBuKitapcik, 4)
                    : 0m;

                foreach (var soru in sorularSirali)
                {
                    bool buKitapciktaIptal = kitapcikIptalSozlugu.TryGetValue($"{kitapcik}_{soru.Id}", out bool iptalDurumu) && iptalDurumu;
                    if (buKitapciktaIptal || soru.SoruTipi == SinavSekli.AcikUclu) continue;

                    string anahtarKey = $"{kitapcik}_{soru.Id}";
                    if (!anahtarSozlugu.TryGetValue(anahtarKey, out string? dogruSiklar) || string.IsNullOrEmpty(dogruSiklar))
                    {
                        anahtarSozlugu.TryGetValue($"A_{soru.Id}", out dogruSiklar);
                    }

                    if (dogruSiklar == "IPTAL") continue;

                    decimal soruPuani = dinamikPuanAktif ? dinamikBirimPuan : soru.Puan;

                    var ogrenciCevap = os.OgrenciCevaplari.FirstOrDefault(oc => oc.SoruId == soru.Id);
                    if (ogrenciCevap != null && !string.IsNullOrWhiteSpace(ogrenciCevap.VerilenSik) && !string.IsNullOrEmpty(dogruSiklar))
                    {
                        string verilen = ogrenciCevap.VerilenSik.Trim().ToUpper();
                        bool dogruMu = dogruSiklar.Contains(verilen);
                        ogrenciCevap.DogruMu = dogruMu;
                        ogrenciCevap.AlinanPuan = dogruMu ? Math.Round(soruPuani, 2) : 0m;
                        toplamHamPuan += ogrenciCevap.AlinanPuan;
                    }
                }

                os.HamPuan = Math.Round(toplamHamPuan, 2);
                os.NihaiPuan = os.HamPuan + os.BonusPuan;
            }

            if (user != null)
            {
                _context.DenetimKayitlari.Add(new DenetimKaydi
                {
                    KullaniciId = user.Id,
                    IslemTuru = "CevapAnahtariKayit",
                    Aciklama = $"{ders.DersKodu} dersinde '{sinav.Baslik}' sınavı için {kitapcikSayisi} kitapçık cevap anahtarı kaydedildi.",
                    Tarih = DateTime.Now
                });
            }

            await _context.SaveChangesAsync();
            return RedirectToAction(nameof(VeriEslestirme), new { id, sinavId = sinav.Id });
        }

        [HttpGet]
        public IActionResult SablonIndir()
        {
            using var workbook = new XLWorkbook();
            var worksheet = workbook.Worksheets.Add("SinifListesi");

            worksheet.Cell(1, 1).Value = "Ogrenci No";
            worksheet.Cell(1, 2).Value = "Ad Soyad";
            worksheet.Cell(1, 1).Style.Font.Bold = true;
            worksheet.Cell(1, 2).Style.Font.Bold = true;

            worksheet.Cell(2, 1).Value = "240000001";
            worksheet.Cell(2, 2).Value = "Örnek Öğrenci";

            worksheet.Columns().AdjustToContents();

            using var stream = new MemoryStream();
            workbook.SaveAs(stream);
            return File(stream.ToArray(), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "OBS_Ornek_Sinif_Listesi.xlsx");
        }

        // 3. ADIM: AKILLI VERİ EŞLEŞTİRME VE ANOMALİ TESPİTİ
        [HttpGet]
        [HttpPost]
        public async Task<IActionResult> VeriEslestirme(int id, int? sinavId = null)
        {
            if (!await DerseIslemYetkiliMiAsync(id)) return Forbid();

            var ders = await _context.Dersler.FindAsync(id);
            if (ders == null) return NotFound();

            int? aktifSinavId = sinavId;
            if (!aktifSinavId.HasValue)
            {
                aktifSinavId = await _context.Sinavlar
                    .Where(s => s.DersId == id)
                    .OrderByDescending(s => s.Id)
                    .Select(s => (int?)s.Id)
                    .FirstOrDefaultAsync();
            }

            var sinifListesi = await _context.DersOgrenciler
                .Where(d => d.DersId == id)
                .Include(d => d.Ogrenci)
                .ToListAsync();

            var ogrenciSinavlari = await _context.OgrenciSinavlar
                .Include(os => os.Ogrenci)
                .Include(os => os.Sinav)
                .Where(os => os.Sinav.DersId == id && (!aktifSinavId.HasValue || os.SinavId == aktifSinavId.Value))
                .ToListAsync();

            var eslesenOgrenciIdSet = new HashSet<int>(ogrenciSinavlari.Select(os => os.OgrenciId));

            var tamEslesenler = new List<DersOgrenci>();
            var benzerEslesenler = new List<object>();
            var eslesmeyenler = new List<DersOgrenci>();

            foreach (var kayit in sinifListesi)
            {
                string listeNo = OptikAyristirici.RakamlariTemizle(kayit.Ogrenci.OgrenciNo);
                string listeAd = OptikAyristirici.AdNormalizeEt(kayit.Ogrenci.AdSoyad);

                bool tamVarMi = eslesenOgrenciIdSet.Contains(kayit.OgrenciId) ||
                    ogrenciSinavlari.Any(os => !string.IsNullOrWhiteSpace(listeNo) && OptikAyristirici.RakamlariTemizle(os.Ogrenci.OgrenciNo) == listeNo);

                if (tamVarMi)
                {
                    tamEslesenler.Add(kayit);
                    continue;
                }

                var adBenzeriOptik = ogrenciSinavlari.FirstOrDefault(os =>
                {
                    string optikAd = OptikAyristirici.AdNormalizeEt(os.Ogrenci.AdSoyad);
                    if (string.IsNullOrWhiteSpace(optikAd) || string.IsNullOrWhiteSpace(listeAd))
                        return false;

                    string optikAdHarfTemiz = optikAd.Length > 1 ? optikAd[1..].Trim() : optikAd;
                    return optikAd == listeAd || optikAdHarfTemiz == listeAd || optikAd.Contains(listeAd);
                });

                if (adBenzeriOptik != null)
                {
                    benzerEslesenler.Add(new
                    {
                        OgrenciId = kayit.OgrenciId,
                        OptikOgrenciSinavId = adBenzeriOptik.Id,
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
            ViewBag.SinavId = aktifSinavId;
            ViewBag.ToplamOgrenci = sinifListesi.Count;
            ViewBag.TamEslesenSayisi = tamEslesenler.Count;
            ViewBag.BenzerEslesenler = benzerEslesenler;
            ViewBag.EslesmeyenOgrenciler = eslesmeyenler;

            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> EslesmeOnayla(int id, int? sinavId, int hedefOgrenciId, int optikOgrenciSinavId)
        {
            if (!await DerseIslemYetkiliMiAsync(id)) return Forbid();

            var optikKayit = await _context.OgrenciSinavlar
                .Include(os => os.OgrenciCevaplari)
                .FirstOrDefaultAsync(os => os.Id == optikOgrenciSinavId);

            if (optikKayit != null)
            {
                var mevcutHedefKayit = await _context.OgrenciSinavlar
                    .Include(os => os.OgrenciCevaplari)
                    .FirstOrDefaultAsync(os => os.OgrenciId == hedefOgrenciId && os.SinavId == optikKayit.SinavId);

                if (mevcutHedefKayit != null)
                {
                    mevcutHedefKayit.Kitapcik = optikKayit.Kitapcik;
                    mevcutHedefKayit.HamPuan = optikKayit.HamPuan;
                    mevcutHedefKayit.BonusPuan = optikKayit.BonusPuan;
                    mevcutHedefKayit.NihaiPuan = optikKayit.NihaiPuan;

                    _context.OgrenciCevaplar.RemoveRange(mevcutHedefKayit.OgrenciCevaplari);
                    foreach (var oc in optikKayit.OgrenciCevaplari)
                    {
                        _context.OgrenciCevaplar.Add(new OgrenciCevap
                        {
                            OgrenciSinavId = mevcutHedefKayit.Id,
                            SoruId = oc.SoruId,
                            VerilenSik = oc.VerilenSik,
                            DogruMu = oc.DogruMu,
                            AlinanPuan = oc.AlinanPuan
                        });
                    }

                    _context.OgrenciCevaplar.RemoveRange(optikKayit.OgrenciCevaplari);
                    _context.OgrenciSinavlar.Remove(optikKayit);
                }
                else
                {
                    optikKayit.OgrenciId = hedefOgrenciId;
                }

                await _context.SaveChangesAsync();
                TempData["Basari"] = "Benzer eşleşme onaylandı ve öğrenci kaydına aktarıldı.";
            }

            return RedirectToAction(nameof(VeriEslestirme), new { id, sinavId });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> GirmediIsaretle(int id, int? sinavId, int ogrenciId)
        {
            if (!await DerseIslemYetkiliMiAsync(id)) return Forbid();

            int? hedefSinavId = sinavId;
            if (!hedefSinavId.HasValue)
            {
                hedefSinavId = await _context.Sinavlar
                    .Where(s => s.DersId == id)
                    .OrderByDescending(s => s.Id)
                    .Select(s => (int?)s.Id)
                    .FirstOrDefaultAsync();
            }

            if (hedefSinavId.HasValue)
            {
                var kayit = await _context.OgrenciSinavlar
                    .Include(os => os.OgrenciCevaplari)
                    .FirstOrDefaultAsync(os => os.OgrenciId == ogrenciId && os.SinavId == hedefSinavId.Value);

                if (kayit != null)
                {
                    _context.OgrenciCevaplar.RemoveRange(kayit.OgrenciCevaplari);
                    _context.OgrenciSinavlar.Remove(kayit);
                    await _context.SaveChangesAsync();
                }
            }

            TempData["Basari"] = "Öğrenci sınava girmedi (GİRMEDİ) olarak işaretlendi.";
            return RedirectToAction(nameof(VeriEslestirme), new { id, sinavId = hedefSinavId });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> GirdiOnayla(int id, int? sinavId, int ogrenciId)
        {
            if (!await DerseIslemYetkiliMiAsync(id)) return Forbid();

            int? hedefSinavId = sinavId;
            if (!hedefSinavId.HasValue)
            {
                hedefSinavId = await _context.Sinavlar
                    .Where(s => s.DersId == id)
                    .OrderByDescending(s => s.Id)
                    .Select(s => (int?)s.Id)
                    .FirstOrDefaultAsync();
            }

            if (hedefSinavId.HasValue)
            {
                var sinav = await _context.Sinavlar
                    .Include(s => s.Sorular)
                    .FirstOrDefaultAsync(s => s.Id == hedefSinavId.Value && s.DersId == id);

                if (sinav != null)
                {
                    var mevcutKayit = await _context.OgrenciSinavlar
                        .FirstOrDefaultAsync(os => os.OgrenciId == ogrenciId && os.SinavId == sinav.Id);

                    if (mevcutKayit == null)
                    {
                        var yeniKayit = new OgrenciSinav
                        {
                            OgrenciId = ogrenciId,
                            SinavId = sinav.Id,
                            Kitapcik = "A",
                            HamPuan = 0m,
                            BonusPuan = 0m,
                            NihaiPuan = 0m
                        };
                        _context.OgrenciSinavlar.Add(yeniKayit);
                        await _context.SaveChangesAsync();

                        foreach (var soru in sinav.Sorular.OrderBy(s => s.SoruNo))
                        {
                            _context.OgrenciCevaplar.Add(new OgrenciCevap
                            {
                                OgrenciSinavId = yeniKayit.Id,
                                SoruId = soru.Id,
                                VerilenSik = string.Empty,
                                DogruMu = false,
                                AlinanPuan = 0m
                            });
                        }
                        await _context.SaveChangesAsync();
                    }
                }
            }

            TempData["Basari"] = "Öğrenci sınava girdi olarak onaylandı ve listeye eklendi.";
            return RedirectToAction(nameof(VeriEslestirme), new { id, sinavId = hedefSinavId });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> VeriEslestirmeIlerle(int id, int? sinavId = null)
        {
            if (!await DerseIslemYetkiliMiAsync(id)) return Forbid();

            int? hedefSinavId = sinavId ?? await _context.Sinavlar
                .Where(s => s.DersId == id)
                .OrderByDescending(s => s.Id)
                .Select(s => (int?)s.Id)
                .FirstOrDefaultAsync();

            if (hedefSinavId.HasValue)
            {
                var sinav = await _context.Sinavlar
                    .Include(s => s.Sorular)
                    .FirstOrDefaultAsync(s => s.Id == hedefSinavId.Value && s.DersId == id);

                if (sinav != null && sinav.Sekil == SinavSekli.Karma && sinav.Sorular.Any(sr => sr.SoruTipi == SinavSekli.AcikUclu))
                {
                    return RedirectToAction("Puanlama", "AcikUcluSinav", new { id, sinavId = sinav.Id });
                }
            }

            return RedirectToAction(nameof(NotDuzenleme), new { id, sinavId = hedefSinavId });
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
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> NotDuzenlemeIlerle(int id, int? sinavId = null)
        {
            if (!await DerseIslemYetkiliMiAsync(id)) return Forbid();
            return RedirectToAction("OgrenmeCiktilari", new { id, sinavId });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> BonusEkle(int id, int? sinavId, int ogrenciSinavId, decimal bonusPuan)
        {
            if (!await DerseIslemYetkiliMiAsync(id)) return Forbid();

            var oncekiTimeout = _context.Database.GetCommandTimeout();
            _context.Database.SetCommandTimeout(60);

            try
            {
                var kayit = await _context.OgrenciSinavlar
                    .FirstOrDefaultAsync(os => os.Id == ogrenciSinavId && os.Sinav.DersId == id);

                if (kayit != null)
                {
                    kayit.BonusPuan = Math.Round(bonusPuan, 2);
                    kayit.NihaiPuan = Math.Min(100m, Math.Max(0m, Math.Round(kayit.HamPuan + kayit.BonusPuan + (kayit.ProjePuan ?? 0m), 2)));
                    await _context.SaveChangesAsync();
                    TempData["Basari"] = "Bonus puan güncellendi ve nihai puan yeniden hesaplandı.";
                }

                return RedirectToAction(nameof(NotDuzenleme), new { id, sinavId = sinavId ?? kayit?.SinavId });
            }
            finally
            {
                _context.Database.SetCommandTimeout(oncekiTimeout);
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> TopluBonusKaydet(
            int id,
            int? sinavId,
            Dictionary<int, string>? bonusPuanlar,
            bool sonrakiAdimaGec = false)
        {
            if (!await DerseIslemYetkiliMiAsync(id)) return Forbid();

            int? hedefSinavId = sinavId ?? await _context.Sinavlar
                .Where(s => s.DersId == id)
                .OrderByDescending(s => s.Id)
                .Select(s => (int?)s.Id)
                .FirstOrDefaultAsync();

            if (bonusPuanlar != null && bonusPuanlar.Count > 0)
            {
                var kayitlar = await _context.OgrenciSinavlar
                    .Where(os => os.Sinav.DersId == id && (!hedefSinavId.HasValue || os.SinavId == hedefSinavId.Value))
                    .ToListAsync();

                foreach (var kayit in kayitlar)
                {
                    if (bonusPuanlar.TryGetValue(kayit.Id, out var rawDeger))
                    {
                        string temiz = (rawDeger ?? "0").Trim().Replace(",", ".");
                        if (decimal.TryParse(temiz, NumberStyles.Any, CultureInfo.InvariantCulture, out decimal parsedBonus))
                        {
                            kayit.BonusPuan = Math.Round(parsedBonus, 2);
                            kayit.NihaiPuan = Math.Min(100m, Math.Max(0m, Math.Round(kayit.HamPuan + kayit.BonusPuan + (kayit.ProjePuan ?? 0m), 2)));
                        }
                    }
                }

                var aktifKullanici = await _userManager.GetUserAsync(User);
                if (aktifKullanici != null)
                {
                    _context.DenetimKayitlari.Add(new DenetimKaydi
                    {
                        KullaniciId = aktifKullanici.Id,
                        IslemTuru = "TopluBonusKayit",
                        Aciklama = $"Ders #{id} - Sınav #{hedefSinavId} için toplu bonus güncellemesi kaydedildi.",
                        Tarih = DateTime.Now
                    });
                }

                await _context.SaveChangesAsync();
                TempData["Basari"] = "Tüm öğrencilerin bonus puanları kaydedildi ve nihai puanlar güncellendi.";
            }

            if (sonrakiAdimaGec)
            {
                return RedirectToAction(nameof(OgrenmeCiktilari), new { id, sinavId = hedefSinavId });
            }

            return RedirectToAction(nameof(NotDuzenleme), new { id, sinavId = hedefSinavId });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ProjeNotuYukle(int id, int? sinavId, IFormFile? projeDosyasi)
        {
            if (!await DerseIslemYetkiliMiAsync(id)) return Forbid();

            if (projeDosyasi == null || projeDosyasi.Length == 0)
            {
                TempData["Hata"] = "Lütfen geçerli bir Excel (.xlsx) dosyası seçin.";
                return RedirectToAction(nameof(NotDuzenleme), new { id, sinavId });
            }

            int? hedefSinavId = sinavId ?? await _context.Sinavlar
                .Where(s => s.DersId == id)
                .OrderByDescending(s => s.Id)
                .Select(s => (int?)s.Id)
                .FirstOrDefaultAsync();

            if (!hedefSinavId.HasValue)
            {
                TempData["Hata"] = "Sınav kaydı bulunamadı.";
                return RedirectToAction(nameof(NotDuzenleme), new { id, sinavId });
            }

            var ogrenciSinavlari = await _context.OgrenciSinavlar
                .Include(os => os.Ogrenci)
                .Where(os => os.SinavId == hedefSinavId.Value)
                .ToListAsync();

            using var stream = new MemoryStream();
            await projeDosyasi.CopyToAsync(stream);
            using var workbook = new XLWorkbook(stream);
            var worksheet = workbook.Worksheet(1);
            var rows = worksheet.RangeUsed()?.RowsUsed()?.Skip(1).ToList() ?? new List<IXLRangeRow>();

            int guncellenenSayisi = 0;

            foreach (var row in rows)
            {
                string ogrenciNo = row.Cell(1).GetString().Trim().Replace(" ", "");
                string puanMetni = row.Cell(2).GetString().Trim().Replace(",", ".");

                if (string.IsNullOrWhiteSpace(ogrenciNo)) continue;
                if (!decimal.TryParse(puanMetni, NumberStyles.Any, CultureInfo.InvariantCulture, out decimal projeNotu)) continue;

                var kayit = ogrenciSinavlari.FirstOrDefault(os =>
                    os.Ogrenci?.OgrenciNo != null &&
                    os.Ogrenci.OgrenciNo.Trim().Replace(" ", "") == ogrenciNo);

                if (kayit != null)
                {
                    kayit.ProjePuan = Math.Round(projeNotu, 2);
                    kayit.NihaiPuan = Math.Min(100m, Math.Max(0m, Math.Round(kayit.HamPuan + kayit.BonusPuan + (kayit.ProjePuan ?? 0m), 2)));
                    guncellenenSayisi++;
                }
            }

            var aktifKullanici = await _userManager.GetUserAsync(User);
            if (aktifKullanici != null)
            {
                _context.DenetimKayitlari.Add(new DenetimKaydi
                {
                    KullaniciId = aktifKullanici.Id,
                    IslemTuru = "ProjeNotuYukleme",
                    Aciklama = $"Ders #{id} - Sınav #{hedefSinavId} için {guncellenenSayisi} öğrencinin proje notu yüklendi.",
                    Tarih = DateTime.Now
                });
            }

            await _context.SaveChangesAsync();
            TempData["Basari"] = $"{guncellenenSayisi} öğrencinin proje notu işlendi ve puanlar güncellendi.";
            return RedirectToAction(nameof(NotDuzenleme), new { id, sinavId = hedefSinavId });
        }

        private async Task<bool> DerseGoruntulemeYetkiliMiAsync(int dersId)
        {
            var user = await _userManager.GetUserAsync(User);
            if (user == null) return false;

            if (User.IsInRole("Dekanlik") || User.IsInRole("Admin")) return true;

            var ders = await _context.Dersler.FindAsync(dersId);
            if (ders == null) return false;

            if (User.IsInRole("BolumBaskani") && ders.BolumId == user.BolumId) return true;

            return await _context.DersEgitmenler.AnyAsync(de => de.DersId == dersId && de.KullaniciId == user.Id);
        }

        // 6. ADIM: SINAV ANALİZ & DEĞERLENDİRME RAPORU (GET)
        [HttpGet]
        public async Task<IActionResult> AnalizRapor(
            int id,
            int? sinavId = null,
            int? yuksekAdet = null,
            int? ortaAdet = null,
            int? dusukAdet = null,
            CancellationToken cancellationToken = default)
        {
            if (!await DerseGoruntulemeYetkiliMiAsync(id)) return Forbid();

            var rapor = await _raporServisi.RaporVerisiHazirlaAsync(
                id, sinavId, yuksekAdet, ortaAdet, dusukAdet, cancellationToken);

            if (rapor == null)
            {
                TempData["Hata"] = "Analiz raporu için ders veya sınav kaydı bulunamadı.";
                return RedirectToAction("Details", "Dersler", new { id });
            }

            // Madde 11: Öğretim elemanı "Bölüm Başkanlığına Gönder" demeden Bölüm Başkanı ve Dekanlık göremez
            bool ustYonetimMi = User.IsInRole("BolumBaskani") || User.IsInRole("Dekanlik");
            bool dersiVerenMi = await DerseIslemYetkiliMiAsync(id);
            if (ustYonetimMi && !dersiVerenMi && rapor.RaporDurumu != "Gonderildi")
            {
                TempData["Hata"] = "Bu sınavın analiz raporu henüz öğretim elemanı tarafından 'Bölüm Başkanlığına Gönder' işlemiyle onaya sunulmamıştır (Durum: Taslak).";
                return RedirectToAction("Details", "Dersler", new { id });
            }

            if (string.IsNullOrWhiteSpace(rapor.GenelDegerlendirmeMetni))
            {
                rapor.GenelDegerlendirmeMetni = _raporServisi.OtomatikGenelDegerlendirmeTaslagiOlustur(rapor);
            }

            ViewBag.DersiVerenYetkiliMi = dersiVerenMi;
            return View(rapor);
        }

        // 6. ADIM: RAPORU BÖLÜM BAŞKANLIĞINA GÖNDERME (Madde 11)
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RaporBolumBaskanliginaGonder(int id, int sinavId)
        {
            if (!await DerseIslemYetkiliMiAsync(id)) return Forbid();

            var sinav = await _context.Sinavlar
                .Include(s => s.Ders)
                .FirstOrDefaultAsync(s => s.Id == sinavId && s.DersId == id);

            if (sinav == null) return NotFound();

            var user = await _userManager.GetUserAsync(User);
            if (user != null)
            {
                string payload = JsonSerializer.Serialize(new
                {
                    Durum = "Gonderildi",
                    DersId = id,
                    SinavId = sinavId,
                    SinavBaslik = sinav.Baslik
                });

                _context.DenetimKayitlari.Add(new DenetimKaydi
                {
                    KullaniciId = user.Id,
                    IslemTuru = $"SinavRaporDurum_{sinavId}",
                    Aciklama = payload,
                    Tarih = DateTime.Now
                });

                _context.DenetimKayitlari.Add(new DenetimKaydi
                {
                    KullaniciId = user.Id,
                    IslemTuru = "SinavRaporuGonderildi",
                    Aciklama = $"{sinav.Ders?.DersKodu} - '{sinav.Baslik}' sınav analiz raporu Bölüm Başkanlığı ve Dekanlık erişimine gönderildi.",
                    Tarih = DateTime.Now
                });

                await _context.SaveChangesAsync();
            }

            TempData["Basari"] = $"'{sinav.Baslik}' analiz raporu Bölüm Başkanlığına gönderildi. Artık ilgili yönetim birimleri tarafından görüntülenebilir.";
            return RedirectToAction(nameof(AnalizRapor), new { id, sinavId });
        }

        // 6. ADIM: GENEL DEĞERLENDİRME METNİNİ KAYDETME / OTOMATİK YENİLEME (Madde 10)
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> GenelDegerlendirmeKaydet(
            int id,
            int sinavId,
            string? genelDegerlendirmeMetni,
            bool otomatikOlustur = false)
        {
            if (!await DerseIslemYetkiliMiAsync(id)) return Forbid();

            var rapor = await _raporServisi.RaporVerisiHazirlaAsync(id, sinavId);
            if (rapor == null) return NotFound();

            string kaydedilecekMetin = otomatikOlustur || string.IsNullOrWhiteSpace(genelDegerlendirmeMetni)
                ? _raporServisi.OtomatikGenelDegerlendirmeTaslagiOlustur(rapor)
                : genelDegerlendirmeMetni.Trim();

            var user = await _userManager.GetUserAsync(User);
            if (user != null)
            {
                _context.DenetimKayitlari.Add(new DenetimKaydi
                {
                    KullaniciId = user.Id,
                    IslemTuru = $"SinavGenelDegerlendirme_{sinavId}",
                    Aciklama = kaydedilecekMetin,
                    Tarih = DateTime.Now
                });
                await _context.SaveChangesAsync();
            }

            TempData["Basari"] = otomatikOlustur
                ? "Sınav genel değerlendirme taslağı güncel verilerle yeniden oluşturuldu."
                : "Sınav genel değerlendirme metni kaydedildi.";

            return RedirectToAction(nameof(AnalizRapor), new { id, sinavId });
        }

        // 6. ADIM: ÖRNEK KÂĞIT SAYI AYARINI KAYDETME (Madde 6)
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> OrnekKagitSayisiGuncelle(
            int id,
            int sinavId,
            int yuksekAdet = 1,
            int ortaAdet = 1,
            int dusukAdet = 1)
        {
            if (!await DerseIslemYetkiliMiAsync(id)) return Forbid();

            int y = Math.Clamp(yuksekAdet, 0, 10);
            int o = Math.Clamp(ortaAdet, 0, 10);
            int d = Math.Clamp(dusukAdet, 0, 10);

            var user = await _userManager.GetUserAsync(User);
            if (user != null)
            {
                _context.DenetimKayitlari.Add(new DenetimKaydi
                {
                    KullaniciId = user.Id,
                    IslemTuru = $"SinavOrnekKagitAyar_{sinavId}",
                    Aciklama = $"{y},{o},{d}",
                    Tarih = DateTime.Now
                });
                await _context.SaveChangesAsync();
            }

            return RedirectToAction(nameof(AnalizRapor), new { id, sinavId, yuksekAdet = y, ortaAdet = o, dusukAdet = d });
        }

        // 6. ADIM: SEÇİLİ ÖRNEK KÂĞITLARI EXCEL İNDİRME (Madde 6)
        [HttpGet]
        public async Task<IActionResult> OrnekKagitlarExcelIndir(
            int id,
            int? sinavId = null,
            bool kimlikGizle = false,
            CancellationToken cancellationToken = default)
        {
            if (!await DerseGoruntulemeYetkiliMiAsync(id)) return Forbid();

            var dosya = await _raporServisi.OrnekKagitlarExcelOlusturAsync(id, sinavId, kimlikGizle, cancellationToken);
            if (dosya == null)
            {
                TempData["Hata"] = "Dışa aktarılacak örnek kâğıt verisi bulunamadı.";
                return RedirectToAction(nameof(AnalizRapor), new { id, sinavId });
            }

            return File(
                dosya.Value.Icerik,
                "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                dosya.Value.DosyaAdi);
        }

        [HttpGet]
        public async Task<IActionResult> SinifListesiExcelIndir(int id, int? sinavId = null, CancellationToken cancellationToken = default)
        {
            if (!await DerseGoruntulemeYetkiliMiAsync(id)) return Forbid();

            var dosya = await _raporServisi.ObsSinifListesiXlsxOlusturAsync(id, sinavId, cancellationToken);
            if (dosya == null)
            {
                TempData["Hata"] = "Dışa aktarılacak sınav kaydı bulunamadı.";
                return RedirectToAction(nameof(AnalizRapor), new { id });
            }

            return File(
                dosya.Value.Icerik,
                "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                dosya.Value.DosyaAdi);
        }
    }
}