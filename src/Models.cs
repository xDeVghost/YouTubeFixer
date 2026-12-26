using System;
using System.Collections.Generic;

namespace YouTubeFixer
{
    public enum YouTubeStatus
    {
        Unknown,
        Checking,
        Working,
        SlowVideo,
        Broken,
        NoInternet
    }

    public enum StepStatus
    {
        Pending,
        Running,
        Success,
        Warning,
        Failed,
        Skipped
    }

    public enum DiagnosticSeverity
    {
        Ok,
        Info,
        Warning,
        Error,
        Fixed
    }

    public enum FallbackMethod
    {
        None,
        ZapretService,
        ByeDpiProxy,
        SingBoxProxy
    }

    public enum VpnRoutingMode
    {
        OnlyYouTube,
        ForeignOnly,
        AllTraffic
    }

    public class ProcessResult
    {
        public int ExitCode { get; set; }
        public string StdOut { get; set; }
        public string StdErr { get; set; }
        public bool TimedOut { get; set; }
        public bool Cancelled { get; set; }

        public ProcessResult()
        {
            StdOut = string.Empty;
            StdErr = string.Empty;
        }
    }

    public class YouTubeProbeDetail
    {
        public string Name { get; set; }
        public string Target { get; set; }
        public bool Ok { get; set; }
        public bool Unsupported { get; set; }
        public bool SslError { get; set; }
        public bool FreezeSuspected { get; set; }
        public string HttpCode { get; set; }
        public long BytesDownloaded { get; set; }
        public double TimeSeconds { get; set; }
        public string Message { get; set; }

        public YouTubeProbeDetail()
        {
            Name = string.Empty;
            Target = string.Empty;
            HttpCode = string.Empty;
            Message = string.Empty;
        }
    }

    public class YouTubeCheckResult
    {
        public YouTubeStatus Status { get; set; }
        public bool GeneralInternetOk { get; set; }
        public bool SiteOk { get; set; }
        public bool ImageOk { get; set; }
        public bool RedirectorOk { get; set; }
        public bool VideoStreamOk { get; set; }
        public bool VideoStreamTested { get; set; }
        public bool Freeze16to20Kb { get; set; }
        public bool DnsOrSslIssue { get; set; }
        public double VideoSpeedKBps { get; set; }
        public long VideoBytesDownloaded { get; set; }
        public double AverageLatencyMs { get; set; }
        public string Summary { get; set; }
        public string ActiveMethod { get; set; }
        public List<YouTubeProbeDetail> Details { get; set; }
        public DateTime Timestamp { get; set; }

        public YouTubeCheckResult()
        {
            Summary = string.Empty;
            ActiveMethod = string.Empty;
            Details = new List<YouTubeProbeDetail>();
            Timestamp = DateTime.Now;
        }

        public bool IsHealthy
        {
            get { return Status == YouTubeStatus.Working; }
        }
    }

    public class ZapretInstallation
    {
        public string RootPath { get; set; }
        public string Version { get; set; }
        public string WinwsPath { get; set; }
        public string Source { get; set; }
        public bool IsUnicodeOrOneDrive { get; set; }
        public bool IsZapretV2 { get; set; }
        public List<string> StrategyFiles { get; set; }

        public ZapretInstallation()
        {
            RootPath = string.Empty;
            Version = "unknown";
            WinwsPath = string.Empty;
            Source = string.Empty;
            StrategyFiles = new List<string>();
        }

        public Version ParsedVersion
        {
            get
            {
                if (string.IsNullOrEmpty(Version)) return new Version(0, 0, 0);
                string clean = Version.Trim().TrimStart('v', 'V');
                int dash = clean.IndexOf('-');
                if (dash > 0) clean = clean.Substring(0, dash);
                string[] parts = clean.Split('.');
                int major = 0, minor = 0, build = 0;
                if (parts.Length > 0) int.TryParse(parts[0], out major);
                if (parts.Length > 1) int.TryParse(parts[1], out minor);
                if (parts.Length > 2) int.TryParse(parts[2], out build);
                return new Version(major, minor, build);
            }
        }
    }

    public class ZapretStrategy
    {
        public string Name { get; set; }
        public string FilePath { get; set; }
        public string ZapretRoot { get; set; }
        public string WinwsPath { get; set; }
        public string Arguments { get; set; }
        public bool NotRecommended { get; set; }
        public bool ParseOk { get; set; }
        public string ParseError { get; set; }

        public ZapretStrategy()
        {
            Name = string.Empty;
            FilePath = string.Empty;
            ZapretRoot = string.Empty;
            WinwsPath = string.Empty;
            Arguments = string.Empty;
            ParseError = string.Empty;
        }
    }

    public class StrategyTestResult
    {
        public ZapretStrategy Strategy { get; set; }
        public string IpsetMode { get; set; }
        public bool StartedOk { get; set; }
        public YouTubeCheckResult FastCheck { get; set; }
        public YouTubeCheckResult DeepCheck { get; set; }
        public int Score { get; set; }
        public string Note { get; set; }

        public StrategyTestResult()
        {
            IpsetMode = string.Empty;
            Note = string.Empty;
        }
    }

    public class DiagnosticIssue
    {
        public string Code { get; set; }
        public string Title { get; set; }
        public string Detail { get; set; }
        public DiagnosticSeverity Severity { get; set; }
        public bool AutoFixed { get; set; }

        public DiagnosticIssue()
        {
            Code = string.Empty;
            Title = string.Empty;
            Detail = string.Empty;
        }
    }

    public class DiagnosticsReport
    {
        public bool GeneralInternetOk { get; set; }
        public bool DnsLooksHijacked { get; set; }
        public bool HasSystemProxy { get; set; }
        public string SystemProxyValue { get; set; }
        public List<DiagnosticIssue> Issues { get; set; }

        public DiagnosticsReport()
        {
            SystemProxyValue = string.Empty;
            Issues = new List<DiagnosticIssue>();
        }
    }

    public class RepairStep
    {
        public int Index { get; set; }
        public string Title { get; set; }
        public StepStatus Status { get; set; }
        public string Detail { get; set; }

        public RepairStep(int index, string title)
        {
            Index = index;
            Title = title;
            Status = StepStatus.Pending;
            Detail = string.Empty;
        }
    }

    public class RepairProgress
    {
        public int StepIndex { get; set; }
        public StepStatus StepStatus { get; set; }
        public string StepDetail { get; set; }
        public string Headline { get; set; }
        public string Subtext { get; set; }
        public double Percent { get; set; }
        public string LogMessage { get; set; }
        public bool HasStepUpdate { get; set; }

        public RepairProgress()
        {
            StepDetail = string.Empty;
            Headline = string.Empty;
            Subtext = string.Empty;
            LogMessage = string.Empty;
        }
    }

    public class RepairOutcome
    {
        public bool Success { get; set; }
        public FallbackMethod Method { get; set; }
        public string ActiveDescription { get; set; }
        public string Summary { get; set; }
        public YouTubeCheckResult FinalCheck { get; set; }
        public bool SuggestVpnKey { get; set; }
        public bool Cancelled { get; set; }
        public bool NoInternet { get; set; }
        public string AppliedZapretPath { get; set; }
        public string AppliedStrategyName { get; set; }
        public string NetworkDisplayName { get; set; }

        public RepairOutcome()
        {
            ActiveDescription = string.Empty;
            Summary = string.Empty;
            AppliedZapretPath = string.Empty;
            AppliedStrategyName = string.Empty;
            NetworkDisplayName = string.Empty;
        }
    }

    public class SavedDnsAdapter
    {
        public string InterfaceAlias { get; set; }
        public List<string> OriginalAddresses { get; set; }

        public SavedDnsAdapter()
        {
            InterfaceAlias = string.Empty;
            OriginalAddresses = new List<string>();
        }
    }

    public class AppAppliedState
    {
        public string ActiveMethod { get; set; }
        public string ZapretRoot { get; set; }
        public string ZapretStrategy { get; set; }
        public string ZapretIpsetMode { get; set; }
        public bool QuicPolicySetByUs { get; set; }
        public List<string> QuicPoliciesCreated { get; set; }
        public bool DnsSetByUs { get; set; }
        public List<SavedDnsAdapter> SavedDns { get; set; }
        public bool ProxySetByUs { get; set; }
        public int OriginalProxyEnable { get; set; }
        public string OriginalProxyServer { get; set; }
        public string OriginalProxyOverride { get; set; }
        public bool ByeDpiTaskCreated { get; set; }
        public string ByeDpiPreset { get; set; }
        public bool SingBoxTaskCreated { get; set; }
        public bool SingBoxOnlyYouTube { get; set; }
        public string SingBoxRoutingMode { get; set; }
        public string SingBoxServerLabel { get; set; }
        public string LastUpdatedUtc { get; set; }

        public AppAppliedState()
        {
            ActiveMethod = string.Empty;
            ZapretRoot = string.Empty;
            ZapretStrategy = string.Empty;
            ZapretIpsetMode = string.Empty;
            QuicPoliciesCreated = new List<string>();
            SavedDns = new List<SavedDnsAdapter>();
            OriginalProxyServer = string.Empty;
            OriginalProxyOverride = string.Empty;
            ByeDpiPreset = string.Empty;
            SingBoxRoutingMode = "ForeignOnly";
            SingBoxServerLabel = string.Empty;
            LastUpdatedUtc = string.Empty;
        }
    }

    public class NetworkIdentity
    {
        public string Id { get; set; }
        public string DisplayName { get; set; }
        public bool IsWifi { get; set; }
        public string GatewayIp { get; set; }
        public string GatewayMac { get; set; }

        public NetworkIdentity()
        {
            Id = string.Empty;
            DisplayName = "Неизвестная сеть";
            GatewayIp = string.Empty;
            GatewayMac = string.Empty;
        }
    }

    public class NetworkProfileRecord
    {
        public string NetworkId { get; set; }
        public string DisplayName { get; set; }
        public string LastWorkedUtc { get; set; }
        public string Method { get; set; }
        public string ZapretRoot { get; set; }
        public string ZapretVersion { get; set; }
        public string ZapretStrategy { get; set; }
        public string ZapretIpsetMode { get; set; }
        public string ByeDpiPreset { get; set; }
        public string SingBoxServerLabel { get; set; }
        public string SingBoxRoutingMode { get; set; }

        public NetworkProfileRecord()
        {
            NetworkId = string.Empty;
            DisplayName = string.Empty;
            LastWorkedUtc = string.Empty;
            Method = string.Empty;
            ZapretRoot = string.Empty;
            ZapretVersion = string.Empty;
            ZapretStrategy = string.Empty;
            ZapretIpsetMode = string.Empty;
            ByeDpiPreset = string.Empty;
            SingBoxServerLabel = string.Empty;
            SingBoxRoutingMode = string.Empty;
        }
    }

    public class NetworkProfileDatabase
    {
        public List<NetworkProfileRecord> Profiles { get; set; }

        public NetworkProfileDatabase()
        {
            Profiles = new List<NetworkProfileRecord>();
        }
    }
}
