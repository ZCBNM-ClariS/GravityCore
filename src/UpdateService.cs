// GravityCore v1.1.0 - Copyright (c) 2026 ClariS
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Threading.Tasks;

namespace WindowDockHub
{
    public class UpdateCheckResult
    {
        public bool Success { get; set; }
        public bool HasUpdate { get; set; }
        public string CurrentVersion { get; set; }
        public string LatestVersion { get; set; }
        public string ReleaseNotes { get; set; }
        public string HtmlUrl { get; set; }
        public string InstallerUrl { get; set; }
        public string InstallerFileName { get; set; }
        public long InstallerSize { get; set; }
        public string ErrorMessage { get; set; }
    }

    public static class UpdateService
    {
        [DataContract]
        private class GhAsset
        {
            [DataMember(Name = "name")]
            public string Name { get; set; }

            [DataMember(Name = "browser_download_url")]
            public string BrowserDownloadUrl { get; set; }

            [DataMember(Name = "size")]
            public long Size { get; set; }
        }

        [DataContract]
        private class GhRelease
        {
            [DataMember(Name = "tag_name")]
            public string TagName { get; set; }

            [DataMember(Name = "name")]
            public string Name { get; set; }

            [DataMember(Name = "body")]
            public string Body { get; set; }

            [DataMember(Name = "html_url")]
            public string HtmlUrl { get; set; }

            [DataMember(Name = "assets")]
            public List<GhAsset> Assets { get; set; }
        }

        static UpdateService()
        {
            EnableTls12();
        }

        public static void EnableTls12()
        {
            try
            {
                // .NET 4.x requires explicit TLS 1.2 (3072) | TLS 1.1 (768)
                ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072 | (SecurityProtocolType)768;
            }
            catch { }
        }

        public static string NormalizeRepoSlug(string repoOrUrl)
        {
            string s = (repoOrUrl ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(s)) return ConfigStore.DefaultUpdateRepo;
            if (s.StartsWith("https://github.com/", StringComparison.OrdinalIgnoreCase))
                s = s.Substring("https://github.com/".Length);
            else if (s.StartsWith("http://github.com/", StringComparison.OrdinalIgnoreCase))
                s = s.Substring("http://github.com/".Length);
            s = s.Trim('/');
            int relIdx = s.IndexOf("/releases", StringComparison.OrdinalIgnoreCase);
            if (relIdx > 0) s = s.Substring(0, relIdx);
            if (s.EndsWith(".git", StringComparison.OrdinalIgnoreCase)) s = s.Substring(0, s.Length - 4);
            string[] parts = s.Split('/');
            if (parts.Length >= 2 && !string.IsNullOrEmpty(parts[0]) && !string.IsNullOrEmpty(parts[1]))
                return parts[0] + "/" + parts[1];
            return ConfigStore.DefaultUpdateRepo;
        }

        public static int CompareSemVer(string v1, string v2)
        {
            int[] a = ParseVersionParts(v1);
            int[] b = ParseVersionParts(v2);
            for (int i = 0; i < 4; i++)
            {
                if (a[i] != b[i]) return a[i].CompareTo(b[i]);
            }
            return 0;
        }

        private static int[] ParseVersionParts(string raw)
        {
            int[] res = new int[4];
            string s = (raw ?? string.Empty).Trim();
            if (s.StartsWith("v", StringComparison.OrdinalIgnoreCase)) s = s.Substring(1);
            int dash = s.IndexOf('-');
            if (dash > 0) s = s.Substring(0, dash);
            string[] parts = s.Split('.');
            for (int i = 0; i < Math.Min(4, parts.Length); i++)
            {
                int n;
                if (int.TryParse(parts[i], out n) && n >= 0) res[i] = n;
            }
            return res;
        }

        public static Task<UpdateCheckResult> CheckLatestAsync(string repoOrUrl)
        {
            return Task.Factory.StartNew(delegate()
            {
                return CheckLatestSync(repoOrUrl);
            });
        }

        public static UpdateCheckResult CheckLatestSync(string repoOrUrl)
        {
            UpdateCheckResult res = new UpdateCheckResult();
            res.CurrentVersion = ConfigStore.AppVersion;
            res.LatestVersion = ConfigStore.AppVersion;

            EnableTls12();
            string slug = NormalizeRepoSlug(repoOrUrl);
            string apiUrl = "https://api.github.com/repos/" + slug + "/releases/latest";

            try
            {
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(apiUrl);
                req.Method = "GET";
                req.UserAgent = "GravityCore/" + ConfigStore.AppVersion + " (ClariS)";
                req.Accept = "application/vnd.github.v3+json";
                req.Timeout = 12000;
                req.ReadWriteTimeout = 12000;

                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                using (Stream st = resp.GetResponseStream())
                {
                    if (st == null)
                    {
                        res.ErrorMessage = L.F("upd.err_network", "Empty response");
                        return res;
                    }
                    DataContractJsonSerializer ser = new DataContractJsonSerializer(typeof(GhRelease));
                    GhRelease rel = ser.ReadObject(st) as GhRelease;
                    if (rel == null || string.IsNullOrEmpty(rel.TagName))
                    {
                        res.ErrorMessage = L.F("upd.err_network", "Invalid release payload");
                        return res;
                    }

                    res.Success = true;
                    res.LatestVersion = rel.TagName.TrimStart('v', 'V').Trim();
                    res.HtmlUrl = string.IsNullOrEmpty(rel.HtmlUrl)
                        ? "https://github.com/" + slug + "/releases"
                        : rel.HtmlUrl;
                    res.ReleaseNotes = rel.Body ?? string.Empty;
                    res.HasUpdate = CompareSemVer(res.LatestVersion, res.CurrentVersion) > 0;

                    if (rel.Assets != null)
                    {
                        for (int i = 0; i < rel.Assets.Count; i++)
                        {
                            GhAsset a = rel.Assets[i];
                            if (a == null || string.IsNullOrEmpty(a.Name)) continue;
                            if (a.Name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) &&
                                a.Name.IndexOf("Setup", StringComparison.OrdinalIgnoreCase) >= 0)
                            {
                                res.InstallerUrl = a.BrowserDownloadUrl;
                                res.InstallerFileName = a.Name;
                                res.InstallerSize = a.Size;
                                break;
                            }
                        }
                    }
                    return res;
                }
            }
            catch (WebException wex)
            {
                string detail = wex.Message;
                HttpWebResponse errResp = wex.Response as HttpWebResponse;
                if (errResp != null)
                {
                    int code = (int)errResp.StatusCode;
                    detail = "HTTP " + code + " " + errResp.StatusDescription;
                    if (code == 403) detail += " (API rate limit)";
                    if (code == 404) detail += " (No release published yet)";
                }
                res.ErrorMessage = L.F("upd.err_network", detail);
                return res;
            }
            catch (Exception ex)
            {
                res.ErrorMessage = L.F("upd.err_network", ex.Message);
                return res;
            }
        }

        public static Task<string> DownloadInstallerAsync(UpdateCheckResult info, Action<int> onPercent)
        {
            return Task.Factory.StartNew(delegate()
            {
                if (info == null || string.IsNullOrEmpty(info.InstallerUrl))
                    throw new InvalidOperationException(L.T("upd.no_asset"));

                EnableTls12();
                string fileName = string.IsNullOrEmpty(info.InstallerFileName)
                    ? "GravityCore_Setup_" + info.LatestVersion + ".exe"
                    : info.InstallerFileName;
                string destDir = AppPaths.UpdatesDir;
                string destPath = Path.Combine(destDir, fileName);
                string tmpPath = destPath + ".part";

                if (File.Exists(tmpPath))
                {
                    try { File.Delete(tmpPath); } catch { }
                }

                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(info.InstallerUrl);
                req.Method = "GET";
                req.UserAgent = "GravityCore/" + ConfigStore.AppVersion + " (ClariS)";
                req.AllowAutoRedirect = true;
                req.Timeout = 30000;
                req.ReadWriteTimeout = 60000;

                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                using (Stream input = resp.GetResponseStream())
                using (FileStream output = new FileStream(tmpPath, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    long total = resp.ContentLength > 0 ? resp.ContentLength : info.InstallerSize;
                    byte[] buf = new byte[65536];
                    long done = 0;
                    int lastPct = -1;
                    int read;
                    while ((read = input.Read(buf, 0, buf.Length)) > 0)
                    {
                        output.Write(buf, 0, read);
                        done += read;
                        if (total > 0 && onPercent != null)
                        {
                            int pct = (int)Math.Min(100, (done * 100L) / total);
                            if (pct != lastPct)
                            {
                                lastPct = pct;
                                onPercent(pct);
                            }
                        }
                    }
                }

                // Verify non-empty valid PE ("MZ") header
                FileInfo fi = new FileInfo(tmpPath);
                if (!fi.Exists || fi.Length < 4096)
                {
                    try { File.Delete(tmpPath); } catch { }
                    throw new InvalidDataException(L.T("upd.err_verify"));
                }
                using (FileStream fs = File.OpenRead(tmpPath))
                {
                    int b0 = fs.ReadByte();
                    int b1 = fs.ReadByte();
                    if (b0 != 0x4D || b1 != 0x5A)
                    {
                        fs.Close();
                        try { File.Delete(tmpPath); } catch { }
                        throw new InvalidDataException(L.T("upd.err_verify"));
                    }
                }

                if (File.Exists(destPath))
                {
                    try { File.Delete(destPath); } catch { }
                }
                File.Move(tmpPath, destPath);
                return destPath;
            });
        }

        public static void LaunchInstallerAndExit(string installerPath, Action requestGracefulExit)
        {
            ProcessStartInfo psi = new ProcessStartInfo();
            psi.FileName = installerPath;
            psi.UseShellExecute = true;
            Process.Start(psi);
            if (requestGracefulExit != null)
            {
                requestGracefulExit();
            }
        }
    }
}
