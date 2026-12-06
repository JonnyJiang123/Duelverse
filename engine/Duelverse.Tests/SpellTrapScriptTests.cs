using System.Collections.Generic;
using System.Linq;
using Duelverse.Protocol;
using Duelverse.EngineAdapter.Native;
using NUnit.Framework;

namespace Duelverse.Tests;
public partial class MonsterScriptTests
{
    [TestCase(90000014u)] [TestCase(90000015u)] [TestCase(90000016u)]
    [TestCase(90000017u)] [TestCase(90000018u)] [TestCase(90000019u)]
    [TestCase(90000020u)] [TestCase(90000021u)] [TestCase(90000022u)]
    [TestCase(90000023u)] [TestCase(90000024u)]
    public void SpellTrapScriptLoadsInNativeCore(uint code)
    {
        var errors = new List<string>();
        using var duel = new OcgDuelHandle(new OriginalRepository(), (type, text) =>
        { if (type == OcgLogType.Error || type == OcgLogType.FromScript) errors.Add(text); });
        duel.CreateAndStart(new ulong[] { 1, 2, 3, 4 }, Enumerable.Repeat(code, 10).ToArray(), Enumerable.Repeat(90000007u, 10).ToArray());
        duel.StepProcess();
        Assert.That(errors, Is.Empty, string.Join("\n", errors));
    }

    [Test]
    public void AttackTrapAndCounterTrapResolveInOrder()
    {
        var errors = new List<string>();
        using var duel = Setup(d => {
            AddCard(d, 90000007, 0, 4, 0, 1);
            AddCard(d, 90000021, 1, 8, 0, 8);
            AddCard(d, 90000023, 0, 8, 0, 8);
        }, errors);
        var idle = FirstIdle(duel);
        duel.SetResponse(ResponseEncoder.Command(6));
        bool attack=false, trap=false, counter=false, negated=false, damage=false;
        var chains = new List<uint>();
        for (int i=0; i<200 && !damage; i++) foreach (var f in Frames(duel.StepProcess().Messages))
        {
            if (f.MessageType==1) Assert.Fail("Native core rejected response");
            if (f.MessageType==10) {
                var p=(BattleCommandPrompt)OcgPromptDecoder.Decode(f);
                int n=p.Attackers.ToList().FindIndex(x=>x.Card.Code==90000007);
                Assert.That(n,Is.GreaterThanOrEqualTo(0)); duel.SetResponse(ResponseEncoder.Command(1,(ushort)n)); attack=true;
            }
            if (f.MessageType==16) {
                var p=(ChainPrompt)OcgPromptDecoder.Decode(f);
                int n=p.Options.ToList().FindIndex(x=>x.Code==90000021 || x.Code==90000023);
                if(n>=0) { if(p.Options[n].Code==90000021)trap=true;else counter=true; duel.SetResponse(ResponseEncoder.Integer(n)); }
                else duel.SetResponse(ResponseEncoder.Cancel());
            }
            if(f.MessageType==70) chains.Add(((ChainingEvent)OcgEventDecoder.Decode(f)).Code);
            if(f.MessageType==75) negated=true;
            if(f.MessageType==91) {var e=(DamageEvent)OcgEventDecoder.Decode(f);if(e.Player==1 && e.Amount==1800)damage=true;}
        }
        Assert.That(attack,Is.True); Assert.That(trap,Is.True); Assert.That(counter,Is.True);
        Assert.That(chains,Is.EqualTo(new uint[]{90000021,90000023}));
        Assert.That(negated,Is.True); Assert.That(damage,Is.True);
        Assert.That(errors,Is.Empty,string.Join("\n",errors));
    }
    [Test]
    public void AttackTrapStopsAttackAndDestroysAttacker()
    {
        var errors = new List<string>();
        using var duel = Setup(d => {
            AddCard(d, 90000007, 0, 4, 0, 1);
            AddCard(d, 90000021, 1, 8, 0, 8);
        }, errors);
        FirstIdle(duel); duel.SetResponse(ResponseEncoder.Command(6));
        bool trap=false, destroyed=false, damage=false;
        for(int i=0;i<160 && !destroyed;i++) foreach(var f in Frames(duel.StepProcess().Messages))
        {
            if(f.MessageType==1) Assert.Fail("Native core rejected response");
            if(f.MessageType==10) {var p=(BattleCommandPrompt)OcgPromptDecoder.Decode(f);int n=p.Attackers.ToList().FindIndex(x=>x.Card.Code==90000007);if(n>=0)duel.SetResponse(ResponseEncoder.Command(1,(ushort)n));else duel.SetResponse(ResponseEncoder.Command(2));}
            if(f.MessageType==16) {var p=(ChainPrompt)OcgPromptDecoder.Decode(f);int n=p.Options.ToList().FindIndex(x=>x.Code==90000021);if(n>=0){trap=true;duel.SetResponse(ResponseEncoder.Integer(n));}else duel.SetResponse(ResponseEncoder.Cancel());}
            if(f.MessageType==50) {var e=(MoveEvent)OcgEventDecoder.Decode(f);if(e.Code==90000007 && e.Previous.Location==4 && e.Current.Location==16)destroyed=true;}
            if(f.MessageType==91)damage=true;
        }
        Assert.That(trap,Is.True);Assert.That(destroyed,Is.True);Assert.That(damage,Is.False);
        Assert.That(errors,Is.Empty,string.Join("\n",errors));
    }
}
