using System;
using System.IO;
using UnityEngine;

namespace Duelverse.App
{
    public static class AndroidSafImporter
    {
        private const string BridgeClass = "com.duelverse.saf.SafBridge";

        public static bool RequestZip(string gameObjectName, string callbackMethod)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                using var activity = player.GetStatic<AndroidJavaObject>("currentActivity");
                using var bridge = new AndroidJavaClass(BridgeClass);
                bridge.CallStatic("openZip", activity, gameObjectName, callbackMethod);
                return true;
            }
            catch (Exception exception)
            {
                Debug.LogWarning("Android SAF unavailable: " + exception.Message);
                return false;
            }
#else
            return false;
#endif
        }

        public static string CopyPickedUriToCache(string uri)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                using var activity = player.GetStatic<AndroidJavaObject>("currentActivity");
                using var bridge = new AndroidJavaClass(BridgeClass);
                return bridge.CallStatic<string>("copyToCache", activity, uri, "");
            }
            catch (Exception exception)
            {
                Debug.LogWarning("Android SAF copy failed: " + exception.Message);
                return null;
            }
#else
            return null;
#endif
        }

        public static void DeleteCachedFile(string path)
        {
            try { if (!string.IsNullOrWhiteSpace(path) && File.Exists(path)) File.Delete(path); }
            catch (Exception exception) { Debug.LogWarning("SAF cache cleanup failed: " + exception.Message); }
        }
    }
}
