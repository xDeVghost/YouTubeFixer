using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace YouTubeFixer
{
    public static class YouTubeTester
    {
        private const string TestVideoId = "jNQXAC9IVRw"; // Permanent public video ("Me at the zoo")
        private const string AndroidVrUserAgent = "com.google.android.apps.youtube.vr.oculus/1.60.19 (Linux; U; Android 12; en_US; Quest 3)";
        private const string ThumbTestUrl = "https://i.ytimg.com/vi/aqz-KE-bpKQ/maxresdefault.jpg";

        public static string GetCurrentSystemProxyUrl()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Internet Settings", false))
                {
                    if (key == null) return null;
                    object enableObj = key.GetValue("ProxyEnable");
                    int enabled = 0;
                    if (enableObj != null) int.TryParse(enableObj.ToString(), out enabled);
                    if (enabled != 1) return null;
                    string server = Convert.ToString(key.GetValue("ProxyServer") ?? string.Empty).Trim();
                    if (string.IsNullOrEmpty(server)) return null;

                    if (server.StartsWith("socks=", StringComparison.OrdinalIgnoreCase))
                    {
                        string addr = server.Substring("socks=".Length).Split(';')[0].Trim();
                        return "socks5h://" + addr;
                    }
                    if (server.IndexOf("http=", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        Match m = Regex.Match(server, @"https?=([^;]+)", RegexOptions.IgnoreCase);
                        if (m.Success) return "http://" + m.Groups[1].Value.Trim();
                    }
                    if (server.Contains("127.0.0.1:10808"))
                    {
                        return "socks5h://127.0.0.1:10808";
                    }
                    if (!server.Contains("://")) return "http://" + server;
                    return server;
                }
            }
            catch
            {
                return null;
            }
        }

        public static async Task<bool> CheckGeneralInternetAsync(CancellationToken ct)
        {
            Task<YouTubeProbeDetail> t1 = RunCurlProbeAsync("ya.ru", "https://ya.ru", null, null, 3, true, ct);
            Task<YouTubeProbeDetail> t2 = RunCurlProbeAsync("vk.com", "https://vk.com", null, null, 3, true, ct);
            YouTubeProbeDetail[] res = await Task.WhenAll(t1, t2).ConfigureAwait(false);
            return res[0].Ok || res[1].Ok;
        }

        public static async Task<YouTubeCheckResult> TestFastAsync(string proxyUrl, CancellationToken ct)
        {
            YouTubeCheckResult result = new YouTubeCheckResult();
            result.GeneralInternetOk = true;

            List<Task<YouTubeProbeDetail>> tasks = new List<Task<YouTubeProbeDetail>>();
            tasks.Add(RunCurlProbeAsync("YouTube HTTP/1.1", "https://www.youtube.com", proxyUrl, "--http1.1", 4, true, ct));
            tasks.Add(RunCurlProbeAsync("YouTube TLS1.2", "https://www.youtube.com", proxyUrl, "--tlsv1.2 --tls-max 1.2", 4, true, ct));
            tasks.Add(RunCurlProbeAsync("YouTube TLS1.3", "https://www.youtube.com", proxyUrl, "--tlsv1.3 --tls-max 1.3", 4, true, ct));
            tasks.Add(RunCurlProbeAsync("YouTube Image", ThumbTestUrl, proxyUrl, null, 5, false, ct));
            tasks.Add(RunCurlProbeAsync("GoogleVideo Redirect", "https://redirector.googlevideo.com/report_mapping", proxyUrl, null, 4, true, ct));
            tasks.Add(RunCurlProbeAsync("youtu.be", "https://youtu.be", proxyUrl, null, 4, true, ct));

            YouTubeProbeDetail[] probes = await Task.WhenAll(tasks).ConfigureAwait(false);
            result.Details.AddRange(probes);

            YouTubeProbeDetail ytHttp = probes[0];
            YouTubeProbeDetail ytTls12 = probes[1];
            YouTubeProbeDetail ytTls13 = probes[2];
            YouTubeProbeDetail img = probes[3];
            YouTubeProbeDetail redir = probes[4];
            YouTubeProbeDetail shortUrl = probes[5];

            int ytOkCount = (ytHttp.Ok ? 1 : 0) + (ytTls12.Ok ? 1 : 0) + (ytTls13.Ok ? 1 : 0);
            result.SiteOk = ytOkCount > 0 && (ytTls12.Ok || ytTls13.Ok || ytHttp.Ok) && (shortUrl.Ok || ytOkCount >= 2);
            result.ImageOk = img.Ok && img.BytesDownloaded >= 50000;
            result.RedirectorOk = redir.Ok;

            // Detect 16-20KB freeze on actual YouTube/ytimg thumbnail download
            if (img.BytesDownloaded > 500 && img.BytesDownloaded < 38000 && !img.Ok)
            {
                img.FreezeSuspected = true;
                result.Freeze16to20Kb = true;
            }
            if (probes.Any(delegate(YouTubeProbeDetail p) { return p.SslError; }))
            {
                result.DnsOrSslIssue = true;
            }

            List<double> times = probes.Where(delegate(YouTubeProbeDetail p) { return p.Ok && p.TimeSeconds > 0; })
                                       .Select(delegate(YouTubeProbeDetail p) { return p.TimeSeconds * 1000.0; })
                                       .ToList();
            if (times.Count > 0) result.AverageLatencyMs = times.Average();

            if (result.SiteOk && result.ImageOk && result.RedirectorOk && !result.Freeze16to20Kb)
            {
                result.Status = YouTubeStatus.Working;
                result.Summary = "YouTube и серверы картинок/видео отвечают.";
            }
            else if (result.SiteOk && (!result.ImageOk || !result.RedirectorOk || result.Freeze16to20Kb))
            {
                result.Status = YouTubeStatus.SlowVideo;
                result.Summary = "Сайт YouTube открывается, но серверы видео/картинок зависают.";
            }
            else
            {
                result.Status = YouTubeStatus.Broken;
                result.Summary = result.DnsOrSslIssue
                    ? "Ошибка SSL или подмена DNS для YouTube."
                    : "YouTube не отвечает.";
            }

            return result;
        }

        public static async Task<YouTubeCheckResult> TestVideoStreamDeepAsync(string proxyUrl, CancellationToken ct)
        {
            YouTubeCheckResult res = await TestFastAsync(proxyUrl, ct).ConfigureAwait(false);
            if (!res.SiteOk)
            {
                res.VideoStreamTested = false;
                res.VideoStreamOk = false;
                return res;
            }

            bool resolvedByLiveStream = false;

            // Attempt live googlevideo.com/videoplayback stream test (with matching ANDROID_VR User-Agent)
            string videoUrl = await FetchLiveGoogleVideoUrlAsync(proxyUrl, ct).ConfigureAwait(false);
            if (!string.IsNullOrEmpty(videoUrl))
            {
                res.VideoStreamTested = true;
                YouTubeProbeDetail vidProbe = await RunRangeDownloadProbeAsync(
                    "GoogleVideo Stream", videoUrl, proxyUrl, "0-196607", 7, AndroidVrUserAgent, ct).ConfigureAwait(false);
                res.Details.Add(vidProbe);

                int codeInt = 0;
                int.TryParse(vidProbe.HttpCode, out codeInt);
                bool isSignatureOrAuthRejection = (codeInt == 400 || codeInt == 403 || codeInt == 404);

                if (vidProbe.Ok && vidProbe.BytesDownloaded >= 90000)
                {
                    res.VideoStreamOk = true;
                    res.VideoBytesDownloaded = vidProbe.BytesDownloaded;
                    if (vidProbe.TimeSeconds > 0.01)
                    {
                        res.VideoSpeedKBps = (vidProbe.BytesDownloaded / 1024.0) / vidProbe.TimeSeconds;
                    }
                    resolvedByLiveStream = true;
                }
                else if (vidProbe.BytesDownloaded > 500 && vidProbe.BytesDownloaded < 38000 && !vidProbe.Ok)
                {
                    vidProbe.FreezeSuspected = true;
                    res.Freeze16to20Kb = true;
                    res.VideoStreamOk = false;
                    resolvedByLiveStream = true;
                }
                else if (!isSignatureOrAuthRejection)
                {
                    res.VideoStreamOk = false;
                    resolvedByLiveStream = true;
                }
                else
                {
                    // Signature/UA restriction (not DPI block): fall through to YouTube CDN large-transfer verification
                    res.VideoStreamTested = false;
                }
            }

            // YouTube CDN large-transfer verification (no non-YouTube hyperion-cs hosts)
            if (!resolvedByLiveStream)
            {
                Task<YouTubeProbeDetail> htmlTask = RunCurlProbeAsync("YouTube Full HTML", "https://www.youtube.com", proxyUrl, null, 6, false, ct);
                Task<YouTubeProbeDetail> thumbTask = RunCurlProbeAsync("YouTube Big Thumb", ThumbTestUrl, proxyUrl, null, 6, false, ct);
                YouTubeProbeDetail[] cdns = await Task.WhenAll(htmlTask, thumbTask).ConfigureAwait(false);
                YouTubeProbeDetail fullPage = cdns[0];
                YouTubeProbeDetail bigThumb = cdns[1];
                res.Details.Add(fullPage);
                res.Details.Add(bigThumb);

                if (fullPage.BytesDownloaded > 500 && fullPage.BytesDownloaded < 38000 && !fullPage.Ok)
                {
                    fullPage.FreezeSuspected = true;
                    res.Freeze16to20Kb = true;
                }
                if (bigThumb.BytesDownloaded > 500 && bigThumb.BytesDownloaded < 38000 && !bigThumb.Ok)
                {
                    bigThumb.FreezeSuspected = true;
                    res.Freeze16to20Kb = true;
                }

                if (fullPage.Ok && fullPage.BytesDownloaded >= 60000
                    && bigThumb.Ok && bigThumb.BytesDownloaded >= 60000
                    && res.RedirectorOk && !res.Freeze16to20Kb)
                {
                    res.VideoStreamOk = true;
                    res.VideoBytesDownloaded = fullPage.BytesDownloaded + bigThumb.BytesDownloaded;
                    double totalTime = fullPage.TimeSeconds + bigThumb.TimeSeconds;
                    if (totalTime > 0.01)
                    {
                        res.VideoSpeedKBps = (res.VideoBytesDownloaded / 1024.0) / totalTime;
                    }
                }
            }

            if (res.SiteOk && res.VideoStreamOk && !res.Freeze16to20Kb && !res.DnsOrSslIssue)
            {
                res.Status = YouTubeStatus.Working;
                if (res.VideoStreamTested && res.VideoSpeedKBps > 0)
                {
                    res.Summary = string.Format("YouTube и видеопоток работают отлично ({0:N0} КБ/с).", res.VideoSpeedKBps);
                }
                else if (res.VideoSpeedKBps > 0)
                {
                    res.Summary = string.Format("YouTube и серверы медиа работают отлично ({0:N0} КБ/с).", res.VideoSpeedKBps);
                }
                else
                {
                    res.Summary = "YouTube и загрузка медиафайлов работают.";
                }
            }
            else if (res.SiteOk)
            {
                res.Status = YouTubeStatus.SlowVideo;
                res.Summary = res.Freeze16to20Kb
                    ? "Сайт открывается, но загрузка видео режется (16–20 КБ)."
                    : "Сайт YouTube открывается, но видеопоток загружается плохо.";
            }
            else
            {
                res.Status = YouTubeStatus.Broken;
                res.Summary = res.DnsOrSslIssue
                    ? "Обнаружена ошибка SSL/DNS при обращении к YouTube."
                    : "YouTube не открывается.";
            }

            return res;
        }

        public static async Task<YouTubeCheckResult> CheckCurrentYouTubeAsync(CancellationToken ct)
        {
            string proxy = GetCurrentSystemProxyUrl();
            bool netOk = await CheckGeneralInternetAsync(ct).ConfigureAwait(false);
            if (!netOk && string.IsNullOrEmpty(proxy))
            {
                YouTubeCheckResult noNet = new YouTubeCheckResult();
                noNet.Status = YouTubeStatus.NoInternet;
                noNet.GeneralInternetOk = false;
                noNet.Summary = "На компьютере нет подключения к интернету.";
                noNet.ActiveMethod = DescribeActiveBypassMethod();
                return noNet;
            }

            YouTubeCheckResult check = await TestVideoStreamDeepAsync(proxy, ct).ConfigureAwait(false);
            check.GeneralInternetOk = true;
            check.ActiveMethod = DescribeActiveBypassMethod();
            return check;
        }

        public static string DescribeActiveBypassMethod()
        {
            if (ProcessRunner.IsProcessRunning("sing-box"))
            {
                AppAppliedState st = AppStateStore.Load();
                string modeLabel = "VPN";
                if (string.Equals(st.SingBoxRoutingMode, VpnRoutingMode.OnlyYouTube.ToString(), StringComparison.OrdinalIgnoreCase))
                {
                    modeLabel = "VPN (только YouTube)";
                }
                else if (string.Equals(st.SingBoxRoutingMode, VpnRoutingMode.ForeignOnly.ToString(), StringComparison.OrdinalIgnoreCase))
                {
                    modeLabel = "VPN (зарубежные)";
                }
                else if (string.Equals(st.SingBoxRoutingMode, VpnRoutingMode.AllTraffic.ToString(), StringComparison.OrdinalIgnoreCase))
                {
                    modeLabel = "VPN (весь трафик)";
                }

                if (!string.IsNullOrEmpty(st.SingBoxServerLabel))
                {
                    return string.Format("{0}: {1}", modeLabel, st.SingBoxServerLabel);
                }
                return modeLabel + " (sing-box)";
            }
            if (ProcessRunner.IsProcessRunning("ciadpi"))
            {
                AppAppliedState st = AppStateStore.Load();
                if (!string.IsNullOrEmpty(st.ByeDpiPreset))
                {
                    return "ByeDPI (" + st.ByeDpiPreset + ")";
                }
                return "ByeDPI (локальный прокси)";
            }
            if (ProcessRunner.IsProcessRunning("winws") || ProcessRunner.IsProcessRunning("winws2"))
            {
                string strat = ZapretDiscovery.GetInstalledServiceStrategyName();
                string engineTag = ProcessRunner.IsProcessRunning("winws2") ? "zapret v2" : "zapret";
                if (!string.IsNullOrEmpty(strat))
                {
                    return engineTag + ": " + strat;
                }
                return engineTag + " (работает)";
            }
            return "Без обхода";
        }

        private static async Task<string> FetchLiveGoogleVideoUrlAsync(string proxyUrl, CancellationToken ct)
        {
            string curl = ProcessRunner.GetCurlPath();

            // Attempt 1: YouTube innertube player API (ANDROID_VR client returns direct progressive URLs without JS cipher)
            try
            {
                string body = "{\"context\":{\"client\":{\"clientName\":\"ANDROID_VR\",\"clientVersion\":\"1.60.19\",\"hl\":\"en\",\"gl\":\"US\"}},\"videoId\":\"" + TestVideoId + "\"}";
                string args = BuildProxyArg(proxyUrl)
                    + " -s -m 6 --connect-timeout 3 --ssl-revoke-best-effort"
                    + " -H \"Content-Type: application/json\""
                    + " -A \"" + AndroidVrUserAgent + "\""
                    + " --data-binary @-"
                    + " \"https://www.youtube.com/youtubei/v1/player?prettyPrint=false\"";

                ProcessResult pr = await ProcessRunner.RunWithStdInAsync(curl, args, body, 8000, ct).ConfigureAwait(false);
                if (pr.ExitCode == 0 && !string.IsNullOrEmpty(pr.StdOut))
                {
                    string url = ExtractGoogleVideoUrlFromText(pr.StdOut);
                    if (!string.IsNullOrEmpty(url)) return url;
                }
            }
            catch { }

            // Attempt 2: Parse watch page HTML for unencrypted googlevideo URL
            try
            {
                string args = BuildProxyArg(proxyUrl)
                    + " -s -L -m 6 --connect-timeout 3 --ssl-revoke-best-effort"
                    + " -A \"Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/126.0.0.0 Safari/537.36\""
                    + " \"https://www.youtube.com/watch?v=" + TestVideoId + "\"";

                ProcessResult pr = await ProcessRunner.RunAsync(curl, args, 8000, ct).ConfigureAwait(false);
                if (pr.ExitCode == 0 && !string.IsNullOrEmpty(pr.StdOut))
                {
                    string url = ExtractGoogleVideoUrlFromText(pr.StdOut);
                    if (!string.IsNullOrEmpty(url)) return url;
                }
            }
            catch { }

            return null;
        }

        private static string ExtractGoogleVideoUrlFromText(string text)
        {
            if (string.IsNullOrEmpty(text)) return null;
            string unescaped = text.Replace("\\u0026", "&").Replace("\\/", "/");
            Match m = Regex.Match(unescaped, @"https://[a-zA-Z0-9\-\.]+\.googlevideo\.com/videoplayback\?[^""'\\s<>]+");
            if (m.Success)
            {
                return m.Value;
            }
            return null;
        }

        private static async Task<YouTubeProbeDetail> RunCurlProbeAsync(
            string name,
            string url,
            string proxyUrl,
            string extraArgs,
            int timeoutSeconds,
            bool headOnly,
            CancellationToken ct)
        {
            YouTubeProbeDetail detail = new YouTubeProbeDetail();
            detail.Name = name;
            detail.Target = url;

            string curl = ProcessRunner.GetCurlPath();
            int connectTimeout = Math.Min(3, timeoutSeconds);
            string args = BuildProxyArg(proxyUrl)
                + (headOnly ? " -I" : "")
                + " -s -L --show-error --ssl-revoke-best-effort"
                + " -m " + timeoutSeconds
                + " --connect-timeout " + connectTimeout
                + " -o NUL"
                + " -w \"%{http_code} %{size_download} %{time_total}\""
                + (string.IsNullOrEmpty(extraArgs) ? "" : " " + extraArgs)
                + " \"" + url + "\"";

            ProcessResult pr = await ProcessRunner.RunAsync(curl, args, (timeoutSeconds + 3) * 1000, ct).ConfigureAwait(false);
            ParseCurlOutput(detail, pr);
            return detail;
        }

        private static async Task<YouTubeProbeDetail> RunRangeDownloadProbeAsync(
            string name,
            string url,
            string proxyUrl,
            string rangeSpec,
            int timeoutSeconds,
            string userAgent,
            CancellationToken ct)
        {
            YouTubeProbeDetail detail = new YouTubeProbeDetail();
            detail.Name = name;
            detail.Target = url;

            string curl = ProcessRunner.GetCurlPath();
            int connectTimeout = Math.Min(3, timeoutSeconds);
            string uaArg = string.IsNullOrEmpty(userAgent) ? string.Empty : (" -A \"" + userAgent + "\"");
            string args = BuildProxyArg(proxyUrl)
                + " -s -L --show-error --ssl-revoke-best-effort"
                + uaArg
                + " --range " + rangeSpec
                + " -m " + timeoutSeconds
                + " --connect-timeout " + connectTimeout
                + " -o NUL"
                + " -w \"%{http_code} %{size_download} %{time_total}\""
                + " \"" + url + "\"";

            ProcessResult pr = await ProcessRunner.RunAsync(curl, args, (timeoutSeconds + 3) * 1000, ct).ConfigureAwait(false);
            ParseCurlOutput(detail, pr);
            return detail;
        }

        private static void ParseCurlOutput(YouTubeProbeDetail detail, ProcessResult pr)
        {
            string outText = (pr.StdOut ?? string.Empty).Trim();
            string errText = (pr.StdErr ?? string.Empty).Trim();

            Match m = Regex.Match(outText, @"(\d{3})\s+(\d+)\s+([\d\.,]+)");
            if (m.Success)
            {
                detail.HttpCode = m.Groups[1].Value;
                long bytes = 0;
                long.TryParse(m.Groups[2].Value, out bytes);
                detail.BytesDownloaded = bytes;
                double t = 0;
                double.TryParse(m.Groups[3].Value.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out t);
                detail.TimeSeconds = t;
            }

            string lowErr = errText.ToLowerInvariant();
            if (lowErr.Contains("could not resolve host")
                || lowErr.Contains("ssl certificate problem")
                || lowErr.Contains("self signed")
                || lowErr.Contains("self-signed")
                || lowErr.Contains("certificate verify failed")
                || lowErr.Contains("unable to get local issuer certificate"))
            {
                detail.SslError = true;
                detail.Ok = false;
                detail.Message = errText;
                return;
            }

            if (pr.ExitCode == 35 && (lowErr.Contains("not supported") || lowErr.Contains("unsupported") || lowErr.Contains("schannel")))
            {
                detail.Unsupported = true;
                detail.Ok = false;
                detail.Message = "UNSUP";
                return;
            }

            int codeInt = 0;
            int.TryParse(detail.HttpCode, out codeInt);
            if (pr.ExitCode == 0 && codeInt >= 200 && codeInt < 500)
            {
                detail.Ok = true;
                detail.Message = string.Format("HTTP {0}, {1} B, {2:0.00}s", detail.HttpCode, detail.BytesDownloaded, detail.TimeSeconds);
            }
            else if (pr.TimedOut)
            {
                detail.Ok = false;
                detail.Message = "Timeout";
            }
            else
            {
                detail.Ok = false;
                detail.Message = !string.IsNullOrEmpty(errText) ? errText : ("exit=" + pr.ExitCode + " http=" + detail.HttpCode);
            }
        }

        private static string BuildProxyArg(string proxyUrl)
        {
            if (string.IsNullOrEmpty(proxyUrl)) return "--noproxy \"*\"";
            return "--proxy \"" + proxyUrl + "\"";
        }
    }
}
