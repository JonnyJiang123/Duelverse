using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Settings;
using UnityEngine;
using UnityEngine.Rendering;
using Process = System.Diagnostics.Process;
using ProcessStartInfo = System.Diagnostics.ProcessStartInfo;

public static partial class DuelversePlayerBuilder
{
    private const string AndroidApplicationId = "com.duelverse.game";
    private const string AndroidFormatVariable = "DUELVERSE_ANDROID_FORMAT";
    private const string AndroidExtraDefinesVariable = "DUELVERSE_ANDROID_EXTRA_DEFINES";
    private const string AndroidValidationDefine = "DUELVERSE_ANDROID_VALIDATION";
    private const long Megabyte = 1024L * 1024L;
    private const long MaxApkBytes = 80L * Megabyte;
    private const long MaxAabBytes = 65L * Megabyte;
    private const ulong RequiredPageAlignment = 0x4000;

    [MenuItem("Duelverse/Build Android APK")]
    public static void BuildAndroidApk()
    {
        BuildAndroid(false);
    }

    [MenuItem("Duelverse/Build Android AAB")]
    public static void BuildAndroidAab()
    {
        BuildAndroid(true);
    }

    /// <summary>
    /// Command-line entry point. Set DUELVERSE_ANDROID_FORMAT=aab for an
    /// app bundle; the default is a release APK.
    /// </summary>
    public static void BuildAndroid()
    {
        string format = Environment.GetEnvironmentVariable(AndroidFormatVariable);
        BuildAndroid(string.Equals(format, "aab", StringComparison.OrdinalIgnoreCase));
    }

    private static void BuildAndroid(bool appBundle)
    {
        string project = Directory.GetParent(Application.dataPath).FullName;
        string repository = Path.GetFullPath(Path.Combine(Application.dataPath, "../../.."));
        bool dirty = GitDirty(repository);
        if (dirty && Environment.GetEnvironmentVariable("DUELVERSE_ALLOW_DIRTY") != "1")
        {
            throw new InvalidOperationException(
                "Refusing release build from a dirty worktree. Commit or stash all changes, " +
                "or set DUELVERSE_ALLOW_DIRTY=1 for a non-release smoke build.");
        }

        string extension = appBundle ? ".aab" : ".apk";
        string target = appBundle ? "android-aab" : "android-apk";
        string defaultOutput = Path.Combine(
            project,
            "Builds/release-android/Duelverse" + extension);
        string requestedOutput = Environment.GetEnvironmentVariable(OutputVariable);
        string output = string.IsNullOrWhiteSpace(requestedOutput)
            ? defaultOutput
            : Path.GetFullPath(requestedOutput);
        if (Path.GetExtension(output).Length == 0) output += extension;
        if (!string.Equals(Path.GetExtension(output), extension, StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException(
                $"Android {(appBundle ? "AAB" : "APK")} output must end with {extension}: {output}");
        }
        if (Environment.GetEnvironmentVariable("DUELVERSE_CLEAN_OUTPUT") == "1" &&
            File.Exists(output))
        {
            File.Delete(output);
        }
        if (File.Exists(output))
        {
            throw new IOException("Refusing to overwrite existing build: " + output);
        }

        string content = Path.Combine(Application.streamingAssetsPath, "Duelverse");
        BuildContentBundle(repository, content);
        AndroidBundleInfo bundle = ValidateContentBundle(content);

        if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android &&
            !EditorUserBuildSettings.SwitchActiveBuildTarget(
                BuildTargetGroup.Android,
                BuildTarget.Android))
        {
            throw new InvalidOperationException("Could not switch the active build target to Android.");
        }

        ConfigureAndroidPlayerSettings();
        MonsterAssetPostprocessor.PurgePocEntries();
        var addressables = AddressableAssetSettingsDefaultObject.Settings;
        if (addressables != null) AddressableAssetSettings.BuildPlayerContent();
        Directory.CreateDirectory(Path.GetDirectoryName(output) ?? project);
        EditorUserBuildSettings.buildAppBundle = appBundle;
        EditorUserBuildSettings.androidBuildType = AndroidBuildType.Release;
        EditorUserBuildSettings.exportAsGoogleAndroidProject = false;

        string configuredDefines = PlayerSettings.GetScriptingDefineSymbols(NamedBuildTarget.Android);
        string baselineDefines = string.Join(";", (configuredDefines ?? "")
            .Split(new[] { ';', ',' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(value => value.Trim())
            .Where(value => value.Length > 0 &&
                !string.Equals(value, AndroidValidationDefine, StringComparison.Ordinal))
            .Distinct(StringComparer.Ordinal));
        string extraDefines = Environment.GetEnvironmentVariable(AndroidExtraDefinesVariable);
        bool restoreDefines = !string.Equals(
                configuredDefines, baselineDefines, StringComparison.Ordinal) ||
            !string.IsNullOrWhiteSpace(extraDefines);
        string buildDefines = string.Join(";", (baselineDefines + ";" + extraDefines)
            .Split(new[] { ';', ',' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(value => value.Trim())
            .Where(value => value.Length > 0)
            .Distinct(StringComparer.Ordinal));
        PlayerSettings.SetScriptingDefineSymbols(NamedBuildTarget.Android, buildDefines);
        BuildReport report;
        try
        {
            report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[]
                {
                    "Assets/Scenes/Lobby.unity",
                    "Assets/Game/Arena/DuelArena.unity"
                },
                locationPathName = output,
                target = BuildTarget.Android,
                options = BuildOptions.None
            });
        }
        finally
        {
            if (restoreDefines)
                PlayerSettings.SetScriptingDefineSymbols(NamedBuildTarget.Android, baselineDefines);
        }
        if (report.summary.result != BuildResult.Succeeded)
        {
            throw new InvalidOperationException(
                "Android player build failed: " + report.summary.result);
        }
        if (!File.Exists(output))
        {
            throw new FileNotFoundException("Android build did not emit the expected artifact.", output);
        }

        bool validationBuild = !string.IsNullOrWhiteSpace(extraDefines) &&
            extraDefines.Contains(AndroidValidationDefine, StringComparison.Ordinal);
        AndroidArtifactInfo artifact = VerifyAndroidArtifact(
            output, appBundle, bundle, validationBuild);
        CleanReleaseJunk(Path.GetDirectoryName(output));
        WriteAndroidManifest(
            Path.GetDirectoryName(output),
            target,
            repository,
            dirty,
            Path.GetFileName(output),
            artifact,
            bundle);
        Debug.Log(
            $"Duelverse {target} built: {output} " +
            $"({artifact.Bytes} bytes, native16KB={artifact.Native16Kb})");
    }

    private static void BuildContentBundle(string repository, string content)
    {
        string script = Path.Combine(repository, "tools/build_content_bundle.py");
        if (!File.Exists(script))
        {
            throw new FileNotFoundException("Content bundle builder is missing.", script);
        }
        RunTool(
            "/usr/bin/python3",
            Quote(script) +
            " --repository " + Quote(repository) +
            " --output " + Quote(content));
        AssetDatabase.Refresh();
    }

    private static AndroidBundleInfo ValidateContentBundle(string content)
    {
        string bundlePath = Path.Combine(content, "content-bundle.zip");
        string manifestPath = Path.Combine(content, "content-manifest.json");
        if (!File.Exists(bundlePath) || !File.Exists(manifestPath))
        {
            throw new FileNotFoundException(
                "Android content bundle or manifest is missing.",
                !File.Exists(bundlePath) ? bundlePath : manifestPath);
        }
        var manifest = JsonUtility.FromJson<AndroidContentManifest>(
            File.ReadAllText(manifestPath, Encoding.UTF8));
        if (manifest == null ||
            manifest.schemaVersion != 1 ||
            string.IsNullOrWhiteSpace(manifest.bundleSha256) ||
            manifest.bundleSize != new FileInfo(bundlePath).Length)
        {
            throw new InvalidDataException("Android content manifest is incomplete.");
        }

        using (var archive = ZipFile.OpenRead(bundlePath))
        {
            var names = new HashSet<string>(
                archive.Entries.Select(entry => entry.FullName),
                StringComparer.Ordinal);
            foreach (string required in new[]
                     {
                         "notices/THIRD_PARTY_NOTICES.md",
                         "notices/NotoSansSC-OFL.txt",
                         "packs/astral_genesis/cards.cdb",
                         "packs/astral_genesis/duelverse.db"
                     })
            {
                if (!names.Contains(required))
                {
                    throw new InvalidDataException("Content bundle is missing " + required);
                }
            }
            foreach (string name in names)
            {
                string lower = name.ToLowerInvariant();
                if (lower.Contains("/poc/") ||
                    lower.Contains("tools/windbot") ||
                    lower.EndsWith(".meta") ||
                    lower.EndsWith(".log"))
                {
                    throw new InvalidDataException("Content bundle contains a forbidden file: " + name);
                }
            }
        }
        return new AndroidBundleInfo
        {
            Bytes = manifest.bundleSize,
            Sha256 = manifest.bundleSha256
        };
    }

    private static void ConfigureAndroidPlayerSettings()
    {
        PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, AndroidApplicationId);
        PlayerSettings.companyName = "Duelverse";
        PlayerSettings.productName = "Duelverse";
        PlayerSettings.defaultInterfaceOrientation = UIOrientation.AutoRotation;
        PlayerSettings.allowedAutorotateToPortrait = false;
        PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
        PlayerSettings.allowedAutorotateToLandscapeLeft = true;
        PlayerSettings.allowedAutorotateToLandscapeRight = true;
        PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
        PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel25;
        PlayerSettings.Android.targetSdkVersion = AndroidSdkVersions.AndroidApiLevel35;
        PlayerSettings.Android.forceInternetPermission = true;
        PlayerSettings.Android.bundleVersionCode =
            Math.Max(1, PlayerSettings.Android.bundleVersionCode);
        PlayerSettings.SetScriptingBackend(
            NamedBuildTarget.Android,
            ScriptingImplementation.IL2CPP);
        PlayerSettings.SetIl2CppCompilerConfiguration(
            NamedBuildTarget.Android,
            Il2CppCompilerConfiguration.Release);
        PlayerSettings.SetManagedStrippingLevel(
            NamedBuildTarget.Android,
            ManagedStrippingLevel.High);
        PlayerSettings.stripEngineCode = true;
        PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, false);
        PlayerSettings.SetGraphicsAPIs(
            BuildTarget.Android,
            new[] { GraphicsDeviceType.Vulkan, GraphicsDeviceType.OpenGLES3 });
    }

    private static AndroidArtifactInfo VerifyAndroidArtifact(
        string output,
        bool appBundle,
        AndroidBundleInfo bundle,
        bool validationBuild)
    {
        var info = new FileInfo(output);
        long limit = appBundle ? MaxAabBytes : MaxApkBytes;
        if (info.Length > limit)
        {
            throw new InvalidOperationException(
                $"Android {(appBundle ? "AAB" : "APK")} is {info.Length / Megabyte} MB; " +
                $"the limit is {limit / Megabyte} MB.");
        }

        var nativeLibraries = new List<string>();
        var forbidden = new List<string>();
        using (var archive = ZipFile.OpenRead(output))
        {
            foreach (var entry in archive.Entries)
            {
                string lower = entry.FullName.ToLowerInvariant();
                if (lower.Contains("/lib/") && lower.Contains(".so") &&
                    !lower.Contains("/arm64-v8a/"))
                {
                    forbidden.Add(entry.FullName);
                }
                if (lower.Contains("tools/windbot") ||
                    lower.Contains("monsters/poc") ||
                    lower.Contains("/poc/") ||
                    lower.Contains("nativesmoke") ||
                    lower.Contains("duelverse.windbotworker") ||
                    lower.Contains("duelverse.tests") ||
                    lower.Contains("microsoft.netcore.app") ||
                    lower.EndsWith(".runtimeconfig.json") ||
                    lower.EndsWith(".log") ||
                    lower.EndsWith(".pdb"))
                {
                    forbidden.Add(entry.FullName);
                }
                if (lower.EndsWith("lib/arm64-v8a/libocgcore.so") ||
                    lower.EndsWith("lib/arm64-v8a/libsqlite3.so"))
                {
                    nativeLibraries.Add(entry.FullName);
                }
            }

            foreach (string required in new[]
                     {
                         "lib/arm64-v8a/libocgcore.so",
                         "lib/arm64-v8a/libsqlite3.so"
                     })
            {
                if (!nativeLibraries.Any(path =>
                        path.EndsWith(required, StringComparison.OrdinalIgnoreCase)))
                {
                    throw new InvalidDataException("Android artifact is missing " + required);
                }
            }
            if (forbidden.Count != 0)
            {
                throw new InvalidDataException(
                    "Android artifact contains forbidden entries:\n" +
                    string.Join("\n", forbidden.Distinct().Take(30)));
            }
            var metadataEntry = archive.Entries.FirstOrDefault(entry =>
                entry.FullName.EndsWith(
                    "assets/bin/Data/Managed/Metadata/global-metadata.dat",
                    StringComparison.OrdinalIgnoreCase));
            if (metadataEntry == null)
            {
                throw new InvalidDataException(
                    "Android artifact is missing global-metadata.dat.");
            }
            using (var stream = metadataEntry.Open())
            {
                using var memory = new MemoryStream();
                stream.CopyTo(memory);
                string metadata = Encoding.UTF8.GetString(memory.ToArray());
                string[] validationResidue = validationBuild
                    ? Array.Empty<string>()
                    : new[]
                    {
                        "AndroidDuelValidationRunner",
                        "AndroidValidationReport",
                        "duelverseAndroidValidation",
                        "duelverseAndroidTour",
                        "duelverseAndroidSettingsPersistence"
                    };
                var found = validationResidue.Where(metadata.Contains).ToArray();
                if (found.Length != 0)
                {
                    throw new InvalidDataException(
                        "Android global-metadata contains validation-build residue: " +
                        string.Join(", ", found));
                }
            }

            var extracted = new List<string>();
            string temporary = Path.Combine(
                Path.GetTempPath(),
                "duelverse-android-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(temporary);
            try
            {
                foreach (string entryName in nativeLibraries.Distinct())
                {
                    var entry = archive.GetEntry(entryName)
                        ?? throw new InvalidDataException("Native entry vanished: " + entryName);
                    string destination = Path.Combine(temporary, Path.GetFileName(entryName));
                    entry.ExtractToFile(destination, true);
                    extracted.Add(destination);
                }
                foreach (string library in extracted) VerifyNativeLibrary(library);
            }
            finally
            {
                if (Directory.Exists(temporary)) Directory.Delete(temporary, true);
            }
        }

        return new AndroidArtifactInfo
        {
            Bytes = info.Length,
            Native16Kb = true,
            ContentBundleBytes = bundle.Bytes
        };
    }

    private static void VerifyNativeLibrary(string path)
    {
        string readelf = AndroidReadElf();
        string header = RunToolCapture(readelf, "-h " + Quote(path));
        if (header.IndexOf("AArch64", StringComparison.OrdinalIgnoreCase) < 0 &&
            header.IndexOf("aarch64", StringComparison.OrdinalIgnoreCase) < 0)
        {
            throw new InvalidDataException("Native library is not AArch64: " + path);
        }

        string programHeaders = RunToolCapture(readelf, "-lW " + Quote(path));
        int loadCount = 0;
        foreach (string raw in programHeaders.Split('\n'))
        {
            string line = raw.Trim();
            if (!line.StartsWith("LOAD", StringComparison.Ordinal)) continue;
            string[] fields = line.Split(
                new[] { ' ', '\t' },
                StringSplitOptions.RemoveEmptyEntries);
            string alignText = fields.LastOrDefault();
            if (alignText == null || !alignText.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ||
                !ulong.TryParse(
                    alignText.Substring(2),
                    NumberStyles.HexNumber,
                    CultureInfo.InvariantCulture,
                    out ulong alignment))
            {
                throw new InvalidDataException("Cannot parse LOAD alignment in " + path);
            }
            if (alignment < RequiredPageAlignment)
            {
                throw new InvalidDataException(
                    $"Native library LOAD alignment is 0x{alignment:x}, expected 0x4000: {path}");
            }
            loadCount++;
        }
        if (loadCount == 0)
        {
            throw new InvalidDataException("Native library has no LOAD segments: " + path);
        }
    }

    private static string AndroidReadElf()
    {
        string editorRoot = Directory.GetParent(
            Directory.GetParent(EditorApplication.applicationContentsPath)?.FullName
            ?? throw new DirectoryNotFoundException("Unity editor root is unavailable."))?.FullName
            ?? throw new DirectoryNotFoundException("Unity editor root is unavailable.");
        string ndk = Path.Combine(
            editorRoot,
            "PlaybackEngines/AndroidPlayer/NDK/toolchains/llvm/prebuilt");
        string host = Directory.Exists(Path.Combine(ndk, "darwin-x86_64"))
            ? "darwin-x86_64"
            : Directory.Exists(Path.Combine(ndk, "darwin-arm64"))
                ? "darwin-arm64"
                : throw new DirectoryNotFoundException("Unity Android NDK host tools are missing.");
        string readelf = Path.Combine(ndk, host, "bin/llvm-readelf");
        if (!File.Exists(readelf))
        {
            throw new FileNotFoundException("llvm-readelf is missing.", readelf);
        }
        return readelf;
    }

    private static string RunToolCapture(string executable, string arguments)
    {
        var info = new ProcessStartInfo(executable, arguments)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        using var process = Process.Start(info);
        string stdout = process.StandardOutput.ReadToEnd();
        string stderr = process.StandardError.ReadToEnd();
        process.WaitForExit();
        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException(
                executable + " failed: " + stdout + stderr);
        }
        return stdout;
    }

    private static void WriteAndroidManifest(
        string directory,
        string target,
        string repository,
        bool gitDirty,
        string artifactName,
        AndroidArtifactInfo artifact,
        AndroidBundleInfo bundle)
    {
        var manifest = CreateManifest(target, repository, gitDirty);
        manifest.applicationId = AndroidApplicationId;
        manifest.artifact = artifactName;
        manifest.artifactBytes = artifact.Bytes;
        manifest.apkSizeBytes = target == "android-apk" ? artifact.Bytes : 0;
        manifest.aabSizeBytes = target == "android-aab" ? artifact.Bytes : 0;
        manifest.contentBundleSha256 = bundle.Sha256;
        manifest.contentBundleBytes = bundle.Bytes;
        manifest.soAlignment16KB = artifact.Native16Kb;
        manifest.soFiles = new[]
        {
            "lib/arm64-v8a/libocgcore.so",
            "lib/arm64-v8a/libsqlite3.so"
        };
        string json = JsonUtility.ToJson(manifest, true);
        File.WriteAllText(Path.Combine(directory, "build-manifest.json"), json);
        File.WriteAllText(
            Path.Combine(directory, "build-manifest-" + target + ".json"),
            json);
    }

    [Serializable]
    private sealed class AndroidContentManifest
    {
        public int schemaVersion;
        public string bundleVersion;
        public string bundleSha256;
        public long bundleSize;
    }

    private sealed class AndroidBundleInfo
    {
        public long Bytes;
        public string Sha256;
    }

    private sealed class AndroidArtifactInfo
    {
        public long Bytes;
        public bool Native16Kb;
        public long ContentBundleBytes;
    }
}
