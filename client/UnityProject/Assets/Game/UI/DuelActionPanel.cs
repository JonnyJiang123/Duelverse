using System;
using System.Collections.Generic;
using System.Linq;
using Duelverse.Core;
using Duelverse.EngineAdapter;
using Duelverse.Protocol;
using Duelverse.Presentation;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace Duelverse.UI
{
    /// <summary>Commands and remaining non-board prompts supplied by the engine.</summary>
    public sealed class DuelActionPanel : MonoBehaviour
    {
        private sealed class Choice { public string Text; public Action Action; }
        private readonly List<Choice> choices = new List<Choice>();
        private readonly HashSet<uint> sumSelected = new HashSet<uint>();
        private readonly Dictionary<uint, SqliteCard> catalog = new Dictionary<uint, SqliteCard>();
        private IDuelEngineAdapter adapter;
        private int viewer, page;
        private DuelPrompt pending, current;
        private bool dirty;
        private RectTransform canvas, panel;
        private Font font;
        private Text title;
        public int ChoiceCount => choices.Count;
        public void SetCardCatalog(IEnumerable<SqliteCard> cards)
        {
            catalog.Clear();
            if (cards != null) foreach (var card in cards) if (card.Id >= 0 && card.Id <= uint.MaxValue) catalog[(uint)card.Id] = card;
        }

        public void Bind(IDuelEngineAdapter source, int viewerTeam)
        {
            if (source == null) throw new ArgumentNullException(nameof(source));
            if (viewerTeam < 0 || viewerTeam > 1) throw new ArgumentOutOfRangeException(nameof(viewerTeam));
            Unbind(); adapter = source; viewer = viewerTeam; adapter.OnPromptRequested += OnPrompt; adapter.OnEventsProduced += OnEvents; EnsureUi();
        }
        public void Unbind()
        {
            if (adapter != null) { adapter.OnPromptRequested -= OnPrompt; adapter.OnEventsProduced -= OnEvents; }
            adapter = null; pending = current = null; dirty = false; choices.Clear(); sumSelected.Clear(); Close();
        }
        private void OnDestroy() { Unbind(); }
        private void OnPrompt(DuelPrompt prompt) { pending = prompt; dirty = true; }
        private void OnEvents(IReadOnlyList<DuelEvent> events)
        {
            if (events.Any(e => e is WinEvent) || (events.Any(e => e is AttackEvent) && pending is YesNoPrompt yes && yes.Description == 31))
            { pending = null; current = null; dirty = true; }
        }
        private void LateUpdate() { Synchronize(); }
        public void Synchronize()
        {
            if (!dirty || adapter == null) return;
            dirty = false; current = pending; pending = null; sumSelected.Clear(); page = 0; BuildChoices(); Render();
        }
        private void BuildChoices()
        {
            choices.Clear();
            if (current is IdleCommandPrompt idle && idle.Player == viewer)
            {
                AddCards(idle.Reposition, 2, "切换表示"); AddCards(idle.SpecialSummon, 1, "特殊召唤", true);
                for (int i = 0; i < idle.Effects.Count; i++) if (idle.Effects[i].Card.Location != 2)
                { int index = i; var card = idle.Effects[i].Card; Add("发动 " + NameOf(card.Code), () => Submit(DuelResponseDto.Command(5, (ushort)index))); }
                if (idle.ToBattle) Add("进入战斗阶段", () => Submit(DuelResponseDto.Command(6)));
                if (idle.ToEnd) Add("结束回合", () => Submit(DuelResponseDto.Command(7)));
            }
            else if (current is BattleCommandPrompt battle && battle.Player == viewer)
            {
                for (int i = 0; i < battle.Effects.Count; i++)
                { int index = i; var card = battle.Effects[i].Card; Add("发动 " + NameOf(card.Code), () => Submit(DuelResponseDto.Command(0, (ushort)index))); }
                if (battle.ToMain2) Add("进入主要阶段 2", () => Submit(DuelResponseDto.Command(2)));
                if (battle.ToEnd) Add("结束回合", () => Submit(DuelResponseDto.Command(3)));
            }
            else if (current is YesNoPrompt yes && yes.Player == viewer) AddYesNo();
            else if (current is EffectYesNoPrompt effect && effect.Player == viewer) AddYesNo();
            else if (current is OptionPrompt options && options.Player == viewer)
            {
                for (int i = 0; i < options.Options.Count; i++) { int index = i; Add("选项 " + (i + 1), () => Submit(DuelResponseDto.Integer(index))); }
            }
            else if (current is SelectUnselectPrompt select && select.Player == viewer)
            {
                for (int i = 0; i < select.Selectable.Count; i++) { uint index = (uint)i; var card = select.Selectable[i]; Add("选择 " + SafeName(card.Code, card.Location), () => Submit(DuelResponseDto.SelectUnselect(index))); }
                for (int i = 0; i < select.Selected.Count; i++) { uint index = (uint)(select.Selectable.Count + i); var card = select.Selected[i]; Add("取消选择 " + SafeName(card.Code, card.Location), () => Submit(DuelResponseDto.SelectUnselect(index))); }
                if (select.Finishable || select.Cancelable) Add(select.Finishable ? "完成选择" : "取消", () => Submit(DuelResponseDto.Integer(-1)));
            }
            else if (current is SumSelectionPrompt sum && sum.Player == viewer)
            {
                for (int i = 0; i < sum.Choices.Count; i++)
                {
                    uint index = (uint)i; var card = sum.Choices[i];
                    string mark = sumSelected.Contains(index) ? "✓ " : "□ ";
                    Add(mark + SafeName(card.Code, card.Location) + " (" + FormatValue(card.Value) + ")", () => { if (!sumSelected.Remove(index)) sumSelected.Add(index); BuildChoices(); Render(); });
                }
                if (ValidSum(sum)) Add("确定素材", () => Submit(DuelResponseDto.SelectCards(sumSelected.OrderBy(x => x).ToArray())));
            }
        }
        private void AddCards(IReadOnlyList<PromptCard> cards, ushort operation, string action, bool excludeHand = false)
        {
            for (int i = 0; i < cards.Count; i++)
            {
                int index = i; var card = cards[i]; if (excludeHand && card.Location == 2) continue;
                Add(action + " " + NameOf(card.Code), () => Submit(DuelResponseDto.Command(operation, (ushort)index)));
            }
        }
        private void AddYesNo() { Add("是", () => Submit(DuelResponseDto.Integer(1))); Add("否", () => Submit(DuelResponseDto.Integer(0))); }
        private void Add(string text, Action action) { choices.Add(new Choice { Text = text, Action = action }); }
        private string SafeName(uint code, LocInfoDto location)
        {
            var visible = adapter.QueryAuthoritativeSnapshot(viewer).Cards.FirstOrDefault(c => c.Controller == location.Controller && c.Location == location.Location && c.Sequence == location.Sequence);
            return visible != null ? (visible.CardCode == 0 ? "未知卡" : NameOf(code)) : (location.Controller == viewer ? NameOf(code) : "未知卡");
        }
        private string NameOf(uint code) => catalog.TryGetValue(code,out var card) ? card.Name : "卡片 "+code;
        private bool ValidSum(SumSelectionPrompt prompt)
        {
            if (prompt.Mode == 0 && (sumSelected.Count < prompt.Min || sumSelected.Count > prompt.Max)) return false;
            var all = prompt.Required.Select(x => x.Value).Concat(sumSelected.Select(i => prompt.Choices[(int)i].Value)).ToArray();
            if (all.Length == 0) return false;
            if (prompt.Mode == 0)
            {
                var sums = new HashSet<uint> { 0 };
                foreach (var value in all)
                {
                    uint low = value & 0xffff, high = value >> 16; var next = new HashSet<uint>();
                    foreach (uint n in sums) { if (low > 0 && n + low <= prompt.Target) next.Add(n + low); if (high > 0 && n + high <= prompt.Target) next.Add(n + high); }
                    sums = next;
                }
                return sums.Contains(prompt.Target);
            }
            long minimum = 0, maximum = 0, smallest = long.MaxValue;
            foreach (uint value in all)
            {
                uint low = value & 0xffff, high = value >> 16; uint min = high != 0 && high < low ? high : low;
                minimum += min; maximum += Math.Max(low, high); smallest = Math.Min(smallest, min);
            }
            return maximum >= prompt.Target && minimum - smallest < prompt.Target;
        }
        private static string FormatValue(uint value) => (value >> 16) == 0 ? (value & 0xffff).ToString() : (value & 0xffff) + "/" + (value >> 16);
        private void Submit(DuelResponseDto response)
        {
            if (adapter == null) return;
            var prompt = current; current = null; choices.Clear(); Close();
            DuelPromptResponder.TrySubmit(adapter, prompt, response);
        }
        private void EnsureUi()
        {
            if (canvas != null) return;
            font = UiFontProvider.Create(24);
            var root = new GameObject("Duel Actions Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster)); root.transform.SetParent(transform, false);
            root.AddComponent<SafeAreaFitter>();
            canvas = root.GetComponent<RectTransform>(); var c = root.GetComponent<Canvas>(); c.renderMode = RenderMode.ScreenSpaceOverlay; c.sortingOrder = 5;
            var scaler = root.GetComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; scaler.referenceResolution = new Vector2(1024, 576);
            scaler.matchWidthOrHeight = 0.5f;
            if (EventSystem.current == null) new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
        }
        private void Render()
        {
            Close(); if (choices.Count == 0) return;
            panel = Panel("Duel Actions", canvas, new Vector2(340, 480)); panel.anchorMin = panel.anchorMax = new Vector2(1, .5f); panel.anchoredPosition = new Vector2(-175, 0);
            // Do not paint a full-screen-sized translucent slab on the mobile
            // software renderer; the buttons and a compact title plate carry
            // readability while cutting several hundred thousand overdraw
            // pixels per frame.
            panel.GetComponent<Image>().enabled = false;
            var titlePlate = Panel("Title Plate", panel, new Vector2(310, 44));
            titlePlate.anchoredPosition = new Vector2(0, 205);
            titlePlate.GetComponent<Image>().color = new Color(.04f, .07f, .12f, .86f);
            title = Label(panel, PromptTitle(), new Vector2(0, 205), new Vector2(310, 50), 16);
            int pages = (choices.Count + 4) / 5; page = Mathf.Clamp(page, 0, pages - 1);
            for (int i = 0; i < 5 && page * 5 + i < choices.Count; i++)
            {
                var choice = choices[page * 5 + i]; Button(panel, choice.Text, new Vector2(0, 150 - i * 68), new Vector2(310, 60), choice.Action);
            }
            if (pages > 1)
            {
                if (page > 0) Button(panel, "上一页", new Vector2(-80, -195), new Vector2(140, 60), () => { page--; Render(); });
                if (page + 1 < pages) Button(panel, "下一页", new Vector2(80, -195), new Vector2(140, 60), () => { page++; Render(); });
            }
        }
        private string PromptTitle()
        {
            if (current is SumSelectionPrompt sum) return "选择素材 · 目标 " + sum.Target;
            if (current is EffectYesNoPrompt effect)
            {
                string name = catalog.TryGetValue(effect.Code, out var card) ? card.Name : "卡片 " + effect.Code;
                return "是否发动「" + name + "」的效果？";
            }
            if (current is YesNoPrompt yes)
            {
                if (yes.Description == 31) return "是否直接攻击？";
                uint code = (uint)(yes.Description >> 4);
                if (catalog.TryGetValue(code, out var card)) return "是否执行「" + card.Name + "」的效果？";
                return "是否确认当前效果？（提示 " + yes.Description + "）";
            }
            return "可用操作";
        }
        private RectTransform Panel(string name, Transform parent, Vector2 size)
        {
            var obj = new GameObject(name, typeof(RectTransform), typeof(Image)); obj.transform.SetParent(parent, false);
            var rect = obj.GetComponent<RectTransform>(); rect.sizeDelta = size; obj.GetComponent<Image>().color = new Color(.04f, .07f, .12f, .9f); return rect;
        }
        private Text Label(Transform parent, string value, Vector2 position, Vector2 size, int fontSize)
        {
            var obj = new GameObject("Label", typeof(RectTransform), typeof(Text)); obj.transform.SetParent(parent, false);
            var text = obj.GetComponent<Text>(); text.font = font; text.text = value; text.fontSize = fontSize; text.alignment = TextAnchor.MiddleCenter; text.raycastTarget = false;
            text.rectTransform.anchoredPosition = position; text.rectTransform.sizeDelta = size; return text;
        }
        private void Button(Transform parent, string value, Vector2 position, Vector2 size, Action action)
        {
            var rect = Panel(value, parent, size); rect.anchoredPosition = position; rect.GetComponent<Image>().color = new Color(.16f, .28f, .38f);
            rect.gameObject.AddComponent<Button>().onClick.AddListener(() => action()); Label(rect, value, Vector2.zero, size, 17);
        }
        private void Close() { if (panel != null) { panel.gameObject.SetActive(false); Destroy(panel.gameObject); panel = null; } title = null; }
    }
}
