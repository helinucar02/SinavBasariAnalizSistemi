using System.Globalization;
using System.Text.RegularExpressions;

namespace SinavBasariAnalizSistemi.Services
{
    public static class OptikAyristirici
    {
        public static string RakamlariTemizle(string? metin)
        {
            if (string.IsNullOrWhiteSpace(metin)) return string.Empty;
            return Regex.Replace(metin.Trim(), @"\D+", "");
        }

        public static string AdNormalizeEt(string? adSoyad)
        {
            if (string.IsNullOrWhiteSpace(adSoyad)) return string.Empty;
            var tr = new CultureInfo("tr-TR");
            string temiz = Regex.Replace(adSoyad.Trim().ToLower(tr), @"\s+", " ");
            temiz = temiz
                .Replace('ı', 'i')
                .Replace('İ', 'i')
                .Replace('ş', 's')
                .Replace('ğ', 'g')
                .Replace('ü', 'u')
                .Replace('ö', 'o')
                .Replace('ç', 'c');
            return temiz;
        }

        public static bool OptikSatirAyristir(
            string satir,
            out bool cevapAnahtariSatiriMi,
            out string ogrenciNo,
            out string kitapcik,
            out string cevaplar)
        {
            cevapAnahtariSatiriMi = false;
            ogrenciNo = string.Empty;
            kitapcik = "A";
            cevaplar = string.Empty;

            if (string.IsNullOrWhiteSpace(satir)) return false;

            string temizSatir = Regex.Replace(satir.Trim(), @"\s+", " ");

            // Satır sonundaki şık bloğunu yakala (A-E veya -)
            var sonDiziMatch = Regex.Match(temizSatir, @"([A-Ea-e\-]+)$");
            if (!sonDiziMatch.Success) return false;

            cevaplar = sonDiziMatch.Groups[1].Value.ToUpper();
            string solKisim = temizSatir[..sonDiziMatch.Index].Trim();
            if (string.IsNullOrWhiteSpace(solKisim)) return false;

            // 1) Cevap anahtarı satırı: başta 000000000 (veya tümü sıfır) ve kitapçık harfi
            var anahtarMatch = Regex.Match(solKisim, @"^(0+)\s+([A-Ea-e])$");
            if (anahtarMatch.Success)
            {
                cevapAnahtariSatiriMi = true;
                ogrenciNo = anahtarMatch.Groups[1].Value;
                kitapcik = anahtarMatch.Groups[2].Value.ToUpper();
                return true;
            }

            // 2) Öğrenci satırı: baştaki öğrenci numarasını al
            var noMatch = Regex.Match(solKisim, @"^(\d{5,}|\d+)");
            if (!noMatch.Success) return false;

            ogrenciNo = RakamlariTemizle(noMatch.Groups[1].Value);
            string kalanKisim = solKisim[noMatch.Length..].Trim();

            // Varsa oturum/sınav grubu kodu (1, 2 vb.) atlanır, ad soyadın başındaki kitapçık harfi yakalanır
            var adMatch = Regex.Match(kalanKisim, @"^(?:[1-9]\d*\s+)?([A-Za-zÇĞİÖŞÜçğıöşü])");
            if (adMatch.Success)
            {
                string ilkHarf = adMatch.Groups[1].Value.ToUpper(new CultureInfo("tr-TR"));
                kitapcik = ilkHarf switch
                {
                    "A" => "A",
                    "B" => "B",
                    "C" => "C",
                    "D" => "D",
                    "E" => "E",
                    _ => "A"
                };
            }

            return !string.IsNullOrWhiteSpace(ogrenciNo);
        }
    }
}