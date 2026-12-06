using System;
using System.Linq;
using System.Reflection;
using Duelverse.EngineAdapter;
using Duelverse.Presentation;
using Duelverse.Protocol;
using Duelverse.UI;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public static class HumanUiDriver
{
    public static void Respond(IDuelEngineAdapter adapter, DuelPrompt prompt, DuelResponseDto response)
    {
        var bytes = (byte[])typeof(DuelResponseDto).GetProperty("Bytes", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(response);
        var state = adapter.QueryAuthoritativeSnapshot(0);
        var panel = UnityEngine.Object.FindFirstObjectByType<DuelActionPanel>();
        var select = UnityEngine.Object.FindFirstObjectByType<DuelSelectionController>();
        if (prompt is IdleCommandPrompt idle)
        {
            int command = BitConverter.ToInt32(bytes, 0); int op = command & 0xffff, index = command >> 16;
            if (op == 6 || op == 7) { panel.Synchronize(); Click(panel, op == 6 ? "进入战斗阶段" : "结束回合"); return; }
            PromptCard card = op == 0 ? idle.Summon[index] : op == 1 ? idle.SpecialSummon[index] : op == 2 ? idle.Reposition[index] : op == 3 ? idle.MonsterSet[index] : op == 4 ? idle.SpellSet[index] : idle.Effects[index].Card;
            if (card.Location == 2)
            {
                var hand = UnityEngine.Object.FindFirstObjectByType<HandFanController>(); hand.Render(state, idle);
                var view = hand.Cards.Single(c => c.Sequence == card.Sequence);
                view.OnPointerClick(new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left });
                Click(hand, "Action " + op + ":" + index); return;
            }
            panel.Synchronize(); Click(panel, (op == 1 ? "特殊召唤 " : op == 2 ? "切换表示 " : "发动 ") + card.Code); return;
        }
        if (prompt is BattleCommandPrompt battle)
        {
            int command = BitConverter.ToInt32(bytes, 0); int op = command & 0xffff, index = command >> 16;
            if (op != 1) { panel.Synchronize(); Click(panel, op == 2 ? "进入主要阶段 2" : op == 3 ? "结束回合" : "发动 " + battle.Effects[index].Card.Code); return; }
            var arrow = UnityEngine.Object.FindFirstObjectByType<AttackArrowController>();
            var layout = UnityEditor.AssetDatabase.LoadAssetAtPath<BoardLayoutConfig>("Assets/Game/Arena/BoardLayoutConfig.asset");
            var attacker = battle.Attackers[index]; var start = Position(layout, attacker.Card.Controller, attacker.Card.Sequence);
            var enemy = state.Cards.FirstOrDefault(c => c.Controller != 0 && c.Location == 4 && c.Sequence < 7);
            var end = attacker.DirectAttackable ? new Vector3(0, 0, 7) : enemy != null ? Position(layout, enemy.Controller, enemy.Sequence) : throw new InvalidOperationException("No attack target");
            Require(arrow.BeginDragAt(start) && arrow.EndDragAt(end), "Attack arrow rejected legal command");
            for (int i = 0; i < 3 && arrow.AwaitingAttackTarget; i++) arrow.ProcessPending(); return;
        }
        if (prompt is ChainPrompt)
        {
            var chain = UnityEngine.Object.FindFirstObjectByType<ChainResponseOverlay>(); chain.Synchronize();
            if (!chain.HasPrompt) return;
            int index = BitConverter.ToInt32(bytes, 0); if (index < 0) chain.Cancel(); else chain.Choose(index); return;
        }
        if (prompt is PlacePrompt)
        {
            select.Present(prompt, state);
            for (int i = 0; i < bytes.Length; i += 3) select.ChooseZone(bytes[i], bytes[i + 1], bytes[i + 2]); return;
        }
        if (prompt is PositionPrompt)
        {
            select.Present(prompt, state); int position = BitConverter.ToInt32(bytes, 0);
            Click(select, position == 1 ? "表侧攻击" : position == 2 ? "里侧攻击" : position == 4 ? "表侧守备" : "里侧守备"); return;
        }
        if (prompt is CardSelectionPrompt || prompt is TributePrompt)
        {
            select.Present(prompt, state); int count = BitConverter.ToInt32(bytes, 4);
            for (int i = 0; i < count; i++) select.ToggleCard(BitConverter.ToUInt32(bytes, 8 + 4 * i));
            Require(select.CanConfirm, "Card selection cannot be confirmed"); select.ConfirmCards(); return;
        }
        panel.Synchronize();
        if (prompt is YesNoPrompt || prompt is EffectYesNoPrompt) { Click(panel, BitConverter.ToInt32(bytes, 0) != 0 ? "是" : "否"); return; }
        if (prompt is OptionPrompt) { Click(panel, "选项 " + (BitConverter.ToInt32(bytes, 0) + 1)); return; }
        if (prompt is SelectUnselectPrompt unselect)
        {
            int kind = BitConverter.ToInt32(bytes, 0);
            if (kind == -1) { Click(panel, unselect.Finishable ? "完成选择" : "取消"); return; }
            int index = BitConverter.ToInt32(bytes, 4); var option = index < unselect.Selectable.Count ? unselect.Selectable[index] : unselect.Selected[index - unselect.Selectable.Count];
            string prefix = index < unselect.Selectable.Count ? "选择 " : "取消选择 ";
            string code = state.Cards.Any(c => c.Controller == option.Location.Controller && c.Location == option.Location.Location && c.Sequence == option.Location.Sequence && c.CardCode == 0) ? "未知卡" : option.Code.ToString();
            Click(panel, prefix + code); return;
        }
        throw new InvalidOperationException("No user interface driver for " + prompt.GetType().Name);
    }
    static Vector3 Position(BoardLayoutConfig layout, byte player, uint sequence)
        => layout.GetSlot(sequence < 5 ? BoardZone.Monster : BoardZone.ExtraMonster, player, (int)sequence).position;
    static void Click(Component root, string name)
    {
        var button = root.GetComponentsInChildren<Button>().FirstOrDefault(b => b.gameObject.activeInHierarchy && b.name == name);
        Require(button != null, "UI action not found: " + name); button.onClick.Invoke();
    }
    static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
}
