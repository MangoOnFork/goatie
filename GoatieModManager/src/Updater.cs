using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace HornsModManager
{
    // Checks GitHub for a newer release on start and swaps the exe in place. Goatie Core rides along inside the exe,
    // so updating the app also updates GGM in the game the next time it opens.
    public static class Updater
    {
        public const string Repo = "MangoOnFork/goatie";
        public static string ReleasesPage => "https://github.com/" + Repo + "/releases";

        public static Version Current => Assembly.GetExecutingAssembly().GetName().Version;

        public sealed class Release
        {
            public Version Version;
            public string Tag, Notes, ExeUrl;
        }

        // Leftover from the last update; can't be deleted while it was running.
        public static void CleanUp()
        {
            try
            {
                string old = Application.ExecutablePath + ".old";
                if (File.Exists(old)) File.Delete(old);
            }
            catch { }
        }

        public static Task<Release> CheckAsync() => Task.Run(() =>
        {
            try
            {
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                using (var wc = new WebClient())
                {
                    wc.Headers[HttpRequestHeader.UserAgent] = "Goatie-Mod-Manager";
                    wc.Headers[HttpRequestHeader.Accept] = "application/vnd.github+json";
                    string json = wc.DownloadString("https://api.github.com/repos/" + Repo + "/releases/latest");
                    var d = new JavaScriptSerializer().Deserialize<System.Collections.Generic.Dictionary<string, object>>(json);
                    string tag = d["tag_name"] as string ?? "";
                    var m = Regex.Match(tag, @"\d+(\.\d+){1,3}");
                    if (!m.Success) return null;
                    var assets = (d["assets"] as System.Collections.ArrayList)?.Cast<System.Collections.Generic.Dictionary<string, object>>();
                    var exe = assets?.FirstOrDefault(a => ((string)a["name"]).EndsWith(".exe", StringComparison.OrdinalIgnoreCase));
                    if (exe == null) return null;
                    return new Release
                    {
                        Version = new Version(m.Value),
                        Tag = tag,
                        Notes = d.TryGetValue("body", out var b) ? b as string : "",
                        ExeUrl = (string)exe["browser_download_url"],
                    };
                }
            }
            catch { return null; } // offline, rate limited, no releases yet: just carry on
        });

        public static bool IsNewer(Release r) => r != null && Normal(r.Version) > Normal(Current);

        static Version Normal(Version v) => new Version(v.Major, Math.Max(0, v.Minor), Math.Max(0, v.Build), Math.Max(0, v.Revision));

        // Downloads the new exe next to this one, moves this one aside, and starts the new one.
        public static void Install(Release r)
        {
            string me = Application.ExecutablePath;
            string fresh = me + ".new";
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            using (var wc = new WebClient())
            {
                wc.Headers[HttpRequestHeader.UserAgent] = "Goatie-Mod-Manager";
                wc.DownloadFile(r.ExeUrl, fresh);
            }
            var bytes = File.ReadAllBytes(fresh);
            if (bytes.Length < 64 * 1024 || bytes[0] != (byte)'M' || bytes[1] != (byte)'Z')
            {
                File.Delete(fresh);
                throw new InvalidOperationException("The download wasn't a program. Get it from " + ReleasesPage);
            }
            string old = me + ".old";
            if (File.Exists(old)) File.Delete(old);
            File.Move(me, old);
            File.Move(fresh, me);
            Process.Start(new ProcessStartInfo(me) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(me) });
            Application.Exit();
        }
    }
}
