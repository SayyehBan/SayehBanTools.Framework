using Newtonsoft.Json;
using System;
using System.Collections.Generic;

namespace SayehBanTools.Framework.Infrastructure.Diagnostics
{
    /// <summary>
    /// نتیجه تشخیص منشأ خطا یا هشدار (از پکیج SayehBanTools.Framework یا از پروژه میزبان)
    /// </summary>
    public sealed class DiagnosticOriginInfo
    {
        public DiagnosticOriginInfo(string errorOrigin, string packageName, string detectedModuleName)
        {
            ErrorOrigin = errorOrigin;
            PackageName = packageName;
            DetectedModuleName = detectedModuleName;
        }

        public string ErrorOrigin { get; }
        public string PackageName { get; }
        public string DetectedModuleName { get; }
        public bool IsPackageOrigin => string.Equals(ErrorOrigin, "Package", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// تشخیص خودکار اینکه خطا/هشدار از پکیج SayehBanTools.Framework بوده یا از پروژه میزبان
    /// </summary>
    public static class DiagnosticOriginClassifier
    {
        private const string PackageNameFramework = "SayehBanTools.Framework";

        public static string CurrentPackageVersion { get; } =
            typeof(DiagnosticOriginClassifier).Assembly.GetName().Version?.ToString() ?? "1.4.4";

        public static DiagnosticOriginInfo Classify(
            Exception exception,
            string sourceContext,
            string moduleName,
            string explicitOrigin = null,
            string explicitPackageName = null)
        {
            if (string.Equals(explicitOrigin, "Package", StringComparison.OrdinalIgnoreCase) ||
                !string.IsNullOrWhiteSpace(explicitPackageName))
            {
                var pkg = string.IsNullOrWhiteSpace(explicitPackageName) ? PackageNameFramework : explicitPackageName.Trim();
                return new DiagnosticOriginInfo("Package", pkg, moduleName ?? sourceContext);
            }

            if (exception != null)
            {
                for (var current = exception; current != null; current = current.InnerException)
                {
                    var declaringType = current.TargetSite?.DeclaringType;
                    var asmName = declaringType?.Assembly.GetName().Name;
                    if (string.Equals(asmName, PackageNameFramework, StringComparison.OrdinalIgnoreCase))
                    {
                        var mod = declaringType != null && current.TargetSite != null
                            ? $"{declaringType.Name}.{current.TargetSite.Name}"
                            : moduleName;
                        return new DiagnosticOriginInfo("Package", PackageNameFramework, mod);
                    }
                }

                var stack = exception.StackTrace;
                if (!string.IsNullOrWhiteSpace(stack))
                {
                    var lines = stack.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                    foreach (var rawLine in lines)
                    {
                        var line = rawLine.Trim();
                        if (line.Contains("SayehBanTools.Framework.Infrastructure.Diagnostics.SayehBanDiagnosticsManager"))
                            continue;

                        if (line.Contains("SayehBanTools.Framework."))
                            return new DiagnosticOriginInfo("Package", PackageNameFramework, moduleName);
                    }
                }
            }

            if (IsPackageNamespace(sourceContext))
                return new DiagnosticOriginInfo("Package", PackageNameFramework, moduleName ?? sourceContext);

            if (IsPackageNamespace(moduleName))
                return new DiagnosticOriginInfo("Package", PackageNameFramework, moduleName);

            return new DiagnosticOriginInfo("HostProject", null, moduleName ?? sourceContext);
        }

        public static string MergeOriginProperties(string existingPropertiesJson, DiagnosticOriginInfo origin)
        {
            var dict = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);

            if (!string.IsNullOrWhiteSpace(existingPropertiesJson))
            {
                try
                {
                    var parsed = JsonConvert.DeserializeObject<Dictionary<string, object>>(existingPropertiesJson);
                    if (parsed != null)
                    {
                        foreach (var kv in parsed)
                        {
                            dict[kv.Key] = kv.Value;
                        }
                    }
                }
                catch
                {
                    dict["RawProperties"] = existingPropertiesJson;
                }
            }

            dict["ErrorOrigin"] = origin.ErrorOrigin;
            if (!string.IsNullOrWhiteSpace(origin.PackageName))
            {
                dict["PackageName"] = origin.PackageName;
                dict["PackageVersion"] = CurrentPackageVersion;
            }
            if (!string.IsNullOrWhiteSpace(origin.DetectedModuleName) && !dict.ContainsKey("DetectedModule"))
            {
                dict["DetectedModule"] = origin.DetectedModuleName;
            }

            return JsonConvert.SerializeObject(dict);
        }

        public static string FormatTitleWithOrigin(string baseTitle, DiagnosticOriginInfo origin)
        {
            if (!origin.IsPackageOrigin || string.IsNullOrWhiteSpace(origin.PackageName))
                return baseTitle;

            var prefix = $"[Package: {origin.PackageName}]";
            return baseTitle.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
                ? baseTitle
                : $"{prefix} {baseTitle}";
        }

        private static bool IsPackageNamespace(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return false;
            var trimmed = value.Trim();
            if (trimmed.StartsWith("SayehBanTools.Framework.Infrastructure.Diagnostics", StringComparison.OrdinalIgnoreCase))
                return false;

            return trimmed.StartsWith(PackageNameFramework, StringComparison.OrdinalIgnoreCase);
        }
    }
}
