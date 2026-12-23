using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Security;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using Microsoft.Win32;

namespace Lehim
{
    /// <summary>Programın bilgisayara yerleşmesi, açılış görevi ve kaldırılması.</summary>
    public static class Setup
    {
        const string TaskName = "Lehim";
        const string UninstallKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\Lehim";

        public static string InstallDir { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Lehim"); } }
        public static string InstalledExe { get { return Path.Combine(InstallDir, "Lehim.exe"); } }
        public static string DataDir { get { return Path.Combine(InstallDir, "veri"); } }
        public static string ThisExe { get { return Assembly.GetEntryAssembly().Location; } }
        public static bool IsInstalled { get { return File.Exists(InstalledExe); } }
        public static bool RunningInstalled { get { return string.Equals(Path.GetFullPath(ThisExe), Path.GetFullPath(InstalledExe), StringComparison.OrdinalIgnoreCase); } }

        /// <summary>Klasör Windows'un kurulu olduğu diskteyse format sırasında silinir.</summary>
        public static bool OnSystemDrive(string folder)
        {
            try
            {
                return string.Equals(Path.GetPathRoot(Path.GetFullPath(folder)), Path.GetPathRoot(Environment.GetFolderPath(Environment.SpecialFolder.System)), StringComparison.OrdinalIgnoreCase);
            }
            catch (Exception) { return false; }
        }

        public static string UserAgent { get { return "Lehim/" + Version; } }
        public static string Version { get { return Assembly.GetExecutingAssembly().GetName().Version.ToString(3); } }

        /// <summary>
        /// Yönetici yetkisiyle kullanılan klasör: yalnızca yöneticiler yazabilir, böylece
        /// sıradan bir program Lehim'in çalıştıracağı dosyaları değiştiremez.
        /// </summary>
        public static string SecureFolder(string dir)
        {
            Directory.CreateDirectory(dir);
            DirectorySecurity ds = new DirectorySecurity();
            SecurityIdentifier admins = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);
            ds.SetAccessRuleProtection(true, false);
            const InheritanceFlags all = InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit;
            ds.AddAccessRule(new FileSystemAccessRule(admins, FileSystemRights.FullControl, all, PropagationFlags.None, AccessControlType.Allow));
            ds.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null), FileSystemRights.FullControl, all, PropagationFlags.None, AccessControlType.Allow));
            ds.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null), FileSystemRights.ReadAndExecute, all, PropagationFlags.None, AccessControlType.Allow));
            ds.SetOwner(admins);
            Directory.SetAccessControl(dir, ds);
            return dir;
        }

        /// <summary>startup ve repair: kurulum ekranındaki seçimler; kurulum yenilenirken boş gelir, eski ayar korunur.</summary>
        public static void Install(Store store, string folder, bool? startup, bool? repair, string language)
        {
            // Program Files yalnızca yöneticilerce yazılabilir; yetkili açılış görevi için bu şart.
            Directory.CreateDirectory(InstallDir);
            if (!RunningInstalled) File.Copy(ThisExe, InstalledExe, true);
            if (startup.HasValue) store.Settings.CheckAtStartup = startup.Value;
            if (repair.HasValue) store.Settings.AutoRepair = repair.Value;
            if (language.Length > 0) store.Settings.Language = language;
            if (Engine.HasBackup(folder)) store.Settings.BackupFolder = folder;
            store.State.Welcomed = true;
            store.Save();
            SetStartup(store.Settings.CheckAtStartup);
            foreach (Environment.SpecialFolder where in new[] { Environment.SpecialFolder.CommonPrograms, Environment.SpecialFolder.CommonDesktopDirectory })
            {
                try { Shortcut(Path.Combine(Environment.GetFolderPath(where), "Lehim.lnk")); }
                catch (Exception x) { store.Log("Kısayol oluşturulamadı: " + x.Message); } // kısayol olmasa da program çalışır
            }
            using (RegistryKey root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
            using (RegistryKey k = root.CreateSubKey(UninstallKey))
            {
                k.SetValue("DisplayName", "Lehim");
                k.SetValue("DisplayVersion", Version);
                k.SetValue("Publisher", "Lehim");
                if (Repo.Path.Length > 0) k.SetValue("URLInfoAbout", "https://github.com/" + Repo.Path);
                k.SetValue("DisplayIcon", InstalledExe);
                k.SetValue("InstallLocation", InstallDir);
                k.SetValue("UninstallString", "\"" + InstalledExe + "\" --kaldir");
                k.SetValue("NoModify", 1, RegistryValueKind.DWord);
                k.SetValue("NoRepair", 1, RegistryValueKind.DWord);
            }
            store.AddHistory("bilgi", L.T("Lehim bu bilgisayara kuruldu"), InstallDir);
            store.Save();
        }

        static void Shortcut(string path)
        {
            object shell = Com.Create("WScript.Shell");
            object s = Com.Call(shell, "CreateShortcut", path);
            Com.Set(s, "TargetPath", InstalledExe);
            Com.Set(s, "WorkingDirectory", InstallDir);
            Com.Set(s, "Description", L.T("Sürücüleri tarar, eksikleri tamamlar, hatalı aygıtları düzeltir"));
            Com.Call(s, "Save");
        }

        public static string TaskXml(string exe, string sid)
        {
            return "<?xml version=\"1.0\" encoding=\"UTF-16\"?>\r\n"
                + "<Task version=\"1.2\" xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\">\r\n"
                + "  <RegistrationInfo><Description>" + SecurityElement.Escape(L.T("Lehim: açılışta donanımı ve sürücüleri denetler.")) + "</Description></RegistrationInfo>\r\n"
                + "  <Triggers><LogonTrigger><Enabled>true</Enabled><UserId>" + SecurityElement.Escape(sid) + "</UserId><Delay>PT1M</Delay></LogonTrigger></Triggers>\r\n"
                + "  <Principals><Principal id=\"Author\"><UserId>" + SecurityElement.Escape(sid) + "</UserId><LogonType>InteractiveToken</LogonType><RunLevel>HighestAvailable</RunLevel></Principal></Principals>\r\n"
                + "  <Settings><MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy><DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>"
                + "<StopIfGoingOnBatteries>false</StopIfGoingOnBatteries><StartWhenAvailable>true</StartWhenAvailable><Enabled>true</Enabled>"
                + "<ExecutionTimeLimit>PT3H</ExecutionTimeLimit><Priority>7</Priority></Settings>\r\n"
                + "  <Actions Context=\"Author\"><Exec><Command>" + SecurityElement.Escape(exe) + "</Command><Arguments>--acilis</Arguments></Exec></Actions>\r\n"
                + "</Task>\r\n";
        }

        public static void SetStartup(bool on)
        {
            string tool = Proc.System32("schtasks.exe");
            if (!on) { Proc.Run(tool, "/Delete /TN " + TaskName + " /F", 30000); return; }
            string xml = Path.Combine(DataDir, "gorev.xml");
            Directory.CreateDirectory(DataDir);
            File.WriteAllText(xml, TaskXml(InstalledExe, WindowsIdentity.GetCurrent().User.Value), Encoding.Unicode);
            ProcResult r = Proc.Run(tool, "/Create /TN " + TaskName + " /XML \"" + xml + "\" /F", 30000);
            File.Delete(xml);
            if (r.Code != 0) throw new UserError(L.F("Açılış görevi oluşturulamadı: {0}", r.Output.Trim()));
        }

        public static void Uninstall()
        {
            SetStartup(false);
            foreach (string f in new[] { Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms), "Lehim.lnk"), Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory), "Lehim.lnk") })
                if (File.Exists(f)) File.Delete(f);
            using (RegistryKey root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64)) root.DeleteSubKeyTree(UninstallKey, false);
            // Çalışan exe kendini silemez; kapanınca klasörü komut satırı temizler.
            Process.Start(new ProcessStartInfo(Proc.System32("cmd.exe"), "/c ping -n 4 127.0.0.1 >nul & rmdir /s /q \"" + InstallDir + "\"") { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Path.GetTempPath() });
        }

        /// <summary>Kullanıcının açık isteğiyle kapalı Windows Update hizmetini yeniden kullanılabilir yapar.</summary>
        public static bool EnableWindowsUpdate()
        {
            string sc = Proc.System32("sc.exe");
            Proc.Run(sc, "config wuauserv start= demand", 30000);
            Proc.Run(sc, "start wuauserv", 60000);
            return Proc.Run(sc, "query wuauserv", 30000).Code == 0;
        }

        public static string SupportUrl(Inventory inv)
        {
            string m = (inv.PcMaker + " " + inv.Board).ToLowerInvariant();
            if (m.Contains("asus")) return L.Code == "tr" ? "https://www.asus.com/tr/support/" : "https://www.asus.com/support/";
            if (m.Contains("micro-star") || m.Contains("msi")) return "https://www.msi.com/support";
            if (m.Contains("gigabyte") || m.Contains("aorus")) return "https://www.gigabyte.com/Support";
            if (m.Contains("asrock")) return "https://www.asrock.com/support/index.asp";
            if (m.Contains("dell") || m.Contains("alienware")) return "https://www.dell.com/support";
            if (m.Contains("hewlett") || m.StartsWith("hp ")) return "https://support.hp.com/drivers";
            if (m.Contains("lenovo")) return "https://support.lenovo.com";
            if (m.Contains("acer")) return "https://www.acer.com/support";
            return "https://www.google.com/search?q=" + Uri.EscapeDataString(L.F("{0} resmi sürücü indirme", inv.Title));
        }

        /// <summary>
        /// Lehim yönetici yetkisiyle çalışır; tarayıcı, Store ya da başka bir program bu yetkiyi devralmasın diye
        /// adresler doğrudan değil, kullanıcının kendi masaüstü üzerinden açılır.
        /// </summary>
        public static void Open(string target)
        {
            bool address = target.StartsWith("https://", StringComparison.Ordinal) || target.StartsWith("ms-", StringComparison.Ordinal) || target.StartsWith("shell:", StringComparison.Ordinal);
            if (!address) { Process.Start(new ProcessStartInfo(target) { UseShellExecute = true }); return; }
            if (target.IndexOf('"') >= 0) throw new ArgumentException("Geçersiz adres");
            Process.Start(new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"), "\"" + target + "\"") { UseShellExecute = false });
        }
    }
}
