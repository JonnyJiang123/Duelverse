#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace Duelverse.WindBotCore
{
public sealed record CardSnapshot(
    uint Code,
    byte Controller,
    byte Location,
    uint Sequence,
    uint Position,
    int Attack,
    int Defense);

public sealed record DuelSnapshot(
    uint[] LifePoints,
    uint[] DeckCounts,
    int Turn,
    byte TurnPlayer,
    ushort Phase,
    IReadOnlyList<CardSnapshot> Cards);

public abstract record PromptModel(byte Type);

public sealed record PromptCard(uint Code, byte Controller, byte Location, uint Sequence);
public sealed record PromptEffect(PromptCard Card, ulong Description);
public sealed record PromptAttack(PromptCard Card, bool DirectAttackable);

public sealed record IdlePrompt(
    byte Player,
    IReadOnlyList<PromptCard> Summon,
    IReadOnlyList<PromptCard> SpecialSummon,
    IReadOnlyList<PromptCard> Reposition,
    IReadOnlyList<PromptCard> MonsterSet,
    IReadOnlyList<PromptCard> SpellSet,
    IReadOnlyList<PromptEffect> Effects,
    bool ToBattle,
    bool ToEnd,
    bool Shuffle) : PromptModel(11);

public sealed record BattlePrompt(
    byte Player,
    IReadOnlyList<PromptEffect> Effects,
    IReadOnlyList<PromptAttack> Attackers,
    bool ToMain2,
    bool ToEnd) : PromptModel(10);

public sealed record EffectYesNoPrompt(byte Player, uint Code, byte Controller, byte Location, uint Sequence, ulong Description) : PromptModel(12);
public sealed record YesNoPrompt(byte Player, ulong Description) : PromptModel(13);
public sealed record SelectionOption(uint Code, byte Controller, byte Location, uint Sequence);
public sealed record CardPrompt(
    byte Player,
    bool Cancelable,
    uint Min,
    uint Max,
    IReadOnlyList<SelectionOption> Cards) : PromptModel(15);
public sealed record ChainOption(uint Code, byte Controller, byte Location, uint Sequence, ulong Description);
public sealed record ChainPrompt(
    byte Player,
    bool Forced,
    uint Timing,
    uint OtherTiming,
    IReadOnlyList<ChainOption> Options) : PromptModel(16);
public sealed record PlacePrompt(byte Player, byte Count, uint UnavailableMask) : PromptModel(18);
public sealed record PositionPrompt(byte Player, uint Code, byte Positions) : PromptModel(19);
public sealed record TributeOption(PromptCard Card, byte ReleaseValue);
public sealed record TributePrompt(
    byte Player,
    bool Cancelable,
    uint Min,
    uint Max,
    IReadOnlyList<TributeOption> Cards) : PromptModel(20);
public sealed record OptionPrompt(byte Player, IReadOnlyList<ulong> Options) : PromptModel(14);
public sealed record SelectUnselectPrompt(
    byte Player,
    bool Finishable,
    bool Cancelable,
    uint Min,
    uint Max,
    IReadOnlyList<SelectionOption> Selectable,
    IReadOnlyList<SelectionOption> Selected) : PromptModel(26);
public sealed record SumOption(uint Code, byte Controller, byte Location, uint Sequence, uint Value);
public sealed record SumPrompt(
    byte Player,
    byte Mode,
    uint Target,
    uint Min,
    uint Max,
    IReadOnlyList<SumOption> Required,
    IReadOnlyList<SumOption> Choices) : PromptModel(23);
public sealed record RetryPrompt : PromptModel
{
    public RetryPrompt() : base(1) { }
}

public sealed record DecisionResponse(string Kind, int Value = 0, IReadOnlyList<uint>? Indices = null, IReadOnlyList<(byte Controller, byte Location, byte Sequence)>? Places = null)
{
    public static DecisionResponse Integer(int value) => new("INT", value);
    public static DecisionResponse Select(IReadOnlyList<uint> indices) => new("SELECT", Indices: indices);
    public static DecisionResponse Place(IReadOnlyList<(byte Controller, byte Location, byte Sequence)> places) => new("PLACE", Places: places);

    public string ToWire()
    {
        return Kind switch
        {
            "INT" => $"OK\tINT\t{Value.ToString(CultureInfo.InvariantCulture)}",
            "SELECT" => "OK\tSELECT\t" + string.Join(",", Indices ?? Array.Empty<uint>()),
            "PLACE" => "OK\tPLACE\t" + string.Join(",", (Places ?? Array.Empty<(byte Controller, byte Location, byte Sequence)>())
                .Select(value => $"{value.Controller}:{value.Location}:{value.Sequence}")),
            _ => throw new InvalidOperationException($"Unsupported response kind {Kind}.")
        };
    }
}

public sealed record WireRequest(DuelSnapshot Snapshot, PromptModel Prompt)
{
    public static WireRequest Parse(string payload)
    {
        var lines = payload.Replace("\r", "", StringComparison.Ordinal)
            .Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(line => line.Trim())
            .Where(line => line.Length > 0)
            .ToArray();
        int index = 0;
        var state = Fields(Next(lines, ref index), "STATE", 8);
        var cards = new List<CardSnapshot>();
        while (index < lines.Length && lines[index].StartsWith("CARD\t", StringComparison.Ordinal))
        {
            var fields = Fields(lines[index++], "CARD", 8);
            cards.Add(new CardSnapshot(U(fields[1]), B(fields[2]), B(fields[3]), U(fields[4]), U(fields[5]), I(fields[6]), I(fields[7])));
        }

        var promptFields = Fields(Next(lines, ref index), "PROMPT", 2);
        byte type = B(promptFields[1]);
        PromptModel prompt = type switch
        {
            1 => new RetryPrompt(),
            10 => ParseBattle(lines, ref index),
            11 => ParseIdle(lines, ref index),
            12 => ParseEffectYesNo(lines, ref index),
            13 => ParseYesNo(lines, ref index),
            14 => ParseOptions(lines, ref index),
            15 => ParseCards(lines, ref index),
            16 => ParseChain(lines, ref index),
            18 => ParsePlace(lines, ref index),
            19 => ParsePosition(lines, ref index),
            20 => ParseTribute(lines, ref index),
            23 => ParseSum(lines, ref index),
            26 => ParseSelectUnselect(lines, ref index),
            _ => throw new InvalidDataException($"Unsupported prompt type {type}.")
        };
        Expect(Next(lines, ref index), "END");
        if (index != lines.Length) throw new InvalidDataException("Trailing wire request data.");
        return new WireRequest(new DuelSnapshot(
            new[] { U(state[1]), U(state[2]) },
            new[] { U(state[3]), U(state[4]) },
            I(state[5]), B(state[7]), ushort.Parse(state[6], CultureInfo.InvariantCulture), cards), prompt);
    }

    private static IdlePrompt ParseIdle(string[] lines, ref int index)
    {
        var player = Fields(Next(lines, ref index), "PLAYER", 2);
        var summon = PromptCards(lines, ref index, "SUMMON");
        var special = PromptCards(lines, ref index, "SPECIAL");
        var reposition = PromptCards(lines, ref index, "REPOSITION");
        var monster = PromptCards(lines, ref index, "MONSTER_SET");
        var spell = PromptCards(lines, ref index, "SPELL_SET");
        var effects = Effects(lines, ref index);
        var flags = Fields(Next(lines, ref index), "FLAGS", 4);
        return new IdlePrompt(B(player[1]), summon, special, reposition, monster, spell, effects, Flag(flags[1]), Flag(flags[2]), Flag(flags[3]));
    }

    private static BattlePrompt ParseBattle(string[] lines, ref int index)
    {
        var player = Fields(Next(lines, ref index), "PLAYER", 2);
        var effects = Effects(lines, ref index);
        var header = Fields(Next(lines, ref index), "ATTACKS", 2);
        var attacks = new List<PromptAttack>();
        for (int i = 0; i < I(header[1]); i++)
        {
            var fields = Fields(Next(lines, ref index), "ATTACK", 6);
            attacks.Add(new PromptAttack(new PromptCard(U(fields[1]), B(fields[2]), B(fields[3]), U(fields[4])), Flag(fields[5])));
        }
        var flags = Fields(Next(lines, ref index), "FLAGS", 3);
        return new BattlePrompt(B(player[1]), effects, attacks, Flag(flags[1]), Flag(flags[2]));
    }

    private static EffectYesNoPrompt ParseEffectYesNo(string[] lines, ref int index)
    {
        var fields = Fields(Next(lines, ref index), "EFFECT_YN", 7);
        return new EffectYesNoPrompt(B(fields[1]), U(fields[2]), B(fields[3]), B(fields[4]), U(fields[5]), ulong.Parse(fields[6], CultureInfo.InvariantCulture));
    }

    private static YesNoPrompt ParseYesNo(string[] lines, ref int index)
    {
        var fields = Fields(Next(lines, ref index), "YES_NO", 3);
        return new YesNoPrompt(B(fields[1]), ulong.Parse(fields[2], CultureInfo.InvariantCulture));
    }

    private static OptionPrompt ParseOptions(string[] lines, ref int index)
    {
        var fields = Fields(Next(lines, ref index), "OPTIONS", 3);
        byte player = B(fields[1]);
        var values = new List<ulong>();
        for (int i = 0; i < I(fields[2]); i++)
            values.Add(ulong.Parse(NumberLine(Next(lines, ref index), "VALUE"), CultureInfo.InvariantCulture));
        return new OptionPrompt(player, values);
    }

    private static CardPrompt ParseCards(string[] lines, ref int index)
    {
        var fields = Fields(Next(lines, ref index), "CARDS", 5);
        return new CardPrompt(B(fields[1]), Flag(fields[2]), U(fields[3]), U(fields[4]), SelectionLines(lines, ref index));
    }

    private static ChainPrompt ParseChain(string[] lines, ref int index)
    {
        var fields = Fields(Next(lines, ref index), "CHAIN", 5);
        var options = new List<ChainOption>();
        for (int i = 0; i < I(fields[4]); i++)
        {
            var option = Fields(Next(lines, ref index), "OPTION", 7);
            options.Add(new ChainOption(U(option[1]), B(option[2]), B(option[3]), U(option[4]), ulong.Parse(option[5], CultureInfo.InvariantCulture)));
        }
        return new ChainPrompt(B(fields[1]), Flag(fields[2]), U(fields[3]), 0, options);
    }

    private static PlacePrompt ParsePlace(string[] lines, ref int index)
    {
        var fields = Fields(Next(lines, ref index), "PLACE", 4);
        return new PlacePrompt(B(fields[1]), B(fields[2]), U(fields[3]));
    }

    private static PositionPrompt ParsePosition(string[] lines, ref int index)
    {
        var fields = Fields(Next(lines, ref index), "POSITION", 4);
        return new PositionPrompt(B(fields[1]), U(fields[2]), B(fields[3]));
    }

    private static TributePrompt ParseTribute(string[] lines, ref int index)
    {
        var fields = Fields(Next(lines, ref index), "TRIBUTE", 6);
        var cards = new List<TributeOption>();
        for (int i = 0; i < I(fields[5]); i++)
        {
            var card = Fields(Next(lines, ref index), "TRIBUTE_CARD", 6);
            cards.Add(new TributeOption(new PromptCard(U(card[1]), B(card[2]), B(card[3]), U(card[4])), B(card[5])));
        }
        return new TributePrompt(B(fields[1]), Flag(fields[2]), U(fields[3]), U(fields[4]), cards);
    }

    private static SelectUnselectPrompt ParseSelectUnselect(string[] lines, ref int index)
    {
        var fields = Fields(Next(lines, ref index), "SELECT_UNSELECT", 6);
        var selectable = SelectionLines(lines, ref index);
        var selected = SelectionLines(lines, ref index);
        return new SelectUnselectPrompt(B(fields[1]), Flag(fields[2]), Flag(fields[3]), U(fields[4]), U(fields[5]), selectable, selected);
    }

    private static SumPrompt ParseSum(string[] lines, ref int index)
    {
        var fields = Fields(Next(lines, ref index), "SUM", 8);
        var required = SumLines(lines, ref index, I(fields[6]), "REQUIRED_CARD");
        var choices = SumLines(lines, ref index, I(fields[7]), "CHOICE_CARD");
        return new SumPrompt(B(fields[1]), B(fields[2]), U(fields[3]), U(fields[4]), U(fields[5]), required, choices);
    }

    private static IReadOnlyList<PromptCard> PromptCards(string[] lines, ref int index, string name)
    {
        var fields = Fields(Next(lines, ref index), name, 2);
        var cards = new List<PromptCard>();
        for (int i = 0; i < I(fields[1]); i++)
        {
            var card = Fields(Next(lines, ref index), "PC", 5);
            cards.Add(new PromptCard(U(card[1]), B(card[2]), B(card[3]), U(card[4])));
        }
        return cards;
    }

    private static IReadOnlyList<PromptEffect> Effects(string[] lines, ref int index)
    {
        var fields = Fields(Next(lines, ref index), "EFFECTS", 2);
        var effects = new List<PromptEffect>();
        for (int i = 0; i < I(fields[1]); i++)
        {
            var effect = Fields(Next(lines, ref index), "EFFECT", 6);
            effects.Add(new PromptEffect(new PromptCard(U(effect[1]), B(effect[2]), B(effect[3]), U(effect[4])), ulong.Parse(effect[5], CultureInfo.InvariantCulture)));
        }
        return effects;
    }

    private static IReadOnlyList<SelectionOption> SelectionLines(string[] lines, ref int index)
    {
        var fields = Fields(Next(lines, ref index), "SELECTION", 2);
        var cards = new List<SelectionOption>();
        for (int i = 0; i < I(fields[1]); i++)
        {
            var card = Fields(Next(lines, ref index), "SC", 5);
            cards.Add(new SelectionOption(U(card[1]), B(card[2]), B(card[3]), U(card[4])));
        }
        return cards;
    }

    private static IReadOnlyList<SumOption> SumLines(string[] lines, ref int index, int count, string lineName)
    {
        var cards = new List<SumOption>();
        for (int i = 0; i < count; i++)
        {
            var card = Fields(Next(lines, ref index), lineName, 6);
            cards.Add(new SumOption(U(card[1]), B(card[2]), B(card[3]), U(card[4]), U(card[5])));
        }
        return cards;
    }

    private static string[] Fields(string line, string name, int count)
    {
        var fields = line.Split('\t');
        if (fields.Length != count || fields[0] != name) throw new InvalidDataException($"Expected {name} with {count} fields.");
        return fields;
    }

    private static string NumberLine(string line, string name)
    {
        var fields = line.Split('\t');
        if (fields.Length != 2 || fields[0] != name) throw new InvalidDataException($"Expected {name}.");
        return fields[1];
    }

    private static string Next(string[] lines, ref int index)
    {
        if (index >= lines.Length) throw new EndOfStreamException("Wire request ended early.");
        return lines[index++];
    }

    private static void Expect(string value, string expected)
    {
        if (value != expected) throw new InvalidDataException($"Expected {expected}.");
    }

    private static bool Flag(string value) => value == "1";
    private static byte B(string value) => byte.Parse(value, CultureInfo.InvariantCulture);
    private static uint U(string value) => uint.Parse(value, CultureInfo.InvariantCulture);
    private static int I(string value) => int.Parse(value, CultureInfo.InvariantCulture);
}
}
