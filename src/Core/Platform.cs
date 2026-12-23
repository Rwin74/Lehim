using System;
using System.Collections.Generic;

namespace Lehim
{
    /// <summary>Motorun bilgisayara dokunduğu her yer. Testlerde sahtesiyle değiştirilir.</summary>
    public interface IPlatform
    {
        /// <summary>full: işlemci, bellek ve diskler dahil. Kurulum sırasında yalnızca aygıt listesi yenilenir.</summary>
        Inventory ReadInventory(bool full);
        bool HasInternet();
        /// <summary>Pil düşükse uyarı metni, sorun yoksa boş döner.</summary>
        string PowerWarning();
        List<Candidate> SearchWindowsUpdate();
        /// <summary>Kişisel bilgisayarda "sürücüleri Windows güncellemelerine katma" ayarı açık mı?</summary>
        bool DriversExcluded();
        /// <summary>O ayarı kaldırır. Yalnızca kullanıcı düğmeye basınca çağrılır.</summary>
        bool AllowDrivers();
        List<NvidiaRelease> SearchNvidia(string gpuName, bool laptop, bool windows11);
        void Download(Candidate c, Action<double> progress);
        InstallResult Install(Candidate c);
        bool CreateRestorePoint(string name);
        /// <summary>Kurulu sürücü paketini klasöre çıkarır, INF yolunu döner; olmazsa boş.</summary>
        string ExportDriver(string infName, string folder);
        InstallResult AddDriver(string infPath);
        InstallResult RemoveDriver(string infName);
        InstallResult RestartDevice(string instanceId);
        InstallResult ReinstallDevice(string instanceId);
        InstallResult EnableDevice(string instanceId);
        void RescanDevices();
        int ExportAll(string folder);
        /// <summary>Yedekteki sürücüler: INF yolu ve desteklediği donanım kimlikleri.</summary>
        Dictionary<string, HashSet<string>> ReadBackup(string folder);
        void Wait(int milliseconds);
        List<MonitorInfo> ReadMonitors(bool laptop);
        /// <summary>Başlat menüsündeki programlar: görünen ad ve açma adresi.</summary>
        Dictionary<string, string> ReadStartMenu();
    }
}
