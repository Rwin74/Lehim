# Lehim

[Türkçe](README.md) | **English**

A free driver tool for Windows with public source code. It finds missing, failing and outdated drivers, installs them from official sources, and rolls back the ones that cause trouble. (*Lehim* is Turkish for solder.)

![Lehim overview screen with sample data](docs/overview.png)

## Why another one?

Many driver tools install packages from unclear sources or show "updates" that do not really exist. Lehim follows fixed rules:

- **Official sources only.** Drivers come from Windows Update and NVIDIA's own server. An NVIDIA file is never run until its digital signature is verified.
- **No invented versions.** Every number on screen is the one the source reported. If the source gave none, the date is shown instead.
- **Settled, not just newest.** A new version is not selected automatically until it has been out for 14 days. You can change this.
- **A way back.** A restore point is requested and the driver about to change is saved before every operation. If a new driver breaks a device, the old one returns. You can also roll back by hand.
- **No ads, no account, no data collection.**

## Download and use

1. Get `Lehim.zip` from the [Releases](../../releases) page and extract it.
2. Open `Lehim.exe`. It asks for administrator rights because installing drivers requires them.
3. **Try without installing** only scans. **Install and start** puts the program on the computer and, if you want, checks at every startup.

The program is not digitally signed yet. If Windows says it "protected your PC", choose **More info**, then **Run anyway**. You can compare the file with the SHA-256 value on the release page.

**Requires:** Windows 10 version 2004 (build 19041) or later, or Windows 11, 64-bit. Nothing else to install.

## How it decides

| Situation | What it does |
|---|---|
| Device has no driver or reports an error | Selects a suitable driver, with no waiting period |
| Newer than installed and the waiting period is over | Selects it |
| Just released | Lists it, does not select it |
| Beta | Skips it |
| BIOS and firmware | Lists it, never installs unless you tick it |
| Disk controller that is working | Lists it, never installs unless you tick it |
| Driver from a different manufacturer | Lists it, never installs unless you tick it |
| Rolled back before, or failed twice | Never selects it automatically again |
| PC whose updates are managed by an organization | Does not search, and does not work around the policy |
| Personal PC with Windows driver updates turned off | Searches, and leaves the setting alone unless you ask |

![Drivers page: every row shows the version, source, date and the reason it was chosen](docs/drivers.png)

All the rules live in one file: [`src/Core/Policy.cs`](src/Core/Policy.cs).

## Backup and reinstalling Windows

The **Backup** page copies the manufacturers' drivers and Lehim itself to a USB drive. After reinstalling Windows, open `Lehim.exe` from the drive: missing drivers are restored without internet, and the rest is downloaded once you are connected.

## Manufacturer apps

Some things can only be done with the manufacturer's own app: BIOS updates, battery and fan settings, monitor firmware. The **Manufacturer apps** page recognizes the brand of your PC, monitor and graphics card, shows that brand's official app and checks whether it is installed. It also tells you when a monitor runs slower than it could.

![Manufacturer apps page with sample data](docs/apps.png)

Lehim does not install these apps itself. It opens Microsoft Store or the manufacturer's page.

- **PC:** Lenovo, ASUS, MSI, HP, Dell, Acer, GIGABYTE
- **Monitor:** Lenovo, Dell, LG, Samsung, ASUS, Acer, GIGABYTE, AOC, BenQ
- **Graphics card:** NVIDIA, AMD, Intel

The list is in [`assets/vendors.json`](assets/vendors.json). If your brand is missing, see [how to add it](CONTRIBUTING.md).

## Privacy

Lehim collects no information about you. It connects to:

- Windows Update and `msftconnecttest.com` (to check for internet access)
- `nvidia.com` and `geforce.com`, only on computers with an NVIDIA card. The card's model number is sent.
- `api.github.com`, once a day, to see if there is a new Lehim version. You can turn this off.

"Copy problem report" removes serial numbers, your user name and the computer name. No report is ever sent on its own.

## Current status

This is a young project. Scanning and installing one small driver from Windows Update have been tried on a real laptop. NVIDIA installs, automatic rollback and offline installs have only been tested against a simulated computer so far. Make a backup before using it on a computer you depend on. [Telling us how it went](../../issues) helps a lot.

Known limits:

- AMD and Intel graphics drivers are limited to the version on Windows Update. The manufacturer's page may have a newer one.
- It does not update the BIOS or monitor firmware itself, it points you to the manufacturer's app.
- Monitor and installed app detection is new and has not been tried on a real computer yet.

## Building from source

You need nothing but Windows. The program is built with the compiler that ships with it:

```bat
tools\build.cmd
build\Testler.exe .
```

See [CONTRIBUTING.md](CONTRIBUTING.md) to contribute or add a language.

## License

**You may use, change and share it. You may not sell it.** Lehim is distributed under the [MIT License with the Commons Clause](LICENSE). You can use it for free at home, at school or at work. You may not charge for Lehim, or for a product or service whose value comes entirely or substantially from it. The text in [LICENSE](LICENSE) is what counts.

Because of the ban on selling, this license does not meet the Open Source Initiative's definition of open source. The accurate term is source-available.

There is no warranty. The typeface is [Barlow](https://github.com/jpt/barlow), under the [SIL Open Font License](assets/fonts/OFL.txt).

NVIDIA, Intel, AMD, Microsoft and other names are trademarks of their owners. Lehim is not affiliated with these companies.
