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
    /// <summary>Shows only commands explicitly offered for the local player's hand by the engine.</summary>
    public sealed class HandFanController : MonoBehaviour
    {
        private sealed class ActionOption { public string Label; public ushort Operation, Index; public bool Effect; }
        private readonly Dictionary<uint, List<ActionOption>> actions = new Dictionary<uint, List<ActionOption>>();
        private readonly List<HandFanCard> views = new List<HandFanCard>();
        private readonly Dictionary<uint, string> names = new Dictionary<uint, string>();
        private DuelHud hud;
        private IDuelEngineAdapter adapter;
        private IdleCommandPrompt pendingPrompt;
        private bool refresh;
        private int viewer;
        private RectTransform canvas, fan, menu;
        private Font font;
        public IReadOnlyList<HandFanCard> Cards => views;
        public int MenuOptionCount { get; private set; }
        public void ConfigureDetails(DuelHud detailsHud, IEnumerable<SqliteCard> cards)
        {
            hud = detailsHud; names.Clear();
            if (cards != null) foreach (var card in cards) if (card.Id >= 0 && card.Id <= uint.MaxValue) names[(uint)card.Id] = card.Name;
        }

        public void Bind(IDuelEngineAdapter source, int viewerTeam)
        {
            if (source == null) throw new ArgumentNullException(nameof(source));
            if (viewerTeam < 0 || viewerTeam > 1) throw new ArgumentOutOfRangeException(nameof(viewerTeam));
            Unbind(); adapter = source; viewer = viewerTeam;
            adapter.OnPromptRequested += OnPrompt; adapter.OnEventsProduced += OnEvents; refresh = true;
            EnsureUi();
        }
        public void Unbind()
        {
            if (adapter != null) { adapter.OnPromptRequested -= OnPrompt; adapter.OnEventsProduced -= OnEvents; }
            adapter = null; pendingPrompt = null; refresh = false;
            if (fan != null) Clear();
        }
        private void OnDestroy() { Unbind(); }
        private void OnEvents(IReadOnlyList<DuelEvent> events)
        {
            // Attack, chain and LP events do not change the hand fan. Refreshing
            // the whole uGUI fan on every event rebuilt dozens of GameObjects and
            // was a persistent source of GC and 1% low spikes in the perf gate.
            foreach (var value in events)
                if (value is DrawEvent || value is MoveEvent || value is CardLocationEvent ||
                    value is ShuffleCardsEvent || value is ShuffleDeckEvent || value is WinEvent)
                { refresh = true; return; }
        }
        private void OnPrompt(DuelPrompt prompt) { pendingPrompt = prompt as IdleCommandPrompt; refresh = true; }
        private void LateUpdate()
        {
            if (!refresh || adapter == null) return;
            refresh = false; Render(adapter.QueryAuthoritativeSnapshot(viewer), pendingPrompt);
        }
        public void Render(AuthoritativeDuelState snapshot, IdleCommandPrompt prompt)
        {
            if (snapshot == null) throw new ArgumentNullException(nameof(snapshot));
            pendingPrompt = prompt;
            EnsureUi(); Clear();
            var own = snapshot.ForViewer(viewer).Cards.Where(c => c.Controller == viewer && c.Location == 2).OrderBy(c => c.Sequence).ToArray();
            if (prompt != null && prompt.Player == viewer)
            {
                Add(prompt.Summon, 0, "通常召唤"); Add(prompt.SpecialSummon, 1, "特殊召唤");
                Add(prompt.MonsterSet, 3, "盖放怪兽"); Add(prompt.SpellSet, 4, "盖放");
                for (int i = 0; i < prompt.Effects.Count; i++) AddOne(prompt.Effects[i].Card, 5, (ushort)i, "发动 " + (i + 1), true);
            }
            float width = Mathf.Min(88, 720f / Mathf.Max(1, own.Length) - 8);
            float height = width * 1.42f, spacing = width + height * .11f + 5;
            for (int i = 0; i < own.Length; i++)
            {
                float centered = i - (own.Length - 1) * .5f;
                float angle = own.Length <= 1 ? 0 : -centered / ((own.Length - 1) * .5f) * 5;
                var obj = new GameObject("Hand " + own[i].Sequence, typeof(RectTransform), typeof(Image), typeof(HandFanCard));
                obj.transform.SetParent(fan, false); var rect = obj.GetComponent<RectTransform>();
                rect.sizeDelta = new Vector2(width, height); rect.anchoredPosition = new Vector2(centered * spacing, 100 - centered * centered * .55f);
                rect.localRotation = Quaternion.Euler(0, 0, angle);
                var border = obj.GetComponent<Image>();
                bool legal = actions.TryGetValue(own[i].Sequence, out var options);
                border.color = !legal ? new Color(.15f, .2f, .27f) : options.Any(o => o.Effect) ? new Color(1, .76f, .12f) : new Color(.15f, .95f, .32f);
                var inner = Panel("Face", rect, new Color(.07f, .12f, .2f), Vector2.zero, new Vector2(width - 6, height - 6));
                string identity = names.TryGetValue(own[i].CardCode, out string name) ? name : own[i].CardCode == 0 ? "?" : own[i].CardCode.ToString();
                var text = Text("Identity", inner, identity, 14); text.rectTransform.sizeDelta = new Vector2(width - 8, height - 8);
                var view = obj.GetComponent<HandFanCard>(); view.Initialize(own[i].Sequence, rect, border); view.Clicked = ShowMenu;
                view.LongPressed = card => { if (hud != null) hud.HoverHand(card.Sequence); };
                view.Hovered = (card, entered) => { if (hud != null) { if (entered) hud.HoverHand(card.Sequence); else hud.EndHandHover(); } };
                views.Add(view);
            }
        }
        // Validation-only: render with a probe prompt and suppress the next
        // LateUpdate refresh (which would re-render with a null prompt and
        // clear the hand actions the probe needs to exercise).
        public void RenderProbe(AuthoritativeDuelState snapshot, IdleCommandPrompt prompt)
        {
            refresh = false;
            Render(snapshot, prompt);
        }
        private void Add(IReadOnlyList<PromptCard> list, ushort operation, string label)
        { for (int i = 0; i < list.Count; i++) AddOne(list[i], operation, checked((ushort)i), label, false); }
        private void AddOne(PromptCard card, ushort operation, ushort index, string label, bool effect)
        {
            if (card.Controller != viewer || card.Location != 2) return;
            if (!actions.TryGetValue(card.Sequence, out var list)) actions[card.Sequence] = list = new List<ActionOption>();
            list.Add(new ActionOption { Label = label, Operation = operation, Index = index, Effect = effect });
        }
        private void ShowMenu(HandFanCard card)
        {
            CloseMenu();
            if (!actions.TryGetValue(card.Sequence, out var options)) return;
            menu = Panel("Actions", canvas, new Color(.04f, .07f, .13f, .97f), card.Rect.anchoredPosition + Vector2.up * 180, new Vector2(200, options.Count * 60 + 12));
            menu.anchorMin = menu.anchorMax = new Vector2(.5f, 0);
            for (int i = 0; i < options.Count; i++)
            {
                var option = options[i];
                var button = Panel("Action " + option.Operation + ":" + option.Index, menu, new Color(.16f, .28f, .38f), new Vector2(0, (options.Count - 1) * 30 - i * 60), new Vector2(188, 56));
                Text("Text", button, option.Label, 16).rectTransform.sizeDelta = new Vector2(184, 54);
                var b = button.gameObject.AddComponent<Button>(); b.targetGraphic = button.GetComponent<Image>();
                b.onClick.AddListener(() => Choose(option));
            }
            MenuOptionCount = options.Count;
        }
        private void Choose(ActionOption option)
        {
            if (adapter == null) return;
            var prompt = pendingPrompt; CloseMenu(); pendingPrompt = null;
            DuelPromptResponder.TrySubmit(adapter, prompt, DuelResponseDto.Command(option.Operation, option.Index));
            refresh = true;
        }
        private void EnsureUi()
        {
            if (canvas != null) return;
            font = UiFontProvider.Create(24);
            var root = new GameObject("Hand Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            root.transform.SetParent(transform, false); canvas = root.GetComponent<RectTransform>();
            root.AddComponent<SafeAreaFitter>();
            root.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = root.GetComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; scaler.referenceResolution = new Vector2(1024, 576);
            scaler.matchWidthOrHeight = 0.5f;
            fan = new GameObject("Hand Fan", typeof(RectTransform)).GetComponent<RectTransform>(); fan.SetParent(canvas, false);
            fan.anchorMin = fan.anchorMax = new Vector2(.5f, 0); fan.anchoredPosition = Vector2.zero;
            if (EventSystem.current == null) new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
        }
        private RectTransform Panel(string name, Transform parent, Color color, Vector2 position, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image)); go.transform.SetParent(parent, false);
            var r = go.GetComponent<RectTransform>(); r.anchorMin = r.anchorMax = new Vector2(.5f, .5f); r.anchoredPosition = position; r.sizeDelta = size;
            go.GetComponent<Image>().color = color; return r;
        }
        private Text Text(string name, Transform parent, string value, int size)
        {
            var obj = new GameObject(name, typeof(RectTransform), typeof(Text)); obj.transform.SetParent(parent, false);
            var t = obj.GetComponent<Text>(); t.font = font; t.text = value; t.fontSize = size; t.alignment = TextAnchor.MiddleCenter; t.raycastTarget = false;
            var r = t.rectTransform; r.anchorMin = r.anchorMax = new Vector2(.5f, .5f); r.anchoredPosition = Vector2.zero; return t;
        }
        private void Clear()
        {
            if (hud != null) hud.EndHandHover();
            CloseMenu(); actions.Clear(); views.Clear();
            for (int i = fan.childCount - 1; i >= 0; i--) { var child = fan.GetChild(i).gameObject; child.SetActive(false); Destroy(child); }
        }
        private void CloseMenu() { if (menu != null) { menu.gameObject.SetActive(false); Destroy(menu.gameObject); menu = null; } MenuOptionCount = 0; }
    }
}
