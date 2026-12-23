using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Text;
using System.Web.Script.Serialization;

namespace Lehim
{
    /// <summary>
    /// Lehim'in kendi yeni sürümünü GitHub'dan öğrenir. Yalnızca haber verir: yönetici yetkili bir program
    /// kendini sessizce değiştirmemeli, indirmeye kullanıcı karar verir.
    /// </summary>
    public static class ToolUpdate
    {
        /// <summary>Yanıtta kurulu olandan yeni, kararlı bir sürüm varsa numarasını ve sayfasını döner.</summary>
        public static bool Parse(string json, string current, string repo, out string version, out string url)
        {
            version = url = "";
            IDictionary<string, object> d = new JavaScriptSerializer().DeserializeObject(json) as IDictionary<string, object>;
            if (d == null) return false;
            object tag, page, pre;
            if (!d.TryGetValue("tag_name", out tag) || !d.TryGetValue("html_url", out page)) return false;
            if (d.TryGetValue("prerelease", out pre) && pre is bool && (bool)pre) return false;
            string v = Convert.ToString(tag).TrimStart('v', 'V'), u = Convert.ToString(page);
            if (!u.StartsWith("https://github.com/" + repo + "/", StringComparison.OrdinalIgnoreCase)) return false;
            int? cmp = Policy.CompareVersions(v, current);
            if (!cmp.HasValue || cmp.Value <= 0) return false;
            version = v; url = u; return true;
        }

        public static void Check(Store st)
        {
            if (Repo.Path.Length == 0 || !st.Settings.ToolUpdates) { st.State.NewVersion = ""; return; }
            DateTime last;
            bool due = !DateTime.TryParse(st.State.LastToolCheck, null, DateTimeStyles.RoundtripKind, out last) || (DateTime.Now - last).TotalHours > 24;
            if (!due) { int? c = Policy.CompareVersions(st.State.NewVersion, Setup.Version); if (!c.HasValue || c.Value <= 0) st.State.NewVersion = ""; return; }
            try
            {
                HttpWebRequest r = (HttpWebRequest)WebRequest.Create("https://api.github.com/repos/" + Repo.Path + "/releases/latest");
                r.UserAgent = Setup.UserAgent; r.Accept = "application/vnd.github+json"; r.Timeout = 10000;
                using (WebResponse w = r.GetResponse())
                using (StreamReader s = new StreamReader(w.GetResponseStream(), Encoding.UTF8))
                {
                    string v, u;
                    Parse(s.ReadToEnd(), Setup.Version, Repo.Path, out v, out u);
                    st.State.NewVersion = v; st.State.NewVersionUrl = u;
                }
                st.State.LastToolCheck = DateTime.Now.ToString("o"); st.Save();
            }
            catch (Exception x) { st.Log("Lehim sürüm denetimi: " + x.Message); }
        }
    }
}
