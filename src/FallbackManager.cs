using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using Microsoft.Win32;

namespace YouTubeFixer
{
    public class ByeDpiPreset
    {
        public string Name { get; set; }
        public string Args { get; set; }

        public ByeDpiPreset(string name, string args)
        {
            Name = name;
            Args = args;
        }
    }

    public class ByeDpiOutcome
    {
        public bool Success { get; set; }
        public string PresetName { get; set; }
        public YouTubeCheckResult CheckResult { get; set; }
        public string ErrorMessage { get; set; }

        public ByeDpiOutcome()
        {
            PresetName = string.Empty;
            ErrorMessage = string.Empty;
        }
    }

    public static class FallbackManager
    {
        public const int ByeDpiPort = 10808;
        public const string ByeDpiTaskName = "YouTubeFixer_ByeDPI";
        public const string RussianBypassOverride = "<local>;*.ru;*.рф;*.su;*.gosuslugi.ru;*.sberbank.ru;*.tbank.ru;*.tinkoff.ru;*.vtb.ru;*.alfabank.ru;*.vk.com;*.yandex.ru;*.ya.ru;*.mail.ru;*.ozon.ru;*.wildberries.ru;*.avito.ru;*.rutube.ru;*.kinopoisk.ru";

        private const int INTERNET_OPTION_SETTINGS_CHANGED = 39;
        private const int INTERNET_OPTION_REFRESH = 37;

        [DllImport("wininet.dll", SetLastError = true)]
        private static extern bool InternetSetOption(IntPtr hInternet, int dwOption, IntPtr lpBuffer, int dwBufferLength);

        private static readonly string[] BrowserPolicyPaths = new string[]
        {
            @"SOFTWARE\Policies\Google\Chrome",
            @"SOFTWARE\Policies\Microsoft\Edge",
            @"SOFTWARE\Policies\YandexBrowser",
            @"SOFTWARE\Policies\BraveSoftware\Brave"
        };

        private static readonly ByeDpiPreset[] ByeDpiPresets = new ByeDpiPreset[]
        {
            new ByeDpiPreset("split-tls1", "--ip 127.0.0.1 --port 10808 -s1 -o1 -Ar -o1 -At -f-1 -r1+s -As"),
            new ByeDpiPreset("disorder-auto", "--ip 127.0.0.1 --port 10808 -d1 -d3+s -s6+s -d9+s -s12+s -d15+s -s20+s -d25+s -s30+s -d35+s"),
            new ByeDpiPreset("fake-ttl", "--ip 127.0.0.1 --port 10808 -o1 -f-1 -t8 -r1+s -As"),
            new ByeDpiPreset("oob-split", "--ip 127.0.0.1 --port 10808 -o1 -s1 -At -s2+s"),
            new ByeDpiPreset("simple-disorder", "--ip 127.0.0.1 --port 10808 -d1 -o1 -r1+s"),
            new ByeDpiPreset("split-host", "--ip 127.0.0.1 --port 10808 -s1+h -d2+s -o1 -a1")
        };

        public static void SetSystemProxy(string proxyServer, string proxyOverride)
        {
            AppAppliedState st = AppStateStore.Load();
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Internet Settings", true))
            {
                if (key == null) return;
                if (!st.ProxySetByUs)
                {
                    object en = key.GetValue("ProxyEnable");
                    int enInt = 0;
                    if (en != null) int.TryParse(en.ToString(), out enInt);
                    st.OriginalProxyEnable = enInt;
                    st.OriginalProxyServer = Convert.ToString(key.GetValue("ProxyServer") ?? string.Empty);
                    st.OriginalProxyOverride = Convert.ToString(key.GetValue("ProxyOverride") ?? string.Empty);
                    st.ProxySetByUs = true;
                    AppStateStore.Save(st);
                }

                key.SetValue("ProxyEnable", 1, RegistryValueKind.DWord);
                key.SetValue("ProxyServer", proxyServer, RegistryValueKind.String);
                key.SetValue("ProxyOverride", proxyOverride ?? "<local>", RegistryValueKind.String);
            }
            RefreshWinInetProxy();
        }

        public static void ClearSystemProxy(bool restoreOriginal)
        {
            AppAppliedState st = AppStateStore.Load();
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Internet Settings", true))
            {
                if (key == null) return;
                if (restoreOriginal && st.ProxySetByUs)
                {
                    key.SetValue("ProxyEnable", st.OriginalProxyEnable, RegistryValueKind.DWord);
                    if (string.IsNullOrEmpty(st.OriginalProxyServer))
                        key.DeleteValue("ProxyServer", false);
                    else
                        key.SetValue("ProxyServer", st.OriginalProxyServer, RegistryValueKind.String);

                    if (string.IsNullOrEmpty(st.OriginalProxyOverride))
                        key.DeleteValue("ProxyOverride", false);
                    else
                        key.SetValue("ProxyOverride", st.OriginalProxyOverride, RegistryValueKind.String);
                }
                else
                {
                    key.SetValue("ProxyEnable", 0, RegistryValueKind.DWord);
                }
            }
            st.ProxySetByUs = false;
            AppStateStore.Save(st);
            RefreshWinInetProxy();
        }

        private static void RefreshWinInetProxy()
        {
            try
            {
                InternetSetOption(IntPtr.Zero, INTERNET_OPTION_SETTINGS_CHANGED, IntPtr.Zero, 0);
                InternetSetOption(IntPtr.Zero, INTERNET_OPTION_REFRESH, IntPtr.Zero, 0);
            }
            catch { }
        }

        public static bool DisableBrowserQuic(Action<string> log)
        {
            AppAppliedState st = AppStateStore.Load();
            bool anyChanged = false;
            foreach (string path in BrowserPolicyPaths)
            {
                try
                {
                    using (RegistryKey key = Registry.LocalMachine.CreateSubKey(path))
                    {
                        if (key == null) continue;
                        object existing = key.GetValue("QuicAllowed");
                        if (existing == null || Convert.ToInt32(existing) != 0)
                        {
                            key.SetValue("QuicAllowed", 0, RegistryValueKind.DWord);
                            if (!st.QuicPoliciesCreated.Contains(path))
                            {
                                st.QuicPoliciesCreated.Add(path);
                            }
                            anyChanged = true;
                        }
                    }
                }
                catch { }
            }

            if (anyChanged)
            {
                st.QuicPolicySetByUs = true;
                AppStateStore.Save(st);
                if (log != null) log("Отключён протокол QUIC в браузерах (помогает, когда видео бесконечно крутится).");
            }
            return anyChanged;
        }

        public static void RestoreBrowserQuic()
        {
            AppAppliedState st = AppStateStore.Load();
            if (!st.QuicPolicySetByUs) return;

            foreach (string path in st.QuicPoliciesCreated)
            {
                try
                {
                    using (RegistryKey key = Registry.LocalMachine.OpenSubKey(path, true))
                    {
                        if (key != null) key.DeleteValue("QuicAllowed", false);
                    }
                }
                catch { }
            }
            st.QuicPolicySetByUs = false;
            st.QuicPoliciesCreated.Clear();
            AppStateStore.Save(st);
        }

        public static async Task<bool> EnableWindows11DoHAsync(Action<string> log, CancellationToken ct)
        {
            Action<string> safeLog = delegate(string m) { if (log != null) log(m); };
            safeLog("Включаю защищённый DNS Cloudflare (1.1.1.1 / 1.0.0.1) с DoH...");

            string ps = ProcessRunner.GetPowerShellPath();

            // 1. Save current DNS configuration for active physical adapters
            AppAppliedState st = AppStateStore.Load();
            if (!st.DnsSetByUs)
            {
                string readCmd = "-NoProfile -Command \"Get-NetAdapter | Where-Object { $_.Status -eq 'Up' -and $_.Virtual -eq $false } | ForEach-Object { $a = (Get-DnsClientServerAddress -InterfaceIndex $_.ifIndex -AddressFamily IPv4).ServerAddresses -join ','; Write-Output ($_.Name + '|' + $a) }\"";
                ProcessResult readRes = await ProcessRunner.RunAsync(ps, readCmd, 12000, ct, null, Encoding.UTF8).ConfigureAwait(false);
                if (readRes.ExitCode == 0 && !string.IsNullOrWhiteSpace(readRes.StdOut))
                {
                    string[] lines = readRes.StdOut.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                    foreach (string line in lines)
                    {
                        int bar = line.IndexOf('|');
                        if (bar <= 0) continue;
                        SavedDnsAdapter sda = new SavedDnsAdapter();
                        sda.InterfaceAlias = line.Substring(0, bar).Trim();
                        string addrs = line.Substring(bar + 1).Trim();
                        if (!string.IsNullOrEmpty(addrs))
                        {
                            foreach (string ip in addrs.Split(','))
                            {
                                string trimmed = ip.Trim();
                                if (!string.IsNullOrEmpty(trimmed)) sda.OriginalAddresses.Add(trimmed);
                            }
                        }
                        st.SavedDns.Add(sda);
                    }
                }
            }

            if (st.SavedDns.Count == 0)
            {
                safeLog("Не найдены активные сетевые адаптеры для настройки DNS.");
                return false;
            }

            // 2. Register DoH encryption templates in Windows 11
            await ProcessRunner.RunAsync("netsh", "dns add encryption server=1.1.1.1 dohtemplate=https://cloudflare-dns.com/dns-query autoupgrade=yes udpfallback=yes", 8000, ct, null, ProcessRunner.GetOemEncoding()).ConfigureAwait(false);
            await ProcessRunner.RunAsync("netsh", "dns add encryption server=1.0.0.1 dohtemplate=https://cloudflare-dns.com/dns-query autoupgrade=yes udpfallback=yes", 8000, ct, null, ProcessRunner.GetOemEncoding()).ConfigureAwait(false);

            // 3. Apply DNS to each saved adapter
            bool anyOk = false;
            foreach (SavedDnsAdapter sda in st.SavedDns)
            {
                string escapedAlias = sda.InterfaceAlias.Replace("'", "''");
                string setCmd = string.Format("-NoProfile -Command \"Set-DnsClientServerAddress -InterfaceAlias '{0}' -ServerAddresses @('1.1.1.1','1.0.0.1')\"", escapedAlias);
                ProcessResult setRes = await ProcessRunner.RunAsync(ps, setCmd, 10000, ct, null, Encoding.UTF8).ConfigureAwait(false);
                if (setRes.ExitCode == 0) anyOk = true;
            }

            await ProcessRunner.RunAsync("ipconfig", "/flushdns", 6000, ct, null, ProcessRunner.GetOemEncoding()).ConfigureAwait(false);

            if (anyOk)
            {
                st.DnsSetByUs = true;
                AppStateStore.Save(st);
                safeLog("Защищённый DNS (1.1.1.1) включён.");
            }
            return anyOk;
        }

        public static async Task RestoreDnsAsync(CancellationToken ct)
        {
            AppAppliedState st = AppStateStore.Load();
            if (!st.DnsSetByUs) return;

            string ps = ProcessRunner.GetPowerShellPath();
            foreach (SavedDnsAdapter sda in st.SavedDns)
            {
                string escapedAlias = sda.InterfaceAlias.Replace("'", "''");
                string cmd;
                if (sda.OriginalAddresses != null && sda.OriginalAddresses.Count > 0)
                {
                    string list = string.Join(",", sda.OriginalAddresses.Select(delegate(string a) { return "'" + a.Replace("'", "") + "'"; }).ToArray());
                    cmd = string.Format("-NoProfile -Command \"Set-DnsClientServerAddress -InterfaceAlias '{0}' -ServerAddresses @({1})\"", escapedAlias, list);
                }
                else
                {
                    cmd = string.Format("-NoProfile -Command \"Set-DnsClientServerAddress -InterfaceAlias '{0}' -ResetServerAddresses\"", escapedAlias);
                }
                await ProcessRunner.RunAsync(ps, cmd, 10000, ct, null, Encoding.UTF8).ConfigureAwait(false);
            }
            await ProcessRunner.RunAsync("ipconfig", "/flushdns", 6000, ct, null, ProcessRunner.GetOemEncoding()).ConfigureAwait(false);

            st.DnsSetByUs = false;
            st.SavedDns.Clear();
            AppStateStore.Save(st);
        }

        public static async Task<ByeDpiOutcome> TryByeDpiFallbackAsync(
            Action<string> progressLog,
            CancellationToken ct)
        {
            ByeDpiOutcome outcome = new ByeDpiOutcome();
            Action<string> log = delegate(string m) { if (progressLog != null) progressLog(m); };

            string exePath;
            try
            {
                exePath = await GitHubDownloader.DownloadByeDpiAsync(log, ct).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                outcome.Success = false;
                outcome.ErrorMessage = "Не удалось загрузить ByeDPI: " + ex.Message;
                return outcome;
            }

            await ZapretEngine.StopAllZapretAsync(ct).ConfigureAwait(false);
            await StopByeDpiAsync(ct).ConfigureAwait(false);

            string proxyUrl = "socks5h://127.0.0.1:" + ByeDpiPort;

            for (int i = 0; i < ByeDpiPresets.Length; i++)
            {
                if (ct.IsCancellationRequested) break;
                ByeDpiPreset preset = ByeDpiPresets[i];
                log(string.Format("Проверяю ByeDPI ({0}/{1}): {2}...", i + 1, ByeDpiPresets.Length, preset.Name));

                Process p = null;
                try
                {
                    ProcessStartInfo psi = new ProcessStartInfo();
                    psi.FileName = exePath;
                    psi.Arguments = preset.Args;
                    psi.WorkingDirectory = Path.GetDirectoryName(exePath);
                    psi.UseShellExecute = false;
                    psi.CreateNoWindow = true;
                    p = Process.Start(psi);

                    await Task.Delay(500, ct).ConfigureAwait(false);
                    if (p == null || p.HasExited) continue;

                    YouTubeCheckResult check = await YouTubeTester.TestFastAsync(proxyUrl, ct).ConfigureAwait(false);
                    if (check.SiteOk)
                    {
                        YouTubeCheckResult deep = await YouTubeTester.TestVideoStreamDeepAsync(proxyUrl, ct).ConfigureAwait(false);
                        if (deep.Status == YouTubeStatus.Working || (deep.SiteOk && !deep.Freeze16to20Kb))
                        {
                            ProcessRunner.TryKill(p);
                            p.Dispose();
                            p = null;

                            // Register invisible autostart task & set proxy with Russian site bypass
                            string taskCmd = string.Format("\\\"{0}\\\" {1}", exePath, preset.Args);
                            string createArgs = string.Format("/Create /TN \"{0}\" /TR \"{1}\" /SC ONSTART /RU SYSTEM /RL HIGHEST /F", ByeDpiTaskName, taskCmd);
                            ProcessResult tr = await ProcessRunner.RunAsync("schtasks.exe", createArgs, 10000, ct, null, ProcessRunner.GetOemEncoding()).ConfigureAwait(false);
                            if (tr.ExitCode == 0)
                            {
                                await ProcessRunner.RunAsync("schtasks.exe", "/Run /TN \"" + ByeDpiTaskName + "\"", 8000, ct, null, ProcessRunner.GetOemEncoding()).ConfigureAwait(false);
                            }
                            else
                            {
                                ProcessStartInfo bg = new ProcessStartInfo();
                                bg.FileName = exePath;
                                bg.Arguments = preset.Args;
                                bg.WorkingDirectory = Path.GetDirectoryName(exePath);
                                bg.UseShellExecute = false;
                                bg.CreateNoWindow = true;
                                Process.Start(bg);
                            }

                            await Task.Delay(600, ct).ConfigureAwait(false);
                            SetSystemProxy("socks=127.0.0.1:" + ByeDpiPort, RussianBypassOverride);

                            AppAppliedState st = AppStateStore.Load();
                            st.ActiveMethod = FallbackMethod.ByeDpiProxy.ToString();
                            st.ByeDpiTaskCreated = true;
                            st.ByeDpiPreset = preset.Name;
                            AppStateStore.Save(st);

                            outcome.Success = true;
                            outcome.PresetName = preset.Name;
                            outcome.CheckResult = deep;
                            return outcome;
                        }
                    }
                }
                catch { }
                finally
                {
                    if (p != null)
                    {
                        ProcessRunner.TryKill(p);
                        try { p.Dispose(); } catch { }
                    }
                }
            }

            outcome.Success = false;
            outcome.ErrorMessage = "Ни один режим ByeDPI не смог открыть YouTube в этой сети.";
            return outcome;
        }

        public static async Task StopByeDpiAsync(CancellationToken ct)
        {
            await ProcessRunner.RunAsync("schtasks.exe", "/End /TN \"" + ByeDpiTaskName + "\"", 6000, ct, null, ProcessRunner.GetOemEncoding()).ConfigureAwait(false);
            await ProcessRunner.RunAsync("schtasks.exe", "/Delete /TN \"" + ByeDpiTaskName + "\" /F", 6000, ct, null, ProcessRunner.GetOemEncoding()).ConfigureAwait(false);
            ProcessRunner.KillByName("ciadpi");

            AppAppliedState st = AppStateStore.Load();
            if (st.ActiveMethod == FallbackMethod.ByeDpiProxy.ToString())
            {
                ClearSystemProxy(true);
                st.ActiveMethod = FallbackMethod.None.ToString();
            }
            st.ByeDpiTaskCreated = false;
            st.ByeDpiPreset = string.Empty;
            AppStateStore.Save(st);
        }

        public static async Task RollbackAllAsync(Action<string> log, CancellationToken ct)
        {
            Action<string> safeLog = delegate(string m) { if (log != null) log(m); };
            safeLog("Откатываю все изменения...");

            await ZapretEngine.RemoveZapretServiceAsync(ct).ConfigureAwait(false);
            await StopByeDpiAsync(ct).ConfigureAwait(false);
            await SingBoxManager.DisconnectAsync(ct).ConfigureAwait(false);

            ClearSystemProxy(true);
            RestoreBrowserQuic();
            await RestoreDnsAsync(ct).ConfigureAwait(false);

            AppStateStore.Reset();
            safeLog("Все изменения успешно отменены.");
        }
    }
}
