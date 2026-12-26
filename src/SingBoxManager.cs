using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace YouTubeFixer
{
    public class SingBoxCandidate
    {
        public string Label { get; set; }
        public Dictionary<string, object> Outbound { get; set; }

        public SingBoxCandidate()
        {
            Label = string.Empty;
        }
    }

    public class SingBoxConnectResult
    {
        public bool Success { get; set; }
        public string ErrorMessage { get; set; }
        public string ServerLabel { get; set; }
        public VpnRoutingMode RoutingMode { get; set; }
        public YouTubeCheckResult CheckResult { get; set; }

        public SingBoxConnectResult()
        {
            ErrorMessage = string.Empty;
            ServerLabel = string.Empty;
            RoutingMode = VpnRoutingMode.ForeignOnly;
        }
    }

    public static class SingBoxManager
    {
        public const int LocalMixedPort = 10809;
        public const string TaskName = "YouTubeFixer_SingBox";
        public static readonly string WorkDir = @"C:\zapret\fallback\sing-box";
        public static readonly string ConfigPath = @"C:\zapret\fallback\sing-box\config.json";

        private static readonly string[] YouTubeDomainSuffixes = new string[]
        {
            "youtube.com",
            "youtu.be",
            "googlevideo.com",
            "ytimg.com",
            "ggpht.com",
            "youtube-nocookie.com",
            "youtubei.googleapis.com",
            "youtubekids.com",
            "youtube.googleapis.com",
            "yt-video-upload.l.google.com",
            "wide-youtube.l.google.com"
        };

        private static readonly string[] RussianDirectDomainSuffixes = new string[]
        {
            "ru",
            "рф",
            "xn--p1ai",
            "su",
            "by",
            "gosuslugi.ru",
            "sberbank.ru",
            "tbank.ru",
            "tinkoff.ru",
            "vtb.ru",
            "alfabank.ru",
            "vk.com",
            "vk.me",
            "userapi.com",
            "yandex.ru",
            "yandex.net",
            "yandex.com",
            "ya.ru",
            "yastatic.net",
            "mail.ru",
            "ok.ru",
            "ozon.ru",
            "wildberries.ru",
            "wbstatic.net",
            "avito.ru",
            "rutube.ru",
            "kinopoisk.ru",
            "2gis.ru",
            "2gis.com",
            "hh.ru",
            "nalog.ru",
            "mos.ru",
            "rzd.ru",
            "aeroflot.ru",
            "megafon.ru",
            "mts.ru",
            "beeline.ru",
            "tele2.ru",
            "rostelecom.ru",
            "rt.ru",
            "pikabu.ru",
            "habr.com",
            "dzen.ru",
            "rbc.ru",
            "ria.ru",
            "lenta.ru",
            "dns-shop.ru",
            "citilink.ru",
            "mvideo.ru",
            "eldorado.ru",
            "lamoda.ru",
            "cdek.ru",
            "pochta.ru",
            "kaspersky.ru",
            "kaspersky.com",
            "drweb.ru",
            "1c.ru",
            "kontur.ru",
            "tutu.ru",
            "cian.ru",
            "auto.ru",
            "drom.ru",
            "ivi.ru",
            "okko.tv",
            "wink.ru",
            "kion.ru"
        };

        private static readonly string[] SupportedProxyTypes = new string[]
        {
            "vless", "trojan", "shadowsocks", "vmess", "hysteria2"
        };

        public static string BuildConfigJson(string rawUri, VpnRoutingMode routingMode, out string serverLabel)
        {
            serverLabel = string.Empty;
            if (string.IsNullOrWhiteSpace(rawUri))
            {
                throw new ArgumentException("Пустая строка VPN-ключа.");
            }

            string uri = rawUri.Trim();
            Dictionary<string, object> outbound = ParseProxyUri(uri, out serverLabel);
            return BuildConfigFromOutbound(outbound, routingMode);
        }

        public static string BuildConfigFromOutbound(Dictionary<string, object> outbound, VpnRoutingMode routingMode)
        {
            // Clone so we never mutate the caller's dictionary unexpectedly
            Dictionary<string, object> ob = new Dictionary<string, object>(outbound);
            ob["tag"] = "proxy";

            Dictionary<string, object> inbound = new Dictionary<string, object>();
            inbound["type"] = "mixed";
            inbound["tag"] = "mixed-in";
            inbound["listen"] = "127.0.0.1";
            inbound["listen_port"] = LocalMixedPort;

            Dictionary<string, object> directOut = new Dictionary<string, object>();
            directOut["type"] = "direct";
            directOut["tag"] = "direct";

            List<object> rules = new List<object>();

            Dictionary<string, object> privateRule = new Dictionary<string, object>();
            privateRule["ip_is_private"] = true;
            privateRule["outbound"] = "direct";
            rules.Add(privateRule);

            string finalOutbound;
            if (routingMode == VpnRoutingMode.OnlyYouTube)
            {
                Dictionary<string, object> ytRule = new Dictionary<string, object>();
                ytRule["domain_suffix"] = YouTubeDomainSuffixes;
                ytRule["outbound"] = "proxy";
                rules.Add(ytRule);
                finalOutbound = "direct";
            }
            else if (routingMode == VpnRoutingMode.ForeignOnly)
            {
                Dictionary<string, object> ruRule = new Dictionary<string, object>();
                ruRule["domain_suffix"] = RussianDirectDomainSuffixes;
                ruRule["outbound"] = "direct";
                rules.Add(ruRule);
                finalOutbound = "proxy";
            }
            else
            {
                // AllTraffic
                finalOutbound = "proxy";
            }

            Dictionary<string, object> route = new Dictionary<string, object>();
            route["rules"] = rules;
            route["final"] = finalOutbound;

            Dictionary<string, object> log = new Dictionary<string, object>();
            log["level"] = "warn";

            Dictionary<string, object> config = new Dictionary<string, object>();
            config["log"] = log;
            config["inbounds"] = new object[] { inbound };
            config["outbounds"] = new object[] { ob, directOut };
            config["route"] = route;

            JavaScriptSerializer ser = new JavaScriptSerializer();
            return ser.Serialize(config);
        }

        public static List<SingBoxCandidate> ExtractCandidatesFromSubscriptionText(string rawText)
        {
            List<SingBoxCandidate> candidates = new List<SingBoxCandidate>();
            if (string.IsNullOrWhiteSpace(rawText)) return candidates;

            string trimmed = rawText.Trim();

            // 1. Check if it's a sing-box JSON configuration
            if (trimmed.StartsWith("{"))
            {
                try
                {
                    JavaScriptSerializer ser = new JavaScriptSerializer();
                    ser.MaxJsonLength = int.MaxValue;
                    Dictionary<string, object> root = ser.Deserialize<Dictionary<string, object>>(trimmed);
                    if (root != null && root.ContainsKey("outbounds") && root["outbounds"] is ArrayList)
                    {
                        ArrayList arr = (ArrayList)root["outbounds"];
                        foreach (object item in arr)
                        {
                            Dictionary<string, object> ob = item as Dictionary<string, object>;
                            if (ob == null || !ob.ContainsKey("type")) continue;
                            string type = Convert.ToString(ob["type"] ?? string.Empty).ToLowerInvariant();
                            if (!SupportedProxyTypes.Contains(type)) continue;
                            if (!ob.ContainsKey("server")) continue;

                            SingBoxCandidate c = new SingBoxCandidate();
                            string tag = ob.ContainsKey("tag") ? Convert.ToString(ob["tag"] ?? string.Empty) : string.Empty;
                            string server = Convert.ToString(ob["server"] ?? string.Empty);
                            c.Label = !string.IsNullOrEmpty(tag) ? tag : (type.ToUpperInvariant() + " " + server);
                            c.Outbound = ob;
                            candidates.Add(c);
                        }
                        if (candidates.Count > 0) return candidates;
                    }
                }
                catch { }
            }

            // 2. Try parsing lines directly as proxy URIs
            AddUriLines(candidates, trimmed);
            if (candidates.Count > 0) return candidates;

            // 3. Try Base64 decoding (standard or URL-safe) and parse resulting lines
            try
            {
                string compact = trimmed.Replace("\r", "").Replace("\n", "").Replace(" ", "");
                string decoded = DecodeBase64Flexible(compact);
                if (!string.IsNullOrWhiteSpace(decoded))
                {
                    AddUriLines(candidates, decoded);
                }
            }
            catch { }

            return candidates;
        }

        private static void AddUriLines(List<SingBoxCandidate> list, string text)
        {
            string[] lines = text.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (string raw in lines)
            {
                string line = raw.Trim();
                if (string.IsNullOrEmpty(line)) continue;
                string low = line.ToLowerInvariant();
                if (!low.StartsWith("vless://")
                    && !low.StartsWith("trojan://")
                    && !low.StartsWith("ss://")
                    && !low.StartsWith("vmess://")
                    && !low.StartsWith("hy2://")
                    && !low.StartsWith("hysteria2://"))
                {
                    continue;
                }
                try
                {
                    string lbl;
                    Dictionary<string, object> ob = ParseProxyUri(line, out lbl);
                    SingBoxCandidate c = new SingBoxCandidate();
                    c.Label = lbl;
                    c.Outbound = ob;
                    list.Add(c);
                }
                catch { }
            }
        }

        public static async Task<string> FetchSubscriptionTextAsync(string url, Action<string> log, CancellationToken ct)
        {
            try
            {
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12 | SecurityProtocolType.Tls13;
                using (HttpClient client = new HttpClient())
                {
                    client.Timeout = TimeSpan.FromSeconds(15);
                    client.DefaultRequestHeaders.UserAgent.ParseAdd("v2rayN/6.50");
                    string text = await client.GetStringAsync(url).ConfigureAwait(false);
                    if (!string.IsNullOrWhiteSpace(text)) return text;
                }
            }
            catch (Exception ex)
            {
                if (log != null) log("Прямая загрузка подписки не удалась (" + ex.Message + "), пробую через curl...");
            }

            // Fallback via curl.exe using active system proxy if present
            string proxy = YouTubeTester.GetCurrentSystemProxyUrl();
            string proxyArg = string.IsNullOrEmpty(proxy) ? "--noproxy \"*\"" : ("--proxy \"" + proxy + "\"");
            string curlArgs = proxyArg + " -s -L -m 15 --connect-timeout 6 --ssl-revoke-best-effort -A \"v2rayN/6.50\" \"" + url + "\"";
            ProcessResult pr = await ProcessRunner.RunAsync(ProcessRunner.GetCurlPath(), curlArgs, 18000, ct).ConfigureAwait(false);
            if (pr.ExitCode == 0 && !string.IsNullOrWhiteSpace(pr.StdOut))
            {
                return pr.StdOut;
            }
            throw new InvalidOperationException("Не удалось скачать подписку по ссылке.");
        }

        public static Dictionary<string, object> ParseProxyUri(string uriText, out string serverLabel)
        {
            string lower = uriText.ToLowerInvariant();
            if (lower.StartsWith("vless://"))
            {
                return ParseVless(uriText, out serverLabel);
            }
            if (lower.StartsWith("trojan://"))
            {
                return ParseTrojan(uriText, out serverLabel);
            }
            if (lower.StartsWith("ss://"))
            {
                return ParseShadowsocks(uriText, out serverLabel);
            }
            if (lower.StartsWith("vmess://"))
            {
                return ParseVmess(uriText, out serverLabel);
            }
            if (lower.StartsWith("hy2://") || lower.StartsWith("hysteria2://"))
            {
                return ParseHysteria2(uriText, out serverLabel);
            }
            throw new NotSupportedException("Неподдерживаемый формат ключа. Поддерживаются: vless://, trojan://, ss://, vmess://, hy2:// или ссылка на подписку https://...");
        }

        private static Dictionary<string, object> ParseVless(string raw, out string serverLabel)
        {
            Uri u = new Uri(raw);
            string uuid = Uri.UnescapeDataString(u.UserInfo);
            if (string.IsNullOrEmpty(uuid)) throw new ArgumentException("В ссылке VLESS отсутствует UUID.");
            string host = u.Host.Trim('[', ']');
            int port = u.Port > 0 ? u.Port : 443;
            Dictionary<string, string> q = ParseQuery(u.Query);
            string fragment = UnescapeFragment(u.Fragment);
            serverLabel = string.IsNullOrEmpty(fragment) ? ("VLESS " + host) : fragment;

            Dictionary<string, object> ob = new Dictionary<string, object>();
            ob["type"] = "vless";
            ob["server"] = host;
            ob["server_port"] = port;
            ob["uuid"] = uuid;

            string flow = GetParam(q, "flow");
            if (!string.IsNullOrEmpty(flow)) ob["flow"] = flow;

            string security = GetParam(q, "security").ToLowerInvariant();
            string sni = GetParam(q, "sni");
            if (string.IsNullOrEmpty(sni)) sni = GetParam(q, "peer");
            if (string.IsNullOrEmpty(sni)) sni = host;
            string fp = GetParam(q, "fp");
            if (string.IsNullOrEmpty(fp)) fp = "chrome";

            if (security == "reality")
            {
                Dictionary<string, object> tls = new Dictionary<string, object>();
                tls["enabled"] = true;
                tls["server_name"] = sni;
                tls["utls"] = new Dictionary<string, object> { { "enabled", true }, { "fingerprint", fp } };
                Dictionary<string, object> reality = new Dictionary<string, object>();
                reality["enabled"] = true;
                reality["public_key"] = GetParam(q, "pbk");
                string sid = GetParam(q, "sid");
                if (!string.IsNullOrEmpty(sid)) reality["short_id"] = sid;
                tls["reality"] = reality;
                ob["tls"] = tls;
            }
            else if (security == "tls")
            {
                Dictionary<string, object> tls = new Dictionary<string, object>();
                tls["enabled"] = true;
                tls["server_name"] = sni;
                if (GetParam(q, "allowInsecure") == "1" || GetParam(q, "insecure") == "1")
                {
                    tls["insecure"] = true;
                }
                if (!string.IsNullOrEmpty(fp))
                {
                    tls["utls"] = new Dictionary<string, object> { { "enabled", true }, { "fingerprint", fp } };
                }
                string alpn = GetParam(q, "alpn");
                if (!string.IsNullOrEmpty(alpn))
                {
                    tls["alpn"] = alpn.Split(',');
                }
                ob["tls"] = tls;
            }

            Dictionary<string, object> transport = BuildTransport(q);
            if (transport != null) ob["transport"] = transport;

            return ob;
        }

        private static Dictionary<string, object> ParseTrojan(string raw, out string serverLabel)
        {
            Uri u = new Uri(raw);
            string password = Uri.UnescapeDataString(u.UserInfo);
            string host = u.Host.Trim('[', ']');
            int port = u.Port > 0 ? u.Port : 443;
            Dictionary<string, string> q = ParseQuery(u.Query);
            string fragment = UnescapeFragment(u.Fragment);
            serverLabel = string.IsNullOrEmpty(fragment) ? ("Trojan " + host) : fragment;

            Dictionary<string, object> ob = new Dictionary<string, object>();
            ob["type"] = "trojan";
            ob["server"] = host;
            ob["server_port"] = port;
            ob["password"] = password;

            string sni = GetParam(q, "sni");
            if (string.IsNullOrEmpty(sni)) sni = GetParam(q, "peer");
            if (string.IsNullOrEmpty(sni)) sni = host;

            Dictionary<string, object> tls = new Dictionary<string, object>();
            tls["enabled"] = true;
            tls["server_name"] = sni;
            if (GetParam(q, "allowInsecure") == "1" || GetParam(q, "insecure") == "1")
            {
                tls["insecure"] = true;
            }
            string fp = GetParam(q, "fp");
            if (!string.IsNullOrEmpty(fp))
            {
                tls["utls"] = new Dictionary<string, object> { { "enabled", true }, { "fingerprint", fp } };
            }
            ob["tls"] = tls;

            Dictionary<string, object> transport = BuildTransport(q);
            if (transport != null) ob["transport"] = transport;

            return ob;
        }

        private static Dictionary<string, object> ParseShadowsocks(string raw, out string serverLabel)
        {
            string rest = raw.Substring("ss://".Length);
            string fragment = string.Empty;
            int hashIdx = rest.IndexOf('#');
            if (hashIdx >= 0)
            {
                fragment = UnescapeFragment(rest.Substring(hashIdx + 1));
                rest = rest.Substring(0, hashIdx);
            }
            int qIdx = rest.IndexOf('?');
            if (qIdx >= 0) rest = rest.Substring(0, qIdx);

            string method = string.Empty;
            string password = string.Empty;
            string host = string.Empty;
            int port = 0;

            int atIdx = rest.LastIndexOf('@');
            if (atIdx >= 0)
            {
                string userPart = Uri.UnescapeDataString(rest.Substring(0, atIdx));
                string hostPart = rest.Substring(atIdx + 1);
                if (!userPart.Contains(":"))
                {
                    userPart = DecodeBase64Flexible(userPart);
                }
                int colon = userPart.IndexOf(':');
                if (colon <= 0) throw new ArgumentException("Некорректные данные авторизации в ss://.");
                method = userPart.Substring(0, colon);
                password = userPart.Substring(colon + 1);
                ParseHostPort(hostPart, out host, out port);
            }
            else
            {
                string decoded = DecodeBase64Flexible(rest);
                int dAt = decoded.LastIndexOf('@');
                if (dAt <= 0) throw new ArgumentException("Некорректный формат ссылки ss://.");
                string cred = decoded.Substring(0, dAt);
                string hp = decoded.Substring(dAt + 1);
                int colon = cred.IndexOf(':');
                if (colon <= 0) throw new ArgumentException("Некорректные данные авторизации в ss://.");
                method = cred.Substring(0, colon);
                password = cred.Substring(colon + 1);
                ParseHostPort(hp, out host, out port);
            }

            serverLabel = string.IsNullOrEmpty(fragment) ? ("SS " + host) : fragment;

            Dictionary<string, object> ob = new Dictionary<string, object>();
            ob["type"] = "shadowsocks";
            ob["server"] = host;
            ob["server_port"] = port;
            ob["method"] = method;
            ob["password"] = password;
            return ob;
        }

        private static Dictionary<string, object> ParseVmess(string raw, out string serverLabel)
        {
            string b64 = raw.Substring("vmess://".Length).Trim();
            string json = DecodeBase64Flexible(b64);
            JavaScriptSerializer ser = new JavaScriptSerializer();
            Dictionary<string, object> d = ser.Deserialize<Dictionary<string, object>>(json);
            if (d == null) throw new ArgumentException("Не удалось разобрать JSON внутри vmess://.");

            string host = GetDictStr(d, "add");
            int port = 443;
            int.TryParse(GetDictStr(d, "port"), out port);
            string uuid = GetDictStr(d, "id");
            int aid = 0;
            int.TryParse(GetDictStr(d, "aid"), out aid);
            string ps = GetDictStr(d, "ps");
            serverLabel = string.IsNullOrEmpty(ps) ? ("VMess " + host) : ps;

            Dictionary<string, object> ob = new Dictionary<string, object>();
            ob["type"] = "vmess";
            ob["server"] = host;
            ob["server_port"] = port;
            ob["uuid"] = uuid;
            ob["security"] = string.IsNullOrEmpty(GetDictStr(d, "scy")) ? "auto" : GetDictStr(d, "scy");
            ob["alter_id"] = aid;

            string tlsStr = GetDictStr(d, "tls").ToLowerInvariant();
            if (tlsStr == "tls")
            {
                string sni = GetDictStr(d, "sni");
                if (string.IsNullOrEmpty(sni)) sni = GetDictStr(d, "host");
                if (string.IsNullOrEmpty(sni)) sni = host;
                Dictionary<string, object> tls = new Dictionary<string, object>();
                tls["enabled"] = true;
                tls["server_name"] = sni;
                ob["tls"] = tls;
            }

            string net = GetDictStr(d, "net").ToLowerInvariant();
            if (net == "ws")
            {
                Dictionary<string, object> tr = new Dictionary<string, object>();
                tr["type"] = "ws";
                string path = GetDictStr(d, "path");
                tr["path"] = string.IsNullOrEmpty(path) ? "/" : path;
                string wsHost = GetDictStr(d, "host");
                if (!string.IsNullOrEmpty(wsHost))
                {
                    tr["headers"] = new Dictionary<string, object> { { "Host", wsHost } };
                }
                ob["transport"] = tr;
            }
            else if (net == "grpc")
            {
                Dictionary<string, object> tr = new Dictionary<string, object>();
                tr["type"] = "grpc";
                tr["service_name"] = GetDictStr(d, "path");
                ob["transport"] = tr;
            }

            return ob;
        }

        private static Dictionary<string, object> ParseHysteria2(string raw, out string serverLabel)
        {
            string normalized = raw;
            if (raw.StartsWith("hy2://", StringComparison.OrdinalIgnoreCase))
            {
                normalized = "hysteria2://" + raw.Substring("hy2://".Length);
            }
            Uri u = new Uri(normalized);
            string password = Uri.UnescapeDataString(u.UserInfo);
            string host = u.Host.Trim('[', ']');
            int port = u.Port > 0 ? u.Port : 443;
            Dictionary<string, string> q = ParseQuery(u.Query);
            string fragment = UnescapeFragment(u.Fragment);
            serverLabel = string.IsNullOrEmpty(fragment) ? ("Hysteria2 " + host) : fragment;

            Dictionary<string, object> ob = new Dictionary<string, object>();
            ob["type"] = "hysteria2";
            ob["server"] = host;
            ob["server_port"] = port;
            ob["password"] = password;

            string obfs = GetParam(q, "obfs");
            string obfsPass = GetParam(q, "obfs-password");
            if (!string.IsNullOrEmpty(obfs))
            {
                Dictionary<string, object> od = new Dictionary<string, object>();
                od["type"] = obfs;
                if (!string.IsNullOrEmpty(obfsPass)) od["password"] = obfsPass;
                ob["obfs"] = od;
            }

            string sni = GetParam(q, "sni");
            if (string.IsNullOrEmpty(sni)) sni = host;
            Dictionary<string, object> tls = new Dictionary<string, object>();
            tls["enabled"] = true;
            tls["server_name"] = sni;
            if (GetParam(q, "insecure") == "1" || GetParam(q, "allowInsecure") == "1")
            {
                tls["insecure"] = true;
            }
            ob["tls"] = tls;

            return ob;
        }

        private static Dictionary<string, object> BuildTransport(Dictionary<string, string> q)
        {
            string type = GetParam(q, "type").ToLowerInvariant();
            if (type == "ws")
            {
                Dictionary<string, object> tr = new Dictionary<string, object>();
                tr["type"] = "ws";
                string path = GetParam(q, "path");
                tr["path"] = string.IsNullOrEmpty(path) ? "/" : path;
                string wsHost = GetParam(q, "host");
                if (!string.IsNullOrEmpty(wsHost))
                {
                    tr["headers"] = new Dictionary<string, object> { { "Host", wsHost } };
                }
                return tr;
            }
            if (type == "grpc")
            {
                Dictionary<string, object> tr = new Dictionary<string, object>();
                tr["type"] = "grpc";
                tr["service_name"] = GetParam(q, "serviceName");
                return tr;
            }
            return null;
        }

        private static Dictionary<string, string> ParseQuery(string query)
        {
            Dictionary<string, string> dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrEmpty(query)) return dict;
            string q = query.TrimStart('?');
            string[] parts = q.Split('&');
            foreach (string part in parts)
            {
                if (string.IsNullOrEmpty(part)) continue;
                int eq = part.IndexOf('=');
                if (eq > 0)
                {
                    string k = Uri.UnescapeDataString(part.Substring(0, eq));
                    string v = Uri.UnescapeDataString(part.Substring(eq + 1));
                    dict[k] = v;
                }
            }
            return dict;
        }

        private static string GetParam(Dictionary<string, string> q, string key)
        {
            string v;
            if (q.TryGetValue(key, out v)) return v ?? string.Empty;
            return string.Empty;
        }

        private static string GetDictStr(Dictionary<string, object> d, string key)
        {
            object v;
            if (d.TryGetValue(key, out v) && v != null) return Convert.ToString(v);
            return string.Empty;
        }

        private static string UnescapeFragment(string f)
        {
            if (string.IsNullOrEmpty(f)) return string.Empty;
            string s = f.TrimStart('#');
            try { return Uri.UnescapeDataString(s); }
            catch { return s; }
        }

        private static void ParseHostPort(string hp, out string host, out int port)
        {
            host = hp;
            port = 443;
            if (hp.StartsWith("["))
            {
                int close = hp.IndexOf(']');
                if (close > 0)
                {
                    host = hp.Substring(1, close - 1);
                    if (close + 2 < hp.Length && hp[close + 1] == ':')
                    {
                        int.TryParse(hp.Substring(close + 2), out port);
                    }
                    return;
                }
            }
            int colon = hp.LastIndexOf(':');
            if (colon > 0)
            {
                host = hp.Substring(0, colon);
                int.TryParse(hp.Substring(colon + 1), out port);
            }
        }

        private static string DecodeBase64Flexible(string input)
        {
            string s = input.Trim().Replace('-', '+').Replace('_', '/');
            int mod = s.Length % 4;
            if (mod == 2) s += "==";
            else if (mod == 3) s += "=";
            byte[] bytes = Convert.FromBase64String(s);
            return Encoding.UTF8.GetString(bytes);
        }

        public static async Task<SingBoxConnectResult> ConnectWithKeyAsync(
            string rawInput,
            VpnRoutingMode routingMode,
            Action<string> log,
            CancellationToken ct)
        {
            SingBoxConnectResult res = new SingBoxConnectResult();
            res.RoutingMode = routingMode;
            Action<string> safeLog = delegate(string m) { if (log != null) log(m); };

            if (string.IsNullOrWhiteSpace(rawInput))
            {
                res.Success = false;
                res.ErrorMessage = "Введите VPN-ключ или ссылку на подписку.";
                return res;
            }

            string trimmed = rawInput.Trim();
            List<SingBoxCandidate> candidates;

            // Subscription URL (http:// or https://)
            if (trimmed.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
                || trimmed.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                safeLog("Загружаю список серверов по ссылке подписки...");
                string subText;
                try
                {
                    subText = await FetchSubscriptionTextAsync(trimmed, safeLog, ct).ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    res.Success = false;
                    res.ErrorMessage = ex.Message;
                    return res;
                }
                candidates = ExtractCandidatesFromSubscriptionText(subText);
                if (candidates.Count == 0)
                {
                    res.Success = false;
                    res.ErrorMessage = "По ссылке не найдено поддерживаемых VPN-серверов (vless, trojan, ss, vmess, hy2 или sing-box JSON).";
                    return res;
                }
                safeLog(string.Format("Найдено серверов в подписке: {0}. Проверяю лучшие...", candidates.Count));
            }
            else
            {
                candidates = ExtractCandidatesFromSubscriptionText(trimmed);
                if (candidates.Count == 0)
                {
                    try
                    {
                        string lbl;
                        Dictionary<string, object> ob = ParseProxyUri(trimmed, out lbl);
                        SingBoxCandidate single = new SingBoxCandidate();
                        single.Label = lbl;
                        single.Outbound = ob;
                        candidates.Add(single);
                    }
                    catch (Exception ex)
                    {
                        res.Success = false;
                        res.ErrorMessage = ex.Message;
                        return res;
                    }
                }
            }

            string exePath;
            try
            {
                exePath = await GitHubDownloader.DownloadSingBoxAsync(safeLog, ct).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                res.Success = false;
                res.ErrorMessage = "Не удалось загрузить sing-box: " + ex.Message;
                return res;
            }

            Directory.CreateDirectory(WorkDir);
            string testConfigPath = Path.Combine(WorkDir, "config.test.json");

            int maxToTry = Math.Min(candidates.Count, 8);
            SingBoxCandidate winningCandidate = null;
            string winningJson = null;
            YouTubeCheckResult winningCheck = null;

            for (int i = 0; i < maxToTry; i++)
            {
                if (ct.IsCancellationRequested) break;
                SingBoxCandidate cand = candidates[i];
                string configJson = BuildConfigFromOutbound(cand.Outbound, routingMode);
                File.WriteAllText(testConfigPath, configJson, new UTF8Encoding(false));

                ProcessRunner.KillByName("sing-box");
                await Task.Delay(250, ct).ConfigureAwait(false);

                safeLog(string.Format("Проверяю сервер ({0}/{1}): {2}...", i + 1, maxToTry, cand.Label));
                Process testProc = null;
                try
                {
                    ProcessStartInfo psi = new ProcessStartInfo();
                    psi.FileName = exePath;
                    psi.Arguments = "run -c \"" + testConfigPath + "\"";
                    psi.WorkingDirectory = WorkDir;
                    psi.UseShellExecute = false;
                    psi.CreateNoWindow = true;
                    testProc = Process.Start(psi);

                    await Task.Delay(1400, ct).ConfigureAwait(false);
                    if (testProc == null || testProc.HasExited)
                    {
                        safeLog("  -> sing-box не запустился для этого сервера.");
                        continue;
                    }

                    string proxyUrl = "http://127.0.0.1:" + LocalMixedPort;
                    YouTubeCheckResult check = await YouTubeTester.TestVideoStreamDeepAsync(proxyUrl, ct).ConfigureAwait(false);
                    if (check.IsHealthy)
                    {
                        winningCandidate = cand;
                        winningJson = configJson;
                        winningCheck = check;
                        safeLog("  -> ОТЛИЧНО! " + check.Summary);
                        break;
                    }
                    else if (check.SiteOk && !check.Freeze16to20Kb && winningCandidate == null)
                    {
                        winningCandidate = cand;
                        winningJson = configJson;
                        winningCheck = check;
                        safeLog("  -> YouTube открывается, сохраняю как запасной вариант...");
                    }
                    else
                    {
                        safeLog("  -> не подошёл: " + check.Summary);
                    }
                }
                finally
                {
                    ProcessRunner.TryKill(testProc);
                    if (testProc != null)
                    {
                        try { testProc.Dispose(); } catch { }
                    }
                }
            }

            if (winningCandidate == null || string.IsNullOrEmpty(winningJson))
            {
                try { if (File.Exists(testConfigPath)) File.Delete(testConfigPath); } catch { }
                res.Success = false;
                res.ErrorMessage = "Ни один сервер не смог открыть YouTube. Проверьте правильность ключа/ссылки подписки.";
                return res;
            }

            // Switch over cleanly: stop zapret/ByeDPI, save config, register autostart, set proxy
            safeLog("Сервер работает! Сохраняю и включаю автозапуск: " + winningCandidate.Label);
            await ZapretEngine.RemoveZapretServiceAsync(ct).ConfigureAwait(false);
            await FallbackManager.StopByeDpiAsync(ct).ConfigureAwait(false);

            File.WriteAllText(ConfigPath, winningJson, new UTF8Encoding(false));
            try { if (File.Exists(testConfigPath)) File.Delete(testConfigPath); } catch { }

            string taskCmd = string.Format("\\\"{0}\\\" run -c \\\"{1}\\\"", exePath, ConfigPath);
            string createArgs = string.Format("/Create /TN \"{0}\" /TR \"{1}\" /SC ONSTART /RU SYSTEM /RL HIGHEST /F", TaskName, taskCmd);
            ProcessResult tr = await ProcessRunner.RunAsync("schtasks.exe", createArgs, 10000, ct, null, ProcessRunner.GetOemEncoding()).ConfigureAwait(false);
            if (tr.ExitCode != 0)
            {
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = exePath;
                psi.Arguments = "run -c \"" + ConfigPath + "\"";
                psi.WorkingDirectory = WorkDir;
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                Process.Start(psi);
            }
            else
            {
                await ProcessRunner.RunAsync("schtasks.exe", "/Run /TN \"" + TaskName + "\"", 8000, ct, null, ProcessRunner.GetOemEncoding()).ConfigureAwait(false);
            }

            await Task.Delay(1200, ct).ConfigureAwait(false);

            string proxyOverride = (routingMode == VpnRoutingMode.AllTraffic)
                ? "<local>"
                : FallbackManager.RussianBypassOverride;
            FallbackManager.SetSystemProxy("127.0.0.1:" + LocalMixedPort, proxyOverride);

            AppAppliedState st = AppStateStore.Load();
            st.ActiveMethod = FallbackMethod.SingBoxProxy.ToString();
            st.SingBoxTaskCreated = true;
            st.SingBoxOnlyYouTube = (routingMode == VpnRoutingMode.OnlyYouTube);
            st.SingBoxRoutingMode = routingMode.ToString();
            st.SingBoxServerLabel = winningCandidate.Label;
            st.ByeDpiTaskCreated = false;
            AppStateStore.Save(st);

            try
            {
                NetworkIdentity net = await NetworkProfileStore.DetectCurrentNetworkAsync(ct).ConfigureAwait(false);
                NetworkProfileRecord rec = new NetworkProfileRecord();
                rec.NetworkId = net.Id;
                rec.DisplayName = net.DisplayName;
                rec.Method = FallbackMethod.SingBoxProxy.ToString();
                rec.SingBoxServerLabel = winningCandidate.Label;
                rec.SingBoxRoutingMode = routingMode.ToString();
                NetworkProfileStore.SaveProfile(rec);
            }
            catch { }

            res.Success = true;
            res.ServerLabel = winningCandidate.Label;
            res.CheckResult = winningCheck;
            return res;
        }

        public static async Task DisconnectAsync(CancellationToken ct)
        {
            await ProcessRunner.RunAsync("schtasks.exe", "/End /TN \"" + TaskName + "\"", 6000, ct, null, ProcessRunner.GetOemEncoding()).ConfigureAwait(false);
            await ProcessRunner.RunAsync("schtasks.exe", "/Delete /TN \"" + TaskName + "\" /F", 6000, ct, null, ProcessRunner.GetOemEncoding()).ConfigureAwait(false);
            ProcessRunner.KillByName("sing-box");

            // Remove saved VPN config files so keys/credentials do not linger on disk
            try
            {
                if (File.Exists(ConfigPath)) File.Delete(ConfigPath);
                string testConfig = Path.Combine(WorkDir, "config.test.json");
                if (File.Exists(testConfig)) File.Delete(testConfig);
            }
            catch { }

            AppAppliedState st = AppStateStore.Load();
            if (st.ActiveMethod == FallbackMethod.SingBoxProxy.ToString())
            {
                FallbackManager.ClearSystemProxy(true);
                st.ActiveMethod = FallbackMethod.None.ToString();
            }
            st.SingBoxTaskCreated = false;
            st.SingBoxServerLabel = string.Empty;
            AppStateStore.Save(st);
        }
    }
}
