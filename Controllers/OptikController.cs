using System.Text;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SinavBasariAnalizSistemi.Data;
using SinavBasariAnalizSistemi.Models;

namespace SinavBasariAnalizSistemi.Controllers
{
    public class OptikController : Controller
    {
        private const int OgrenciNoMaks = 9;
        private readonly AppDbContext _context;

        public OptikController(AppDbContext context)
        {
            _context = context;
        }

        // Dosyadan okunan bir satırın ayrıştırılmış hâli
        private sealed record OptikKayit(string No, string Ad, string Kitapcik, string Cevaplar);

        // GET: Optik/Yukle/2
        [HttpGet]
        public async Task<IActionResult> Yukle(int? id)
        {
            if (id == null) return NotFound();

            var sinav = await _context.Sinavlar
                .Include(s => s.Ders)
                .FirstOrDefaultAsync(s => s.Id == id);
            if (sinav == null) return NotFound();

            return await GorunumAsync(sinav);
        }

        // POST: Optik/Yukle/2
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Yukle(int id, IFormFile? dosya)
        {
            var sinav = await _context.Sinavlar
                .Include(s => s.Ders)
                .Include(s => s.Sorular)
                .FirstOrDefaultAsync(s => s.Id == id);
            if (sinav == null) return NotFound();

            // 1) Ön kontroller
            if (sinav.Sekil != SinavSekli.CoktanSecmeli)
            {
                ViewBag.Hata = "Optik yükleme sadece çoktan seçmeli sınavlar için yapılır.";
                return await GorunumAsync(sinav);
            }
            if (dosya == null || dosya.Length == 0)
            {
                ViewBag.Hata = "Lütfen bir .txt dosyası seçin.";
                return await GorunumAsync(sinav);
            }

            var sorular = sinav.Sorular.OrderBy(s => s.SoruNo).ToList();

            var anahtarSatirlari = await _context.CevapAnahtarlari
                .Where(c => c.Soru.SinavId == id)
                .ToListAsync();
            if (anahtarSatirlari.Count == 0)
            {
                ViewBag.Hata = "Bu sınav için cevap anahtarı yok. Önce Sınavlar sayfasından 'Cevap Anahtarı' girin.";
                return await GorunumAsync(sinav);
            }

            // kitapçık harfi -> (soru Id -> doğru şık/şıklar)
            var anahtarlar = anahtarSatirlari
                .GroupBy(c => c.Kitapcik)
                .ToDictionary(g => g.Key, g => g.ToDictionary(c => c.SoruId, c => c.DogruSiklar));

            // 2) Dosyayı oku ve satırları kontrol et (veritabanına henüz dokunulmuyor)
            var duzen = await _context.OptikFormAyarlari.FirstOrDefaultAsync() ?? VarsayilanDuzen();
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            var kodlama = Encoding.GetEncoding(duzen.Kodlama);
            int gerekliUzunluk = duzen.CevapBaslangic - 1 + sorular.Count;
            string beklenenTur = sinav.Tur switch
            {
                SinavTuru.Vize => "V",
                SinavTuru.Final => "F",
                _ => "B"
            };

            var uyarilar = new List<string>();
            var kayitlar = new List<OptikKayit>();
            var gorulenNolar = new HashSet<string>();
            int satirNo = 0;

            using (var okuyucu = new StreamReader(dosya.OpenReadStream(), kodlama, detectEncodingFromByteOrderMarks: true))
            {
                string? satir;
                while ((satir = await okuyucu.ReadLineAsync()) != null)
                {
                    satirNo++;
                    if (string.IsNullOrWhiteSpace(satir)) continue;

                    if (satir.Length < gerekliUzunluk)
                    {
                        uyarilar.Add($"Satır {satirNo}: çok kısa ({satir.Length} karakter, en az {gerekliUzunluk} olmalı), atlandı.");
                        continue;
                    }

                    string no = Kes(satir, duzen.OgrenciNoBaslangic, duzen.OgrenciNoUzunluk);
                    string tur = Kes(satir, duzen.SinavTuruBaslangic, duzen.SinavTuruUzunluk).ToUpper();
                    string ad = Kes(satir, duzen.AdSoyadBaslangic, duzen.AdSoyadUzunluk);
                    string kitapcik = Kes(satir, duzen.KitapcikBaslangic, duzen.KitapcikUzunluk).ToUpper();
                    string cevaplar = satir.Substring(duzen.CevapBaslangic - 1, sorular.Count);

                    if (no.Length > 0 && no.All(ch => ch == 'x' || ch == 'X'))
                    {
                        uyarilar.Add($"Satır {satirNo}: cevap anahtarı satırı, atlandı (anahtar 'Cevap Anahtarı' sayfasından girilir).");
                        continue;
                    }
                    if (no.Length == 0 || no.Length > OgrenciNoMaks)
                    {
                        uyarilar.Add($"Satır {satirNo}: öğrenci numarası geçersiz ('{no}'), atlandı.");
                        continue;
                    }
                    if (tur != beklenenTur)
                    {
                        uyarilar.Add($"Satır {satirNo} ({no}): sınav türü '{tur}', bu sınav için '{beklenenTur}' beklenir, atlandı.");
                        continue;
                    }
                    if (!anahtarlar.ContainsKey(kitapcik))
                    {
                        uyarilar.Add($"Satır {satirNo} ({no}): '{kitapcik}' kitapçığı için cevap anahtarı yok, atlandı.");
                        continue;
                    }
                    if (!gorulenNolar.Add(no))
                    {
                        uyarilar.Add($"Satır {satirNo} ({no}): bu öğrenci dosyada daha önce geçti, atlandı.");
                        continue;
                    }

                    kayitlar.Add(new OptikKayit(no, ad, kitapcik, cevaplar));
                }
            }

            if (kayitlar.Count == 0)
            {
                ViewBag.Hata = "Dosyadan geçerli hiç öğrenci satırı okunamadı.";
                ViewBag.Uyarilar = uyarilar;
                return await GorunumAsync(sinav);
            }

            // 3) Veritabanına yaz: hepsi tek işlemde (ya hepsi kaydolur ya hiçbiri)
            await using var islem = await _context.Database.BeginTransactionAsync();

            var numaralar = kayitlar.Select(k => k.No).ToList();

            // Bu sınavda bu öğrencilerin eski sonuçları varsa sil (aynı dosyayı tekrar yüklemek sorun çıkarmaz).
            // Cevap satırları veritabanındaki ON DELETE CASCADE ile birlikte silinir.
            var eskiler = await _context.OgrenciSinavlar
                .Where(os => os.SinavId == id && numaralar.Contains(os.Ogrenci.OgrenciNo))
                .ToListAsync();
            _context.OgrenciSinavlar.RemoveRange(eskiler);
            await _context.SaveChangesAsync();

            // Sistemde olmayan öğrencileri dosyadaki bilgiyle oluştur (Excel sınıf listesi sonra gelecek)
            var ogrenciler = await _context.Ogrenciler
                .Where(o => numaralar.Contains(o.OgrenciNo))
                .ToDictionaryAsync(o => o.OgrenciNo);
            int yeniOgrenci = 0;
            foreach (var k in kayitlar)
            {
                if (ogrenciler.ContainsKey(k.No)) continue;
                var yeni = new Ogrenci
                {
                    OgrenciNo = k.No,
                    AdSoyad = k.Ad.Length == 0 ? "-" : k.Ad,
                    OgretimTuru = OgretimTuru.NormalOgretim
                };
                _context.Ogrenciler.Add(yeni);
                ogrenciler[k.No] = yeni;
                yeniOgrenci++;
            }

            // Puanla ve kaydedilecekler listesine ekle
            foreach (var k in kayitlar)
            {
                var anahtar = anahtarlar[k.Kitapcik];
                var os = new OgrenciSinav
                {
                    SinavId = id,
                    Ogrenci = ogrenciler[k.No],
                    Kitapcik = k.Kitapcik,
                    BonusPuan = 0,
                    OgrenciCevaplari = new List<OgrenciCevap>()
                };

                decimal ham = 0;
                for (int i = 0; i < sorular.Count; i++)
                {
                    var soru = sorular[i];
                    char isaret = char.ToUpper(k.Cevaplar[i]);
                    string? verilen = "ABCDE".Contains(isaret) ? isaret.ToString() : null;

                    string dogru = anahtar.TryGetValue(soru.Id, out var d) ? d : "";
                    bool dogruMu = verilen != null && dogru.Contains(verilen);
                    decimal puan = dogruMu ? soru.Puan : 0;
                    ham += puan;

                    os.OgrenciCevaplari.Add(new OgrenciCevap
                    {
                        SoruId = soru.Id,
                        VerilenSik = verilen,
                        DogruMu = dogruMu,
                        AlinanPuan = puan
                    });
                }

                os.HamPuan = ham;
                os.NihaiPuan = ham + os.BonusPuan;
                _context.OgrenciSinavlar.Add(os);
            }

            await _context.SaveChangesAsync();
            await islem.CommitAsync();

            ViewBag.Ozet = $"{kayitlar.Count} öğrenci puanlandı ({yeniOgrenci} yeni öğrenci eklendi, {eskiler.Count} eski sonuç yenisiyle değiştirildi).";
            ViewBag.Uyarilar = uyarilar;
            return await GorunumAsync(sinav);
        }

        // Sayfayı, bu sınavın mevcut sonuçlarıyla birlikte gösterir
        private async Task<IActionResult> GorunumAsync(Sinav sinav)
        {
            ViewBag.Sonuclar = await _context.OgrenciSinavlar
                .Include(os => os.Ogrenci)
                .Where(os => os.SinavId == sinav.Id)
                .OrderBy(os => os.Ogrenci.OgrenciNo)
                .ToListAsync();
            return View(sinav);
        }

        // Satırdan sabit konumlu bir alan keser. Konumlar 1'den başlar, C# 0'dan saydığı için 1 çıkarılır.
        private static string Kes(string satir, int baslangic, int uzunluk)
        {
            int bas = baslangic - 1;
            if (bas < 0 || bas >= satir.Length) return string.Empty;
            int uz = Math.Min(uzunluk, satir.Length - bas);
            return satir.Substring(bas, uz).Trim();
        }

        // Örnek optik satırından çıkarılan varsayılan düzen (konumlar 1'den başlar).
        // Gerçek dosya farklıysa buradaki sayıları (ya da OptikFormAyarlari tablosunu) güncelleyin.
        private static OptikFormAyari VarsayilanDuzen() => new OptikFormAyari
        {
            Ad = "Varsayılan",
            OgrenciNoBaslangic = 1,
            OgrenciNoUzunluk = 9,
            SinavTuruBaslangic = 11,
            SinavTuruUzunluk = 1,
            AdSoyadBaslangic = 13,
            AdSoyadUzunluk = 9,
            KitapcikBaslangic = 23,
            KitapcikUzunluk = 1,
            CevapBaslangic = 24,
            Kodlama = "UTF-8"
        };
    }
}