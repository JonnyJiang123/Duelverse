using System;
using System.Collections.Generic;
using System.IO;
using Duelverse.Protocol;
using NUnit.Framework;

namespace Duelverse.Tests;
public class OcgFramingTests
{
    [Test]
    public void UnknownFrame_IsLoggedAndSkipped_WithoutLosingFollowingFrame()
    {
        byte[] input = { 3,0,0,0, 4,10,11, 4,0,0,0, 250,99,98,97, 2,0,0,0, 40,42 };
        var warnings = new List<string>();
        var frames = OcgMessageFramer.ParseFrames(input, type => type == 4 || type == 40, warnings.Add);
        Assert.That(frames.Count, Is.EqualTo(2));
        Assert.That(frames[0].MessageType, Is.EqualTo(4));
        Assert.That(frames[0].Payload, Is.EqualTo(new byte[] { 10, 11 }));
        Assert.That(frames[1].MessageType, Is.EqualTo(40));
        Assert.That(frames[1].Payload, Is.EqualTo(new byte[] { 42 }));
        Assert.That(warnings, Has.Count.EqualTo(1));
        Assert.That(warnings[0], Does.Contain("250"));
    }
    [Test]
    public void Location_ReadsTenBytesLittleEndian()
    {
        using var r = new BinaryReader(new MemoryStream(new byte[] { 1, 4, 0x78, 0x56, 0x34, 0x12, 0xef, 0xcd, 0xab, 0x90, 0x55 }));
        var loc = OcgBinaryReader.ReadLocInfo(r);
        Assert.That((loc.Controller, loc.Location, loc.Sequence, loc.Position), Is.EqualTo(((byte)1, (byte)4, 0x12345678u, 0x90abcdefu)));
        Assert.That(r.ReadByte(), Is.EqualTo(0x55));
    }
    [TestCase(new byte[] { 1, 0, 0 })]
    [TestCase(new byte[] { 0, 0, 0, 0 })]
    [TestCase(new byte[] { 3, 0, 0, 0, 4, 5 })]
    public void MalformedFrames_AreRejected(byte[] data) =>
        Assert.Throws<InvalidDataException>(() => OcgMessageFramer.ParseFrames(data, _ => true));
    [Test]
    public void TruncatedLocation_IsRejected()
    {
        using var r = new BinaryReader(new MemoryStream(new byte[9]));
        Assert.Throws<EndOfStreamException>(() => OcgBinaryReader.ReadLocInfo(r));
    }
}
