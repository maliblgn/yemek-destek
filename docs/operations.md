# İşletim ve yedekleme

Bu uygulama SQL Server verilerini ve oturum şifreleme anahtarlarını kalıcı olarak saklar. Canlıya geçerken veritabanı yedeği ile geri yükleme provası ayrı bir test ortamında doğrulanmalıdır.

## Erişim ve HTTPS

Compose dosyası web portunu varsayılan olarak `127.0.0.1:8080` üzerinde yayınlar. Host üzerinde çalışan Nginx, Caddy veya IIS bu adrese yönlendirebilir. İnternete yalnızca HTTPS proxy portunu açın. `TRUSTED_PROXY_IP`, proxy'nin web konteyneri tarafından görülen adresidir; ağ geçidi üzerinden erişimde hostun dış IP adresinden farklı olabilir. Varsayılan güven listesi yalnızca loopback adreslerini içerir. Tüm adresleri güvenilir sayan bir ağ tanımlamayın.

Proxy, istemciden gelen yönlendirme başlıklarını güvenilir değerlerle değiştirmelidir. Kullanıcıdan alınan `X-Forwarded-For` değerini doğrudan kopyalamayın. Tek proxy için Nginx konum bloğu örneği:

```nginx
location / {
    proxy_pass http://127.0.0.1:8080;
    proxy_set_header Host $host;
    proxy_set_header X-Forwarded-Proto $scheme;
    proxy_set_header X-Forwarded-For $remote_addr;
}
```

Bu blok, alan adınıza ve geçerli TLS sertifikanıza göre hazırlanmış HTTPS sunucu yapılandırmasının içine konur; kendi başına TLS kurulumu yapmaz. Ayrı bir proxy konteyneri kullanılıyorsa özel ağ düzenini ayrıca hazırlayın; yukarıdaki host adresi bu kurulum için geçerli değildir.

## İzleme

- `/health`: Veritabanı bağlantısı dahil hazır olma kontrolü. Sağlıklıysa `200`, bağlantı kesilmişse `503` döner. Dış izleme bu adresi kullanabilir.
- `/health/live`: Veritabanı kesilse de uygulama cevap veriyorsa `200` döner. Sürecin çalışmasını izlemek için kullanılır.
- SQL Server disk alanını, başarısız girişleri, uygulama hatalarını ve son başarılı yedek zamanını izleyin.

## Yedekleme

1. SQL Server'ın yazabildiği, web üzerinden erişilmeyen bir yedek klasörü hazırlayın. Örneğin konteynerde `/var/opt/mssql/backup` klasörüne ayrılmış bir disk bağlanabilir. Bu klasörün içeriğini ayrıca sunucu dışına kopyalayın; aynı diskteki kopya disk arızasına karşı korumaz.
2. Kurumun veri kaybı toleransına göre bir zamanlama belirleyin. Başlangıç için günlük tam yedek kullanılabilir; daha kısa tolerans için SQL Server kurtarma modeli ve günlük yedekleri ayrıca planlanmalıdır. SQL Server Express'te SQL Server Agent zamanlaması yerine işletim sistemi zamanlayıcısı kullanın.
3. Her yedek için benzersiz dosya adı verin. Aşağıdaki örnekteki tarihi her çalıştırmada değiştirin. SQL Server bağlantısı üzerinden çalıştırılır:

```sql
BACKUP DATABASE [YemekDestek]
TO DISK = N'/var/opt/mssql/backup/YemekDestek_20261115.bak'
WITH COPY_ONLY, CHECKSUM;

RESTORE VERIFYONLY
FROM DISK = N'/var/opt/mssql/backup/YemekDestek_20261115.bak'
WITH CHECKSUM;
```

Windows SQL Server için dosya yolunu SQL Server hizmetinin yazabildiği bir Windows yoluyla değiştirin. Komutları çalıştıran hesabın yedekleme yetkisi bulunmalıdır. Örnek, zamanlama veya uzak kopyalama yapmaz.

4. Data Protection anahtarlarını içeren `keys` diskini de korumalı yedekleyin. Bu anahtarlar oturum çerezlerini çözebilir; yalnızca yetkili işletim personeli erişebilmelidir. `.env` dosyasını ve gerekli sunucu ayarlarını kod deposundan ayrı, erişimi sınırlı bir yerde saklayın.
5. Yedeklerin saklama süresini kurumun kişisel veri saklama politikasıyla eşleştirin. Uygulamada hesap anonimleştirilmesi eski yedek dosyalarını değiştirmez.

## Geri yükleme provası

1. Canlıdan ayrı SQL Server ve uygulama ortamı hazırlayın; canlı bağlantı dizesini kullanmayın.
2. Yedeği bu ortama kopyalayın. `RESTORE FILELISTONLY` ile mantıksal dosya adlarını öğrenin; SQL Server araçlarıyla farklı bir veritabanı adına, bu ortama ait veri dosyalarına geri yükleyin. Canlı veritabanı üzerinde `WITH REPLACE` kullanmayın.
3. Test uygulamasını geri yüklenen veritabanına bağlayın. Zamanlayıcıyı ve dış bildirimleri test boyunca kapatın. Hesaplarda veya başvurularda deneme yaparken gerçek kişisel veriye erişimi sınırlayın.
4. `/health`, yönetici erişimi, kurumlar, geçmiş dağıtım sayıları ve temel raporları kontrol edin. Paketlerin tekrar teslim edilmediğini doğrulayın.
5. Prova tarihini, yedek tarihini, geri yükleme süresini, kontrolleri ve sonucu kurumun işletim kaydına yazın. `VERIFYONLY` başarılı olması gerçek geri yükleme provası yerine geçmez.

## Güncelleme

Güncellemeden önce geri yüklenebilir yedek alın ve migration'ları test ortamında deneyin. Bu uygulama varsayılan olarak açılışta migration uygular. Birden fazla örnekli kurulumda migration'ı bir kez kontrollü çalıştırıp uygulama örneklerinde `Database__MigrateOnStartup=false` kullanın. Önceki uygulama sürümüne dönmenin veritabanı şemasını otomatik geri almadığını dikkate alın.
