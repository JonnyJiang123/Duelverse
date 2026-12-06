using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Duelverse.EngineAdapter.Native;
using Duelverse.Protocol;
using NUnit.Framework;

namespace Duelverse.Tests;

public class OcgDuelTests
{
    private sealed class TestRepository : ICardRepository
    {
        public int Reads;
        public bool TryGetCardData(uint code, out CardRecord record)
        {
            Reads++;
            record = new CardRecord { Code = code, Type = 0x11, Level = 4, Attribute = 1,
                Race = 1, Attack = code == 90000001 ? 1800 : 1200, Defense = 1000,
                SetCodes = new ushort[] { 0x123 } };
            return code == 90000001 || code == 90000002;
        }
        public bool TryLoadScriptBytes(string name, out byte[] bytes)
        {
            string path = Path.Combine(TestContext.CurrentContext.TestDirectory, "Fixtures", "ignis", Path.GetFileName(name));
            if (File.Exists(path)) { bytes = File.ReadAllBytes(path); return true; }
            bytes = Array.Empty<byte>(); return false;
        }
    }

    [Test]
    public void RejectsZeroSeedAndRepeatedDisposal()
    {
        var handle = new OcgDuelHandle(new TestRepository());
        Assert.Throws<ArgumentException>(() => handle.CreateAndStart(new ulong[4], Array.Empty<uint>(), Array.Empty<uint>()));
        handle.Dispose();
        Assert.DoesNotThrow(handle.Dispose);
        Assert.Throws<ObjectDisposedException>(() => handle.StepProcess());
    }

    [Test]
    public void NormalSummonAndDirectAttack_DamageOpponent()
    {
        var repository = new TestRepository();
        var logs = new List<string>();
        using var handle = new OcgDuelHandle(repository, (type, text) => logs.Add($"{type}: {text}"));
        // A test-only flag allows an attack on the first turn without changing production defaults.
        handle.CreateAndStart(new ulong[] { 1, 2, 3, 4 }, Enumerable.Repeat(90000001u, 40).ToArray(),
            Enumerable.Repeat(90000002u, 40).ToArray(), OcgNative.DUEL_MODE_MR5 | 0x02UL);
        bool draw = false, summoned = false, attack = false, damage = false;
        for (int step = 0; step < 250 && !damage; step++)
        {
            GC.Collect(); GC.WaitForPendingFinalizers();
            var result = handle.StepProcess();
            using var stream = new MemoryStream(result.Messages);
            using var reader = new BinaryReader(stream);
            while (stream.Position < stream.Length)
            {
                uint size = reader.ReadUInt32();
                Assert.That(size, Is.GreaterThan(0));
                Assert.That(size, Is.LessThanOrEqualTo(stream.Length - stream.Position));
                byte type = reader.ReadByte();
                byte[] payload = reader.ReadBytes((int)size - 1);
                TestContext.WriteLine($"message {type}, {payload.Length} bytes");
                if (OcgEventDecoder.IsKnown(type))
                    Assert.That(OcgEventDecoder.Decode(new RawOcgFrame(type, payload)).MessageType, Is.EqualTo(type));
                switch (type)
                {
                    case 1: Assert.Fail("Engine rejected response."); break;
                    case 90: draw = true; break;
                    case 61: summoned = true; break;
                    case 110: attack = true; break;
                    case 91:
                        using (var p = new BinaryReader(new MemoryStream(payload)))
                        { Assert.That(p.ReadByte(), Is.EqualTo(1)); Assert.That(p.ReadUInt32(), Is.EqualTo(1800)); damage = true; }
                        break;
                    case 11: RespondIdleTyped(handle, (IdleCommandPrompt)OcgPromptDecoder.Decode(new RawOcgFrame(type, payload))); break;
                    case 10: RespondBattleTyped(handle, (BattleCommandPrompt)OcgPromptDecoder.Decode(new RawOcgFrame(type, payload))); break;
                    case 18: RespondPlaceTyped(handle, (PlacePrompt)OcgPromptDecoder.Decode(new RawOcgFrame(type, payload))); break;
                    case 19: OcgPromptDecoder.Decode(new RawOcgFrame(type, payload)); handle.SetResponse(ResponseEncoder.Integer(1)); break;
                    case 16: OcgPromptDecoder.Decode(new RawOcgFrame(type, payload)); handle.SetResponse(ResponseEncoder.Cancel()); break;
                }
            }
            if (result.Status == OcgDuelStatus.End && !damage) Assert.Fail("Duel ended before the attack.");
        }
        Assert.Multiple(() => { Assert.That(draw, Is.True); Assert.That(summoned, Is.True); Assert.That(attack, Is.True); Assert.That(damage, Is.True); Assert.That(repository.Reads, Is.GreaterThanOrEqualTo(2)); Assert.That(logs, Is.Empty, string.Join("\n", logs)); });
    }

    private static void RespondIdleTyped(OcgDuelHandle duel, IdleCommandPrompt p)
    {
        ushort operation = p.Summon.Count > 0 ? (ushort)0 : p.ToBattle ? (ushort)6 : p.ToEnd ? (ushort)7 : throw new InvalidDataException("No usable idle command.");
        duel.SetResponse(ResponseEncoder.Command(operation));
    }
    private static void RespondBattleTyped(OcgDuelHandle duel, BattleCommandPrompt p)
    {
        if(p.Attackers.Count==0 || !p.Attackers[0].DirectAttackable)throw new InvalidDataException("No direct attacker available.");
        duel.SetResponse(ResponseEncoder.Command(1));
    }
    private static void RespondPlaceTyped(OcgDuelHandle duel, PlacePrompt p)
    {
        Assert.That(p.Count, Is.EqualTo(1));
        for(byte index=0;index<5;index++)if((p.UnavailableMask & (1u<<index))==0){duel.SetResponse(ResponseEncoder.Place(p.Player,4,index));return;}
        throw new InvalidDataException("No free monster zone.");
    }
}
