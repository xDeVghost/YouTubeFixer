using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows;

namespace YouTubeFixer
{
    public static class Program
    {
        [STAThread]
        public static int Main(string[] args)
        {
            if (args != null && args.Length > 0 && args[0].Equals("--self-test", StringComparison.OrdinalIgnoreCase))
            {
                string outFile = args.Length > 1 ? args[1] : null;
                return RunSelfTest(outFile);
            }

            bool createdNew;
            using (Mutex mutex = new Mutex(true, @"Local\YouTubeFixer_SingleInstance", out createdNew))
            {
                if (!createdNew)
                {
                    MessageBox.Show("Программа «Помощник YouTube» уже открыта.", "Помощник YouTube",
                        MessageBoxButton.OK, MessageBoxImage.Information);
                    return 0;
                }

                try
                {
                    Application app = new Application();
                    app.DispatcherUnhandledException += delegate(object sender, System.Windows.Threading.DispatcherUnhandledExceptionEventArgs e)
                    {
                        AppStateStore.AppendLog("UI Exception: " + e.Exception.ToString());
                        MessageBox.Show("Произошла неожиданная ошибка:\n" + e.Exception.Message,
                            "Помощник YouTube", MessageBoxButton.OK, MessageBoxImage.Error);
                        e.Handled = true;
                    };
                    MainWindow win = new MainWindow();
                    app.Run(win);
                    return 0;
                }
                catch (Exception ex)
                {
                    AppStateStore.AppendLog("Fatal: " + ex.ToString());
                    MessageBox.Show("Не удалось запустить программу:\n" + ex.Message,
                        "Помощник YouTube", MessageBoxButton.OK, MessageBoxImage.Error);
                    return 1;
                }
            }
        }

        private static int RunSelfTest(string outFile)
        {
            StringBuilder sb = new StringBuilder();
            int failures = 0;

            Action<string> line = delegate(string s)
            {
                sb.AppendLine(s);
            };
            Action<string, bool, string> check = delegate(string name, bool ok, string detail)
            {
                if (!ok) failures++;
                line(string.Format("[{0}] {1}{2}", ok ? "PASS" : "FAIL", name, string.IsNullOrEmpty(detail) ? "" : (" :: " + detail)));
            };

            line("=== YouTubeFixer Self-Test ===");
            line("Time: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            line("BaseDir: " + AppDomain.CurrentDomain.BaseDirectory);

            // 1. Extract zip & parse all strategy bat files in a temp folder
            string tempDir = Path.Combine(Path.GetTempPath(), "ytfixer_selftest_" + Guid.NewGuid().ToString("N"));
            try
            {
                string appDir = AppDomain.CurrentDomain.BaseDirectory;
                string[] zips = Directory.GetFiles(appDir, "*zapret*.zip", SearchOption.TopDirectoryOnly);
                check("Find zapret zip next to exe", zips.Length > 0, zips.Length > 0 ? Path.GetFileName(zips[0]) : "none");

                if (zips.Length > 0)
                {
                    string extracted = ZapretDiscovery.ExtractZapretZipIfNeeded(zips[0], tempDir, null);
                    check("Extract zip cleanly", !string.IsNullOrEmpty(extracted) && ZapretDiscovery.IsZapretRoot(extracted), extracted ?? "null");

                    if (!string.IsNullOrEmpty(extracted))
                    {
                        string ver = ZapretDiscovery.DetectVersion(extracted);
                        check("Detect version from service.bat", ver != "unknown", "v" + ver);

                        ZapretEngine.EnsureUserLists(extracted);
                        bool userListsOk = File.Exists(Path.Combine(extracted, @"lists\ipset-exclude-user.txt"))
                                        && File.Exists(Path.Combine(extracted, @"lists\list-general-user.txt"))
                                        && File.Exists(Path.Combine(extracted, @"lists\list-exclude-user.txt"));
                        check("EnsureUserLists creates 3 user files", userListsOk, "");

                        ZapretEngine.EnsureYouTubeDomainsInLists(extracted);

                        List<string> bats = ZapretDiscovery.GetStrategyBatFiles(extracted);
                        check("Discover strategy bat files", bats.Count > 0, "count=" + bats.Count);

                        int parseFails = 0;
                        int unexpandedVars = 0;
                        List<string> badDetails = new List<string>();
                        foreach (string bat in bats)
                        {
                            ZapretStrategy strat = ZapretEngine.ParseStrategyBat(bat, extracted);
                            if (!strat.ParseOk)
                            {
                                parseFails++;
                                badDetails.Add(Path.GetFileName(bat) + ": " + strat.ParseError);
                            }
                            else if (strat.Arguments.Contains("%BIN%") || strat.Arguments.Contains("%LISTS%")
                                  || strat.Arguments.Contains("%GameFilter") || strat.Arguments.Contains("^!"))
                            {
                                unexpandedVars++;
                                badDetails.Add(Path.GetFileName(bat) + ": unexpanded var/escape");
                            }
                        }
                        check("Parse all strategy bats cleanly", parseFails == 0 && unexpandedVars == 0,
                            string.Format("total={0}, parseFails={1}, unexpanded={2} {3}",
                                bats.Count, parseFails, unexpandedVars, string.Join("; ", badDetails.ToArray())));
                    }
                }
            }
            catch (Exception ex)
            {
                check("Zip/Strategy test exception", false, ex.Message);
            }
            finally
            {
                try { if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true); } catch { }
            }

            // 2. Test SingBoxManager URI parsing & config JSON generation
            string vmessPayload = Convert.ToBase64String(Encoding.UTF8.GetBytes("{\"v\":\"2\",\"ps\":\"TestVMess\",\"add\":\"example.com\",\"port\":\"443\",\"id\":\"11111111-1111-1111-1111-111111111111\",\"aid\":\"0\",\"scy\":\"auto\",\"net\":\"ws\",\"type\":\"none\",\"host\":\"cdn.example.com\",\"path\":\"/ws\",\"tls\":\"tls\",\"sni\":\"cdn.example.com\"}"));
            string ssLegacy = Convert.ToBase64String(Encoding.UTF8.GetBytes("aes-256-gcm:secretpass@1.2.3.4:8388"));
            string ssSip002User = Convert.ToBase64String(Encoding.UTF8.GetBytes("chacha20-ietf-poly1305:mypass"));
            string[] sampleUris = new string[]
            {
                "vless://11111111-1111-1111-1111-111111111111@example.com:443?encryption=none&security=reality&sni=www.microsoft.com&fp=chrome&pbk=PUBKEY123&sid=abcd&flow=xtls-rprx-vision#RealityServer",
                "vless://22222222-2222-2222-2222-222222222222@example.org:443?security=tls&type=ws&host=ws.example.org&path=%2Fstream&sni=ws.example.org#TlsWs",
                "trojan://pass123@tr.example.com:443?sni=tr.example.com&fp=firefox#TrojanSrv",
                "ss://" + ssSip002User + "@5.6.7.8:443#Sip002",
                "ss://" + ssLegacy + "#LegacySS",
                "vmess://" + vmessPayload,
                "hy2://hypass@hy.example.com:443?sni=hy.example.com&obfs=salamander&obfs-password=obfpw#Hy2Srv"
            };

            JavaScriptSerializer ser = new JavaScriptSerializer();
            foreach (string uri in sampleUris)
            {
                try
                {
                    string lbl;
                    string json = SingBoxManager.BuildConfigJson(uri, VpnRoutingMode.OnlyYouTube, out lbl);
                    Dictionary<string, object> parsed = ser.Deserialize<Dictionary<string, object>>(json);
                    bool noDeprecated = !json.Contains("\"geosite\"") && !json.Contains("\"sniff\"");
                    check("SingBox parse " + uri.Substring(0, uri.IndexOf(':')), parsed != null && noDeprecated, "label=" + lbl);
                }
                catch (Exception ex)
                {
                    check("SingBox parse " + uri.Substring(0, Math.Min(10, uri.Length)), false, ex.Message);
                }
            }

            // 2b. Test all 3 VPN routing modes
            try
            {
                string l1, l2, l3;
                string jYt = SingBoxManager.BuildConfigJson(sampleUris[0], VpnRoutingMode.OnlyYouTube, out l1);
                string jFor = SingBoxManager.BuildConfigJson(sampleUris[0], VpnRoutingMode.ForeignOnly, out l2);
                string jAll = SingBoxManager.BuildConfigJson(sampleUris[0], VpnRoutingMode.AllTraffic, out l3);

                check("Routing OnlyYouTube", jYt.Contains("\"youtube.com\"") && jYt.Contains("\"final\":\"direct\""), "");
                check("Routing ForeignOnly", jFor.Contains("\"gosuslugi.ru\"") && jFor.Contains("\"sberbank.ru\"") && jFor.Contains("\"ru\"") && jFor.Contains("\"final\":\"proxy\""), "");
                check("Routing AllTraffic", jAll.Contains("\"ip_is_private\":true") && !jAll.Contains("\"domain_suffix\"") && jAll.Contains("\"final\":\"proxy\""), "");
            }
            catch (Exception ex)
            {
                check("Routing modes exception", false, ex.Message);
            }

            // 2c. Test subscription parsing (plain text, Base64, sing-box JSON)
            try
            {
                string plainSub = sampleUris[0] + "\n" + sampleUris[2] + "\n";
                List<SingBoxCandidate> cPlain = SingBoxManager.ExtractCandidatesFromSubscriptionText(plainSub);
                check("Subscription plain-text", cPlain.Count == 2, "count=" + cPlain.Count);

                string b64Sub = Convert.ToBase64String(Encoding.UTF8.GetBytes(plainSub));
                List<SingBoxCandidate> cB64 = SingBoxManager.ExtractCandidatesFromSubscriptionText(b64Sub);
                check("Subscription Base64", cB64.Count == 2, "count=" + cB64.Count);

                string jsonSub = "{\"outbounds\":[{\"type\":\"vless\",\"tag\":\"NL-1\",\"server\":\"nl.example.com\",\"server_port\":443,\"uuid\":\"11111111-1111-1111-1111-111111111111\"},{\"type\":\"direct\",\"tag\":\"direct\"}]}";
                List<SingBoxCandidate> cJson = SingBoxManager.ExtractCandidatesFromSubscriptionText(jsonSub);
                check("Subscription sing-box JSON", cJson.Count == 1 && cJson[0].Label == "NL-1", "count=" + cJson.Count);
            }
            catch (Exception ex)
            {
                check("Subscription parsing exception", false, ex.Message);
            }

            // 2d. Synthetic zapret 2.0.0 parsing check (winws2.exe, blank lines after '^', %LUA%, %YoutubeWS*%)
            string tmpV2 = Path.Combine(Path.GetTempPath(), "ytfixer_v2syn_" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(Path.Combine(tmpV2, "bin"));
                Directory.CreateDirectory(Path.Combine(tmpV2, "lua"));
                File.WriteAllText(Path.Combine(tmpV2, @"bin\winws2.exe"), "");
                File.WriteAllText(Path.Combine(tmpV2, @"lua\wssize-compensate.lua"), "");
                File.WriteAllText(Path.Combine(tmpV2, @"lua\wssize-retry.lua"), "");
                string batV2 = Path.Combine(tmpV2, "general.bat");
                string batText = "@echo off\r\n"
                    + "set \"BIN=%~dp0bin\\\"\r\n"
                    + "set \"LISTS=%~dp0lists\\\"\r\n"
                    + "set \"LUA=%~dp0lua\\\"\r\n"
                    + "start \"zapret: %~n0\" /min \"%BIN%winws2.exe\" --wf-tcp-out=443,%GameFilterTCP% %YoutubeWSOptions% ^\r\n"
                    + "\r\n"
                    + "--lua-init=@\"%LUA%blobs.lua\" ^\r\n"
                    + "\r\n"
                    + "%YoutubeWSProfile% ^\r\n"
                    + "--name=\"Youtube\" --filter-tcp=443 --hostlist=\"%LISTS%list-google.txt\"\r\n";
                File.WriteAllText(batV2, batText, Encoding.UTF8);
                ZapretStrategy sv2 = ZapretEngine.ParseStrategyBat(batV2, tmpV2);
                bool v2Ok = sv2.ParseOk
                    && sv2.WinwsPath.EndsWith("winws2.exe", StringComparison.OrdinalIgnoreCase)
                    && sv2.Arguments.Contains("blobs.lua")
                    && sv2.Arguments.Contains("wssize-compensate.lua")
                    && sv2.Arguments.Contains("list-google.txt")
                    && !sv2.Arguments.Contains("%LUA%")
                    && !sv2.Arguments.Contains("%YoutubeWS");
                check("Zapret v2 synthetic bat parse", v2Ok, sv2.ParseOk ? ("exe=" + Path.GetFileName(sv2.WinwsPath)) : sv2.ParseError);
            }
            catch (Exception ex)
            {
                check("Zapret v2 synthetic exception", false, ex.Message);
            }
            finally
            {
                try { if (Directory.Exists(tmpV2)) Directory.Delete(tmpV2, true); } catch { }
            }

            // 2e. NetworkProfileStore detection & persistence round-trip
            string tmpNetDb = Path.Combine(Path.GetTempPath(), "ytfixer_netdb_" + Guid.NewGuid().ToString("N") + ".json");
            try
            {
                NetworkIdentity net = NetworkProfileStore.DetectCurrentNetworkAsync(CancellationToken.None).GetAwaiter().GetResult();
                check("Network detection", net != null && !string.IsNullOrEmpty(net.Id) && !string.IsNullOrEmpty(net.DisplayName),
                    net != null ? (net.DisplayName + " | id=" + net.Id + " | gw=" + net.GatewayIp) : "null");

                NetworkProfileRecord rec = new NetworkProfileRecord();
                rec.NetworkId = net != null ? net.Id : "deadbeef01020304";
                rec.DisplayName = net != null ? net.DisplayName : "Test";
                rec.Method = FallbackMethod.ZapretService.ToString();
                rec.ZapretVersion = "2.0.0";
                rec.ZapretStrategy = "general (ALT9)";
                rec.ZapretIpsetMode = "none";
                NetworkProfileStore.SaveProfile(rec, tmpNetDb);

                NetworkProfileRecord loaded = NetworkProfileStore.FindByNetworkId(rec.NetworkId, tmpNetDb);
                check("NetworkProfileStore round-trip", loaded != null && loaded.ZapretStrategy == "general (ALT9)",
                    loaded != null ? (loaded.Method + " / " + loaded.ZapretStrategy) : "null");
            }
            catch (Exception ex)
            {
                check("NetworkProfileStore exception", false, ex.Message);
            }
            finally
            {
                try { if (File.Exists(tmpNetDb)) File.Delete(tmpNetDb); } catch { }
            }

            // 2f. Read-only conflict scan (services + startup/run)
            try
            {
                List<string> confSvcs = SystemDiagnostics.FindConflictingServiceNames();
                List<string> confStart = SystemDiagnostics.ScanAndCleanStartupConflicts(false, null);
                check("Conflict scan read-only", confSvcs != null && confStart != null,
                    string.Format("services={0}, startup={1}", confSvcs.Count, confStart.Count));
            }
            catch (Exception ex)
            {
                check("Conflict scan exception", false, ex.Message);
            }

            // 3. Read-only SystemDiagnostics
            try
            {
                DiagnosticsReport diag = SystemDiagnostics.RunDiagnosticsAsync(false, null, CancellationToken.None).GetAwaiter().GetResult();
                check("SystemDiagnostics read-only", diag != null && diag.Issues.Count > 0,
                    string.Format("internet={0}, dnsHijack={1}, issues={2}", diag.GeneralInternetOk, diag.DnsLooksHijacked, diag.Issues.Count));
                foreach (DiagnosticIssue di in diag.Issues)
                {
                    line(string.Format("  - [{0}] {1}", di.Severity, di.Title));
                }
            }
            catch (Exception ex)
            {
                check("SystemDiagnostics exception", false, ex.Message);
            }

            // 4. Read-only YouTubeTester
            try
            {
                YouTubeCheckResult yt = YouTubeTester.CheckCurrentYouTubeAsync(CancellationToken.None).GetAwaiter().GetResult();
                check("YouTubeTester read-only", yt != null,
                    string.Format("status={0}, site={1}, img={2}, redir={3}, vidTested={4}, vidOk={5}, speed={6:0}KB/s, method={7}",
                        yt.Status, yt.SiteOk, yt.ImageOk, yt.RedirectorOk, yt.VideoStreamTested, yt.VideoStreamOk, yt.VideoSpeedKBps, yt.ActiveMethod));
                foreach (YouTubeProbeDetail d in yt.Details)
                {
                    line(string.Format("  - {0}: ok={1}, code={2}, bytes={3}, time={4:0.00}s, msg={5}",
                        d.Name, d.Ok, d.HttpCode, d.BytesDownloaded, d.TimeSeconds, d.Message));
                }
            }
            catch (Exception ex)
            {
                check("YouTubeTester exception", false, ex.Message);
            }

            // 5. WPF MainWindow instantiation sanity check
            try
            {
                MainWindow w = new MainWindow();
                bool ok = w != null && !string.IsNullOrEmpty(w.Title);
                check("WPF MainWindow init", ok, w != null ? w.Title : "null");
            }
            catch (Exception ex)
            {
                check("WPF MainWindow init", false, ex.Message);
            }

            line(string.Format("=== DONE: {0} failure(s) ===", failures));
            string reportText = sb.ToString();
            if (!string.IsNullOrEmpty(outFile))
            {
                File.WriteAllText(outFile, reportText, Encoding.UTF8);
            }
            return failures == 0 ? 0 : 1;
        }
    }
}
