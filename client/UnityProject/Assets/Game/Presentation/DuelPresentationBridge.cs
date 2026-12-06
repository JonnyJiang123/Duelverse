using System;
using System.Collections.Generic;
using Duelverse.Core;
using Duelverse.EngineAdapter;
using Duelverse.Protocol;
using UnityEngine;

namespace Duelverse.Presentation
{
    /// <summary>Queues presentation signals outside the engine callback, never reentering the adapter.</summary>
    public sealed class DuelPresentationBridge : MonoBehaviour
    {
        private readonly SemanticEventAggregator aggregator = new SemanticEventAggregator();
        private readonly Queue<PresentationEvent> pending = new Queue<PresentationEvent>();
        private readonly Dictionary<uint, uint> attributes = new Dictionary<uint, uint>();
        private IDuelEngineAdapter adapter;
        private VisualBoardState board;
        private PresentationResolver resolver;
        private PresentationDirector director;
        private AttackPresentationController attack;
        public PresentationSpeedMode SpeedMode => director == null ? PresentationSpeedMode.Normal : director.SpeedMode;
        public void Bind(IDuelEngineAdapter source, VisualBoardState visualBoard, PresentationResolver catalog, IReadOnlyList<SqliteCard> cards, int viewer)
        {
            if (source == null || visualBoard == null || catalog == null || cards == null) throw new ArgumentNullException("Presentation bridge dependencies");
            Unbind(); adapter = source; board = visualBoard; resolver = catalog;
            foreach (var card in cards) attributes[checked((uint)card.Id)] = checked((uint)card.Attribute);
            aggregator.Reset(source.QueryAuthoritativeSnapshot(viewer));
            director = gameObject.AddComponent<PresentationDirector>();
            attack = gameObject.AddComponent<AttackPresentationController>();
            adapter.OnEventsProduced += OnEvents;
        }
        private void OnEvents(IReadOnlyList<DuelEvent> events)
        {
            foreach (var ev in aggregator.Process(events)) pending.Enqueue(ev);
        }
        private void LateUpdate()
        {
            if (adapter == null || director == null) return;
            while (pending.Count > 0)
            {
                var ev = pending.Dequeue(); attributes.TryGetValue(ev.CardCode, out uint attribute);
                var template = resolver.Resolve(ev, attribute);
                if (ev.Kind == PresentationEventKind.AttackDeclared)
                {
                    if (template == null) continue;
                    var actor = board.MonsterAt(ev.Source.Controller, ev.Source.Location, ev.Source.Sequence); if (actor == null) continue;
                    var target = board.MonsterAt(ev.Target.Controller, ev.Target.Location, ev.Target.Sequence);
                    var commit = resolver.Resolve(new PresentationEvent(PresentationEventKind.AttackCommitImpact, ev.CardCode, ev.Source, ev.Target), attribute);
                    var abort = resolver.Resolve(new PresentationEvent(PresentationEventKind.AttackNegated, ev.CardCode, ev.Source, ev.Target), attribute);
                    attack.Begin(director, new PresentationContext(actor, target, Camera.main), template, commit, abort);
                    continue;
                }
                if (ev.Kind == PresentationEventKind.AttackCommitImpact)
                {
                    attack.CommitImpact();
                    continue;
                }
                if (ev.Kind == PresentationEventKind.AttackNegated)
                {
                    attack.Abort(ev.CauseCardCode, template);
                    continue;
                }
                if (template == null || director.IsPlaying || attack.State == AttackPresentationState.ChargeHoldLoop) continue;
                var normalActor = board.MonsterAt(ev.Source.Controller, ev.Source.Location, ev.Source.Sequence); if (normalActor == null) continue;
                var normalTarget = board.MonsterAt(ev.Target.Controller, ev.Target.Location, ev.Target.Sequence);
                director.Play(template, new PresentationContext(normalActor, normalTarget, Camera.main));
            }
            if (!director.IsPlaying && attack.State != AttackPresentationState.ChargeHoldLoop) board.SynchronizeAfterStep();
        }
        public void Unbind()
        {
            if (adapter != null) adapter.OnEventsProduced -= OnEvents;
            adapter = null; pending.Clear(); attributes.Clear();
            if (attack != null) attack.ResetController();
            if (director != null) { director.Stop(); Destroy(director); director = null; }
            if (attack != null) { Destroy(attack); attack = null; }
            board = null; resolver = null;
        }
        public void SetSpeedMode(PresentationSpeedMode mode)
        {
            if (director == null) throw new InvalidOperationException("Presentation director is not active.");
            director.SetSpeedMode(mode);
        }
        public void RequestSkipCurrent()
        {
            if (director == null) return;
            pending.Clear();
            attack?.ResetController();
            director.Stop();
            Time.timeScale = 1;
            board?.SynchronizeAfterStep();
        }
        private void OnDestroy() => Unbind();
    }
}
