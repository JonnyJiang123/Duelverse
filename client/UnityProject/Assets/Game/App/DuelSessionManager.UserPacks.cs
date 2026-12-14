using System.Collections;
using System.IO;
using Duelverse.Core;
using UnityEngine;

namespace Duelverse.App
{
    public sealed partial class DuelSessionManager
    {
        public static string UserCacheRoot => Path.Combine(UserDataRoot, "cache");

        public void OpenUserPackImport()
        {
            TryOpenUserPackImport();
        }

        /// <summary>Returns true only when the Android SAF chooser really opened.</summary>
        public bool TryOpenUserPackImport()
        {
            if (AndroidSafImporter.RequestZip(gameObject.name, nameof(OnSafImportUri)))
            {
                flow.ShowBanner("请选择 BYOC 卡包 ZIP…");
                return true;
            }
            flow.ShowBanner("桌面版请将卡包 ZIP 放入 " + UserPacksRoot + " 后重载。");
            return false;
        }

        public void OnSafImportUri(string uri)
        {
            Debug.Log("DUELVERSE_SAF_URI " + (string.IsNullOrWhiteSpace(uri) ? "null" : uri));
            if (string.IsNullOrWhiteSpace(uri))
            {
                flow.ShowBanner("已取消导入。");
                return;
            }
            StartCoroutine(ImportUserPackAsync(uri));
        }

        private IEnumerator ImportUserPackAsync(string uri)
        {
            flow.ShowBanner("正在校验卡包与存储配额…");
            yield return null;
            string cached = AndroidSafImporter.CopyPickedUriToCache(uri);
            Debug.Log("DUELVERSE_SAF_CACHE " + (cached ?? "null"));
            if (string.IsNullOrWhiteSpace(cached))
            {
                flow.ShowError("无法读取选择的卡包文件。", () => { });
                yield break;
            }
            try
            {
                Directory.CreateDirectory(UserPacksRoot);
                Directory.CreateDirectory(UserCacheRoot);
                var result = UserPackInstaller.ImportZip(
                    cached, UserPacksRoot, ReplayDirectory, UserCacheRoot, DeviceStorage.AvailableBytes());
                if (!result.Success)
                {
                    Debug.LogWarning("DUELVERSE_BYOC_REJECTED " + result.Error);
                    flow.ShowError(result.Error, () => { });
                    yield break;
                }
                Debug.Log("DUELVERSE_BYOC_IMPORTED pack=" + result.PackId + " bytes=" + result.Bytes);
                ReloadContentPacks();
                flow.ShowBanner("已导入卡包：" + result.PackId);
            }
            finally
            {
                AndroidSafImporter.DeleteCachedFile(cached);
            }
        }

        public bool ImportUserPackFromPath(string path)
        {
            Directory.CreateDirectory(UserPacksRoot);
            Directory.CreateDirectory(UserCacheRoot);
            var result = UserPackInstaller.ImportZip(
                path, UserPacksRoot, ReplayDirectory, UserCacheRoot, DeviceStorage.AvailableBytes());
            if (!result.Success)
            {
                Debug.LogWarning("BYOC import rejected: " + result.Error);
                return false;
            }
            ReloadContentPacks();
            return true;
        }
    }
}
