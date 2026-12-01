using Newtonsoft.Json;
using Serilog.Core;
using Serilog.Events;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SayehBanTools.Framework.Infrastructure.Diagnostics
{
    /// <summary>
    /// سینک اختصاصی Serilog برای .NET Framework 4.8.1 جهت ارسال آنلاین خطاها و هشدارها به API_Diagnostics
    /// </summary>
    public sealed class RemoteDiagnosticsSerilogSink : ILogEventSink
    {
        private readonly IDiagnosticsReporter _reporter;
        private readonly DiagnosticsClientOptions _options;
        private readonly LogEventLevel _minimumLevel;

        public RemoteDiagnosticsSerilogSink(
            IDiagnosticsReporter reporter,
            DiagnosticsClientOptions options)
        {
            _reporter = reporter ?? throw new ArgumentNullException(nameof(reporter));
            _options = options ?? new DiagnosticsClientOptions();
            _minimumLevel = Enum.TryParse<LogEventLevel>(_options.MinimumSerilogLevel, true, out var parsed)
                ? parsed
                : LogEventLevel.Warning;
        }

        public void Emit(LogEvent logEvent)
        {
            if (!_options.Enabled || logEvent.Level < _minimumLevel) return;

            if (logEvent.Properties.TryGetValue("SkipDiagnosticsSink", out var skipVal) &&
                skipVal is ScalarValue scalarSkip &&
                scalarSkip.Value is bool skipFlag &&
                skipFlag)
            {
                return;
            }

            var props = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
            foreach (var kv in logEvent.Properties)
            {
                props[kv.Key] = Unwrap(kv.Value);
            }

            string GetStr(string key) => props.TryGetValue(key, out var v) ? v?.ToString() : null;
            int? GetInt(string key) => props.TryGetValue(key, out var v) && int.TryParse(v?.ToString(), out var i) ? i : (int?)null;

            var sourceContext = GetStr("SourceContext");
            if (!string.IsNullOrEmpty(sourceContext) &&
                (sourceContext.IndexOf("SayehBanDiagnostics", StringComparison.OrdinalIgnoreCase) >= 0 ||
                 sourceContext.StartsWith("Microsoft.AspNetCore.SignalR", StringComparison.OrdinalIgnoreCase) ||
                 sourceContext.StartsWith("Microsoft.AspNetCore.Http.Connections", StringComparison.OrdinalIgnoreCase)))
            {
                return;
            }

            var prefix = string.IsNullOrWhiteSpace(_options.ErrorCodePrefix) ? "APP" : _options.ErrorCodePrefix;
            var moduleName = GetStr("ModuleName");
            var origin = DiagnosticOriginClassifier.Classify(
                logEvent.Exception,
                sourceContext,
                moduleName,
                GetStr("ErrorOrigin"),
                GetStr("PackageName"));

            props["ErrorOrigin"] = origin.ErrorOrigin;
            if (!string.IsNullOrWhiteSpace(origin.PackageName))
            {
                props["PackageName"] = origin.PackageName;
                props["PackageVersion"] = DiagnosticOriginClassifier.CurrentPackageVersion;
            }

            var errorCode = GetStr("ErrorCode");
            if (string.IsNullOrWhiteSpace(errorCode) && origin.IsPackageOrigin)
            {
                errorCode = logEvent.Exception != null
                    ? $"SBFW_PKG_{logEvent.Exception.GetType().Name.ToUpperInvariant()}"
                    : $"SBFW_PKG_{logEvent.Level.ToString().ToUpperInvariant()}";
            }
            else if (string.IsNullOrWhiteSpace(errorCode) && logEvent.Exception != null)
            {
                errorCode = $"{prefix}_{logEvent.Exception.GetType().Name.ToUpperInvariant()}";
            }
            else if (string.IsNullOrWhiteSpace(errorCode))
            {
                errorCode = $"{prefix}_SERILOG_{logEvent.Level.ToString().ToUpperInvariant()}";
            }

            var renderedMessage = logEvent.RenderMessage();
            if (origin.IsPackageOrigin && !string.IsNullOrWhiteSpace(origin.PackageName))
            {
                var pkgPrefix = $"[Package: {origin.PackageName}]";
                if (!renderedMessage.StartsWith(pkgPrefix, StringComparison.OrdinalIgnoreCase))
                {
                    renderedMessage = $"{pkgPrefix} {renderedMessage}";
                }
            }

            var item = new SerilogIngestCaptureItem
            {
                Level = logEvent.Level.ToString(),
                ServiceName = GetStr("ServiceName") ?? _options.ServiceName,
                ErrorCode = errorCode,
                MessageTemplate = logEvent.MessageTemplate.Text,
                Message = renderedMessage,
                Exception = logEvent.Exception?.ToString(),
                SourceContext = origin.IsPackageOrigin ? (origin.DetectedModuleName ?? origin.PackageName ?? sourceContext) : sourceContext,
                RequestPath = GetStr("RequestPath"),
                HttpMethod = GetStr("HttpMethod"),
                HttpStatusCode = GetInt("HttpStatusCode"),
                CorrelationId = GetStr("CorrelationId") ?? GetStr("TraceId"),
                ClientIp = GetStr("ClientIp"),
                ModuleName = origin.IsPackageOrigin ? (origin.DetectedModuleName ?? origin.PackageName) : moduleName,
                PropertiesJson = props.Count > 0 ? JsonConvert.SerializeObject(props) : null,
                OccurredAt = logEvent.Timestamp.UtcDateTime,
                PlatformName = GetStr("PlatformName"),
                TechnologyName = GetStr("TechnologyName"),
                ProgrammingLanguageName = GetStr("ProgrammingLanguageName"),
                ApplicationName = GetStr("ApplicationName"),
                AppVersion = GetStr("AppVersion")
            };

            _reporter.CaptureSerilogEvent(item);
        }

        private static object Unwrap(LogEventPropertyValue value)
        {
            if (value is ScalarValue sv) return sv.Value;
            if (value is SequenceValue seq) return seq.Elements.Select(Unwrap).ToList();
            if (value is StructureValue st) return st.Properties.ToDictionary(p => p.Name, p => Unwrap(p.Value));
            if (value is DictionaryValue dv)
            {
                return dv.Elements.ToDictionary(
                    k => Unwrap(k.Key)?.ToString() ?? string.Empty,
                    k => Unwrap(k.Value));
            }
            return value.ToString();
        }
    }
}
