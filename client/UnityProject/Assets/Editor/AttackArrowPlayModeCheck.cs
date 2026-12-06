using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Duelverse.Core;
using Duelverse.EngineAdapter;
using Duelverse.EngineAdapter.Native;
using Duelverse.Presentation;
using Duelverse.Protocol;
using Duelverse.UI;
using UnityEngine;

public static class AttackArrowPlayModeCheck
{
    public static void Run()
    {
        Scenario(false, false); Scenario(true, false); Scenario(true, true); Scenario(false, true); Scenario(false, false, true);
        Debug.Log("Validated native normal/direct attacks, including direct-attack choice while an enemy is present.");
    }
    static void Scenario(bool direct, bool enemyPresent, bool facedown = false)
    {
        var arrow = UnityEngine.Object.FindFirstObjectByType<AttackArrowController>();
        var selections = UnityEngine.Object.FindFirstObjectByType<DuelSelectionController>();
        var layout = UnityEditor.AssetDatabase.LoadAssetAtPath<BoardLayoutConfig>("Assets/Game/Arena/BoardLayoutConfig.asset");
        Require(arrow != null && layout != null, "Attack controller missing");
        string root = Path.GetFullPath(Path.Combine(Application.dataPath, "../../.."));
        var pack = new CardPackLoader().Scan(Path.Combine(root, "content/packs")).Single();
        var repo = new PackCardRepository(pack, Path.Combine(root, "content/shared/ignis"));
        var errors = new List<string>(); DuelPrompt prompt = null; AttackEvent attack = null;
        using (var adapter = new LocalOcgCoreAdapter(repo, _ => { }, (kind, msg) => { if (kind == OcgLogType.Error || kind == OcgLogType.FromScript) errors.Add(msg); }))
        {
            adapter.OnPromptRequested += p => prompt = p;
            adapter.OnEventsProduced += batch => { foreach (var e in batch) if (e is AttackEvent a) attack = a; };
            var main = Enumerable.Repeat(90000007u, 20).ToArray();
            adapter.InitializeDuel(new DuelStartConfig(new ulong[] { 11, 22, 33, 44 }, main, main, flags: OcgNative.DUEL_MODE_MR5 | 2));
            uint attackerCode = enemyPresent ? 90000008u : 90000007u;
            AddCard(adapter, attackerCode, 0, 4, 0, 1);
            if (enemyPresent || !direct) AddCard(adapter, 90000007u, 1, 4, 0, facedown ? 8u : 1u);
            arrow.Bind(adapter, 0); selections.Bind(adapter, 0); adapter.StepUntilAwaitingOrEnd();
            for (int step = 0; step < 100 && attack == null; step++)
            {
                var current = prompt; prompt = null;
                Require(current != null && !(current is RetryPrompt), "Missing prompt or retry before attack");
                if (current is IdleCommandPrompt idle)
                {
                    Require(idle.ToBattle, "Battle phase not available");
                    adapter.SubmitResponse(DuelResponseDto.Command(6)); adapter.StepUntilAwaitingOrEnd();
                }
                else if (current is BattleCommandPrompt battle)
                {
                    Require(battle.Attackers.Any(x => x.Card.Code == attackerCode), "Expected attacker absent");
                    var start = layout.GetSlot(BoardZone.Monster, 0, 0).position;
                    var end = direct ? new Vector3(0, 0, 7) : layout.GetSlot(BoardZone.Monster, 1, 0).position;
                    Require(arrow.BeginDragAt(start), "Could not start attack drag");
                    arrow.UpdateDragAt(end);
                    Require(direct ? arrow.Preview == "直接攻击" : facedown ? arrow.Preview == "战斗数值未知" : arrow.Preview.Contains("ATK 差值"), "Incorrect attack preview: " + arrow.Preview);
                    var curve = arrow.GetComponentsInChildren<LineRenderer>().Single();
                    Require(curve.positionCount == 33 && curve.GetPosition(16).y > curve.GetPosition(0).y, "Bezier arc not rendered");
                    Require(arrow.EndDragAt(end), "Attack drag rejected");
                    for (int pump = 0; pump < 5 && arrow.AwaitingAttackTarget; pump++) arrow.ProcessPending();
                    if (arrow.AwaitingAttackTarget) throw new InvalidOperationException("Attack target was not resolved");
                }
                else if (current is ChainPrompt) { adapter.SubmitResponse(DuelResponseDto.Integer(-1)); adapter.StepUntilAwaitingOrEnd(); }
                else throw new InvalidOperationException("Unexpected prompt while attacking: " + current.GetType().Name);
            }
            var pending = typeof(DuelSelectionController).GetField("pending", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(selections);
            Require(!(pending is CardSelectionPrompt), "Attack left a stale selection prompt");
            selections.Unbind(); arrow.Unbind();
        }
        Require(attack != null && attack.Attacker.Controller == 0, "Attack announcement missing");
        Require(direct ? attack.Target.Location == 0 : attack.Target.Controller == 1 && attack.Target.Location == 4 && attack.Target.Sequence == 0,
            "Wrong attack target (direct=" + direct + ")");
        Require(errors.Count == 0, "Native errors: " + string.Join(", ", errors));
    }
    static void AddCard(LocalOcgCoreAdapter adapter, uint code, byte player, uint location, uint sequence, uint position)
    {
        var handle = typeof(LocalOcgCoreAdapter).GetField("handle", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(adapter);
        var ptr = (IntPtr)typeof(OcgDuelHandle).GetField("duel", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(handle);
        var info = new OcgNewCardInfo { team = player, duelist = 0, code = code, con = player, loc = location, seq = sequence, pos = position };
        OcgNative.OCG_DuelNewCard(ptr, ref info);
    }
    static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
}
