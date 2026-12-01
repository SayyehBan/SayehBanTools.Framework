using Microsoft.Extensions.DependencyInjection;
using Newtonsoft.Json;
using Serilog;
using Serilog.Configuration;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace SayehBanTools.Framework.Infrastructure.Diagnostics
{
    /// <summary>
    /// مدیریت متمرکز خطاگیر، هشدارگیر و سینک آنلاین Serilog در برنامه‌های .NET Framework 4.8.1 (WinForms / Console / Service)
    /// </summary>
    public static class SayehBanDiagnosticsManager
    {
        private static readonly object InitLock = new object();
        private static DiagnosticsDispatcher _dispatcher;
        private static DiagnosticsClientOptions _options;
        private static RemoteDiagnosticsSerilogSink _sink;
        private static bool _globalHandlersHooked;
        private static bool _winFormsHooked;

        public static IDiagnosticsReporter Reporter => _dispatcher;

        /// <summary>
        /// راه‌اندازی کامل سامانه خطاگیر و هشدارگیر آنلاین برای برنامه‌های دسکتاپ/سرویس .NET Framework 4.8.1
        /// </summary>
        public static IDiagnosticsReporter Initialize(
            DiagnosticsClientOptions options = null,
            IEnumerable<DiagnosticCodeSeedItem> startupCodes = null,
            bool hookGlobalExceptions = true,
            bool hookWinFormsThreadException = true)
        {
            lock (InitLock)
            {
                if (_dispatcher != null) return _dispatcher;

                _options = options ?? new DiagnosticsClientOptions();
                _dispatcher = new DiagnosticsDispatcher(_options, startupCodes);
                _sink = new RemoteDiagnosticsSerilogSink(_dispatcher, _options);

                if (hookGlobalExceptions && !_globalHandlersHooked)
                {
                    AppDomain.CurrentDomain.UnhandledException += OnUnhandledException;
                    TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;
                    AppDomain.CurrentDomain.ProcessExit += OnProcessExit;
                    _globalHandlersHooked = true;
                }

                if (hookWinFormsThreadException && !_winFormsHooked)
                {
                    Application.ThreadException += OnWinFormsThreadException;
                    _winFormsHooked = true;
                }

                return _dispatcher;
            }
        }

        /// <summary>اتصال سینک Serilog به صف ارسال زنده API_Diagnostics</summary>
        public static LoggerConfiguration SayehBanDiagnostics(
            this LoggerSinkConfiguration sinkConfiguration,
            DiagnosticsClientOptions options = null)
        {
            if (sinkConfiguration == null) throw new ArgumentNullException(nameof(sinkConfiguration));
            if (_dispatcher == null)
            {
                Initialize(options);
            }
            return sinkConfiguration.Sink(_sink);
        }

        /// <summary>ثبت در DI (در صورت استفاده از Microsoft.Extensions.DependencyInjection)</summary>
        public static IServiceCollection AddSayehBanDiagnostics(
            this IServiceCollection services,
            DiagnosticsClientOptions options = null,
            IEnumerable<DiagnosticCodeSeedItem> startupCodes = null,
            bool hookGlobalExceptions = true,
            bool hookWinFormsThreadException = true)
        {
            if (services == null) throw new ArgumentNullException(nameof(services));
            var reporter = Initialize(options, startupCodes, hookGlobalExceptions, hookWinFormsThreadException);
            services.AddSingleton(reporter);
            services.AddSingleton(_sink);
            return services;
        }

        /// <summary>ثبت دستی خطای برنامه میزبان یا پکیج</summary>
        public static void CaptureException(
            Exception exception,
            string moduleName = null,
            string customMessage = null,
            bool isFatal = false)
        {
            if (_dispatcher == null || exception == null) return;

            var origin = DiagnosticOriginClassifier.Classify(exception, exception.Source, moduleName);
            var prefix = string.IsNullOrWhiteSpace(_options?.ErrorCodePrefix) ? "APP" : _options.ErrorCodePrefix;
            var errorCode = origin.IsPackageOrigin
                ? "SBFW_PKG_UNHANDLED_EXCEPTION"
                : $"{prefix}_UNHANDLED_EXCEPTION";

            var rawProps = JsonConvert.SerializeObject(new
            {
                ExceptionType = exception.GetType().FullName,
                IsFatal = isFatal
            });

            _dispatcher.CaptureDiagnosticLog(new DiagnosticLogCaptureItem
            {
                ErrorCode = errorCode,
                ServiceName = _options?.ServiceName ?? string.Empty,
                EventType = (byte)DiagnosticEventType.Error,
                ImportanceLevel = (byte)(isFatal ? DiagnosticImportanceLevel.Critical : DiagnosticImportanceLevel.High),
                IsDeletable = false,
                LanguageCode = _options?.DefaultLanguageCode ?? "fa",
                Title = DiagnosticOriginClassifier.FormatTitleWithOrigin(
                    $"خطا در {moduleName ?? _options?.ServiceName ?? "Application"}",
                    origin),
                Message = string.IsNullOrWhiteSpace(customMessage) ? exception.Message : customMessage,
                StackTrace = exception.ToString(),
                LogLevel = isFatal ? "Fatal" : "Error",
                SourceContext = origin.IsPackageOrigin ? (origin.PackageName ?? exception.Source) : exception.Source,
                ModuleName = origin.IsPackageOrigin ? (origin.DetectedModuleName ?? origin.PackageName) : moduleName,
                PropertiesJson = DiagnosticOriginClassifier.MergeOriginProperties(rawProps, origin)
            });
        }

        public static void Shutdown()
        {
            lock (InitLock)
            {
                if (_globalHandlersHooked)
                {
                    AppDomain.CurrentDomain.UnhandledException -= OnUnhandledException;
                    TaskScheduler.UnobservedTaskException -= OnUnobservedTaskException;
                    AppDomain.CurrentDomain.ProcessExit -= OnProcessExit;
                    _globalHandlersHooked = false;
                }

                if (_winFormsHooked)
                {
                    Application.ThreadException -= OnWinFormsThreadException;
                    _winFormsHooked = false;
                }

                _dispatcher?.Dispose();
                _dispatcher = null;
                _sink = null;
            }
        }

        private static void OnUnhandledException(object sender, UnhandledExceptionEventArgs e)
        {
            if (e.ExceptionObject is Exception ex)
            {
                CaptureException(ex, "AppDomain.UnhandledException", ex.Message, e.IsTerminating);
            }
        }

        private static void OnUnobservedTaskException(object sender, UnobservedTaskExceptionEventArgs e)
        {
            if (e.Exception != null)
            {
                CaptureException(e.Exception, "TaskScheduler.UnobservedTaskException", e.Exception.Message, false);
            }
        }

        private static void OnWinFormsThreadException(object sender, ThreadExceptionEventArgs e)
        {
            if (e.Exception != null)
            {
                CaptureException(e.Exception, "WinForms.ThreadException", e.Exception.Message, false);
            }
        }

        private static void OnProcessExit(object sender, EventArgs e)
        {
            Shutdown();
        }
    }
}
