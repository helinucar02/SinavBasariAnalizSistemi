using SinavBasariAnalizSistemi.Models;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace SinavBasariAnalizSistemi.Services
{
    public class SoruEslesmeOnerisi
    {
        public int SoruId { get; set; }
        public int SoruNo { get; set; }
        public int OgrenmeCiktisiId { get; set; }
        public decimal KatkiAgirligi { get; set; } = 100m;
        public bool BirincilMi { get; set; } = true;
        public string AiGerekce { get; set; } = string.Empty;
        public string ModelBilgisi { get; set; } = string.Empty;
    }

    public interface IYapayZekaEslesmeServisi
    {
        Task<(List<SoruEslesmeOnerisi> Oneriler, string KullanilanModel, string DurumMesaji)> EslesmeOnerAsync(
            string dersKodu,
            string dersAdi,
            IReadOnlyList<Soru> sorular,
            IReadOnlyList<OgrenmeCiktisi> ogrenmeCiktilari,
            CancellationToken cancellationToken = default);
    }

    public class YapayZekaEslesmeServisi : IYapayZekaEslesmeServisi
    {
        private readonly HttpClient _httpClient;
        private readonly IConfiguration _configuration;

        public YapayZekaEslesmeServisi(HttpClient httpClient, IConfiguration configuration)
        {
            _httpClient = httpClient;
            _configuration = configuration;
        }

        public async Task<(List<SoruEslesmeOnerisi> Oneriler, string KullanilanModel, string DurumMesaji)> EslesmeOnerAsync(
            string dersKodu,
            string dersAdi,
            IReadOnlyList<Soru> sorular,
            IReadOnlyList<OgrenmeCiktisi> ogrenmeCiktilari,
            CancellationToken cancellationToken = default)
        {
            if (sorular.Count == 0 || ogrenmeCiktilari.Count == 0)
            {
                return (new List<SoruEslesmeOnerisi>(), "none", "Eşleştirme için soru veya aktif öğrenme çıktısı bulunamadı.");
            }

            string? apiKey = _configuration["YapayZeka:ApiKey"]
                ?? Environment.GetEnvironmentVariable("GEMINI_API_KEY");

            string modelAdi = _configuration["YapayZeka:Model"] ?? "gemini-2.5-flash";

            if (!string.IsNullOrWhiteSpace(apiKey))
            {
                try
                {
                    var geminiSonuc = await GeminiIleEslestirAsync(
                        apiKey.Trim(),
                        modelAdi.Trim(),
                        dersKodu,
                        dersAdi,
                        sorular,
                        ogrenmeCiktilari,
                        cancellationToken);

                    if (geminiSonuc.Count > 0)
                    {
                        return (
                            geminiSonuc,
                            modelAdi.Trim(),
                            $"Yapay zekâ ({modelAdi.Trim()}) {geminiSonuc.Count} soru için eşleştirme önerisi üretti."
                        );
                    }
                }
                catch (Exception ex)
                {
                    var yedekOneriler = YerelAnalizIleEslestir(sorular, ogrenmeCiktilari, "yerel-yedek-v1");
                    return (
                        yedekOneriler,
                        "yerel-yedek-v1",
                        $"API çağrısında sorun oluştu ({ex.Message}); yerel analiz yedeği ile {yedekOneriler.Count} öneri üretildi."
                    );
                }
            }

            var yerelOneriler = YerelAnalizIleEslestir(sorular, ogrenmeCiktilari, "yerel-kural-motoru-v1");
            return (
                yerelOneriler,
                "yerel-kural-motoru-v1",
                $"API anahtarı tanımlı olmadığı için yerel analiz motoru çalıştı ve {yerelOneriler.Count} öneri üretti."
            );
        }

        private async Task<List<SoruEslesmeOnerisi>> GeminiIleEslestirAsync(
            string apiKey,
            string modelAdi,
            string dersKodu,
            string dersAdi,
            IReadOnlyList<Soru> sorular,
            IReadOnlyList<OgrenmeCiktisi> ogrenmeCiktilari,
            CancellationToken cancellationToken)
            {
            var soruPayload = sorular.Select(s => new
            {
                soruId = s.Id,
                soruNo = s.SoruNo,
                puan = s.Puan,
                metin = string.IsNullOrWhiteSpace(s.Metin) ? $"Soru {s.SoruNo} ({s.SoruTipi})" : s.Metin
            });

            var ciktiPayload = ogrenmeCiktilari.Select(o => new
            {
                ogrenmeCiktisiId = o.Id,
                kod = o.Kod,
                aciklama = o.Aciklama
            });

            string prompt = $$"""
                Sen bir ölçme ve değerlendirme uzmanısın. Aşağıdaki dersin sınav sorularını, dersin öğrenme çıktılarıyla eşleştir.
                Sadece geçerli bir JSON dizisi döndür (başka açıklama veya markdown ekleme).
                Her eleman şu alanlara sahip olsun:
                {"soruId": 1, "ogrenmeCiktisiId": 2, "katkiAgirligi": 100, "gerekce": "Kısa Türkçe akademik gerekçe"}

                Ders: {{dersKodu}} - {{dersAdi}}
                Öğrenme Çıktıları: {{JsonSerializer.Serialize(ciktiPayload)}}
                Sorular: {{JsonSerializer.Serialize(soruPayload)}}
                """;

            var requestBody = new
            {
                contents = new[]
                {
                    new
                    {
                        parts = new[] { new { text = prompt } }
                    }
                },
                generationConfig = new
                {
                    temperature = 0.2,
                    responseMimeType = "application/json"
                }
            };

            string[] denenecekModeller = new[] { modelAdi, "gemini-3.5-flash", "gemini-3.5-flash-lite" }
                .Where(m => !string.IsNullOrWhiteSpace(m))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();

            string? rawText = null;
            string basariliModel = modelAdi;

            foreach (var aktifModel in denenecekModeller)
            {
                string url = $"https://generativelanguage.googleapis.com/v1beta/models/{aktifModel}:generateContent?key={Uri.EscapeDataString(apiKey)}";

                using var response = await _httpClient.PostAsJsonAsync(url, requestBody, cancellationToken);
                string yanitIcerigi = await response.Content.ReadAsStringAsync(cancellationToken);

                if (!response.IsSuccessStatusCode)
                {
                    throw new HttpRequestException($"Model '{aktifModel}' -> {(int)response.StatusCode} ({response.ReasonPhrase}): {yanitIcerigi}");
                }

                using var doc = JsonDocument.Parse(yanitIcerigi);
                rawText = doc.RootElement
                    .GetProperty("candidates")[0]
                    .GetProperty("content")
                    .GetProperty("parts")[0]
                    .GetProperty("text")
                    .GetString();

                if (!string.IsNullOrWhiteSpace(rawText))
                {
                    basariliModel = aktifModel;
                    break;
                }
            }

            if (string.IsNullOrWhiteSpace(rawText))
            {
                throw new HttpRequestException("Gemini API boş yanıt döndürdü.");
            }

            string temizJson = Regex.Replace(rawText.Trim(), @"^```(?:json)?\s*|\s*```$", "", RegexOptions.IgnoreCase);
            var gecerliCiktiIdleri = ogrenmeCiktilari.Select(o => o.Id).ToHashSet();
            var gecerliSoruSozlugu = sorular.ToDictionary(s => s.Id, s => s.SoruNo);

            var oneriler = new List<SoruEslesmeOnerisi>();
            using var itemsDoc = JsonDocument.Parse(temizJson);

            foreach (var item in itemsDoc.RootElement.EnumerateArray())
            {
                if (!item.TryGetProperty("soruId", out var sIdProp) || !item.TryGetProperty("ogrenmeCiktisiId", out var oIdProp))
                    continue;

                int soruId = sIdProp.GetInt32();
                int ciktiId = oIdProp.GetInt32();

                if (!gecerliSoruSozlugu.TryGetValue(soruId, out int soruNo) || !gecerliCiktiIdleri.Contains(ciktiId))
                    continue;

                decimal agirlik = item.TryGetProperty("katkiAgirligi", out var agProp) && agProp.TryGetDecimal(out var agVal) && agVal > 0
                    ? Math.Clamp(agVal, 1m, 100m)
                    : 100m;

                string gerekce = item.TryGetProperty("gerekce", out var gerProp) && gerProp.ValueKind == JsonValueKind.String
                    ? gerProp.GetString()!.Trim()
                    : "Yapay zekâ tarafından soru içeriği ve öğrenme çıktısı açıklaması uyumlu bulundu.";

                oneriler.Add(new SoruEslesmeOnerisi
                {
                    SoruId = soruId,
                    SoruNo = soruNo,
                    OgrenmeCiktisiId = ciktiId,
                    KatkiAgirligi = agirlik,
                    BirincilMi = true,
                    AiGerekce = gerekce,
                    ModelBilgisi = basariliModel
                });
            }

            return oneriler;
        }

        private static List<SoruEslesmeOnerisi> YerelAnalizIleEslestir(
            IReadOnlyList<Soru> sorular,
            IReadOnlyList<OgrenmeCiktisi> ogrenmeCiktilari,
            string modelBilgisi)
        {
            var oneriler = new List<SoruEslesmeOnerisi>();

            var durakKelimeler = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "ve", "veya", "ile", "için", "bir", "bu", "şu", "o", "de", "da", "ki", "mi", "mı", "mu", "mü",
                "olan", "olarak", "gibi", "kadar", "göre", "hangi", "hangisi", "hangisidir", "kaç", "kaçtır",
                "nedir", "nasıl", "neden", "aşağıdaki", "aşağıdakilerden", "yukarıdaki", "verilen", "istenen",
                "ilgili", "farklı", "çeşitli", "temel", "genel", "uygun", "doğru", "yanlış", "kullanarak",
                "açıklar", "yorumlar", "hesaplar", "belirler", "uygular", "analiz", "eder", "yapar", "bulur",
                "kavramını", "kavramlarını", "özelliklerini", "tanımlarını", "yöntemlerini", "kurallarını",
                "sürecine", "aktif", "benimser", "değer", "verir", "sahip", "olur", "arasındaki", "ilişkileri"
            };

            // Her ÖÇ için kök terim listesi çıkar
            var ciktiTerimleri = ogrenmeCiktilari.ToDictionary(
                oc => oc.Id,
                oc => KokTerimleriCikar(oc.Aciklama, durakKelimeler)
            );

            // IDF ağırlıkları: kaç ÖÇ'de geçtiğine göre ayırt edici terimleri öne çıkar
            int toplamCikti = ogrenmeCiktilari.Count;
            var belgeFrekansi = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (var terimSeti in ciktiTerimleri.Values)
            {
                foreach (var terim in terimSeti.Distinct())
                {
                    belgeFrekansi[terim] = belgeFrekansi.GetValueOrDefault(terim, 0) + 1;
                }
            }

            foreach (var soru in sorular)
            {
                string soruMetni = soru.Metin ?? $"Soru {soru.SoruNo}";
                var soruTerimleri = KokTerimleriCikar(soruMetni, durakKelimeler);

                OgrenmeCiktisi? enIyiCikti = null;
                double enYuksekSkor = 0.0;
                List<string> eslesenTerimler = new();

                foreach (var cikti in ogrenmeCiktilari)
                {
                    var hedefTerimler = ciktiTerimleri[cikti.Id];
                    if (hedefTerimler.Count == 0 || soruTerimleri.Count == 0)
                        continue;

                    var ortaklar = soruTerimleri
                        .Where(st => hedefTerimler.Any(ht => KokBenzerMi(st, ht)))
                        .Distinct()
                        .ToList();

                    if (ortaklar.Count == 0)
                        continue;

                    double skor = 0.0;
                    foreach (var terim in ortaklar)
                    {
                        int df = belgeFrekansi.GetValueOrDefault(terim, 1);
                        double idf = Math.Log((toplamCikti + 1.0) / (df + 0.5)) + 1.0;
                        skor += idf;
                    }

                    // Kısa ve odaklanmış ÖÇ açıklamalarını dengele
                    skor /= Math.Sqrt(hedefTerimler.Count);

                    if (skor > enYuksekSkor)
                    {
                        enYuksekSkor = skor;
                        enIyiCikti = cikti;
                        eslesenTerimler = ortaklar;
                    }
                }

                string gerekce;
                if (enIyiCikti != null && enYuksekSkor > 0.15)
                {
                    string terimOzeti = string.Join(", ", eslesenTerimler.Take(4));
                    gerekce = $"Soru metni ile '{enIyiCikti.Kod}' kazanımı arasında '{terimOzeti}' kavram köklerinde TF-IDF örtüşmesi bulundu (benzerlik skoru: {enYuksekSkor:0.00}).";
                }
                else
                {
                    enIyiCikti = ogrenmeCiktilari[(soru.SoruNo - 1) % ogrenmeCiktilari.Count];
                    gerekce = $"Soru ile kazanım açıklamaları arasında doğrudan ortak anahtar terim saptanmadığı için '{enIyiCikti.Kod}' başlangıç önerisi olarak atandı; eğitmen onayı önerilir.";
                }

                oneriler.Add(new SoruEslesmeOnerisi
                {
                    SoruId = soru.Id,
                    SoruNo = soru.SoruNo,
                    OgrenmeCiktisiId = enIyiCikti.Id,
                    KatkiAgirligi = 100m,
                    BirincilMi = true,
                    AiGerekce = gerekce,
                    ModelBilgisi = modelBilgisi
                });
            }

            return oneriler;
        }

        private static List<string> KokTerimleriCikar(string metin, HashSet<string> durakKelimeler)
        {
            var kelimeler = Regex.Matches(metin.ToLower(new System.Globalization.CultureInfo("tr-TR")), @"[a-zçğıöşü]{3,}")
                .Select(m => TurkceGovdele(m.Value))
                .Where(k => k.Length >= 3 && !durakKelimeler.Contains(k))
                .ToList();

            return kelimeler;
        }

        private static string TurkceGovdele(string kelime)
        {
            string[] ekler =
            {
                "larından", "lerinden", "larının", "lerinin", "larını", "lerini",
                "ları", "leri", "ının", "inin", "unun", "ünün", "ndan", "nden",
                "ması", "mesi", "mak", "mek", "lık", "lik", "luk", "lük",
                "sal", "sel", "sız", "siz", "suz", "süz", "dan", "den", "tan", "ten",
                "ını", "ini", "unu", "ünü", "yı", "yi", "yu", "yü", "ı", "i", "u", "ü"
            };

            foreach (var ek in ekler)
            {
                if (kelime.Length - ek.Length >= 4 && kelime.EndsWith(ek, StringComparison.Ordinal))
                {
                    return kelime[..^ek.Length];
                }
            }

            return kelime;
        }

        private static bool KokBenzerMi(string a, string b)
        {
            if (a == b) return true;
            if (a.Length >= 5 && b.Length >= 5)
            {
                return a.StartsWith(b[..5], StringComparison.Ordinal) || b.StartsWith(a[..5], StringComparison.Ordinal);
            }
            return false;
        }
    }
}