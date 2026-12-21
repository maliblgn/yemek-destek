# Yemek Destek ve Dağıtım Otomasyonu

[![Build and test](https://github.com/maliblgn/yemek-destek/actions/workflows/ci.yml/badge.svg)](https://github.com/maliblgn/yemek-destek/actions/workflows/ci.yml)

Yurt, yemekhane ve benzeri kurumlarda her gün artan yemeklerin ihtiyaç sahiplerine ücretsiz ulaştırılması için bir başvuru ve dağıtım sistemi. Selçuk Üniversitesi Teknoloji Fakültesi Bilgisayar Mühendisliği Bölümü'nde Toplum Hizmeti Uygulamaları dersi kapsamında geliştirildi.

Problem basit: akşama kadar kaç porsiyon artacağı belli olmuyor, yemek çöpe gidiyor, yemeğe ihtiyacı olanlar da bunu bilmiyor ya da telefonla, düzensiz biçimde ulaşıyor. Sistem bunu üç adıma indiriyor: kurum o gün artan porsiyonu açıklar, ihtiyaç sahipleri kısa bir saat aralığında başvurur, sistem adil bir sırayla yemek hakkı verir ve teslimi kayda geçirir.

![Ana sayfa](docs/images/landing.png)

## Ekran görüntüleri

Başvuru sahibinin paneli: onaylanan kişi QR kodunu ve altı haneli teslim kodunu görür.

![Başvuru sahibi paneli](docs/images/applicant-dashboard.png)

Görevlinin dağıtım ekranı: sıralanmış liste, bekleme listesi ve teslim işlemi.

![Dağıtım detayı](docs/images/staff-distribution.png)

| Görevli genel bakış | Gişe işlemleri |
|---|---|
| ![Görevli genel bakış](docs/images/staff-overview.png) | ![Gişe](docs/images/staff-counter.png) |

| Yönetici genel bakış | Telefon, koyu tema |
|---|---|
| ![Yönetici](docs/images/admin-overview.png) | ![Mobil](docs/images/applicant-mobile-dark.png) |

Proje sunumu: [docs/Yemek-Destek-Sunum.pptx](docs/Yemek-Destek-Sunum.pptx)

## Nasıl çalışır

Kurum görevlisi, o gün artan porsiyon sayısı belli olunca bir dağıtım açar: kontenjan, başvuru saatleri ve teslim saatleri. Başvuru saatlerinde ihtiyaç sahipleri sisteme girip başvurur ve canlı sıralarını görür. Başvuru süresi bitince sistem sıralamayı yapar: önce bir önceki dağıtımda bekleme listesinde kalanlar (kendi aralarındaki eski sıralarıyla), ardından başvuru saatine göre ilk gelenler. Kontenjan kadar kişi onaylanır ve her birine QR kod ile 6 haneli teslim kodu verilir. Kalanlar bekleme listesine alınır; o kurumun bir sonraki dağıtımına başvurursa öncelikli sıraya geçer, başvurmazsa bu hak düşer.

Porsiyon sayısı henüz belli değilse görevli dağıtım formundaki porsiyon alanını boş bırakabilir. Bu durumda ön başvurular toplanır; sayı girilmeden onay, QR veya teslim kodu oluşturulmaz. Başvuru süresi dolduğunda sayı hâlâ bilinmiyorsa başvurular kapanır ve dağıtım porsiyon bilgisini bekler. Görevli dağıtım detayındaki "Porsiyon sayısını bildir" alanından sayıyı girer; süre dolmuşsa sıralama hemen, dolmamışsa bitişte yapılır. Teslim süresi de dolana kadar sayı girilmezse dağıtım otomatik iptal edilir ve başvuranlar gelmedi sayılmaz. Veritabanında `Capacity = 0` yalnızca bilinmeyen kontenjanı temsil eder; formda sıfır veya negatif sayı girilemez.

Ana sayfadaki çubuk başvuru sayısının porsiyona oranıdır, ayrılmış veya kalan yemek miktarı değildir. Başvuru kontenjanı aşabilir, fazlası sıralama sonunda bekleme listesine alınır. Porsiyon bilinmiyorsa çubuk yerine bilgi bekleniyor görünümü gösterilir. Başvuru sayıları 20 saniyede bir yenilenir, geri sayım sunucu saatini baz alır.

Teslim saatinde görevli QR kodu telefon kamerasıyla okutur ya da kodu elle girer. Teslim saati bittiğinde yemeğini almayanlar "gelmedi" olarak işaretlenir. Onaylı kişiler gelmezse görevli bekleme listesindekilere sırayla teslim edebilir; toplam teslim kontenjanı geçemez.

Teslim yalnızca başlangıç saati dahil, bitiş saati hariç teslim aralığında yapılır; zamanlayıcı gecikse de bu sınır uygulanır. Bekleme listesinden teslimde, başka kurumda aktif başvurusu olmayan ve hesabı kullanılabilir durumdaki ilk kişi esas alınır. Çağrıldığında gelmeyen veya beklemekten vazgeçen kişi, teslim ekranından gerekçe seçilerek bugünkü sıradan çıkarılır; işlem denetim kaydına yazılır ve sonraki dağıtım önceliği korunur. Kontenjan kontrolü onaylı kişiler için de geçerlidir. Aynı dağıtıma ait teslim işlemleri veritabanı kilidiyle sırayla işlenir.

Bir kişi aynı gün yalnızca bir kuruma başvurabilir. Bekleme listesinde kalan biri aynı gün başka bir kuruma başvurabilir.

## Roller

Kurumlar kullanıcı hesabı açmadan `/kurum-basvurusu` sayfasından katılım başvurusu gönderebilir. Form kurum bilgilerini, yetkili adı ve telefonunu, isteğe bağlı e-postayı ve ek bilgiyi içerir, aydınlatma onayı alır. Başvuru "Bekliyor" durumunda kaydedilir; kendiliğinden kurum veya yetkili hesabı açılmaz. Yönetici "Kurum Başvuruları" ekranından bilgileri doğrulayıp onaylar ya da gerekçeyle reddeder. Onay kurum kaydını oluşturur; "Yetkili Hesabı Tanımla" bağlantısı başvurudaki yetkili bilgilerini personel formuna taşır. Geçici şifreyi yetkiliye yönetici iletir. Başvuru sonucu için otomatik SMS veya e-posta gönderilmez. Aynı kurum adına birden fazla bekleyen başvuru ve aynı başvurunun tekrar değerlendirilmesi engellenir.

Başvuru sahibi telefon numarası ve şifreyle kayıt olur. Akıllı telefonu olmayanları görevli gişeden kaydeder ve adlarına başvurur.

Görevli bir kuruma bağlıdır ve yalnızca o kurumun verisini görür. Dağıtım açar, başvuru listesini izler, teslim yapar, şifre yeniler ve kurum duyurusu yayınlar.

Yönetici kurumları, görevlileri ve kullanıcıları yönetir; raporları, denetim kayıtlarını ve ayarları görür.

## Hızlı deneme

Örnek veriyle denemek için iki yol var. İkisinde de uygulama bir kez örnek kurumlar, görevliler, başvuru sahipleri, bugün başvuruya açık bir dağıtım, teslim aşamasında bir dağıtım ve son iki haftanın geçmişiyle dolar. Örnek veri yalnızca Development ortamında ve veritabanı boşken oluşturulur. Hesapların hepsi sizin belirlediğiniz tek şifreyle açılır, şifre kodda yoktur.

### .NET ile

Gereksinimler: .NET 10 SDK ve SQL Server (Express yeterli).

```bash
cd src/YemekDestek.Web
dotnet user-secrets set "ConnectionStrings:Default" "Server=.\SQLEXPRESS;Database=YemekDestekDemo;Trusted_Connection=True;TrustServerCertificate=True"
dotnet user-secrets set "Demo:Seed" "true"
dotnet user-secrets set "Demo:Password" "en-az-8-karakter-ve-rakam"
dotnet user-secrets set "BootstrapAdmin:Phone" "5550000999"
dotnet user-secrets set "BootstrapAdmin:Password" "en-az-8-karakter-ve-rakam"
dotnet run --launch-profile http
```

Site `http://localhost:5020` adresinde açılır. Örnek hesaplar (telefon başında 0 olmadan yazılır, şifre yukarıda verdiğiniz):

| Rol | Telefon |
|---|---|
| Yönetici | 5550000999 (ilk girişte şifre değiştirmeyi ister) |
| Görevli, yurt | 5550000001 |
| Görevli, yemekhane | 5550000002 |
| Görevli, restoran | 5550000003 |
| Başvuru sahipleri | 5550000101 ile 5550000112 arası |

### Docker ile

```bash
cp .env.example .env
# .env içinde DB_PASSWORD, ADMIN_PHONE, ADMIN_PASSWORD ve DEMO_PASSWORD'ü doldurun
docker compose -f docker-compose.yml -f docker-compose.demo.yml up -d --build
```

Site `http://localhost:8080` adresinde açılır, hesaplar yukarıdaki tabloyla aynıdır. Bu dosya yalnızca yerel deneme içindir, gerçek bir sunucuda kullanılmamalıdır.

## Teknik yapı

ASP.NET Core 10 MVC ve Razor görünümleri, üç alan: `Admin` (`/yonetim`), `Staff` (`/gorevli`), `Applicant` (`/panel`). Veri Entity Framework Core ile SQL Server'da tutulur, kimlik doğrulama ASP.NET Core Identity ile çerez tabanlıdır. Arayüzde Bootstrap 5, Bootstrap Icons, Chart.js ve html5-qrcode kullanılır; hepsi `wwwroot/lib` altındadır, CDN yoktur. QR kodlar sunucuda QRCoder ile SVG olarak üretilir.

Zamana bağlı adımlar (sıralama, gelmedi işaretleme, veri saklama) `DistributionScheduler` arka plan servisinde 30 saniyede bir çalışır. Her adım idempotenttir, birden fazla örnek çalışsa da aynı dağıtım iki kez sıralanmaz. Sıralama kuralının tek tanımı `Services/Queue.cs` içindedir; canlı sıra gösterimi de kesin sıralama da aynı fonksiyonu kullanır.

```
src/YemekDestek.Web/
  Areas/           Admin, Staff, Applicant denetleyicileri ve görünümleri
  Controllers/     Ana sayfa, hesap, KVKK sayfaları, kurum başvurusu
  Data/            AppDbContext, migration'lar, ilk kurulum, örnek veri
  Domain/          Varlıklar ve durumlar
  Services/        İş kuralları (dağıtım, başvuru, teslim, raporlar, bildirim)
  Infrastructure/  Zaman, telefon, güvenlik başlıkları, hız sınırları, zamanlayıcı
  wwwroot/css/     tokens, base, layout, components, pages
tests/YemekDestek.Tests/   Birim ve entegrasyon testleri
docs/                      İşletim rehberi ve görseller
```

Veri modelinin özeti:

```mermaid
erDiagram
    Institution ||--o{ DistributionDay : opens
    Institution ||--o{ ApplicationUser : "staff of"
    DistributionDay ||--o{ MealApplication : receives
    ApplicationUser ||--o{ MealApplication : applies
    ApplicationUser ||--o{ PriorityPass : holds
    Institution ||--o{ PriorityPass : "valid at"
    ApplicationUser ||--o{ Notification : gets
    Institution |o--o{ Announcement : publishes
    InstitutionRequest |o--o| Institution : "approved as"
```

Başvurunun durumları sırasıyla şöyle ilerler: sırada, onaylandı veya bekleme listesinde, ardından teslim edildi ya da gelmedi. Başvuru sahibi geri çekebilir, kurum dağıtımı iptal edebilir. Bir dağıtımın aşaması saklanan durumdan ve saatlerden hesaplanır (`DistributionService.GetPhase`).

## Geliştirme

Gereksinimler: .NET 10 SDK ve SQL Server (Express yeterli). Varsayılan bağlantı dizesi `appsettings.Development.json` içinde `.\SQLEXPRESS` örneğini kullanır; farklıysa kendi makinenizde `user-secrets` ile değiştirin.

İlk yönetici hesabı koddan değil ayardan oluşturulur:

```bash
cd src/YemekDestek.Web
dotnet user-secrets set "BootstrapAdmin:Phone" "5XXXXXXXXX"
dotnet user-secrets set "BootstrapAdmin:Password" "en-az-8-karakter-ve-rakam"
dotnet run --launch-profile http
```

Uygulama açılışta migration'ları uygular ve rolleri oluşturur. Yönetici hesabı yalnızca hiç yönetici yokken oluşturulur ve ilk girişte şifre değiştirmek zorunludur.

Testler:

```bash
dotnet test
```

Entegrasyon testleri SQLite bellek içi veritabanıyla çalışır, SQL Server gerektirmez. SQL Server üzerindeki eşzamanlı teslim testleri için `YEMEK_TEST_SQLSERVER` ortam değişkenini bir test sunucusuna bağlantı dizesi olarak ayarlayın. Değişken yoksa bu dört senaryo atlanır. Test hesabının veritabanı oluşturma ve silme izni olmalıdır; testler her koşuda `YemekDestekTests_` ile başlayan benzersiz bir veritabanı oluşturur ve sonunda kaldırır, bağlantı dizesindeki mevcut veritabanını kullanmaz.

GitHub Actions iş akışı (`.github/workflows/ci.yml`) pull request'lerde ve `master`/`main` dalına gönderimlerde biçim kontrolü, derleme ve test yapar. Geçici bir SQL Server servisiyle eşzamanlı teslim testleri de çalışır.

Model değiştiğinde yeni migration:

```bash
dotnet ef migrations add DegisiklikAdi --project src/YemekDestek.Web -o Data/Migrations
```

## Yayına alma

```bash
cp .env.example .env
docker compose up -d --build
```

`.env` içine veritabanı şifresini ve ilk yönetici bilgilerini yazın. Uygulama 8080 portunda HTTP dinler; Compose bu portu varsayılan olarak yalnızca `127.0.0.1` üzerinde yayınlar. HTTPS, önüne koyacağınız ters proxy'de (Nginx, Caddy, IIS vb.) sonlandırılmalıdır. `TRUSTED_PROXY_IP` değerini web konteynerinin gördüğü gerçek proxy adresine ayarlayın. Yalnızca güvenilen proxy'lerin `X-Forwarded-*` başlıkları kabul edilir. Uygulamayı ters proxy olmadan doğrudan internete açmayın.

Docker olmadan yayınlarken ayarlar ortam değişkeniyle verilir:

| Ayar | Açıklama |
|---|---|
| `ConnectionStrings__Default` | SQL Server bağlantı dizesi |
| `BootstrapAdmin__Phone`, `BootstrapAdmin__Password` | İlk yönetici (yalnızca hiç yönetici yokken kullanılır) |
| `DataProtection__KeysPath` | Oturum anahtarlarının saklanacağı kalıcı klasör. Boş kalırsa yeniden başlatmada herkesin oturumu kapanır |
| `ReverseProxy__Enabled` | Ters proxy arkasında `true` |
| `ReverseProxy__KnownProxies__0` | Güvenilen proxy'nin tam IP adresi; ek adresler için `__1`, `__2` |
| `ReverseProxy__KnownNetworks__0` | Gerekiyorsa yalnızca proxy'lere ayrılmış CIDR ağı; `0.0.0.0/0` ve `::/0` reddedilir |
| `HttpsRedirection__Enabled` | TLS proxy'de bitiyorsa `false` |
| `Database__MigrateOnStartup` | Migration'ları açılışta uygula (varsayılan `true`) |
| `RateLimits__AuthPerMinute` | Giriş ve kayıt için IP başına dakikalık istek sınırı (varsayılan 60). Yurt gibi tek IP'den çıkan ağlar için yeterince yüksek tutulmalıdır |

Sağlık kontrolü: `GET /health` veritabanı bağlantısını da denetler, bağlantı yoksa `503` döner. Yalnızca uygulama sürecini denetlemek için `GET /health/live` kullanılır. Bu uç noktalar bağlantı dizesi veya hata ayrıntısı döndürmez.

Proxy, izleme, yedekleme ve ayrı ortamda geri yükleme adımları için [işletim rehberine](docs/operations.md) bakın.

## Güvenlik ve kişisel veriler

Tüm formlar CSRF belirteciyle korunur. Giriş, kayıt ve teslim kodu sorguları hız sınırlıdır; 5 hatalı girişte hesap 15 dakika kilitlenir. Görevli sorguları her zaman oturumdaki kurum kimliğiyle sınırlanır, adresten gelen kurum bilgisi kullanılmaz. QR kod yalnızca rastgele bir anahtar taşır, kişisel veri içermez. Görevli listelerinde telefon numaraları maskelenir. Sayfalar dış kaynak yüklemez; içerik güvenlik politikası satır içi betikleri engeller.

Kişisel veri silme, hesabı anonimleştirerek yapılır: ad ve telefon silinir, dağıtım istatistikleri kimliksiz kalır. Ayarlardaki süre boyunca hareketsiz kalan hesaplar her gece otomatik anonimleştirilir. Aynı süreyi aşan denetim kayıtlarındaki IP adresleri de silinir. Anonimleştirme, açık başvuruların kapatılması, teslim kodlarının ve bildirimlerin kaldırılması, hesabın anonimleştirilmesi, oturum anahtarının yenilenmesi ve denetim kaydıyla tek veritabanı işlemi içinde tamamlanır; bir adım başarısız olursa tamamı geri alınır. Denetim kayıtları kişi adı ve telefon içermez.

## Devralacaklar için

Bu depo bir ders projesi olarak teslim edildi ve sahada henüz kullanılmadı. Devam etmek isteyen biri için bilinen sınırlar:

- Telefon numarası doğrulanmıyor. Kayıtta numaranın başvuranın kendisine ait olduğunu sistem kontrol etmiyor, bu yüzden bir kişi birden fazla numarayla hesap açabilir. Gerçek kullanımdan önce SMS ile doğrulama gerekir.
- SMS gönderimi yok. `ISmsSender` arayüzü ve ayarlardan açılan bir anahtar hazır, ama `Program.cs` içinde yalnızca hiçbir şey göndermeyen `NullSmsSender` kayıtlı. Bir sağlayıcı sınıfı yazıp onunla değiştirmek yeterli. Şifre unutulursa şu an görevli gişeden geçici şifre veriyor.
- KVKK aydınlatma metni taslak. Danışman ve iş birliği yapılan kurum tarafından onaylanmalı, metin değişirse `KvkkInfo.CurrentVersion` artırılmalı.
- Kurum izni alınmadan sahada kullanılmamalı. Teklif formunda bu en başta yazan risktir.
- Hız sınırları uygulama belleğinde tutulur; birden fazla örnek çalıştırılırsa örnekler arasında paylaşılmaz.
- Bekleme listesinde kalan biri aynı gün başka bir kuruma başvurabiliyor. Bu bilinçli bir karar, ama kurumlar bunu istemezse `ApplicationService.ApplyAsync` içindeki kural değiştirilebilir.

Mantıklı sonraki adımlar: SMS doğrulaması ve bildirimi, PWA ya da mobil uygulama, kurum türü olarak zaten tanımlı olan restoran ve hastanelerin devreye alınması, e-posta bildirimi.

Teklif formunda HTML, CSS, JavaScript ve Python öngörülmüştü; uygulama ASP.NET Core ile yazıldı. Teklifteki "gönüllü" rolü uygulamada "görevli" olarak karşılanıyor: kuruma bağlı, yalnızca kendi kurumunun başvurularını ve teslimlerini yöneten hesap.

## Proje ekibi

Danışman: Prof. Dr. Nurettin Doğan. Koordinatör: Hüseyin Berkay Kayıkçı. Ekip: Nisanur Kirşen, Doğukan Sancar, Yasincan Atıcı, Muhammed Ali Bilgin.
