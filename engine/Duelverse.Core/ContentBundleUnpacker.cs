#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Text;

namespace Duelverse.Core
{
    [DataContract]
    public sealed class ContentBundleFile
    {
        [DataMember(Name = "path")] public string Path { get; set; } = "";
        [DataMember(Name = "bytes")] public long Bytes { get; set; }
        [DataMember(Name = "sha256")] public string Sha256 { get; set; } = "";
    }

    [DataContract]
    public sealed class ContentBundleManifest
    {
        public const int CurrentSchemaVersion = 1;

        [DataMember(Name = "schemaVersion")] public int SchemaVersion { get; set; }
        [DataMember(Name = "bundleVersion")] public string BundleVersion { get; set; } = "";
        [DataMember(Name = "bundleSha256")] public string BundleSha256 { get; set; } = "";
        [DataMember(Name = "bundleSize")] public long BundleSize { get; set; }
        [DataMember(Name = "generatedUtc")] public string GeneratedUtc { get; set; } = "";
        [DataMember(Name = "files")] public ContentBundleFile[] Files { get; set; } = Array.Empty<ContentBundleFile>();
    }

    public static class ContentBundleUnpacker
    {
        public const string ManifestFileName = "content-manifest.json";

        public static ContentBundleManifest ReadManifest(byte[] json)
        {
            if (json == null || json.Length == 0) throw new InvalidDataException("Content manifest is empty.");
            using var stream = new MemoryStream(json, writable: false);
            var manifest = new DataContractJsonSerializer(typeof(ContentBundleManifest))
                .ReadObject(stream) as ContentBundleManifest
                ?? throw new InvalidDataException("Content manifest is invalid.");
            ValidateManifest(manifest);
            return manifest;
        }

        public static byte[] WriteManifest(ContentBundleManifest manifest)
        {
            ValidateManifest(manifest);
            using var stream = new MemoryStream();
            new DataContractJsonSerializer(typeof(ContentBundleManifest)).WriteObject(stream, manifest);
            return stream.ToArray();
        }

        public static bool IsInstalled(string root, ContentBundleManifest expected)
        {
            if (string.IsNullOrWhiteSpace(root) || expected == null) return false;
            string manifestPath = Path.Combine(root, ManifestFileName);
            if (!File.Exists(manifestPath) || !Directory.Exists(Path.Combine(root, "packs"))) return false;
            try
            {
                var installed = ReadManifest(File.ReadAllBytes(manifestPath));
                return installed.SchemaVersion == expected.SchemaVersion &&
                    string.Equals(installed.BundleSha256, expected.BundleSha256, StringComparison.OrdinalIgnoreCase);
            }
            catch (Exception exception) when (exception is IOException || exception is SerializationException || exception is InvalidDataException)
            {
                return false;
            }
        }

        public static void VerifyBundle(byte[] bundle, ContentBundleManifest manifest)
        {
            if (bundle == null) throw new ArgumentNullException(nameof(bundle));
            ValidateManifest(manifest);
            if (manifest.BundleSize != bundle.LongLength)
                throw new InvalidDataException($"Content bundle size mismatch: expected {manifest.BundleSize}, got {bundle.LongLength}.");
            string actual = Sha256(bundle);
            if (!string.Equals(actual, manifest.BundleSha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Content bundle SHA-256 mismatch.");
        }

        public static void Install(byte[] bundle, ContentBundleManifest manifest, string targetRoot, Action<float>? progress = null)
        {
            if (string.IsNullOrWhiteSpace(targetRoot)) throw new ArgumentException("A target root is required.", nameof(targetRoot));
            VerifyBundle(bundle, manifest);

            string fullTarget = Path.GetFullPath(targetRoot);
            string parent = Path.GetDirectoryName(fullTarget) ?? throw new InvalidDataException("Invalid content root.");
            Directory.CreateDirectory(parent);
            string staging = Path.Combine(parent, ".content-installing-" + Guid.NewGuid().ToString("N"));
            string backup = Path.Combine(parent, ".content-backup-" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(staging);
                var expected = manifest.Files.ToDictionary(file => Normalize(file.Path), StringComparer.Ordinal);
                using (var archiveStream = new MemoryStream(bundle, writable: false))
                using (var archive = new ZipArchive(archiveStream, ZipArchiveMode.Read))
                {
                    int completed = 0;
                    foreach (var entry in archive.Entries.Where(item => !string.IsNullOrEmpty(item.Name)))
                    {
                        string path = Normalize(entry.FullName);
                        if (!expected.TryGetValue(path, out var metadata))
                            throw new InvalidDataException("Bundle contains an undeclared file: " + path);
                        string destination = SafeDestination(staging, path);
                        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                        string hash;
                        long bytes;
                        using (var input = entry.Open())
                        using (var output = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                        {
                            (bytes, hash) = CopyAndHash(input, output);
                        }
                        if (bytes != metadata.Bytes)
                            throw new InvalidDataException($"Size mismatch for {path}.");
                        if (!string.Equals(hash, metadata.Sha256, StringComparison.OrdinalIgnoreCase))
                            throw new InvalidDataException($"SHA-256 mismatch for {path}.");
                        completed++;
                        progress?.Invoke((float)completed / Math.Max(1, manifest.Files.Length));
                    }
                }
                foreach (var file in manifest.Files)
                    if (!File.Exists(SafeDestination(staging, Normalize(file.Path))))
                        throw new InvalidDataException("Bundle is missing declared file: " + file.Path);
                File.WriteAllBytes(Path.Combine(staging, ManifestFileName), WriteManifest(manifest));

                if (Directory.Exists(fullTarget)) Directory.Move(fullTarget, backup);
                try
                {
                    Directory.Move(staging, fullTarget);
                }
                catch
                {
                    if (!Directory.Exists(fullTarget) && Directory.Exists(backup)) Directory.Move(backup, fullTarget);
                    throw;
                }
                if (Directory.Exists(backup)) Directory.Delete(backup, true);
                progress?.Invoke(1f);
            }
            finally
            {
                if (Directory.Exists(staging)) Directory.Delete(staging, true);
                if (Directory.Exists(backup)) Directory.Delete(backup, true);
            }
        }

        private static void ValidateManifest(ContentBundleManifest manifest)
        {
            if (manifest == null) throw new ArgumentNullException(nameof(manifest));
            if (manifest.SchemaVersion != ContentBundleManifest.CurrentSchemaVersion)
                throw new InvalidDataException("Unsupported content manifest schema.");
            if (string.IsNullOrWhiteSpace(manifest.BundleSha256) || manifest.BundleSize <= 0)
                throw new InvalidDataException("Content manifest bundle metadata is incomplete.");
            if (manifest.Files == null || manifest.Files.Length == 0)
                throw new InvalidDataException("Content manifest has no files.");
            var paths = new HashSet<string>(StringComparer.Ordinal);
            foreach (var file in manifest.Files)
            {
                string path = Normalize(file.Path);
                if (path == ManifestFileName) throw new InvalidDataException("Manifest cannot declare itself.");
                if (!paths.Add(path)) throw new InvalidDataException("Duplicate content file: " + path);
                if (file.Bytes < 0 || file.Sha256.Length != 64)
                    throw new InvalidDataException("Invalid content file metadata: " + path);
            }
        }

        private static string Normalize(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) throw new InvalidDataException("Empty content path.");
            string normalized = path.Replace('\\', '/').TrimStart('/');
            if (normalized.Split('/').Any(segment => segment == ".." || segment.Length == 0))
                throw new InvalidDataException("Unsafe content path: " + path);
            return normalized;
        }

        private static string SafeDestination(string root, string relative)
        {
            string prefix = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            string full = Path.GetFullPath(Path.Combine(prefix, relative.Replace('/', Path.DirectorySeparatorChar)));
            if (!full.StartsWith(prefix, StringComparison.Ordinal))
                throw new InvalidDataException("Content path escapes its root: " + relative);
            return full;
        }

        private static (long Bytes, string Hash) CopyAndHash(Stream input, Stream output)
        {
            using var hash = SHA256.Create();
            byte[] buffer = new byte[64 * 1024];
            long total = 0;
            while (true)
            {
                int read = input.Read(buffer, 0, buffer.Length);
                if (read <= 0) break;
                output.Write(buffer, 0, read);
                hash.TransformBlock(buffer, 0, read, null, 0);
                total += read;
            }
            hash.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
            return (total, Hex(hash.Hash));
        }

        private static string Sha256(byte[] bytes)
        {
            using var hash = SHA256.Create();
            return Hex(hash.ComputeHash(bytes));
        }

        private static string Hex(byte[]? bytes)
        {
            var text = new StringBuilder((bytes?.Length ?? 0) * 2);
            foreach (byte value in bytes ?? Array.Empty<byte>()) text.Append(value.ToString("x2"));
            return text.ToString();
        }
    }
}
