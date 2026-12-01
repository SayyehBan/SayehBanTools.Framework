using Microsoft.AspNetCore.SignalR.Client;
using Newtonsoft.Json;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace SayehBanTools.Framework.Infrastructure.Diagnostics
{
    public interface IDiagnosticsReporter
    {
        void CaptureDiagnosticLog(DiagnosticLogCaptureItem item);
        void CaptureSerilogEvent(SerilogIngestCaptureItem item);
        Task SeedDiagnosticCodesAsync(IEnumerable<DiagnosticCodeSeedItem> codes, CancellationToken cancellationToken = default);
    }

    /// <summary>
    /// صف غیرمسدودکننده و ارسال‌کننده پس‌زمینه برای .NET Framework 4.8.1 (SignalR + fallback HTTP)
    /// </summary>
    public sealed class DiagnosticsDispatcher : IDiagnosticsReporter, IDisposable
    {
        private readonly ConcurrentQueue<DiagnosticLogCaptureItem> _diagQueue = new ConcurrentQueue<DiagnosticLogCaptureItem>();
        private readonly ConcurrentQueue<SerilogIngestCaptureItem> _serilogQueue = new ConcurrentQueue<SerilogIngestCaptureItem>();
        private readonly DiagnosticsClientOptions _options;
        private readonly IReadOnlyList<DiagnosticCodeSeedItem> _startupCodes;
        private readonly string _resolvedGatewayUrl;
        private readonly string _routePrefix;
        private readonly string _resolvedVersion;
        private readonly string _resolvedPlatform;
        private readonly string _resolvedEnvironment;
        private readonly HttpClient _httpClient;
        private readonly SemaphoreSlim _hubLock = new SemaphoreSlim(1, 1);
        private readonly CancellationTokenSource _cts = new CancellationTokenSource();
        private readonly Task _workerTask;
        private HubConnection _hubConnection;
        private DateTime _nextReconnectAttemptUtc = DateTime.MinValue;
        private int _diagCount;
        private int _serilogCount;
        private int _maxCapacity;

        public DiagnosticsDispatcher(
            DiagnosticsClientOptions options,
            IEnumerable<DiagnosticCodeSeedItem> startupCodes = null)
        {
            _options = options ?? new DiagnosticsClientOptions();

            var entryName = Assembly.GetEntryAssembly()?.GetName().Name ?? "SayehBanDesktopApp";
            if (string.IsNullOrWhiteSpace(_options.ServiceName)) _options.ServiceName = entryName;
            if (string.IsNullOrWhiteSpace(_options.ApplicationName)) _options.ApplicationName = _options.ServiceName;
            if (string.IsNullOrWhiteSpace(_options.ErrorCodePrefix))
            {
                _options.ErrorCodePrefix = _options.ServiceName
                    .Replace("-", "_")
                    .Replace(" ", "_")
                    .ToUpperInvariant();
            }

            var providedCodes = startupCodes?.ToList();
            _startupCodes = providedCodes != null && providedCodes.Count > 0
                ? (IReadOnlyList<DiagnosticCodeSeedItem>)providedCodes
                : (_options.AutoSeedDiagnosticCodes
                    ? DefaultDiagnosticCodesFactory.CreateStandardServiceCodes(
                        _options.ServiceName,
                        _options.ErrorCodePrefix,
                        _options.DefaultLanguageCode)
                    : Array.Empty<DiagnosticCodeSeedItem>());

            _maxCapacity = Math.Max(100, Math.Min(50000, _options.MaxQueueCapacity));
            _resolvedGatewayUrl = ResolveGatewayBaseUrl(_options);
            _routePrefix = (_options.DiagnosticsRoutePrefix ?? string.Empty).Trim().Trim('/');
            _resolvedVersion = !string.IsNullOrWhiteSpace(_options.AppVersion)
                ? _options.AppVersion
                : Assembly.GetEntryAssembly()?.GetName().Version?.ToString() ?? "1.0.0";
            _resolvedPlatform = !string.IsNullOrWhiteSpace(_options.PlatformName) ? _options.PlatformName : "Windows";
            _resolvedEnvironment = !string.IsNullOrWhiteSpace(_options.EnvironmentName) ? _options.EnvironmentName : "Production";

            var timeoutSeconds = Math.Max(2, Math.Min(30, _options.HttpTimeoutSeconds));
            _httpClient = new HttpClient
            {
                BaseAddress = new Uri(_resolvedGatewayUrl.TrimEnd('/') + "/"),
                Timeout = TimeSpan.FromSeconds(timeoutSeconds)
            };

            PackageDiagnosticsBridge.RegisterReporter(this, _options);
            _workerTask = Task.Run(() => RunLoopAsync(_cts.Token));
        }

        public void CaptureDiagnosticLog(DiagnosticLogCaptureItem item)
        {
            if (!_options.Enabled || item == null) return;

            EnrichDefaults(item);
            while (Volatile.Read(ref _diagCount) >= _maxCapacity && _diagQueue.TryDequeue(out _))
            {
                Interlocked.Decrement(ref _diagCount);
            }
            _diagQueue.Enqueue(item);
            Interlocked.Increment(ref _diagCount);
        }

        public void CaptureSerilogEvent(SerilogIngestCaptureItem item)
        {
            if (!_options.Enabled || item == null) return;

            if (string.IsNullOrWhiteSpace(item.ServiceName)) item.ServiceName = _options.ServiceName;
            if (item.ApplicationName == null) item.ApplicationName = _options.ApplicationName;
            if (item.PlatformName == null) item.PlatformName = _resolvedPlatform;
            if (item.TechnologyName == null) item.TechnologyName = _options.TechnologyName;
            if (item.ProgrammingLanguageName == null) item.ProgrammingLanguageName = _options.ProgrammingLanguageName;
            if (item.AppVersion == null) item.AppVersion = _resolvedVersion;
            if (item.EnvironmentName == null) item.EnvironmentName = _resolvedEnvironment;
            if (item.MachineName == null) item.MachineName = Environment.MachineName;
            if (!item.OccurredAt.HasValue) item.OccurredAt = DateTime.UtcNow;

            while (Volatile.Read(ref _serilogCount) >= _maxCapacity && _serilogQueue.TryDequeue(out _))
            {
                Interlocked.Decrement(ref _serilogCount);
            }
            _serilogQueue.Enqueue(item);
            Interlocked.Increment(ref _serilogCount);
        }

        public async Task SeedDiagnosticCodesAsync(
            IEnumerable<DiagnosticCodeSeedItem> codes,
            CancellationToken cancellationToken = default)
        {
            if (!_options.Enabled || codes == null) return;

            var list = codes.Where(c => c != null && !string.IsNullOrWhiteSpace(c.ErrorCode)).ToList();
            if (list.Count == 0) return;

            foreach (var item in list)
            {
                if (string.IsNullOrWhiteSpace(item.ServiceName)) item.ServiceName = _options.ServiceName;
                if (string.IsNullOrWhiteSpace(item.LanguageCode)) item.LanguageCode = _options.DefaultLanguageCode;
            }

            if (await TryInvokeHubAsync("SeedDiagnosticCodes", new object[] { list }, cancellationToken).ConfigureAwait(false))
            {
                return;
            }

            if (!_options.FallbackToHttpWhenSignalRDisconnected) return;

            try
            {
                await PostJsonAsync(BuildGatewayPath("api/DiagnosticCodes/BulkMerge"), list, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"[DiagnosticsClient.Framework] SeedDiagnosticCodes skipped: {ex.Message}");
            }
        }

        private async Task RunLoopAsync(CancellationToken stoppingToken)
        {
            if (!_options.Enabled) return;

            await EnsureSignalRConnectedAsync(stoppingToken).ConfigureAwait(false);

            if (_options.AutoSeedDiagnosticCodes && _startupCodes.Count > 0)
            {
                await SeedDiagnosticCodesAsync(_startupCodes, stoppingToken).ConfigureAwait(false);
            }

            var batchSize = Math.Max(1, Math.Min(250, _options.BatchSize));
            var flushInterval = TimeSpan.FromSeconds(Math.Max(1, Math.Min(30, _options.FlushIntervalSeconds)));
            var diagBuffer = new List<DiagnosticLogCaptureItem>(batchSize);
            var serilogBuffer = new List<SerilogIngestCaptureItem>(batchSize);

            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    await Task.Delay(flushInterval, stoppingToken).ConfigureAwait(false);

                    if (_options.UseSignalR &&
                        (_hubConnection == null || _hubConnection.State == HubConnectionState.Disconnected) &&
                        DateTime.UtcNow >= _nextReconnectAttemptUtc)
                    {
                        await EnsureSignalRConnectedAsync(stoppingToken).ConfigureAwait(false);
                    }

                    while (diagBuffer.Count < batchSize && _diagQueue.TryDequeue(out var dItem))
                    {
                        Interlocked.Decrement(ref _diagCount);
                        diagBuffer.Add(dItem);
                    }
                    while (serilogBuffer.Count < batchSize && _serilogQueue.TryDequeue(out var sItem))
                    {
                        Interlocked.Decrement(ref _serilogCount);
                        serilogBuffer.Add(sItem);
                    }

                    if (diagBuffer.Count > 0)
                    {
                        await SendDiagnosticLogsBatchAsync(diagBuffer, stoppingToken).ConfigureAwait(false);
                        diagBuffer.Clear();
                    }

                    if (serilogBuffer.Count > 0)
                    {
                        await SendSerilogBatchAsync(serilogBuffer, stoppingToken).ConfigureAwait(false);
                        serilogBuffer.Clear();
                    }
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    Console.Error.WriteLine($"[DiagnosticsClient.Framework] Flush loop warning: {ex.Message}");
                    diagBuffer.Clear();
                    serilogBuffer.Clear();
                }
            }

            while (_diagQueue.TryDequeue(out var dItem))
            {
                Interlocked.Decrement(ref _diagCount);
                diagBuffer.Add(dItem);
            }
            while (_serilogQueue.TryDequeue(out var sItem))
            {
                Interlocked.Decrement(ref _serilogCount);
                serilogBuffer.Add(sItem);
            }

            using (var shutdownCts = new CancellationTokenSource(TimeSpan.FromSeconds(3)))
            {
                if (diagBuffer.Count > 0)
                    await SendDiagnosticLogsBatchAsync(diagBuffer, shutdownCts.Token).ConfigureAwait(false);
                if (serilogBuffer.Count > 0)
                    await SendSerilogBatchAsync(serilogBuffer, shutdownCts.Token).ConfigureAwait(false);
            }

            await DisposeHubAsync().ConfigureAwait(false);
        }

        private async Task EnsureSignalRConnectedAsync(CancellationToken cancellationToken)
        {
            if (!_options.UseSignalR) return;

            await _hubLock.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                if (_hubConnection != null &&
                    (_hubConnection.State == HubConnectionState.Connected ||
                     _hubConnection.State == HubConnectionState.Connecting ||
                     _hubConnection.State == HubConnectionState.Reconnecting))
                {
                    return;
                }

                if (_hubConnection == null)
                {
                    var hubUrl = $"{_resolvedGatewayUrl}/{BuildGatewayPath("hubs/diagnostics")}";
                    _hubConnection = new HubConnectionBuilder()
                        .WithUrl(hubUrl)
                        .WithAutomaticReconnect(new[] { TimeSpan.Zero, TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(15) })
                        .Build();

                    _hubConnection.Reconnected += async _ =>
                    {
                        try
                        {
                            if (_hubConnection != null && !string.IsNullOrWhiteSpace(_options.ServiceName))
                            {
                                await _hubConnection.InvokeAsync("JoinGroup", $"service:{_options.ServiceName}").ConfigureAwait(false);
                            }
                        }
                        catch
                        {
                            // ignore retry join errors
                        }
                    };
                }

                await _hubConnection.StartAsync(cancellationToken).ConfigureAwait(false);
                if (!string.IsNullOrWhiteSpace(_options.ServiceName))
                {
                    await _hubConnection.InvokeAsync("JoinGroup", $"service:{_options.ServiceName}", cancellationToken).ConfigureAwait(false);
                }
            }
            catch (Exception ex)
            {
                _nextReconnectAttemptUtc = DateTime.UtcNow.AddSeconds(10);
                Console.Error.WriteLine($"[DiagnosticsClient.Framework] SignalR connect deferred: {ex.Message}");
            }
            finally
            {
                _hubLock.Release();
            }
        }

        private async Task<bool> TryInvokeHubAsync(
            string methodName,
            object[] args,
            CancellationToken cancellationToken)
        {
            if (!_options.UseSignalR || _hubConnection == null || _hubConnection.State != HubConnectionState.Connected)
            {
                return false;
            }

            try
            {
                await _hubConnection.InvokeCoreAsync(methodName, args, cancellationToken).ConfigureAwait(false);
                return true;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"[DiagnosticsClient.Framework] SignalR invoke '{methodName}' failed: {ex.Message}");
                return false;
            }
        }

        private async Task SendDiagnosticLogsBatchAsync(
            List<DiagnosticLogCaptureItem> batch,
            CancellationToken cancellationToken)
        {
            if (await TryInvokeHubAsync("ReportDiagnosticLogsBulk", new object[] { batch }, cancellationToken).ConfigureAwait(false))
            {
                return;
            }

            if (!_options.FallbackToHttpWhenSignalRDisconnected) return;

            try
            {
                await PostJsonAsync(
                    BuildGatewayPath("api/DiagnosticLogs/BulkMerge?returnAffectedRows=false"),
                    batch,
                    cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"[DiagnosticsClient.Framework] Gateway DiagnosticLogs/BulkMerge failed: {ex.Message}");
            }
        }

        private async Task SendSerilogBatchAsync(
            List<SerilogIngestCaptureItem> batch,
            CancellationToken cancellationToken)
        {
            if (await TryInvokeHubAsync("IngestSerilogBulk", new object[] { batch, _options.ForwardSerilogToDiagnosticLogs }, cancellationToken).ConfigureAwait(false))
            {
                return;
            }

            if (!_options.FallbackToHttpWhenSignalRDisconnected) return;

            try
            {
                var forward = _options.ForwardSerilogToDiagnosticLogs ? "true" : "false";
                await PostJsonAsync(
                    BuildGatewayPath($"api/SerilogLogs/IngestBulk?forwardToDiagnosticLogs={forward}&returnResolvedContext=false"),
                    batch,
                    cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"[DiagnosticsClient.Framework] Gateway SerilogLogs/IngestBulk failed: {ex.Message}");
            }
        }

        private async Task PostJsonAsync(string relativeUrl, object payload, CancellationToken cancellationToken)
        {
            var json = JsonConvert.SerializeObject(payload);
            using (var content = new StringContent(json, Encoding.UTF8, "application/json"))
            using (var response = await _httpClient.PostAsync(relativeUrl, content, cancellationToken).ConfigureAwait(false))
            {
                if (!response.IsSuccessStatusCode)
                {
                    var body = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                    Console.Error.WriteLine($"[DiagnosticsClient.Framework] HTTP {(int)response.StatusCode}: {body}");
                }
            }
        }

        private async Task DisposeHubAsync()
        {
            if (_hubConnection == null) return;
            try
            {
                await _hubConnection.StopAsync().ConfigureAwait(false);
                await _hubConnection.DisposeAsync().ConfigureAwait(false);
            }
            catch
            {
                // ignore
            }
            finally
            {
                _hubConnection = null;
            }
        }

        private string BuildGatewayPath(string relativePath)
        {
            var cleanRel = relativePath.TrimStart('/');
            return string.IsNullOrEmpty(_routePrefix) ? cleanRel : $"{_routePrefix}/{cleanRel}";
        }

        private void EnrichDefaults(DiagnosticLogCaptureItem item)
        {
            if (string.IsNullOrWhiteSpace(item.ServiceName)) item.ServiceName = _options.ServiceName;
            if (string.IsNullOrWhiteSpace(item.LanguageCode)) item.LanguageCode = _options.DefaultLanguageCode;
            if (item.ApplicationName == null) item.ApplicationName = _options.ApplicationName;
            if (item.PlatformName == null) item.PlatformName = _resolvedPlatform;
            if (item.TechnologyName == null) item.TechnologyName = _options.TechnologyName;
            if (item.ProgrammingLanguageName == null) item.ProgrammingLanguageName = _options.ProgrammingLanguageName;
            if (item.AppVersion == null) item.AppVersion = _resolvedVersion;
            if (item.EnvironmentName == null) item.EnvironmentName = _resolvedEnvironment;
            if (item.MachineName == null) item.MachineName = Environment.MachineName;
            if (!item.OccurredAt.HasValue) item.OccurredAt = DateTime.UtcNow;
            if (!item.IsDeletable.HasValue) item.IsDeletable = item.ImportanceLevel <= (byte)DiagnosticImportanceLevel.Medium;
        }

        internal static string ResolveGatewayBaseUrl(DiagnosticsClientOptions options)
        {
            var envOverride = Environment.GetEnvironmentVariable("DIAGNOSTICS_GATEWAY_URL")
                ?? Environment.GetEnvironmentVariable("GATEWAY_URL");
            if (!string.IsNullOrWhiteSpace(envOverride))
            {
                return envOverride.Trim().TrimEnd('/');
            }

            if (Uri.TryCreate(options.GatewayBaseUrl, UriKind.Absolute, out var uri) &&
                (uri.Host.Equals("api_gateway", StringComparison.OrdinalIgnoreCase) ||
                 uri.Host.Equals("api_diagnostics", StringComparison.OrdinalIgnoreCase)) &&
                !string.IsNullOrWhiteSpace(options.LocalGatewayFallbackUrl))
            {
                return options.LocalGatewayFallbackUrl.Trim().TrimEnd('/');
            }

            return options.GatewayBaseUrl.Trim().TrimEnd('/');
        }

        public void Dispose()
        {
            PackageDiagnosticsBridge.UnregisterReporter(this);
            _cts.Cancel();
            try
            {
                _workerTask.Wait(TimeSpan.FromSeconds(4));
            }
            catch
            {
                // ignore shutdown wait errors
            }
            _httpClient.Dispose();
            _hubLock.Dispose();
            _cts.Dispose();
        }
    }
}
