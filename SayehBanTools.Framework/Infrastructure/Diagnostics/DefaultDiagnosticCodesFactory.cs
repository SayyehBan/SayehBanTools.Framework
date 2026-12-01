using System.Collections.Generic;

namespace SayehBanTools.Framework.Infrastructure.Diagnostics
{
    /// <summary>
    /// تولیدکننده خودکار کاتالوگ کدهای خطا و هشدار استاندارد برای برنامه‌های .NET Framework 4.8.1
    /// </summary>
    public static class DefaultDiagnosticCodesFactory
    {
        public static IReadOnlyList<DiagnosticCodeSeedItem> CreateStandardServiceCodes(
            string serviceName,
            string errorCodePrefix,
            string languageCode = "fa")
        {
            var svc = string.IsNullOrWhiteSpace(serviceName) ? "DesktopApp" : serviceName.Trim();
            var prefix = string.IsNullOrWhiteSpace(errorCodePrefix)
                ? svc.ToUpperInvariant().Replace("-", "_").Replace(" ", "_")
                : errorCodePrefix.Trim().ToUpperInvariant();
            var lang = string.IsNullOrWhiteSpace(languageCode) ? "fa" : languageCode.Trim().ToLowerInvariant();

            return new List<DiagnosticCodeSeedItem>
            {
                new DiagnosticCodeSeedItem
                {
                    ErrorCode = $"{prefix}_UNHANDLED_EXCEPTION",
                    ServiceName = svc,
                    EventType = (byte)DiagnosticEventType.Error,
                    ImportanceLevel = (byte)DiagnosticImportanceLevel.Critical,
                    IsDeletable = false,
                    LanguageCode = lang,
                    Title = $"خطای بحرانی کنترل‌نشده در {svc}",
                    Description = $"یک استثنای کنترل‌نشده در برنامه {svc} رخ داده است.",
                    ResolutionSteps = "1. جزئیات StackTrace و CorrelationId را بررسی کنید.\n2. ورودی‌ها و اتصال شبکه/دیتابیس را کنترل نمایید."
                },
                new DiagnosticCodeSeedItem
                {
                    ErrorCode = $"{prefix}_WINFORMS_THREAD_EXCEPTION",
                    ServiceName = svc,
                    EventType = (byte)DiagnosticEventType.Error,
                    ImportanceLevel = (byte)DiagnosticImportanceLevel.High,
                    IsDeletable = false,
                    LanguageCode = lang,
                    Title = $"خطای ترد رابط کاربری (WinForms) در {svc}",
                    Description = "در حین اجرای رویداد فرم ویندوزی خطای کنترل‌نشده رخ داده است.",
                    ResolutionSteps = "جزئیات Exception و نام فرم/ماژول را در لاگ بررسی کنید."
                },
                new DiagnosticCodeSeedItem
                {
                    ErrorCode = "SBFW_PKG_UNHANDLED_EXCEPTION",
                    ServiceName = svc,
                    EventType = (byte)DiagnosticEventType.Error,
                    ImportanceLevel = (byte)DiagnosticImportanceLevel.Critical,
                    IsDeletable = false,
                    LanguageCode = lang,
                    Title = "[Package: SayehBanTools.Framework] خطای کنترل‌نشده درون پکیج",
                    Description = "یک استثنای کنترل‌نشده از درون متدهای پکیج SayehBanTools.Framework رخ داده است.",
                    ResolutionSteps = "فیلدهای PackageName و DetectedModule در PropertiesJson را بررسی کنید."
                },
                new DiagnosticCodeSeedItem
                {
                    ErrorCode = "SBFW_PKG_WARNING",
                    ServiceName = svc,
                    EventType = (byte)DiagnosticEventType.Warning,
                    ImportanceLevel = (byte)DiagnosticImportanceLevel.Medium,
                    IsDeletable = true,
                    LanguageCode = lang,
                    Title = "[Package: SayehBanTools.Framework] هشدار داخلی پکیج",
                    Description = "یکی از ابزارهای پکیج SayehBanTools.Framework با هشدار مواجه شده است.",
                    ResolutionSteps = "جزئیات ModuleName و PropertiesJson را در داشبورد مانیتورینگ بررسی کنید."
                }
            };
        }
    }
}
