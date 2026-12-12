using System;
using System.IO;
using Process = System.Diagnostics.Process;
using ProcessStartInfo = System.Diagnostics.ProcessStartInfo;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Settings;
using UnityEngine;

public static partial class DuelversePlayerBuilder
{
    private const string StagingMarker = ".duelverse-build-staging";
    private const string TargetVariable = "DUELVERSE_PLAYER_TARGET";
    private const string OutputVariable = "DUELVERSE_PLAYER_OUTPUT";

    [MenuItem("Duelverse/Build macOS Player")]
    public static void BuildMacOS()
    {
        Environment.SetEnvironmentVariable(TargetVariable, "macos-arm64");
        Build();
    }

    [MenuItem("Duelverse/Build Windows Player")]
    public static void BuildWindows()
    {
        Environment.SetEnvironmentVariable(TargetVariable, "windows-x64");
        Build();
    }

    public static void Build()
    {
        string targetName = Environment.GetEnvironmentVariable(TargetVariable);
        if (string.IsNullOrWhiteSpace(targetName)) targetName = "macos-arm64";

        string project = Directory.GetParent(Application.dataPath).FullName;
        string repository = Path.GetFullPath(Path.Combine(Application.dataPath, "../../.."));
        bool dirty = GitDirty(repository);
        if (dirty && Environment.GetEnvironmentVariable("DUELVERSE_ALLOW_DIRTY") != "1")
        {
            throw new InvalidOperationException(
                "Refusing release build from a dirty worktree. Commit or stash all changes, " +
                "or set DUELVERSE_ALLOW_DIRTY=1 for a non-release smoke build.");
        }
        string content = Path.Combine(repository, "content");
        string stage = Path.Combine(Application.streamingAssetsPath, "Duelverse");
        PrepareStage(stage);

        bool windows = IsWindowsTarget(targetName);
        bool macOS = targetName == "macos-arm64";
        if (!windows && !macOS)
        {
            throw new ArgumentException(
                $"Unsupported {TargetVariable} '{targetName}'. Use macos-arm64 or windows-x64.");
        }

        string defaultOutput = windows
            ? Path.Combine(project, "Builds/release-windows-x64/Duelverse.exe")
            : Path.Combine(project, "Builds/release-macos-arm64/Duelverse.app");
        string requestedOutput = Environment.GetEnvironmentVariable(OutputVariable);
        string output = string.IsNullOrWhiteSpace(requestedOutput)
            ? defaultOutput
            : Path.GetFullPath(requestedOutput);
        bool cleanOutput = Environment.GetEnvironmentVariable("DUELVERSE_CLEAN_OUTPUT") == "1";
        if (cleanOutput && (Directory.Exists(output) || File.Exists(output)))
        {
            if (Directory.Exists(output)) Directory.Delete(output, true);
            else File.Delete(output);
        }
        if (Directory.Exists(output) || File.Exists(output))
        {
            throw new IOException("Refusing to overwrite existing build: " + output);
        }

        try
        {
            CopyPlayerContent(content, repository, stage, windows);
            Directory.CreateDirectory(Path.GetDirectoryName(output));
            bool development = Environment.GetEnvironmentVariable("DUELVERSE_PLAYER_DEVELOPMENT") == "1";
            var buildTarget = windows ? BuildTarget.StandaloneWindows64 : BuildTarget.StandaloneOSX;
            // Addressables.BuildPlayerContent builds for the *active* editor
            // target. Without this switch a macOS player can embed Windows
            // bundles (or vice versa) and fail at runtime with Invalid path.
            if (EditorUserBuildSettings.activeBuildTarget != buildTarget &&
                !EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Standalone, buildTarget))
            {
                throw new InvalidOperationException(
                    "Could not switch active build target to " + buildTarget + ".");
            }
            var settings = AddressableAssetSettingsDefaultObject.Settings;
            if (settings != null) AddressableAssetSettings.BuildPlayerContent();
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[]
                {
                    "Assets/Scenes/Lobby.unity",
                    "Assets/Game/Arena/DuelArena.unity"
                },
                locationPathName = output,
                target = buildTarget,
                // Performance profiling gates are compiled behind DEVELOPMENT_BUILD;
                // DUELVERSE_PLAYER_DEVELOPMENT=1 produces the benchmarking player.
                options = development
                    ? BuildOptions.Development | BuildOptions.AllowDebugging
                    : BuildOptions.None
            });
            if (report.summary.result != BuildResult.Succeeded)
            {
                throw new InvalidOperationException(
                    "Player build failed: " + report.summary.result);
            }

            if (windows) FinalizeWindows(output, repository);
            else FinalizeMacOS(output);
            VerifyNotices(output, windows);
            CleanReleaseJunk(Path.GetDirectoryName(output));
            WriteManifest(Path.GetDirectoryName(output), targetName, repository, dirty);

            Debug.Log($"Duelverse {targetName} player built: {output}");
        }
        finally
        {
            DeleteStage(stage);
        }
    }

    private static void CopyPlayerContent(
        string content,
        string repository,
        string stage,
        bool windows)
    {
        string sourcePack = Path.Combine(content, "packs/astral_genesis");
        string targetPack = Path.Combine(stage, "packs/astral_genesis");
        Directory.CreateDirectory(targetPack);
        foreach (string file in new[] { "pack.json", "cards.cdb", "duelverse.db" })
        {
            File.Copy(
                Path.Combine(sourcePack, file),
                Path.Combine(targetPack, file));
        }
        foreach (string directory in new[] { "scripts", "decks", "presentations" })
        {
            CopyTree(
                Path.Combine(sourcePack, directory),
                Path.Combine(targetPack, directory));
        }
        CopyTree(
            Path.Combine(content, "shared/ignis"),
            Path.Combine(stage, "shared/ignis"));

        string runtime = windows ? "win-x64" : "osx-arm64";
        string windbot = Path.Combine(repository, "tools/windbot/publish", runtime);
        if (!Directory.Exists(windbot))
        {
            string script = windows
                ? "tools/build_windbot_windows.sh"
                : "tools/build_windbot_macos.sh";
            throw new DirectoryNotFoundException(
                $"WindBot worker is missing. Run {script} first.");
        }
        CopyTree(windbot, Path.Combine(stage, "tools/windbot"));

        string notices = Path.Combine(stage, "notices");
        Directory.CreateDirectory(notices);
        File.Copy(
            Path.Combine(repository, "LICENSE"),
            Path.Combine(notices, "Duelverse-LICENSE-AGPL-3.0-or-later.txt"));
        File.Copy(
            Path.Combine(repository, "THIRD_PARTY_NOTICES.md"),
            Path.Combine(notices, "THIRD_PARTY_NOTICES.md"));
        CopyTree(
            Path.Combine(repository, "third_party"),
            Path.Combine(notices, "third_party"));
        File.Copy(
            Path.Combine(repository, "engine/windbot-ignite/LICENSE"),
            Path.Combine(notices, "WindBot-Ignite-LICENSE.txt"));
        File.Copy(
            Path.Combine(repository, "engine/windbot-ignite/COPYING"),
            Path.Combine(notices, "WindBot-Ignite-COPYING.txt"));
        File.Copy(
            Path.Combine(repository, "engine/ocgcore/COPYING"),
            Path.Combine(notices, "AGPL-3.0.txt"));
        File.Copy(
            Path.Combine(repository, "engine/ocgcore/LICENSE"),
            Path.Combine(notices, "ocgcore-LICENSE.txt"));
        string fontLicense = Path.Combine(
            Application.dataPath,
            "Game/UI/Resources/Fonts/NotoSansSC-OFL.txt");
        if (!File.Exists(fontLicense) || new FileInfo(fontLicense).Length == 0)
            throw new FileNotFoundException("The bundled Noto Sans SC OFL notice is missing.", fontLicense);
        File.Copy(fontLicense, Path.Combine(notices, "NotoSansSC-OFL.txt"));
    }

    private static void FinalizeMacOS(string output)
    {
        string executable = Path.Combine(
            output,
            "Contents/MacOS/" + PlayerSettings.productName);
        string thin = executable + ".arm64";
        RunTool(
            "/usr/bin/lipo",
            "-thin arm64 " + Quote(executable) + " -output " + Quote(thin));
        File.Delete(executable);
        File.Move(thin, executable);

        string plugins = Path.Combine(output, "Contents/PlugIns");
        Directory.CreateDirectory(plugins);
        File.Copy(
            Path.Combine(
                Application.dataPath,
                "Plugins/macOS/libocgcore.dylib"),
            Path.Combine(plugins, "libocgcore.dylib"));

        RunTool("/usr/bin/codesign", "--force --sign - " + Quote(executable));
        RunTool("/usr/bin/codesign", "--force --sign - --deep " + Quote(output));
        RunTool("/usr/bin/codesign", "--verify --deep --strict " + Quote(output));
    }

    private static void FinalizeWindows(string output, string repository)
    {
        string outputDirectory = Path.GetDirectoryName(output);
        string native = Path.Combine(repository, "tools/native/windows/x64");
        foreach (string file in new[] { "ocgcore.dll", "sqlite3.dll" })
        {
            string source = Path.Combine(native, file);
            if (!File.Exists(source))
            {
                throw new FileNotFoundException(
                    $"Windows native dependency is missing: {source}. " +
                    "Run tools/build_ocgcore_windows.sh first.");
            }
            // Unity may already copy Plugins/Windows natives into the player root;
            // overwrite so the verified tools/native build is the shipped one.
            File.Copy(source, Path.Combine(outputDirectory, file), true);
        }
        string player = Path.Combine(outputDirectory, "UnityPlayer.dll");
        if (!File.Exists(player))
        {
            throw new FileNotFoundException(
                "UnityPlayer.dll was not emitted into the Windows player.");
        }
    }

    private static void CleanReleaseJunk(string directory)
    {
        if (string.IsNullOrEmpty(directory) || !Directory.Exists(directory)) return;
        foreach (string path in Directory.GetDirectories(directory, "*_DoNotShip*", SearchOption.AllDirectories))
            if (Directory.Exists(path)) Directory.Delete(path, true);
        foreach (string pattern in new[] { "*.log", "*.png", "*.progress", "*.peak" })
        foreach (string path in Directory.GetFiles(directory, pattern, SearchOption.TopDirectoryOnly))
            File.Delete(path);
    }

    private static bool IsWindowsTarget(string targetName)
    {
        return targetName == "windows-x64" ||
            targetName == "windows" ||
            targetName == "win64";
    }

    private static void PrepareStage(string stage)
    {
        if (Directory.Exists(stage) || File.Exists(stage))
        {
            string marker = Path.Combine(stage, StagingMarker);
            if (!File.Exists(marker))
            {
                throw new IOException(
                    "Refusing to overwrite existing StreamingAssets/Duelverse.");
            }
            DeleteStage(stage);
        }
        Directory.CreateDirectory(stage);
        File.WriteAllText(
            Path.Combine(stage, StagingMarker),
            "Owned by DuelversePlayerBuilder. Safe to remove after an interrupted build.");
    }

    private static void DeleteStage(string stage)
    {
        if (Directory.Exists(stage)) Directory.Delete(stage, true);
        string meta = stage + ".meta";
        if (File.Exists(meta)) File.Delete(meta);
        AssetDatabase.Refresh();
    }

    private static string Quote(string value)
    {
        return "\"" + value.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
    }

    private static void RunTool(string executable, string arguments)
    {
        var info = new ProcessStartInfo(executable, arguments)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        using (var process = Process.Start(info))
        {
            string stdout = process.StandardOutput.ReadToEnd();
            string stderr = process.StandardError.ReadToEnd();
            process.WaitForExit();
            if (process.ExitCode != 0)
            {
                throw new InvalidOperationException(
                    executable + " failed: " + stdout + stderr);
            }
        }
    }

    private static void CopyTree(string source, string target)
    {
        if (!Directory.Exists(source)) return;
        Directory.CreateDirectory(target);
        foreach (string file in Directory.GetFiles(source))
        {
            string name = Path.GetFileName(file);
            if (name.EndsWith(".meta", StringComparison.OrdinalIgnoreCase) ||
                name == ".DS_Store" ||
                name == StagingMarker)
            {
                continue;
            }
            File.Copy(file, Path.Combine(target, name), true);
        }
        foreach (string directory in Directory.GetDirectories(source))
        {
            CopyTree(directory, Path.Combine(target, Path.GetFileName(directory)));
        }
    }
}
