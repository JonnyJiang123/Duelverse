using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using Duelverse.Core;
using NUnit.Framework;

namespace Duelverse.Tests;

public class ContentBundleUnpackerTests
{
    [Test]
    public void InstallsVerifiedBundleAndRejectsTampering()
    {
        string root = Path.Combine(Path.GetTempPath(), "duelverse-content-" + Guid.NewGuid().ToString("N"));
        try
        {
            byte[] pack = System.Text.Encoding.UTF8.GetBytes("{\"schemaVersion\":1}");
            byte[] bundle = CreateBundle(pack);
            var manifest = new ContentBundleManifest
            {
                SchemaVersion = 1,
                BundleVersion = "test-1",
                BundleSha256 = Hash(bundle),
                BundleSize = bundle.LongLength,
                GeneratedUtc = "2026-12-12T00:00:00Z",
                Files = new[]
                {
                    new ContentBundleFile { Path = "packs/x/pack.json", Bytes = pack.Length, Sha256 = Hash(pack) }
                }
            };

            ContentBundleUnpacker.Install(bundle, manifest, root);
            Assert.That(File.Exists(Path.Combine(root, "packs/x/pack.json")), Is.True);
            Assert.That(ContentBundleUnpacker.IsInstalled(root, manifest), Is.True);

            var corrupt = (byte[])bundle.Clone();
            corrupt[corrupt.Length / 2] ^= 0xFF;
            Assert.Throws<InvalidDataException>(() => ContentBundleUnpacker.Install(corrupt, manifest, root));
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, true);
        }
    }

    [Test]
    public void RejectsUndeclaredAndTraversalEntries()
    {
        byte[] payload = { 1, 2, 3 };
        byte[] bundle = CreateBundle(payload, "packs/x/../escape.bin");
        var manifest = new ContentBundleManifest
        {
            SchemaVersion = 1,
            BundleVersion = "test",
            BundleSha256 = Hash(bundle),
            BundleSize = bundle.LongLength,
            Files = new[]
            {
                new ContentBundleFile { Path = "packs/x/../escape.bin", Bytes = payload.Length, Sha256 = Hash(payload) }
            }
        };
        Assert.Throws<InvalidDataException>(() => ContentBundleUnpacker.Install(bundle, manifest, Path.Combine(Path.GetTempPath(), "duelverse-unsafe")));
    }

    [Test]
    public void QuotaGuardRejectsQuotaAndFreeSpaceOverruns()
    {
        string root = Path.Combine(Path.GetTempPath(), "duelverse-quota-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            File.WriteAllBytes(Path.Combine(root, "pack.bin"), new byte[1024]);
            var guard = new DiskQuotaGuard(quotaBytes: 2048, freeSpaceFloorBytes: 1000);
            Assert.That(guard.Evaluate(new[] { root }, 512, 5000).Allowed, Is.True);
            Assert.That(guard.Evaluate(new[] { root }, 2048, 5000).Allowed, Is.False);
            Assert.That(guard.Evaluate(new[] { root }, 512, 1200).Allowed, Is.False);
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    private static byte[] CreateBundle(byte[] payload, string path = "packs/x/pack.json")
    {
        using var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            var entry = archive.CreateEntry(path);
            using var output = entry.Open();
            output.Write(payload, 0, payload.Length);
        }
        return stream.ToArray();
    }

    private static string Hash(byte[] value)
    {
        using var sha = SHA256.Create();
        return string.Concat(sha.ComputeHash(value).Select(item => item.ToString("x2")));
    }
}
