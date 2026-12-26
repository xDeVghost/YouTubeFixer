using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace YouTubeFixer
{
    public static class ZapretDiscovery
    {
        public static readonly string CleanBaseDir = @"C:\zapret";

        public static string FindWinwsExecutable(string dir)
        {
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return null;
            string winws2 = Path.Combine(dir, @"bin\winws2.exe");
            if (File.Exists(winws2)) return winws2;
            string winws1 = Path.Combine(dir, @"bin\winws.exe");
            if (File.Exists(winws1)) return winws1;
            return null;
        }

        public static List<ZapretInstallation> DiscoverAll(bool extractZips, Action<string> log)
        {
            Action<string> safeLog = delegate(string m) { if (log != null) log(m); };
            Dictionary<string, ZapretInstallation> found = new Dictionary<string, ZapretInstallation>(StringComparer.OrdinalIgnoreCase);

            List<string> searchRoots = GetSearchRoots();

            // 1. Existing zapret service path from registry
            string svcPath = GetInstalledServiceZapretDir();
            if (!string.IsNullOrEmpty(svcPath))
            {
                TryAddInstallation(found, svcPath, "Установленная служба");
            }

            // 2. Scan directories for zapret folders
            foreach (string root in searchRoots)
            {
                if (!Directory.Exists(root)) continue;
                ScanDirectoryForZapret(found, root, 0, 2, "Найдена папка");
            }

            // Track versions already found in clean ASCII paths so we don't redundantly extract zips
            HashSet<string> cleanVersions = new HashSet<string>(
                found.Values
                    .Where(delegate(ZapretInstallation x) { return !x.IsUnicodeOrOneDrive && x.Version != "unknown"; })
                    .Select(delegate(ZapretInstallation x) { return NormalizeVersionKey(x.Version); }),
                StringComparer.OrdinalIgnoreCase);

            // 3. Scan for *zapret*.zip archives and extract only if not already present in a clean path
            if (extractZips)
            {
                foreach (string root in searchRoots)
                {
                    if (!Directory.Exists(root)) continue;
                    string[] zips;
                    try
                    {
                        zips = Directory.GetFiles(root, "*zapret*.zip", SearchOption.TopDirectoryOnly);
                    }
                    catch
                    {
                        continue;
                    }

                    foreach (string zipPath in zips)
                    {
                        try
                        {
                            Match vm = Regex.Match(Path.GetFileNameWithoutExtension(zipPath), @"(\d+\.\d+(?:\.\d+)?)");
                            if (vm.Success && cleanVersions.Contains(NormalizeVersionKey(vm.Groups[1].Value)))
                            {
                                continue;
                            }

                            string extractedDir = ExtractZapretZipIfNeeded(zipPath, CleanBaseDir, safeLog);
                            if (!string.IsNullOrEmpty(extractedDir))
                            {
                                TryAddInstallation(found, extractedDir, "Распакован из архива: " + Path.GetFileName(zipPath));
                                string ver = DetectVersion(extractedDir);
                                if (ver != "unknown") cleanVersions.Add(NormalizeVersionKey(ver));
                            }
                        }
                        catch (Exception ex)
                        {
                            safeLog("Не удалось распаковать архив " + Path.GetFileName(zipPath) + ": " + ex.Message);
                        }
                    }
                }
            }

            // 4. Relocate any Cyrillic / OneDrive installation to clean ASCII path C:\zapret\...
            if (extractZips)
            {
                List<ZapretInstallation> snapshot = found.Values.ToList();
                foreach (ZapretInstallation inst in snapshot)
                {
                    if (inst.IsUnicodeOrOneDrive)
                    {
                        string verKey = NormalizeVersionKey(inst.Version);
                        if (inst.Version != "unknown" && cleanVersions.Contains(verKey))
                        {
                            continue;
                        }

                        string safeVer = SanitizeFolderName(inst.Version != "unknown" ? inst.Version : "local");
                        string dest = Path.Combine(CleanBaseDir, "zapret-" + safeVer);
                        try
                        {
                            if (!Directory.Exists(dest) || FindWinwsExecutable(dest) == null)
                            {
                                safeLog("Копирую zapret из проблемного пути в " + dest + "...");
                                CopyDirectory(inst.RootPath, dest);
                            }
                            TryAddInstallation(found, dest, "Скопировано из " + inst.RootPath);
                            if (inst.Version != "unknown") cleanVersions.Add(verKey);
                        }
                        catch (Exception ex)
                        {
                            safeLog("Не удалось скопировать zapret в " + dest + ": " + ex.Message);
                        }
                    }
                }
            }

            // Sort: clean ASCII paths first, installed service preferred within same version, newest version first, v2 preferred if equal
            List<ZapretInstallation> ordered = found.Values
                .OrderBy(delegate(ZapretInstallation x) { return x.IsUnicodeOrOneDrive ? 1 : 0; })
                .ThenByDescending(delegate(ZapretInstallation x) { return x.ParsedVersion; })
                .ThenByDescending(delegate(ZapretInstallation x) { return x.IsZapretV2 ? 1 : 0; })
                .ThenByDescending(delegate(ZapretInstallation x) { return x.Source == "Установленная служба" ? 1 : 0; })
                .ThenByDescending(delegate(ZapretInstallation x) { return x.StrategyFiles.Count; })
                .ToList();

            // Deduplicate by normalized version so the same version is never tested twice
            List<ZapretInstallation> deduped = new List<ZapretInstallation>();
            HashSet<string> seenVersions = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (ZapretInstallation inst in ordered)
            {
                string key = (inst.Version != "unknown") ? NormalizeVersionKey(inst.Version) : inst.RootPath.ToLowerInvariant();
                if (seenVersions.Add(key))
                {
                    deduped.Add(inst);
                }
            }

            return deduped;
        }

        private static string NormalizeVersionKey(string version)
        {
            if (string.IsNullOrEmpty(version)) return "unknown";
            string clean = version.Trim().TrimStart('v', 'V').ToLowerInvariant();
            Match m = Regex.Match(clean, @"^(\d+\.\d+(?:\.\d+)?)");
            if (m.Success) return m.Groups[1].Value;
            return clean;
        }

        private static List<string> GetSearchRoots()
        {
            HashSet<string> roots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            try
            {
                string appDir = AppDomain.CurrentDomain.BaseDirectory;
                if (!string.IsNullOrEmpty(appDir)) roots.Add(appDir.TrimEnd('\\'));
                DirectoryInfo pInfo = Directory.GetParent(appDir.TrimEnd('\\'));
                if (pInfo != null && pInfo.FullName.Length > 3) roots.Add(pInfo.FullName.TrimEnd('\\'));
            }
            catch { }

            roots.Add(CleanBaseDir);
            roots.Add(@"C:\");
            if (Directory.Exists(@"D:\")) roots.Add(@"D:\");

            try { roots.Add(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)); } catch { }
            try { roots.Add(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)); } catch { }
            try
            {
                string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                if (!string.IsNullOrEmpty(profile)) roots.Add(Path.Combine(profile, "Downloads"));
            }
            catch { }

            return roots.Where(delegate(string s) { return !string.IsNullOrEmpty(s); }).ToList();
        }

        private static void ScanDirectoryForZapret(
            Dictionary<string, ZapretInstallation> found,
            string dir,
            int depth,
            int maxDepth,
            string source)
        {
            if (TryAddInstallation(found, dir, source))
            {
                return;
            }
            if (depth >= maxDepth) return;

            string[] subDirs;
            try
            {
                subDirs = Directory.GetDirectories(dir);
            }
            catch
            {
                return;
            }

            foreach (string sub in subDirs)
            {
                string name = Path.GetFileName(sub) ?? string.Empty;
                if (name.StartsWith("$") || name.Equals("Windows", StringComparison.OrdinalIgnoreCase)
                    || name.Equals("Program Files", StringComparison.OrdinalIgnoreCase)
                    || name.Equals("Program Files (x86)", StringComparison.OrdinalIgnoreCase)
                    || name.Equals("ProgramData", StringComparison.OrdinalIgnoreCase)
                    || name.Equals("System Volume Information", StringComparison.OrdinalIgnoreCase)
                    || name.Equals("AppData", StringComparison.OrdinalIgnoreCase)
                    || name.Equals("node_modules", StringComparison.OrdinalIgnoreCase)
                    || name.Equals("fallback", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                // At drive root depth 0, only descend into folders mentioning zapret or bypass/dpi
                if (dir.Length <= 3 && !name.ToLowerInvariant().Contains("zapret") && !name.ToLowerInvariant().Contains("dpi"))
                {
                    continue;
                }

                ScanDirectoryForZapret(found, sub, depth + 1, maxDepth, source);
            }
        }

        public static bool IsZapretRoot(string dir)
        {
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return false;
            if (FindWinwsExecutable(dir) == null) return false;
            List<string> bats = GetStrategyBatFiles(dir);
            return bats.Count > 0;
        }

        public static List<string> GetStrategyBatFiles(string zapretRoot)
        {
            List<string> result = new List<string>();
            if (!Directory.Exists(zapretRoot)) return result;
            string[] files;
            try
            {
                files = Directory.GetFiles(zapretRoot, "*.bat", SearchOption.TopDirectoryOnly);
            }
            catch
            {
                return result;
            }

            foreach (string f in files)
            {
                string name = Path.GetFileName(f);
                if (name.StartsWith("service", StringComparison.OrdinalIgnoreCase)) continue;
                try
                {
                    string text = File.ReadAllText(f);
                    if (text.IndexOf("winws.exe", StringComparison.OrdinalIgnoreCase) >= 0
                        || text.IndexOf("winws2.exe", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        result.Add(f);
                    }
                }
                catch
                {
                }
            }

            // Natural sort matching Flowseal service.bat
            result.Sort(delegate(string a, string b)
            {
                string sa = Regex.Replace(Path.GetFileName(a), @"\d+", delegate(Match m) { return m.Value.PadLeft(8, '0'); });
                string sb = Regex.Replace(Path.GetFileName(b), @"\d+", delegate(Match m) { return m.Value.PadLeft(8, '0'); });
                return string.Compare(sa, sb, StringComparison.OrdinalIgnoreCase);
            });
            return result;
        }

        private static bool TryAddInstallation(Dictionary<string, ZapretInstallation> found, string dir, string source)
        {
            if (!IsZapretRoot(dir)) return false;
            string full;
            try { full = Path.GetFullPath(dir).TrimEnd('\\'); }
            catch { full = dir.TrimEnd('\\'); }

            if (found.ContainsKey(full)) return true;

            string winwsExe = FindWinwsExecutable(full);
            ZapretInstallation inst = new ZapretInstallation();
            inst.RootPath = full;
            inst.WinwsPath = winwsExe;
            inst.IsZapretV2 = winwsExe != null && winwsExe.EndsWith("winws2.exe", StringComparison.OrdinalIgnoreCase);
            inst.Version = DetectVersion(full);
            inst.Source = source;
            inst.IsUnicodeOrOneDrive = SystemDiagnostics.ContainsCyrillic(full) || SystemDiagnostics.IsInOneDrive(full);
            inst.StrategyFiles = GetStrategyBatFiles(full);
            found[full] = inst;
            return true;
        }

        public static string DetectVersion(string zapretRoot)
        {
            string serviceBat = Path.Combine(zapretRoot, "service.bat");
            if (File.Exists(serviceBat))
            {
                try
                {
                    string content = File.ReadAllText(serviceBat);
                    Match m = Regex.Match(content, @"LOCAL_VERSION=([0-9]+(?:\.[0-9]+)*[a-zA-Z0-9\-]*)", RegexOptions.IgnoreCase);
                    if (m.Success) return m.Groups[1].Value.Trim();
                }
                catch { }
            }

            string folderName = Path.GetFileName(zapretRoot.TrimEnd('\\')) ?? string.Empty;
            Match fm = Regex.Match(folderName, @"(\d+\.\d+(?:\.\d+)?)");
            if (fm.Success) return fm.Groups[1].Value;

            return "unknown";
        }

        public static string GetInstalledServiceZapretDir()
        {
            try
            {
                using (RegistryKey key = Registry.LocalMachine.OpenSubKey(@"System\CurrentControlSet\Services\zapret", false))
                {
                    if (key == null) return null;
                    string img = Convert.ToString(key.GetValue("ImagePath") ?? string.Empty);
                    if (string.IsNullOrEmpty(img)) return null;

                    string exePath = null;
                    if (img.StartsWith("\""))
                    {
                        int end = img.IndexOf('"', 1);
                        if (end > 1) exePath = img.Substring(1, end - 1);
                    }
                    else
                    {
                        int idx2 = img.IndexOf("winws2.exe", StringComparison.OrdinalIgnoreCase);
                        int idx1 = img.IndexOf("winws.exe", StringComparison.OrdinalIgnoreCase);
                        if (idx2 >= 0) exePath = img.Substring(0, idx2 + "winws2.exe".Length);
                        else if (idx1 >= 0) exePath = img.Substring(0, idx1 + "winws.exe".Length);
                    }

                    if (!string.IsNullOrEmpty(exePath))
                    {
                        string binDir = Path.GetDirectoryName(exePath);
                        if (!string.IsNullOrEmpty(binDir))
                        {
                            DirectoryInfo parent = Directory.GetParent(binDir);
                            if (parent != null && Directory.Exists(parent.FullName))
                            {
                                return parent.FullName;
                            }
                        }
                    }
                }
            }
            catch { }
            return null;
        }

        public static string GetInstalledServiceStrategyName()
        {
            try
            {
                using (RegistryKey key = Registry.LocalMachine.OpenSubKey(@"System\CurrentControlSet\Services\zapret", false))
                {
                    if (key == null) return string.Empty;
                    return Convert.ToString(key.GetValue("zapret-discord-youtube") ?? string.Empty);
                }
            }
            catch
            {
                return string.Empty;
            }
        }

        public static string ExtractZapretZipIfNeeded(string zipPath, string baseTargetDir, Action<string> log)
        {
            if (!File.Exists(zipPath)) return null;

            string verMatch = string.Empty;
            Match m = Regex.Match(Path.GetFileNameWithoutExtension(zipPath), @"(\d+\.\d+(?:\.\d+)?)");
            if (m.Success) verMatch = m.Groups[1].Value;

            // Validate archive contains bin/winws2.exe or bin/winws.exe
            string commonRoot = string.Empty;
            using (ZipArchive archive = ZipFile.OpenRead(zipPath))
            {
                ZipArchiveEntry winwsEntry = archive.Entries.FirstOrDefault(delegate(ZipArchiveEntry e)
                {
                    string norm = e.FullName.Replace('\\', '/');
                    return norm.EndsWith("/bin/winws2.exe", StringComparison.OrdinalIgnoreCase)
                        || norm.Equals("bin/winws2.exe", StringComparison.OrdinalIgnoreCase)
                        || norm.EndsWith("/bin/winws.exe", StringComparison.OrdinalIgnoreCase)
                        || norm.Equals("bin/winws.exe", StringComparison.OrdinalIgnoreCase);
                });

                if (winwsEntry == null) return null;

                string entryNorm = winwsEntry.FullName.Replace('\\', '/');
                int binIdx = entryNorm.IndexOf("bin/winws2.exe", StringComparison.OrdinalIgnoreCase);
                if (binIdx < 0) binIdx = entryNorm.IndexOf("bin/winws.exe", StringComparison.OrdinalIgnoreCase);
                if (binIdx > 0)
                {
                    commonRoot = entryNorm.Substring(0, binIdx).TrimEnd('/');
                }
            }

            string folderName = string.IsNullOrEmpty(verMatch)
                ? "zapret-" + SanitizeFolderName(Path.GetFileNameWithoutExtension(zipPath))
                : "zapret-" + SanitizeFolderName(verMatch);

            string targetDir = Path.Combine(baseTargetDir, folderName);
            if (IsZapretRoot(targetDir))
            {
                return targetDir;
            }

            if (log != null) log("Распаковываю " + Path.GetFileName(zipPath) + " в " + targetDir + "...");
            Directory.CreateDirectory(targetDir);

            using (ZipArchive archive = ZipFile.OpenRead(zipPath))
            {
                foreach (ZipArchiveEntry entry in archive.Entries)
                {
                    string rel = entry.FullName.Replace('\\', '/');
                    if (!string.IsNullOrEmpty(commonRoot))
                    {
                        if (rel.StartsWith(commonRoot + "/", StringComparison.OrdinalIgnoreCase))
                        {
                            rel = rel.Substring(commonRoot.Length + 1);
                        }
                        else if (rel.Equals(commonRoot, StringComparison.OrdinalIgnoreCase))
                        {
                            continue;
                        }
                    }

                    if (string.IsNullOrEmpty(rel)) continue;
                    string destPath = Path.Combine(targetDir, rel.Replace('/', '\\'));

                    // Zip-slip protection
                    string fullDest = Path.GetFullPath(destPath);
                    string fullBase = Path.GetFullPath(targetDir) + "\\";
                    if (!fullDest.StartsWith(fullBase, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    if (rel.EndsWith("/"))
                    {
                        Directory.CreateDirectory(fullDest);
                    }
                    else
                    {
                        string parentDir = Path.GetDirectoryName(fullDest);
                        if (!string.IsNullOrEmpty(parentDir)) Directory.CreateDirectory(parentDir);
                        entry.ExtractToFile(fullDest, true);
                    }
                }
            }

            return IsZapretRoot(targetDir) ? targetDir : null;
        }

        public static string SanitizeFolderName(string input)
        {
            if (string.IsNullOrEmpty(input)) return "default";
            string s = Regex.Replace(input, @"[^a-zA-Z0-9\.\-_]+", "_");
            s = s.Trim('_', ' ', '.');
            if (string.IsNullOrEmpty(s)) return "default";
            return s;
        }

        private static void CopyDirectory(string sourceDir, string targetDir)
        {
            Directory.CreateDirectory(targetDir);
            foreach (string file in Directory.GetFiles(sourceDir))
            {
                string dest = Path.Combine(targetDir, Path.GetFileName(file));
                File.Copy(file, dest, true);
            }
            foreach (string sub in Directory.GetDirectories(sourceDir))
            {
                string dest = Path.Combine(targetDir, Path.GetFileName(sub));
                CopyDirectory(sub, dest);
            }
        }
    }
}
