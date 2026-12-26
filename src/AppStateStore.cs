using System;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace YouTubeFixer
{
    public static class AppStateStore
    {
        public static readonly string StateDir = @"C:\ProgramData\YouTubeFixer";
        public static readonly string StateFile = @"C:\ProgramData\YouTubeFixer\state.json";
        public static readonly string LogFile = @"C:\ProgramData\YouTubeFixer\last_run.log";

        private static readonly object FileLock = new object();

        public static AppAppliedState Load()
        {
            lock (FileLock)
            {
                try
                {
                    if (!File.Exists(StateFile))
                    {
                        return new AppAppliedState();
                    }
                    string json = File.ReadAllText(StateFile, Encoding.UTF8);
                    JavaScriptSerializer ser = new JavaScriptSerializer();
                    AppAppliedState state = ser.Deserialize<AppAppliedState>(json);
                    if (state == null) return new AppAppliedState();
                    if (state.QuicPoliciesCreated == null) state.QuicPoliciesCreated = new System.Collections.Generic.List<string>();
                    if (state.SavedDns == null) state.SavedDns = new System.Collections.Generic.List<SavedDnsAdapter>();
                    return state;
                }
                catch
                {
                    return new AppAppliedState();
                }
            }
        }

        public static void Save(AppAppliedState state)
        {
            lock (FileLock)
            {
                try
                {
                    if (!Directory.Exists(StateDir))
                    {
                        Directory.CreateDirectory(StateDir);
                    }
                    state.LastUpdatedUtc = DateTime.UtcNow.ToString("o");
                    JavaScriptSerializer ser = new JavaScriptSerializer();
                    string json = ser.Serialize(state);
                    File.WriteAllText(StateFile, json, Encoding.UTF8);
                }
                catch
                {
                }
            }
        }

        public static void Reset()
        {
            lock (FileLock)
            {
                try
                {
                    if (File.Exists(StateFile))
                    {
                        File.Delete(StateFile);
                    }
                }
                catch
                {
                }
            }
        }

        public static void AppendLog(string line)
        {
            lock (FileLock)
            {
                try
                {
                    if (!Directory.Exists(StateDir))
                    {
                        Directory.CreateDirectory(StateDir);
                    }
                    string entry = string.Format("[{0}] {1}{2}", DateTime.Now.ToString("HH:mm:ss"), line, Environment.NewLine);
                    File.AppendAllText(LogFile, entry, Encoding.UTF8);
                }
                catch
                {
                }
            }
        }

        public static void StartNewLogSession()
        {
            lock (FileLock)
            {
                try
                {
                    if (!Directory.Exists(StateDir))
                    {
                        Directory.CreateDirectory(StateDir);
                    }
                    string header = string.Format("=== YouTubeFixer session {0} ==={1}", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"), Environment.NewLine);
                    File.WriteAllText(LogFile, header, Encoding.UTF8);
                }
                catch
                {
                }
            }
        }
    }
}
