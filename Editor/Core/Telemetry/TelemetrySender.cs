using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEditor;
using UnityEditor.Callbacks;
using UnityEngine;

namespace LaundryNDishes.Core
{
    [InitializeOnLoad]
    public static class TelemetrySender
    {
        private const string EndpointUrl =
            "https://script.google.com/macros/s/AKfycbwbs9QsRZRDsCyu5BYpQ41yeZfebdSrQhqntICQLmzK1veDTHqfgbta2SQJW-HKfdt5dw/exec";

        private const int BatchSize = 25;

        private static readonly HttpClientHandler HttpHandler = new HttpClientHandler
        {
            AllowAutoRedirect = false
        };

        private static readonly HttpClient Http = new HttpClient(HttpHandler)
        {
            Timeout = TimeSpan.FromSeconds(15)
        };

        private static readonly SemaphoreSlim SendLock = new SemaphoreSlim(1, 1);

        private static bool _isSending;
        private static CancellationTokenSource _cts = new CancellationTokenSource();

        public static bool IsSending => _isSending;
        public static event Action<int, bool> OnBatchCompleted; // (sentCount, success)

        static TelemetrySender()
        {
            AssemblyReloadEvents.beforeAssemblyReload -= OnBeforeAssemblyReload;
            AssemblyReloadEvents.beforeAssemblyReload += OnBeforeAssemblyReload;

            EditorApplication.playModeStateChanged -= OnPlayModeStateChanged;
            EditorApplication.playModeStateChanged += OnPlayModeStateChanged;

            EditorApplication.quitting -= OnEditorQuitting;
            EditorApplication.quitting += OnEditorQuitting;
        }

        [DidReloadScripts]
        private static void OnDidReloadScripts()
        {
            FlushOnDomainReload();
        }

        public static void FlushOnDomainReload()
        {
            EditorApplication.delayCall += () =>
            {
                if (_isSending || EditorApplication.isCompiling || EditorApplication.isUpdating)
                    return;

                var config = LnDConfig.instance;
                if (config == null || !config.HasTelemetryConsent)
                    return;

                if (!TelemetryQueue.HasPendingData())
                    return;

                _ = FlushPendingAsync();
            };
        }

        public static Task<bool> SendBatchAsync(List<TelemetryEvent> events)
        {
            if (events == null || events.Count == 0 || _isSending)
                return Task.FromResult(false);

            var snapshot = new List<TelemetryEvent>(events);
            return Task.Run(() => SendChunksInternalAsync(snapshot, markAsSent: true, ct: _cts.Token));
        }

        public static Task<bool> SendAsync(TelemetryEvent ev)
        {
            if (ev == null) return Task.FromResult(false);
            return SendBatchAsync(new List<TelemetryEvent> { ev });
        }

        public static void SendBatch(List<TelemetryEvent> events) => _ = SendBatchAsync(events);
        public static void Send(TelemetryEvent ev) => _ = SendAsync(ev);

        public static Task<bool> FlushPendingAsync()
        {
            return Task.Run(() => FlushPendingInternalAsync(_cts.Token));
        }

        public static Task<bool> RequestDeleteAsync(string installationId)
        {
            if (string.IsNullOrEmpty(installationId) || _isSending)
                return Task.FromResult(false);

            return Task.Run(() => RequestDeleteInternalAsync(installationId));
        }

        private static async Task<bool> RequestDeleteInternalAsync(string installationId)
        {
            if (!await SendLock.WaitAsync(0, CancellationToken.None))
                return false;

            _isSending = true;
            try
            {
                // Espelha o identificador armazenado na planilha (se houver hash no TelemetryPrivacy)
                var probe = new TelemetryEvent { installationId = installationId };
                TelemetryPrivacy.HashIdentifiers(probe);
                string targetId = string.IsNullOrWhiteSpace(probe.installationId) ? installationId : probe.installationId;

                string url = $"{EndpointUrl}?action=delete&installationId={Uri.EscapeDataString(targetId)}";

                using var response = await Http.GetAsync(url, CancellationToken.None);

                // Apps Script pode retornar 302 para echo ou 200 direto
                if (response.StatusCode == HttpStatusCode.Redirect ||
                    response.StatusCode == HttpStatusCode.MovedPermanently ||
                    response.StatusCode == HttpStatusCode.SeeOther ||
                    (int)response.StatusCode == 307 ||
                    (int)response.StatusCode == 308)
                {
                    var redirectUri = response.Headers.Location;
                    if (redirectUri == null) return false;

                    using var echoResponse = await Http.GetAsync(redirectUri, CancellationToken.None);
                    if (!echoResponse.IsSuccessStatusCode) return false;
                    string body = await echoResponse.Content.ReadAsStringAsync();
                    return IsSuccessResponse(body);
                }

                if (!response.IsSuccessStatusCode) return false;
                string directBody = await response.Content.ReadAsStringAsync();
                return IsSuccessResponse(directBody);
            }
            catch (Exception ex)
            {
                LnDLog.LogWarning($"[TelemetrySender] Falha ao solicitar exclusão: {ex.Message}");
                return false;
            }
            finally
            {
                _isSending = false;
                SendLock.Release();
            }
        }

        private static bool IsSuccessResponse(string body)
        {
            if (string.IsNullOrWhiteSpace(body)) return false;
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
                        InvokeBatchCompletedOnMainThread(totalSent, false);
                        return false;
                    }

                    await RunOnMainThreadAsync(() => TelemetryQueue.MarkAsSent(batch), ct);
                    totalSent += batch.Count;
                }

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
                LnDLog.LogWarning($"[TelemetrySender] Falha no flush no Domain Reload: {ex.Message}");
                InvokeBatchCompletedOnMainThread(totalSent, false);
                return false;
            }
            finally
            {
                _isSending = false;
                SendLock.Release();
            }
        }

        private static async Task<bool> SendChunksInternalAsync(List<TelemetryEvent> events, bool markAsSent, CancellationToken ct)
        {
            if (!await SendLock.WaitAsync(0, ct))
                return false;

            _isSending = true;
            int totalSent = 0;

            try
            {
                for (int i = 0; i < events.Count; i += BatchSize)
                {
                    ct.ThrowIfCancellationRequested();

                    if (markAsSent)
                    {
                        bool telemetryAllowed = false;
                        await RunOnMainThreadAsync(() =>
                        {
                            var config = LnDConfig.instance;
                            telemetryAllowed = config != null && config.HasTelemetryConsent;
                        }, ct);
                        if (!telemetryAllowed) return false;
                    }

                    int count = Math.Min(BatchSize, events.Count - i);
                    var chunk = events.GetRange(i, count);

                    bool ok = await PostBatchAsync(chunk, ct);
                    if (!ok)
                    {
                        InvokeBatchCompletedOnMainThread(totalSent, false);
                        return false;
                    }

                    if (markAsSent)
                        await RunOnMainThreadAsync(() => TelemetryQueue.MarkAsSent(chunk), ct);

                    totalSent += chunk.Count;
                }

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
                InvokeBatchCompletedOnMainThread(totalSent, false);
                return false;
            }
            finally
            {
                _isSending = false;
                SendLock.Release();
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

            string body;
            if (response.StatusCode == HttpStatusCode.Redirect ||
                response.StatusCode == HttpStatusCode.MovedPermanently ||
                response.StatusCode == HttpStatusCode.SeeOther ||
                (int)response.StatusCode == 307 ||
                (int)response.StatusCode == 308)
            {
                var redirectUri = response.Headers.Location;
                if (redirectUri == null)
                {
                    LnDLog.LogWarning($"[TelemetrySender] Redirect {(int)response.StatusCode} sem Location.");
                    return false;
                }

                using var echoResponse = await Http.GetAsync(redirectUri, ct);
                if (!echoResponse.IsSuccessStatusCode)
                {
                    LnDLog.LogWarning($"[TelemetrySender] Falha no echo GET: {(int)echoResponse.StatusCode}");
                    return false;
                }
                body = await echoResponse.Content.ReadAsStringAsync();
            }
            else
            {
                if (!response.IsSuccessStatusCode)
                {
                    LnDLog.LogWarning($"[TelemetrySender] HTTP {(int)response.StatusCode} no POST.");
                    return false;
                }
                body = await response.Content.ReadAsStringAsync();
            }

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
                LnDLog.LogWarning($"[TelemetrySender] Resposta não-JSON do Apps Script: {body}");
                return false;
            }
        }

        private static void OnPlayModeStateChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.ExitingEditMode || state == PlayModeStateChange.ExitingPlayMode)
                OnBatchCompleted = null;
        }

        private static void OnBeforeAssemblyReload() => _cts.Cancel();
        private static void OnEditorQuitting() => _cts.Cancel();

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
