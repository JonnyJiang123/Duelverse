using System;
using System.IO;
using UnityEngine;

namespace Duelverse.App
{
    public static class DeviceStorage
    {
        public static long AvailableBytes()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using var stat = new AndroidJavaObject("android.os.StatFs", Application.persistentDataPath);
                return stat.Call<long>("getAvailableBytes");
            }
            catch (Exception exception)
            {
                Debug.LogWarning("StatFs unavailable: " + exception.Message);
                return -1;
            }
#else
            try
            {
                string root = Path.GetPathRoot(Application.persistentDataPath);
                return string.IsNullOrEmpty(root) ? -1 : new DriveInfo(root).AvailableFreeSpace;
            }
            catch (Exception exception)
            {
                Debug.LogWarning("DriveInfo unavailable: " + exception.Message);
                return -1;
            }
#endif
        }
    }
}
