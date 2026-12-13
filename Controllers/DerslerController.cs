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

        // Yalnızca Dönem Sonu Birleşik Raporunun durumunu okur:
        // "Taslak" (varsayılan), "Gonderildi", "RevizyonIstendi"
        private async Task<(string Durum, string? Aciklama, DateTime? Tarih)> RaporDurumuGetirAsync(int dersId)
        {
            var sonKayit = await _context.DenetimKayitlari
                .Where(d => d.IslemTuru == $"RAPOR_DURUM_{dersId}")
                .OrderByDescending(d => d.Tarih)
                .FirstOrDefaultAsync();

            if (sonKayit != null && !string.IsNullOrWhiteSpace(sonKayit.Aciklama))
            {
                var parcalar = sonKayit.Aciklama.Split('|', 2);
                string durum = parcalar[0].Trim();
                string? not = parcalar.Length > 1 ? parcalar[1].Trim() : null;
                return (durum, not, sonKayit.Tarih);
            }

            return ("Taslak", null, null);
        }

        // Derse ait en az bir tekil sınav raporu (Vize/Final vb.) gönderilmiş mi kontrol eder
        private async Task<bool> HerhangiBirSinavRaporuGonderilmisMiAsync(int dersId)
        {
            var sinavIdler = await _context.Sinavlar
                .Where(s => s.DersId == dersId)
                .Select(s => s.Id)
                .ToListAsync();

            foreach (var sId in sinavIdler)
            {
                var sonSinavKayit = await _context.DenetimKayitlari
                    .Where(d => d.IslemTuru == $"SinavRaporDurum_{sId}")
                    .OrderByDescending(d => d.Tarih)
                    .FirstOrDefaultAsync();

                if (sonSinavKayit != null && (sonSinavKayit.Aciklama ?? "").Contains("Gonderildi", StringComparison.OrdinalIgnoreCase))
                    return true;
            }

            return false;
        }

        private async Task<bool> DerseGoruntulemeYetkiliMiAsync(int dersId, bool donemSonuZorunluMu = false)
        {
            var user = await _userManager.GetUserAsync(User);
            if (user == null) return false;

            if (User.IsInRole("Admin"))
                return true;

            // Derse doğrudan atanmış öğretim elemanı veya yardımcıysa her zaman görebilir
            bool derseAtanmis = await _context.DersEgitmenler.AnyAsync(de => de.DersId == dersId && de.KullaniciId == user.Id);
            if (derseAtanmis)
                return true;

            var (donemSonuDurumu, _, _) = await RaporDurumuGetirAsync(dersId);
            bool izinVar = donemSonuZorunluMu
                ? donemSonuDurumu == "Gonderildi"
                : (donemSonuDurumu == "Gonderildi" || await HerhangiBirSinavRaporuGonderilmisMiAsync(dersId));

            if (!izinVar)
                return false;

            if (User.IsInRole("Dekanlik"))
                return true;

            if (User.IsInRole("BolumBaskani"))
                return await _context.Dersler.AnyAsync(d => d.Id == dersId && d.BolumId == user.BolumId);

            return false;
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

            var aktifDonem = await _context.AkademikDonemler
                .FirstOrDefaultAsync(ad => ad.AktifMi && !ad.ArsivlendiMi);

            if (aktifDonem != null && (ders.AkademikYil != aktifDonem.AkademikYil || ders.Donem != aktifDonem.Donem))
                return false;

            return await _context.DersEgitmenler.AnyAsync(de => de.DersId == dersId && de.KullaniciId == user.Id);
        }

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
        public async Task<IActionResult> Index(
            bool sadeceBenim = false,
            string aktifSekme = "dersler",
            string? arama = null,
            string? islemTuru = null,
            bool tumunuGoster = false)
        {
            if (User.IsInRole("Dekanlik") && !User.IsInRole("Admin"))
            {
                return RedirectToAction("Index", "Dekanlik");
            }

            var user = await _userManager.GetUserAsync(User);
            if (user == null) return RedirectToAction("Login", "Account");

            List<Ders> dersler;

            if (User.IsInRole("Admin"))
            {
                dersler = await _context.Dersler
                    .Include(d => d.Bolum)
                    .Include(d => d.AkademikDonem)
                    .OrderByDescending(d => d.AkademikYil)
                    .ThenBy(d => d.DersKodu)
                    .ToListAsync();
            }
            else if (User.IsInRole("BolumBaskani") && !sadeceBenim)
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

            var tumYillar = await _context.AkademikDonemler
                .Select(ad => ad.AkademikYil)
                .Union(_context.Dersler.Select(d => d.AkademikYil))
                .Where(y => !string.IsNullOrWhiteSpace(y))
                .Distinct()
                .OrderByDescending(y => y)
                .ToListAsync();

            if (!string.IsNullOrWhiteSpace(aktifDonem?.AkademikYil) && !tumYillar.Contains(aktifDonem.AkademikYil))
                tumYillar.Insert(0, aktifDonem.AkademikYil);

            ViewBag.TumAkademikYillar = tumYillar;
            ViewBag.AktifSekme = string.IsNullOrWhiteSpace(aktifSekme) ? "dersler" : aktifSekme;
            ViewBag.AktifAkademikYil = aktifDonem?.AkademikYil ?? "";
            ViewBag.AktifDonem = aktifDonem?.Donem.ToString() ?? "";
            ViewBag.AktifDonemAdi = aktifDonem != null ? $"{aktifDonem.AkademikYil} {aktifDonem.Donem}" : "";
            ViewBag.SadeceBenim = sadeceBenim;

            var atanmisDersIdler = await _context.DersEgitmenler
                .Where(de => de.KullaniciId == user.Id)
                .Select(de => de.DersId)
                .ToListAsync();

            ViewBag.AtanmisDersIdler = atanmisDersIdler;

            ViewBag.DisFakulteTaleplerim = await _context.DenetimKayitlari
                .Where(dk => dk.KullaniciId == user.Id && dk.IslemTuru == "DIS_FAKULTE_DERS_TALEBI")
                .OrderByDescending(dk => dk.Tarih)
                .Take(10)
                .ToListAsync();

            var raporTalepBildirimleri = new List<(int DersId, string DersKodu, string DersAdi, string Mesaj, DateTime Tarih)>();
            foreach (var dId in atanmisDersIdler.Distinct())
            {
                var sonTalep = await _context.DenetimKayitlari
                    .Where(dk => dk.IslemTuru == $"RAPOR_TALEP_{dId}")
                    .OrderByDescending(dk => dk.Tarih)
                    .FirstOrDefaultAsync();

                if (sonTalep == null) continue;

                // 1) Kullanıcı bildirimi "Okundu / Kapat" ile kapattıysa gösterme
                bool kapatildiMi = await _context.DenetimKayitlari
                    .AnyAsync(dk => dk.IslemTuru == $"RAPOR_TALEP_OKUNDU_{dId}" && dk.Tarih >= sonTalep.Tarih);
                if (kapatildiMi) continue;

                // 2) Bu talepten SONRA Dönem Sonu raporu gönderildiyse gösterme
                var (_, _, donemSonuTarih) = await RaporDurumuGetirAsync(dId);
                var (donemSonuDurum, _, _) = await RaporDurumuGetirAsync(dId);
                if (donemSonuDurum == "Gonderildi" && donemSonuTarih >= sonTalep.Tarih)
                    continue;

                // 3) Bu talepten SONRA derse ait herhangi bir sınav raporu (Vize/Final vb.) gönderildiyse gösterme
                var dersSinavIdler = await _context.Sinavlar
                    .Where(s => s.DersId == dId)
                    .Select(s => s.Id)
                    .ToListAsync();

                bool talepSonrasiSinavRaporuGonderildi = false;
                foreach (var sId in dersSinavIdler)
                {
                    var sinavGonderim = await _context.DenetimKayitlari
                        .Where(dk => dk.IslemTuru == $"SinavRaporDurum_{sId}" && dk.Tarih >= sonTalep.Tarih)
                        .OrderByDescending(dk => dk.Tarih)
                        .FirstOrDefaultAsync();

                    if (sinavGonderim != null && (sinavGonderim.Aciklama ?? "").Contains("Gonderildi", StringComparison.OrdinalIgnoreCase))
                    {
                        talepSonrasiSinavRaporuGonderildi = true;
                        break;
                    }
                }

                if (talepSonrasiSinavRaporuGonderildi)
                    continue;

                var ilgiliDers = dersler.FirstOrDefault(x => x.Id == dId)
                    ?? await _context.Dersler.FindAsync(dId);

                if (ilgiliDers != null)
                {
                    raporTalepBildirimleri.Add((
                        dId,
                        ilgiliDers.DersKodu,
                        ilgiliDers.DersAdi,
                        sonTalep.Aciklama ?? "Rapor gönderimi talep edildi.",
                        sonTalep.Tarih
                    ));
                }
            }
            ViewBag.RaporTalepBildirimleri = raporTalepBildirimleri;

            // Öğretim Elemanı / Yardımcı Öğretim Elemanı İşlem Kayıtları (Filtreli + Sayfalı)
            var ilgiliKullaniciIdleri = await IlgiliEgitmenIdleriniGetirAsync(user.Id);

            var temelLogSorgu = _context.DenetimKayitlari
                .Include(dk => dk.Kullanici)
                .Where(dk => dk.KullaniciId != null && ilgiliKullaniciIdleri.Contains(dk.KullaniciId));

            var islemTurleri = await temelLogSorgu
                .Select(dk => dk.IslemTuru)
                .Distinct()
                .OrderBy(x => x)
                .ToListAsync();

            var filtreliLogSorgu = temelLogSorgu.AsQueryable();

            if (!string.IsNullOrWhiteSpace(islemTuru))
                filtreliLogSorgu = filtreliLogSorgu.Where(dk => dk.IslemTuru == islemTuru);

            if (!string.IsNullOrWhiteSpace(arama))
            {
                string q = arama.Trim().ToLower();
                filtreliLogSorgu = filtreliLogSorgu.Where(dk =>
                    (dk.Aciklama != null && dk.Aciklama.ToLower().Contains(q)) ||
                    (dk.Kullanici != null && dk.Kullanici.AdSoyad.ToLower().Contains(q)));
            }

            int toplamLogSayisi = await filtreliLogSorgu.CountAsync();
            var siraliLoglar = filtreliLogSorgu.OrderByDescending(dk => dk.Tarih);

            ViewBag.IslemKayitlarim = tumunuGoster
                ? await siraliLoglar.ToListAsync()
                : await siraliLoglar.Take(30).ToListAsync();

            ViewBag.IslemTurleri = islemTurleri;
            ViewBag.SeciliIslemTuru = islemTuru ?? string.Empty;
            ViewBag.AramaMetni = arama ?? string.Empty;
            ViewBag.TumunuGoster = tumunuGoster;
            ViewBag.ToplamLogSayisi = toplamLogSayisi;

            return View(dersler);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RaporTalepBildirimKapat(int dersId)
        {
            var user = await _userManager.GetUserAsync(User);
            if (user == null) return RedirectToAction("Login", "Account");

            _context.DenetimKayitlari.Add(new DenetimKaydi
            {
                KullaniciId = user.Id,
                IslemTuru = $"RAPOR_TALEP_OKUNDU_{dersId}",
                Aciklama = "Öğretim elemanı rapor talebi bildirimini kapattı.",
                Tarih = DateTime.Now
            });

            await _context.SaveChangesAsync();
            return RedirectToAction(nameof(Index));
        }

        [HttpGet]
        public async Task<IActionResult> IslemKayitlarimPdf(string? arama = null, string? islemTuru = null)
        {
            var user = await _userManager.GetUserAsync(User);
            if (user == null) return RedirectToAction("Login", "Account");

            var ilgiliKullaniciIdleri = await IlgiliEgitmenIdleriniGetirAsync(user.Id);

            var logSorgu = _context.DenetimKayitlari
                .Include(dk => dk.Kullanici)
                .Where(dk => dk.KullaniciId != null && ilgiliKullaniciIdleri.Contains(dk.KullaniciId));

            if (!string.IsNullOrWhiteSpace(islemTuru))
                logSorgu = logSorgu.Where(dk => dk.IslemTuru == islemTuru);

            if (!string.IsNullOrWhiteSpace(arama))
            {
                string q = arama.Trim().ToLower();
                logSorgu = logSorgu.Where(dk =>
                    (dk.Aciklama != null && dk.Aciklama.ToLower().Contains(q)) ||
                    (dk.Kullanici != null && dk.Kullanici.AdSoyad.ToLower().Contains(q)));
            }

            var kayitlar = await logSorgu.OrderByDescending(dk => dk.Tarih).ToListAsync();
            var pdfBytes = HocaIslemKayitlariPdfOlustur(kayitlar, user.AdSoyad, islemTuru, arama);
            return File(pdfBytes, "application/pdf", $"Islem_Kayitlarim_{DateTime.Now:yyyyMMdd_HHmm}.pdf");
        }

        private async Task<HashSet<string>> IlgiliEgitmenIdleriniGetirAsync(string userId)
        {
            var ilgiliKullaniciIdleri = new HashSet<string> { userId };

            var asilDersIdler = await _context.DersEgitmenler
                .Where(de => de.KullaniciId == userId && !de.YardimciMi)
                .Select(de => de.DersId)
                .ToListAsync();

            if (asilDersIdler.Count > 0)
            {
                var yardimciIdler = await _context.DersEgitmenler
                    .Where(de => asilDersIdler.Contains(de.DersId) && de.YardimciMi)
                    .Select(de => de.KullaniciId)
                    .ToListAsync();

                foreach (var yId in yardimciIdler)
                    ilgiliKullaniciIdleri.Add(yId);
            }

            return ilgiliKullaniciIdleri;
        }

        private static byte[] HocaIslemKayitlariPdfOlustur(List<DenetimKaydi> kayitlar, string? hocaAdi, string? islemTuru, string? arama)
        {
            var satirlar = new List<string>
            {
                "SELCUK UNIVERSITESI TEKNOLOJI FAKULTESI",
                "OGRETIM ELEMANI ISLEM KAYITLARI RAPORU",
                $"Ogretim Elemani: {HocaPdfTemizle(hocaAdi)} | Tarih: {DateTime.Now:dd.MM.yyyy HH:mm} | Kayit: {kayitlar.Count}",
                $"Filtre: Islem={(string.IsNullOrWhiteSpace(islemTuru) ? "Tumu" : HocaPdfTemizle(islemTuru))}, Arama={(string.IsNullOrWhiteSpace(arama) ? "-" : HocaPdfTemizle(arama))}",
                new string('-', 95)
            };

            foreach (var k in kayitlar)
            {
                string kullanici = HocaPdfTemizle(k.Kullanici?.AdSoyad ?? "Sistem");
                string tur = HocaPdfTemizle(k.IslemTuru);
                string aciklama = HocaPdfTemizle(k.Aciklama);
                string tam = $"{k.Tarih:dd.MM.yyyy HH:mm} | {kullanici} | [{tur}] {aciklama}";

                for (int i = 0; i < tam.Length; i += 95)
                {
                    int len = Math.Min(95, tam.Length - i);
                    satirlar.Add((i == 0 ? "" : "   ") + tam.Substring(i, len));
                }
            }

            if (kayitlar.Count == 0)
                satirlar.Add("Secili filtreye uygun islem kaydi bulunamadi.");

            const int sayfaBasinaSatir = 46;
            var sayfalar = satirlar
                .Select((s, idx) => new { s, idx })
                .GroupBy(x => x.idx / sayfaBasinaSatir)
                .Select(g => g.Select(x => x.s).ToList())
                .ToList();

            var objeler = new List<string>();
            int pageCount = sayfalar.Count;
            int firstPageObj = 3;
            int fontObj = firstPageObj + pageCount * 2;

            objeler.Add("<< /Type /Catalog /Pages 2 0 R >>");
            var kids = string.Join(" ", Enumerable.Range(0, pageCount).Select(i => $"{firstPageObj + i * 2} 0 R"));
            objeler.Add($"<< /Type /Pages /Kids [ {kids} ] /Count {pageCount} >>");

            for (int i = 0; i < pageCount; i++)
            {
                int pageObjId = firstPageObj + i * 2;
                int contentObjId = pageObjId + 1;
                objeler.Add($"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << /Font << /F1 {fontObj} 0 R >> >> /Contents {contentObjId} 0 R >>");

                var sb = new System.Text.StringBuilder();
                sb.AppendLine("BT\n/F1 9 Tf\n36 804 Td\n15 TL");
                foreach (var line in sayfalar[i])
                {
                    string escaped = line.Replace("\\", "\\\\").Replace("(", "\\(").Replace(")", "\\)");
                    sb.AppendLine($"({escaped}) Tj\nT*");
                }
                sb.AppendLine($"(Sayfa {i + 1} / {pageCount}) Tj\nET");

                byte[] streamBytes = System.Text.Encoding.ASCII.GetBytes(sb.ToString());
                objeler.Add($"<< /Length {streamBytes.Length} >>\nstream\n{sb}endstream");
            }

            objeler.Add("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>");

            using var ms = new MemoryStream();
            void WriteAscii(string text)
            {
                var b = System.Text.Encoding.ASCII.GetBytes(text);
                ms.Write(b, 0, b.Length);
            }

            WriteAscii("%PDF-1.4\n");
            var offsets = new List<long> { 0 };
            for (int i = 0; i < objeler.Count; i++)
            {
                offsets.Add(ms.Position);
                WriteAscii($"{i + 1} 0 obj\n{objeler[i]}\nendobj\n");
            }

            long xrefPos = ms.Position;
            WriteAscii($"xref\n0 {objeler.Count + 1}\n0000000000 65535 f \n");
            for (int i = 1; i <= objeler.Count; i++)
                WriteAscii($"{offsets[i]:D10} 00000 n \n");

            WriteAscii($"trailer\n<< /Size {objeler.Count + 1} /Root 1 0 R >>\nstartxref\n{xrefPos}\n%%EOF");
            return ms.ToArray();
        }

        private static string HocaPdfTemizle(string? metin)
        {
            if (string.IsNullOrWhiteSpace(metin)) return "-";
            return metin
                .Replace('ğ', 'g').Replace('Ğ', 'G')
                .Replace('ü', 'u').Replace('Ü', 'U')
                .Replace('ş', 's').Replace('Ş', 'S')
                .Replace('ı', 'i').Replace('İ', 'I')
                .Replace('ö', 'o').Replace('Ö', 'O')
                .Replace('ç', 'c').Replace('Ç', 'C');
        }

        // POST: Dersler/DisFakulteDersTalep (Öğretim Üyesi dış fakülte ders talebi)
        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Roles = "OgretimUyesi,BolumBaskani,Admin")]
        public async Task<IActionResult> DisFakulteDersTalep(string fakulteAdi, string bolumAdi, string dersKodu, string dersAdi, int kredi = 3, int akts = 5)
        {
            var user = await _userManager.GetUserAsync(User);
            if (user == null) return RedirectToAction("Login", "Account");

            if (string.IsNullOrWhiteSpace(fakulteAdi) || string.IsNullOrWhiteSpace(dersKodu) || string.IsNullOrWhiteSpace(dersAdi))
            {
                TempData["Hata"] = "Fakülte adı, ders kodu ve ders adı zorunludur.";
                return RedirectToAction(nameof(Index), new { sadeceBenim = true });
            }

            string kodTemiz = dersKodu.Trim().ToUpperInvariant();
            string payload = $"BEKLIYOR|{fakulteAdi.Trim()}|{bolumAdi?.Trim() ?? "-"}|{kodTemiz}|{dersAdi.Trim()}|{kredi}|{akts}|{user.AdSoyad}";

            _context.DenetimKayitlari.Add(new DenetimKaydi
            {
                KullaniciId = user.Id,
                IslemTuru = "DIS_FAKULTE_DERS_TALEBI",
                Aciklama = payload,
                Tarih = DateTime.Now
            });

            await _context.SaveChangesAsync();
            TempData["Basari"] = $"{kodTemiz} - {dersAdi.Trim()} için dış fakülte ders ekleme talebiniz oluşturuldu; onaylandığında ders panonuza eklenecektir.";
            return RedirectToAction(nameof(Index), new { sadeceBenim = true });
        }

        // GET: Dersler/Details/5
        public async Task<IActionResult> Details(int? id)
        {
            if (id == null) return NotFound();
            if (!await DerseGoruntulemeYetkiliMiAsync(id.Value, donemSonuZorunluMu: false))
            {
                TempData["Hata"] = "Bu dersin analiz ve raporları öğretim elemanı tarafından henüz 'Bölüm Başkanlığına Gönder' ile onaylanmamıştır.";
                return RedirectToAction(nameof(Index));
            }

            var ders = await _context.Dersler
                .Include(d => d.AkademikDonem)
                .FirstOrDefaultAsync(m => m.Id == id);
            if (ders == null) return NotFound();

            var user = await _userManager.GetUserAsync(User);

            ViewBag.IslemYetkiliMi = await DerseIslemYetkiliMiAsync(id.Value);
            ViewBag.YardimciYonetebilirMi = await YardimciYonetimYetkiliMiAsync(id.Value);
            ViewBag.OgrenciSayisi = await _context.DersOgrenciler.CountAsync(d => d.DersId == id.Value);

            var raporDurumBilgi = await RaporDurumuGetirAsync(id.Value);
            ViewBag.RaporDurumu = raporDurumBilgi.Durum;
            ViewBag.RaporDurumAciklama = raporDurumBilgi.Aciklama;
            ViewBag.RaporDurumTarihi = raporDurumBilgi.Tarih;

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

        // POST: Dersler/RaporBolumBaskanliginaGonder (Yalnızca Dönem Sonu Birleşik Raporu için)
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RaporBolumBaskanliginaGonder(int dersId)
        {
            if (!await DerseIslemYetkiliMiAsync(dersId)) return Forbid();

            var ders = await _context.Dersler.FindAsync(dersId);
            if (ders == null) return NotFound();

            var user = await _userManager.GetUserAsync(User);
            _context.DenetimKayitlari.Add(new DenetimKaydi
            {
                KullaniciId = user?.Id,
                IslemTuru = $"RAPOR_DURUM_{dersId}",
                Aciklama = $"Gonderildi|{ders.DersKodu} - {ders.DersAdi} Dönem Sonu Birleşik Raporu Bölüm Başkanlığı ve Dekanlık erişimine açıldı.",
                Tarih = DateTime.Now
            });

            _context.DenetimKayitlari.Add(new DenetimKaydi
            {
                KullaniciId = user?.Id,
                IslemTuru = "RaporGonderildi",
                Aciklama = $"{ders.DersKodu} - {ders.DersAdi} dersi Dönem Sonu değerlendirme raporu Bölüm Başkanlığına gönderildi.",
                Tarih = DateTime.Now
            });

            await _context.SaveChangesAsync();
            TempData["Basari"] = "Dönem sonu birleşik raporu onaylandı ve Bölüm Başkanlığı ile Dekanlık görünümüne açıldı.";
            return RedirectToAction(nameof(DonemSonu), new { id = dersId });
        }

        // POST: Dersler/RaporRevizyonIste (Bölüm Başkanı revizyon talebi)
        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Roles = "BolumBaskani,Admin")]
        public async Task<IActionResult> RaporRevizyonIste(int dersId, string revizyonNotu, int? sinavId = null)
        {
            var ders = await _context.Dersler.FindAsync(dersId);
            if (ders == null) return NotFound();

            var user = await _userManager.GetUserAsync(User);
            string temizNot = string.IsNullOrWhiteSpace(revizyonNotu) ? "Bölüm Başkanlığı tarafından revizyon istendi." : revizyonNotu.Trim();

            if (sinavId.HasValue && sinavId.Value > 0)
            {
                var sinav = await _context.Sinavlar.FirstOrDefaultAsync(s => s.Id == sinavId.Value && s.DersId == dersId);
                string sinavBaslik = sinav?.Baslik ?? $"Sınav #{sinavId.Value}";

                _context.DenetimKayitlari.Add(new DenetimKaydi
                {
                    KullaniciId = user?.Id,
                    IslemTuru = $"SinavRaporDurum_{sinavId.Value}",
                    Aciklama = $"RevizyonIstendi|{temizNot}",
                    Tarih = DateTime.Now
                });

                _context.DenetimKayitlari.Add(new DenetimKaydi
                {
                    KullaniciId = user?.Id,
                    IslemTuru = "SinavRaporRevizyonIstendi",
                    Aciklama = $"{ders.DersKodu} - '{sinavBaslik}' raporu için revizyon istendi: {temizNot}",
                    Tarih = DateTime.Now
                });
            }
            else
            {
                _context.DenetimKayitlari.Add(new DenetimKaydi
                {
                    KullaniciId = user?.Id,
                    IslemTuru = $"RAPOR_DURUM_{dersId}",
                    Aciklama = $"RevizyonIstendi|{temizNot}",
                    Tarih = DateTime.Now
                });

                _context.DenetimKayitlari.Add(new DenetimKaydi
                {
                    KullaniciId = user?.Id,
                    IslemTuru = "RaporRevizyonIstendi",
                    Aciklama = $"{ders.DersKodu} dönem sonu raporu için revizyon istendi: {temizNot}",
                    Tarih = DateTime.Now
                });
            }

            await _context.SaveChangesAsync();
            TempData["Basari"] = "Revizyon talebi öğretim elemanına iletildi; rapor tekrar taslak durumuna alındı.";
            return RedirectToAction(nameof(Index));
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
                    Aciklama = $"{ders.DersKodu} dersine {aday.AdSoyad} yardımcı öğretim elemanı olarak atandı.",
                    Tarih = DateTime.Now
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
                    Aciklama = $"{ders.DersKodu} dersinden {kayit.Kullanici?.AdSoyad} yardımcı yetkisi kaldırıldı.",
                    Tarih = DateTime.Now
                });

                await _context.SaveChangesAsync();
                TempData["Basari"] = $"{kayit.Kullanici?.AdSoyad} için yardımcı yetkisi kaldırıldı.";
            }

            return RedirectToAction(nameof(Details), new { id = dersId });
        }

        // GET: Dersler/Create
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

        // GET: Dersler/Edit/5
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
            if (!await DerseGoruntulemeYetkiliMiAsync(id, donemSonuZorunluMu: true))
            {
                TempData["Hata"] = "Dönem sonu birleşik raporu öğretim elemanı tarafından henüz 'Bölüm Başkanlığına Gönder' olarak onaylanmamıştır.";
                return RedirectToAction(nameof(Index));
            }

            var rapor = await _donemServisi.HesaplaVeKaydetAsync(id, veritabaninaKaydet: true);
            if (rapor == null) return NotFound();

            var raporDurumBilgi = await RaporDurumuGetirAsync(id);
            ViewBag.RaporDurumu = raporDurumBilgi.Durum;
            ViewBag.RaporDurumAciklama = raporDurumBilgi.Aciklama;
            ViewBag.RaporDurumTarihi = raporDurumBilgi.Tarih;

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
            if (!await DerseGoruntulemeYetkiliMiAsync(id, donemSonuZorunluMu: true)) return Forbid();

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
                    Aciklama = $"Ders #{dersId} için dönem sonu notları (%{vizeAgirlik} Vize + %{finalAgirlik} Final, Bütünleme: {butunlemeFinaleYerGecer}) hesaplandı.",
                    Tarih = DateTime.Now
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
            if (!await DerseGoruntulemeYetkiliMiAsync(id, donemSonuZorunluMu: true)) return Forbid();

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
            if (!await DerseGoruntulemeYetkiliMiAsync(id, donemSonuZorunluMu: true)) return Forbid();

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