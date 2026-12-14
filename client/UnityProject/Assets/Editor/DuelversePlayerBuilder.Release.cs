using System;
using System.IO;
using Process = System.Diagnostics.Process;
using ProcessStartInfo = System.Diagnostics.ProcessStartInfo;
using UnityEngine;

public static partial class DuelversePlayerBuilder
{
    private static void WriteManifest(string directory, string target, string repository, bool gitDirty)
    {
        var manifest = CreateManifest(target, repository, gitDirty);
        File.WriteAllText(Path.Combine(directory, "build-manifest.json"), JsonUtility.ToJson(manifest, true));
    }

    private static BuildManifest CreateManifest(
        string target,
        string repository,
        bool gitDirty)
    {
        return new BuildManifest
        {
            schemaVersion = 1,
            target = target,
            gitSha = GitSha(repository),
            gitDirty = gitDirty,
            builtAtUtc = DateTime.UtcNow.ToString("O")
        };
    }

    private static void VerifyNotices(string output, bool windows)
    {
        string root = windows
            ? Path.Combine(Path.GetDirectoryName(output), "Duelverse_Data")
            : Path.Combine(output, "Contents/Resources/Data");
        string notice = Path.Combine(root, "StreamingAssets/Duelverse/notices/NotoSansSC-OFL.txt");
        if (!File.Exists(notice) || new FileInfo(notice).Length == 0)
            throw new FileNotFoundException("The built player is missing NotoSansSC-OFL.txt.", notice);
    }

    private static bool GitDirty(string repository)
    {
        try
        {
            var info = new ProcessStartInfo("/usr/bin/git", "status --porcelain --untracked-files=normal")
            {
                WorkingDirectory = repository,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            using (var process = Process.Start(info))
            {
                string changes = process.StandardOutput.ReadToEnd();
                process.StandardError.ReadToEnd();
                process.WaitForExit();
                return process.ExitCode != 0 || changes.Trim().Length > 0;
            }
        }
        catch (Exception) { return true; }
    }

    private static string GitSha(string repository)
    {
        try
        {
            var info = new ProcessStartInfo("/usr/bin/git", "rev-parse HEAD")
            {
                WorkingDirectory = repository,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            using (var process = Process.Start(info))
            {
                string sha = process.StandardOutput.ReadToEnd().Trim();
                process.StandardError.ReadToEnd();
                process.WaitForExit();
                return process.ExitCode == 0 && sha.Length >= 7 ? sha : "unknown";
            }
        }
        catch (Exception) { return "unknown"; }
    }

    [Serializable]
    private sealed class BuildManifest
    {
        public int schemaVersion;
        public string target;
        public string gitSha;
        public bool gitDirty;
        public string builtAtUtc;
        public string applicationId;
        public string artifact;
        public long artifactBytes;
        public long apkSizeBytes;
        public long aabSizeBytes;
        public string contentBundleSha256;
        public long contentBundleBytes;
        public bool soAlignment16KB;
        public string[] soFiles;
    }
}
