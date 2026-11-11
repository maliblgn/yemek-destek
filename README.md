# Yemek Destek ve Dağıtım Otomasyonu

Yurt, yemekhane ve benzeri kurumlarda artan yemeklerin ihtiyaç sahiplerine ücretsiz ulaştırılması için başvuru ve dağıtım sistemi. Selçuk Üniversitesi Teknoloji Fakültesi Bilgisayar Mühendisliği Bölümü, Topluma Hizmet Uygulamaları dersi projesidir.

## Nasıl çalışır

Kurum görevlisi, o gün artan porsiyon sayısı belli olunca bir dağıtım açar: kontenjan, başvuru saatleri ve teslim saatleri. Başvuru saatlerinde ihtiyaç sahipleri sisteme girip başvurur ve canlı sıralarını görür. Başvuru süresi bitince sistem sıralamayı yapar: önce bir önceki dağıtımda bekleme listesinde kalanlar (kendi aralarındaki eski sıralarıyla), ardından başvuru saatine göre ilk gelenler. Kontenjan kadar kişi onaylanır ve her birine QR kod ile 6 haneli teslim kodu verilir. Kalanlar bekleme listesine alınır ve o kurumun bir sonraki dağıtımına başvururlarsa öncelikli sıraya geçer; başvurmazlarsa bu hak düşer.

Teslim saatinde görevli QR kodu telefon kamerasıyla okutur ya da kodu elle girer. Teslim saati bittiğinde yemeğini almayanlar "gelmedi" olarak işaretlenir. Onaylı kişiler gelmezse görevli bekleme listesindekilere sırayla teslim edebilir; toplam teslim kontenjanı geçemez.

Bir kişi aynı gün yalnızca bir kuruma başvurabilir. Bekleme listesinde kalan biri aynı gün başka bir kuruma başvurabilir.

## Roller

- **Başvuru sahibi**: telefon numarası ve şifreyle kayıt olur. Akıllı telefonu olmayanları görevli gişeden kaydeder ve adlarına başvurur.
- **Görevli**: bir kuruma bağlıdır, yalnızca o kurumun verisini görür. Dağıtım açar, başvuru listesini izler, teslim yapar, şifre yeniler, kurum duyurusu yayınlar.
- **Yönetici**: kurumları, görevlileri ve kullanıcıları yönetir; raporları, denetim kayıtlarını ve ayarları görür.

## Teknik yapı

- ASP.NET Core 10 MVC, Razor görünümleri, alanlar: `Admin` (`/yonetim`), `Staff` (`/gorevli`), `Applicant` (`/panel`)
- Entity Framework Core 10 + SQL Server, ASP.NET Core Identity (çerez tabanlı oturum)
- Bootstrap 5, Bootstrap Icons, Chart.js, html5-qrcode (hepsi `wwwroot/lib` altında, CDN kullanılmaz), QRCoder (sunucu tarafında SVG QR)
- Zamana bağlı adımlar (sıralama, gelmedi işaretleme, veri saklama) `DistributionScheduler` arka plan servisinde 30 saniyede bir çalışır. Her adım idempotenttir; birden fazla örnek çalışsa da aynı dağıtım iki kez sıralanmaz.

```
src/YemekDestek.Web/
  Areas/           Admin, Staff, Applicant denetleyicileri ve görünümleri
  Controllers/     Ana sayfa, hesap, KVKK sayfaları
  Data/            AppDbContext, migration'lar, ilk kurulum
  Domain/          Varlıklar ve durumlar
  Services/        İş kuralları (dağıtım, başvuru, teslim, raporlar, bildirim)
  Infrastructure/  Zaman, telefon, güvenlik başlıkları, zamanlayıcı
tests/YemekDestek.Tests/   Birim ve entegrasyon testleri
```

Sıralama kuralının tek tanımı `Services/Queue.cs` içindedir; hem canlı sıra gösterimi hem de kesin sıralama aynı fonksiyonu kullanır.

## Geliştirme ortamı

Gereksinimler: .NET 10 SDK ve SQL Server (Express yeterli). Bağlantı dizesi `appsettings.Development.json` içinde `.\SQLEXPRESS` örneğini kullanır; farklıysa kendi makinenizde değiştirin.

İlk yönetici hesabı koddan değil ayardan oluşturulur. Proje klasöründe bir kez çalıştırın:

```bash
cd src/YemekDestek.Web
dotnet user-secrets set "BootstrapAdmin:Phone" "5XXXXXXXXX"
dotnet user-secrets set "BootstrapAdmin:Password" "en-az-8-karakter-ve-rakam"
```

Ardından:

```bash
dotnet run --project src/YemekDestek.Web --launch-profile http
```

Uygulama açılışta migration'ları uygular ve rolleri oluşturur. Yönetici hesabı yalnızca hiç yönetici yokken oluşturulur ve ilk girişte şifre değiştirmek zorunludur. Site `http://localhost:5020` adresinde açılır.

Testler:

```bash
dotnet test
```

Entegrasyon testleri SQLite bellek içi veritabanıyla çalışır, SQL Server gerektirmez.

Model değiştiğinde yeni migration:

```bash
dotnet ef migrations add DegisiklikAdi --project src/YemekDestek.Web -o Data/Migrations
```

## Yayına alma

Docker ile:

```bash
cp .env.example .env
docker compose up -d --build
```

`.env` içine veritabanı şifresini ve ilk yönetici bilgilerini yazın. Uygulama 8080 portunda HTTP dinler; HTTPS, önüne koyacağınız ters proxy'de (Nginx, Caddy, IIS vb.) sonlandırılmalıdır. Konteyner bu yüzden `X-Forwarded-*` başlıklarını kabul edecek şekilde ayarlıdır. Uygulamayı ters proxy olmadan doğrudan internete açmayın.

Docker olmadan (IIS veya Linux sunucu) yayınlarken ayarlar ortam değişkeniyle verilir:

| Ayar | Açıklama |
|---|---|
| `ConnectionStrings__Default` | SQL Server bağlantı dizesi |
| `BootstrapAdmin__Phone`, `BootstrapAdmin__Password` | İlk yönetici (yalnızca hiç yönetici yokken kullanılır) |
| `DataProtection__KeysPath` | Oturum anahtarlarının saklanacağı kalıcı klasör. Boş kalırsa yeniden başlatmada herkesin oturumu kapanır |
| `ReverseProxy__Enabled` | Ters proxy arkasında `true` |
| `HttpsRedirection__Enabled` | TLS proxy'de bitiyorsa `false` |
| `Database__MigrateOnStartup` | Migration'ları açılışta uygula (varsayılan `true`) |

Sağlık kontrolü: `GET /health`.

Yayına almadan önce:

- KVKK aydınlatma metni (`Views/Legal/Kvkk.cshtml`) taslaktır; danışman ve iş birliği yapılan kurum tarafından onaylanmalıdır. Metin değişirse `KvkkInfo.CurrentVersion` artırılmalıdır.
- Kurumdan izin yazısı alınmadan sahada kullanılmamalıdır (teklif formu, risk 1).
- SMS bildirimi için `ISmsSender` arayüzünü uygulayan bir sağlayıcı sınıfı yazılıp `Program.cs` içinde `NullSmsSender` yerine kaydedilmelidir; ardından Ayarlar sayfasından SMS açılır.

## Güvenlik ve kişisel veriler

- Tüm formlar CSRF belirteciyle korunur; giriş, kayıt ve teslim kodu sorguları hız sınırlıdır.
- 5 hatalı girişte hesap 15 dakika kilitlenir.
- Görevli sorguları her zaman oturumdaki kurum kimliğiyle sınırlanır; adresten gelen kurum bilgisi kullanılmaz.
- QR kod yalnızca rastgele bir anahtar taşır, kişisel veri içermez. Görevli listelerinde telefon numaraları maskelenir.
- Sayfalar dış kaynak yüklemez; içerik güvenlik politikası satır içi betikleri engeller.
- Kişisel veri silme, hesabı anonimleştirerek yapılır: ad ve telefon silinir, dağıtım istatistikleri kimliksiz kalır. Ayarlardaki süre boyunca hareketsiz kalan hesaplar her gece otomatik anonimleştirilir.
- Denetim kayıtları kişi adı ve telefon içermez.

## Proje ekibi

Danışman: Prof. Dr. Nurettin Doğan. Koordinatör: Hüseyin Berkay Kayıkçı. Ekip: Nisanur Kirşen, Doğukan Sancar, Yasincan Atıcı, Muhammed Ali Bilgin.
