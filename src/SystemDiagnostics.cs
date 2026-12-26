using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Sockets;
using System.ServiceProcess;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace YouTubeFixer
{
    public static class SystemDiagnostics
    {
        private static readonly string[] ConflictingBypassServices = new string[]
        {
            "GoodbyeDPI",
            "discordfix_zapret",
            "winws1",
            "winws2",
            "zapret-discord-youtube",
            "zapret_service",
            "ByeDPI"
        };

        private static readonly string[] ConflictingImageKeywords = new string[]
        {
            "winws.exe",
            "winws2.exe",
            "goodbyedpi.exe",
            "ciadpi.exe"
        };

        public static bool ContainsCyrillic(string path)
        {
            if (string.IsNullOrEmpty(path)) return false;
            return Regex.IsMatch(path, @"[\u0400-\u04FF]");
        }

        public static bool IsInOneDrive(string path)
        {
            if (string.IsNullOrEmpty(path)) return false;
            string od1 = Environment.GetEnvironmentVariable("OneDrive");
            string od2 = Environment.GetEnvironmentVariable("OneDriveConsumer");
            string od3 = Environment.GetEnvironmentVariable("OneDriveCommercial");
            string full = path;
            try { full = Path.GetFullPath(path); } catch { }
            if (!string.IsNullOrEmpty(od1) && full.StartsWith(od1, StringComparison.OrdinalIgnoreCase)) return true;
            if (!string.IsNullOrEmpty(od2) && full.StartsWith(od2, StringComparison.OrdinalIgnoreCase)) return true;
            if (!string.IsNullOrEmpty(od3) && full.StartsWith(od3, StringComparison.OrdinalIgnoreCase)) return true;
            return full.IndexOf("\\OneDrive\\", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        public static async Task<DiagnosticsReport> RunDiagnosticsAsync(
            bool applyAutoFixes,
            Action<string> log,
            CancellationToken ct)
        {
            DiagnosticsReport report = new DiagnosticsReport();
            Action<string> safeLog = delegate(string m) { if (log != null) log(m); };

            // 1. General internet check
            bool netOk = await YouTubeTester.CheckGeneralInternetAsync(ct).ConfigureAwait(false);
            if (!netOk)
            {
                // Quick TCP fallback check to 77.88.8.8 / 1.1.1.1 in case HTTP proxy blocks curl
                netOk = await TcpProbeAsync("77.88.8.8", 443, 2500).ConfigureAwait(false)
                     || await TcpProbeAsync("1.1.1.1", 443, 2500).ConfigureAwait(false);
            }
            report.GeneralInternetOk = netOk;
            report.Issues.Add(new DiagnosticIssue
            {
                Code = "INTERNET",
                Title = netOk ? "Интернет работает" : "Нет подключения к интернету",
                Detail = netOk ? "Базовые сайты доступны." : "Проверьте кабель, Wi-Fi или роутер.",
                Severity = netOk ? DiagnosticSeverity.Ok : DiagnosticSeverity.Error
            });

            // 2. BFE service check
            await CheckBfeServiceAsync(report, applyAutoFixes, safeLog, ct).ConfigureAwait(false);

            // 3. System proxy check
            CheckAndFixSystemProxy(report, applyAutoFixes, safeLog);

            // 4. TCP timestamps check
            await CheckTcpTimestampsAsync(report, applyAutoFixes, safeLog, ct).ConfigureAwait(false);

            // 5. Hosts file check
            CheckHostsFile(report);

            // 6. Conflicting bypass services & orphaned WinDivert
            await CheckConflictingBypassServicesAsync(report, applyAutoFixes, safeLog, ct).ConfigureAwait(false);

            // 7. Third-party conflicting software/services (warnings only)
            CheckThirdPartyConflicts(report);

            // 8. DNS quick sanity check (detects hijack to loopback/private for youtube.com)
            CheckDnsSanity(report);

            return report;
        }

        private static Task<bool> TcpProbeAsync(string host, int port, int timeoutMs)
        {
            return Task.Run(delegate
            {
                TcpClient client = null;
                try
                {
                    client = new TcpClient();
                    IAsyncResult ar = client.BeginConnect(host, port, null, null);
                    bool ok = ar.AsyncWaitHandle.WaitOne(timeoutMs);
                    if (ok && client.Connected)
                    {
                        client.EndConnect(ar);
                        return true;
                    }
                    return false;
                }
                catch
                {
                    return false;
                }
                finally
                {
                    try { if (client != null) client.Close(); } catch { }
                }
            });
        }

        private static async Task CheckBfeServiceAsync(
            DiagnosticsReport report,
            bool applyAutoFixes,
            Action<string> log,
            CancellationToken ct)
        {
            try
            {
                using (ServiceController sc = new ServiceController("BFE"))
                {
                    if (sc.Status == ServiceControllerStatus.Running)
                    {
                        report.Issues.Add(new DiagnosticIssue
                        {
                            Code = "BFE",
                            Title = "Служба фильтрации Windows (BFE) работает",
                            Severity = DiagnosticSeverity.Ok
                        });
                        return;
                    }

                    if (applyAutoFixes)
                    {
                        log("Запуск службы BFE...");
                        ProcessResult pr = await ProcessRunner.RunAsync("net", "start BFE", 10000, ct, null, ProcessRunner.GetOemEncoding()).ConfigureAwait(false);
                        sc.Refresh();
                        if (sc.Status == ServiceControllerStatus.Running)
                        {
                            report.Issues.Add(new DiagnosticIssue
                            {
                                Code = "BFE",
                                Title = "Служба BFE была остановлена и успешно запущена",
                                Severity = DiagnosticSeverity.Fixed,
                                AutoFixed = true
                            });
                            return;
                        }
                    }

                    report.Issues.Add(new DiagnosticIssue
                    {
                        Code = "BFE",
                        Title = "Служба Base Filtering Engine (BFE) не запущена",
                        Detail = "Она необходима для работы zapret.",
                        Severity = DiagnosticSeverity.Error
                    });
                }
            }
            catch
            {
                report.Issues.Add(new DiagnosticIssue
                {
                    Code = "BFE",
                    Title = "Не удалось проверить службу BFE",
                    Severity = DiagnosticSeverity.Warning
                });
            }
        }

        private static void CheckAndFixSystemProxy(
            DiagnosticsReport report,
            bool applyAutoFixes,
            Action<string> log)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Internet Settings", false))
                {
                    if (key == null) return;
                    object enableObj = key.GetValue("ProxyEnable");
                    int enabled = 0;
                    if (enableObj != null) int.TryParse(enableObj.ToString(), out enabled);
                    string server = Convert.ToString(key.GetValue("ProxyServer") ?? string.Empty);

                    if (enabled == 1 && !string.IsNullOrEmpty(server))
                    {
                        report.HasSystemProxy = true;
                        report.SystemProxyValue = server;

                        bool isOurs = server.IndexOf("127.0.0.1:10808", StringComparison.OrdinalIgnoreCase) >= 0
                                   || server.IndexOf("127.0.0.1:10809", StringComparison.OrdinalIgnoreCase) >= 0
                                   || server.IndexOf("socks=127.0.0.1:10808", StringComparison.OrdinalIgnoreCase) >= 0;

                        bool proxyAlive = isOurs
                            ? (ProcessRunner.IsProcessRunning("ciadpi") || ProcessRunner.IsProcessRunning("sing-box"))
                            : true;

                        if (isOurs && !proxyAlive && applyAutoFixes)
                        {
                            log("Найден отключённый локальный прокси (" + server + "), очищаю...");
                            FallbackManager.ClearSystemProxy(false);
                            report.HasSystemProxy = false;
                            report.SystemProxyValue = string.Empty;
                            report.Issues.Add(new DiagnosticIssue
                            {
                                Code = "PROXY",
                                Title = "Очищен неактивный локальный прокси",
                                Detail = server,
                                Severity = DiagnosticSeverity.Fixed,
                                AutoFixed = true
                            });
                            return;
                        }

                        report.Issues.Add(new DiagnosticIssue
                        {
                            Code = "PROXY",
                            Title = "Включён системный прокси: " + server,
                            Detail = isOurs ? "Прокси создан этой утилитой." : "Сторонний прокси может мешать проверке YouTube.",
                            Severity = isOurs ? DiagnosticSeverity.Info : DiagnosticSeverity.Warning
                        });
                    }
                    else
                    {
                        report.Issues.Add(new DiagnosticIssue
                        {
                            Code = "PROXY",
                            Title = "Системный прокси выключен",
                            Severity = DiagnosticSeverity.Ok
                        });
                    }
                }
            }
            catch
            {
            }
        }

        private static async Task CheckTcpTimestampsAsync(
            DiagnosticsReport report,
            bool applyAutoFixes,
            Action<string> log,
            CancellationToken ct)
        {
            ProcessResult show = await ProcessRunner.RunAsync("netsh", "interface tcp show global", 8000, ct, null, ProcessRunner.GetOemEncoding()).ConfigureAwait(false);
            string txt = (show.StdOut ?? string.Empty).ToLowerInvariant();

            bool enabled = false;
            string[] lines = txt.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (string line in lines)
            {
                if (line.Contains("timestamps") || line.Contains("метк"))
                {
                    if (line.Contains("enabled") || line.Contains("включен"))
                    {
                        enabled = true;
                        break;
                    }
                }
            }

            if (enabled)
            {
                report.Issues.Add(new DiagnosticIssue
                {
                    Code = "TCP_TS",
                    Title = "TCP timestamps включены",
                    Severity = DiagnosticSeverity.Ok
                });
                return;
            }

            if (applyAutoFixes)
            {
                log("Включаю TCP timestamps (нужно для zapret)...");
                ProcessResult set = await ProcessRunner.RunAsync("netsh", "interface tcp set global timestamps=enabled", 8000, ct, null, ProcessRunner.GetOemEncoding()).ConfigureAwait(false);
                if (set.ExitCode == 0)
                {
                    report.Issues.Add(new DiagnosticIssue
                    {
                        Code = "TCP_TS",
                        Title = "TCP timestamps были выключены — включены автоматически",
                        Severity = DiagnosticSeverity.Fixed,
                        AutoFixed = true
                    });
                    return;
                }
            }

            report.Issues.Add(new DiagnosticIssue
            {
                Code = "TCP_TS",
                Title = "TCP timestamps выключены",
                Detail = "Некоторые стратегии zapret требуют их включения.",
                Severity = DiagnosticSeverity.Warning
            });
        }

        private static void CheckHostsFile(DiagnosticsReport report)
        {
            try
            {
                string hostsPath = Path.Combine(Environment.SystemDirectory, @"drivers\etc\hosts");
                if (!File.Exists(hostsPath)) return;
                string[] lines = File.ReadAllLines(hostsPath);
                List<string> found = new List<string>();
                foreach (string raw in lines)
                {
                    string line = raw.Trim();
                    if (line.Length == 0 || line.StartsWith("#")) continue;
                    string low = line.ToLowerInvariant();
                    if (low.Contains("youtube.com") || low.Contains("youtu.be") || low.Contains("googlevideo.com"))
                    {
                        found.Add(line);
                    }
                }

                if (found.Count > 0)
                {
                    report.Issues.Add(new DiagnosticIssue
                    {
                        Code = "HOSTS",
                        Title = "В файле hosts найдены записи для YouTube",
                        Detail = string.Join("; ", found.ToArray()),
                        Severity = DiagnosticSeverity.Warning
                    });
                }
            }
            catch
            {
            }
        }

        public static List<string> FindConflictingServiceNames()
        {
            HashSet<string> found = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (string svcName in ConflictingBypassServices)
            {
                if (ServiceExists(svcName))
                {
                    found.Add(svcName);
                }
            }

            // Dynamic scan across ALL registered Windows services (except our own "zapret")
            try
            {
                using (RegistryKey servicesKey = Registry.LocalMachine.OpenSubKey(@"System\CurrentControlSet\Services", false))
                {
                    if (servicesKey != null)
                    {
                        foreach (string name in servicesKey.GetSubKeyNames())
                        {
                            if (name.Equals("zapret", StringComparison.OrdinalIgnoreCase)) continue;
                            if (name.Equals("WinDivert", StringComparison.OrdinalIgnoreCase)) continue;
                            if (name.Equals("WinDivert14", StringComparison.OrdinalIgnoreCase)) continue;
                            try
                            {
                                using (RegistryKey sk = servicesKey.OpenSubKey(name, false))
                                {
                                    if (sk == null) continue;
                                    string img = Convert.ToString(sk.GetValue("ImagePath") ?? string.Empty).ToLowerInvariant();
                                    if (string.IsNullOrEmpty(img)) continue;
                                    foreach (string kw in ConflictingImageKeywords)
                                    {
                                        if (img.Contains(kw))
                                        {
                                            found.Add(name);
                                            break;
                                        }
                                    }
                                }
                            }
                            catch { }
                        }
                    }
                }
            }
            catch { }

            return found.ToList();
        }

        public static List<string> ScanAndCleanStartupConflicts(bool applyAutoFixes, Action<string> log)
        {
            List<string> detected = new List<string>();
            string[] keywords = new string[] { "winws.exe", "winws2.exe", "goodbyedpi", "general (", "zapret-discord-youtube" };

            // 1. HKCU Run autorun entries
            try
            {
                using (RegistryKey runKey = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", applyAutoFixes))
                {
                    if (runKey != null)
                    {
                        foreach (string valName in runKey.GetValueNames())
                        {
                            string cmd = Convert.ToString(runKey.GetValue(valName) ?? string.Empty);
                            string low = (valName + " " + cmd).ToLowerInvariant();
                            bool isMatch = keywords.Any(delegate(string k) { return low.Contains(k); });
                            if (isMatch)
                            {
                                detected.Add("Run: " + valName);
                                if (applyAutoFixes)
                                {
                                    try
                                    {
                                        runKey.DeleteValue(valName, false);
                                        if (log != null) log("Убран конфликтующий автозапуск из реестра: " + valName);
                                    }
                                    catch { }
                                }
                            }
                        }
                    }
                }
            }
            catch { }

            // 2. User & Common Startup folders
            string[] startupFolders = new string[]
            {
                Environment.GetFolderPath(Environment.SpecialFolder.Startup),
                Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup)
            };
            foreach (string folder in startupFolders)
            {
                if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) continue;
                try
                {
                    foreach (string file in Directory.GetFiles(folder))
                    {
                        string name = Path.GetFileName(file) ?? string.Empty;
                        string low = name.ToLowerInvariant();
                        bool isMatch = low.Contains("zapret") || low.Contains("goodbyedpi") || low.Contains("winws") || low.Contains("general");
                        if (isMatch && (low.EndsWith(".lnk") || low.EndsWith(".bat") || low.EndsWith(".cmd")))
                        {
                            detected.Add("Startup: " + name);
                            if (applyAutoFixes)
                            {
                                try
                                {
                                    string backupDir = Path.Combine(AppStateStore.StateDir, "disabled_startup");
                                    Directory.CreateDirectory(backupDir);
                                    string dest = Path.Combine(backupDir, name);
                                    if (File.Exists(dest)) File.Delete(dest);
                                    File.Move(file, dest);
                                    if (log != null) log("Отключён старый автозапуск из папки Startup (сохранён в резерв): " + name);
                                }
                                catch { }
                            }
                        }
                    }
                }
                catch { }
            }

            return detected;
        }

        private static async Task CheckConflictingBypassServicesAsync(
            DiagnosticsReport report,
            bool applyAutoFixes,
            Action<string> log,
            CancellationToken ct)
        {
            List<string> found = FindConflictingServiceNames();

            if (found.Count > 0)
            {
                if (applyAutoFixes)
                {
                    foreach (string svcName in found)
                    {
                        log("Удаляю конфликтующую службу обхода: " + svcName);
                        await ProcessRunner.RunAsync("sc.exe", "stop \"" + svcName + "\"", 8000, ct, null, ProcessRunner.GetOemEncoding()).ConfigureAwait(false);
                        await ProcessRunner.RunAsync("sc.exe", "delete \"" + svcName + "\"", 8000, ct, null, ProcessRunner.GetOemEncoding()).ConfigureAwait(false);
                    }
                    report.Issues.Add(new DiagnosticIssue
                    {
                        Code = "CONFLICT_SVC",
                        Title = "Удалены конфликтующие службы обхода: " + string.Join(", ", found.ToArray()),
                        Severity = DiagnosticSeverity.Fixed,
                        AutoFixed = true
                    });
                }
                else
                {
                    report.Issues.Add(new DiagnosticIssue
                    {
                        Code = "CONFLICT_SVC",
                        Title = "Найдены конфликтующие службы обхода: " + string.Join(", ", found.ToArray()),
                        Severity = DiagnosticSeverity.Error
                    });
                }
            }

            // Kill running goodbyedpi process if present
            if (ProcessRunner.IsProcessRunning("goodbyedpi"))
            {
                if (applyAutoFixes)
                {
                    log("Останавливаю конфликтующий процесс goodbyedpi.exe...");
                    ProcessRunner.KillByName("goodbyedpi");
                    report.Issues.Add(new DiagnosticIssue
                    {
                        Code = "GOODBYEDPI_PROC",
                        Title = "Остановлен конфликтующий процесс GoodbyeDPI",
                        Severity = DiagnosticSeverity.Fixed,
                        AutoFixed = true
                    });
                }
                else
                {
                    report.Issues.Add(new DiagnosticIssue
                    {
                        Code = "GOODBYEDPI_PROC",
                        Title = "Запущен конфликтующий процесс GoodbyeDPI",
                        Severity = DiagnosticSeverity.Warning
                    });
                }
            }

            // Check Startup / Run entries for old bypass launchers
            List<string> startupConflicts = ScanAndCleanStartupConflicts(applyAutoFixes, log);
            if (startupConflicts.Count > 0)
            {
                report.Issues.Add(new DiagnosticIssue
                {
                    Code = "STARTUP_CONFLICT",
                    Title = applyAutoFixes
                        ? ("Отключены старые автозапуски обхода: " + string.Join(", ", startupConflicts.ToArray()))
                        : ("Найдены автозапуски обхода: " + string.Join(", ", startupConflicts.ToArray())),
                    Severity = applyAutoFixes ? DiagnosticSeverity.Fixed : DiagnosticSeverity.Warning,
                    AutoFixed = applyAutoFixes
                });
            }

            // Orphaned WinDivert service when winws.exe / winws2.exe is not running
            bool winwsRunning = ProcessRunner.IsProcessRunning("winws") || ProcessRunner.IsProcessRunning("winws2");
            bool wdRunning = IsServiceRunningOrPending("WinDivert") || IsServiceRunningOrPending("WinDivert14");
            if (!winwsRunning && wdRunning)
            {
                if (applyAutoFixes)
                {
                    log("Обнаружен зависший драйвер WinDivert без winws.exe — очищаю...");
                    await ProcessRunner.RunAsync("net", "stop WinDivert", 8000, ct, null, ProcessRunner.GetOemEncoding()).ConfigureAwait(false);
                    await ProcessRunner.RunAsync("sc.exe", "delete WinDivert", 8000, ct, null, ProcessRunner.GetOemEncoding()).ConfigureAwait(false);
                    await ProcessRunner.RunAsync("net", "stop WinDivert14", 8000, ct, null, ProcessRunner.GetOemEncoding()).ConfigureAwait(false);
                    await ProcessRunner.RunAsync("sc.exe", "delete WinDivert14", 8000, ct, null, ProcessRunner.GetOemEncoding()).ConfigureAwait(false);
                    report.Issues.Add(new DiagnosticIssue
                    {
                        Code = "WINDIVERT_ORPHAN",
                        Title = "Очищен зависший драйвер WinDivert",
                        Severity = DiagnosticSeverity.Fixed,
                        AutoFixed = true
                    });
                }
                else
                {
                    report.Issues.Add(new DiagnosticIssue
                    {
                        Code = "WINDIVERT_ORPHAN",
                        Title = "Драйвер WinDivert завис без процесса winws.exe",
                        Severity = DiagnosticSeverity.Warning
                    });
                }
            }
        }

        private static void CheckThirdPartyConflicts(DiagnosticsReport report)
        {
            if (ProcessRunner.IsProcessRunning("AdguardSvc"))
            {
                report.Issues.Add(new DiagnosticIssue
                {
                    Code = "ADGUARD",
                    Title = "Работает AdGuard (AdguardSvc.exe)",
                    Detail = "Иногда мешает фильтрации трафика zapret.",
                    Severity = DiagnosticSeverity.Warning
                });
            }

            try
            {
                ServiceController[] services = ServiceController.GetServices();
                List<string> vpnSvcs = new List<string>();
                bool hasKiller = false;
                bool hasIntelConn = false;
                bool hasCheckPoint = false;
                bool hasSmartByte = false;

                foreach (ServiceController s in services)
                {
                    string n = (s.ServiceName ?? string.Empty).ToLowerInvariant();
                    string d = (s.DisplayName ?? string.Empty).ToLowerInvariant();
                    bool running = false;
                    try { running = s.Status == ServiceControllerStatus.Running; } catch { }

                    if (n.Contains("killer") || d.Contains("killer")) hasKiller = true;
                    if ((n.Contains("intel") || d.Contains("intel")) && d.Contains("connectivity") && d.Contains("network")) hasIntelConn = true;
                    if (n == "tracsrvwrapper" || n == "epwd") hasCheckPoint = true;
                    if (n.Contains("smartbyte") || d.Contains("smartbyte")) hasSmartByte = true;
                    if (running && (n.Contains("vpn") || n.Contains("happservice") || d.Contains("vpn")))
                    {
                        if (vpnSvcs.Count < 4) vpnSvcs.Add(s.ServiceName);
                    }
                    try { s.Dispose(); } catch { }
                }

                if (hasKiller)
                {
                    report.Issues.Add(new DiagnosticIssue
                    {
                        Code = "KILLER",
                        Title = "Обнаружена служба Killer Network",
                        Detail = "Может конфликтовать с WinDivert/zapret.",
                        Severity = DiagnosticSeverity.Warning
                    });
                }
                if (hasIntelConn)
                {
                    report.Issues.Add(new DiagnosticIssue
                    {
                        Code = "INTEL_CONN",
                        Title = "Обнаружена Intel Connectivity Network Service",
                        Detail = "Может конфликтовать с zapret.",
                        Severity = DiagnosticSeverity.Warning
                    });
                }
                if (hasCheckPoint)
                {
                    report.Issues.Add(new DiagnosticIssue
                    {
                        Code = "CHECKPOINT",
                        Title = "Обнаружен Check Point",
                        Detail = "Может блокировать работу WinDivert.",
                        Severity = DiagnosticSeverity.Warning
                    });
                }
                if (hasSmartByte)
                {
                    report.Issues.Add(new DiagnosticIssue
                    {
                        Code = "SMARTBYTE",
                        Title = "Обнаружена служба SmartByte",
                        Detail = "Рекомендуется отключить при проблемах с видео.",
                        Severity = DiagnosticSeverity.Warning
                    });
                }
                if (vpnSvcs.Count > 0)
                {
                    report.Issues.Add(new DiagnosticIssue
                    {
                        Code = "VPN_ACTIVE",
                        Title = "Активны службы VPN: " + string.Join(", ", vpnSvcs.ToArray()),
                        Detail = "Сторонний VPN может конфликтовать с zapret.",
                        Severity = DiagnosticSeverity.Warning
                    });
                }
            }
            catch
            {
            }
        }

        private static void CheckDnsSanity(DiagnosticsReport report)
        {
            try
            {
                System.Net.IPAddress[] addrs = System.Net.Dns.GetHostAddresses("www.youtube.com");
                if (addrs == null || addrs.Length == 0)
                {
                    report.DnsLooksHijacked = true;
                    report.Issues.Add(new DiagnosticIssue
                    {
                        Code = "DNS",
                        Title = "Не удаётся определить IP-адрес YouTube",
                        Detail = "Вероятно проблема с DNS провайдера.",
                        Severity = DiagnosticSeverity.Warning
                    });
                    return;
                }
                foreach (System.Net.IPAddress ip in addrs)
                {
                    string s = ip.ToString();
                    if (s == "127.0.0.1" || s == "0.0.0.0" || s == "::1" || s.StartsWith("10.") || s.StartsWith("192.168."))
                    {
                        report.DnsLooksHijacked = true;
                        report.Issues.Add(new DiagnosticIssue
                        {
                            Code = "DNS_HIJACK",
                            Title = "Подозрительный DNS-ответ для YouTube: " + s,
                            Detail = "Потребуется включить защищённый DNS (DoH).",
                            Severity = DiagnosticSeverity.Warning
                        });
                        return;
                    }
                }
            }
            catch
            {
                report.DnsLooksHijacked = true;
                report.Issues.Add(new DiagnosticIssue
                {
                    Code = "DNS",
                    Title = "Ошибка DNS при обращении к YouTube",
                    Detail = "При необходимости утилита включит защищённый DNS (DoH).",
                    Severity = DiagnosticSeverity.Warning
                });
            }
        }

        public static bool ServiceExists(string serviceName)
        {
            try
            {
                using (ServiceController sc = new ServiceController(serviceName))
                {
                    ServiceControllerStatus st = sc.Status;
                    return true;
                }
            }
            catch
            {
                return false;
            }
        }

        public static bool IsServiceRunningOrPending(string serviceName)
        {
            try
            {
                using (ServiceController sc = new ServiceController(serviceName))
                {
                    return sc.Status == ServiceControllerStatus.Running
                        || sc.Status == ServiceControllerStatus.StartPending
                        || sc.Status == ServiceControllerStatus.StopPending;
                }
            }
            catch
            {
                return false;
            }
        }
    }
}
