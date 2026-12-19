using System;
using UnityEngine;

namespace LaundryNDishes.Core
{
    public static class LnDLog
    {
        public static void Log(object message, UnityEngine.Object context = null)
        {
            if (LnDConfig.instance == null || !LnDConfig.instance.LogActions) return;
            Debug.Log(message, context);
        }

        public static void LogWarning(object message, UnityEngine.Object context = null)
        {
            if (LnDConfig.instance == null || !LnDConfig.instance.LogActions) return;
            Debug.LogWarning(message, context);
        }

        public static void LogError(object message, UnityEngine.Object context = null)
        {
            if (LnDConfig.instance == null || !LnDConfig.instance.LogActions) return;
            Debug.LogError(message, context);
        }

        public static void LogException(Exception exception, UnityEngine.Object context = null)
        {
            if (LnDConfig.instance == null || !LnDConfig.instance.LogActions) return;
            Debug.LogException(exception, context);
        }
    }
}