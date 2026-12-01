using Newtonsoft.Json;
using Serilog;
using System;
using System.Reflection;

namespace SayehBanTools.Framework.Infrastructure.Diagnostics
{
    /// <summary>
    /// پل ارسال خطاها و هشدارهای داخلی پکیج SayehBanTools.Framework به API_Diagnostics
    /// با تفکیک دقیق منشأ (Package: SayehBanTools.Framework) از پروژه میزبان
    /// </summary>
    public static class PackageDiagnosticsBridge
    {
        private const string PackageName = "SayehBanTools.Framework";
        private static readonly object SyncLock = new object();
        private static volatile IDiagnosticsReporter _reporter;
        private static volatile DiagnosticsClientOptions _options;

        [ThreadStatic]
        private static bool _isReporting;

        public static void RegisterReporter(IDiagnosticsReporter reporter, DiagnosticsClientOptions options = null)
        {
            if (reporter == null) return;
            lock (SyncLock)
            {
                _reporter = reporter;
                _options = options;
            }
        }

        public static void UnregisterReporter(IDiagnosticsReporter reporter)
        {
            if (reporter == null) return;
            lock (SyncLock)
            {
                if (ReferenceEquals(_reporter, reporter))
                {
                    _reporter = null;
                }
            }
        }

        public static void ReportWarning(
            string module,
            string errorCodeSuffix,
            string message,
            Exception exception = null,
            string resolutionHint = null,
            object extra = null)
        {
            Report(DiagnosticEventType.Warning, DiagnosticImportanceLevel.Medium, "Warning", module, errorCodeSuffix, message, exception, resolutionHint, extra);
        }

        public static void ReportError(
            string module,
            string errorCodeSuffix,
            string message,
            Exception exception = null,
            string resolutionHint = null,
            object extra = null)
        {
            Report(DiagnosticEventType.Error, DiagnosticImportanceLevel.High, "Error", module, errorCodeSuffix, message, exception, resolutionHint, extra);
        }

        private static void Report(
            DiagnosticEventType eventType,
            DiagnosticImportanceLevel importance,
            string serilogLevel,
            string module,
            string errorCodeSuffix,
            string message,
            Exception exception,
            string resolutionHint,
            object extra)
        {
            if (_isReporting) return;
            _isReporting = true;

            try
            {
                var cleanModule = string.IsNullOrWhiteSpace(module) ? "General" : module.Trim();
                var fullModule = $"{PackageName}.{cleanModule}";
                var cleanSuffix = string.IsNullOrWhiteSpace(errorCodeSuffix)
                    ? (eventType == DiagnosticEventType.Warning ? "WARNING" : "ERROR")
                    : errorCodeSuffix.Trim().ToUpperInvariant().Replace(' ', '_');
                var errorCode = $"SBFW_PKG_{cleanSuffix}";

                var opts = _options;
                var hostServiceName = opts != null && !string.IsNullOrWhiteSpace(opts.ServiceName)
                    ? opts.ServiceName
                    : Assembly.GetEntryAssembly()?.GetName().Name ?? PackageName;
                var languageCode = opts != null && !string.IsNullOrWhiteSpace(opts.DefaultLanguageCode)
                    ? opts.DefaultLanguageCode
                    : "fa";

                var propertiesJson = JsonConvert.SerializeObject(new
                {
                    ErrorOrigin = "Package",
                    PackageName,
                    PackageVersion = DiagnosticOriginClassifier.CurrentPackageVersion,
                    HostServiceName = hostServiceName,
                    Module = fullModule,
                    ExceptionType = exception?.GetType().FullName,
                    Extra = extra
                });

                var title = eventType == DiagnosticEventType.Warning
                    ? $"[Package: {PackageName}] هشدار در {cleanModule}"
                    : $"[Package: {PackageName}] خطا در {cleanModule}";

                var finalMessage = string.IsNullOrWhiteSpace(message)
                    ? exception?.Message ?? "Package diagnostic event"
                    : message;

                var reporter = _reporter;
                if (reporter != null)
                {
                    reporter.CaptureDiagnosticLog(new DiagnosticLogCaptureItem
                    {
                        ErrorCode = errorCode,
                        ServiceName = hostServiceName,
                        EventType = (byte)eventType,
                        ImportanceLevel = (byte)importance,
                        IsDeletable = eventType == DiagnosticEventType.Warning,
                        LanguageCode = languageCode,
                        Title = title,
                        Message = finalMessage,
                        ResolutionHint = resolutionHint ?? "این رویداد از درون پکیج SayehBanTools.Framework صادر شده است.",
                        StackTrace = exception?.ToString(),
                        LogLevel = serilogLevel,
                        SourceContext = fullModule,
                        ModuleName = fullModule,
                        PropertiesJson = propertiesJson
                    });

                    reporter.CaptureSerilogEvent(new SerilogIngestCaptureItem
                    {
                        Level = serilogLevel,
                        ServiceName = hostServiceName,
                        ErrorCode = errorCode,
                        MessageTemplate = "[Package: {PackageName}] {Module}: {Message}",
                        Message = $"{title} - {finalMessage}",
                        Exception = exception?.ToString(),
                        SourceContext = fullModule,
                        ModuleName = fullModule,
                        PropertiesJson = propertiesJson
                    });

                    var logger = Log.ForContext("SkipDiagnosticsSink", true)
                        .ForContext("ErrorOrigin", "Package")
                        .ForContext("PackageName", PackageName)
                        .ForContext("ErrorCode", errorCode)
                        .ForContext("ModuleName", fullModule);

                    if (eventType == DiagnosticEventType.Warning)
                        logger.Warning(exception, "[Package: {PackageName}] {Module}: {Message}", PackageName, cleanModule, finalMessage);
                    else
                        logger.Error(exception, "[Package: {PackageName}] {Module}: {Message}", PackageName, cleanModule, finalMessage);
                }
                else
                {
                    var logger = Log.ForContext("ErrorOrigin", "Package")
                        .ForContext("PackageName", PackageName)
                        .ForContext("ErrorCode", errorCode)
                        .ForContext("ModuleName", fullModule);

                    if (eventType == DiagnosticEventType.Warning)
                        logger.Warning(exception, "[Package: {PackageName}] {Module}: {Message}", PackageName, cleanModule, finalMessage);
                    else
                        logger.Error(exception, "[Package: {PackageName}] {Module}: {Message}", PackageName, cleanModule, finalMessage);
                }
            }
            catch
            {
                // جلوگیری از توقف جریان برنامه در صورت خطای گزارش‌گر
            }
            finally
            {
                _isReporting = false;
            }
        }
    }
}
