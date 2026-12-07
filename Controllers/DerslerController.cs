using ClosedXML.Excel;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SinavBasariAnalizSistemi.Data;
using SinavBasariAnalizSistemi.Models;
using SinavBasariAnalizSistemi.Services;

namespace SinavBasariAnalizSistemi.Controllers
{
    [Authorize]
    public class DerslerController : Controller
    {
        private readonly AppDbContext _context;
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly DonemSonuDegerlendirmeServisi _donemServisi;

        public DerslerController(AppDbContext context, UserManager<ApplicationUser> userManager, DonemSonuDegerlendirmeServisi donemServisi)
        {
            _context = context;
            _userManager = userManager;
            _donemServisi = donemServisi;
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

        // Sınav oluşturma, öğrenci listesi yükleme ve not düzenleme yetkisi
        // (Yalnızca aktif akademik yıl & dönemdeki derslerde ve o derse atanmış eğitmenlerde)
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

            var aktifDonem = await _context.AkademikDonemler
                .FirstOrDefaultAsync(ad => ad.AktifMi && !ad.ArsivlendiMi);

            if (aktifDonem != null && (ders.AkademikYil != aktifDonem.AkademikYil || ders.Donem != aktifDonem.Donem))
                return false;

            return await _context.DersEgitmenler.AnyAsync(de => de.DersId == dersId && de.KullaniciId == user.Id);
        }

        // Yalnızca aktif dönemdeki dersin sorumlu öğretim elemanı yardımcı atayabilir veya kaldırabilir
        private async Task<bool> YardimciYonetimYetkiliMiAsync(int dersId)
        {
            var user = await _userManager.GetUserAsync(User);
            if (user == null) return false;

            var ders = await _context.Dersler
                .Include(d => d.AkademikDonem)
                .FirstOrDefaultAsync(d => d.Id == dersId);

            if (ders == null) return false;
            if (ders.AkademikDonem != null && ders.AkademikDonem.ArsivlendiMi)
                return false;

            var aktifDonem = await _context.AkademikDonemler
                .FirstOrDefaultAsync(ad => ad.AktifMi && !ad.ArsivlendiMi);

            if (aktifDonem != null && (ders.AkademikYil != aktifDonem.AkademikYil || ders.Donem != aktifDonem.Donem))
                return false;

            return await _context.DersEgitmenler.AnyAsync(de =>
                de.DersId == dersId &&
                de.KullaniciId == user.Id &&
                !de.YardimciMi);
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
                    .Include(d => d.AkademikDonem)
                    .OrderByDescending(d => d.AkademikYil)
                    .ThenBy(d => d.DersKodu)
                    .ToListAsync();
            }
            else if (User.IsInRole("BolumBaskani"))
            {
                dersler = await _context.Dersler
                    .Include(d => d.AkademikDonem)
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
                        .ThenInclude(d => d.AkademikDonem)
                    .Select(de => de.Ders)
                    .OrderByDescending(d => d.AkademikYil)
                    .ThenBy(d => d.DersKodu)
                    .ToListAsync();
            }

            var aktifDonem = await _context.AkademikDonemler
                .FirstOrDefaultAsync(ad => ad.AktifMi && !ad.ArsivlendiMi);

            ViewBag.AktifAkademikYil = aktifDonem?.AkademikYil ?? "";
            ViewBag.AktifDonem = aktifDonem?.Donem.ToString() ?? "";
            ViewBag.AktifDonemAdi = aktifDonem != null ? $"{aktifDonem.AkademikYil} {aktifDonem.Donem}" : "";

            ViewBag.AtanmisDersIdler = await _context.DersEgitmenler
                .Where(de => de.KullaniciId == user.Id)
                .Select(de => de.DersId)
                .ToListAsync();

            ViewBag.DersEkleyebilirMi = User.IsInRole("BolumBaskani") || User.IsInRole("Admin");

            return View(dersler);
        }

        // GET: Dersler/Details/5
        public async Task<IActionResult> Details(int? id)
        {
            if (id == null) return NotFound();
            if (!await DerseGoruntulemeYetkiliMiAsync(id.Value)) return Forbid();

            var ders = await _context.Dersler
                .Include(d => d.AkademikDonem)
                .FirstOrDefaultAsync(m => m.Id == id);
            if (ders == null) return NotFound();

            var user = await _userManager.GetUserAsync(User);

            ViewBag.IslemYetkiliMi = await DerseIslemYetkiliMiAsync(id.Value);
            ViewBag.YardimciYonetebilirMi = await YardimciYonetimYetkiliMiAsync(id.Value);
            ViewBag.OgrenciSayisi = await _context.DersOgrenciler.CountAsync(d => d.DersId == id.Value);

            var sinavlar = await _context.Sinavlar
                .Where(s => s.DersId == id.Value)
                .OrderByDescending(s => s.Tarih)
                .ToListAsync();
            ViewBag.Sinavlar = sinavlar;

            var sinavHedefAdimlari = new Dictionary<int, (string Controller, string Action, string Etiket)>();
            foreach (var s in sinavlar)
            {
                bool ocEslesmis = await _context.SoruOgrenmeCiktilari
                    .AnyAsync(soc => soc.Soru.SinavId == s.Id);
                bool puanlanmis = await _context.OgrenciCevaplar
                    .AnyAsync(oc => oc.OgrenciSinav.SinavId == s.Id);
                bool cevapAnahtariVar = s.CevapAnahtariOnaylandi || await _context.CevapAnahtarlari
                    .AnyAsync(ca => ca.Soru.SinavId == s.Id);

                if (s.Sekil == SinavSekli.AcikUclu)
                {
                    bool soruVar = await _context.Sorular.AnyAsync(sr => sr.SinavId == s.Id);

                    if (ocEslesmis)
                        sinavHedefAdimlari[s.Id] = ("Optik", "AnalizRapor", "6. Adım: Rapor");
                    else if (puanlanmis)
                        sinavHedefAdimlari[s.Id] = ("Optik", "OgrenmeCiktilari", "5. Adım: ÖÇ Eşleştir");
                    else
                        sinavHedefAdimlari[s.Id] = ("AcikUcluSinav", "SoruTanimla", soruVar ? "3. Adım: Puanlama" : "2. Adım: Sorular");
                }
                else if (s.Sekil == SinavSekli.Karma)
                {
                    bool optikEslesmis = await _context.OgrenciSinavlar.AnyAsync(os => os.SinavId == s.Id);
                    bool acikUcluSoruVar = await _context.Sorular.AnyAsync(sr => sr.SinavId == s.Id && sr.SoruTipi == SinavSekli.AcikUclu);

                    if (!cevapAnahtariVar)
                        sinavHedefAdimlari[s.Id] = ("Optik", "CevapAnahtari", "2. Adım: Cevap Anahtarı");
                    else if (ocEslesmis)
                        sinavHedefAdimlari[s.Id] = ("Optik", "AnalizRapor", "6. Adım: Rapor");
                    else if (optikEslesmis && acikUcluSoruVar)
                        sinavHedefAdimlari[s.Id] = ("AcikUcluSinav", "Puanlama", "3. Adım: Açık Uçlu Puanla");
                    else if (puanlanmis)
                        sinavHedefAdimlari[s.Id] = ("Optik", "OgrenmeCiktilari", "5. Adım: ÖÇ Eşleştir");
                    else
                        sinavHedefAdimlari[s.Id] = ("Optik", "VeriEslestirme", "3. Adım: Veri Eşleştir");
                }
                else
                {
                    if (!cevapAnahtariVar)
                        sinavHedefAdimlari[s.Id] = ("Optik", "CevapAnahtari", "2. Adım: Cevap Anahtarı");
                    else if (ocEslesmis)
                        sinavHedefAdimlari[s.Id] = ("Optik", "AnalizRapor", "6. Adım: Rapor");
                    else if (puanlanmis)
                        sinavHedefAdimlari[s.Id] = ("Optik", "OgrenmeCiktilari", "5. Adım: ÖÇ Eşleştir");
                    else
                        sinavHedefAdimlari[s.Id] = ("Optik", "VeriEslestirme", "3. Adım: Veri Eşleştir");
                }
            }
            ViewBag.SinavHedefAdimlari = sinavHedefAdimlari;

            var mevcutAtamalar = await _context.DersEgitmenler
                .Where(de => de.DersId == id.Value)
                .Include(de => de.Kullanici)
                .ToListAsync();

            ViewBag.EgitmenAtamalari = mevcutAtamalar;

            var atanmisIds = mevcutAtamalar.Select(a => a.KullaniciId).ToHashSet();
            if (user != null) atanmisIds.Add(user.Id);

            var adayKullanicilar = new List<ApplicationUser>();
            foreach (var k in await _userManager.Users.ToListAsync())
            {
                if (atanmisIds.Contains(k.Id)) continue;
                if (ders.BolumId.HasValue && k.BolumId.HasValue && k.BolumId != ders.BolumId) continue;

                var roller = await _userManager.GetRolesAsync(k);
                if (roller.Contains("OgretimUyesi") || roller.Contains("YardimciOgretimElemani"))
                {
                    adayKullanicilar.Add(k);
                }
            }

            ViewBag.AdayYardimcilar = adayKullanicilar.OrderBy(k => k.AdSoyad).ToList();
            return View(ders);
        }

        // POST: Dersler/YardimciEkle
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> YardimciEkle(int dersId, string kullaniciId)
        {
            if (!await YardimciYonetimYetkiliMiAsync(dersId)) return Forbid();

            var yetkili = await _userManager.GetUserAsync(User);
            var ders = await _context.Dersler.FirstOrDefaultAsync(d => d.Id == dersId);
            var aday = await _userManager.FindByIdAsync(kullaniciId);

            if (ders == null || aday == null) return NotFound();

            var mevcut = await _context.DersEgitmenler
                .FirstOrDefaultAsync(de => de.DersId == dersId && de.KullaniciId == kullaniciId);

            if (mevcut == null)
            {
                _context.DersEgitmenler.Add(new DersEgitmen
                {
                    DersId = dersId,
                    KullaniciId = kullaniciId,
                    YardimciMi = true,
                    AtamaTarihi = DateTime.Now
                });

                _context.DenetimKayitlari.Add(new DenetimKaydi
                {
                    KullaniciId = yetkili!.Id,
                    IslemTuru = "YardimciEgitmenEkleme",
                    Aciklama = $"{ders.DersKodu} dersine {aday.AdSoyad} yardımcı öğretim elemanı olarak atandı."
                });

                await _context.SaveChangesAsync();
                TempData["Basari"] = $"{aday.AdSoyad} derse yardımcı öğretim elemanı olarak atandı.";
            }

            return RedirectToAction(nameof(Details), new { id = dersId });
        }

        // POST: Dersler/YardimciKaldir
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> YardimciKaldir(int dersId, string kullaniciId)
        {
            if (!await YardimciYonetimYetkiliMiAsync(dersId)) return Forbid();

            var yetkili = await _userManager.GetUserAsync(User);
            var ders = await _context.Dersler.FirstOrDefaultAsync(d => d.Id == dersId);
            var kayit = await _context.DersEgitmenler
                .Include(de => de.Kullanici)
                .FirstOrDefaultAsync(de => de.DersId == dersId && de.KullaniciId == kullaniciId && de.YardimciMi);

            if (ders != null && kayit != null)
            {
                _context.DersEgitmenler.Remove(kayit);
                _context.DenetimKayitlari.Add(new DenetimKaydi
                {
                    KullaniciId = yetkili!.Id,
                    IslemTuru = "YardimciEgitmenKaldirma",
                    Aciklama = $"{ders.DersKodu} dersinden {kayit.Kullanici?.AdSoyad} yardımcı yetkisi kaldırıldı."
                });

                await _context.SaveChangesAsync();
                TempData["Basari"] = $"{kayit.Kullanici?.AdSoyad} için yardımcı yetkisi kaldırıldı.";
            }

            return RedirectToAction(nameof(Details), new { id = dersId });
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

        // GET: Dersler/SinifListesiYukle/5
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

        // GET: Dersler/DonemSonu/5
        [HttpGet]
        public async Task<IActionResult> DonemSonu(int id)
        {
            if (!await DerseGoruntulemeYetkiliMiAsync(id)) return Forbid();

            var rapor = await _donemServisi.HesaplaVeKaydetAsync(id, veritabaninaKaydet: true);
            if (rapor == null) return NotFound();

            ViewBag.IslemYetkiliMi = await DerseIslemYetkiliMiAsync(id);
            ViewBag.SonPukoNotu = await _context.DenetimKayitlari
                .Where(d => d.IslemTuru == $"PUKO_DERS_{id}")
                .OrderByDescending(d => d.Tarih)
                .Select(d => d.Aciklama)
                .FirstOrDefaultAsync();

            return View(rapor);
        }

        // GET: Dersler/OgrenciDonemKarneJson/5?ogrenciNo=...
        [HttpGet]
        public async Task<IActionResult> OgrenciDonemKarneJson(
            int id,
            string ogrenciNo,
            [FromServices] DonemSonuKarneServisi karneServisi,
            CancellationToken ct = default)
        {
            if (!await DerseGoruntulemeYetkiliMiAsync(id)) return Forbid();

            var dto = await karneServisi.OgrenciDonemKarnesiGetirAsync(id, ogrenciNo, ct);
            if (dto == null) return NotFound();

            return Json(dto);
        }

        // POST: Dersler/DonemSonuPukoKaydet
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DonemSonuPukoKaydet(
            int dersId,
            string pukoDegerlendirmeNotu)
        {
            if (!await DerseIslemYetkiliMiAsync(dersId)) return Forbid();

            var ders = await _context.Dersler.FindAsync(dersId);
            if (ders == null) return NotFound();

            string temizNot = (pukoDegerlendirmeNotu ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(temizNot))
            {
                TempData["Hata"] = "İyileştirme değerlendirme notu boş bırakılamaz.";
                return RedirectToAction(nameof(DonemSonu), new { id = dersId });
            }

            var yetkili = await _userManager.GetUserAsync(User);
            _context.DenetimKayitlari.Add(new DenetimKaydi
            {
                KullaniciId = yetkili?.Id,
                IslemTuru = $"PUKO_DERS_{dersId}",
                Aciklama = temizNot,
                Tarih = DateTime.Now
            });

            await _context.SaveChangesAsync();
            TempData["Basari"] = "Öğretim elemanı sürekli iyileştirme (PUKÖ) değerlendirmesi kaydedildi.";
            return RedirectToAction(nameof(DonemSonu), new { id = dersId });
        }

        // POST: Dersler/DonemSonuHesapla
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DonemSonuHesapla(
            int dersId,
            decimal vizeAgirlik,
            decimal finalAgirlik,
            bool butunlemeFinaleYerGecer = false)
        {
            if (!await DerseIslemYetkiliMiAsync(dersId)) return Forbid();

            if (vizeAgirlik < 0 || finalAgirlik < 0 || (vizeAgirlik + finalAgirlik) != 100)
            {
                TempData["Hata"] = "Vize ve Final ağırlıkları toplamı tam %100 olmalıdır.";
                return RedirectToAction(nameof(DonemSonu), new { id = dersId });
            }

            await _donemServisi.HesaplaVeKaydetAsync(
                dersId,
                ozelVizeAgirlik: vizeAgirlik,
                ozelFinalAgirlik: finalAgirlik,
                butunlemeFinaleYerGecer: butunlemeFinaleYerGecer,
                veritabaninaKaydet: true);

            var yetkili = await _userManager.GetUserAsync(User);
            if (yetkili != null)
            {
                _context.DenetimKayitlari.Add(new DenetimKaydi
                {
                    KullaniciId = yetkili.Id,
                    IslemTuru = "DonemSonuHesaplama",
                    Aciklama = $"Ders #{dersId} için dönem sonu notları (%{vizeAgirlik} Vize + %{finalAgirlik} Final, Bütünleme: {butunlemeFinaleYerGecer}) hesaplandı."
                });
                await _context.SaveChangesAsync();
            }

            TempData["Basari"] = "Dönem sonu birleşik notlar ve öğrenme çıktıları güncellendi.";
            return RedirectToAction(nameof(DonemSonu), new { id = dersId });
        }

        // GET: Dersler/DonemSonuExcelIndir/5
        [HttpGet]
        public async Task<IActionResult> DonemSonuExcelIndir(int id)
        {
            if (!await DerseGoruntulemeYetkiliMiAsync(id)) return Forbid();

            var dosya = await _donemServisi.DonemSonuObsExcelOlusturAsync(id);
            if (dosya == null) return NotFound();

            return File(
                dosya.Value.Icerik,
                "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                dosya.Value.DosyaAdi);
        }

        // GET: Dersler/DonemSonuWordIndir/5
        [HttpGet]
        public async Task<IActionResult> DonemSonuWordIndir(int id)
        {
            if (!await DerseGoruntulemeYetkiliMiAsync(id)) return Forbid();

            var rapor = await _donemServisi.HesaplaVeKaydetAsync(id, veritabaninaKaydet: false);
            if (rapor == null) return NotFound();

            var sonPuko = await _context.DenetimKayitlari
                .Where(d => d.IslemTuru == $"PUKO_DERS_{id}")
                .OrderByDescending(d => d.Tarih)
                .Select(d => d.Aciklama)
                .FirstOrDefaultAsync();

            var tr = new System.Globalization.CultureInfo("tr-TR");
            var sb = new System.Text.StringBuilder();
            sb.AppendLine("<html xmlns:o='urn:schemas-microsoft-com:office:office' xmlns:w='urn:schemas-microsoft-com:office:word' xmlns='http://www.w3.org/TR/REC-html40'>");
            sb.AppendLine("<head><meta charset='utf-8'><title>Dönem Sonu Raporu</title>");
            sb.AppendLine("<style>body{font-family:Calibri,Arial,sans-serif;font-size:11pt;} table{border-collapse:collapse;width:100%;margin-bottom:14px;} th,td{border:1px solid #999;padding:6px;text-align:left;} th{background:#0b2545;color:#fff;}</style>");
            sb.AppendLine("</head><body>");
            sb.AppendLine($"<h2>{rapor.Ders.DersKodu} — {rapor.Ders.DersAdi} Dönem Sonu Değerlendirme Raporu</h2>");
            sb.AppendLine($"<p><strong>Akademik Yıl / Dönem:</strong> {rapor.Ders.AkademikYil} - {rapor.Ders.Donem} | <strong>Rapor Tarihi:</strong> {DateTime.Now:dd.MM.yyyy HH:mm}</p>");
            sb.AppendLine($"<p><strong>Sınıf Ortalaması:</strong> {rapor.SinifOrtalamasi.ToString("0.00", tr)} | <strong>Medyan:</strong> {rapor.Medyan.ToString("0.00", tr)} | <strong>Standart Sapma:</strong> {rapor.StandartSapma.ToString("0.00", tr)} | <strong>Geçme Oranı:</strong> %{rapor.GecmeOrani.ToString("0.0", tr)}</p>");

            sb.AppendLine("<h3>1. Dönem Sonu Birleşik Öğrenme Çıktısı (ÖÇ) Performansı</h3>");
            sb.AppendLine("<table><tr><th>Kod</th><th>Öğrenme Çıktısı</th><th>Vize (%)</th><th>Final/Büt (%)</th><th>Birleşik (%)</th><th>Durum</th></tr>");
            foreach (var oc in rapor.CiktiOzetleri)
            {
                string durum = oc.ToplamSoruSayisi == 0 ? "Ölçülmedi" : (oc.EsigiGectiMi ? "Eşik Karşılandı" : "Eşiğin Altında");
                sb.AppendLine($"<tr><td>{oc.Cikti.Kod}</td><td>{oc.Cikti.Aciklama}</td><td>%{oc.VizeBasariOrani.ToString("0.0", tr)}</td><td>%{oc.FinalBasariOrani.ToString("0.0", tr)}</td><td>%{oc.BirlesikBasariOrani.ToString("0.0", tr)}</td><td>{durum}</td></tr>");
            }
            sb.AppendLine("</table>");

            sb.AppendLine("<h3>2. Sürekli İyileştirme (PUKÖ) Öğretim Elemanı Değerlendirmesi</h3>");
            sb.AppendLine($"<p>{System.Net.WebUtility.HtmlEncode(sonPuko ?? "Henüz öğretim elemanı PUKÖ değerlendirme notu girilmemiştir.")}</p>");

            sb.AppendLine("<h3>3. Öğrenci Dönem Sonu Başarı Çizelgesi</h3>");
            sb.AppendLine("<table><tr><th>Öğrenci No</th><th>Ad Soyad</th><th>Vize</th><th>Final</th><th>Bütünleme</th><th>Dönem Sonu</th><th>Harf</th><th>Durum</th></tr>");
            foreach (var ogr in rapor.OgrenciSonuclari)
            {
                sb.AppendLine($"<tr><td>{ogr.Ogrenci.OgrenciNo}</td><td>{ogr.Ogrenci.AdSoyad}</td><td>{ogr.VizePuan?.ToString("0.00", tr) ?? "-"}</td><td>{ogr.FinalHamPuan?.ToString("0.00", tr) ?? "-"}</td><td>{ogr.ButunlemePuan?.ToString("0.00", tr) ?? "-"}</td><td><strong>{ogr.DonemSonuPuan.ToString("0.00", tr)}</strong></td><td>{ogr.HarfNotu}</td><td>{(ogr.GectiMi ? "Geçti" : "Kaldı")}</td></tr>");
            }
            sb.AppendLine("</table></body></html>");

            byte[] bytes = System.Text.Encoding.UTF8.GetPreamble().Concat(System.Text.Encoding.UTF8.GetBytes(sb.ToString())).ToArray();
            return File(bytes, "application/msword", $"{rapor.Ders.DersKodu}_DonemSonu_Raporu.doc");
        }
    }
}