using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace YouTubeFixer
{
    public static class GitHubDownloader
    {
        public static readonly string FallbackBaseDir = @"C:\zapret\fallback";

        static GitHubDownloader()
        {
            try
            {
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12 | SecurityProtocolType.Tls13;
            }
            catch { }
        }

        public static async Task<ZapretInstallation> DownloadLatestZapretAsync(
            Action<string> progressLog,
            CancellationToken ct)
        {
            Action<string> log = delegate(string s) { if (progressLog != null) progressLog(s); };
            log("Запрашиваю последний релиз Flowseal/zapret-discord-youtube с GitHub...");

            ReleaseInfo rel = await FetchLatestReleaseAsync("https://api.github.com/repos/Flowseal/zapret-discord-youtube/releases/latest", ct).ConfigureAwait(false);
            if (rel == null)
            {
                throw new InvalidOperationException("Не удалось получить список релизов zapret с GitHub.");
            }

            ReleaseAsset zipAsset = rel.Assets.FirstOrDefault(delegate(ReleaseAsset a)
            {
                return a.Name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)
                    && a.Name.IndexOf("source", StringComparison.OrdinalIgnoreCase) < 0;
            });

            if (zipAsset == null)
            {
                throw new InvalidOperationException("В последнем релизе zapret не найден ZIP-архив.");
            }

            Directory.CreateDirectory(ZapretDiscovery.CleanBaseDir);
            string tempZip = Path.Combine(Path.GetTempPath(), "zapret_latest_" + Guid.NewGuid().ToString("N") + ".zip");
            try
            {
                log("Скачиваю " + zipAsset.Name + "...");
                await DownloadFileAsync(zipAsset.DownloadUrl, tempZip, log, ct).ConfigureAwait(false);
                string extracted = ZapretDiscovery.ExtractZapretZipIfNeeded(tempZip, ZapretDiscovery.CleanBaseDir, log);
                if (string.IsNullOrEmpty(extracted))
                {
                    throw new InvalidOperationException("Скачанный архив zapret не содержит bin\\winws.exe.");
                }

                ZapretInstallation inst = new ZapretInstallation();
                inst.RootPath = extracted;
                inst.WinwsPath = Path.Combine(extracted, @"bin\winws.exe");
                inst.Version = ZapretDiscovery.DetectVersion(extracted);
                if (inst.Version == "unknown") inst.Version = rel.TagName.TrimStart('v', 'V');
                inst.Source = "Скачано с GitHub (" + rel.TagName + ")";
                inst.IsUnicodeOrOneDrive = false;
                inst.StrategyFiles = ZapretDiscovery.GetStrategyBatFiles(extracted);
                return inst;
            }
            finally
            {
                try { if (File.Exists(tempZip)) File.Delete(tempZip); } catch { }
            }
        }

        public static async Task<string> DownloadByeDpiAsync(
            Action<string> progressLog,
            CancellationToken ct)
        {
            string targetDir = Path.Combine(FallbackBaseDir, "byedpi");
            string existing = FindExecutable(targetDir, "ciadpi.exe");
            if (!string.IsNullOrEmpty(existing)) return existing;

            Action<string> log = delegate(string s) { if (progressLog != null) progressLog(s); };
            log("Загружаю ByeDPI (ciadpi.exe) с GitHub...");

            ReleaseInfo rel = await FetchLatestReleaseAsync("https://api.github.com/repos/hufrea/byedpi/releases/latest", ct).ConfigureAwait(false);
            if (rel == null) throw new InvalidOperationException("Не удалось получить релиз ByeDPI с GitHub.");

            ReleaseAsset asset = rel.Assets.FirstOrDefault(delegate(ReleaseAsset a)
            {
                return a.Name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)
                    && (a.Name.IndexOf("x86_64-w64", StringComparison.OrdinalIgnoreCase) >= 0
                        || a.Name.IndexOf("win64", StringComparison.OrdinalIgnoreCase) >= 0);
            });
            if (asset == null) throw new InvalidOperationException("В релизе ByeDPI не найден архив для Windows x64.");

            string tempZip = Path.Combine(Path.GetTempPath(), "byedpi_" + Guid.NewGuid().ToString("N") + ".zip");
            try
            {
                log("Скачиваю " + asset.Name + "...");
                await DownloadFileAsync(asset.DownloadUrl, tempZip, log, ct).ConfigureAwait(false);
                Directory.CreateDirectory(targetDir);
                ExtractZipFlatOverwrite(tempZip, targetDir);
                string exe = FindExecutable(targetDir, "ciadpi.exe");
                if (string.IsNullOrEmpty(exe)) throw new InvalidOperationException("В архиве ByeDPI не найден ciadpi.exe.");
                return exe;
            }
            finally
            {
                try { if (File.Exists(tempZip)) File.Delete(tempZip); } catch { }
            }
        }

        public static async Task<string> DownloadSingBoxAsync(
            Action<string> progressLog,
            CancellationToken ct)
        {
            string targetDir = Path.Combine(FallbackBaseDir, "sing-box");
            string existing = FindExecutable(targetDir, "sing-box.exe");
            if (!string.IsNullOrEmpty(existing)) return existing;

            Action<string> log = delegate(string s) { if (progressLog != null) progressLog(s); };
            log("Загружаю sing-box с GitHub...");

            ReleaseInfo rel = await FetchLatestReleaseAsync("https://api.github.com/repos/SagerNet/sing-box/releases/latest", ct).ConfigureAwait(false);
            if (rel == null) throw new InvalidOperationException("Не удалось получить релиз sing-box с GitHub.");

            ReleaseAsset asset = rel.Assets.FirstOrDefault(delegate(ReleaseAsset a)
            {
                return a.Name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)
                    && a.Name.IndexOf("windows-amd64", StringComparison.OrdinalIgnoreCase) >= 0
                    && a.Name.IndexOf("legacy", StringComparison.OrdinalIgnoreCase) < 0;
            });
            if (asset == null) throw new InvalidOperationException("В релизе sing-box не найден архив windows-amd64.");

            string tempZip = Path.Combine(Path.GetTempPath(), "singbox_" + Guid.NewGuid().ToString("N") + ".zip");
            try
            {
                log("Скачиваю " + asset.Name + "...");
                await DownloadFileAsync(asset.DownloadUrl, tempZip, log, ct).ConfigureAwait(false);
                Directory.CreateDirectory(targetDir);
                ExtractZipFlatOverwrite(tempZip, targetDir);
                string exe = FindExecutable(targetDir, "sing-box.exe");
                if (string.IsNullOrEmpty(exe)) throw new InvalidOperationException("В архиве sing-box не найден sing-box.exe.");
                return exe;
            }
            finally
            {
                try { if (File.Exists(tempZip)) File.Delete(tempZip); } catch { }
            }
        }

        private static async Task<ReleaseInfo> FetchLatestReleaseAsync(string apiUrl, CancellationToken ct)
        {
            using (HttpClient client = new HttpClient())
            {
                client.Timeout = TimeSpan.FromSeconds(15);
                client.DefaultRequestHeaders.UserAgent.ParseAdd("YouTubeFixer/1.0");
                client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");

                HttpResponseMessage resp = await client.GetAsync(apiUrl, ct).ConfigureAwait(false);
                if (!resp.IsSuccessStatusCode) return null;

                string json = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
                JavaScriptSerializer ser = new JavaScriptSerializer();
                ser.MaxJsonLength = int.MaxValue;
                Dictionary<string, object> dict = ser.Deserialize<Dictionary<string, object>>(json);
                if (dict == null) return null;

                ReleaseInfo info = new ReleaseInfo();
                if (dict.ContainsKey("tag_name")) info.TagName = Convert.ToString(dict["tag_name"] ?? string.Empty);

                if (dict.ContainsKey("assets") && dict["assets"] is System.Collections.ArrayList)
                {
                    System.Collections.ArrayList arr = (System.Collections.ArrayList)dict["assets"];
                    foreach (object item in arr)
                    {
                        Dictionary<string, object> ad = item as Dictionary<string, object>;
                        if (ad == null) continue;
                        ReleaseAsset ra = new ReleaseAsset();
                        if (ad.ContainsKey("name")) ra.Name = Convert.ToString(ad["name"] ?? string.Empty);
                        if (ad.ContainsKey("browser_download_url")) ra.DownloadUrl = Convert.ToString(ad["browser_download_url"] ?? string.Empty);
                        if (!string.IsNullOrEmpty(ra.Name) && !string.IsNullOrEmpty(ra.DownloadUrl))
                        {
                            info.Assets.Add(ra);
                        }
                    }
                }
                return info;
            }
        }

        private static async Task DownloadFileAsync(string url, string destPath, Action<string> log, CancellationToken ct)
        {
            using (HttpClient client = new HttpClient())
            {
                client.Timeout = TimeSpan.FromSeconds(90);
                client.DefaultRequestHeaders.UserAgent.ParseAdd("YouTubeFixer/1.0");

                using (HttpResponseMessage resp = await client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false))
                {
                    resp.EnsureSuccessStatusCode();
                    long total = resp.Content.Headers.ContentLength.HasValue ? resp.Content.Headers.ContentLength.Value : -1;
                    using (Stream src = await resp.Content.ReadAsStreamAsync().ConfigureAwait(false))
                    using (FileStream dst = File.Create(destPath))
                    {
                        byte[] buf = new byte[65536];
                        long readTotal = 0;
                        int lastPct = -1;
                        int read;
                        while ((read = await src.ReadAsync(buf, 0, buf.Length, ct).ConfigureAwait(false)) > 0)
                        {
                            await dst.WriteAsync(buf, 0, read, ct).ConfigureAwait(false);
                            readTotal += read;
                            if (total > 0)
                            {
                                int pct = (int)((readTotal * 100L) / total);
                                if (pct >= lastPct + 20)
                                {
                                    lastPct = pct;
                                    if (log != null) log(string.Format("Загрузка: {0}%", pct));
                                }
                            }
                        }
                    }
                }
            }
        }

        private static void ExtractZipFlatOverwrite(string zipPath, string targetDir)
        {
            using (ZipArchive archive = ZipFile.OpenRead(zipPath))
            {
                foreach (ZipArchiveEntry entry in archive.Entries)
                {
                    if (string.IsNullOrEmpty(entry.Name)) continue;
                    string dest = Path.Combine(targetDir, entry.Name);
                    entry.ExtractToFile(dest, true);
                }
            }
        }

        private static string FindExecutable(string dir, string exeName)
        {
            if (!Directory.Exists(dir)) return null;
            string direct = Path.Combine(dir, exeName);
            if (File.Exists(direct)) return direct;
            try
            {
                string[] matches = Directory.GetFiles(dir, exeName, SearchOption.AllDirectories);
                if (matches.Length > 0) return matches[0];
            }
            catch { }
            return null;
        }

        private class ReleaseInfo
        {
            public string TagName { get; set; }
            public List<ReleaseAsset> Assets { get; set; }

            public ReleaseInfo()
            {
                TagName = string.Empty;
                Assets = new List<ReleaseAsset>();
            }
        }

        private class ReleaseAsset
        {
            public string Name { get; set; }
            public string DownloadUrl { get; set; }

            public ReleaseAsset()
            {
                Name = string.Empty;
                DownloadUrl = string.Empty;
            }
        }
    }
}
