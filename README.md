# Sınav Başarısı Analiz ve Değerlendirme Sistemi (SBA)

**Selçuk Üniversitesi Teknoloji Fakültesi – Bilgisayar Mühendisliği Bölümü**  
Yükseköğretim kurumlarında ders bazlı ölçme ve değerlendirme süreçlerini dijitalleştirmek, sınav sorularını Bologna Ders Öğrenme Çıktıları (ÖÇ) ile ilişkilendirmek, optik okuyucu verileri ile ek değerlendirme bileşenlerini (proje, ödev, kısa sınav, bonus) birleştirerek öğrenci ve ders bazlı başarı analizleri üretmek amacıyla geliştirilmiş web tabanlı sistemdir.

---

## Kullanılan Teknolojiler

* **Arka Uç (Backend):** ASP.NET Core MVC (.NET), C#, Entity Framework Core
* **Kimlik Doğrulama ve Yetkilendirme:** ASP.NET Core Identity (Rol tabanlı arayüz ve sunucu/API seviyesi yetkilendirme, ilk girişte zorunlu şifre güncelleme)
* **Veritabanı:** Microsoft SQL Server
* **Ön Yüz (Frontend):** Razor Views (`.cshtml`), HTML5, CSS3, Bootstrap, JavaScript
* **Entegrasyonlar ve Servisler:**
  * Bologna Bilgi Sistemi veri çekme/aktarım modülü
  * Yapay Zeka API entegrasyonu (`YapayZekaEslesmeServisi`) — çoklu ÖÇ önerisi ve genel sınav değerlendirmesi
  * Sabit genişlikli optik okuyucu (`.txt`) ayrıştırıcı ve rapor dışa aktarma servisleri

---

## Kullanıcı Rolleri

1. **Dekanlık:** Akademik dönemleri açma, kapatma ve arşivleme; bölüm başkanlarını atama; optik form ana şablonlarını ve harf notu/ağırlık kurallarını belirleme; tüm işlem kayıtlarını görüntüleme ve toplu PDF olarak indirme; onaylanıp gönderilen raporları izleme.
2. **Bölüm Başkanlığı:** Bologna sisteminden bölüm derslerini ve öğretim elemanlarını aktarma, atanmamış derslere öğretim elemanı eşleştirme, fakülte dışı ders ekleme taleplerini onaylama, bölüm işlem kayıtlarını ve gönderilen raporları inceleme; *"Derslerime Git"* geçişi ile kendi derslerini yönetme.
3. **Öğretim Üyesi / Öğretim Elemanı:** Sorumlu olduğu derslerde sınav ve çoklu kitapçık (A/B/C) oluşturma, soru kitapçığı yükleme, cevap anahtarı onayı, optik veri okuma, alt bileşen/toplu bonus puanlama, soru–ÖÇ eşleştirme, yapay zeka destekli analiz raporu düzenleme, yardımcı öğretim elemanı atama ve tamamlanan raporu Bölüm Başkanlığına gönderme.
4. **Yardımcı Öğretim Elemanı:** Atandığı ders kapsamında sınav değerlendirme ve analiz işlemlerini yürütme (gerçekleştirdiği tüm işlemler kendi kullanıcı kimliğiyle denetim kayıtlarına işlenir).

---

## Gerekli Yapılandırmalar (`appsettings.json`)

Güvenlik gereği gerçek veritabanı bağlantı bilgileri ve API anahtarları kaynak kod deposuna eklenmemiştir. Kurulum öncesinde proje dizinindeki `appsettings.example.json` dosyasını kopyalayarak `appsettings.json` adıyla oluşturun ve aşağıdaki alanları kendi ortamınıza göre doldurun:

```json
{
  "ConnectionStrings": {
    "DefaultConnection": "Server=(localdb)\\mssqllocaldb;Database=SinavBasariAnalizDb;Trusted_Connection=True;MultipleActiveResultSets=true;TrustServerCertificate=True"
  },
  "YapayZeka": {
    "ApiKey": "BURAYA_YAPAY_ZEKA_API_ANAHTARINIZI_GIRIN",
    "Model": "gemini-2.5-flash"
  },
  "Logging": {
    "LogLevel": {
      "Default": "Information",
      "Microsoft.AspNetCore": "Warning"
    }
  },
  "AllowedHosts": "*"
}
```

---

## Kurulum ve Çalıştırma Talimatları

### Gereksinimler
* .NET SDK (8.0 veya uyumlu sürüm)
* Microsoft SQL Server / SQL Server Express veya LocalDB
* Visual Studio 2022 veya VS Code

### Adım Adım Kurulum
1. **Depoyu Klonlayın:**
   ```bash
   git clone <GITHUB_DEPO_BAGLANTISI>
   cd SinavBasariAnalizSistemi
   ```
2. **Yapılandırma Dosyasını Oluşturun:**
   `appsettings.example.json` dosyasının adını `appsettings.json` olarak kopyalayın ve SQL Server bağlantı cümlenizi (`DefaultConnection`) girin.
3. **Veritabanını Oluşturun:**
   Visual Studio **Package Manager Console** üzerinden:
   ```powershell
   Update-Database
   ```
   *(veya terminal üzerinden `dotnet ef database update`)* komutunu çalıştırın.
4. **Uygulamayı Başlatın:**
   ```bash
   dotnet run
   ```
   *(veya Visual Studio'da `F5` tuşuna basın).*

Uygulama ilk kez çalıştırıldığında `Program.cs` içerisindeki başlangıç yapılandırması otomatik olarak; temel kullanıcı rollerini, fakülte/bölüm tanımlarını, aktif akademik dönemi, varsayılan optik form şablonunu, standart harf notu kurallarını ve başlangıç yönetici hesaplarını oluşturur.

---

## Entegrasyonların Çalıştırılması

### 1. Bologna Bilgi Sistemi Entegrasyonu
* **Nasıl Çalıştırılır:** Bölüm Başkanlığı hesabıyla giriş yapıldıktan sonra **Bologna Ders Aktarımı** sayfasına girilir ve ilgili bölüm/dönem seçilerek veri çekme işlemi başlatılır.
* **İşleyiş:** Sistem Bologna kaynağından ders kodu, ders adı, dönem türü, ders öğrenme çıktıları (ÖÇ) ve tanımlı öğretim elemanı bilgilerini çeker. Öğretim elemanı bilgisi eksik veya sistemde eşleşmemiş dersler atanmamış olarak listelenir ve Bölüm Başkanı tarafından tamamlanır.

### 2. Yapay Zeka API Entegrasyonu (`YapayZekaEslesmeServisi`)
* **Yapılandırma:** `appsettings.json` (veya canlı sunucu ortam değişkenleri) içerisine geçerli bir API anahtarı tanımlanmalıdır.
* **Nasıl Çalıştırılır:**
  * **Soru – ÖÇ Eşleştirme:** Öğretim elemanı, sınavın 5. adımında **Otomatik ÖÇ Önerisi Doldur** butonunu kullandığında servis; soru metnini, seçenekleri, tablo verilerini ve şekil/grafik içeriklerini analiz ederek katkı ağırlıkları toplamı `%100` olacak şekilde tekli veya çoklu ÖÇ önerileri üretir. Eşleştirme gerekçeleri bilgi (`i`) simgesi üzerine gelindiğinde görüntülenir.
  * **Genel Sınav Değerlendirmesi:** Analiz raporu adımında sınavın genel başarı durumu ve iyileştirme önerileri yapay zeka ile üretilebilir ve öğretim elemanı tarafından düzenlenebilir.
* **Kesinti Toleransı:** API anahtarı tanımlı değilse veya harici servise erişilemiyorsa sistem hata verip durmaz; öğretim elemanı tüm ÖÇ eşleştirmelerini ve değerlendirme metinlerini manuel olarak tamamlayabilir.

---

## Başlangıç Yönetici Hesapları

Sistem ilk kurulumda aşağıdaki iki yönetici hesabıyla hazır gelir. Güvenlik gereği **ilk oturum açılışında şifre değiştirme zorunluluğu aktiftir**:

* **Dekanlık Hesabı:** `dekanlik@selcuk.edu.tr` | Geçici Şifre: `Dk#9482!Slck`
* **Bölüm Başkanlığı Hesabı:** `bolumbaskani@selcuk.edu.tr` | Geçici Şifre: `Bb#7391!Slck`