#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using Duelverse.Core;
using Duelverse.EngineAdapter.Native;
using Duelverse.Protocol;

namespace Duelverse.EngineAdapter
{
    public interface IDuelBot
    {
        string BotName { get; }
        DuelResponseDto Decide(DuelPrompt prompt, AuthoritativeDuelState visibleState);
    }

    // A modest rule-based opponent. Decisions only use the supplied player's filtered view.
    public sealed class HeuristicDuelBot : IDuelBot
    {
        private readonly ICardRepository repository;
        private readonly HashSet<string> attempted = new HashSet<string>();
        private int lastTurn = -1;
        private int? attackingPower;
        public string BotName => "Heuristic";
        public HeuristicDuelBot(ICardRepository repository) { this.repository=repository ?? throw new ArgumentNullException(nameof(repository)); }
        public DuelResponseDto Decide(DuelPrompt prompt, AuthoritativeDuelState state)
        {
            if(prompt==null || state==null) throw new ArgumentNullException(prompt==null?nameof(prompt):nameof(state));
            if(lastTurn!=state.TurnNumber) { lastTurn=state.TurnNumber; attempted.Clear(); }
            if(prompt is IdleCommandPrompt idle) return Idle(idle,state);
            if(prompt is BattleCommandPrompt battle) return Battle(battle,state);
            if(prompt is ChainPrompt chain) return DuelResponseDto.Integer(chain.Options.Count>0 ? 0 : -1);
            if(prompt is EffectYesNoPrompt || prompt is YesNoPrompt) return DuelResponseDto.Integer(1);
            if(prompt is OptionPrompt) return DuelResponseDto.Integer(0);
            if(prompt is PositionPrompt position) return DuelResponseDto.Integer((position.Positions & 1)!=0 ? 1 : (position.Positions & 4)!=0 ? 4 : (position.Positions & 8)!=0 ? 8 : 2);
            if(prompt is PlacePrompt place) return ChoosePlaces(place);
            if(prompt is CardSelectionPrompt cards) return ChooseCards(cards,state);
            if(prompt is TributePrompt tribute) return ChooseTributes(tribute);
            if(prompt is SelectUnselectPrompt select) return select.Finishable ? DuelResponseDto.Integer(-1) : DuelResponseDto.SelectUnselect(0);
            if(prompt is RetryPrompt) throw new InvalidOperationException("The engine rejected the bot's previous response.");
            throw new NotSupportedException($"Bot cannot answer prompt {prompt.MessageType} ({prompt.GetType().Name}).");
        }
        private DuelResponseDto Idle(IdleCommandPrompt p, AuthoritativeDuelState state)
        {
            if(p.Summon.Count>0) return DuelResponseDto.Command(0,BestCard(p.Summon));
            if(p.SpecialSummon.Count>0) return DuelResponseDto.Command(1,BestCard(p.SpecialSummon));
            if(p.SpellSet.Count>0) return DuelResponseDto.Command(4,0);
            for(int i=0;i<p.Effects.Count;i++)
            {
                var e=p.Effects[i]; string key=$"{e.Card.Code}:{e.Card.Location}:{e.Card.Sequence}:{e.Description}";
                if(attempted.Add(key)) return DuelResponseDto.Command(5,(ushort)i);
            }
            if(p.ToBattle && state.Cards.Any(c=>c.Controller==p.Player && c.Location==4 && (c.Position&1)!=0)) return DuelResponseDto.Command(6);
            if(p.ToEnd) return DuelResponseDto.Command(7);
            if(p.ToBattle) return DuelResponseDto.Command(6);
            if(p.MonsterSet.Count>0) return DuelResponseDto.Command(3,0);
            throw new InvalidOperationException("No usable idle command.");
        }
        private ushort BestCard(IReadOnlyList<PromptCard> cards)
        {
            int best=0,score=int.MinValue;
            for(int i=0;i<cards.Count;i++) { int value=repository.TryGetCardData(cards[i].Code,out var card)?card.Attack:0; if(value>score){best=i;score=value;} }
            return checked((ushort)best);
        }
        private DuelResponseDto Battle(BattleCommandPrompt p, AuthoritativeDuelState state)
        {
            var enemies=state.Cards.Where(c=>c.Controller!=p.Player && c.Location==4).ToArray();
            for(int i=0;i<p.Attackers.Count;i++)
            {
                var a=p.Attackers[i]; var own=state.Cards.FirstOrDefault(c=>c.Controller==p.Player && c.Location==4 && c.Sequence==a.Card.Sequence);
                int attack=own?.Attack ?? 0;
                bool favorable=a.DirectAttackable || enemies.Any(e=>e.CardCode!=0 && attack>(((e.Position&0xC)!=0)?e.Defense:e.Attack));
                if(favorable){attackingPower=attack;return DuelResponseDto.Command(1,(ushort)i);}
            }
            attackingPower=null;
            if(p.ToMain2) return DuelResponseDto.Command(2);
            if(p.ToEnd) return DuelResponseDto.Command(3);
            throw new InvalidOperationException("No favorable attack or phase transition.");
        }
        private DuelResponseDto ChooseCards(CardSelectionPrompt p, AuthoritativeDuelState state)
        {
            var indices=Enumerable.Range(0,p.Cards.Count);
            if(attackingPower.HasValue && p.Min==1 && p.Max==1)
            {
                int power=attackingPower.Value;
                indices=indices.OrderByDescending(i=>{var o=p.Cards[i];var c=state.Cards.FirstOrDefault(x=>x.Controller==o.Location.Controller && x.Location==o.Location.Location && x.Sequence==o.Location.Sequence);return c==null || c.CardCode==0 ? int.MinValue : power-(((c.Position&0xC)!=0)?c.Defense:c.Attack);});
                attackingPower=null;
            }
            return DuelResponseDto.SelectCards(indices.Take(checked((int)p.Min)).Select(i=>(uint)i).ToArray());
        }
        private static DuelResponseDto ChooseTributes(TributePrompt p)
        {
            uint value=0;var selected=new List<uint>();
            for(int i=0;i<p.Cards.Count && value<p.Min;i++){selected.Add((uint)i);value+=p.Cards[i].ReleaseValue;}
            return DuelResponseDto.SelectCards(selected.ToArray());
        }
        private static DuelResponseDto ChoosePlaces(PlacePrompt p)
        {
            var choices=new List<PlaceSelection>();
            for(int side=0;side<2;side++) for(int zone=0;zone<2;zone++) for(int seq=0;seq<(zone==0?7:8);seq++)
            {
                int bit=side*16+zone*8+seq;
                if((p.UnavailableMask & (1u<<bit))==0 && choices.Count<p.Count) choices.Add(new PlaceSelection((byte)(p.Player ^ side),(byte)(zone==0?4:8),(byte)seq));
            }
            if(choices.Count!=p.Count) throw new InvalidOperationException("Not enough valid places.");
            return DuelResponseDto.Places(choices.ToArray());
        }
    }
}
