#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using Duelverse.Core;
using Duelverse.Protocol;
using WB = Duelverse.WindBotCore;

namespace Duelverse.EngineAdapter
{
    /// <summary>
    /// Drives the pinned WindBot-Ignite policy fully in-process. No child
    /// process, no Base64 wire transport: DuelPrompt / AuthoritativeDuelState
    /// DTOs are converted directly into the WindBot in-memory model.
    /// </summary>
    public sealed class InProcessWindBotAdapter : IDuelBot, IDisposable
    {
        private readonly WB.WindBotSession session;
        private readonly object gate = new();
        private bool disposed;

        public string BotName => "WindBot-Ignite";

        public InProcessWindBotAdapter(string cardDatabase)
        {
            if (string.IsNullOrWhiteSpace(cardDatabase)) throw new ArgumentException("A card database path is required.", nameof(cardDatabase));
            session = new WB.WindBotSession(cardDatabase);
        }

        public DuelResponseDto Decide(DuelPrompt prompt, AuthoritativeDuelState state)
        {
            if (disposed) throw new ObjectDisposedException(nameof(InProcessWindBotAdapter));
            if (prompt == null) throw new ArgumentNullException(nameof(prompt));
            if (state == null) throw new ArgumentNullException(nameof(state));
            var request = WindBotWireRequest.FromSnapshot(state, prompt);
            lock (gate)
            {
                var decision = session.Decide(request);
                return ToResponse(decision);
            }
        }

        private static DuelResponseDto ToResponse(WB.DecisionResponse decision)
        {
            return decision.Kind switch
            {
                "INT" => DuelResponseDto.Integer(decision.Value),
                "SELECT" => DuelResponseDto.SelectCards((decision.Indices ?? Array.Empty<uint>()).ToArray()),
                "PLACE" => DuelResponseDto.Places((decision.Places ?? Array.Empty<(byte Controller, byte Location, byte Sequence)>())
                    .Select(value => new PlaceSelection(value.Controller, value.Location, value.Sequence)).ToArray()),
                _ => throw new InvalidOperationException($"Unknown WindBot response kind {decision.Kind}.")
            };
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            session.Dispose();
        }
    }

    public static class WindBotWireRequest
    {
        public static WB.WireRequest FromSnapshot(AuthoritativeDuelState state, DuelPrompt prompt)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            if (prompt == null) throw new ArgumentNullException(nameof(prompt));
            var snapshot = new WB.DuelSnapshot(
                state.LifePoints.ToArray(),
                state.DeckCounts.ToArray(),
                state.TurnNumber,
                state.TurnPlayer,
                state.Phase,
                state.Cards.Select(card => new WB.CardSnapshot(card.CardCode, card.Controller, checked((byte)card.Location), card.Sequence, card.Position, card.Attack, card.Defense)).ToArray());

            WB.PromptModel model = prompt switch
            {
                IdleCommandPrompt value => new WB.IdlePrompt(
                    value.Player,
                    PromptCards(value.Summon),
                    PromptCards(value.SpecialSummon),
                    PromptCards(value.Reposition),
                    PromptCards(value.MonsterSet),
                    PromptCards(value.SpellSet),
                    value.Effects.Select(effect => new WB.PromptEffect(ToPromptCard(effect.Card), effect.Description)).ToArray(),
                    value.ToBattle,
                    value.ToEnd,
                    value.CanShuffle),
                BattleCommandPrompt value => new WB.BattlePrompt(
                    value.Player,
                    value.Effects.Select(effect => new WB.PromptEffect(ToPromptCard(effect.Card), effect.Description)).ToArray(),
                    value.Attackers.Select(attack => new WB.PromptAttack(ToPromptCard(attack.Card), attack.DirectAttackable)).ToArray(),
                    value.ToMain2,
                    value.ToEnd),
                EffectYesNoPrompt value => new WB.EffectYesNoPrompt(value.Player, value.Code, value.Location.Controller, value.Location.Location, value.Location.Sequence, value.Description),
                YesNoPrompt value => new WB.YesNoPrompt(value.Player, value.Description),
                OptionPrompt value => new WB.OptionPrompt(value.Player, value.Options),
                CardSelectionPrompt value => new WB.CardPrompt(
                    value.Player,
                    value.Cancelable,
                    value.Min,
                    value.Max,
                    value.Cards.Select(card => new WB.SelectionOption(card.Code, card.Location.Controller, card.Location.Location, card.Location.Sequence)).ToArray()),
                ChainPrompt value => new WB.ChainPrompt(
                    value.Player,
                    value.Forced,
                    value.Timing,
                    value.OpponentTiming,
                    value.Options.Select(option => new WB.ChainOption(option.Code, option.Location.Controller, option.Location.Location, option.Location.Sequence, option.Description)).ToArray()),
                PlacePrompt value => new WB.PlacePrompt(value.Player, value.Count, value.UnavailableMask),
                PositionPrompt value => new WB.PositionPrompt(value.Player, value.Code, value.Positions),
                TributePrompt value => new WB.TributePrompt(
                    value.Player,
                    value.Cancelable,
                    value.Min,
                    value.Max,
                    value.Cards.Select(card => new WB.TributeOption(ToPromptCard(card.Card), card.ReleaseValue)).ToArray()),
                SelectUnselectPrompt value => new WB.SelectUnselectPrompt(
                    value.Player,
                    value.Finishable,
                    value.Cancelable,
                    value.Min,
                    value.Max,
                    value.Selectable.Select(card => new WB.SelectionOption(card.Code, card.Location.Controller, card.Location.Location, card.Location.Sequence)).ToArray(),
                    value.Selected.Select(card => new WB.SelectionOption(card.Code, card.Location.Controller, card.Location.Location, card.Location.Sequence)).ToArray()),
                SumSelectionPrompt value => new WB.SumPrompt(
                    value.Player,
                    value.Mode,
                    value.Target,
                    value.Min,
                    value.Max,
                    value.Required.Select(card => new WB.SumOption(card.Code, card.Location.Controller, card.Location.Location, card.Location.Sequence, card.Value)).ToArray(),
                    value.Choices.Select(card => new WB.SumOption(card.Code, card.Location.Controller, card.Location.Location, card.Location.Sequence, card.Value)).ToArray()),
                RetryPrompt => new WB.RetryPrompt(),
                _ => throw new NotSupportedException($"WindBot cannot answer prompt {prompt.MessageType} ({prompt.GetType().Name}).")
            };
            return new WB.WireRequest(snapshot, model);
        }

        private static WB.PromptCard[] PromptCards(IReadOnlyList<PromptCard> cards)
            => cards.Select(ToPromptCard).ToArray();

        private static WB.PromptCard ToPromptCard(PromptCard card)
            => new WB.PromptCard(card.Code, card.Controller, card.Location, card.Sequence);

        private static WB.PromptCard ToPromptCard(EffectOption effect)
            => ToPromptCard(effect.Card);

        private static WB.PromptCard ToPromptCard(AttackOption attack)
            => ToPromptCard(attack.Card);
    }
}
