using System;
using System.IO;
using System.Net;
using System.Reflection;
using System.Text;
using System.Web.Script.Serialization;

namespace ClclModerno
{
    internal sealed class UpdateInfo
    {
        public bool Ok;
        public bool HasUpdate;
        public string LatestTag = "";
        public string DownloadUrl = Updater.ReleasesUrl;
    }

    /// <summary>
    /// Verificador manual de atualizações via GitHub Releases (100% sob demanda, sem telemetria).
    /// </summary>
    internal static class Updater
    {
        public const string Repo = "cwbffm/clipora";
        public const string ReleasesUrl = "https://github.com/" + Repo + "/releases/latest";
        public const string ApiUrl = "https://api.github.com/repos/" + Repo + "/releases/latest";

        sealed class LatestReleaseDto
        {
            public string tag_name { get; set; }
            public string html_url { get; set; }
        }

        public static Version CurrentVersion
        {
            get
            {
                var v = Assembly.GetExecutingAssembly().GetName().Version;
                return v != null ? new Version(v.Major, v.Minor, Math.Max(0, v.Build)) : new Version(1, 0, 0);
            }
        }

        public static string CurrentVersionText
        {
            get
            {
                var v = CurrentVersion;
                return v.Major + "." + v.Minor + "." + v.Build;
            }
        }

        public static bool TryParseVersion(string tag, out Version version)
        {
            version = null;
            if (string.IsNullOrWhiteSpace(tag)) return false;
            string s = tag.Trim().TrimStart('v', 'V');
            int dash = s.IndexOf('-');
            if (dash > 0) s = s.Substring(0, dash);
            var parts = s.Split('.');
            if (parts.Length == 2) s += ".0";
            Version parsed;
            if (!Version.TryParse(s, out parsed)) return false;
            version = new Version(parsed.Major, parsed.Minor, Math.Max(0, parsed.Build));
            return true;
        }

        public static bool IsNewerVersion(string tag, Version current)
        {
            Version latest;
            if (!TryParseVersion(tag, out latest) || current == null) return false;
            var cur = new Version(current.Major, current.Minor, Math.Max(0, current.Build));
            return latest > cur;
        }

        public static UpdateInfo CheckLatest()
        {
            var info = new UpdateInfo();
            try
            {
                ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; // TLS 1.2
                var req = (HttpWebRequest)WebRequest.Create(ApiUrl);
                req.Method = "GET";
                req.UserAgent = "Clipora/" + CurrentVersionText;
                req.Accept = "application/vnd.github+json";
                req.Timeout = 8000;
                req.ReadWriteTimeout = 8000;
                using (var resp = (HttpWebResponse)req.GetResponse())
                using (var stream = resp.GetResponseStream())
                {
                    if (stream == null) return info;
                    string json = ReadLimited(stream, 262144);
                    var release = new JavaScriptSerializer().Deserialize<LatestReleaseDto>(json);
                    if (release == null || string.IsNullOrWhiteSpace(release.tag_name)) return info;
                    info.LatestTag = release.tag_name.Trim();
                    info.HasUpdate = IsNewerVersion(info.LatestTag, CurrentVersion);
                    if (!string.IsNullOrWhiteSpace(release.html_url))
                    {
                        Uri u;
                        if (Uri.TryCreate(release.html_url.Trim(), UriKind.Absolute, out u)
                            && u.Scheme == Uri.UriSchemeHttps
                            && string.Equals(u.Host, "github.com", StringComparison.OrdinalIgnoreCase))
                            info.DownloadUrl = u.AbsoluteUri;
                    }
                    info.Ok = true;
                }
            }
            catch (Exception ex) { CrashLog.Write("Verificação de atualização", ex); }
            return info;
        }

        static string ReadLimited(Stream stream, int maxBytes)
        {
            using (var ms = new MemoryStream())
            {
                var buf = new byte[4096];
                int total = 0, n;
                while ((n = stream.Read(buf, 0, Math.Min(buf.Length, maxBytes - total))) > 0)
                {
                    ms.Write(buf, 0, n);
                    total += n;
                    if (total >= maxBytes) break;
                }
                return Encoding.UTF8.GetString(ms.ToArray());
            }
        }
    }
}
