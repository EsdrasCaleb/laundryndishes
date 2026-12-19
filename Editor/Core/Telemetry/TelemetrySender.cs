using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;

namespace LaundryNDishes.Core
{
    [InitializeOnLoad]
    public static class TelemetrySender
    {
        // Substitua pela URL /exec do seu Apps Script Web App
        private const string EndpointUrl = "https://script.google.com/macros/s/AKfycbwV_6hSEzmUH_dN3l5kaFz43TZS4nSQdNHCRdamVwfbjVGQUCWHrYSyAPwS6UuTiHQBiA/exec";

        private const double FlushIntervalSeconds = 120.0;
        private const int BatchSize = 25;
        private const double MaxBackoffSeconds = 900.0; // 15 min
        public static bool IsSending => _isSending;

        public static Task<bool> SendBatchAsync(List<TelemetryEvent> events)
        {
            if (events == null || events.Count == 0 || _isSending)
                return Task.FromResult(false);

            var snapshot = new List<TelemetryEvent>(events);
            return Task.Run(() => SendExplicitBatchInternalAsync(snapshot, _cts.Token));
        }

        public static Task<bool> SendAsync(TelemetryEvent ev)
        {
            if (ev == null) return Task.FromResult(false);
            return SendBatchAsync(new List<TelemetryEvent> { ev });
        }

        public static void SendBatch(List<TelemetryEvent> events) => _ = SendBatchAsync(events);

        public static void Send(TelemetryEvent ev) => _ = SendAsync(ev);

        private static async Task<bool> SendExplicitBatchInternalAsync(List<TelemetryEvent> events, CancellationToken ct)
        {
            // Bloqueia qualquer execução concorrente até a atual terminar ou falhar
            if (!await SendLock.WaitAsync(0, ct))
                return false;

            _isSending = true;
            int totalSent = 0;

            try
            {
                for (int i = 0; i < events.Count; i += BatchSize)
                {
                    ct.ThrowIfCancellationRequested();

                    bool telemetryAllowed = false;
                    await RunOnMainThreadAsync(() =>
                    {
                        var config = LnDConfig.instance;
                        telemetryAllowed = config != null && config.HasTelemetryConsent;
                    }, ct);
                    if (!telemetryAllowed) return false;

                    int count = Math.Min(BatchSize, events.Count - i);
                    var chunk = events.GetRange(i, count);

                    bool ok = await PostBatchAsync(chunk, ct);
                    if (!ok)
                    {
                        ApplyBackoff();
                        InvokeBatchCompletedOnMainThread(totalSent, false);
                        return false;
                    }

                    // Só marca como enviado APÓS o servidor confirmar HTTP 2xx + success
                    await RunOnMainThreadAsync(() => TelemetryQueue.MarkAsSent(chunk), ct);
                    totalSent += chunk.Count;
                }

                ResetBackoff();
                InvokeBatchCompletedOnMainThread(totalSent, true);
                return true;
            }
            catch (OperationCanceledException)
            {
                return false;
            }
            catch (Exception ex)
            {
                LnDLog.LogWarning($"[TelemetrySender] Falha ao enviar lote: {ex.Message}");
                ApplyBackoff();
                InvokeBatchCompletedOnMainThread(totalSent, false);
                return false;
            }
            finally
            {
                _isSending = false;
                SendLock.Release();
            }
        }

        public static Task<bool> RequestDeleteAsync(string installationId)
        {
            if (string.IsNullOrEmpty(installationId) || _isSending)
                return Task.FromResult(false);

            // Captura Application.unityVersion na main thread antes de ir para background
            var ev = new TelemetryEvent
            {
                id = Guid.NewGuid().ToString("N"),
                installationId = installationId,
                unityVersion = Application.unityVersion,
                pluginVersion = TelemetryEvent.CurrentPluginVersion,
                action = "TelemetryDeleted",
                status = "REQUESTED",
                server = "-",
                model = "-",
                timestamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
                state = TelemetryState.Pending
            };

            return Task.Run(async () =>
            {
                if (!await SendLock.WaitAsync(0, CancellationToken.None))
                    return false;

                _isSending = true;
                try
                {
                    return await PostBatchAsync(new List<TelemetryEvent> { ev }, CancellationToken.None);
                }
                catch
                {
                    return false;
                }
                finally
                {
                    _isSending = false;
                    SendLock.Release();
                }
            });
        }

        private static readonly HttpClient Http = new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(15)
        };

        private static readonly SemaphoreSlim SendLock = new SemaphoreSlim(1, 1);

        private static DateTime _nextAllowedRunUtc;
        private static double _currentBackoffSeconds = FlushIntervalSeconds;
        private static bool _isSending;
        private static CancellationTokenSource _cts = new CancellationTokenSource();

        public static event Action<int, bool> OnBatchCompleted; // (sentCount, success)

        static TelemetrySender()
        {
            EditorApplication.update -= OnEditorUpdate;
            EditorApplication.update += OnEditorUpdate;

            AssemblyReloadEvents.beforeAssemblyReload -= OnBeforeAssemblyReload;
            AssemblyReloadEvents.beforeAssemblyReload += OnBeforeAssemblyReload;
            
            EditorApplication.playModeStateChanged -= OnPlayModeStateChanged;
            EditorApplication.playModeStateChanged += OnPlayModeStateChanged;

            EditorApplication.quitting -= OnEditorQuitting;
            EditorApplication.quitting += OnEditorQuitting;

            // Primeira checagem após um pequeno respiro na abertura do Editor
            _nextAllowedRunUtc = DateTime.UtcNow.AddSeconds(15.0);
        }
        
        private static void OnPlayModeStateChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.ExitingEditMode || state == PlayModeStateChange.ExitingPlayMode)
            {
                OnBatchCompleted = null;
            }
        }
        

        private static void OnBeforeAssemblyReload()
        {
            _cts.Cancel();
        }

        private static void OnEditorQuitting()
        {
            _cts.Cancel();
        }

        private static void OnEditorUpdate()
        {
            if (_isSending) return;
            if (EditorApplication.isCompiling || EditorApplication.isUpdating) return;
            if (DateTime.UtcNow < _nextAllowedRunUtc) return;

            var config = LnDConfig.instance;
            if (config == null || !config.HasTelemetryConsent) return;
            if (!TelemetryQueue.HasPendingData())
            {
                _nextAllowedRunUtc = DateTime.UtcNow.AddSeconds(FlushIntervalSeconds);
                return;
            }

            _nextAllowedRunUtc = DateTime.UtcNow.AddSeconds(FlushIntervalSeconds);
            _ = FlushPendingAsync();
        }

        /// <summary>
        /// Dispara um envio imediato em background (ex.: botão manual ou fim de fluxo).
        /// </summary>
        public static Task<bool> FlushPendingAsync()
        {
            return Task.Run(() => FlushPendingInternalAsync(_cts.Token));
        }

        private static async Task<bool> FlushPendingInternalAsync(CancellationToken ct)
        {
            if (!await SendLock.WaitAsync(0, ct))
                return false;

            _isSending = true;
            int totalSent = 0;

            try
            {
                while (!ct.IsCancellationRequested)
                {
                    List<TelemetryEvent> batch = null;
                    bool telemetryAllowed = false;
                    Exception readEx = null;

                    // Tudo que acessa LnDConfig (EditorPrefs) e TelemetryQueue roda na main thread
                    await RunOnMainThreadAsync(() =>
                    {
                        try
                        {
                            var config = LnDConfig.instance;
                            if (config == null || !config.HasTelemetryConsent)
                                return;

                            telemetryAllowed = true;

                            var pending = TelemetryQueue.GetPending();
                            if (pending == null || pending.Count == 0) return;

                            int count = Math.Min(BatchSize, pending.Count);
                            batch = pending.GetRange(0, count);
                        }
                        catch (Exception ex)
                        {
                            readEx = ex;
                        }
                    }, ct);

                    if (readEx != null) throw readEx;
                    if (!telemetryAllowed) return false;
                    if (batch == null || batch.Count == 0) break;

                    bool ok = await PostBatchAsync(batch, ct);
                    if (!ok)
                    {
                        ApplyBackoff();
                        InvokeBatchCompletedOnMainThread(totalSent, false);
                        return false;
                    }

                    await RunOnMainThreadAsync(() => TelemetryQueue.MarkAsSent(batch), ct);
                    totalSent += batch.Count;
                }

                ResetBackoff();
                if (totalSent > 0)
                    InvokeBatchCompletedOnMainThread(totalSent, true);

                return true;
            }
            catch (OperationCanceledException)
            {
                return false;
            }
            catch (Exception ex)
            {
                LnDLog.LogWarning($"[TelemetrySender] Falha no flush em background: {ex.Message}");
                ApplyBackoff();
                InvokeBatchCompletedOnMainThread(totalSent, false);
                return false;
            }
            finally
            {
                _isSending = false;
                SendLock.Release();
            }
        }
        
        public static bool RequestDelete(string installationId)
        {
            try
            {
                var ev = new TelemetryEvent
                {
                    id = Guid.NewGuid().ToString("N"),
                    installationId = installationId,
                    unityVersion = Application.unityVersion,
                    pluginVersion = TelemetryEvent.CurrentPluginVersion,
                    action = "TelemetryDeleted",
                    status = "REQUESTED",
                    server = "-",
                    model = "-",
                    timestamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
                    state = TelemetryState.Pending
                };

                var task = Task.Run(() => PostBatchAsync(new List<TelemetryEvent> { ev }, CancellationToken.None));
                task.Wait(TimeSpan.FromSeconds(15));
                return task.IsCompletedSuccessfully && task.Result;
            }
            catch
            {
                return false;
            }
        }

        private static async Task<bool> PostBatchAsync(List<TelemetryEvent> batch, CancellationToken ct)
        {
            foreach (var ev in batch)
            {
                if (ev == null) continue;
                TelemetryPrivacy.HashIdentifiers(ev);
                ev.pluginVersion = TelemetryEvent.CurrentPluginVersion;
            }

            var wrapper = new TelemetryBatchPayload { events = batch };
            string json = JsonUtility.ToJson(wrapper);

            using var content = new StringContent(json, Encoding.UTF8, "application/json");
            using var response = await Http.PostAsync(EndpointUrl, content, ct);

            if (!response.IsSuccessStatusCode)
                return false;

            string body = await response.Content.ReadAsStringAsync();
            if (string.IsNullOrWhiteSpace(body))
                return false;

            try
            {
                var result = JsonUtility.FromJson<TelemetryResponse>(body);
                return result != null && (
                    string.Equals(result.result, "success", StringComparison.OrdinalIgnoreCase) ||
                    result.success);
            }
            catch
            {
                return false;
            }
        }

        private static void ApplyBackoff()
        {
            _currentBackoffSeconds = Math.Min(MaxBackoffSeconds, _currentBackoffSeconds * 2.0);
            _nextAllowedRunUtc = DateTime.UtcNow.AddSeconds(_currentBackoffSeconds);
        }

        private static void ResetBackoff()
        {
            _currentBackoffSeconds = FlushIntervalSeconds;
            _nextAllowedRunUtc = DateTime.UtcNow.AddSeconds(FlushIntervalSeconds);
        }

        private static void InvokeBatchCompletedOnMainThread(int count, bool success)
        {
            EditorApplication.delayCall += () => OnBatchCompleted?.Invoke(count, success);
        }

        private static Task RunOnMainThreadAsync(Action action, CancellationToken ct)
        {
            var tcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            EditorApplication.delayCall += () =>
            {
                if (ct.IsCancellationRequested)
                {
                    tcs.TrySetCanceled(ct);
                    return;
                }
                try
                {
                    action();
                    tcs.TrySetResult(true);
                }
                catch (Exception ex)
                {
                    tcs.TrySetException(ex);
                }
            };
            return tcs.Task;
        }

        [Serializable]
        private class TelemetryBatchPayload
        {
            public List<TelemetryEvent> events;
        }

        [Serializable]
        private class TelemetryResponse
        {
            public string result;
            public bool success;
        }
    }
}