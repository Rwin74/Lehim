# Değişiklikler / Changelog

## 1.2.1

- Düzeltme: Windows'un sürücü güncellemesi kapatılmış kişisel bilgisayarda Lehim hiç arama yapmıyordu. Artık yalnızca bir kurumun yönettiği bilgisayarda durur. / Fixed: Lehim refused to search on personal computers where Windows driver updates were turned off. It now stops only on computers managed by an organization.
- Düzeltme: tarama sürerken açılan Sürücüler ve Donanım sayfaları tarama bitince yenileniyor. / Fixed: the Drivers and Hardware pages now refresh when a scan finishes.

## 1.2.0

- Üretici yazılımları sayfası: bilgisayarın, monitörün ve ekran kartının markasını tanır, o markanın resmi programını gösterir, kurulu mu bakar. / Manufacturer apps page: recognizes the brand of the PC, monitor and graphics card, shows that brand's official app and whether it is installed.
- Monitör desteklediği yenileme hızının altında çalışıyorsa haber verir. / Tells you when a monitor runs below the refresh rate it supports.
- Bağlantılar artık yönetici yetkisi devredilmeden açılır. / Links now open without passing on administrator rights.

## 1.1.2

Herkese açık ilk sürüm. / First public release.

- Satışı yasaklayan lisans: MIT ve Commons Clause. / License that bans selling: MIT with the Commons Clause.

- Türkçe ve İngilizce arayüz. / Turkish and English interface.
- Donanım araması sayfadan çıkınca temizlenir; silme düğmesi ve Esc eklendi. / Hardware search clears when you leave the page; clear button and Esc added.
- Türkçe Windows'ta I ve i harfi yüzünden kaçan arama sonuçları, yedekteki sürücüler ve rapordaki seri numaraları düzeltildi. / Fixed letter-case matching on Turkish Windows in search, driver backups and problem reports.
- Lehim'in kurduğu sürücüyü Geçmiş sayfasından geri alma. / Roll back a driver Lehim installed from the History page.
- İstenmeyen sürümü gizleme. / Hide a version you do not want.
- Sormadan onarım artık varsayılan olarak kapalı, kurulumda sorulur. / Unattended repair is off by default and asked about during install.
- Güncellemeleri kurumun yönettiği bilgisayarda ilkeye uyar. / Respects update policies on managed computers.
- Kişisel bilgilerden arındırılmış sorun raporu. / Problem report with personal details removed.
- Yedek sayfası genel kullanıma uyarlandı. / Backup page reworked for general use.
