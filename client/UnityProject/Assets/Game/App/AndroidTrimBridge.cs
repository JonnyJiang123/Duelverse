using System;
using UnityEngine;

namespace Duelverse.App
{
    /// <summary>
    /// Registers an Android ComponentCallbacks2 listener so every OS trim-memory
    /// level reaches MobilePowerGovernance, including levels where Unity's
    /// scripting OnLowMemory callback is not raised.
    /// </summary>
    public static class AndroidTrimBridge
    {
        private const string BridgeClass = "com.duelverse.saf.TrimBridge";

        public static void Install(string target)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if (string.IsNullOrWhiteSpace(target)) return;
            try
            {
                using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                using var activity = player.GetStatic<AndroidJavaObject>("currentActivity");
                using var bridge = new AndroidJavaClass(BridgeClass);
                bridge.CallStatic("install", activity, target);
                Debug.Log("DUELVERSE_TRIM_BRIDGE installed target=" + target);
            }
            catch (Exception exception)
            {
                Debug.LogWarning("Android trim bridge unavailable: " + exception.Message);
            }
#endif
        }

        public static void Uninstall()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                using var activity = player.GetStatic<AndroidJavaObject>("currentActivity");
                using var bridge = new AndroidJavaClass(BridgeClass);
                bridge.CallStatic("uninstall", activity);
            }
            catch (Exception exception)
            {
                Debug.LogWarning("Android trim bridge cleanup failed: " + exception.Message);
            }
#endif
        }
    }
}
