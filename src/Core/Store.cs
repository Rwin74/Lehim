using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

namespace Lehim
{
    public sealed class Settings
    {
        public bool CheckAtStartup = true;
        /// <summary>Kurulum ekranında açıkça sorulur; kendiliğinden açılmaz.</summary>
        public bool AutoRepair = false;
        public bool AutoUpdate = false;
        public bool RestorePoint = true;
        public int WaitDays = 14;
        public string BackupFolder = "";
        /// <summary>Boş: Windows'un dili.</summary>
        public string Language = "";
        public bool ToolUpdates = true;
    }

    public sealed class HistoryItem
    {
        public string Time = "";   // ISO 8601
        public string Kind = "";   // kuruldu, onarildi, gerialindi, basarisiz, yedek, bilgi
        public string Title = "";
        public string Detail = "";
        // Geri alma bilgisi: yalnızca Lehim'in kurduğu aygıt sürücülerinde dolu olur.
        public string DeviceId = "", Key = "", OldInfPath = "", OldInfName = "", NewInfName = "";
        public bool Undone;
        public bool CanUndo
        {
            get
            {
                if (Kind != "kuruldu" || Undone || DeviceId.Length == 0) return false;
                return !OldInfName.StartsWith("oem", StringComparison.OrdinalIgnoreCase) || (OldInfPath.Length > 0 && File.Exists(OldInfPath));
            }
        }
        public DateTime When { get { DateTime d; return DateTime.TryParse(Time, null, System.Globalization.DateTimeStyles.RoundtripKind, out d) ? d : DateTime.MinValue; } }
    }

    /// <summary>Yeniden başlatma bekleyen kurulum. Sonraki açılışta aygıt bozulduysa eski sürücüye dönülür.</summary>
    public sealed class PendingCheck
    {
        public string DeviceId = "", DeviceName = "", Key = "", Title = "", OldInfPath = "", OldInfName = "";
    }

    public sealed class State
    {
        public List<string> Installed = new List<string>();
        public List<string> RolledBack = new List<string>();
        public List<string> Ignored = new List<string>();
        public Dictionary<string, int> Failures = new Dictionary<string, int>();
        public List<HistoryItem> History = new List<HistoryItem>();
        public List<PendingCheck> Pending = new List<PendingCheck>();
        public string LastSearch = "";
        public string LastToolCheck = "", NewVersion = "", NewVersionUrl = "";
        public string LastNotice = "";
        public bool Welcomed = false;
    }

    /// <summary>Ayarlar, geçmiş ve günlük. Hepsi programın kendi klasöründe düz metin olarak durur.</summary>
    public sealed class Store
    {
        readonly string _dir;
        readonly object _lock = new object();
        public Settings Settings = new Settings();
        public State State = new State();

        public Store(string dir)
        {
            _dir = dir;
            Directory.CreateDirectory(dir);
            Settings = Read<Settings>("ayarlar.json") ?? new Settings();
            State = Read<State>("durum.json") ?? new State();
        }

        public string Folder { get { return _dir; } }
        public string LogPath { get { return Path.Combine(_dir, "gunluk.txt"); } }

        T Read<T>(string name) where T : class
        {
            string p = Path.Combine(_dir, name);
            try { return File.Exists(p) ? new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Deserialize<T>(File.ReadAllText(p, Encoding.UTF8)) : null; }
            catch (Exception) { return null; } // bozuk dosya: varsayılanla devam
        }
        void Write(string name, object o)
        {
            string p = Path.Combine(_dir, name), t = p + ".yeni";
            File.WriteAllText(t, new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Serialize(o), Encoding.UTF8);
            if (File.Exists(p)) File.Delete(p);
            File.Move(t, p);
        }

        public void Save()
        {
            lock (_lock)
            {
                try { Write("ayarlar.json", Settings); Write("durum.json", State); }
                catch (Exception x) { Log("Ayarlar yazılamadı: " + x.Message); }
            }
        }

        public HistoryItem AddHistory(string kind, string title, string detail)
        {
            HistoryItem item = new HistoryItem { Time = DateTime.Now.ToString("o"), Kind = kind, Title = title, Detail = detail };
            lock (_lock)
            {
                State.History.Insert(0, item);
                if (State.History.Count > 300) State.History.RemoveRange(300, State.History.Count - 300);
            }
            Log(kind + ": " + title + (detail.Length > 0 ? " (" + detail + ")" : ""));
            return item;
        }

        public void Log(string line)
        {
            lock (_lock)
            {
                try
                {
                    FileInfo f = new FileInfo(LogPath);
                    if (f.Exists && f.Length > 2000000) { File.Copy(LogPath, LogPath + ".eski", true); File.Delete(LogPath); }
                    File.AppendAllText(LogPath, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + line + Environment.NewLine, Encoding.UTF8);
                }
                catch (Exception) { }
            }
        }
    }
}
