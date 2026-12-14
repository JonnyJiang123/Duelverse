using System;
using System.Linq;
using UnityEngine;

namespace Duelverse.Presentation
{
    /// <summary>
    /// Single shared font source for every UI/3D label. The bundled SIL OFL
    /// Noto Sans SC asset guarantees CJK glyphs on Windows, Wine and Linux where
    /// PingFang SC / Arial do not carry Chinese characters.
    /// </summary>
    public static class UiFontProvider
    {
        private const string BundledResource = "Fonts/NotoSansSC-Regular";
        private const string SubsetResource = "Fonts/NotoSansSC-Subset";

        private static readonly string[] FallbackNames =
        {
            "PingFang SC", "Microsoft YaHei", "Microsoft YaHei UI", "SimHei",
            "Noto Sans CJK SC", "Source Han Sans SC", "Arial"
        };

        private static readonly string[] AndroidPreferredNames =
        {
            "Noto Sans CJK SC", "Noto Sans SC", "MiSans", "HarmonyOS Sans",
            "HarmonyOS Sans SC", "Source Han Sans SC"
        };

        private static Font cached;
        private static bool resolved;
        private static bool ownsInstance;

        public static Font Default
        {
            get
            {
                if (resolved) return cached;
                resolved = true;
                if (Application.isMobilePlatform)
                {
                    cached = TrySystemCjkFont();
                    ownsInstance = cached != null;
                }
                if (cached == null)
                    cached = Resources.Load<Font>(Application.isMobilePlatform ? SubsetResource : BundledResource);
                if (cached == null)
                    cached = Resources.Load<Font>(BundledResource);
                if (cached == null)
                {
                    cached = TrySystemCjkFont() ?? Font.CreateDynamicFontFromOSFont(FallbackNames, 24);
                    ownsInstance = cached != null;
                }
                return cached;
            }
        }

        private static Font TrySystemCjkFont()
        {
            string[] installed;
            try { installed = Font.GetOSInstalledFontNames(); }
            catch (Exception) { return null; }
            if (installed == null || installed.Length == 0) return null;
            foreach (string preferred in AndroidPreferredNames)
            {
                string match = installed.FirstOrDefault(name =>
                    name.Equals(preferred, StringComparison.OrdinalIgnoreCase) ||
                    name.StartsWith(preferred + " ", StringComparison.OrdinalIgnoreCase));
                if (match == null) continue;
                var font = Font.CreateDynamicFontFromOSFont(match, 24);
                if (font != null) return font;
            }
            return null;
        }

        /// <summary>Returns the shared font; the size parameter is kept for call-site compatibility.</summary>
        public static Font Create(int size)
        {
            var shared = Default;
            if (shared != null) return shared;
            var dynamicFont = Font.CreateDynamicFontFromOSFont(FallbackNames, Mathf.Max(8, size));
            return dynamicFont;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetCache()
        {
            Release();
            Application.quitting -= Release;
            Application.quitting += Release;
        }

        private static void Release()
        {
            if (ownsInstance && cached != null) UnityEngine.Object.Destroy(cached);
            cached = null;
            resolved = false;
            ownsInstance = false;
        }
    }
}
