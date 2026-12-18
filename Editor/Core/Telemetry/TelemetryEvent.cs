using System;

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
}
/*
TelemetryQueue.Enqueue(new TelemetryEvent
   {
       installationId = LnDConfig.instance.InstallationId,
       unityVersion = Application.unityVersion,
       pluginVersion = "1.0.0",
       action = "GenerateTests",
       mode = "Remote",
       timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds()
   });
*/