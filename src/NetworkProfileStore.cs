using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace YouTubeFixer
{
    public static class NetworkProfileStore
    {
        public static readonly string DefaultDbPath = @"C:\ProgramData\YouTubeFixer\networks.json";
        private const int MaxProfiles = 30;
        private static readonly object FileLock = new object();

        [DllImport("iphlpapi.dll", ExactSpelling = true)]
        private static extern int SendARP(uint destIP, uint srcIP, byte[] macAddr, ref uint physicalAddrLen);

        public static async Task<NetworkIdentity> DetectCurrentNetworkAsync(CancellationToken ct)
        {
            NetworkIdentity id = new NetworkIdentity();

            // 1. Try reading Wi-Fi SSID (fast, no PowerShell)
            string ssid = await TryGetWifiSsidAsync(ct).ConfigureAwait(false);
            if (!string.IsNullOrEmpty(ssid))
            {
                id.IsWifi = true;
            }

            // 2. Find primary operational IPv4 interface with a default gateway
            string gwIp = string.Empty;
            string gwMac = string.Empty;
            string adapterDesc = string.Empty;
            try
            {
                NetworkInterface[] nics = NetworkInterface.GetAllNetworkInterfaces();
                foreach (NetworkInterface nic in nics)
                {
                    if (nic.OperationalStatus != OperationalStatus.Up) continue;
                    if (nic.NetworkInterfaceType == NetworkInterfaceType.Loopback
                        || nic.NetworkInterfaceType == NetworkInterfaceType.Tunnel)
                    {
                        continue;
                    }

                    IPInterfaceProperties props = nic.GetIPProperties();
                    if (props == null || props.GatewayAddresses == null) continue;

                    foreach (GatewayIPAddressInformation gw in props.GatewayAddresses)
                    {
                        if (gw == null || gw.Address == null) continue;
                        if (gw.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                        string ipStr = gw.Address.ToString();
                        if (ipStr == "0.0.0.0") continue;

                        gwIp = ipStr;
                        adapterDesc = nic.Description ?? nic.Name ?? string.Empty;
                        if (nic.NetworkInterfaceType == NetworkInterfaceType.Wireless80211)
                        {
                            id.IsWifi = true;
                        }
                        gwMac = TryResolveGatewayMac(gw.Address);
                        break;
                    }
                    if (!string.IsNullOrEmpty(gwIp)) break;
                }
            }
            catch { }

            id.GatewayIp = gwIp;
            id.GatewayMac = gwMac;

            if (id.IsWifi && !string.IsNullOrEmpty(ssid))
            {
                id.DisplayName = string.Format("Wi-Fi «{0}»", ssid);
            }
            else if (id.IsWifi)
            {
                id.DisplayName = !string.IsNullOrEmpty(gwIp)
                    ? string.Format("Wi-Fi ({0})", gwIp)
                    : "Wi-Fi";
            }
            else if (!string.IsNullOrEmpty(gwIp))
            {
                id.DisplayName = string.Format("Проводная сеть ({0})", gwIp);
            }
            else
            {
                id.DisplayName = "Текущая сеть";
            }

            string rawKey;
            if (id.IsWifi && !string.IsNullOrEmpty(ssid))
            {
                rawKey = string.Format("wifi|{0}|{1}", ssid.ToLowerInvariant(), gwMac.ToLowerInvariant());
            }
            else if (!string.IsNullOrEmpty(gwIp) || !string.IsNullOrEmpty(gwMac))
            {
                rawKey = string.Format("lan|{0}|{1}", gwIp, gwMac.ToLowerInvariant());
            }
            else
            {
                rawKey = "unknown|" + adapterDesc.ToLowerInvariant();
            }

            id.Id = ComputeShortHash(rawKey);
            return id;
        }

        private static async Task<string> TryGetWifiSsidAsync(CancellationToken ct)
        {
            try
            {
                ProcessResult pr = await ProcessRunner.RunAsync("netsh", "wlan show interfaces", 3000, ct, null, Encoding.UTF8).ConfigureAwait(false);
                if (pr.ExitCode != 0 || string.IsNullOrWhiteSpace(pr.StdOut)) return string.Empty;

                string[] lines = pr.StdOut.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                foreach (string raw in lines)
                {
                    string line = raw.Trim();
                    // Match "SSID : Name" but strictly ignore "BSSID : xx:xx:..."
                    Match m = Regex.Match(line, @"^SSID\s*:\s*(.+)$", RegexOptions.IgnoreCase);
                    if (m.Success)
                    {
                        string val = m.Groups[1].Value.Trim();
                        if (!string.IsNullOrEmpty(val)) return val;
                    }
                }
            }
            catch { }
            return string.Empty;
        }

        private static string TryResolveGatewayMac(IPAddress gatewayIp)
        {
            try
            {
                byte[] ipBytes = gatewayIp.GetAddressBytes();
                if (ipBytes.Length != 4) return string.Empty;
                uint destIp = BitConverter.ToUInt32(ipBytes, 0);
                byte[] mac = new byte[6];
                uint len = (uint)mac.Length;
                int rc = SendARP(destIp, 0, mac, ref len);
                if (rc == 0 && len == 6)
                {
                    return string.Format("{0:x2}:{1:x2}:{2:x2}:{3:x2}:{4:x2}:{5:x2}",
                        mac[0], mac[1], mac[2], mac[3], mac[4], mac[5]);
                }
            }
            catch { }
            return string.Empty;
        }

        private static string ComputeShortHash(string input)
        {
            using (SHA256 sha = SHA256.Create())
            {
                byte[] bytes = sha.ComputeHash(Encoding.UTF8.GetBytes(input ?? string.Empty));
                StringBuilder sb = new StringBuilder(16);
                for (int i = 0; i < 8; i++)
                {
                    sb.Append(bytes[i].ToString("x2"));
                }
                return sb.ToString();
            }
        }

        public static List<NetworkProfileRecord> LoadAll(string customPath = null)
        {
            string path = string.IsNullOrEmpty(customPath) ? DefaultDbPath : customPath;
            lock (FileLock)
            {
                try
                {
                    if (!File.Exists(path)) return new List<NetworkProfileRecord>();
                    string json = File.ReadAllText(path, Encoding.UTF8);
                    JavaScriptSerializer ser = new JavaScriptSerializer();
                    NetworkProfileDatabase db = ser.Deserialize<NetworkProfileDatabase>(json);
                    if (db == null || db.Profiles == null) return new List<NetworkProfileRecord>();
                    return db.Profiles;
                }
                catch
                {
                    return new List<NetworkProfileRecord>();
                }
            }
        }

        public static NetworkProfileRecord FindByNetworkId(string networkId, string customPath = null)
        {
            if (string.IsNullOrEmpty(networkId)) return null;
            List<NetworkProfileRecord> all = LoadAll(customPath);
            return all.FirstOrDefault(delegate(NetworkProfileRecord r)
            {
                return string.Equals(r.NetworkId, networkId, StringComparison.OrdinalIgnoreCase);
            });
        }

        public static void SaveProfile(NetworkProfileRecord record, string customPath = null)
        {
            if (record == null || string.IsNullOrEmpty(record.NetworkId)) return;
            string path = string.IsNullOrEmpty(customPath) ? DefaultDbPath : customPath;

            lock (FileLock)
            {
                try
                {
                    string dir = Path.GetDirectoryName(path);
                    if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                    {
                        Directory.CreateDirectory(dir);
                    }

                    NetworkProfileDatabase db = new NetworkProfileDatabase();
                    if (File.Exists(path))
                    {
                        try
                        {
                            string oldJson = File.ReadAllText(path, Encoding.UTF8);
                            JavaScriptSerializer serRead = new JavaScriptSerializer();
                            NetworkProfileDatabase existing = serRead.Deserialize<NetworkProfileDatabase>(oldJson);
                            if (existing != null && existing.Profiles != null)
                            {
                                db.Profiles = existing.Profiles;
                            }
                        }
                        catch { }
                    }

                    record.LastWorkedUtc = DateTime.UtcNow.ToString("o");
                    db.Profiles.RemoveAll(delegate(NetworkProfileRecord r)
                    {
                        return string.Equals(r.NetworkId, record.NetworkId, StringComparison.OrdinalIgnoreCase);
                    });
                    db.Profiles.Insert(0, record);

                    if (db.Profiles.Count > MaxProfiles)
                    {
                        db.Profiles = db.Profiles.Take(MaxProfiles).ToList();
                    }

                    JavaScriptSerializer serWrite = new JavaScriptSerializer();
                    string json = serWrite.Serialize(db);
                    File.WriteAllText(path, json, Encoding.UTF8);
                }
                catch { }
            }
        }
    }
}
