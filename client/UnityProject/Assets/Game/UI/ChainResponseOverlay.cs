using System;
using System.Collections.Generic;
using System.Linq;
using Duelverse.Core;
using Duelverse.Input;
using Duelverse.EngineAdapter;
using Duelverse.Protocol;
using Duelverse.Presentation;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace Duelverse.UI
{
    /// <summary>Local player's response to an authoritative chain prompt.</summary>
    public sealed class ChainResponseOverlay : MonoBehaviour
    {
        [SerializeField] private float timeoutSeconds = 28;
        private readonly List<ChainingEvent> stack = new List<ChainingEvent>();
        private readonly Dictionary<uint,SqliteCard> catalog = new Dictionary<uint,SqliteCard>();
        private IDuelEngineAdapter adapter;
        private int viewer;
        private DuelPrompt pending;
        private bool needsRefresh, hidden;
        private ChainPrompt current;
        private RectTransform canvas, expanded, collapsed;
        private Text status, miniature, stackLabel;
        private Font font;
        private float remaining;
        public int StackCount => stack.Count;
        public bool HasPrompt => current != null;
        public bool CanCancel => current != null && !current.Forced;
        public bool IsHidden => hidden;
        public float Remaining => remaining;
        public void SetCardCatalog(IEnumerable<SqliteCard> cards)
        {
            catalog.Clear();
            if(cards!=null) foreach(var card in cards)
                if(card.Id>=0 && card.Id<=uint.MaxValue) catalog[checked((uint)card.Id)]=card;
        }
        private string NameOf(uint code) => catalog.TryGetValue(code,out var card) ? card.Name : "卡片 "+code;

        public void Bind(IDuelEngineAdapter source, int viewerTeam)
        {
            if (source == null) throw new ArgumentNullException(nameof(source));
            if (viewerTeam < 0 || viewerTeam > 1) throw new ArgumentOutOfRangeException(nameof(viewerTeam));
            Unbind(); adapter = source; viewer = viewerTeam;
            adapter.OnEventsProduced += OnEvents; adapter.OnPromptRequested += OnPrompt; EnsureUi();
        }
        public void Unbind()
        {
            if (adapter != null) { adapter.OnEventsProduced -= OnEvents; adapter.OnPromptRequested -= OnPrompt; }
            adapter = null; pending = null; needsRefresh = false; current = null; stack.Clear(); Close();
        }
        private void OnDestroy() { Unbind(); }
        private void OnEvents(IReadOnlyList<DuelEvent> events)
        {
            foreach (var e in events)
            {
                if (e is ChainingEvent chain)
                {
                    int index = checked((int)chain.ChainCount) - 1;
                    if (index < 0) continue;
                    while (stack.Count > index) stack.RemoveAt(stack.Count - 1);
                    stack.Add(chain); needsRefresh = true;
                }
                else if (e is EmptyEvent empty && empty.MessageType == 74) { stack.Clear(); needsRefresh = true; }
                else if (e is WinEvent) { stack.Clear(); current = null; pending = null; needsRefresh = true; }
            }
        }
        private void OnPrompt(DuelPrompt prompt) { pending = prompt; needsRefresh = true; }
        private void Update()
        {
            Synchronize();
            if (current == null) return;
            TickCountdown(Time.unscaledDeltaTime);
            if (current != null && MobilePointerInput.BackPressed) Cancel();
        }
        public void Synchronize()
        {
            if (!needsRefresh || adapter == null) return;
            needsRefresh = false;
            if (pending != null)
            {
                var next = pending; pending = null;
                if (next is ChainPrompt chain && chain.Player == viewer) Present(chain);
                else { current = null; Close(); }
            }
            else if (current != null) Render();
            else Close();
        }
        public void Present(ChainPrompt prompt)
        {
            if (prompt == null) throw new ArgumentNullException(nameof(prompt));
            if (prompt.Player != viewer) { current = null; Close(); return; }
            EnsureUi(); current = prompt; remaining = Mathf.Max(0, timeoutSeconds); hidden = false;
            if (prompt.Options.Count == 0 && !prompt.Forced) { Respond(-1); return; }
            Render();
        }
        public void SetHidden(bool value)
        {
            if (current == null) return;
            hidden = value; if (expanded != null) expanded.gameObject.SetActive(!hidden);
            if (collapsed != null) collapsed.gameObject.SetActive(hidden);
        }
        public void TickCountdown(float seconds)
        {
            if (current == null || seconds <= 0) return;
            remaining = Mathf.Max(0, remaining - seconds); UpdateLabels();
            if (remaining <= 0 && !current.Forced) Cancel();
        }
        public void Choose(int index)
        {
            if (current == null || index < 0 || index >= current.Options.Count) return;
            Respond(index);
        }
        public void Cancel() { if (CanCancel) Respond(-1); }
        private void Respond(int index)
        {
            if (adapter == null || current == null) return;
            var prompt = current; current = null; Close();
            DuelPromptResponder.TrySubmit(adapter, prompt, DuelResponseDto.Integer(index));
        }
        private void EnsureUi()
        {
            if (canvas != null) return;
            font = UiFontProvider.Create(24);
            var root = new GameObject("Chain Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster)); root.transform.SetParent(transform, false);
            root.AddComponent<SafeAreaFitter>();
            canvas = root.GetComponent<RectTransform>(); var c = root.GetComponent<Canvas>(); c.renderMode = RenderMode.ScreenSpaceOverlay; c.sortingOrder = 20;
            var scaler = root.GetComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; scaler.referenceResolution = new Vector2(1024, 576);
            scaler.matchWidthOrHeight = 0.5f;
            if (EventSystem.current == null) new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
        }
        private void Render()
        {
            ClosePanels(); if (current == null) return;
            float height = Mathf.Min(470, 240 + ((current.Options.Count + 3) / 4) * 76);
            expanded = Panel("Chain Response", canvas, new Vector2(800, height));
            expanded.GetComponent<Image>().enabled = false;
            var header = Panel("Chain Header", expanded, new Vector2(800, 84));
            header.anchoredPosition = new Vector2(0, height / 2 - 48);
            header.GetComponent<Image>().color = new Color(.04f, .07f, .12f, .9f);
            Label(expanded, "是否发动连锁效果？", new Vector2(0, height / 2 - 28), new Vector2(700, 40), 20);
            stackLabel = Label(expanded, "", new Vector2(0, height / 2 - 90), new Vector2(740, 70), 14);
            for (int i = 0; i < current.Options.Count; i++)
            {
                int index = i; var option = current.Options[i];
                var pos = new Vector2((i % 4 - 1.5f) * 180, height / 2 - 160 - (i / 4) * 76);
                Button(expanded, NameOf(option.Code) + "\n发动效果 " + (i + 1), pos, new Vector2(160, 70), () => Choose(index));
            }
            var footer = Panel("Chain Footer", expanded, new Vector2(800, 74));
            footer.anchoredPosition = new Vector2(0, -height / 2 + 32);
            footer.GetComponent<Image>().color = new Color(.04f, .07f, .12f, .9f);
            status = Label(expanded, "", new Vector2(0, -height / 2 + 58), new Vector2(300, 34), 16);
            Button(expanded, "隐藏窗口查看盘面", new Vector2(-205, -height / 2 + 26), new Vector2(240, 60), () => SetHidden(true));
            if (!current.Forced) Button(expanded, "不发动（返回键）", new Vector2(205, -height / 2 + 26), new Vector2(240, 60), Cancel);
            collapsed = Panel("Chain Minimized", canvas, new Vector2(560, 80));
            collapsed.anchorMin = collapsed.anchorMax = new Vector2(0, .5f); collapsed.anchoredPosition = new Vector2(280, 0);
            miniature = Label(collapsed, "", new Vector2(-130, 0), new Vector2(240, 60), 15);
            Button(collapsed, "恢复", new Vector2(70, 0), new Vector2(120, 64), () => SetHidden(false));
            if (!current.Forced) Button(collapsed, "不发动", new Vector2(200, 0), new Vector2(120, 64), Cancel);
            SetHidden(hidden); UpdateLabels();
        }
        private void UpdateLabels()
        {
            if (current == null) return;
            string time = remaining > 0 ? Mathf.CeilToInt(remaining) + "s" : "请选择必发效果";
            if (status != null) status.text = "剩余 " + time;
            if (miniature != null) miniature.text = "连锁响应 " + time;
            if (stackLabel != null) stackLabel.text = stack.Count == 0 ? "当前连锁：无" : "当前连锁：\n" + string.Join("   ", stack.Select(e => "CL " + e.ChainCount + " · P" + e.TriggerController + " · " + NameOf(e.Code)));
        }
        private RectTransform Panel(string name, Transform parent, Vector2 size)
        {
            var obj = new GameObject(name, typeof(RectTransform), typeof(Image)); obj.transform.SetParent(parent, false);
            var rect = obj.GetComponent<RectTransform>(); rect.sizeDelta = size; obj.GetComponent<Image>().color = new Color(.04f, .07f, .12f, .95f); return rect;
        }
        private Text Label(Transform parent, string value, Vector2 position, Vector2 size, int fontSize)
        {
            var obj = new GameObject("Label", typeof(RectTransform), typeof(Text)); obj.transform.SetParent(parent, false);
            var text = obj.GetComponent<Text>(); text.font = font; text.text = value; text.fontSize = fontSize; text.alignment = TextAnchor.MiddleCenter; text.raycastTarget = false;
            text.rectTransform.anchoredPosition = position; text.rectTransform.sizeDelta = size; return text;
        }
        private void Button(Transform parent, string title, Vector2 position, Vector2 size, Action action)
        {
            var rect = Panel(title, parent, size); rect.anchoredPosition = position; rect.GetComponent<Image>().color = new Color(.16f, .28f, .38f);
            var button = rect.gameObject.AddComponent<Button>(); button.onClick.AddListener(() => action()); Label(rect, title, Vector2.zero, size, 16);
        }
        private void Close() { ClosePanels(); hidden = false; }
        private void ClosePanels()
        {
            if (expanded != null) { expanded.gameObject.SetActive(false); Destroy(expanded.gameObject); expanded = null; }
            if (collapsed != null) { collapsed.gameObject.SetActive(false); Destroy(collapsed.gameObject); collapsed = null; }
            status = miniature = stackLabel = null;
        }
    }
}
