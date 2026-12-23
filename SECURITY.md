# Güvenlik / Security

Lehim yönetici yetkisiyle çalışır, bu yüzden güvenlik açıkları ciddiye alınır. Açığı herkese açık bir kayıt yerine deponun **Security > Report a vulnerability** sayfasından bildirin. Yalnızca en son sürüm desteklenir.

Lehim runs with administrator rights, so security problems are taken seriously. Report them privately through **Security > Report a vulnerability** on this repository, not in a public issue. Only the latest version is supported.

## Alınan önlemler / Safeguards

- NVIDIA dosyası yalnızca `https` ile `*.download.nvidia.com` adresinden iner; Authenticode imzası ve imzalayan adı doğrulanmadan çalışmaz. / NVIDIA files are fetched only over `https` from `*.download.nvidia.com` and run only after the Authenticode signature and signer name are verified.
- Windows Update sürücülerini Windows'un kendi kurucusu doğrular ve kurar. / Windows Update drivers are verified and installed by Windows itself.
- Program ve verileri yalnızca yöneticilerin yazabildiği klasörlerde durur. / The program and its data live in folders only administrators can write to.
- Lehim kendini güncellemez, yalnızca haber verir. / Lehim never updates itself, it only notifies.
