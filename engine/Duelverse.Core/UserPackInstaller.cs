#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;

namespace Duelverse.Core
{
    public sealed class UserPackImportResult
    {
        public bool Success { get; }
        public string Error { get; }
        public string PackId { get; }
        public long Bytes { get; }

        private UserPackImportResult(bool success, string error, string packId, long bytes)
        {
            Success = success;
            Error = error;
            PackId = packId;
            Bytes = bytes;
        }

        public static UserPackImportResult Ok(string packId, long bytes) => new UserPackImportResult(true, "", packId, bytes);
        public static UserPackImportResult Fail(string error) => new UserPackImportResult(false, error, "", 0);
    }

    public static class UserPackInstaller
    {
        public static long DirectorySize(string directory)
        {
            if (!Directory.Exists(directory)) return 0;
            long total = 0;
            foreach (string file in Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories))
            {
                try { total = checked(total + new FileInfo(file).Length); }
                catch (FileNotFoundException) { }
            }
            return total;
        }

        public static UserPackImportResult ImportZip(
            string zipPath,
            string userPacksRoot,
            string replayRoot,
            string cacheRoot,
            long availableFreeBytes,
            long maxUserBytes = DiskQuotaGuard.UserDataQuotaBytes)
        {
            if (string.IsNullOrWhiteSpace(zipPath) || !File.Exists(zipPath))
                return UserPackImportResult.Fail("导入文件不存在。");
            string staging = Path.Combine(Path.GetTempPath(), "duelverse-pack-" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(staging);
                long inflated = 0;
                using (var archive = ZipFile.OpenRead(zipPath))
                {
                    foreach (var entry in archive.Entries.Where(item => !string.IsNullOrEmpty(item.Name)))
                    {
                        inflated = checked(inflated + entry.Length);
                        string destination = SafeDestination(staging, entry.FullName);
                        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                        using var input = entry.Open();
                        using var output = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                        input.CopyTo(output);
                    }
                }
                return InstallStaged(staging, inflated, userPacksRoot, replayRoot, cacheRoot, availableFreeBytes, maxUserBytes);
            }
            catch (Exception exception) when (exception is IOException || exception is InvalidDataException || exception is UnauthorizedAccessException || exception is OverflowException)
            {
                return UserPackImportResult.Fail("卡包导入失败：" + exception.Message);
            }
            finally
            {
                if (Directory.Exists(staging)) Directory.Delete(staging, true);
            }
        }

        public static UserPackImportResult ImportDirectory(
            string sourceDirectory,
            string userPacksRoot,
            string replayRoot,
            string cacheRoot,
            long availableFreeBytes,
            long maxUserBytes = DiskQuotaGuard.UserDataQuotaBytes)
        {
            if (string.IsNullOrWhiteSpace(sourceDirectory) || !Directory.Exists(sourceDirectory))
                return UserPackImportResult.Fail("导入目录不存在。");
            string staging = Path.Combine(Path.GetTempPath(), "duelverse-pack-" + Guid.NewGuid().ToString("N"));
            try
            {
                CopyTree(sourceDirectory, staging);
                long inflated = DirectorySize(staging);
                return InstallStaged(staging, inflated, userPacksRoot, replayRoot, cacheRoot, availableFreeBytes, maxUserBytes);
            }
            catch (Exception exception) when (exception is IOException || exception is InvalidDataException || exception is UnauthorizedAccessException)
            {
                return UserPackImportResult.Fail("卡包导入失败：" + exception.Message);
            }
            finally
            {
                if (Directory.Exists(staging)) Directory.Delete(staging, true);
            }
        }

        private static UserPackImportResult InstallStaged(
            string staging,
            long inflated,
            string userPacksRoot,
            string replayRoot,
            string cacheRoot,
            long availableFreeBytes,
            long maxUserBytes)
        {
            var candidates = Directory.EnumerateFiles(staging, "pack.json", SearchOption.AllDirectories)
                .Select(Path.GetDirectoryName)
                .Where(path => !string.IsNullOrWhiteSpace(path))
                .Distinct(StringComparer.Ordinal)
                .ToArray();
            if (candidates.Length != 1)
                return UserPackImportResult.Fail("ZIP 内必须且只能包含一个 BYOC 卡包（pack.json）。");
            string packDirectory = candidates[0]!;
            var pack = new CardPackLoader().Load(packDirectory);
            string safeId = SafePackId(pack.Manifest.PackId);
            Directory.CreateDirectory(userPacksRoot);
            string destination = Path.Combine(userPacksRoot, safeId);
            if (Directory.Exists(destination))
                return UserPackImportResult.Fail("同名卡包已存在：" + safeId);

            var guard = new DiskQuotaGuard(maxUserBytes);
            var decision = guard.Evaluate(new[] { userPacksRoot, replayRoot, cacheRoot }, inflated, availableFreeBytes);
            if (!decision.Allowed) return UserPackImportResult.Fail(decision.Reason);

            try
            {
                Directory.Move(packDirectory, destination);
            }
            catch (IOException)
            {
                // Android keeps the app cache on internal storage while user
                // packs live under external files, so rename(2) returns EXDEV.
                // Fall back to a recursive copy and then drop the staging tree.
                if (Directory.Exists(destination))
                    Directory.Delete(destination, true);
                CopyTree(packDirectory, destination);
                Directory.Delete(packDirectory, true);
            }
            return UserPackImportResult.Ok(safeId, inflated);
        }

        private static string SafePackId(string packId)
        {
            string value = packId.Trim();
            if (value.Length == 0 || value == "." || value == ".." ||
                value.IndexOfAny(new[] { '/', '\\', ':', '*', '?', '"', '<', '>', '|' }) >= 0)
                throw new InvalidDataException("Invalid pack id: " + packId);
            return value;
        }

        private static string SafeDestination(string root, string relative)
        {
            string normalized = relative.Replace('\\', '/').TrimStart('/');
            if (normalized.Split('/').Any(segment => segment.Length == 0 || segment == "." || segment == ".."))
                throw new InvalidDataException("Unsafe ZIP entry: " + relative);
            string prefix = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            string full = Path.GetFullPath(Path.Combine(prefix, normalized.Replace('/', Path.DirectorySeparatorChar)));
            if (!full.StartsWith(prefix, StringComparison.Ordinal))
                throw new InvalidDataException("ZIP entry escapes its root: " + relative);
            return full;
        }

        private static void CopyTree(string source, string target)
        {
            Directory.CreateDirectory(target);
            foreach (string file in Directory.GetFiles(source))
                File.Copy(file, Path.Combine(target, Path.GetFileName(file)), true);
            foreach (string directory in Directory.GetDirectories(source))
                CopyTree(directory, Path.Combine(target, Path.GetFileName(directory)));
        }
    }
}
