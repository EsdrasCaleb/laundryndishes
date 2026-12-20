using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using LaundryNDishes.Core;

namespace LaundryNDishes.Core
{
    public static class TelemetryQueue
    {
        private static string PathFile =>
            Path.Combine(Application.dataPath, "../ProjectSettings/LnDTelemetryQueue.json");

        private static List<TelemetryEvent> _cache;
        private static readonly object CacheLock = new object();

        public static bool HasPendingData()
        {
            return GetPending().Count > 0;
        }

        private static List<TelemetryEvent> Load()
        {
            lock (CacheLock)
            {
                if (_cache != null) return _cache;

                _cache = new List<TelemetryEvent>();
                if (!File.Exists(PathFile))
                    return _cache;

                try
                {
                    var wrapper = JsonUtility.FromJson<TelemetryWrapper>(File.ReadAllText(PathFile));
                    _cache = wrapper?.items ?? new List<TelemetryEvent>();

                    bool sanitized = false;
                    foreach (var ev in _cache)
                    {
                        sanitized |= TelemetryPrivacy.HashIdentifiers(ev);
                        if (ev != null && ev.pluginVersion != TelemetryEvent.CurrentPluginVersion)
                        {
                            ev.pluginVersion = TelemetryEvent.CurrentPluginVersion;
                            sanitized = true;
                        }
                    }

                    if (sanitized)
                        Save(_cache);
                }
                catch (Exception ex)
                {
                    _cache = new List<TelemetryEvent>();
                    LnDLog.LogWarning($"[TelemetryQueue] Could not load the telemetry queue ({ex.GetType().Name}); starting with an empty queue.");
                }

                return _cache;
            }
        }

        public static void EnqueueGeneration(
            PromptContextData context,
            string status,
            int correctionsCount = 0,
            int improvementsCount = 0,
            string testId = null,
            string details = null)
        {
            var config = LnDConfig.instance;
            string server = config.ProviderType == LLMProviderType.OpenAIRestServer
                ? config.LlmServerUrl
                : config.ActiveHardwareBackend.ToString();

            string sutClassName = !string.IsNullOrWhiteSpace(context?.SutClassName)
                ? context.SutClassName
                : (context?.SutClass ?? string.Empty);

            string methodName = context?.TargetMethod ?? string.Empty;
            string sutMethodId = string.IsNullOrWhiteSpace(sutClassName)
                ? methodName
                : $"{sutClassName}.{methodName}";

            var ev = new TelemetryEvent
            {
                id = Guid.NewGuid().ToString("N"),
                installationId = config.InstallationId,
                unityVersion = Application.unityVersion,
                pluginVersion = TelemetryEvent.CurrentPluginVersion,
                action = "TestCreated",
                status = status,
                server = string.IsNullOrWhiteSpace(server) ? "-" : server,
                model = string.IsNullOrWhiteSpace(config.LlmModel) ? "-" : config.LlmModel,
                testId = testId ?? string.Empty,
                sutMethodId = sutMethodId,
                sceneRelation = context?.AssociatedScene ?? string.Empty,
                prefabRelation = context?.AssociatedPrefab ?? string.Empty,
                objectIdRelation = context?.AssociatedObject ?? string.Empty,
                contextDepth = config.MaxDepthOfEnhancedContext,
                intentionUsed = config.EnableIntentionPrompt && !string.IsNullOrWhiteSpace(context?.Intention),
                testCaseId = context?.CurrentTestCase?.id ?? string.Empty,
                improvementsCount = improvementsCount,
                correctionsCount = correctionsCount,
                isPureCSharp = context != null && context.IsPureCSharp,
                details = details ?? string.Empty,
                timestamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
                state = TelemetryState.Pending
            };

            Enqueue(ev);
        }

        public static void Enqueue(TelemetryEvent ev)
        {
            if (ev == null) return;

            var config = LnDConfig.instance;
            if (config == null || !config.HasTelemetryConsent) return;

            if (string.IsNullOrWhiteSpace(ev.id))
                ev.id = Guid.NewGuid().ToString("N");
            if (string.IsNullOrWhiteSpace(ev.installationId))
                ev.installationId = config.InstallationId;
            if (string.IsNullOrWhiteSpace(ev.unityVersion))
                ev.unityVersion = Application.unityVersion;
            ev.pluginVersion = TelemetryEvent.CurrentPluginVersion;
            if (string.IsNullOrWhiteSpace(ev.server))
                ev.server = "-";
            if (ev.timestamp == 0)
                ev.timestamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

            ev.state = TelemetryState.Pending;
            TelemetryPrivacy.HashIdentifiers(ev);

            lock (CacheLock)
            {
                var list = Load();
                list.Add(ev);
                Save(list);
            }
        }

        public static List<TelemetryEvent> GetPending()
        {
            lock (CacheLock)
                return Load().FindAll(e => e != null && e.state == TelemetryState.Pending);
        }

        public static void MarkAsSent(List<TelemetryEvent> sent)
        {
            if (sent == null) return;

            lock (CacheLock)
            {
                var list = Load();

                foreach (var ev in sent)
                {
                    if (ev == null) continue;
                    var item = list.Find(x => x != null && x.id == ev.id);
                    if (item != null)
                        item.state = TelemetryState.Sent;
                }

                Save(list);
            }
        }

        public static void ReenableDoNotSendAsPending()
        {
            lock (CacheLock)
            {
                var list = Load();
                bool changed = false;

                foreach (var ev in list)
                {
                    if (ev != null && ev.state == TelemetryState.DoNotSend)
                    {
                        ev.state = TelemetryState.Pending;
                        changed = true;
                    }
                }

                if (changed)
                    Save(list);
            }
        }

        public static void MarkAllAsDoNotSend()
        {
            lock (CacheLock)
            {
                var list = Load();

                foreach (var ev in list)
                {
                    if (ev != null)
                        ev.state = TelemetryState.DoNotSend;
                }

                Save(list);
            }
        }

        public static List<TelemetryEvent> GetReenableData()
        {
            lock (CacheLock)
                return Load().FindAll(e => e != null &&
                    (e.state == TelemetryState.Pending || e.state == TelemetryState.DoNotSend));
        }

        private static void Save(List<TelemetryEvent> list)
        {
            lock (CacheLock)
            {
                string dir = Path.GetDirectoryName(PathFile);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                    Directory.CreateDirectory(dir);

                string json = JsonUtility.ToJson(new TelemetryWrapper { items = list }, true);
                string tempPath = PathFile + ".tmp";
                string backupPath = PathFile + ".bak";

                try
                {
                    File.WriteAllText(tempPath, json);

                    if (File.Exists(PathFile))
                    {
                        try
                        {
                            File.Replace(tempPath, PathFile, backupPath, ignoreMetadataErrors: true);
                        }
                        catch
                        {
                            // Fallback se antivírus/filesystem bloquear File.Replace
                            if (File.Exists(backupPath))
                                File.Delete(backupPath);
                            File.Copy(PathFile, backupPath, overwrite: true);
                            File.Copy(tempPath, PathFile, overwrite: true);
                        }
                    }
                    else
                    {
                        File.Move(tempPath, PathFile);
                    }
                }
                catch (Exception ex)
                {
                    LnDLog.LogWarning($"[TelemetryQueue] Falha ao salvar fila de telemetria: {ex.Message}");
                }
                finally
                {
                    // Garante que backup e temporário morram para não deixar lixo no disco
                    try { if (File.Exists(backupPath)) File.Delete(backupPath); } catch { }
                    try { if (File.Exists(tempPath)) File.Delete(tempPath); } catch { }
                }
            }
        }

        [Serializable]
        private class TelemetryWrapper
        {
            public List<TelemetryEvent> items;
        }
    }
}
