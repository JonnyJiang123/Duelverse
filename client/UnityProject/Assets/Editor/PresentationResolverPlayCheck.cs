using System;
using System.IO;
using System.Linq;
using Duelverse.Core;
using Duelverse.Presentation;
using Duelverse.Protocol;
using UnityEditor;
using UnityEngine;

[InitializeOnLoad]
public static class PresentationResolverPlayCheck
{
    private static int issues;
    static PresentationResolverPlayCheck()
    {
        if (!Environment.GetCommandLineArgs().Contains("-presentationResolverCheck")) return;
        EditorApplication.playModeStateChanged += state =>
        {
            if (state != PlayModeStateChange.EnteredPlayMode) return;
            Application.logMessageReceived += (_, __, type) => { if (type == LogType.Error || type == LogType.Exception || type == LogType.Warning) issues++; };
            try { Run(); if (issues != 0) throw new Exception("Console errors or warnings: " + issues); Debug.Log("PRESENTATION_RESOLVER_CHECK_PASSED"); EditorApplication.Exit(0); }
            catch (Exception ex) { Debug.LogError("PRESENTATION_RESOLVER_CHECK_FAILED " + ex); EditorApplication.Exit(1); }
        };
        EditorApplication.delayCall += () => EditorApplication.isPlaying = true;
    }
    private static void Check(bool condition, string description) { if (!condition) throw new Exception(description); }
    private static void Run()
    {
        string repository = Path.GetFullPath(Path.Combine(Application.dataPath, "../../.."));
        string directory = Path.Combine(repository, "content/packs/astral_genesis/presentations");
        var resolver = PresentationResolver.LoadDirectory(directory);
        var source = new LocInfoDto(0, 4, 1, 1); var target = new LocInfoDto(1, 4, 2, 1);
        var snapshot = new AuthoritativeDuelState(new uint[] { 8000, 8000 }, new uint[] { 20, 20 },
            new[] { new DuelCardState(90000001, 0, 0, 4, 1, 1, true) }, 1, 0, 4);
        var aggregator = new SemanticEventAggregator(); aggregator.Reset(snapshot);
        Check(!aggregator.Process(new DuelEvent[] { new CardLocationEvent(60, 90000001, source) }).Any(), "Summon declared before success");
        var summoned = aggregator.Process(new DuelEvent[] { new EmptyEvent(61) }).Single();
        Check(summoned.Kind == PresentationEventKind.Summon && resolver.Resolve(summoned, 16)?.id == "summon_astral_dragon", "Summon success mapping failed");
        var declared = aggregator.Process(new DuelEvent[] { new AttackEvent(source, target) }).Single();
        Check(declared.Kind == PresentationEventKind.AttackDeclared && declared.CardCode == 90000001, "Attack actor lost");
        Check(resolver.Resolve(declared, 16)?.id == "charge_astral_dragon", "Card-specific charge binding failed");
        var chain = new ChainingEvent(90000021, target, 1, 8, 0, 0, 1);
        var negated = aggregator.Process(new DuelEvent[] { chain, new EmptyEvent(112), new MoveEvent(90000001, source, new LocInfoDto(0, 16, 0, 1), 1) });
        Check(negated.Select(x => x.Kind).SequenceEqual(new[] { PresentationEventKind.ChainActivated, PresentationEventKind.AttackNegated, PresentationEventKind.MonsterDestroyed }), "Negation event sequence incorrect");
        Check(!aggregator.Process(new DuelEvent[] { new EmptyEvent(113) }).Any(), "Negated attack was committed");
        aggregator.Reset(snapshot); aggregator.Process(new DuelEvent[] { new AttackEvent(source, target) });
        var committed = aggregator.Process(new DuelEvent[] { new EmptyEvent(113), new DamageEvent(1, 500) });
        Check(committed[0].Kind == PresentationEventKind.AttackCommitImpact && committed[1].Amount == 500, "Attack commit or damage incorrect");
        var template = resolver.Resolve(committed[0], 16);
        Check(template?.id == "attack_astral_burst" && template.tracks.Any(t => t.type == "vfx" && t.socket == "Mouth"), "Custom attack template missing");
        var generic = new PresentationEvent(PresentationEventKind.AttackCommitImpact, 90000002, source, target);
        Check(resolver.Resolve(generic, 32)?.id == "attack_dark", "Dark attribute fallback failed");
        Check(resolver.Resolve(generic, 16)?.id == "attack_light", "Light attribute fallback failed");
        Check(resolver.Resolve(generic, 1) == null, "Unexpected fallback for unknown attribute");
        Check(snapshot.LifePoints[1] == 8000 && snapshot.Cards.Single().Location == 4, "Presentation changed authoritative state");
        string temp = Path.Combine(Path.GetTempPath(), "duelverse-t36-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(temp);
        try
        {
            foreach (var file in Directory.GetFiles(directory, "*.json")) File.Copy(file, Path.Combine(temp, Path.GetFileName(file)));
            File.WriteAllText(Path.Combine(temp, "card_new.json"), "{\"schemaVersion\":1,\"kind\":\"card\",\"cardCode\":12345678,\"bindings\":[{\"eventKind\":\"AttackCommitImpact\",\"templateId\":\"attack_astral_burst\"}]}");
            var extended = PresentationResolver.LoadDirectory(temp);
            Check(extended.Resolve(new PresentationEvent(PresentationEventKind.AttackCommitImpact, 12345678, source), 0)?.id == "attack_astral_burst", "New data-only card binding failed");
            File.WriteAllText(Path.Combine(temp, "card_invalid.json"), "{\"schemaVersion\":1,\"kind\":\"card\",\"cardCode\":87654321,\"bindings\":[{\"eventKind\":\"Summon\",\"templateId\":\"missing\"}]}");
            bool rejected = false; try { PresentationResolver.LoadDirectory(temp); } catch (InvalidDataException) { rejected = true; }
            Check(rejected, "Missing template was accepted");
        }
        finally { Directory.Delete(temp, true); }
    }
}
