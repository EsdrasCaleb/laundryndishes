using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace LaundryNDishes.Core
{
    public static class TelemetryQueue
    {
        private static string PathFile =>
            Path.Combine(Application.dataPath, "../ProjectSettings/LnDTelemetryQueue.json");

        private static List<TelemetryEvent> _cache;

        public static bool HasPendingData()
        {
            return GetPending().Count > 0;
        }

        private static List<TelemetryEvent> Load()
        {
            if (_cache != null) return _cache;

            if (!File.Exists(PathFile))
            {
                _cache = new List<TelemetryEvent>();
            }
            else
            {
                var wrapper = JsonUtility.FromJson<TelemetryWrapper>(File.ReadAllText(PathFile));
                _cache = wrapper?.items ?? new List<TelemetryEvent>();
            }

            return _cache;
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
                pluginVersion = "1.0.0",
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
            if (!config.TelemetryEnabled) return;

            if (string.IsNullOrWhiteSpace(ev.id))
                ev.id = Guid.NewGuid().ToString("N");
            if (string.IsNullOrWhiteSpace(ev.installationId))
                ev.installationId = config.InstallationId;
            if (string.IsNullOrWhiteSpace(ev.unityVersion))
                ev.unityVersion = Application.unityVersion;
            if (string.IsNullOrWhiteSpace(ev.pluginVersion))
                ev.pluginVersion = "1.0.0";
            if (string.IsNullOrWhiteSpace(ev.server))
                ev.server = "-";
            if (ev.timestamp == 0)
                ev.timestamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

            ev.state = TelemetryState.Pending;

            var list = Load();
            list.Add(ev);
            Save(list);
        }

        public static List<TelemetryEvent> GetPending()
        {
            return Load().FindAll(e => e.state == TelemetryState.Pending);
        }

        public static void MarkAsSent(List<TelemetryEvent> sent)
        {
            var list = Load();

            foreach (var ev in sent)
            {
                var item = list.Find(x => x.id == ev.id);
                if (item != null)
                    item.state = TelemetryState.Sent;
            }

            Save(list);
        }

        public static void MarkAllAsDoNotSend()
        {
            var list = Load();

            foreach (var ev in list)
            {
                ev.state = TelemetryState.DoNotSend;
            }

            Save(list);
        }

        public static List<TelemetryEvent> GetReenableData()
        {
            return Load().FindAll(e =>
                e.state == TelemetryState.Pending ||
                e.state == TelemetryState.DoNotSend
            );
        }

        private static void Save(List<TelemetryEvent> list)
        {
            var wrapper = new TelemetryWrapper { items = list };
            File.WriteAllText(PathFile, JsonUtility.ToJson(wrapper, true));
        }

        [Serializable]
        private class TelemetryWrapper
        {
            public List<TelemetryEvent> items;
        }
    }
}