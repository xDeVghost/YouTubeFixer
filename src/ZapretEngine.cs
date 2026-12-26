using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace YouTubeFixer
{
    public static class ZapretEngine
    {
        private static readonly string[] RequiredYouTubeDomains = new string[]
        {
            "youtube.com",
            "youtu.be",
            "googlevideo.com",
            "ytimg.com",
            "ggpht.com",
            "youtubei.googleapis.com",
            "yt3.ggpht.com",
            "yt4.ggpht.com",
            "youtube-nocookie.com"
        };

        private const uint SC_MANAGER_ALL_ACCESS = 0xF003F;
        private const uint SERVICE_ALL_ACCESS = 0xF01FF;
        private const uint SERVICE_WIN32_OWN_PROCESS = 0x00000010;
        private const uint SERVICE_AUTO_START = 0x00000002;
        private const uint SERVICE_ERROR_NORMAL = 0x00000001;
        private const uint SERVICE_CONFIG_DESCRIPTION = 1;

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct SERVICE_DESCRIPTION
        {
            public string lpDescription;
        }

        [DllImport("advapi32.dll", EntryPoint = "OpenSCManagerW", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr OpenSCManager(string machineName, string databaseName, uint dwAccess);

        [DllImport("advapi32.dll", EntryPoint = "CreateServiceW", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr CreateService(
            IntPtr hSCManager,
            string lpServiceName,
            string lpDisplayName,
            uint dwDesiredAccess,
            uint dwServiceType,
            uint dwStartType,
            uint dwErrorControl,
            string lpBinaryPathName,
            string lpLoadOrderGroup,
            IntPtr lpdwTagId,
            string lpDependencies,
            string lpServiceStartName,
            string lpPassword);

        [DllImport("advapi32.dll", EntryPoint = "ChangeServiceConfig2W", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool ChangeServiceConfig2(IntPtr hService, uint dwInfoLevel, ref SERVICE_DESCRIPTION lpInfo);

        [DllImport("advapi32.dll", EntryPoint = "StartServiceW", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool StartService(IntPtr hService, uint dwNumServiceArgs, IntPtr lpServiceArgVectors);

        [DllImport("advapi32.dll", EntryPoint = "CloseServiceHandle", SetLastError = true)]
        private static extern bool CloseServiceHandle(IntPtr hSCObject);

        public static bool IsAnyWinwsRunning()
        {
            return ProcessRunner.IsProcessRunning("winws") || ProcessRunner.IsProcessRunning("winws2");
        }

        public static void EnsureUserLists(string zapretRoot)
        {
            string listsDir = Path.Combine(zapretRoot, "lists");
            if (!Directory.Exists(listsDir)) Directory.CreateDirectory(listsDir);

            string ipsetExcludeUser = Path.Combine(listsDir, "ipset-exclude-user.txt");
            if (!File.Exists(ipsetExcludeUser))
            {
                File.WriteAllText(ipsetExcludeUser, "203.0.113.113/32\r\n", Encoding.ASCII);
            }

            string listGeneralUser = Path.Combine(listsDir, "list-general-user.txt");
            if (!File.Exists(listGeneralUser))
            {
                File.WriteAllText(listGeneralUser, "# Never leave this file empty\r\ndomain.example.abc\r\n", Encoding.ASCII);
            }

            string listExcludeUser = Path.Combine(listsDir, "list-exclude-user.txt");
            if (!File.Exists(listExcludeUser))
            {
                File.WriteAllText(listExcludeUser, "domain.example.abc\r\n", Encoding.ASCII);
            }
        }

        public static void EnsureYouTubeDomainsInLists(string zapretRoot)
        {
            string listsDir = Path.Combine(zapretRoot, "lists");
            if (!Directory.Exists(listsDir)) return;

            string listGoogle = Path.Combine(listsDir, "list-google.txt");
            if (!File.Exists(listGoogle))
            {
                listGoogle = Path.Combine(listsDir, "list-general.txt");
                if (!File.Exists(listGoogle)) return;
            }

            try
            {
                string raw = File.ReadAllText(listGoogle, Encoding.UTF8);
                HashSet<string> existing = new HashSet<string>(
                    raw.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                       .Select(delegate(string s) { return s.Trim().ToLowerInvariant(); })
                );

                List<string> missing = new List<string>();
                foreach (string d in RequiredYouTubeDomains)
                {
                    if (!existing.Contains(d.ToLowerInvariant()))
                    {
                        missing.Add(d);
                    }
                }

                if (missing.Count > 0)
                {
                    StringBuilder sb = new StringBuilder();
                    if (raw.Length > 0 && !raw.EndsWith("\n")) sb.Append("\r\n");
                    foreach (string d in missing)
                    {
                        sb.Append(d).Append("\r\n");
                    }
                    File.AppendAllText(listGoogle, sb.ToString(), Encoding.UTF8);
                }
            }
            catch
            {
            }
        }

        public static void ReadGameFilter(string zapretRoot, out string gameFilter, out string gameFilterTcp, out string gameFilterUdp)
        {
            gameFilter = "12";
            gameFilterTcp = "12";
            gameFilterUdp = "12";

            string flagFile = Path.Combine(zapretRoot, @"utils\game_filter.enabled");
            if (!File.Exists(flagFile)) return;

            try
            {
                string[] lines = File.ReadAllLines(flagFile);
                string mode = "disabled";
                string tcpRange = "1024-65535";
                string udpRange = "1024-65535";

                foreach (string raw in lines)
                {
                    string line = raw.Trim();
                    if (string.IsNullOrEmpty(line)) continue;
                    int eq = line.IndexOf('=');
                    if (eq > 0)
                    {
                        string k = line.Substring(0, eq).Trim().ToLowerInvariant();
                        string v = line.Substring(eq + 1).Trim();
                        if (k == "mode") mode = v.ToLowerInvariant();
                        else if (k == "tcp" && IsValidPortRange(v)) tcpRange = v;
                        else if (k == "udp" && IsValidPortRange(v)) udpRange = v;
                    }
                    else
                    {
                        string low = line.ToLowerInvariant();
                        if (low == "all" || low == "tcp" || low == "udp") mode = low;
                    }
                }

                if (mode == "all")
                {
                    gameFilter = tcpRange;
                    gameFilterTcp = tcpRange;
                    gameFilterUdp = udpRange;
                }
                else if (mode == "tcp")
                {
                    gameFilter = tcpRange;
                    gameFilterTcp = tcpRange;
                    gameFilterUdp = "12";
                }
                else if (mode == "udp")
                {
                    gameFilter = udpRange;
                    gameFilterTcp = "12";
                    gameFilterUdp = udpRange;
                }
            }
            catch
            {
            }
        }

        public static void ReadYoutubeWsConfig(string zapretRoot, out string wsOptions, out string wsProfile)
        {
            wsOptions = string.Empty;
            wsProfile = string.Empty;

            string luaDir = Path.Combine(zapretRoot, "lua");
            string compLua = Path.Combine(luaDir, "wssize-compensate.lua");
            string retryLua = Path.Combine(luaDir, "wssize-retry.lua");
            if (!File.Exists(compLua) || !File.Exists(retryLua))
            {
                return;
            }

            string mode = "ws-disorder";
            string flagFile = Path.Combine(zapretRoot, @"utils\youtube_ws.enabled");
            if (File.Exists(flagFile))
            {
                try
                {
                    string[] lines = File.ReadAllLines(flagFile);
                    foreach (string raw in lines)
                    {
                        string line = raw.Trim();
                        Match m = Regex.Match(line, @"^mode=([a-z][a-z0-9\-]*)$", RegexOptions.IgnoreCase);
                        if (m.Success)
                        {
                            mode = m.Groups[1].Value.ToLowerInvariant();
                            break;
                        }
                    }
                }
                catch { }
            }

            string actions;
            string extra = string.Empty;
            if (mode == "disabled")
            {
                return;
            }
            else if (mode == "ws-fake")
            {
                actions = "--lua-desync=fake:blob=gz:tcp_seq=-10000:tcp_ack=-66000:ip_id=zero:repeats=5 --lua-desync=multidisorder:pos=1,midsld:ip_id=zero";
                extra = "--blob=gz:0x00000000";
            }
            else if (mode == "ws-disorder2")
            {
                actions = "--lua-desync=multidisorder:pos=1,sld+2,midsld+2,endhost-3:ip_id=zero";
            }
            else
            {
                // Default: ws-disorder
                actions = "--lua-desync=multidisorder:pos=1,midsld-1:ip_id=zero";
            }

            wsOptions = string.Format(
                "--wf-tcp-empty=1 --ipcache-hostname=1 --lua-init=@\"{0}\" --lua-init=@\"{1}\"",
                compLua,
                retryLua);
            if (!string.IsNullOrEmpty(extra))
            {
                wsOptions = wsOptions + " " + extra;
            }

            wsProfile = string.Format(
                "--name=GooglevideoWS --filter-tcp=443 --hostlist-domains=googlevideo.com --payload=all --in-range=-s1 --lua-desync=wssize_first_retry --lua-desync=wssize_compensate --in-range=x --lua-desync=wssize:wsize=1:scale=1 --payload=tls_client_hello {0} --new",
                actions);
        }

        private static bool IsValidPortRange(string s)
        {
            if (string.IsNullOrEmpty(s)) return false;
            return Regex.IsMatch(s.Replace(" ", ""), @"^\d+(-\d+)?(,\d+(-\d+)?)*$");
        }

        public static List<ZapretStrategy> LoadStrategies(ZapretInstallation installation)
        {
            List<ZapretStrategy> result = new List<ZapretStrategy>();
            foreach (string batPath in installation.StrategyFiles)
            {
                result.Add(ParseStrategyBat(batPath, installation.RootPath));
            }
            return result;
        }

        public static ZapretStrategy ParseStrategyBat(string batPath, string zapretRoot)
        {
            ZapretStrategy strat = new ZapretStrategy();
            strat.FilePath = batPath;
            strat.Name = Path.GetFileNameWithoutExtension(batPath);
            strat.ZapretRoot = zapretRoot.TrimEnd('\\');
            strat.WinwsPath = ZapretDiscovery.FindWinwsExecutable(strat.ZapretRoot) ?? Path.Combine(strat.ZapretRoot, @"bin\winws.exe");

            if (!File.Exists(batPath))
            {
                strat.ParseOk = false;
                strat.ParseError = "File not found";
                return strat;
            }

            try
            {
                string[] lines = File.ReadAllLines(batPath, Encoding.UTF8);
                StringBuilder cmdBuilder = new StringBuilder();
                bool capturing = false;
                bool waitingContinuation = false;

                foreach (string raw in lines)
                {
                    string trimmed = raw.Trim();
                    if (trimmed.StartsWith("::") && trimmed.IndexOf("NOT RECOMMENDED", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        strat.NotRecommended = true;
                        continue;
                    }
                    if (!capturing && (trimmed.StartsWith("::") || trimmed.StartsWith("rem ", StringComparison.OrdinalIgnoreCase)))
                    {
                        continue;
                    }

                    if (!capturing)
                    {
                        string matchedExe = null;
                        int idx2 = trimmed.IndexOf("winws2.exe", StringComparison.OrdinalIgnoreCase);
                        int idx1 = trimmed.IndexOf("winws.exe", StringComparison.OrdinalIgnoreCase);
                        int idx = -1;

                        if (idx2 >= 0 && (idx1 < 0 || idx2 <= idx1))
                        {
                            matchedExe = "winws2.exe";
                            idx = idx2;
                        }
                        else if (idx1 >= 0)
                        {
                            matchedExe = "winws.exe";
                            idx = idx1;
                        }

                        if (matchedExe != null)
                        {
                            capturing = true;
                            strat.WinwsPath = Path.Combine(strat.ZapretRoot, @"bin\" + matchedExe);
                            string afterExe = trimmed.Substring(idx + matchedExe.Length);
                            afterExe = afterExe.TrimStart();
                            if (afterExe.StartsWith("\"")) afterExe = afterExe.Substring(1);
                            afterExe = afterExe.Trim();

                            bool continues = EndsWithBatchContinuation(afterExe);
                            if (continues)
                            {
                                afterExe = RemoveTrailingBatchContinuation(afterExe);
                            }
                            if (afterExe.Length > 0)
                            {
                                cmdBuilder.Append(afterExe).Append(" ");
                            }
                            waitingContinuation = continues;
                            if (!continues) break;
                        }
                    }
                    else
                    {
                        // CRITICAL for zapret 2.0.0: blank lines appear between sections after a trailing '^'
                        if (trimmed.Length == 0)
                        {
                            if (waitingContinuation) continue;
                            break;
                        }
                        if (trimmed.StartsWith("::") || trimmed.StartsWith("rem ", StringComparison.OrdinalIgnoreCase))
                        {
                            if (waitingContinuation) continue;
                            break;
                        }

                        bool continues = EndsWithBatchContinuation(trimmed);
                        string piece = continues ? RemoveTrailingBatchContinuation(trimmed) : trimmed;
                        if (piece.Length > 0)
                        {
                            cmdBuilder.Append(piece).Append(" ");
                        }
                        waitingContinuation = continues;
                        if (!continues) break;
                    }
                }

                string rawArgs = cmdBuilder.ToString().Trim();
                if (string.IsNullOrEmpty(rawArgs))
                {
                    strat.ParseOk = false;
                    strat.ParseError = "No winws.exe / winws2.exe command line found";
                    return strat;
                }

                string binDir = Path.Combine(strat.ZapretRoot, "bin") + "\\";
                string listsDir = Path.Combine(strat.ZapretRoot, "lists") + "\\";
                string luaDir = Path.Combine(strat.ZapretRoot, "lua") + "\\";
                string rootDirSlash = strat.ZapretRoot + "\\";
                string gf, gfTcp, gfUdp;
                ReadGameFilter(strat.ZapretRoot, out gf, out gfTcp, out gfUdp);

                string wsOptions, wsProfile;
                ReadYoutubeWsConfig(strat.ZapretRoot, out wsOptions, out wsProfile);

                // Expand batch variables case-insensitively
                string expanded = rawArgs;
                expanded = ReplaceCaseInsensitive(expanded, "%BIN%", binDir);
                expanded = ReplaceCaseInsensitive(expanded, "%LISTS%", listsDir);
                expanded = ReplaceCaseInsensitive(expanded, "%LUA%", luaDir);
                expanded = ReplaceCaseInsensitive(expanded, "%~dp0", rootDirSlash);
                expanded = ReplaceCaseInsensitive(expanded, "%GameFilterTCP%", gfTcp);
                expanded = ReplaceCaseInsensitive(expanded, "%GameFilterUDP%", gfUdp);
                expanded = ReplaceCaseInsensitive(expanded, "%GameFilter%", gf);
                expanded = ReplaceCaseInsensitive(expanded, "%YoutubeWSOptions%", wsOptions);
                expanded = ReplaceCaseInsensitive(expanded, "%YoutubeWSProfile%", wsProfile);

                // Collapse excess whitespace left by empty optional variables
                expanded = Regex.Replace(expanded, @"\s+", " ").Trim();

                // Unescape batch caret-exclamation ^! -> !
                expanded = expanded.Replace("^!", "!");

                strat.Arguments = expanded;
                strat.ParseOk = true;
            }
            catch (Exception ex)
            {
                strat.ParseOk = false;
                strat.ParseError = ex.Message;
            }

            return strat;
        }

        private static bool EndsWithBatchContinuation(string line)
        {
            if (string.IsNullOrEmpty(line)) return false;
            string t = line.TrimEnd();
            if (!t.EndsWith("^")) return false;
            int count = 0;
            for (int i = t.Length - 1; i >= 0 && t[i] == '^'; i--) count++;
            return (count % 2) == 1;
        }

        private static string RemoveTrailingBatchContinuation(string line)
        {
            string t = line.TrimEnd();
            if (t.EndsWith("^")) t = t.Substring(0, t.Length - 1);
            return t.TrimEnd();
        }

        private static string ReplaceCaseInsensitive(string input, string search, string replacement)
        {
            return Regex.Replace(input, Regex.Escape(search), (replacement ?? string.Empty).Replace("$", "$$"), RegexOptions.IgnoreCase);
        }

        public static string GetIpsetMode(string zapretRoot)
        {
            string listFile = Path.Combine(zapretRoot, @"lists\ipset-all.txt");
            if (!File.Exists(listFile)) return "none";
            try
            {
                string raw = File.ReadAllText(listFile, Encoding.UTF8);
                if (string.IsNullOrWhiteSpace(raw)) return "any";
                if (raw.IndexOf("203.0.113.113/32", StringComparison.OrdinalIgnoreCase) >= 0) return "none";
                return "loaded";
            }
            catch
            {
                return "none";
            }
        }

        public static bool SetIpsetMode(string zapretRoot, string mode)
        {
            string listsDir = Path.Combine(zapretRoot, "lists");
            string listFile = Path.Combine(listsDir, "ipset-all.txt");
            string backupFile = Path.Combine(listsDir, "ipset-all.txt.backup");

            try
            {
                if (!Directory.Exists(listsDir)) Directory.CreateDirectory(listsDir);
                string current = GetIpsetMode(zapretRoot);

                if (current == "loaded" && File.Exists(listFile))
                {
                    File.Copy(listFile, backupFile, true);
                }

                if (mode == "any")
                {
                    File.WriteAllText(listFile, string.Empty, Encoding.UTF8);
                    return true;
                }
                else if (mode == "none")
                {
                    File.WriteAllText(listFile, "203.0.113.113/32\r\n", Encoding.ASCII);
                    return true;
                }
                else if (mode == "loaded")
                {
                    if (current == "loaded") return true;
                    if (File.Exists(backupFile))
                    {
                        File.Copy(backupFile, listFile, true);
                        return true;
                    }
                    return false;
                }
                return false;
            }
            catch
            {
                return false;
            }
        }

        public static async Task<bool> UpdateIpsetFromGitHubAsync(string zapretRoot, CancellationToken ct)
        {
            string listsDir = Path.Combine(zapretRoot, "lists");
            string listFile = Path.Combine(listsDir, "ipset-all.txt");
            string backupFile = Path.Combine(listsDir, "ipset-all.txt.backup");
            string url = "https://raw.githubusercontent.com/Flowseal/zapret-discord-youtube/refs/heads/main/.service/ipset-service.txt";

            try
            {
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12 | SecurityProtocolType.Tls13;
                using (HttpClient client = new HttpClient())
                {
                    client.Timeout = TimeSpan.FromSeconds(15);
                    client.DefaultRequestHeaders.UserAgent.ParseAdd("YouTubeFixer/1.0");
                    string content = await client.GetStringAsync(url).ConfigureAwait(false);
                    if (string.IsNullOrWhiteSpace(content) || content.Length < 100) return false;
                    if (!Directory.Exists(listsDir)) Directory.CreateDirectory(listsDir);
                    File.WriteAllText(backupFile, content, Encoding.UTF8);
                    File.WriteAllText(listFile, content, Encoding.UTF8);
                    return true;
                }
            }
            catch
            {
                return false;
            }
        }

        public static async Task StopAllZapretAsync(CancellationToken ct)
        {
            if (SystemDiagnostics.ServiceExists("zapret"))
            {
                await ProcessRunner.RunAsync("sc.exe", "stop zapret", 8000, ct, null, ProcessRunner.GetOemEncoding()).ConfigureAwait(false);
            }
            ProcessRunner.KillByName("winws");
            ProcessRunner.KillByName("winws2");
            await Task.Delay(350, ct).ConfigureAwait(false);
        }

        public static async Task<bool> StartStrategyDirectAsync(ZapretStrategy strategy, CancellationToken ct)
        {
            if (strategy == null || !strategy.ParseOk || !File.Exists(strategy.WinwsPath))
            {
                return false;
            }

            EnsureUserLists(strategy.ZapretRoot);
            await StopAllZapretAsync(ct).ConfigureAwait(false);

            try
            {
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = strategy.WinwsPath;
                psi.Arguments = strategy.Arguments;
                psi.WorkingDirectory = Path.GetDirectoryName(strategy.WinwsPath);
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;

                Process p = Process.Start(psi);
                if (p == null) return false;

                await Task.Delay(550, ct).ConfigureAwait(false);
                if (p.HasExited)
                {
                    try { p.Dispose(); } catch { }
                    return false;
                }
                return IsAnyWinwsRunning();
            }
            catch
            {
                return false;
            }
        }

        public static async Task<bool> InstallStrategyServiceAsync(ZapretStrategy strategy, Action<string> log, CancellationToken ct)
        {
            if (strategy == null || !strategy.ParseOk || !File.Exists(strategy.WinwsPath))
            {
                return false;
            }

            EnsureUserLists(strategy.ZapretRoot);
            if (log != null) log("Устанавливаю службу zapret: " + strategy.Name);

            await ProcessRunner.RunAsync("netsh", "interface tcp set global timestamps=enabled", 6000, ct, null, ProcessRunner.GetOemEncoding()).ConfigureAwait(false);

            await RemoveZapretServiceAsync(ct).ConfigureAwait(false);

            string binPath = string.Format("\"{0}\" {1}", strategy.WinwsPath, strategy.Arguments);

            IntPtr scm = OpenSCManager(null, null, SC_MANAGER_ALL_ACCESS);
            if (scm == IntPtr.Zero)
            {
                if (log != null) log("Ошибка OpenSCManager: " + Marshal.GetLastWin32Error());
                return false;
            }

            try
            {
                IntPtr svc = CreateService(
                    scm,
                    "zapret",
                    "zapret",
                    SERVICE_ALL_ACCESS,
                    SERVICE_WIN32_OWN_PROCESS,
                    SERVICE_AUTO_START,
                    SERVICE_ERROR_NORMAL,
                    binPath,
                    null,
                    IntPtr.Zero,
                    null,
                    null,
                    null);

                if (svc == IntPtr.Zero)
                {
                    if (log != null) log("Ошибка CreateService: " + Marshal.GetLastWin32Error());
                    return false;
                }

                try
                {
                    SERVICE_DESCRIPTION desc = new SERVICE_DESCRIPTION();
                    desc.lpDescription = "Zapret DPI bypass software";
                    ChangeServiceConfig2(svc, SERVICE_CONFIG_DESCRIPTION, ref desc);

                    try
                    {
                        using (RegistryKey key = Registry.LocalMachine.OpenSubKey(@"System\CurrentControlSet\Services\zapret", true))
                        {
                            if (key != null)
                            {
                                key.SetValue("zapret-discord-youtube", strategy.Name, RegistryValueKind.String);
                            }
                        }
                    }
                    catch { }

                    bool started = StartService(svc, 0, IntPtr.Zero);
                    if (!started)
                    {
                        int err = Marshal.GetLastWin32Error();
                        if (log != null) log("StartService вернул ошибку: " + err);
                        return false;
                    }
                }
                finally
                {
                    CloseServiceHandle(svc);
                }
            }
            finally
            {
                CloseServiceHandle(scm);
            }

            for (int i = 0; i < 10; i++)
            {
                await Task.Delay(300, ct).ConfigureAwait(false);
                if (IsAnyWinwsRunning())
                {
                    await Task.Delay(400, ct).ConfigureAwait(false);
                    return IsAnyWinwsRunning();
                }
            }
            return false;
        }

        public static async Task RemoveZapretServiceAsync(CancellationToken ct)
        {
            if (SystemDiagnostics.ServiceExists("zapret"))
            {
                await ProcessRunner.RunAsync("sc.exe", "stop zapret", 8000, ct, null, ProcessRunner.GetOemEncoding()).ConfigureAwait(false);
                await ProcessRunner.RunAsync("sc.exe", "delete zapret", 8000, ct, null, ProcessRunner.GetOemEncoding()).ConfigureAwait(false);
            }
            ProcessRunner.KillByName("winws");
            ProcessRunner.KillByName("winws2");

            if (SystemDiagnostics.ServiceExists("WinDivert"))
            {
                await ProcessRunner.RunAsync("net", "stop WinDivert", 8000, ct, null, ProcessRunner.GetOemEncoding()).ConfigureAwait(false);
                await ProcessRunner.RunAsync("sc.exe", "delete WinDivert", 8000, ct, null, ProcessRunner.GetOemEncoding()).ConfigureAwait(false);
            }
            if (SystemDiagnostics.ServiceExists("WinDivert14"))
            {
                await ProcessRunner.RunAsync("net", "stop WinDivert14", 8000, ct, null, ProcessRunner.GetOemEncoding()).ConfigureAwait(false);
                await ProcessRunner.RunAsync("sc.exe", "delete WinDivert14", 8000, ct, null, ProcessRunner.GetOemEncoding()).ConfigureAwait(false);
            }
            await Task.Delay(350, ct).ConfigureAwait(false);
        }

        public static int ScoreFastCheck(YouTubeCheckResult check, ZapretStrategy strat)
        {
            if (check == null) return -100;
            int score = 0;
            if (check.SiteOk) score += 40;
            if (check.ImageOk) score += 35;
            if (check.RedirectorOk) score += 25;
            if (check.DnsOrSslIssue) score -= 50;
            if (check.Freeze16to20Kb) score -= 45;

            foreach (YouTubeProbeDetail d in check.Details)
            {
                if (d.Ok) score += 8;
                if (d.FreezeSuspected) score -= 20;
                if (d.SslError) score -= 15;
            }

            if (check.AverageLatencyMs > 0)
            {
                if (check.AverageLatencyMs < 400) score += 8;
                else if (check.AverageLatencyMs < 900) score += 4;
            }

            if (strat != null && strat.NotRecommended) score -= 10;
            return score;
        }
    }
}
