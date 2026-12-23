# Katkı vermek / Contributing

*English below.*

## Değişmeyen kurallar

Bunları bozan bir değişiklik kabul edilmez:

1. Sürücü yalnızca resmi kaynaktan gelir. Üçüncü taraf arşivi, ayna ya da toplu paket eklenmez.
2. Kaynağın bildirmediği sürüm numarası gösterilmez, tahmin edilmez.
3. İndirilen dosya, üreticinin imzası doğrulanmadan çalıştırılmaz.
4. Donanım yazılımı ve çalışan disk denetleyicisi kendiliğinden kurulmaz.
5. Kurum ilkesinin etrafından dolaşılmaz.
6. Kullanıcı hakkında veri toplanmaz.

## Derleme ve test

```bat
tools\build.cmd
build\Testler.exe .
```

Karar kuralları ve akışlar `tests/FakePlatform.cs` içindeki sahte bilgisayarla sınanır, gerçek sürücü kurulmaz. Yeni kural eklerken testini de ekleyin.

Kod C# 5 ile yazılır, çünkü Windows'un içindeki derleyici bunu destekler. `$"..."`, `?.` ve `nameof` kullanılamaz. Karşılığında kimsenin SDK kurması gerekmez.

| Klasör | İçerik |
|---|---|
| `src/Core` | Tarama, kurallar, kurulum, geri alma |
| `src/UI` | WPF arayüzü |
| `assets/lang` | Çeviriler |
| `assets/vendors.json` | Üretici yazılımları listesi |
| `tests` | Sahte bilgisayar ve testler |

## Dil eklemek

1. `assets/lang/en.json` dosyasını `de.json` gibi dilin iki harfli koduyla kopyalayın.
2. Sağ taraftaki metinleri çevirin. Soldaki Türkçe anahtarlara dokunmayın.
3. `{0}` gibi yer tutucuları koruyun. `tekil|çoğul` biçiminde iki hal yazabilirsiniz.
4. `build\Testler.exe .` eksik ya da bozuk çeviriyi gösterir.

## Üretici yazılımı eklemek

`assets/vendors.json` dosyasına bir satır ekleyin:

- `scope`: `pc`, `monitor` ya da `gpu`.
- `match`: bilgisayarda üreticinin Windows'a bildirdiği ad, monitörde üç harfli EDID kodu (LG için `GSM`), ekran kartında PCI üretici numarası.
- `store` ya da `url`: Microsoft Store kimliği ya da üreticinin **kendi** sitesindeki adres. İndirme siteleri kabul edilmez.
- `apps`: programın Başlat menüsündeki adı. Kurulu olup olmadığı buradan anlaşılır.
- `text`: kısa Türkçe açıklama. Çevirisini `assets/lang` dosyalarına ekleyin.

Yeni bir alan adı ekliyorsanız testteki resmi site listesine de yazın.

## Lisans

Gönderdiğiniz katkı, projenin [lisansıyla](LICENSE) yayımlanır.

---

## Rules that do not change

A change that breaks these will not be accepted:

1. Drivers come only from official sources. No third-party archives, mirrors or driver packs.
2. A version number the source did not report is never shown or guessed.
3. A downloaded file is never run before the manufacturer's signature is verified.
4. Firmware and drivers for a working disk controller are never installed automatically.
5. Organization policies are never worked around.
6. No data about the user is collected.

## Building and testing

Run `tools\build.cmd`, then `build\Testler.exe .`. Decision rules and flows are tested against the simulated computer in `tests/FakePlatform.cs`, so no real driver is installed. Add a test with every new rule.

The code uses C# 5 because that is what the compiler inside Windows supports, so `$"..."`, `?.` and `nameof` are not available. In return, nobody has to install an SDK. Comments may be in Turkish or English.

## Adding a language

1. Copy `assets/lang/en.json` to a file named with the two-letter language code, such as `de.json`.
2. Translate the text on the right. Leave the Turkish keys on the left as they are.
3. Keep placeholders such as `{0}`. You can write two forms as `singular|plural`.
4. `build\Testler.exe .` lists missing or broken translations.

## Adding a manufacturer app

Add an entry to `assets/vendors.json`:

- `scope`: `pc`, `monitor` or `gpu`.
- `match`: for a PC, the maker name reported to Windows. For a monitor, the three-letter EDID code (`GSM` for LG). For a graphics card, the PCI vendor number.
- `store` or `url`: the Microsoft Store ID or an address on the manufacturer's **own** site. Download sites are not accepted.
- `apps`: the app's name in the Start menu, used to tell whether it is installed.
- `text`: a short description in Turkish. Add its translation to the files in `assets/lang`.

If you use a new domain, add it to the list of official sites in the tests.

## License

Your contribution is published under the project's [license](LICENSE).
