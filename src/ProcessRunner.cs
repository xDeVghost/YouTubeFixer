using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace YouTubeFixer
{
    public static class ProcessRunner
    {
        public static Task<ProcessResult> RunAsync(
            string fileName,
            string arguments,
            int timeoutMs,
            CancellationToken ct,
            string workingDirectory = null,
            Encoding outputEncoding = null)
        {
            return Task.Run(function: delegate
            {
                return RunInternal(fileName, arguments, timeoutMs, ct, workingDirectory, outputEncoding, null);
            });
        }

        public static Task<ProcessResult> RunWithStdInAsync(
            string fileName,
            string arguments,
            string stdInText,
            int timeoutMs,
            CancellationToken ct,
            string workingDirectory = null,
            Encoding outputEncoding = null)
        {
            return Task.Run(function: delegate
            {
                return RunInternal(fileName, arguments, timeoutMs, ct, workingDirectory, outputEncoding, stdInText);
            });
        }

        private static ProcessResult RunInternal(
            string fileName,
            string arguments,
            int timeoutMs,
            CancellationToken ct,
            string workingDirectory,
            Encoding outputEncoding,
            string stdInText)
        {
            ProcessResult result = new ProcessResult();
            if (ct.IsCancellationRequested)
            {
                result.Cancelled = true;
                result.ExitCode = -1;
                return result;
            }

            ProcessStartInfo psi = new ProcessStartInfo();
            psi.FileName = fileName;
            psi.Arguments = arguments ?? string.Empty;
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;
            if (stdInText != null)
            {
                psi.RedirectStandardInput = true;
            }
            if (!string.IsNullOrEmpty(workingDirectory) && Directory.Exists(workingDirectory))
            {
                psi.WorkingDirectory = workingDirectory;
            }
            Encoding enc = outputEncoding ?? Encoding.UTF8;
            psi.StandardOutputEncoding = enc;
            psi.StandardErrorEncoding = enc;

            StringBuilder outSb = new StringBuilder();
            StringBuilder errSb = new StringBuilder();
            object outLock = new object();
            object errLock = new object();

            Process proc = new Process();
            proc.StartInfo = psi;
            proc.OutputDataReceived += delegate(object sender, DataReceivedEventArgs e)
            {
                if (e.Data != null)
                {
                    lock (outLock)
                    {
                        if (outSb.Length > 0) outSb.AppendLine();
                        outSb.Append(e.Data);
                    }
                }
            };
            proc.ErrorDataReceived += delegate(object sender, DataReceivedEventArgs e)
            {
                if (e.Data != null)
                {
                    lock (errLock)
                    {
                        if (errSb.Length > 0) errSb.AppendLine();
                        errSb.Append(e.Data);
                    }
                }
            };

            try
            {
                if (!proc.Start())
                {
                    result.ExitCode = -1;
                    result.StdErr = "Failed to start process: " + fileName;
                    return result;
                }

                proc.BeginOutputReadLine();
                proc.BeginErrorReadLine();

                if (stdInText != null)
                {
                    try
                    {
                        byte[] bytes = Encoding.UTF8.GetBytes(stdInText);
                        proc.StandardInput.BaseStream.Write(bytes, 0, bytes.Length);
                        proc.StandardInput.BaseStream.Flush();
                        proc.StandardInput.Close();
                    }
                    catch
                    {
                        // Process may have closed stdin early
                    }
                }

                Stopwatch sw = Stopwatch.StartNew();
                while (!proc.HasExited)
                {
                    if (ct.IsCancellationRequested)
                    {
                        result.Cancelled = true;
                        TryKill(proc);
                        break;
                    }
                    if (timeoutMs > 0 && sw.ElapsedMilliseconds >= timeoutMs)
                    {
                        result.TimedOut = true;
                        TryKill(proc);
                        break;
                    }
                    Thread.Sleep(40);
                }

                if (!result.Cancelled && !result.TimedOut)
                {
                    // Parameterless WaitForExit() after HasExited guarantees async stdout/stderr buffers flush completely.
                    proc.WaitForExit();
                    result.ExitCode = proc.ExitCode;
                }
                else
                {
                    result.ExitCode = -1;
                }
            }
            catch (Exception ex)
            {
                result.ExitCode = -1;
                result.StdErr = ex.Message;
            }
            finally
            {
                try { proc.Dispose(); } catch { }
            }

            lock (outLock) { result.StdOut = outSb.ToString(); }
            lock (errLock) { result.StdErr = errSb.ToString(); }
            return result;
        }

        public static void TryKill(Process proc)
        {
            if (proc == null) return;
            try
            {
                if (!proc.HasExited)
                {
                    proc.Kill();
                    proc.WaitForExit(1500);
                }
            }
            catch
            {
            }
        }

        public static void KillByName(string processNameWithoutExe)
        {
            try
            {
                Process[] procs = Process.GetProcessesByName(processNameWithoutExe);
                foreach (Process p in procs)
                {
                    TryKill(p);
                    try { p.Dispose(); } catch { }
                }
            }
            catch
            {
            }
        }

        public static bool IsProcessRunning(string processNameWithoutExe)
        {
            try
            {
                Process[] procs = Process.GetProcessesByName(processNameWithoutExe);
                bool running = procs != null && procs.Length > 0;
                if (procs != null)
                {
                    foreach (Process p in procs)
                    {
                        try { p.Dispose(); } catch { }
                    }
                }
                return running;
            }
            catch
            {
                return false;
            }
        }

        public static string GetCurlPath()
        {
            string sysCurl = Path.Combine(Environment.SystemDirectory, "curl.exe");
            if (File.Exists(sysCurl)) return sysCurl;
            return "curl.exe";
        }

        public static string GetPowerShellPath()
        {
            string ps = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe");
            if (File.Exists(ps)) return ps;
            return "powershell.exe";
        }

        public static Encoding GetOemEncoding()
        {
            try
            {
                return Encoding.GetEncoding(866);
            }
            catch
            {
                return Encoding.UTF8;
            }
        }
    }
}
