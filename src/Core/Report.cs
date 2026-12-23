using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Lehim
{
    /// <summary>
    /// Sorun bildirirken herkese açık bir yere yapıştırılabilecek özet.
    /// Seri numarası, kullanıcı adı, bilgisayar adı ve ağ adresi gibi kişiye bağlanabilecek bilgiler çıkarılır.
    /// </summary>
    public static class Report
    {
        /// <summary>Türkçe Windows'ta I ile i farklı harf sayılır; desenler dile göre değişmemeli.</summary>
        const RegexOptions Any = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

        public static string Clean(string s)
        {
            s = Regex.Replace(s ?? "", @"([A-Z]:\\Users\\)[^\\\s""]+", "$1***", Any);
            // Aygıt yolu üç parçadır: SINIF\DONANIM\ÖRNEK. Son parça çoğu zaman seri numarasıdır.
            s = Regex.Replace(s, @"\b((?:PCI|USB|USBSTOR|USBPRINT|HID|HDAUDIO|INTELAUDIO|BTH|BTHENUM|BTHLE|BTHLEDEVICE|SCSI|STORAGE|SWD|DISPLAY|ACPI|UEFI|ROOT|SWC|SW)\\[^\\\s""]+)\\[^\s""|]+", "$1\\***", Any);
            s = Regex.Replace(s, @"\bS-1-5-21(?:-\d+)+", "S-1-5-21-***");
            s = Regex.Replace(s, @"\b[0-9A-F]{2}(?:[:-][0-9A-F]{2}){5}\b", "**:**", Any);
            string[] names = { Environment.UserName, Environment.MachineName };
            foreach (string n in names) if (n.Length > 2) s = Regex.Replace(s, @"\b" + Regex.Escape(n) + @"\b", "***", Any);
            return s;
        }

        public static string Build(Engine e)
        {
            StringBuilder b = new StringBuilder();
            Inventory v = e.Inventory;
            b.AppendLine("Lehim " + Setup.Version + ", " + L.Code);
            if (v != null)
            {
                b.AppendLine(v.Title + ", " + v.Os);
                b.AppendLine("BIOS " + v.Bios + ", " + v.Cpu);
                b.AppendLine(v.Devices.Count + " aygıt / devices");
                foreach (Device d in v.Devices.Where(x => x.State != DeviceState.Ok))
                    b.AppendLine("- [" + d.ProblemCode + "] " + d.Name + " | " + d.ClassName + " | " + d.DriverVersion + " | " + d.InfName + " | " + d.Ids.FirstOrDefault());
            }
            if (e.SearchError != null) b.AppendLine("! " + e.SearchError.Message);
            foreach (Candidate c in e.Candidates)
                b.AppendLine("* " + c.Decision + " | " + c.Title + " | " + c.DriverClass + " | " + c.InstalledVersion + " > " + c.ShownVersion + " | " + c.Reason);
            b.AppendLine("---");
            try { foreach (string l in File.ReadAllLines(e.Store.LogPath, Encoding.UTF8).Reverse().Take(120).Reverse()) b.AppendLine(l); }
            catch (IOException) { }
            return Clean(b.ToString());
        }
    }
}
