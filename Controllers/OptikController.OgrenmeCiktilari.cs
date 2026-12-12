using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SinavBasariAnalizSistemi.Models;
using SinavBasariAnalizSistemi.Services;
using System.Text.RegularExpressions;

namespace SinavBasariAnalizSistemi.Controllers
{
    public partial class OptikController
    {
        // 5. ADIM: ÖĞRENME ÇIKTILARI EŞLEŞTİRME VE ÇOKLU ÖÇ PUAN PAYLAŞIMI (GET)
        [HttpGet]
        public async Task<IActionResult> OgrenmeCiktilari(int id, int? sinavId = null)
        {
            if (!await DerseIslemYetkiliMiAsync(id)) return Forbid();

            var ders = await _context.Dersler.FindAsync(id);
            if (ders == null) return NotFound();

            int? aktifSinavId = sinavId ?? await _context.Sinavlar
                .Where(s => s.DersId == id)
                .OrderByDescending(s => s.Id)
                .Select(s => (int?)s.Id)
                .FirstOrDefaultAsync();

            var sinav = aktifSinavId.HasValue
                ? await _context.Sinavlar
                    .Include(s => s.Sorular)
                    .FirstOrDefaultAsync(s => s.Id == aktifSinavId.Value && s.DersId == id)
                : null;

            var ogrenmeCiktilari = (await _context.OgrenmeCiktilari
                .Where(oc => oc.DersId == id && oc.AktifMi)
                .ToListAsync())
                .OrderBy(oc =>
                {
                    var rakamlar = new string(oc.Kod.Where(char.IsDigit).ToArray());
                    return int.TryParse(rakamlar, out int siraNo) ? siraNo : int.MaxValue;
                })
                .ThenBy(oc => oc.Kod)
                .ToList();

            var sorular = sinav?.Sorular.OrderBy(s => s.SoruNo).ToList() ?? new List<Soru>();
            var soruIdleri = sorular.Select(s => s.Id).ToList();

            var mevcutEslesmeler = soruIdleri.Count > 0
                ? await _context.SoruOgrenmeCiktilari
                    .Where(soc => soruIdleri.Contains(soc.SoruId))
                    .ToListAsync()
                : new List<SoruOgrenmeCiktisi>();

            var ogrenciSinavlari = sinav != null
                ? await _context.OgrenciSinavlar
                    .Where(os => os.SinavId == sinav.Id)
                    .ToListAsync()
                : new List<OgrenciSinav>();

            var ogrenciKitapcikSozlugu = ogrenciSinavlari
                .ToDictionary(os => os.Id, os => (os.Kitapcik ?? "A").Trim().ToUpperInvariant());

            var ogrenciCevaplari = (sinav != null && soruIdleri.Count > 0)
                ? await _context.OgrenciCevaplar
                    .Include(oc => oc.Soru)
                    .Where(oc => oc.OgrenciSinav.SinavId == sinav.Id && soruIdleri.Contains(oc.SoruId))
                    .ToListAsync()
                : new List<OgrenciCevap>();

            var kayitliKitapcikEslesmeleri = sinav != null
                ? await _context.KitapcikSoruEslestirmeleri
                    .Where(k => k.SinavId == sinav.Id)
                    .ToListAsync()
                : new List<KitapcikSoruEslestirme>();

            var kitapcikSoruEslesmeleri = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            int kitapcikSayisi = Math.Max(1, sinav?.KitapcikSayisi ?? 1);
            foreach (var s in sorular)
            {
                for (int k = 1; k < kitapcikSayisi; k++)
                {
                    string kHarf = ((char)('A' + k)).ToString();
                    var kayit = kayitliKitapcikEslesmeleri.FirstOrDefault(x =>
                        string.Equals(x.KitapcikHarfi, kHarf, StringComparison.OrdinalIgnoreCase) &&
                        x.AKarsilikSoruNo == s.SoruNo);

                    kitapcikSoruEslesmeleri[$"{kHarf}_{s.SoruNo}"] = kayit?.KitapcikSoruNo ?? s.SoruNo;
                }
            }

            var soruNoToId = sorular.ToDictionary(s => s.SoruNo, s => s.Id);
            var soruIdToNo = sorular.ToDictionary(s => s.Id, s => s.SoruNo);

            // Çift sayımı önleyen katkı ağırlıklı ÖÇ başarı hesaplaması (kitapçık karşılıkları dikkate alınarak)
            var ciktiBasariOranlari = new Dictionary<int, decimal>();

            foreach (var cikti in ogrenmeCiktilari)
            {
                var iliskiliEslesmeler = mevcutEslesmeler
                    .Where(m => m.OgrenmeCiktisiId == cikti.Id)
                    .ToList();

                if (iliskiliEslesmeler.Count == 0)
                {
                    ciktiBasariOranlari[cikti.Id] = 0m;
                    continue;
                }

                decimal toplamAgirlikliBasari = 0m;
                decimal toplamAgirlik = 0m;

                foreach (var eslesme in iliskiliEslesmeler)
                {
                    if (!soruIdToNo.TryGetValue(eslesme.SoruId, out int aSoruNo)) continue;

                    decimal agirlik = eslesme.KatkiAgirligi > 0m ? eslesme.KatkiAgirligi : 100m;

                    foreach (var cevap in ogrenciCevaplari)
                    {
                        string ogrKitapcik = ogrenciKitapcikSozlugu.GetValueOrDefault(cevap.OgrenciSinavId, "A");
                        int beklenenSoruId = eslesme.SoruId;

                        if (ogrKitapcik != "A" &&
                            kitapcikSoruEslesmeleri.TryGetValue($"{ogrKitapcik}_{aSoruNo}", out int karsilikSoruNo) &&
                            soruNoToId.TryGetValue(karsilikSoruNo, out int eslesenSoruId))
                        {
                            beklenenSoruId = eslesenSoruId;
                        }

                        if (cevap.SoruId != beklenenSoruId) continue;

                        decimal soruBasariYuzdesi = 0m;
                        decimal maxPuan = cevap.Soru?.Puan ?? 0m;

                        if (maxPuan > 0m)
                        {
                            soruBasariYuzdesi = Math.Clamp((cevap.AlinanPuan / maxPuan) * 100m, 0m, 100m);
                        }
                        else if (cevap.DogruMu.HasValue)
                        {
                            soruBasariYuzdesi = cevap.DogruMu.Value ? 100m : 0m;
                        }

                        toplamAgirlikliBasari += soruBasariYuzdesi * agirlik;
                        toplamAgirlik += agirlik;
                    }
                }

                ciktiBasariOranlari[cikti.Id] = toplamAgirlik > 0m
                    ? Math.Round(toplamAgirlikliBasari / toplamAgirlik, 1)
                    : 0m;
            }

            var soruEslesmeListeleri = mevcutEslesmeler
                .GroupBy(m => m.SoruId)
                .ToDictionary(
                    g => g.Key,
                    g => g.OrderByDescending(x => x.BirincilMi).ThenByDescending(x => x.KatkiAgirligi).ToList()
                );

            ViewBag.Ders = ders;
            ViewBag.Sinav = sinav;
            ViewBag.SinavId = sinav?.Id;
            ViewBag.OgrenmeCiktilari = ogrenmeCiktilari;
            ViewBag.CiktiBasariOranlari = ciktiBasariOranlari;
            ViewBag.SoruEslesmeListeleri = soruEslesmeListeleri;
            ViewBag.KitapcikSoruEslesmeleri = kitapcikSoruEslesmeleri;

            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> YapayZekaIleEslestir(int id, int? sinavId = null)
        {
            if (!await DerseIslemYetkiliMiAsync(id)) return Forbid();

            var ders = await _context.Dersler.FindAsync(id);
            if (ders == null) return NotFound();

            int? aktifSinavId = sinavId ?? await _context.Sinavlar
                .Where(s => s.DersId == id)
                .OrderByDescending(s => s.Id)
                .Select(s => (int?)s.Id)
                .FirstOrDefaultAsync();

            if (!aktifSinavId.HasValue)
            {
                TempData["Hata"] = "Otomatik eşleştirme için sınav kaydı bulunamadı.";
                return RedirectToAction(nameof(OgrenmeCiktilari), new { id });
            }

            var sinav = await _context.Sinavlar
                .Include(s => s.Sorular)
                .FirstOrDefaultAsync(s => s.Id == aktifSinavId.Value && s.DersId == id);

            var sorular = sinav?.Sorular.OrderBy(s => s.SoruNo).ToList() ?? new List<Soru>();
            var ogrenmeCiktilari = await _context.OgrenmeCiktilari
                .Where(oc => oc.DersId == id && oc.AktifMi)
                .OrderBy(oc => oc.Kod)
                .ThenBy(oc => oc.Id)
                .ToListAsync();

            // Soruda [Görsel: /uploads/sorular/...] etiketi varsa diske kaydedilmiş görseli okuyup Gemini'ye gönder
            var soruGorselleri = new Dictionary<int, IReadOnlyList<SoruGorseli>>();
            foreach (var soru in sorular)
            {
                if (string.IsNullOrWhiteSpace(soru.Metin)) continue;
                var matches = Regex.Matches(soru.Metin, @"\[Görsel:\s*(/uploads/sorular/[^\]]+)\]", RegexOptions.IgnoreCase);
                if (matches.Count == 0) continue;

                var liste = new List<SoruGorseli>();
                foreach (Match m in matches)
                {
                    string relPath = m.Groups[1].Value.Trim().TrimStart('/');
                    string fullPath = Path.Combine(_environment.WebRootPath, relPath.Replace('/', Path.DirectorySeparatorChar));
                    if (!System.IO.File.Exists(fullPath)) continue;

                    byte[] bytes = await System.IO.File.ReadAllBytesAsync(fullPath);
                    string ext = Path.GetExtension(fullPath).ToLowerInvariant();
                    string mime = ext switch
                    {
                        ".jpg" or ".jpeg" => "image/jpeg",
                        ".webp" => "image/webp",
                        _ => "image/png"
                    };
                    liste.Add(new SoruGorseli(bytes, mime));
                }

                if (liste.Count > 0)
                {
                    soruGorselleri[soru.SoruNo] = liste;
                }
            }

            var (oneriler, kullanilanModel, durumMesaji) = await _yapayZekaServisi.EslesmeOnerAsync(
                ders.DersKodu,
                ders.DersAdi,
                sorular,
                ogrenmeCiktilari,
                soruGorselleri.Count > 0 ? soruGorselleri : null);

            if (oneriler.Count == 0)
            {
                TempData["Hata"] = durumMesaji;
                return RedirectToAction(nameof(OgrenmeCiktilari), new { id, sinavId = aktifSinavId.Value });
            }

            var soruIdleri = sorular.Select(s => s.Id).ToList();
            var mevcutKayitlar = await _context.SoruOgrenmeCiktilari
                .Where(soc => soruIdleri.Contains(soc.SoruId))
                .ToListAsync();

            if (mevcutKayitlar.Count > 0)
            {
                _context.SoruOgrenmeCiktilari.RemoveRange(mevcutKayitlar);
                await _context.SaveChangesAsync();
            }

            foreach (var oneri in oneriler)
            {
                _context.SoruOgrenmeCiktilari.Add(new SoruOgrenmeCiktisi
                {
                    SoruId = oneri.SoruId,
                    OgrenmeCiktisiId = oneri.OgrenmeCiktisiId,
                    EslesmeKaynagi = EslesmeKaynagi.YapayZeka,
                    BirincilMi = oneri.BirincilMi,
                    KatkiAgirligi = oneri.KatkiAgirligi,
                    AiGerekce = oneri.AiGerekce,
                    Onaylandi = false
                });
            }

            var user = await _userManager.GetUserAsync(User);
            if (user != null)
            {
                _context.DenetimKayitlari.Add(new DenetimKaydi
                {
                    KullaniciId = user.Id,
                    IslemTuru = "YapayZekaOgrenmeCiktisiOnerisi",
                    Aciklama = $"{ders.DersKodu} - '{sinav?.Baslik}' için model '{kullanilanModel}' üzerinden {oneriler.Count} soru-çıktı önerisi üretildi."
                });
            }

            await _context.SaveChangesAsync();
            TempData["Basari"] = durumMesaji;
            return RedirectToAction(nameof(OgrenmeCiktilari), new { id, sinavId = aktifSinavId.Value });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> OgrenmeCiktilariKaydet(
            int id,
            int? sinavId,
            Dictionary<int, int?>? birincilCiktilar,
            Dictionary<int, decimal?>? birincilAgirliklar,
            Dictionary<int, int?>? ikincilCiktilar,
            Dictionary<int, decimal?>? ikincilAgirliklar,
            Dictionary<int, int?>? ucunculCiktilar,
            bool sonrakiAdimaGec = false)
        {
            if (!await DerseIslemYetkiliMiAsync(id)) return Forbid();

            int? aktifSinavId = sinavId ?? await _context.Sinavlar
                .Where(s => s.DersId == id)
                .OrderByDescending(s => s.Id)
                .Select(s => (int?)s.Id)
                .FirstOrDefaultAsync();

            if (!aktifSinavId.HasValue)
            {
                TempData["Hata"] = "Öğrenme çıktısı eşleştirmesi için sınav kaydı bulunamadı.";
                return RedirectToAction(nameof(OgrenmeCiktilari), new { id });
            }

            var soruIdleri = await _context.Sorular
                .Where(s => s.SinavId == aktifSinavId.Value)
                .Select(s => s.Id)
                .ToListAsync();

            int aiOnaylananSayisi = 0;
            int elleDuzenlenenSayisi = 0;

            if (birincilCiktilar != null && soruIdleri.Count > 0)
            {
                var mevcutKayitlar = await _context.SoruOgrenmeCiktilari
                    .Where(soc => soruIdleri.Contains(soc.SoruId))
                    .ToListAsync();

                var oncekiAiKayitlari = mevcutKayitlar
                    .Where(m => !string.IsNullOrWhiteSpace(m.AiGerekce))
                    .ToList();

                if (mevcutKayitlar.Count > 0)
                {
                    _context.SoruOgrenmeCiktilari.RemoveRange(mevcutKayitlar);
                    await _context.SaveChangesAsync();
                }

                foreach (var soruId in soruIdleri)
                {
                    birincilCiktilar.TryGetValue(soruId, out int? birincilId);
                    if (!birincilId.HasValue || birincilId.Value <= 0) continue;

                    int? ikincilId = null;
                    if (ikincilCiktilar != null && ikincilCiktilar.TryGetValue(soruId, out var secilen2) &&
                        secilen2.HasValue && secilen2.Value > 0 && secilen2.Value != birincilId.Value)
                    {
                        ikincilId = secilen2.Value;
                    }

                    int? ucunculId = null;
                    if (ucunculCiktilar != null && ucunculCiktilar.TryGetValue(soruId, out var secilen3) &&
                        secilen3.HasValue && secilen3.Value > 0 && secilen3.Value != birincilId.Value && secilen3.Value != ikincilId)
                    {
                        ucunculId = secilen3.Value;
                    }

                    var secimler = new List<(int CiktiId, decimal Pay, bool Birincil)>();

                    if (!ikincilId.HasValue && !ucunculId.HasValue)
                    {
                        secimler.Add((birincilId.Value, 100m, true));
                    }
                    else if (ikincilId.HasValue && !ucunculId.HasValue)
                    {
                        decimal p1 = (birincilAgirliklar != null && birincilAgirliklar.TryGetValue(soruId, out var v1) && v1.HasValue)
                            ? Math.Clamp(Math.Round(v1.Value, 0), 10m, 90m)
                            : 70m;
                        secimler.Add((birincilId.Value, p1, true));
                        secimler.Add((ikincilId.Value, 100m - p1, false));
                    }
                    else
                    {
                        int aktifId2 = ikincilId ?? ucunculId!.Value;
                        decimal p1 = (birincilAgirliklar != null && birincilAgirliklar.TryGetValue(soruId, out var v1) && v1.HasValue)
                            ? Math.Clamp(Math.Round(v1.Value, 0), 10m, 80m)
                            : 50m;
                        decimal p2 = (ikincilAgirliklar != null && ikincilAgirliklar.TryGetValue(soruId, out var v2) && v2.HasValue)
                            ? Math.Clamp(Math.Round(v2.Value, 0), 10m, 90m - p1)
                            : Math.Min(30m, 90m - p1);
                        decimal p3 = 100m - p1 - p2;

                        secimler.Add((birincilId.Value, p1, true));
                        secimler.Add((aktifId2, p2, false));
                        if (ikincilId.HasValue && ucunculId.HasValue && p3 > 0)
                        {
                            secimler.Add((ucunculId.Value, p3, false));
                        }
                    }

                    foreach (var item in secimler)
                    {
                        var oncekiAi = oncekiAiKayitlari
                            .FirstOrDefault(x => x.SoruId == soruId && x.OgrenmeCiktisiId == item.CiktiId)
                            ?? oncekiAiKayitlari.FirstOrDefault(x => x.SoruId == soruId);

                        if (oncekiAi != null && !string.IsNullOrWhiteSpace(oncekiAi.AiGerekce))
                        {
                            _context.SoruOgrenmeCiktilari.Add(new SoruOgrenmeCiktisi
                            {
                                SoruId = soruId,
                                OgrenmeCiktisiId = item.CiktiId,
                                EslesmeKaynagi = EslesmeKaynagi.YapayZeka,
                                BirincilMi = item.Birincil,
                                KatkiAgirligi = item.Pay,
                                AiGerekce = oncekiAi.AiGerekce,
                                Onaylandi = true
                            });
                            if (item.Birincil) aiOnaylananSayisi++;
                        }
                        else
                        {
                            _context.SoruOgrenmeCiktilari.Add(new SoruOgrenmeCiktisi
                            {
                                SoruId = soruId,
                                OgrenmeCiktisiId = item.CiktiId,
                                EslesmeKaynagi = EslesmeKaynagi.Elle,
                                BirincilMi = item.Birincil,
                                KatkiAgirligi = item.Pay,
                                Onaylandi = true
                            });
                            if (item.Birincil) elleDuzenlenenSayisi++;
                        }
                    }
                }
            }

            // Kitapçık soru karşılıklarını (B, C vb.) veritabanında kalıcı güncelle
            int kitapcikKayitSayisi = 0;
            if (Request.HasFormContentType)
            {
                var kitapcikKeys = Request.Form.Keys
                    .Where(k => k.StartsWith("kitapcikKarsilik_", StringComparison.OrdinalIgnoreCase))
                    .ToList();

                if (kitapcikKeys.Count > 0)
                {
                    var eskiKitapcikKayitlari = await _context.KitapcikSoruEslestirmeleri
                        .Where(k => k.SinavId == aktifSinavId.Value)
                        .ToListAsync();

                    if (eskiKitapcikKayitlari.Count > 0)
                    {
                        _context.KitapcikSoruEslestirmeleri.RemoveRange(eskiKitapcikKayitlari);
                    }

                    foreach (var key in kitapcikKeys)
                    {
                        // Format: kitapcikKarsilik_B_1
                        var parcalar = key.Split('_', StringSplitOptions.RemoveEmptyEntries);
                        if (parcalar.Length == 3 &&
                            int.TryParse(parcalar[2], out int aSoruNo) &&
                            int.TryParse(Request.Form[key].FirstOrDefault(), out int kitapcikSoruNo))
                        {
                            _context.KitapcikSoruEslestirmeleri.Add(new KitapcikSoruEslestirme
                            {
                                SinavId = aktifSinavId.Value,
                                KitapcikHarfi = parcalar[1].ToUpperInvariant(),
                                AKarsilikSoruNo = aSoruNo,
                                KitapcikSoruNo = kitapcikSoruNo
                            });
                            kitapcikKayitSayisi++;
                        }
                    }
                }
            }

            var user = await _userManager.GetUserAsync(User);
            if (user != null)
            {
                _context.DenetimKayitlari.Add(new DenetimKaydi
                {
                    KullaniciId = user.Id,
                    IslemTuru = "OgrenmeCiktisiEslesmeKaydi",
                    Aciklama = $"Ders #{id} - Sınav #{aktifSinavId.Value} için ÖÇ matrisi ve kitapçık eşleşmeleri kaydedildi ({aiOnaylananSayisi} öneri onaylandı, {elleDuzenlenenSayisi} elle düzenlendi, {kitapcikKayitSayisi} kitapçık karşılığı)."
                });
            }

            await _context.SaveChangesAsync();
            TempData["Basari"] = $"ÖÇ ve kitapçık eşleştirmeleri kaydedildi ({aiOnaylananSayisi} öneri onaylandı, {elleDuzenlenenSayisi} elle düzenlendi, {kitapcikKayitSayisi} kitapçık karşılığı).";

            if (sonrakiAdimaGec)
            {
                return RedirectToAction(nameof(AnalizRapor), new { id, sinavId = aktifSinavId });
            }

            return RedirectToAction(nameof(OgrenmeCiktilari), new { id, sinavId = aktifSinavId });
        }
    }
}