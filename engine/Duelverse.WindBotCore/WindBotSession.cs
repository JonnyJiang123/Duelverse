#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Duelverse.Core;
using WindBot.Game;
using WindBot.Game.AI;
using YGOSharp.OCGWrapper;
using YGOSharp.OCGWrapper.Enums;

namespace Duelverse.WindBotCore
{
public sealed class WindBotSession : IDisposable
{
    private readonly SqliteRepository database;
    private readonly Dictionary<uint, SqliteCard> cards;
    private readonly Duel duel = new();
    private readonly GameAI ai;
    private readonly Dictionary<string, ClientCard> promptCards = new(StringComparer.Ordinal);
    private int lastTurn = -1;
    private DuelPhase lastPhase;

    public WindBotSession(string databasePath)
    {
        database = new SqliteRepository(databasePath);
        cards = database.ReadAllCards().ToDictionary(card => checked((uint)card.Id));
        ai = new GameAI(duel, "default", (_, _) => { }, (_, _) => { }, "");
        ai.Executor = new DuelverseExecutor(ai, duel);
    }

    public DecisionResponse Decide(WireRequest request)
    {
        promptCards.Clear();
        ApplySnapshot(request.Snapshot);
        return request.Prompt switch
        {
            IdlePrompt value => DecideIdle(value),
            BattlePrompt value => DecideBattle(value),
            ChainPrompt value => new DecisionResponse("INT", DecideChain(value)),
            EffectYesNoPrompt value => new DecisionResponse("INT", DecideEffect(value)),
            YesNoPrompt value => new DecisionResponse("INT", ai.OnSelectYesNo(checked((long)value.Description)) ? 1 : 0),
            OptionPrompt value => new DecisionResponse("INT", ai.OnSelectOption(value.Options.Select(item => checked((long)item)).ToList())),
            PositionPrompt value => new DecisionResponse("INT", (int)ai.OnSelectPosition(checked((int)value.Code), Positions(value.Positions))),
            PlacePrompt value => DecidePlaces(value),
            CardPrompt value => DecideCards(value),
            TributePrompt value => DecideTribute(value),
            SelectUnselectPrompt value => DecideSelectUnselect(value),
            SumPrompt value => DecideSum(value),
            RetryPrompt => throw new InvalidOperationException("The engine rejected WindBot's previous response."),
            _ => throw new InvalidOperationException($"Unsupported prompt {request.Prompt.Type}.")
        };
    }

    private void ApplySnapshot(DuelSnapshot snapshot)
    {
        if (snapshot.Turn != lastTurn)
        {
            lastTurn = snapshot.Turn;
            ai.OnNewTurn();
        }
        var phase = (DuelPhase)snapshot.Phase;
        if (phase != lastPhase)
        {
            lastPhase = phase;
            ai.OnNewPhase();
        }
        duel.Turn = snapshot.Turn;
        duel.Player = Local(snapshot.TurnPlayer);
        duel.Phase = phase;
        duel.IsFirst = true;
        duel.IsNewRule = true;
        duel.IsNewRule2020 = true;
        duel.Fields[0].Init(checked((int)snapshot.DeckCounts[1]), 0);
        duel.Fields[1].Init(checked((int)snapshot.DeckCounts[0]), 0);
        duel.Fields[0].LifePoints = checked((int)snapshot.LifePoints[1]);
        duel.Fields[1].LifePoints = checked((int)snapshot.LifePoints[0]);

        foreach (var item in snapshot.Cards.OrderBy(card => card.Controller).ThenBy(card => card.Location).ThenBy(card => card.Sequence))
        {
            if (item.Location == 1) continue;
            var card = CreateCard(item, Local(item.Controller));
            duel.AddCard((CardLocation)item.Location, card, Local(item.Controller), checked((int)item.Sequence), checked((int)item.Position), checked((int)item.Code));
            Remember(card, item.Code, Local(item.Controller), item.Location, item.Sequence);
        }
    }

    private ClientCard CreateCard(CardSnapshot item, int controller)
    {
        var card = new ClientCard(checked((int)item.Code), (CardLocation)item.Location, checked((int)item.Sequence), checked((int)item.Position), controller);
        Patch(card, nameof(ClientCard.Owner), controller);
        Patch(card, nameof(ClientCard.Attack), item.Attack);
        Patch(card, nameof(ClientCard.Defense), item.Defense);
        Patch(card, nameof(ClientCard.BaseAttack), item.Attack);
        Patch(card, nameof(ClientCard.BaseDefense), item.Defense);
        if (cards.TryGetValue(item.Code, out var data))
        {
            Patch(card, nameof(ClientCard.Name), data.Name);
            Patch(card, nameof(ClientCard.Type), checked((int)data.Type));
            Patch(card, nameof(ClientCard.Level), checked((int)data.Level));
            Patch(card, nameof(ClientCard.Attribute), checked((int)data.Attribute));
            Patch(card, nameof(ClientCard.Race), unchecked((int)data.Race));
            Patch(card, nameof(ClientCard.LScale), 0);
            Patch(card, nameof(ClientCard.RScale), 0);
        }
        return card;
    }

    private DecisionResponse DecideIdle(IdlePrompt prompt)
    {
        var main = new MainPhase { CanBattlePhase = prompt.ToBattle, CanEndPhase = prompt.ToEnd };
        AddCards(main.SummonableCards, prompt.Summon, 0);
        AddCards(main.SpecialSummonableCards, prompt.SpecialSummon, 1);
        AddCards(main.ReposableCards, prompt.Reposition, 2);
        AddCards(main.MonsterSetableCards, prompt.MonsterSet, 3);
        AddCards(main.SpellSetableCards, prompt.SpellSet, 4);
        for (int i = 0; i < prompt.Effects.Count; i++)
        {
            var card = Resolve(prompt.Effects[i].Card);
            card.ActionActivateIndex[checked((long)prompt.Effects[i].Description)] = i;
            main.ActivableCards.Add(card);
            main.ActivableDescs.Add(checked((long)prompt.Effects[i].Description));
        }
        var action = ai.OnSelectIdleCmd(main);
        return new DecisionResponse("INT", action.ToValue());
    }

    private DecisionResponse DecideBattle(BattlePrompt prompt)
    {
        var battle = new BattlePhase { CanMainPhaseTwo = prompt.ToMain2, CanEndPhase = prompt.ToEnd };
        for (int i = 0; i < prompt.Attackers.Count; i++)
        {
            var card = Resolve(prompt.Attackers[i].Card);
            card.ActionIndex[1] = i;
            card.CanDirectAttack = prompt.Attackers[i].DirectAttackable;
            battle.AttackableCards.Add(card);
        }
        for (int i = 0; i < prompt.Effects.Count; i++)
        {
            var card = Resolve(prompt.Effects[i].Card);
            card.ActionActivateIndex[checked((long)prompt.Effects[i].Description)] = i;
            battle.ActivableCards.Add(card);
            battle.ActivableDescs.Add(checked((long)prompt.Effects[i].Description));
        }
        var action = ai.OnSelectBattleCmd(battle);
        return new DecisionResponse("INT", action.ToValue());
    }

    private int DecideChain(ChainPrompt prompt)
    {
        var available = prompt.Options.Select(option => Resolve(option)).ToList();
        var descriptions = prompt.Options.Select(option => checked((long)option.Description)).ToList();
        return ai.OnSelectChain(available, descriptions, prompt.Forced);
    }

    private int DecideEffect(EffectYesNoPrompt prompt)
    {
        var value = new PromptCard(prompt.Code, prompt.Controller, prompt.Location, prompt.Sequence);
        return ai.OnSelectEffectYn(Resolve(value), checked((long)prompt.Description)) ? 1 : 0;
    }

    private DecisionResponse DecidePlaces(PlacePrompt prompt)
    {
        int preferred = ai.OnSelectPlace(0, 0, CardLocation.MonsterZone, unchecked((int)prompt.UnavailableMask));
        var places = new List<(byte Controller, byte Location, byte Sequence)>();
        if (preferred != 0 && (prompt.UnavailableMask & preferred) == 0)
            AddPlaceFromMask(prompt, preferred, places);
        for (int side = 0; side < 2 && places.Count < prompt.Count; side++)
        for (int zone = 0; zone < 2 && places.Count < prompt.Count; zone++)
        for (int sequence = 0; sequence < (zone == 0 ? 7 : 8) && places.Count < prompt.Count; sequence++)
        {
            int bit = side * 16 + zone * 8 + sequence;
            if ((prompt.UnavailableMask & (1u << bit)) == 0)
                places.Add(((byte)(prompt.Player ^ side), (byte)(zone == 0 ? 4 : 8), (byte)sequence));
        }
        if (places.Count != prompt.Count) throw new InvalidOperationException("Not enough available places.");
        return DecisionResponse.Place(places);
    }

    private DecisionResponse DecideCards(CardPrompt prompt)
    {
        var available = prompt.Cards.Select(option => Resolve(option)).ToList();
        var selected = ai.OnSelectCard(available, checked((int)prompt.Min), checked((int)prompt.Max), 0, prompt.Cancelable);
        return DecisionResponse.Select(selected.Select(card => checked((uint)available.IndexOf(card))).ToArray());
    }

    private DecisionResponse DecideTribute(TributePrompt prompt)
    {
        var available = prompt.Cards.Select(option =>
        {
            var card = Resolve(option.Card);
            card.OpParam1 = option.ReleaseValue;
            return card;
        }).ToList();
        var selected = ai.OnSelectTribute(available, checked((int)prompt.Min), checked((int)prompt.Max), 500, prompt.Cancelable);
        return DecisionResponse.Select(selected.Select(card => checked((uint)available.IndexOf(card))).ToArray());
    }

    private DecisionResponse DecideSelectUnselect(SelectUnselectPrompt prompt)
    {
        if (prompt.Finishable && prompt.Selected.Count >= prompt.Min) return DecisionResponse.Integer(-1);
        var available = prompt.Selectable.Select(option => Resolve(option)).ToList();
        var selected = ai.OnSelectCard(available, Math.Max(1, checked((int)prompt.Min)), Math.Max(1, checked((int)prompt.Max)), 0, prompt.Cancelable);
        int index = selected.Count == 0 ? 0 : available.IndexOf(selected[0]);
        if (index < 0) index = 0;
        return DecisionResponse.Integer(index);
    }

    private DecisionResponse DecideSum(SumPrompt prompt)
    {
        var options = prompt.Required.Concat(prompt.Choices).ToList();
        var available = options.Select(option =>
        {
            var card = Resolve(option);
            card.OpParam1 = checked((int)option.Value);
            return card;
        }).ToList();
        var selected = ai.OnSelectSum(available, checked((int)prompt.Target), checked((int)prompt.Min), checked((int)prompt.Max), 500, prompt.Mode != 0);
        return DecisionResponse.Select(selected.Select(card => checked((uint)available.IndexOf(card))).ToArray());
    }

    private void AddCards(IList<ClientCard> target, IReadOnlyList<PromptCard> values, int action)
    {
        for (int i = 0; i < values.Count; i++)
        {
            var card = Resolve(values[i]);
            card.ActionIndex[action] = i;
            target.Add(card);
        }
    }

    private ClientCard Resolve(SelectionOption value) => Resolve(new PromptCard(value.Code, value.Controller, value.Location, value.Sequence));
    private ClientCard Resolve(SumOption value) => Resolve(new PromptCard(value.Code, value.Controller, value.Location, value.Sequence));
    private ClientCard Resolve(ChainOption value) => Resolve(new PromptCard(value.Code, value.Controller, value.Location, value.Sequence));

    private ClientCard Resolve(PromptCard value)
    {
        byte controller = Local(value.Controller);
        string key = Key(value.Code, controller, value.Location, value.Sequence);
        if (promptCards.TryGetValue(key, out var existing)) return existing;
        var snapshot = new CardSnapshot(value.Code, controller, value.Location, value.Sequence, 1, 0, 0);
        var card = CreateCard(snapshot, controller);
        promptCards[key] = card;
        return card;
    }

    private void Remember(ClientCard card, uint code, int controller, uint location, uint sequence)
        => promptCards[Key(code, controller, location, sequence)] = card;

    private static string Key(uint code, int controller, uint location, uint sequence)
        => $"{code}:{controller}:{location}:{sequence}";

    private static byte Local(byte networkPlayer) => (byte)(networkPlayer ^ 1);
    private static int Local(int networkPlayer) => networkPlayer ^ 1;

    private static void AddPlaceFromMask(PlacePrompt prompt, int preferred, ICollection<(byte Controller, byte Location, byte Sequence)> places)
    {
        for (int side = 0; side < 2; side++)
        for (int zone = 0; zone < 2; zone++)
        for (int sequence = 0; sequence < (zone == 0 ? 7 : 8); sequence++)
        {
            int bit = side * 16 + zone * 8 + sequence;
            if (preferred == (1 << bit))
            {
                places.Add(((byte)(prompt.Player ^ side), (byte)(zone == 0 ? 4 : 8), (byte)sequence));
                return;
            }
        }
    }

    private static IList<CardPosition> Positions(byte mask)
    {
        var values = new List<CardPosition>();
        if ((mask & 1) != 0) values.Add(CardPosition.FaceUpAttack);
        if ((mask & 2) != 0) values.Add(CardPosition.FaceDownAttack);
        if ((mask & 4) != 0) values.Add(CardPosition.FaceUpDefence);
        if ((mask & 8) != 0) values.Add(CardPosition.FaceDownDefence);
        if (values.Count == 0) values.Add(CardPosition.FaceUpAttack);
        return values;
    }

    private static void Patch(object instance, string property, object value)
    {
        var type = instance.GetType();
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        var info = type.GetProperty(property, flags);
        if (info == null)
        {
            string available = string.Join(",", type.GetProperties(flags).Select(item => item.Name));
            throw new MissingMemberException(type.FullName, property + " available=" + available);
        }
        info.SetValue(instance, value);
    }

    public void Dispose() => database.Dispose();
}

internal sealed class DuelverseExecutor : DefaultExecutor
{
    public DuelverseExecutor(GameAI ai, Duel duel) : base(ai, duel)
    {
        AddExecutor(ExecutorType.Activate);
        AddExecutor(ExecutorType.SummonOrSet);
        AddExecutor(ExecutorType.SpSummon);
        AddExecutor(ExecutorType.MonsterSet);
        AddExecutor(ExecutorType.SpellSet);
        AddExecutor(ExecutorType.Activate, 90000021);
        AddExecutor(ExecutorType.Activate, 90000023);
    }
}
}
