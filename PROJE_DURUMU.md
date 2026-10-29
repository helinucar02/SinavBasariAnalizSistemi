# PROJE DURUMU: Sınav Başarısı Analiz ve Değerlendirme Sistemi
Son güncelleme: 28.10.2026 (Çarşamba gecesi)

## 1. Proje
- Üniversite dönem projesi (web). Optik okuyucu .txt çıktısından sınav sonuçlarını analiz eden, yapay zeka API'siyle değerlendirme/yorum üreten sistem.
- Referans: geçen yıl yapılmış SDS sunumu ve ekran kaydı. Kaynak kod verilmedi, sıfırdan yazıyoruz. Hoca: "bunun üzerine koyun".
- Zorunlu: AI API'si analiz/değerlendirme kısmında aktif kullanılacak (model eğitilmeyecek, API bağlanacak).


## 2. Çalışma kuralları (Claude için)
- Kullanıcı yeni başlayan (Python biliyor, C# ve SQL'i hatırlıyor). Her adımda: nereye tıklanacak / ne yazılacak, neden, "Not için" özeti ve bir "Kendinizi kontrol edin" sorusu.
- Basit kısımları kullanıcı yazar, Claude kontrol eder. Karmaşık kısımları satır satır açıkla.
- Kod verirken dosyanın neresine konacağını açıkça söyle.

## 3. Teknoloji
ASP.NET Core 8 MVC, EF Core 8.x (NuGet'te 8.0.x seçilmeli), SQL Server Express (örnek adı .\SQLEXPRESS02), Visual Studio 2022, Git/GitHub (özel depo). Planlanan: Identity, Chart.js, Excel kütüphanesi, AI API (anahtar User Secrets'ta, appsettings'e yazılmayacak).

## 4. Veritabanı (Code First)
Migration'lar uygulandı: IlkOlusturma, PuanHassasiyetiDuzelt, KalanTablolarDuzeltildi.
- Ders: DersAdi, DersKodu, AkademikYil, Donem (Guz=1, Bahar=2). Kredi çıkarıldı.
- Sinav: DersId, Tarih, ToplamPuan, KitapcikSayisi, SoruSayisi (1-50, varsayılan 25), Tur (Vize=1, Final=2, Butunleme=3), Sekil (CoktanSecmeli=1, AcikUclu=2)
- Soru: SinavId, SoruNo, Puan, Metin? (unique SinavId+SoruNo)
- CevapAnahtari: SoruId, Kitapcik, DogruSiklar (unique SoruId+Kitapcik)
- Ogrenci: OgrenciNo (string, 9, unique), AdSoyad, OgretimTuru (enum)
- OgrenciSinav: SinavId, OgrenciId (unique çift), Kitapcik?, HamPuan, BonusPuan, ProjePuan?, NihaiPuan
- OgrenciCevap: OgrenciSinavId, SoruId (unique çift), VerilenSik?, DogruMu (bool?), AlinanPuan
- Ek tablolar (kuruldu): OgrenmeCiktisi, SoruOgrenmeCiktisi (bileşik PK), NotlandirmaKurali, HarfNotuAraligi, OptikFormAyari, DonemDegerlendirme, ApplicationUser, DersEgitmen (bileşik PK), SifreSifirlamaTalebi, AiAnaliz. Enumlar: EslesmeKaynagi, TalepDurumu.
- ApplicationUser şu an DÜZ SINIF, Identity DEĞİL. Giriş için dönüştürülecek: ApplicationUser : IdentityUser (Id ve Email satırları silinir), AppDbContext : IdentityDbContext<ApplicationUser>, OnModelCreating başında base.OnModelCreating(modelBuilder), NuGet Microsoft.AspNetCore.Identity.EntityFrameworkCore 8.0.x, yeni migration. Hata olursa tablolar boş: Drop-Database + Update-Database.
- SoruOgrenmeCiktisi iki FK da Restrict. Yapılacak (ÖÇ ekranlarında, yeni migration): Soru tarafını Cascade yap.

## 5. Optik dosya formatı
Örnek satır: `233301003 V HelinUçar AABCDBDC...` (no 9 karakter, sınav türü harfi V/F/B, ad soyad, kitapçık harfi + 25 cevap). Cevap anahtarı satırı: öğrenci no alanı xxxxxxxxx. Konumlar ayarlanabilir olacak. Açık: boş ve çift işaretleme dosyada nasıl yazılıyor (hocaya sorulacak).

## 6. Durum
Birlikte yapıp doğrulanan: DB + migration'lar, Ders CRUD, Sınav CRUD (otomatik soru satırı, kitapçık kuralı, enum listeleri), AnahtarGir (metin yolu), GitHub.
Kullanıcı yazdı, Claude henüz İNCELEMEDİ: optik .txt okuma (StreamReader, RemoveRange ile tekrar yükleme temizliği).

## 7. Vize planı (Perşembe ~10 saat)
1) Identity girişi (2,5 saat) 2) Optik kod incelemesi + puanlama (2) 3) Sonuç sayfası: öğrenci listesi, ortalama, soru bazlı doğru oranı (2) 4) Arayüz toparlama, Türkçe başlıklar (1) 5) Test, commit, sunum notu (1,5). Yetişirse grafik. AI büyük ihtimalle vizeye kalır. Kesme kuralı: bir iş süresinin 1,5 katına çıkarsa en basit hâliyle bırakıp ilerle.
Sunum akışı: giriş, ders ekle, sınav oluştur (25 soru kendiliğinden), cevap anahtarı, optik yükle, sonuç.

## 8. Sonrası
Excel sınıf listesi, ÖÇ eşleştirme, harf notu, açık uçlu puan girişi, şifre sıfırlama onayı, AI yorumu (anahtar User Secrets'ta).

## 9. Öğrendiğimiz tuzaklar
- Adres `https://localhost:PORT/...` ile açılır (http çalışmaz).
- Enum için `<select asp-items="Html.GetEnumSelectList<...>()">` ve "Seçiniz" option gerekir.
- Program.cs: `SuppressImplicitRequiredAttributeForNonNullableReferenceTypes = true`.
- Null kalıpları: string `= string.Empty`, tekil navigation `= null!`, liste `= new()`, enum'a hiçbir şey yazılmaz.
- SSMS'te sorgu açılırken veritabanı SinavBasariAnalizDb seçili olmalı (master değil).
- Uygulanmış migration değiştirilmez, yenisi eklenir. Silinen kaydın Id'si geri gelmez.
- Test kullanıcısının şifresi kodda, repo özel. Sonra User Secrets'a taşınacak.

## 10. Hocaya sorulacaklar
Vizede AI gerekli mi, gerçek optik örnek dosyası, boş/çift işaret yazımı, iki kitapçıkta anahtar satırları, soru metni girişi (AI eşleştirmesi için), ÖÇ'lerin Bologna'dan çekilmesi beklentisi.