namespace SayehBanTools.Framework.Infrastructure.Diagnostics
{
    /// <summary>
    /// تنظیمات کلاینت خطاگیر و هشدارگیر سایه‌بان برای برنامه‌های .NET Framework 4.8.1 (ارسال از طریق SignalR و APIGateway)
    /// </summary>
    public sealed class DiagnosticsClientOptions
    {
        public const string SectionName = "DiagnosticsClient";

        public bool Enabled { get; set; } = true;
        public string GatewayBaseUrl { get; set; } = "http://localhost:8095";
        public string LocalGatewayFallbackUrl { get; set; } = "http://localhost:8095";
        public string DiagnosticsRoutePrefix { get; set; } = "diagnostics";
        public bool UseSignalR { get; set; } = true;
        public bool FallbackToHttpWhenSignalRDisconnected { get; set; } = true;
        public string ServiceName { get; set; } = string.Empty;
        public string ApplicationName { get; set; } = string.Empty;
        public string PlatformName { get; set; } = "Windows";
        public string TechnologyName { get; set; } = ".NET Framework 4.8.1";
        public string ProgrammingLanguageName { get; set; } = "C#";
        public string AppVersion { get; set; }
        public string EnvironmentName { get; set; } = "Production";
        public string DefaultLanguageCode { get; set; } = "fa";
        public string ErrorCodePrefix { get; set; } = string.Empty;
        public string MinimumSerilogLevel { get; set; } = "Warning";
        public bool ForwardSerilogToDiagnosticLogs { get; set; } = true;
        public bool AutoSeedDiagnosticCodes { get; set; } = true;
        public int BatchSize { get; set; } = 25;
        public int FlushIntervalSeconds { get; set; } = 2;
        public int MaxQueueCapacity { get; set; } = 5000;
        public int HttpTimeoutSeconds { get; set; } = 5;
    }
}
