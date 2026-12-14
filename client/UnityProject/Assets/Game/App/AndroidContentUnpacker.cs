using System;
using System.Collections;
using System.IO;
using Duelverse.Core;
using UnityEngine;
using UnityEngine.Networking;

namespace Duelverse.App
{
    /// <summary>
    /// Android StreamingAssets are packed inside the APK. Download the content
    /// bundle with UnityWebRequest, verify it, then atomically unpack it into
    /// persistentDataPath before any SQLite or Lua path is opened.
    /// </summary>
    public static class AndroidContentUnpacker
    {
        public const string FolderName = "builtin_content";
        private const string PackagedFolderName = "Duelverse";
        private const string BundleName = "content-bundle.zip";

        public static bool IsAndroid
        {
            get
            {
#if UNITY_ANDROID && !UNITY_EDITOR
                return true;
#else
                return false;
#endif
            }
        }

        public static string Root => Path.Combine(Application.persistentDataPath, FolderName);

        public static IEnumerator EnsureInstalled(Action<bool, string> completed)
        {
            if (!IsAndroid)
            {
                completed?.Invoke(true, null);
                yield break;
            }
            string streaming = Path.Combine(Application.streamingAssetsPath, PackagedFolderName);
            byte[] manifestBytes = null;
            string manifestError = null;
            yield return Download(Path.Combine(streaming, ContentBundleUnpacker.ManifestFileName),
                bytes => manifestBytes = bytes, error => manifestError = error);
            if (manifestBytes == null)
            {
                completed?.Invoke(false, manifestError ?? "内容清单读取失败。");
                yield break;
            }

            ContentBundleManifest manifest;
            try
            {
                manifest = ContentBundleUnpacker.ReadManifest(manifestBytes);
            }
            catch (Exception exception)
            {
                completed?.Invoke(false, "内容清单损坏：" + exception.Message);
                yield break;
            }
            if (ContentBundleUnpacker.IsInstalled(Root, manifest))
            {
                completed?.Invoke(true, null);
                yield break;
            }

            byte[] bundle = null;
            string bundleError = null;
            yield return Download(Path.Combine(streaming, BundleName),
                bytes => bundle = bytes, error => bundleError = error);
            if (bundle == null)
            {
                completed?.Invoke(false, bundleError ?? "内容包读取失败。");
                yield break;
            }
            try
            {
                ContentBundleUnpacker.Install(bundle, manifest, Root);
                completed?.Invoke(true, null);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                completed?.Invoke(false, "内置内容解压失败：" + exception.Message);
            }
        }

        private static IEnumerator Download(string path, Action<byte[]> success, Action<string> failure)
        {
            using var request = UnityWebRequest.Get(path);
            request.timeout = 20;
            yield return request.SendWebRequest();
            if (request.result != UnityWebRequest.Result.Success)
            {
                failure(request.error + " (" + path + ")");
                yield break;
            }
            success(request.downloadHandler.data);
        }
    }
}
