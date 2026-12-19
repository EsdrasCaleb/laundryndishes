using System;
using System.Security.Cryptography;
using System.Text;

namespace LaundryNDishes.Core
{
    public enum TelemetryState
    {
        Pending,
        Sent,
        DoNotSend
    }

    [Serializable]
    public class TelemetryEvent
    {
        public const string CurrentPluginVersion = "0.9.1";

        public string id;
        public string installationId;
        public string unityVersion;
        public string pluginVersion;
        public string action;
        public string status;
        public string server;
        public string model;
        public string testId;
        public string sutMethodId;
        public string sceneRelation;
        public string prefabRelation;
        public string objectIdRelation;
        public int contextDepth;
        public bool intentionUsed;
        public string testCaseId;
        public int improvementsCount;
        public int correctionsCount;
        public bool isPureCSharp;
        public string details;
        public long timestamp;

        public TelemetryState state;
    }

    internal static class TelemetryPrivacy
    {
        private const string HashPrefix = "sha256:";
        private const int HashLength = 12;

        public static bool HashIdentifiers(TelemetryEvent ev)
        {
            if (ev == null) return false;

            bool changed = false;
            changed |= HashIdentifier(ref ev.testId);
            changed |= HashIdentifier(ref ev.sceneRelation);
            changed |= HashIdentifier(ref ev.prefabRelation);
            changed |= HashIdentifier(ref ev.objectIdRelation);
            return changed;
        }

        private static bool HashIdentifier(ref string value)
        {
            if (string.IsNullOrEmpty(value) || value.StartsWith(HashPrefix, StringComparison.Ordinal))
                return false;

            using (var sha256 = SHA256.Create())
            {
                byte[] hash = sha256.ComputeHash(Encoding.UTF8.GetBytes(value));
                var shortHash = new StringBuilder(HashPrefix, HashPrefix.Length + HashLength);
                for (int i = 0; i < HashLength / 2; i++)
                    shortHash.Append(hash[i].ToString("x2"));

                value = shortHash.ToString();
                return true;
            }
        }
    }
}
/*
TelemetryQueue.Enqueue(new TelemetryEvent
   {
       installationId = LnDConfig.instance.InstallationId,
       unityVersion = Application.unityVersion,
       pluginVersion = TelemetryEvent.CurrentPluginVersion,
       action = "GenerateTests",
       mode = "Remote",
       timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds()
   });
*/