using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SinavBasariAnalizSistemi.Data;
using SinavBasariAnalizSistemi.Models;
using System.Globalization;

namespace SinavBasariAnalizSistemi.Controllers
{
    [Authorize]
    public class AcikUcluSinavController : Controller
    {
        private readonly AppDbContext _context;
        private readonly UserManager<ApplicationUser> _userManager;

        public AcikUcluSinavController(
            AppDbContext context,
            UserManager<ApplicationUser> userManager)
        {
            _context = context;
            _userManager = userManager;
        }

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

        // 1. ADIM: AÇIK UÇLU / KARMA SINAV SORU VE PUAN TANIMLAMA (GET)
        [HttpGet]
        public async Task<IActionResult> SoruTanimla(int id, int sinavId)
        {
            if (!await DerseIslemYetkiliMiAsync(id)) return Forbid();

            var ders = await _context.Dersler.FindAsync(id);
            if (ders == null) return NotFound();

            var sinav = await _context.Sinavlar
                .Include(s => s.Sorular)
                .FirstOrDefaultAsync(s => s.Id == sinavId && s.DersId == id);

            if (sinav == null)
            {
                TempData["Hata"] = "İlgili sınav kaydı bulunamadı.";
                return RedirectToAction("Details", "Dersler", new { id });
            }

            var sorular = sinav.Sorular.OrderBy(s => s.SoruNo).ToList();
            if (sorular.Count == 0)
            {
                int adet = sinav.SoruSayisi > 0 ? sinav.SoruSayisi : 5;
                decimal puan = Math.Round(sinav.ToplamPuan / adet, 2);
                for (int i = 1; i <= adet; i++)
                {
                    var s = new Soru
                    {
                        SinavId = sinav.Id,
                        SoruNo = i,
                        Puan = puan,
                        SoruTipi = sinav.Sekil == SinavSekli.CoktanSecmeli
                            ? SinavSekli.CoktanSecmeli
                            : SinavSekli.AcikUclu
                    };
                    _context.Sorular.Add(s);
                    sorular.Add(s);
                }
                await _context.SaveChangesAsync();
            }

            ViewBag.Ders = ders;
            ViewBag.Sinav = sinav;
            return View(sorular);
        }

        // 1. ADIM: SORU METNİ, TİPİ VE PUANLARINI KAYDETME (POST)
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SoruTanimlaKaydet(
            int id,
            int sinavId,
            bool puanlamayaGec = true)
        {
            if (!await DerseIslemYetkiliMiAsync(id)) return Forbid();

            var sinav = await _context.Sinavlar
                .Include(s => s.Sorular)
                .FirstOrDefaultAsync(s => s.Id == sinavId && s.DersId == id);

            if (sinav == null) return NotFound();

            foreach (var soru in sinav.Sorular.OrderBy(s => s.SoruNo))
            {
                string metinKey = $"Metin_{soru.Id}";
                string puanKey = $"Puan_{soru.Id}";
                string tipKey = $"Tip_{soru.Id}";

                if (Request.Form.ContainsKey(metinKey))
                {
                    soru.Metin = Request.Form[metinKey].ToString().Trim();
                }

                if (decimal.TryParse(
                    Request.Form[puanKey].ToString().Replace(",", "."),
                    NumberStyles.Any,
                    CultureInfo.InvariantCulture,
                    out decimal yeniPuan) && yeniPuan >= 0)
                {
                    soru.Puan = Math.Round(yeniPuan, 2);
                }

                if (Enum.TryParse<SinavSekli>(Request.Form[tipKey], true, out var secilenTip))
                {
                    soru.SoruTipi = secilenTip;
                }
            }

            sinav.CevapAnahtariOnaylandi = true;

            var user = await _userManager.GetUserAsync(User);
            if (user != null)
            {
                _context.DenetimKayitlari.Add(new DenetimKaydi
                {
                    KullaniciId = user.Id,
                    IslemTuru = "AcikUcluSoruTanimlama",
                    Aciklama = $"Sınav #{sinav.Id} ({sinav.Baslik}) için açık uçlu/karma soru yapıları ve puanları kaydedildi."
                });
            }

            await _context.SaveChangesAsync();
            TempData["Basari"] = "Soru metinleri ve puan dağılımları kaydedildi.";

            if (puanlamayaGec)
            {
                return RedirectToAction(nameof(Puanlama), new { id, sinavId });
            }

            return RedirectToAction(nameof(SoruTanimla), new { id, sinavId });
        }

        // 2. ADIM: ÖĞRENCİ BAZLI AÇIK UÇLU SORU PUANLAMA MATRİSİ (GET)
        [HttpGet]
        public async Task<IActionResult> Puanlama(int id, int sinavId)
        {
            if (!await DerseIslemYetkiliMiAsync(id)) return Forbid();

            var ders = await _context.Dersler.FindAsync(id);
            if (ders == null) return NotFound();

            var sinav = await _context.Sinavlar
                .Include(s => s.Sorular)
                .FirstOrDefaultAsync(s => s.Id == sinavId && s.DersId == id);

            if (sinav == null) return NotFound();

            var acikUcluSorular = sinav.Sorular
                .Where(s => s.SoruTipi == SinavSekli.AcikUclu && !s.IptalEdildiMi)
                .OrderBy(s => s.SoruNo)
                .ToList();

            var derseKayitliOgrenciler = await _context.DersOgrenciler
                .Include(doKayit => doKayit.Ogrenci)
                .Where(doKayit => doKayit.DersId == id)
                .Select(doKayit => doKayit.Ogrenci)
                .ToListAsync();

            var ogrenciSinavlar = await _context.OgrenciSinavlar
                .Include(os => os.Ogrenci)
                .Include(os => os.OgrenciCevaplari)
                .Where(os => os.SinavId == sinavId)
                .ToListAsync();

            var tumOgrenciler = derseKayitliOgrenciler
                .Concat(ogrenciSinavlar.Select(os => os.Ogrenci))
                .Where(o => o != null)
                .GroupBy(o => o.Id)
                .Select(g => g.First())
                .OrderBy(o => o.OgrenciNo)
                .ToList();

            var ogrenciSinavIdleri = ogrenciSinavlar.Select(os => os.Id).ToList();
            var degisiklikLoglari = await _context.NotDegisiklikLoglari
                .Include(l => l.DegistirenKullanici)
                .Include(l => l.OgrenciSinav)
                    .ThenInclude(os => os.Ogrenci)
                .Where(l => ogrenciSinavIdleri.Contains(l.OgrenciSinavId))
                .OrderByDescending(l => l.DegisiklikTarihi)
                .Take(20)
                .ToListAsync();

            ViewBag.Ders = ders;
            ViewBag.Sinav = sinav;
            ViewBag.AcikUcluSorular = acikUcluSorular;
            ViewBag.Ogrenciler = tumOgrenciler;
            ViewBag.OgrenciSinavlar = ogrenciSinavlar.ToDictionary(os => os.OgrenciId);
            ViewBag.DegisiklikLoglari = degisiklikLoglari;

            return View();
        }

        // 2. ADIM: AÇIK UÇLU SORU PUANLARINI KAYDETME VE GEREKÇELİ LOGLAMA (POST)
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> PuanlamaKaydet(
            int id,
            int sinavId,
            string? degisiklikGerekcesi,
            bool sonrakiAdimaGec = false)
        {
            if (!await DerseIslemYetkiliMiAsync(id)) return Forbid();

            var user = await _userManager.GetUserAsync(User);
            if (user == null) return Forbid();

            var sinav = await _context.Sinavlar
                .Include(s => s.Sorular)
                .FirstOrDefaultAsync(s => s.Id == sinavId && s.DersId == id);

            if (sinav == null) return NotFound();

            var acikUcluSorular = sinav.Sorular
                .Where(s => s.SoruTipi == SinavSekli.AcikUclu && !s.IptalEdildiMi)
                .OrderBy(s => s.SoruNo)
                .ToList();

            var coktanSecmeliSoruIds = sinav.Sorular
                .Where(s => s.SoruTipi == SinavSekli.CoktanSecmeli && !s.IptalEdildiMi)
                .Select(s => s.Id)
                .ToHashSet();

            var ogrenciIds = await _context.DersOgrenciler
                .Where(doKayit => doKayit.DersId == id)
                .Select(doKayit => doKayit.OgrenciId)
                .Union(_context.OgrenciSinavlar.Where(os => os.SinavId == sinavId).Select(os => os.OgrenciId))
                .ToListAsync();

            var mevcutOgrenciSinavlar = await _context.OgrenciSinavlar
                .Include(os => os.OgrenciCevaplari)
                .Where(os => os.SinavId == sinavId)
                .ToDictionaryAsync(os => os.OgrenciId);

            // Önce mevcut kayıtlarda puan değişikliği yapılıp yapılmadığını kontrol et
            bool mevcutNotDegistiMi = false;
            foreach (int ogrId in ogrenciIds)
            {
                if (!mevcutOgrenciSinavlar.TryGetValue(ogrId, out var os)) continue;

                foreach (var soru in acikUcluSorular)
                {
                    string formKey = $"Puan_{ogrId}_{soru.Id}";
                    if (!Request.Form.ContainsKey(formKey)) continue;

                    string rawVal = Request.Form[formKey].ToString().Trim().Replace(",", ".");
                    if (string.IsNullOrEmpty(rawVal)) continue;

                    if (decimal.TryParse(rawVal, NumberStyles.Any, CultureInfo.InvariantCulture, out decimal yeniSoruPuani))
                    {
                        yeniSoruPuani = Math.Clamp(Math.Round(yeniSoruPuani, 2), 0m, soru.Puan);
                        var mevcutCevap = os.OgrenciCevaplari.FirstOrDefault(oc => oc.SoruId == soru.Id);
                        if (mevcutCevap != null && mevcutCevap.AlinanPuan != yeniSoruPuani)
                        {
                            mevcutNotDegistiMi = true;
                            break;
                        }
                    }
                }
                if (mevcutNotDegistiMi) break;
            }

            if (mevcutNotDegistiMi && string.IsNullOrWhiteSpace(degisiklikGerekcesi))
            {
                TempData["Hata"] = "Daha önce kaydedilmiş bir soru puanını değiştirdiğiniz için lütfen 'Değişiklik Gerekçesi' alanını doldurun.";
                return RedirectToAction(nameof(Puanlama), new { id, sinavId });
            }

            int logSayisi = 0;

            foreach (int ogrId in ogrenciIds)
            {
                bool buOgrenciyeNotGirildi = acikUcluSorular.Any(s =>
                    !string.IsNullOrWhiteSpace(Request.Form[$"Puan_{ogrId}_{s.Id}"]));

                if (!mevcutOgrenciSinavlar.TryGetValue(ogrId, out var os))
                {
                    if (!buOgrenciyeNotGirildi) continue;

                    os = new OgrenciSinav
                    {
                        OgrenciId = ogrId,
                        SinavId = sinavId,
                        Kitapcik = "A"
                    };
                    _context.OgrenciSinavlar.Add(os);
                    await _context.SaveChangesAsync();
                    mevcutOgrenciSinavlar[ogrId] = os;
                }

                decimal eskiToplamNihai = os.NihaiPuan;
                bool ogrenciNotuDegisti = false;

                foreach (var soru in acikUcluSorular)
                {
                    string rawVal = Request.Form[$"Puan_{ogrId}_{soru.Id}"].ToString().Trim().Replace(",", ".");
                    decimal girilenPuan = 0m;
                    if (!string.IsNullOrEmpty(rawVal) &&
                        decimal.TryParse(rawVal, NumberStyles.Any, CultureInfo.InvariantCulture, out decimal parsed))
                    {
                        girilenPuan = Math.Clamp(Math.Round(parsed, 2), 0m, soru.Puan);
                    }

                    var mevcutCevap = os.OgrenciCevaplari.FirstOrDefault(oc => oc.SoruId == soru.Id);
                    if (mevcutCevap == null)
                    {
                        _context.OgrenciCevaplar.Add(new OgrenciCevap
                        {
                            OgrenciSinavId = os.Id,
                            SoruId = soru.Id,
                            AlinanPuan = girilenPuan,
                            DogruMu = soru.Puan > 0 && girilenPuan >= (soru.Puan * 0.5m)
                        });
                    }
                    else
                    {
                        if (mevcutCevap.AlinanPuan != girilenPuan)
                        {
                            ogrenciNotuDegisti = true;
                        }
                        mevcutCevap.AlinanPuan = girilenPuan;
                        mevcutCevap.DogruMu = soru.Puan > 0 && girilenPuan >= (soru.Puan * 0.5m);
                    }
                }

                await _context.SaveChangesAsync();

                // Karma sınav ise çoktan seçmeli puanları + açık uçlu puanları topla
                decimal coktanSecmeliToplam = await _context.OgrenciCevaplar
                    .Where(oc => oc.OgrenciSinavId == os.Id && coktanSecmeliSoruIds.Contains(oc.SoruId))
                    .SumAsync(oc => oc.AlinanPuan);

                decimal acikUcluToplam = await _context.OgrenciCevaplar
                    .Where(oc => oc.OgrenciSinavId == os.Id && !coktanSecmeliSoruIds.Contains(oc.SoruId))
                    .SumAsync(oc => oc.AlinanPuan);

                os.HamPuan = Math.Round(coktanSecmeliToplam + acikUcluToplam, 2);
                os.NihaiPuan = Math.Round(os.HamPuan + os.BonusPuan + (os.ProjePuan ?? 0m), 2);

                if (ogrenciNotuDegisti && eskiToplamNihai != os.NihaiPuan && !string.IsNullOrWhiteSpace(degisiklikGerekcesi))
                {
                    _context.NotDegisiklikLoglari.Add(new NotDegisiklikLogu
                    {
                        OgrenciSinavId = os.Id,
                        EskiPuan = eskiToplamNihai,
                        YeniPuan = os.NihaiPuan,
                        Gerekce = degisiklikGerekcesi.Trim(),
                        DegistirenKullaniciId = user.Id,
                        DegisiklikTarihi = DateTime.Now
                    });
                    logSayisi++;
                }
            }

            if (logSayisi > 0)
            {
                _context.DenetimKayitlari.Add(new DenetimKaydi
                {
                    KullaniciId = user.Id,
                    IslemTuru = "AcikUcluNotDegisikligi",
                    Aciklama = $"Sınav #{sinavId} için {logSayisi} öğrencinin açık uçlu puanı güncellendi. Gerekçe: {degisiklikGerekcesi}"
                });
            }

            await _context.SaveChangesAsync();
            TempData["Basari"] = "Açık uçlu soru puanları ve öğrenci toplam notları kaydedildi.";

            if (sonrakiAdimaGec)
            {
                return RedirectToAction("OgrenmeCiktilari", "Optik", new { id, sinavId });
            }

            return RedirectToAction(nameof(Puanlama), new { id, sinavId });
        }
        // ÖĞRENCİYİ SINAVA GİRMEDİ OLARAK İŞARETLEME (KAYDI SİLME)
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> GirmediIsaretle(int id, int sinavId, int ogrenciId)
        {
            if (!await DerseIslemYetkiliMiAsync(id)) return Forbid();

            var user = await _userManager.GetUserAsync(User);
            if (user == null) return Forbid();

            var kayit = await _context.OgrenciSinavlar
                .Include(os => os.Ogrenci)
                .Include(os => os.OgrenciCevaplari)
                .FirstOrDefaultAsync(os => os.SinavId == sinavId && os.OgrenciId == ogrenciId && os.Sinav.DersId == id);

            if (kayit != null)
            {
                string ogrBilgi = $"{kayit.Ogrenci?.OgrenciNo} - {kayit.Ogrenci?.AdSoyad}";
                decimal eskiPuan = kayit.NihaiPuan;

                var eskiLoglar = await _context.NotDegisiklikLoglari
                    .Where(l => l.OgrenciSinavId == kayit.Id)
                    .ToListAsync();
                if (eskiLoglar.Any())
                {
                    _context.NotDegisiklikLoglari.RemoveRange(eskiLoglar);
                }

                _context.OgrenciCevaplar.RemoveRange(kayit.OgrenciCevaplari);
                _context.OgrenciSinavlar.Remove(kayit);

                _context.DenetimKayitlari.Add(new DenetimKaydi
                {
                    KullaniciId = user.Id,
                    IslemTuru = "AcikUcluGirmediIsaretleme",
                    Aciklama = $"Sınav #{sinavId} için {ogrBilgi} (Eski Puan: {eskiPuan:0.00}) sınava girmedi olarak işaretlendi."
                });

                await _context.SaveChangesAsync();
                TempData["Basari"] = $"{ogrBilgi} sınava girmedi olarak güncellendi.";
            }

            return RedirectToAction(nameof(Puanlama), new { id, sinavId });
        }
    }
}