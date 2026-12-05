using SinavBasariAnalizSistemi.Models;
using System.Globalization;
using System.Net.Http.Json;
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

        Task<(List<IyilestirmeOnerisiSatiri> Oneriler, string KullanilanModel)> IyilestirmeOnerileriUretAsync(
            Ders ders,
            Sinav sinav,
            double sinifOrtalamasi,
            double standartSapma,
            double gecmeOrani,
            double katilimOrani,
            int eslesmeyenSoruSayisi,
            IReadOnlyList<CiktiOzetSatiri> ciktiOzetleri,
            IReadOnlyList<SoruAnalizSatiri> soruAnalizleri,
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
                        int cokluSoruSayisi = geminiSonuc.GroupBy(x => x.SoruId).Count(g => g.Count() > 1);
                        return (
                            geminiSonuc,
                            modelAdi.Trim(),
                            $"Yapay zekâ ({modelAdi.Trim()}) {sorular.Count} soru için eşleştirme önerisi üretti ({cokluSoruSayisi} soruda çoklu ÖÇ dağılımı önerildi)."
                        );
                    }
                }
                catch (Exception ex)
                {
                    var yedekOneriler = YerelAnalizIleEslestir(sorular, ogrenmeCiktilari, "yerel-yedek-v3");
                    return (
                        yedekOneriler,
                        "yerel-yedek-v3",
                        $"API çağrısında sorun oluştu ({ex.Message}); yerel analiz yedeği ile {yedekOneriler.Count} eşleştirme önerildi."
                    );
                }
            }

            var yerelOneriler = YerelAnalizIleEslestir(sorular, ogrenmeCiktilari, "yerel-kural-motoru-v3");
            int yerelCokluSayisi = yerelOneriler.GroupBy(x => x.SoruId).Count(g => g.Count() > 1);
            return (
                yerelOneriler,
                "yerel-kural-motoru-v3",
                $"Yerel analiz motoru ({sorular.Count} soru, {yerelCokluSayisi} soruda çoklu ÖÇ paylaşımı) çalıştı."
            );
        }

        public async Task<(List<IyilestirmeOnerisiSatiri> Oneriler, string KullanilanModel)> IyilestirmeOnerileriUretAsync(
            Ders ders,
            Sinav sinav,
            double sinifOrtalamasi,
            double standartSapma,
            double gecmeOrani,
            double katilimOrani,
            int eslesmeyenSoruSayisi,
            IReadOnlyList<CiktiOzetSatiri> ciktiOzetleri,
            IReadOnlyList<SoruAnalizSatiri> soruAnalizleri,
            CancellationToken cancellationToken = default)
        {
            string? apiKey = _configuration["YapayZeka:ApiKey"]
                ?? Environment.GetEnvironmentVariable("GEMINI_API_KEY");

            string modelAdi = _configuration["YapayZeka:Model"] ?? "gemini-2.5-flash";

            if (!string.IsNullOrWhiteSpace(apiKey))
            {
                try
                {
                    var (aiOneriler, basariliModel) = await GeminiIleIyilestirmeUretAsync(
                        apiKey.Trim(),
                        modelAdi.Trim(),
                        ders,
                        sinav,
                        sinifOrtalamasi,
                        standartSapma,
                        gecmeOrani,
                        katilimOrani,
                        eslesmeyenSoruSayisi,
                        ciktiOzetleri,
                        soruAnalizleri,
                        cancellationToken);

                    if (aiOneriler.Count > 0)
                    {
                        return (aiOneriler, $"Gemini AI ({basariliModel})");
                    }
                }
                catch
                {
                    // API hatasında yerel analitik motora düş
                }
            }

            var yerel = YerelIyilestirmeOnerileriUret(
                sinav,
                sinifOrtalamasi,
                standartSapma,
                gecmeOrani,
                katilimOrani,
                eslesmeyenSoruSayisi,
                ciktiOzetleri,
                soruAnalizleri);

            return (yerel, "SBA Analitik Kural Motoru v2.0");
        }

        private async Task<(List<IyilestirmeOnerisiSatiri> Oneriler, string BasariliModel)> GeminiIleIyilestirmeUretAsync(
            string apiKey,
            string modelAdi,
            Ders ders,
            Sinav sinav,
            double sinifOrtalamasi,
            double standartSapma,
            double gecmeOrani,
            double katilimOrani,
            int eslesmeyenSoruSayisi,
            IReadOnlyList<CiktiOzetSatiri> ciktiOzetleri,
            IReadOnlyList<SoruAnalizSatiri> soruAnalizleri,
            CancellationToken cancellationToken)
        {
            var ozetPayload = new
            {
                ders = $"{ders.DersKodu} - {ders.DersAdi}",
                sinav = $"{sinav.Baslik} ({sinav.Tur}, {sinav.Sekil})",
                istatistikler = new
                {
                    sinifOrtalamasi,
                    standartSapma,
                    gecmeOrani,
                    katilimOrani,
                    eslesmeyenSoruSayisi
                },
                ogrenmeCiktilari = ciktiOzetleri.Select(c => new
                {
                    kod = c.Cikti.Kod,
                    aciklama = c.Cikti.Aciklama,
                    soruSayisi = c.SoruSayisi,
                    basariOrani = c.BasariOrani,
                    esik = c.Cikti.BasariEsigi,
                    esigiGectiMi = c.EsigiGectiMi
                }),
                sorular = soruAnalizleri.Select(s => new
                {
                    soruNo = s.Soru.SoruNo,
                    tip = s.AcikUcluMu ? "AcikUclu" : "CoktanSecmeli",
                    metin = s.Soru.Metin,
                    puan = s.Soru.Puan,
                    basariOrani = s.BasariOrani,
                    maddeGucluk_p = s.MaddeGucluk,
                    ayirtEdicilik_r = s.AyirtEdicilik,
                    bagliOCler = s.OcEtiketleri.Select(e => $"{e.Kod} (%{e.KatkiAgirligi:0})")
                })
            };

            string prompt = $$"""
                Sen yükseköğretimde MÜDEK ve Bologna akreditasyonu konusunda uzman bir ölçme-değerlendirme danışmanısın.
                Aşağıdaki sınavın gerçek istatistiklerini, soru metinlerini ve öğrenme çıktısı (ÖÇ) sonuçlarını analiz ederek 3 ila 5 adet SOMUT, BAĞLAMA ÖZEL ve TEKRARSIZ sürekli iyileştirme (PUKÖ) önerisi üret.

                Kesin Kurallar:
                1. Aynı kalıp cümleleri tekrar etme; öneriler doğrudan bu dersin konusuna, soruların içeriğine ve gerçek sayısal verilere özel olsun.
                2. Sınav şekline dikkat et: Çoktan seçmeli test sınavları için "açık uçlu rubrik" önerisi VERME; açık uçlu sınavlar için de "şık/çeldirici" önerisi VERME.
                3. Sınıf ortalaması yüksek bile olsa (örneğin 70+); en düşük performans gösteren soruya, standart sapma yüksekse başarı farklarına veya ölçülmemiş ÖÇ'lere yönelik yapıcı iyileştirme/geliştirme önerisi sun.
                4. Sadece geçerli bir JSON dizisi döndür (markdown veya ek açıklama yazma).
                Her eleman şu alanlara sahip olsun:
                {"oncelik": "Kritik | Yüksek | Orta | Olumlu", "kategori": "Kısa kategori adı", "baslik": "Kısa net bulgu başlığı", "kanitOzeti": "Sınav verisinden sayısal kanıt", "aksiyonOnerisi": "Bu derse özel uygulanabilir somut akademik aksiyon"}

                Sınav Verisi: {{JsonSerializer.Serialize(ozetPayload)}}
                """;

            var requestBody = new
            {
                contents = new[]
                {
                    new { parts = new[] { new { text = prompt } } }
                },
                generationConfig = new
                {
                    temperature = 0.25,
                    responseMimeType = "application/json"
                }
            };

            string[] denenecekModeller = new[] { modelAdi, "gemini-2.5-flash", "gemini-2.5-flash-lite" }
                .Where(m => !string.IsNullOrWhiteSpace(m))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();

            string? rawText = null;
            string basariliModel = modelAdi;

            foreach (var aktifModel in denenecekModeller)
            {
                string url = $"https://generativelanguage.googleapis.com/v1beta/models/{aktifModel}:generateContent?key={Uri.EscapeDataString(apiKey)}";
                using var response = await _httpClient.PostAsJsonAsync(url, requestBody, cancellationToken);
                if (!response.IsSuccessStatusCode) continue;

                string yanitIcerigi = await response.Content.ReadAsStringAsync(cancellationToken);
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
                return (new List<IyilestirmeOnerisiSatiri>(), modelAdi);

            string temizJson = Regex.Replace(rawText.Trim(), @"^```(?:json)?\s*|\s*```$", "", RegexOptions.IgnoreCase);
            var sonuclar = new List<IyilestirmeOnerisiSatiri>();

            using var itemsDoc = JsonDocument.Parse(temizJson);
            foreach (var item in itemsDoc.RootElement.EnumerateArray())
            {
                string baslik = item.TryGetProperty("baslik", out var b) ? b.GetString() ?? "" : "";
                string aksiyon = item.TryGetProperty("aksiyonOnerisi", out var a) ? a.GetString() ?? "" : "";
                if (string.IsNullOrWhiteSpace(baslik) || string.IsNullOrWhiteSpace(aksiyon)) continue;

                string hamOncelik = item.TryGetProperty("oncelik", out var o) ? o.GetString() ?? "Orta" : "Orta";
                string oncelik = hamOncelik switch
                {
                    "Kritik" or "Yüksek" or "Orta" or "Olumlu" => hamOncelik,
                    _ => "Orta"
                };

                sonuclar.Add(new IyilestirmeOnerisiSatiri
                {
                    Oncelik = oncelik,
                    Kategori = item.TryGetProperty("kategori", out var k) ? k.GetString() ?? "Akademik Analiz" : "Akademik Analiz",
                    Baslik = baslik.Trim(),
                    KanitOzeti = item.TryGetProperty("kanitOzeti", out var kn) ? kn.GetString() ?? "" : "",
                    AksiyonOnerisi = aksiyon.Trim()
                });
            }

            return (sonuclar.Take(5).ToList(), basariliModel);
        }

        private static List<IyilestirmeOnerisiSatiri> YerelIyilestirmeOnerileriUret(
            Sinav sinav,
            double sinifOrtalamasi,
            double standartSapma,
            double gecmeOrani,
            double katilimOrani,
            int eslesmeyenSoruSayisi,
            IReadOnlyList<CiktiOzetSatiri> ciktiOzetleri,
            IReadOnlyList<SoruAnalizSatiri> soruAnalizleri)
        {
            var oneriler = new List<IyilestirmeOnerisiSatiri>();
            bool acikUcluMu = sinav.Sekil == SinavSekli.AcikUclu || soruAnalizleri.Any(s => s.AcikUcluMu);

            // 1. Eşik altında kalan ÖÇ'ler (En kritik ilk 3 tanesi)
            var dusukCiktilar = ciktiOzetleri
                .Where(c => c.SoruSayisi > 0 && !c.EsigiGectiMi)
                .OrderBy(c => c.BasariOrani)
                .Take(3)
                .ToList();

            foreach (var dc in dusukCiktilar)
            {
                double esik = dc.Cikti.BasariEsigi > 0 ? (double)dc.Cikti.BasariEsigi : 50.0;
                double fark = Math.Round(esik - dc.BasariOrani, 1);
                var enZayifSoru = soruAnalizleri
                    .Where(s => s.OcEtiketleri.Any(e => e.Kod == dc.Cikti.Kod))
                    .OrderBy(s => s.BasariOrani)
                    .FirstOrDefault();

                string soruVurgusu = enZayifSoru != null
                    ? $"Özellikle Soru {enZayifSoru.Soru.SoruNo} (%{enZayifSoru.BasariOrani:0.0}) bu kazanımdaki temel zorlanma noktasını göstermektedir."
                    : "";

                oneriler.Add(new IyilestirmeOnerisiSatiri
                {
                    Oncelik = fark >= 20.0 ? "Kritik" : "Yüksek",
                    Kategori = $"{dc.Cikti.Kod} Kazanım Eksikliği",
                    Baslik = $"{dc.Cikti.Kod} başarı eşiğinin %{fark:0.0} altında kaldı",
                    KanitOzeti = $"Başarı: %{dc.BasariOrani:0.0} / Hedef: %{esik:0.0}. {soruVurgusu}".Trim(),
                    AksiyonOnerisi = acikUcluMu
                        ? $"'{dc.Cikti.Aciklama}' becerisi için adım adım çözüm/yazım şablonları paylaşın ve ara değerlendirme ödevi verin."
                        : $"'{dc.Cikti.Aciklama}' konusunda kavramsal örnek çözümlerini artırın ve ara quizlerle kavram yanılgılarını giderin."
                });
            }

            // 2. Zayıf ayırt edicilik (r < 0.20)
            var zayifSorular = soruAnalizleri
                .Where(s => s.ToplamOgrenci >= 4 && s.AyirtEdicilik < 0.20)
                .OrderBy(s => s.AyirtEdicilik)
                .ToList();

            if (zayifSorular.Count > 0)
            {
                string soruListesi = string.Join(", ", zayifSorular.Take(5).Select(s => $"Soru {s.Soru.SoruNo} (r={s.AyirtEdicilik:0.00})"));
                oneriler.Add(new IyilestirmeOnerisiSatiri
                {
                    Oncelik = "Yüksek",
                    Kategori = "Madde Ayırt Ediciliği",
                    Baslik = $"{zayifSorular.Count} soruda ayırt edicilik düşük (r < 0.20)",
                    KanitOzeti = $"İlgili sorular: {soruListesi}.",
                    AksiyonOnerisi = acikUcluMu
                        ? "Üst ve alt grup puanlarını ayrıştırmak için açık uçlu puanlama anahtarındaki alt ölçüt ağırlıklarını netleştirin."
                        : "Bu maddelerdeki çeldirici seçenekleri ve soru kökü ifadelerini bir sonraki dönem soru havuzunda revize edin."
                });
            }

            // 3. Çok zor sorular (p < 0.25)
            var cokZorSorular = soruAnalizleri
                .Where(s => s.ToplamOgrenci > 0 && s.MaddeGucluk < 0.25)
                .OrderBy(s => s.MaddeGucluk)
                .ToList();

            if (cokZorSorular.Count > 0)
            {
                string zorOzeti = string.Join(", ", cokZorSorular.Take(5).Select(s => $"Soru {s.Soru.SoruNo} (%{s.BasariOrani:0.0})"));
                oneriler.Add(new IyilestirmeOnerisiSatiri
                {
                    Oncelik = "Orta",
                    Kategori = "Soru Güçlük Dengesi",
                    Baslik = $"{cokZorSorular.Count} soru sınıf geneli için çok zor düzeyde (p < 0.25)",
                    KanitOzeti = $"Düşük başarı gözlenen sorular: {zorOzeti}.",
                    AksiyonOnerisi = acikUcluMu
                        ? "Çok aşamalı açık uçlu sorularda ara işlem/argüman basamaklarına kısmi puan tanımlayarak ölçme hassasiyetini artırın."
                        : "Çok basamaklı işlem gerektiren bu soruların süresini ve ön koşul konu anlatımını gözden geçirin."
                });
            }

            // 4. Yüksek ortalamaya rağmen en düşük performanslı soru & standart sapma analizi
            if (dusukCiktilar.Count == 0 && soruAnalizleri.Count > 0)
            {
                var enDusukSoru = soruAnalizleri.OrderBy(s => s.BasariOrani).First();
                oneriler.Add(new IyilestirmeOnerisiSatiri
                {
                    Oncelik = standartSapma >= 18.0 ? "Orta" : "Olumlu",
                    Kategori = "Gelişim & Farklılaştırma",
                    Baslik = standartSapma >= 18.0
                        ? $"Sınıf ortalaması yüksek ({sinifOrtalamasi:0.0}) ancak puan dağılımı geniş (SS: {standartSapma:0.0})"
                        : $"Ölçülen tüm ÖÇ'ler başarılı; en gelişime açık alan Soru {enDusukSoru.Soru.SoruNo}",
                    KanitOzeti = $"Sınıf ortalaması: {sinifOrtalamasi:0.00}, Geçme oranı: %{gecmeOrani:0.0}, En düşük soru başarısı: Soru {enDusukSoru.Soru.SoruNo} (%{enDusukSoru.BasariOrani:0.0}).",
                    AksiyonOnerisi = standartSapma >= 18.0
                        ? $"Alt dilimdeki öğrencileri desteklemek için Soru {enDusukSoru.Soru.SoruNo} kapsamındaki becerilere yönelik ek alıştırma materyali sunun."
                        : $"Soru {enDusukSoru.Soru.SoruNo} kapsamındaki kazanımı pekiştirerek sınıf genelindeki başarı homojenliğini daha da artırabilirsiniz."
                });
            }

            // 5. Ölçülmeyen ÖÇ uyarısı
            var olculmeyenCiktilar = ciktiOzetleri.Where(c => c.SoruSayisi == 0).ToList();
            if (olculmeyenCiktilar.Count > 0 || eslesmeyenSoruSayisi > 0)
            {
                string kodlar = string.Join(", ", olculmeyenCiktilar.Select(c => c.Cikti.Kod));
                oneriler.Add(new IyilestirmeOnerisiSatiri
                {
                    Oncelik = "Orta",
                    Kategori = "Ölçme Kapsam Geçerliliği",
                    Baslik = $"{olculmeyenCiktilar.Count} öğrenme çıktısı bu sınavda ölçülmedi",
                    KanitOzeti = $"Ölçülmeyen çıktılar: {(string.IsNullOrEmpty(kodlar) ? "-" : kodlar)} (Katılım: %{katilimOrani:0.0}).",
                    AksiyonOnerisi = "Dönem sonu MÜDEK/Bologna değerlendirmesinin tam kapsama ulaşması için bu çıktıları diğer sınav, ödev veya proje bileşenlerinde ölçün."
                });
            }

            return oneriler;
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
                metin = string.IsNullOrWhiteSpace(s.Metin) ? $"Soru {s.SoruNo} ({s.SoruTipi})" : s.Metin,
                secenekler = s.SeceneklerJson
            });

            var ciktiPayload = ogrenmeCiktilari.Select(o => new
            {
                ogrenmeCiktisiId = o.Id,
                kod = o.Kod,
                aciklama = o.Aciklama
            });

            string prompt = $$"""
                Sen bir ölçme ve değerlendirme uzmanısın. Aşağıdaki dersin sınav sorularını (hem Türkçe hem İngilizce içerikleri dikkate alarak), dersin öğrenme çıktılarıyla eşleştir.
                Kurallar:
                1. Soru numarası sırasına göre (1-2-3-4 diye) ezbere dağıtım YAPMA; yalnızca soru metni ve seçeneklerde ölçülen beceriye bak.
                2. Bir soru tek bir öğrenme çıktısını ölçüyorsa tek kayıt döndür (birincilMi: true, katkiAgirligi: 100).
                3. Bir soru birden fazla kavramı veya birleştirilmiş alt soruları içeriyorsa 2 veya en fazla 3 öğrenme çıktısı döndür (en yüksek paya sahip olan birincilMi: true, diğerleri birincilMi: false).
                4. Aynı soruya ait kayıtların katkiAgirligi toplamı mutlaka tam 100 olsun (örneğin 60 ve 40 veya 50, 30 ve 20).
                5. Sadece geçerli bir JSON dizisi döndür (başka açıklama veya markdown ekleme).
                Her eleman şu alanlara sahip olsun:
                {"soruId": 1, "ogrenmeCiktisiId": 2, "birincilMi": true, "katkiAgirligi": 60, "gerekce": "Kısa Türkçe akademik gerekçe"}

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
                    temperature = 0.0,
                    responseMimeType = "application/json"
                }
            };

            string[] denenecekModeller = new[] { modelAdi, "gemini-2.5-flash", "gemini-2.5-flash-lite" }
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

            var hamOneriler = new List<SoruEslesmeOnerisi>();
            using var itemsDoc = JsonDocument.Parse(temizJson);

            foreach (var item in itemsDoc.RootElement.EnumerateArray())
            {
                if (!item.TryGetProperty("soruId", out var sIdProp) || !item.TryGetProperty("ogrenmeCiktisiId", out var oIdProp))
                    continue;

                int soruId = sIdProp.GetInt32();
                int ciktiId = oIdProp.GetInt32();

                if (!gecerliSoruSozlugu.TryGetValue(soruId, out int soruNo) || !gecerliCiktiIdleri.Contains(ciktiId))
                    continue;

                bool birincilMi = !item.TryGetProperty("birincilMi", out var bProp) || bProp.ValueKind != JsonValueKind.False;
                decimal agirlik = item.TryGetProperty("katkiAgirligi", out var agProp) && agProp.TryGetDecimal(out var agVal) && agVal > 0
                    ? Math.Clamp(agVal, 1m, 100m)
                    : 100m;

                string gerekce = item.TryGetProperty("gerekce", out var gerProp) && gerProp.ValueKind == JsonValueKind.String
                    ? gerProp.GetString()!.Trim()
                    : "Yapay zekâ tarafından soru içeriği ve öğrenme çıktısı açıklaması uyumlu bulundu.";

                hamOneriler.Add(new SoruEslesmeOnerisi
                {
                    SoruId = soruId,
                    SoruNo = soruNo,
                    OgrenmeCiktisiId = ciktiId,
                    KatkiAgirligi = agirlik,
                    BirincilMi = birincilMi,
                    AiGerekce = gerekce,
                    ModelBilgisi = basariliModel
                });
            }

            var normalizeOneriler = new List<SoruEslesmeOnerisi>();
            foreach (var grup in hamOneriler.GroupBy(x => x.SoruId))
            {
                var tekiller = grup
                    .GroupBy(x => x.OgrenmeCiktisiId)
                    .Select(g => g.OrderByDescending(x => x.BirincilMi).ThenByDescending(x => x.KatkiAgirligi).First())
                    .OrderByDescending(x => x.BirincilMi)
                    .ThenByDescending(x => x.KatkiAgirligi)
                    .Take(3)
                    .ToList();

                if (tekiller.Count == 1)
                {
                    tekiller[0].BirincilMi = true;
                    tekiller[0].KatkiAgirligi = 100m;
                    normalizeOneriler.Add(tekiller[0]);
                }
                else if (tekiller.Count >= 2)
                {
                    decimal hamToplam = tekiller.Sum(x => x.KatkiAgirligi);
                    decimal kalan = 100m;

                    for (int idx = 0; idx < tekiller.Count; idx++)
                    {
                        tekiller[idx].BirincilMi = (idx == 0);
                        if (idx == tekiller.Count - 1)
                        {
                            tekiller[idx].KatkiAgirligi = Math.Max(10m, kalan);
                        }
                        else
                        {
                            decimal pay = hamToplam > 0
                                ? Math.Clamp(Math.Round((tekiller[idx].KatkiAgirligi / hamToplam) * 100m, 0), 15m, 80m)
                                : Math.Round(100m / tekiller.Count, 0);
                            tekiller[idx].KatkiAgirligi = pay;
                            kalan -= pay;
                        }
                    }

                    decimal fark = 100m - tekiller.Sum(x => x.KatkiAgirligi);
                    tekiller[0].KatkiAgirligi += fark;

                    normalizeOneriler.AddRange(tekiller);
                }
            }

            return normalizeOneriler;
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
                "sürecine", "aktif", "benimser", "değer", "verir", "sahip", "olur", "arasındaki", "ilişkileri",
                "the", "and", "for", "with", "using", "from", "into", "about", "your", "their", "which", "what",
                "following", "sentence", "complete", "choose", "correct", "answer", "below", "above"
            };

            var ciktiTerimleri = ogrenmeCiktilari.ToDictionary(
                oc => oc.Id,
                oc => KokTerimleriCikar(oc.Aciklama, durakKelimeler)
            );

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
                string soruMetni = $"{soru.Metin} {soru.SeceneklerJson}";
                var soruTerimleri = KokTerimleriCikar(soruMetni, durakKelimeler);

                var adaySkorlar = new List<(OgrenmeCiktisi Cikti, double Skor, List<string> Ortaklar)>();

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

                    skor /= Math.Sqrt(hedefTerimler.Count);
                    adaySkorlar.Add((cikti, skor, ortaklar));
                }

                var siraliAdaylar = adaySkorlar.OrderByDescending(x => x.Skor).ToList();

                if (siraliAdaylar.Count > 0 && siraliAdaylar[0].Skor > 0.12)
                {
                    var birinci = siraliAdaylar[0];
                    var secilenAdaylar = siraliAdaylar
                        .Take(3)
                        .Where((a, idx) => idx == 0 || a.Skor >= birinci.Skor * 0.45)
                        .ToList();

                    if (secilenAdaylar.Count == 1)
                    {
                        oneriler.Add(new SoruEslesmeOnerisi
                        {
                            SoruId = soru.Id,
                            SoruNo = soru.SoruNo,
                            OgrenmeCiktisiId = birinci.Cikti.Id,
                            KatkiAgirligi = 100m,
                            BirincilMi = true,
                            AiGerekce = $"Soru metni ile '{birinci.Cikti.Kod}' kazanımı arasında '{string.Join(", ", birinci.Ortaklar.Take(4))}' kavram köklerinde örtüşme bulundu.",
                            ModelBilgisi = modelBilgisi
                        });
                    }
                    else
                    {
                        double toplamSkor = secilenAdaylar.Sum(x => x.Skor);
                        decimal kalan = 100m;

                        for (int idx = 0; idx < secilenAdaylar.Count; idx++)
                        {
                            var aday = secilenAdaylar[idx];
                            decimal pay = idx == secilenAdaylar.Count - 1
                                ? kalan
                                : Math.Clamp(Math.Round((decimal)(aday.Skor / toplamSkor) * 100m, 0), 20m, 75m);
                            kalan -= pay;

                            oneriler.Add(new SoruEslesmeOnerisi
                            {
                                SoruId = soru.Id,
                                SoruNo = soru.SoruNo,
                                OgrenmeCiktisiId = aday.Cikti.Id,
                                KatkiAgirligi = pay,
                                BirincilMi = idx == 0,
                                AiGerekce = $"{(idx == 0 ? "Birincil" : "İkincil/Üçüncül")} (%{pay}): '{aday.Cikti.Kod}' kazanımı ile '{string.Join(", ", aday.Ortaklar.Take(3))}' kavramlarında örtüşme.",
                                ModelBilgisi = modelBilgisi
                            });
                        }
                    }
                }
                else
                {
                    var varsayilanCikti = ogrenmeCiktilari[0];
                    oneriler.Add(new SoruEslesmeOnerisi
                    {
                        SoruId = soru.Id,
                        SoruNo = soru.SoruNo,
                        OgrenmeCiktisiId = varsayilanCikti.Id,
                        KatkiAgirligi = 100m,
                        BirincilMi = true,
                        AiGerekce = $"Soru metni ile ÖÇ açıklamaları arasında doğrudan ortak kelime kökü bulunamadı; '{varsayilanCikti.Kod}' başlangıç önerisi olarak atandı.",
                        ModelBilgisi = modelBilgisi
                    });
                }
            }

            return oneriler;
        }

        private static List<string> KokTerimleriCikar(string metin, HashSet<string> durakKelimeler)
        {
            var kelimeler = Regex.Matches(metin.ToLower(new CultureInfo("tr-TR")), @"[a-zçğıöşü]{3,}")
                .Select(m => KelimeGovdele(m.Value))
                .Where(k => k.Length >= 3 && !durakKelimeler.Contains(k))
                .ToList();

            return kelimeler;
        }

        private static string KelimeGovdele(string kelime)
        {
            string[] ekler =
            {
                "larından", "lerinden", "larının", "lerinin", "larını", "lerini",
                "ları", "leri", "ının", "inin", "unun", "ünün", "ndan", "nden",
                "ması", "mesi", "mak", "mek", "lık", "lik", "luk", "lük",
                "sal", "sel", "sız", "siz", "suz", "süz", "dan", "den", "tan", "ten",
                "ını", "ini", "unu", "ünü", "yı", "yi", "yu", "yü", "ı", "i", "u", "ü",
                "ings", "ing", "tion", "sion", "ment", "ness", "able", "ible", "ical", "ally", "ed", "es", "ly", "s"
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
            if (a.Length >= 4 && b.Length >= 4)
            {
                return a.StartsWith(b[..4], StringComparison.Ordinal) || b.StartsWith(a[..4], StringComparison.Ordinal);
            }
            return false;
        }
    }
}