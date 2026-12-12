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
            IReadOnlyDictionary<int, IReadOnlyList<SoruGorseli>>? soruGorselleri = null,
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
            _httpClient = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
            _configuration = configuration ?? throw new ArgumentNullException(nameof(configuration));
        }

        public async Task<(List<SoruEslesmeOnerisi> Oneriler, string KullanilanModel, string DurumMesaji)> EslesmeOnerAsync(
            string dersKodu,
            string dersAdi,
            IReadOnlyList<Soru> sorular,
            IReadOnlyList<OgrenmeCiktisi> ogrenmeCiktilari,
            IReadOnlyDictionary<int, IReadOnlyList<SoruGorseli>>? soruGorselleri = null,
            CancellationToken cancellationToken = default)
        {
            if (sorular.Count == 0 || ogrenmeCiktilari.Count == 0)
            {
                return (new List<SoruEslesmeOnerisi>(), "none", "Eşleştirme için soru veya aktif öğrenme çıktısı bulunamadı.");
            }

            string? apiKey = _configuration["YapayZeka:ApiKey"]
                ?? _configuration["Gemini:ApiKey"]
                ?? Environment.GetEnvironmentVariable("GEMINI_API_KEY");

            string modelAdi = _configuration["YapayZeka:Model"]
                ?? _configuration["Gemini:Model"]
                ?? "gemini-2.5-flash";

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
                        soruGorselleri,
                        cancellationToken);

                    if (geminiSonuc.Count > 0)
                    {
                        int cokluSoruSayisi = geminiSonuc.GroupBy(x => x.SoruId).Count(g => g.Count() > 1);
                        int gorselliSoruSayisi = soruGorselleri?.Count(kv => kv.Value.Count > 0) ?? 0;
                        string gorselNotu = gorselliSoruSayisi > 0 ? $", {gorselliSoruSayisi} görselli soru analiz edildi" : "";
                        return (
                            geminiSonuc,
                            modelAdi.Trim(),
                            $"Yapay zekâ ({modelAdi.Trim()}) {sorular.Count} soru için eşleştirme önerisi üretti ({cokluSoruSayisi} soruda çoklu ÖÇ dağılımı önerildi{gorselNotu})."
                        );
                    }
                }
                catch (Exception ex)
                {
                    var yedekOneriler = YerelAnalizIleEslestir(sorular, ogrenmeCiktilari, "yerel-yedek-v4");
                    int yedekCoklu = yedekOneriler.GroupBy(x => x.SoruId).Count(g => g.Count() > 1);
                    return (
                        yedekOneriler,
                        "yerel-yedek-v4",
                        $"API çağrısında sorun oluştu ({ex.Message}); yerel analiz yedeği ile {sorular.Count} soru ({yedekCoklu} çoklu ÖÇ) eşleştirildi."
                    );
                }
            }

            var yerelOneriler = YerelAnalizIleEslestir(sorular, ogrenmeCiktilari, "yerel-kural-motoru-v4");
            int yerelCokluSayisi = yerelOneriler.GroupBy(x => x.SoruId).Count(g => g.Count() > 1);
            return (
                yerelOneriler,
                "yerel-kural-motoru-v4",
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
                ?? _configuration["Gemini:ApiKey"]
                ?? Environment.GetEnvironmentVariable("GEMINI_API_KEY");

            string modelAdi = _configuration["YapayZeka:Model"]
                ?? _configuration["Gemini:Model"]
                ?? "gemini-2.5-flash";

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

            return (yerel, "SBA Analitik Kural Motoru v2.1");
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
            var tr = new CultureInfo("tr-TR");
            bool acikUcluAgirlikli = sinav.Sekil == SinavSekli.AcikUclu ||
                (soruAnalizleri.Count > 0 && soruAnalizleri.All(s => s.AcikUcluMu));

            if (katilimOrani < 80.0)
            {
                oneriler.Add(new IyilestirmeOnerisiSatiri
                {
                    Oncelik = katilimOrani < 60.0 ? "Kritik" : "Yüksek",
                    Kategori = "Katılım ve Devam",
                    Baslik = $"Sınava katılım oranı %{katilimOrani.ToString("0.0", tr)} seviyesinde kaldı",
                    KanitOzeti = $"Katılım %{katilimOrani.ToString("0.0", tr)}, sınıf ortalaması {sinifOrtalamasi.ToString("0.00", tr)}.",
                    AksiyonOnerisi = $"{sinav.Baslik} sonrasında sınava girmeyen öğrencilerin mazeret durumlarını netleştirip telafi/danışmanlık planı oluşturun."
                });
            }

            var dusukCiktilar = ciktiOzetleri
                .Where(c => c.SoruSayisi > 0 && !c.EsigiGectiMi)
                .OrderBy(c => c.BasariOrani)
                .ToList();

            if (dusukCiktilar.Count > 0)
            {
                var enZayif = dusukCiktilar.First();
                oneriler.Add(new IyilestirmeOnerisiSatiri
                {
                    Oncelik = enZayif.BasariOrani < 35.0 ? "Kritik" : "Yüksek",
                    Kategori = "Öğrenme Çıktısı (ÖÇ)",
                    Baslik = $"{enZayif.Cikti.Kod} öğrenme çıktısı %{enZayif.Cikti.BasariEsigi.ToString("0", tr)} eşiğinin altında",
                    KanitOzeti = $"{enZayif.Cikti.Kod} başarı oranı %{enZayif.BasariOrani.ToString("0.0", tr)} ({enZayif.SoruSayisi} soru).",
                    AksiyonOnerisi = $"{enZayif.Cikti.Kod} ({enZayif.Cikti.Aciklama}) kapsamındaki temel kavramları ders saatinde örnek uygulamalarla pekiştirin."
                });
            }

            var enDusukSoru = soruAnalizleri
                .OrderBy(s => s.BasariOrani)
                .ThenBy(s => s.AyirtEdicilik)
                .FirstOrDefault();

            if (enDusukSoru != null)
            {
                string soruEtiketi = $"Soru {enDusukSoru.Soru.SoruNo} (%{enDusukSoru.BasariOrani.ToString("0.0", tr)} başarı)";
                string aksiyon = acikUcluAgirlikli
                    ? $"Soru {enDusukSoru.Soru.SoruNo} için puanlama kriterlerini ve kısmi puan adımlarını öğrencilerle birlikte gözden geçirin."
                    : enDusukSoru.AyirtEdicilik < 0.20
                        ? $"Soru {enDusukSoru.Soru.SoruNo} maddesinde ifade netliğini ve çeldirici dağılımını (r={enDusukSoru.AyirtEdicilik.ToString("0.00", tr)}) inceleyin."
                        : $"Soru {enDusukSoru.Soru.SoruNo} ile ilişkili konuya yönelik ek soru çözümü düzenleyin.";

                oneriler.Add(new IyilestirmeOnerisiSatiri
                {
                    Oncelik = enDusukSoru.BasariOrani < 35.0 ? "Yüksek" : "Orta",
                    Kategori = "Soru / Madde Analizi",
                    Baslik = $"En düşük performans {soruEtiketi} sorusunda görüldü",
                    KanitOzeti = $"p={enDusukSoru.MaddeGucluk.ToString("0.00", tr)}, r={enDusukSoru.AyirtEdicilik.ToString("0.00", tr)}.",
                    AksiyonOnerisi = aksiyon
                });
            }

            if (standartSapma >= 20.0)
            {
                oneriler.Add(new IyilestirmeOnerisiSatiri
                {
                    Oncelik = "Orta",
                    Kategori = "Sınıf İçi Dağılım",
                    Baslik = $"Öğrenci puanları geniş bir aralığa yayıldı (Std. Sapma: {standartSapma.ToString("0.00", tr)})",
                    KanitOzeti = $"Ortalama {sinifOrtalamasi.ToString("0.00", tr)}, standart sapma {standartSapma.ToString("0.00", tr)}, geçme oranı %{gecmeOrani.ToString("0.0", tr)}.",
                    AksiyonOnerisi = "Temel ve ileri düzey sorular arasındaki geçişi kademelendirerek farklı hazırbulunuşluktaki öğrencileri destekleyin."
                });
            }

            if (eslesmeyenSoruSayisi > 0)
            {
                oneriler.Add(new IyilestirmeOnerisiSatiri
                {
                    Oncelik = "Orta",
                    Kategori = "Matris Tamlığı",
                    Baslik = $"{eslesmeyenSoruSayisi} soru henüz ÖÇ ile eşleştirilmedi",
                    KanitOzeti = $"Eşleşmeyen soru adedi: {eslesmeyenSoruSayisi}.",
                    AksiyonOnerisi = "5. adımdan kalan soruları ilgili öğrenme çıktılarına bağlayarak ÖÇ raporunu tam kapsamlı hale getirin."
                });
            }

            if (oneriler.Count == 0)
            {
                oneriler.Add(new IyilestirmeOnerisiSatiri
                {
                    Oncelik = "Olumlu",
                    Kategori = "Genel Başarı",
                    Baslik = $"Sınav performansı dengeli (Ortalama: {sinifOrtalamasi.ToString("0.00", tr)})",
                    KanitOzeti = $"Geçme oranı %{gecmeOrani.ToString("0.0", tr)}, katılım %{katilimOrani.ToString("0.0", tr)}.",
                    AksiyonOnerisi = "Mevcut soru dengesini koruyarak bir sonraki değerlendirmede en düşük başarı oranına sahip konuyu takip edin."
                });
            }

            return oneriler.Take(5).ToList();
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
                1. Aynı kalıp cümleleri tekrar etme; öneriler doğrudan bu dersin konusuna, soruların içeriğine ve gerçek sayısal verilere özel olsun. Her öneride sorunun bağlı olduğu ÖÇ kodunu doğru yaz.
                2. Sınav şekline dikkat et: Çoktan seçmeli test sınavları için "açık uçlu rubrik" önerisi VERME; açık uçlu sınavlar için de "şık/çeldirici" önerisi VERME.
                3. Sınıf ortalaması yüksek bile olsa; en düşük performans gösteren soruya, standart sapma yüksekse başarı farklarına veya ölçülmemiş ÖÇ'lere yönelik yapıcı iyileştirme önerisi sun.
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
                rawText = GeminiYanitindanMetinCikar(yanitIcerigi);

                if (!string.IsNullOrWhiteSpace(rawText))
                {
                    basariliModel = aktifModel;
                    break;
                }
            }

            if (string.IsNullOrWhiteSpace(rawText))
                return (new List<IyilestirmeOnerisiSatiri>(), modelAdi);

            string temizJson = JsonDizesiTemizle(rawText);
            var sonuclar = new List<IyilestirmeOnerisiSatiri>();

            using var itemsDoc = JsonDocument.Parse(temizJson);
            if (itemsDoc.RootElement.ValueKind != JsonValueKind.Array)
                return (sonuclar, basariliModel);

            foreach (var item in itemsDoc.RootElement.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object) continue;

                string baslik = item.TryGetProperty("baslik", out var b) && b.ValueKind == JsonValueKind.String ? b.GetString() ?? "" : "";
                string aksiyon = item.TryGetProperty("aksiyonOnerisi", out var a) && a.ValueKind == JsonValueKind.String ? a.GetString() ?? "" : "";
                if (string.IsNullOrWhiteSpace(baslik) || string.IsNullOrWhiteSpace(aksiyon)) continue;

                string hamOncelik = item.TryGetProperty("oncelik", out var o) && o.ValueKind == JsonValueKind.String ? o.GetString() ?? "Orta" : "Orta";
                string oncelik = hamOncelik switch
                {
                    "Kritik" or "Yüksek" or "Orta" or "Olumlu" => hamOncelik,
                    _ => "Orta"
                };

                sonuclar.Add(new IyilestirmeOnerisiSatiri
                {
                    Oncelik = oncelik,
                    Kategori = item.TryGetProperty("kategori", out var k) && k.ValueKind == JsonValueKind.String ? k.GetString() ?? "Akademik Analiz" : "Akademik Analiz",
                    Baslik = baslik.Trim(),
                    KanitOzeti = item.TryGetProperty("kanitOzeti", out var kn) && kn.ValueKind == JsonValueKind.String ? kn.GetString() ?? "" : "",
                    AksiyonOnerisi = aksiyon.Trim()
                });
            }

            return (sonuclar.Take(5).ToList(), basariliModel);
        }

        private async Task<List<SoruEslesmeOnerisi>> GeminiIleEslestirAsync(
            string apiKey,
            string modelAdi,
            string dersKodu,
            string dersAdi,
            IReadOnlyList<Soru> sorular,
            IReadOnlyList<OgrenmeCiktisi> ogrenmeCiktilari,
            IReadOnlyDictionary<int, IReadOnlyList<SoruGorseli>>? soruGorselleri,
            CancellationToken cancellationToken)
        {
            var soruPayload = sorular.Select(s =>
            {
                int gorselAdedi = soruGorselleri != null && soruGorselleri.TryGetValue(s.SoruNo, out var gl) ? gl.Count : 0;
                return new
                {
                    soruId = s.Id,
                    soruNo = s.SoruNo,
                    puan = s.Puan,
                    metin = string.IsNullOrWhiteSpace(s.Metin) ? $"Soru {s.SoruNo} ({s.SoruTipi})" : s.Metin,
                    secenekler = s.SeceneklerJson,
                    ekliGorselSayisi = gorselAdedi
                };
            });

            var ciktiPayload = ogrenmeCiktilari.Select(o => new
            {
                ogrenmeCiktisiId = o.Id,
                kod = o.Kod,
                aciklama = o.Aciklama
            });

            string prompt = $$"""
                Sen bir ölçme ve değerlendirme uzmanısın. Aşağıdaki dersin sınav sorularını (Türkçe/İngilizce metinler, [Tablo] verileri ve ekli şekil/grafik görsellerini dikkate alarak), dersin öğrenme çıktılarıyla eşleştir.

                Kurallar:
                1. Soru numarası sırasına göre ezbere dağıtım YAPMA; yalnızca soruda ölçülen beceriye ve kavrama bak.
                2. Bir soru tek bir öğrenme çıktısını net ölçüyorsa tek kayıt döndür (birincilMi: true, katkiAgirligi: 100).
                3. Bir soru birden fazla kavramı, adımı, grafik okuma + işlem/yorum becerisini veya birleşik alt soruları ölçüyorsa çekinmeden 2 veya en fazla 3 öğrenme çıktısı döndür (en baskın olan birincilMi: true, diğerleri birincilMi: false).
                4. Aynı soruya ait kayıtların katkiAgirligi toplamı tam 100 olsun (örneğin 70 ve 30, 60 ve 40 veya 50, 30 ve 20).
                5. Sadece geçerli bir JSON dizisi döndür (başka açıklama veya markdown ekleme).
                Her eleman şu alanlara sahip olsun:
                {"soruId": 1, "ogrenmeCiktisiId": 2, "birincilMi": true, "katkiAgirligi": 70, "gerekce": "Kısa Türkçe akademik gerekçe"}

                Ders: {{dersKodu}} - {{dersAdi}}
                Öğrenme Çıktıları: {{JsonSerializer.Serialize(ciktiPayload)}}
                Sorular: {{JsonSerializer.Serialize(soruPayload)}}
                """;

            var parts = new List<object> { new { text = prompt } };

            if (soruGorselleri != null && soruGorselleri.Count > 0)
            {
                int eklenenGorsel = 0;
                foreach (var soru in sorular.OrderBy(s => s.SoruNo))
                {
                    if (!soruGorselleri.TryGetValue(soru.SoruNo, out var gorseller) || gorseller.Count == 0)
                        continue;

                    foreach (var gorsel in gorseller.Take(2))
                    {
                        if (eklenenGorsel >= 12 || gorsel.Bytes.Length == 0)
                            break;

                        parts.Add(new { text = $"[Soru {soru.SoruNo} Şekil/Grafik Görseli]" });
                        parts.Add(new
                        {
                            inlineData = new
                            {
                                mimeType = string.IsNullOrWhiteSpace(gorsel.MimeType) ? "image/png" : gorsel.MimeType,
                                data = Convert.ToBase64String(gorsel.Bytes)
                            }
                        });
                        eklenenGorsel++;
                    }
                }
            }

            var requestBody = new
            {
                contents = new[]
                {
                    new { parts = parts.ToArray() }
                },
                generationConfig = new
                {
                    temperature = 0.2,
                    responseMimeType = "application/json"
                }
            };

            string[] denenecekModeller = new[] { modelAdi, "gemini-2.5-flash", "gemini-2.5-flash-lite" }
                .Where(m => !string.IsNullOrWhiteSpace(m))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();

            string? rawText = null;
            string basariliModel = modelAdi;
            string? sonHata = null;

            foreach (var aktifModel in denenecekModeller)
            {
                string url = $"https://generativelanguage.googleapis.com/v1beta/models/{aktifModel}:generateContent?key={Uri.EscapeDataString(apiKey)}";

                using var response = await _httpClient.PostAsJsonAsync(url, requestBody, cancellationToken);
                string yanitIcerigi = await response.Content.ReadAsStringAsync(cancellationToken);

                if (!response.IsSuccessStatusCode)
                {
                    sonHata = $"Model '{aktifModel}' -> {(int)response.StatusCode} ({response.ReasonPhrase})";
                    continue;
                }

                rawText = GeminiYanitindanMetinCikar(yanitIcerigi);
                if (!string.IsNullOrWhiteSpace(rawText))
                {
                    basariliModel = aktifModel;
                    break;
                }
            }

            if (string.IsNullOrWhiteSpace(rawText))
            {
                throw new HttpRequestException(sonHata ?? "Gemini API boş yanıt döndürdü.");
            }

            string temizJson = JsonDizesiTemizle(rawText);
            var gecerliCiktiIdleri = ogrenmeCiktilari.Select(o => o.Id).ToHashSet();
            var gecerliSoruSozlugu = sorular.ToDictionary(s => s.Id, s => s.SoruNo);

            var hamOneriler = new List<SoruEslesmeOnerisi>();
            using var itemsDoc = JsonDocument.Parse(temizJson);
            if (itemsDoc.RootElement.ValueKind != JsonValueKind.Array)
                return hamOneriler;

            foreach (var item in itemsDoc.RootElement.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object) continue;
                if (!TryReadInt(item, "soruId", out int soruId) || !TryReadInt(item, "ogrenmeCiktisiId", out int ciktiId))
                    continue;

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

        private static string? GeminiYanitindanMetinCikar(string yanitIcerigi)
        {
            using var doc = JsonDocument.Parse(yanitIcerigi);
            if (!doc.RootElement.TryGetProperty("candidates", out var candidates) ||
                candidates.ValueKind != JsonValueKind.Array ||
                candidates.GetArrayLength() == 0)
            {
                return null;
            }

            var first = candidates[0];
            if (!first.TryGetProperty("content", out var content) ||
                !content.TryGetProperty("parts", out var parts) ||
                parts.ValueKind != JsonValueKind.Array ||
                parts.GetArrayLength() == 0)
            {
                return null;
            }

            return parts[0].TryGetProperty("text", out var textProp) && textProp.ValueKind == JsonValueKind.String
                ? textProp.GetString()
                : null;
        }

        private static string JsonDizesiTemizle(string rawText)
        {
            string temiz = Regex.Replace(rawText.Trim(), @"^```(?:json)?\s*|\s*```$", "", RegexOptions.IgnoreCase).Trim();
            int baslangic = temiz.IndexOf('[');
            int bitis = temiz.LastIndexOf(']');
            if (baslangic >= 0 && bitis > baslangic)
            {
                return temiz[baslangic..(bitis + 1)];
            }
            return temiz;
        }

        private static bool TryReadInt(JsonElement obj, string propName, out int value)
        {
            value = 0;
            if (!obj.TryGetProperty(propName, out var prop))
                return false;

            if (prop.ValueKind == JsonValueKind.Number && prop.TryGetInt32(out value))
                return true;

            if (prop.ValueKind == JsonValueKind.String && int.TryParse(prop.GetString(), out value))
                return true;

            return false;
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

                if (siraliAdaylar.Count > 0 && siraliAdaylar[0].Skor > 0.10)
                {
                    var birinci = siraliAdaylar[0];
                    var secilenAdaylar = siraliAdaylar
                        .Take(3)
                        .Where((a, idx) => idx == 0 || a.Skor >= birinci.Skor * 0.35)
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
                                ? Math.Max(10m, kalan)
                                : Math.Clamp(Math.Round((decimal)(aday.Skor / toplamSkor) * 100m, 0), 15m, 80m);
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

                        decimal fark = 100m - oneriler.TakeLast(secilenAdaylar.Count).Sum(x => x.KatkiAgirligi);
                        oneriler[^secilenAdaylar.Count].KatkiAgirligi += fark;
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
                "ını", "ini", "unu", "ünü", "yı", "yi", "yu", "yü",
                "tion", "sion", "ment", "ness", "able", "ible", "ical", "ally"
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