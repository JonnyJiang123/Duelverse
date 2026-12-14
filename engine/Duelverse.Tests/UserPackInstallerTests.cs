using System;
using System.IO;
using System.IO.Compression;
using Duelverse.Core;
using NUnit.Framework;

namespace Duelverse.Tests;

public class UserPackInstallerTests
{
    [Test]
    public void ImportsAZipAndRejectsQuotaOverrun()
    {
        string root = Path.Combine(Path.GetTempPath(), "duelverse-user-pack-" + Guid.NewGuid().ToString("N"));
        string fixture = Path.Combine(TestContext.CurrentContext.TestDirectory, "Fixtures", "byoc_pack");
        string zip = Path.Combine(Path.GetTempPath(), "duelverse-byoc-" + Guid.NewGuid().ToString("N") + ".zip");
        Directory.CreateDirectory(root);
        try
        {
            using (var archive = ZipFile.Open(zip, ZipArchiveMode.Create))
            {
                foreach (string file in Directory.GetFiles(fixture, "*", SearchOption.AllDirectories))
                {
                    string relative = Path.GetRelativePath(fixture, file).Replace('\\', '/');
                    var entry = archive.CreateEntry(relative);
                    using var input = File.OpenRead(file);
                    using var output = entry.Open();
                    input.CopyTo(output);
                }
            }

            string userPacks = Path.Combine(root, "user_packs");
            var imported = UserPackInstaller.ImportZip(
                zip, userPacks, Path.Combine(root, "Replays"), Path.Combine(root, "cache"),
                availableFreeBytes: 4L * 1024 * 1024 * 1024);
            Assert.That(imported.Success, Is.True, imported.Error);
            Assert.That(imported.PackId, Is.EqualTo("byoc_test"));
            Assert.That(Directory.Exists(Path.Combine(userPacks, "byoc_test")), Is.True);

            var rejected = UserPackInstaller.ImportZip(
                zip, Path.Combine(root, "other"), Path.Combine(root, "Replays"), Path.Combine(root, "cache"),
                availableFreeBytes: 4L * 1024 * 1024 * 1024,
                maxUserBytes: 1024);
            Assert.That(rejected.Success, Is.False);
            Assert.That(rejected.Error, Does.Contain("512 MB").Or.Contain("配额"));
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, true);
            if (File.Exists(zip)) File.Delete(zip);
        }
    }
}
