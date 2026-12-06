using Duelverse.EngineAdapter.Native;
using NUnit.Framework;

namespace Duelverse.Tests;

public class OcgNativeTests
{
    [Test]
    public void GetVersion_ReturnsElevenZero()
    {
        OcgNative.OCG_GetVersion(out int major, out int minor);
        TestContext.WriteLine($"OCGCore {major}.{minor}");
        Assert.That((major, minor), Is.EqualTo((11, 0)));
    }
}
