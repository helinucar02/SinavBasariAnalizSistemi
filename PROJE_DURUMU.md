# PROJE DURUMU: Sınav Başarısı Analiz ve Değerlendirme Sistemi
Son güncelleme: 29.10.2026 

## 1. Proje
- Üniversite dönem projesi (web). Optik okuyucu .txt çıktısından sınav sonuçlarını analiz eden, yapay zeka API'siyle değerlendirme/yorum üreten sistem.
- Referans: geçen yıl yapılmış SDS sunumu ve ekran kaydı. Kaynak kod verilmedi, sıfırdan yazıyoruz. Hoca: "bunun üzerine koyun".
- Zorunlu: AI API'si analiz/değerlendirme kısmında aktif kullanılacak (model eğitilmeyecek, API bağlanacak).

## 2. Çalışma kuralları (Claude için)
- Kullanıcı yeni başlayan (Python biliyor, C# ve SQL'i hatırlıyor). Her adımda: nereye tıklanacak / ne yazılacak, neden, "Not için" özeti ve bir "Kendinizi kontrol edin" sorusu.
- Basit kısımları kullanıcı yazar, Claude kontrol eder. Karmaşık kısımları satır satır açıkla.
- Kod verirken dosyanın neresine konacağını açıkça söyle.

## 3. Teknoloji
ASP.NET Core 8 MVC, EF Core 8.x (NuGet'te 8.0.x seçilmeli), SQL Server Express (örnek adı .\SQLEXPRESS02), Visual Studio 2022, Git/GitHub (özel depo). Kullanılanlar: ClosedXML (Excel için). Planlanan: Chart.js, AI API (anahtar User Secrets'ta, appsettings'e yazılmayacak).

## 4. Veritabanı (Code First)
Migration'lar uygulandı: IlkOlusturma, PuanHassasiyetiDuzelt, KalanTablolarDuzeltildi, DersOgrenciEklendi.
- Ders: DersAdi, DersKodu, AkademikYil, Donem (Guz=1, Bahar=2). Kredi çıkarıldı.
- Sinav: DersId, Tarih, ToplamPuan, KitapcikSayisi, SoruSayisi (1-50, varsayılan 25), Tur (Vize=1, Final=2, Butunleme=3), Sekil (CoktanSecmeli=1, AcikUclu=2)
- Soru: SinavId, SoruNo, Puan, Metin? (unique SinavId+SoruNo)
- CevapAnahtari: SoruId, Kitapcik, DogruSiklar (unique SoruId+Kitapcik)
- Ogrenci: OgrenciNo (string, 9, unique), AdSoyad, OgretimTuru (enum)
- OgrenciSinav: SinavId, OgrenciId (unique çift), Kitapcik?, HamPuan, BonusPuan, ProjePuan?, NihaiPuan
- OgrenciCevap: OgrenciSinavId, SoruId (unique çift), VerilenSik?, DogruMu (bool?), AlinanPuan
- DersOgrenci: DersId, OgrenciId (bileşik PK, Sınıf listesi - çoka çok ilişki için eklendi)
- Ek tablolar (kuruldu): OgrenmeCiktisi, SoruOgrenmeCiktisi (bileşik PK), NotlandirmaKurali, HarfNotuAraligi, OptikFormAyari, DonemDegerlendirme, ApplicationUser, DersEgitmen (bileşik PK), SifreSifirlamaTalebi, AiAnaliz. Enumlar: EslesmeKaynagi, TalepDurumu.
- SoruOgrenmeCiktisi iki FK da Restrict (Cascade çakışması çözüldü). Yapılacak (ÖÇ ekranlarında, yeni migration): Soru tarafını Cascade yap.

## 5. Optik dosya formatı
Örnek satır: `233301003 V HelinUçar AABCDBDC...` (no 9 karakter, sınav türü harfi V/F/B, ad soyad, kitapçık harfi + 25 cevap). Cevap anahtarı satırı: öğrenci no alanı xxxxxxxxx. Konumlar ayarlanabilir olacak. Açık: boş ve çift işaretleme dosyada nasıl yazılıyor (hocaya sorulacak).

## 6. Durum ve Tamamlananlar (✔)
- ✔ Veritabanı mimarisi, ilişkiler ve migration'lar eksiksiz kuruldu.
- ✔ Ders CRUD ve Sınav yönetim ekranları tamamlandı.
- ✔ Soru satırlarının otomatik oluşturulması ve kitapçık kuralları oturtuldu.
- ✔ Metin tabanlı Cevap Anahtarı girişi yapıldı.
- ✔ `DersOgrenci` tablosu migration ile eklendi.
- ✔ `ClosedXML` kütüphanesi ile Excel (.xlsx) Sınıf Listesi okuma ve `MemoryStream` ile RAM üzerinden veritabanına aktarma işlemi başarıyla kodlandı.

## 7. Vize Planı (Cuma Öncesi Kalanlar)
KARAR: AI ve Identity (Giriş) vize sonrasına (finale) bırakıldı. Vizede "çalışan ve hatasız akış" gösterilecek.
Sunum akışı: Ders ekle > Sınav oluştur (25 soru) > Cevap anahtarı gir > Excel Sınıf Listesi Yükle > Optik okut > Sonuç Göster.
1. Optik Yükleme kodunun Sınıf listesiyle eşleştirilmesi (Girdi / Girmedi / Eşleşmeyen ayrımı).
2. Puanlama (DogruMu, AlinanPuan, HamPuan).
3. Sonuç sayfası: Öğrenci listesi, ortalama, temiz UI. (Yetişirse Chart.js grafik).
Kesme kuralı: Bir iş süresinin 1,5 katına çıkarsa en basit hâliyle bırakıp ilerle.

## 8. Sonrası (Final Aşaması)
Identity girişi (ApplicationUser dönüştürülecek), ÖÇ eşleştirme, harf notu hesaplamaları, açık uçlu puan girişi, şifre sıfırlama onayı, AI yorumu.

## 9. Öğrendiğimiz tuzaklar
- Adres `https://localhost:PORT/...` ile açılır (http çalışmaz).
- Enum için `<select asp-items="Html.GetEnumSelectList<...>()">` ve "Seçiniz" option gerekir.
- Program.cs: `SuppressImplicitRequiredAttributeForNonNullableReferenceTypes = true`.
- Null kalıpları: string `= string.Empty`, tekil navigation `= null!`, liste `= new()`, enum'a hiçbir şey yazılmaz.
- SSMS'te sorgu açılırken veritabanı SinavBasariAnalizDb seçili olmalı (master değil).
- Uygulanmış migration değiştirilmez, yenisi eklenir. Silinen kaydın Id'si geri gelmez.
- Tekrarlanabilir yüklemede (`RemoveRange`) silinip yeniden oluşturulan satırlarda elle yapılacak düzenlemeler sıfırlanır. Eklerken satırı silmek yerine güncelleme mantığı kurulmalı.
- C#'ta tip güvenliği nedeniyle int değerler enum'a doğrudan atanamaz, explicit cast (açık dönüşüm) gerekir: `(OgretimTuru)1`.
- `IDE0290` (Primary Constructor) uyarısı kırmızı hata değildir, sadece tavsiyedir. Klasik Dependency Injection (DI) yapısı korunarak görmezden gelinebilir.

## 10. Hocaya sorulacaklar
Vizede AI gerekli mi?, gerçek optik örnek dosyası, boş/çift işaret yazımı, iki kitapçıkta anahtar satırları, soru metni girişi (AI eşleştirmesi için), ÖÇ'lerin Bologna'dan çekilmesi beklentisi.