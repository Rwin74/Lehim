// Yazı tiplerini WPF'in beklediği Lehim.g.resources dosyasına koyar.
using System.IO; using System.Resources;
static class P { static void Main(string[] a) { using (ResourceWriter w = new ResourceWriter(a[1])) { foreach (string f in Directory.GetFiles(a[0], "*.ttf")) w.AddResource("fonts/" + Path.GetFileName(f).ToLowerInvariant(), new MemoryStream(File.ReadAllBytes(f)), true); w.Generate(); } } }
