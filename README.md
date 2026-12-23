# Lehim

**Türkçe** | [English](README.en.md)

Windows için ücretsiz, kaynak kodu herkese açık sürücü aracı. Eksik, hatalı ve eskimiş sürücüleri bulur, resmi kaynaklardan kurar, sorun çıkaranı geri alır.

![Lehim genel bakış ekranı, örnek verilerle](docs/genel-bakis.png)

## Neden bir tane daha?

Sürücü programlarının çoğu kaynağı belirsiz paketler kurar ya da gerçekte var olmayan "güncellemeler" gösterir. Lehim'in kuralları baştan bellidir:

- **Yalnızca resmi kaynak.** Sürücüler Windows Update'ten ve NVIDIA'nın kendi sunucusundan gelir. NVIDIA dosyasının dijital imzası doğrulanmadan çalıştırılmaz.
- **Uydurma sürüm yok.** Ekrandaki her numara kaynağın bildirdiği numaradır. Kaynak bildirmediyse numara yerine tarih yazar.
- **En yeni değil, oturmuş olan.** Yeni çıkan sürüm 14 gün geçmeden kendiliğinden seçilmez. Süre ayarlanabilir.
- **Geri dönüş var.** Her işlemden önce geri yükleme noktası istenir ve değişecek sürücü saklanır. Yeni sürücü bir aygıtı bozarsa eskisine dönülür, isterseniz elle de geri alırsınız.
- **Reklam, hesap, veri toplama yok.**

## İndir ve kullan

1. [Sürümler](../../releases) sayfasından `Lehim.zip` dosyasını indirin ve çıkarın.
2. `Lehim.exe` dosyasını açın. Yönetici izni ister, çünkü sürücü kurmak bunu gerektirir.
3. **Kurmadan dene** yalnızca tarar. **Kur ve başlat** programı bilgisayara yerleştirir ve isterseniz her açılışta denetler.

Program henüz dijital imzalı değil. Windows "bilgisayarınızı korudu" derse **Ek bilgi**, sonra **Yine de çalıştır** seçeneğini kullanın. İndirdiğiniz dosyayı sürüm sayfasındaki SHA-256 değeriyle karşılaştırabilirsiniz.

**Gereken:** Windows 10 sürüm 2004 (derleme 19041) ve sonrası ya da Windows 11, 64 bit. Ek kurulum gerekmez.

## Nasıl karar verir?

| Durum | Ne yapar |
|---|---|
| Aygıtın sürücüsü yok ya da hata veriyor | Uygun sürücüyü seçer, bekleme süresi uygulamaz |
| Kurulu sürümden yeni ve bekleme süresi dolmuş | Seçer |
| Yeni yayımlanmış | Listeler, seçmez |
| Beta | Eler |
| BIOS ve donanım yazılımı | Listeler, siz işaretlemeden kurmaz |
| Çalışan disk denetleyicisi | Listeler, siz işaretlemeden kurmaz |
| Başka üreticinin sürücüsü | Listeler, siz işaretlemeden kurmaz |
| Daha önce geri alınmış ya da iki kez kurulamamış | Bir daha kendiliğinden seçmez |
| Güncellemelerini bir kurumun yönettiği PC | Arama yapmaz, kurumun ilkesinin etrafından dolaşmaz |
| Windows'un sürücü güncellemesi kapatılmış kişisel PC | Arar, ayara siz istemeden dokunmaz |

![Sürücüler sayfası: her satırda sürüm, kaynak, tarih ve seçilme nedeni yazar](docs/suruculer.png)

Kuralların tamamı tek dosyada: [`src/Core/Policy.cs`](src/Core/Policy.cs).

## Yedek ve Windows'u yeniden kurmak

**Yedek** sayfası üreticilerin sürücülerini ve Lehim'in kendisini bir USB belleğe kopyalar. Windows'u yeniden kurduktan sonra bellekteki `Lehim.exe` dosyasını açın: eksikler internet olmadan yedekten tamamlanır, bağlantı gelince gerisi indirilir.

## Üretici yazılımları

Bazı işler yalnızca üreticinin kendi programıyla yapılır: BIOS güncellemesi, pil ve fan ayarları, monitörün donanım yazılımı. **Üretici yazılımları** sayfası bilgisayarınızın, monitörünüzün ve ekran kartınızın markasını tanır, o markanın resmi programını gösterir ve kurulu olup olmadığına bakar. Monitör desteklediğinden düşük bir hızda çalışıyorsa onu da söyler.

![Üretici yazılımları sayfası, örnek verilerle](docs/yazilimlar.png)

Lehim bu programları kendisi kurmaz, Microsoft Store'u ya da üreticinin sayfasını açar.

- **Bilgisayar:** Lenovo, ASUS, MSI, HP, Dell, Acer, GIGABYTE
- **Monitör:** Lenovo, Dell, LG, Samsung, ASUS, Acer, GIGABYTE, AOC, BenQ
- **Ekran kartı:** NVIDIA, AMD, Intel

Liste [`assets/vendors.json`](assets/vendors.json) dosyasında. Markanız yoksa [nasıl ekleneceği](CONTRIBUTING.md) yazıyor.

## Gizlilik

Lehim hakkınızda bilgi toplamaz. Bağlandığı yerler:

- Windows Update ve `msftconnecttest.com` (internet var mı denetimi)
- `nvidia.com` ve `geforce.com`, yalnızca NVIDIA kartı olan bilgisayarlarda. Kartın model numarası gönderilir.
- `api.github.com`, günde bir kez yeni Lehim sürümü var mı diye. Ayarlardan kapatılır.

"Sorun raporunu kopyala" düğmesi seri numaralarını, kullanıcı adını ve bilgisayar adını çıkarır. Hiçbir rapor kendiliğinden gönderilmez.

## Şu anki durum

Proje yeni. Tarama ve Windows Update'ten küçük bir sürücü kurulumu gerçek bir dizüstünde denendi. NVIDIA kurulumu, otomatik geri alma ve internetsiz kurulum şimdilik yalnızca sahte bir bilgisayarla sınandı. Önemli bir bilgisayarda kullanmadan önce yedek alın. Deneyiminizi [bildirirseniz](../../issues) çok yardımcı olur.

Bilinen sınırlar:

- AMD ve Intel ekran sürücüleri Windows Update'teki sürümle sınırlıdır. Üreticinin sayfasındaki daha yeni olabilir.
- BIOS'u ve monitörün donanım yazılımını kendisi güncellemez, üreticinin programına yönlendirir.
- Monitör ve kurulu program tanıma yeni eklendi, henüz gerçek bir bilgisayarda denenmedi.

## Kaynaktan derlemek

Windows dışında hiçbir şey gerekmez, program Windows'un içindeki derleyiciyle derlenir:

```bat
tools\build.cmd
build\Testler.exe .
```

Katkı vermek ya da yeni bir dil eklemek için [CONTRIBUTING.md](CONTRIBUTING.md) dosyasına bakın.

## Lisans

**Kullanmak, değiştirmek ve paylaşmak serbest, satmak yasak.** Lehim, [MIT lisansı ve Commons Clause satış yasağı](LICENSE) ile dağıtılır. Kendi bilgisayarınızda, okulda ya da iş yerinde ücretsiz kullanabilirsiniz. Lehim'i ya da değerini esas olarak Lehim'den alan bir ürünü veya hizmeti ücretle sunamazsınız. Bağlayıcı olan [LICENSE](LICENSE) dosyasındaki İngilizce metindir.

Satış yasağı yüzünden bu lisans, Open Source Initiative'in "açık kaynak" tanımına girmez. Doğru adı "kaynağı görülebilir" (source-available) yazılımdır.

Hiçbir garanti verilmez. Yazı tipi [Barlow](https://github.com/jpt/barlow), [SIL Open Font License](assets/fonts/OFL.txt) ile dağıtılır.

NVIDIA, Intel, AMD, Microsoft ve diğer adlar sahiplerinin markasıdır. Lehim bu şirketlerle bağlantılı değildir.
