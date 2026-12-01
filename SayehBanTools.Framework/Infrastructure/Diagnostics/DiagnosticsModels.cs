using System;

namespace SayehBanTools.Framework.Infrastructure.Diagnostics
{
    /// <summary>
    /// نوع رویداد تشخیصی مطابق قرارداد API_Diagnostics
    /// </summary>
    public enum DiagnosticEventType : byte
    {
        /// <summary>خطا</summary>
        Error = 1,
        /// <summary>هشدار</summary>
        Warning = 2,
        /// <summary>اطلاع‌رسانی</summary>
        Info = 3
    }

    /// <summary>
    /// سطح اهمیت رویداد تشخیصی مطابق قرارداد API_Diagnostics
    /// </summary>
    public enum DiagnosticImportanceLevel : byte
    {
        /// <summary>کم‌اهمیت (قابل پاکسازی)</summary>
        Low = 1,
        /// <summary>متوسط</summary>
        Medium = 2,
        /// <summary>پراهمیت</summary>
        High = 3,
        /// <summary>بحرانی</summary>
        Critical = 4
    }

    /// <summary>
    /// مدل ارسال لاگ به endpoint های DiagnosticLogs/Insert و DiagnosticLogs/BulkMerge
    /// </summary>
    public sealed class DiagnosticLogCaptureItem
    {
        public string ActionFlag { get; set; } = "UPSERT";
        public string ErrorCode { get; set; }
        public string ServiceName { get; set; } = string.Empty;
        public byte EventType { get; set; } = (byte)DiagnosticEventType.Error;
        public byte ImportanceLevel { get; set; } = (byte)DiagnosticImportanceLevel.Medium;
        public bool? IsDeletable { get; set; }
        public string LanguageCode { get; set; } = "fa";
        public string Title { get; set; }
        public string Message { get; set; } = string.Empty;
        public string ResolutionHint { get; set; }
        public string StackTrace { get; set; }
        public string RequestPath { get; set; }
        public string HttpMethod { get; set; }
        public int? HttpStatusCode { get; set; }
        public string CorrelationId { get; set; }
        public string ClientIp { get; set; }
        public string EnvironmentName { get; set; }
        public string LogLevel { get; set; }
        public string SourceContext { get; set; }
        public string MessageTemplate { get; set; }
        public string MachineName { get; set; }
        public string PropertiesJson { get; set; }
        public string PlatformName { get; set; }
        public string TechnologyName { get; set; }
        public string ProgrammingLanguageName { get; set; }
        public string ApplicationName { get; set; }
        public string ModuleName { get; set; }
        public string AppVersion { get; set; }
        public DateTime? OccurredAt { get; set; }
    }

    /// <summary>
    /// مدل ارسال لاگ خام به endpoint های SerilogLogs/IngestBulk
    /// </summary>
    public sealed class SerilogIngestCaptureItem
    {
        public string Level { get; set; } = "Warning";
        public string ServiceName { get; set; } = string.Empty;
        public string ErrorCode { get; set; }
        public string MessageTemplate { get; set; }
        public string Message { get; set; } = string.Empty;
        public string Exception { get; set; }
        public string SourceContext { get; set; }
        public string RequestPath { get; set; }
        public string HttpMethod { get; set; }
        public int? HttpStatusCode { get; set; }
        public string CorrelationId { get; set; }
        public string ClientIp { get; set; }
        public string EnvironmentName { get; set; }
        public string MachineName { get; set; }
        public string PropertiesJson { get; set; }
        public DateTime? OccurredAt { get; set; }
        public string PlatformName { get; set; }
        public string TechnologyName { get; set; }
        public string ProgrammingLanguageName { get; set; }
        public string ApplicationName { get; set; }
        public string ModuleName { get; set; }
        public string AppVersion { get; set; }
    }

    /// <summary>
    /// مدل تعریف کد خطا/هشدار استاندارد سرویس در کاتالوگ API_Diagnostics
    /// </summary>
    public sealed class DiagnosticCodeSeedItem
    {
        public string ActionFlag { get; set; } = "UPSERT";
        public string ErrorCode { get; set; } = string.Empty;
        public string ServiceName { get; set; }
        public byte EventType { get; set; } = (byte)DiagnosticEventType.Error;
        public byte ImportanceLevel { get; set; } = (byte)DiagnosticImportanceLevel.Medium;
        public bool IsDeletable { get; set; } = true;
        public string LanguageCode { get; set; } = "fa";
        public string Title { get; set; } = string.Empty;
        public string Description { get; set; }
        public string ResolutionSteps { get; set; }
        public bool IsActive { get; set; } = true;
    }
}
