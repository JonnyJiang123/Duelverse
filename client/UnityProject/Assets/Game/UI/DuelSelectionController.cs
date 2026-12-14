using System;
using System.Collections.Generic;
using System.Linq;
using Duelverse.Core;
using Duelverse.Input;
using Duelverse.EngineAdapter;
using Duelverse.Presentation;
using Duelverse.Protocol;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace Duelverse.UI
{
    /// <summary>Renders only engine-offered selections; responses go back to the authoritative adapter.</summary>
    public sealed class DuelSelectionController : MonoBehaviour
    {
        [SerializeField] private BoardLayoutConfig layout;
        private IDuelEngineAdapter adapter;
        private int viewer;
        private DuelPrompt pending;
        private DuelPrompt presented;
        private bool hasPending;
        private readonly List<GameObject> zones = new List<GameObject>();
        private readonly List<PlaceSelection> selectedPlaces = new List<PlaceSelection>();
        private readonly HashSet<uint> selectedCards = new HashSet<uint>();
        private readonly List<int> values = new List<int>();
        private PlacePrompt placePrompt;
        private uint minimum, maximum;
        private bool tribute;
        private Material highlight;
        private readonly Dictionary<uint,SqliteCard> catalog = new Dictionary<uint,SqliteCard>();
        private RectTransform canvas, panel;
        private Font font;
        private Button confirm;
        public int ZoneCount => zones.Count;
        public int SelectedCount => selectedCards.Count;
        public bool CanConfirm => confirm != null && confirm.interactable;

        public void Configure(BoardLayoutConfig board) { layout = board; }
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
            Unbind(); adapter = source; viewer = viewerTeam; adapter.OnPromptRequested += OnPrompt; adapter.OnEventsProduced += OnEvents; EnsureUi();
        }
        public void Unbind()
        {
            if (adapter != null) { adapter.OnPromptRequested -= OnPrompt; adapter.OnEventsProduced -= OnEvents; }
            adapter = null; pending = null; hasPending = false; Clear();
        }
        private void OnDestroy() { Unbind(); if (highlight != null) Destroy(highlight); }
        private void OnEvents(IReadOnlyList<DuelEvent> events)
        {
            if (events.Any(e => e is AttackEvent || e is WinEvent)) { pending = null; hasPending = false; Clear(); }
        }
        private void OnPrompt(DuelPrompt prompt) { pending = prompt; hasPending = true; }
        private void LateUpdate()
        {
            if (hasPending)
            {
                var prompt = pending; hasPending = false; pending = null;
                Present(prompt, adapter.QueryAuthoritativeSnapshot(viewer));
            }
            if (placePrompt == null || Camera.main == null || !MobilePointerInput.TryPrimaryPress(out var screen)) return;
            if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject()) return;
            var ray = Camera.main.ScreenPointToRay(screen);
            foreach (var hit in Physics.RaycastAll(ray).OrderBy(h => h.distance))
            {
                var choice = hit.collider.GetComponent<ZoneChoice>();
                if (choice == null) continue;
                ChooseZone(choice.Controller, choice.Location, choice.Sequence); break;
            }
        }
        public void Present(DuelPrompt prompt, AuthoritativeDuelState snapshot)
        {
            if (layout == null) throw new InvalidOperationException("Board layout is required.");
            if (snapshot == null) throw new ArgumentNullException(nameof(snapshot));
            EnsureUi(); Clear(); presented = prompt;
            if (prompt is PlacePrompt place && place.Player == viewer) ShowPlaces(place);
            else if (prompt is PositionPrompt position && position.Player == viewer) ShowPositions(position);
            else if (prompt is CardSelectionPrompt cards && cards.Player == viewer)
                ShowCards(cards.Cards.Select(x => new Choice(x.Code, x.Location, 1)).ToArray(), cards.Min, cards.Max, cards.Cancelable, false, snapshot.ForViewer(viewer));
            else if (prompt is TributePrompt tributes && tributes.Player == viewer)
                ShowCards(tributes.Cards.Select(x => new Choice(x.Card.Code, new LocInfoDto(x.Card.Controller, x.Card.Location, x.Card.Sequence, 0), x.ReleaseValue)).ToArray(), tributes.Min, tributes.Max, tributes.Cancelable, true, snapshot.ForViewer(viewer));
        }
        private readonly struct Choice
        {
            public readonly uint Code; public readonly LocInfoDto Location; public readonly int Value;
            public Choice(uint code, LocInfoDto location, int value) { Code = code; Location = location; Value = value; }
        }
        private void ShowPlaces(PlacePrompt prompt)
        {
            placePrompt = prompt;
            for (int side = 0; side < 2; side++) for (int zone = 0; zone < 2; zone++) for (int seq = 0; seq < (zone == 0 ? 7 : 8); seq++)
            {
                int bit = side * 16 + zone * 8 + seq;
                if ((prompt.UnavailableMask & (1u << bit)) != 0) continue;
                byte controller = (byte)(prompt.Player ^ side), location = (byte)(zone == 0 ? 4 : 8);
                BoardZone kind; int index = seq;
                if (location == 4) kind = seq < 5 ? BoardZone.Monster : BoardZone.ExtraMonster;
                else if (seq == 5) { kind = BoardZone.Field; index = 0; }
                else { kind = BoardZone.SpellTrap; if (seq == 6) index = 0; if (seq == 7) index = 4; }
                var slot = layout.GetSlot(kind, controller, index);
                var obj = GameObject.CreatePrimitive(PrimitiveType.Cube); obj.name = $"Place {controller}:{location}:{seq}";
                obj.transform.SetParent(transform); obj.transform.position = slot.position + Vector3.up * .12f;
                obj.transform.localScale = new Vector3(1.65f, .08f, 1.75f);
                if (highlight == null) highlight = MakeHighlight();
                obj.GetComponent<Renderer>().sharedMaterial = highlight;
                var choice = obj.AddComponent<ZoneChoice>(); choice.Controller = controller; choice.Location = location; choice.Sequence = (byte)seq;
                zones.Add(obj);
            }
        }
        public void ChooseZone(byte controller, byte location, byte sequence)
        {
            if (placePrompt == null || !zones.Any(z => { var c = z.GetComponent<ZoneChoice>(); return c.Controller == controller && c.Location == location && c.Sequence == sequence; })) return;
            int previous = selectedPlaces.FindIndex(x => x.Controller == controller && x.Location == location && x.Sequence == sequence);
            if (previous >= 0) selectedPlaces.RemoveAt(previous); else selectedPlaces.Add(new PlaceSelection(controller, location, sequence));
            var selected = zones.First(z => { var c = z.GetComponent<ZoneChoice>(); return c.Controller == controller && c.Location == location && c.Sequence == sequence; });
            var properties = new MaterialPropertyBlock();
            properties.SetColor("_BaseColor", previous >= 0 ? new Color(.05f, .9f, 1, .55f) : new Color(.2f, 1, .35f, .75f));
            selected.GetComponent<Renderer>().SetPropertyBlock(properties);
            if (selectedPlaces.Count == placePrompt.Count) Submit(DuelResponseDto.Places(selectedPlaces.ToArray()));
        }
        private void ShowPositions(PositionPrompt prompt)
        {
            panel = Panel("Choose Position", canvas, new Vector2(380, 280));
            Label(panel, "选择表示形式", new Vector2(0, 105), 20);
            var names = new[] { "表侧攻击", "里侧攻击", "表侧守备", "里侧守备" };
            for (int i = 0; i < 4; i++) if ((prompt.Positions & (1 << i)) != 0)
            {
                int value = 1 << i;
                MakeButton(panel, names[i], new Vector2((i % 2 == 0 ? -95 : 95), 35 - (i / 2) * 70), new Vector2(170, 60), () => Submit(DuelResponseDto.Integer(value)));
            }
        }
        private void ShowCards(Choice[] options, uint min, uint max, bool cancelable, bool isTribute, AuthoritativeDuelState snapshot)
        {
            minimum = min; maximum = max; tribute = isTribute; values.AddRange(options.Select(c => c.Value));
            int rows = (options.Length + 4) / 5;
            panel = Panel(isTribute ? "Choose Tributes" : "Choose Cards", canvas, new Vector2(780, Mathf.Max(280, 160 + rows * 68)));
            Label(panel, isTribute ? "选择祭品" : "选择卡片", new Vector2(0, panel.sizeDelta.y / 2 - 26), 20);
            for (int i = 0; i < options.Length; i++)
            {
                int index = i; var option = options[i];
                var visible = snapshot.Cards.FirstOrDefault(c => c.Controller == option.Location.Controller && c.Location == option.Location.Location && c.Sequence == option.Location.Sequence);
                bool canSee = visible != null ? visible.CardCode != 0 : option.Location.Controller == viewer && option.Location.Location != 0x20;
                string identity = canSee && option.Code != 0 ? NameOf(option.Code) : "未知卡";
                var pos = new Vector2((i % 5 - 2f) * 145, panel.sizeDelta.y / 2 - 76 - (i / 5) * 68);
                var button = MakeButton(panel, identity + (isTribute ? " ×" + option.Value : ""), pos, new Vector2(132, 64), null);
                button.onClick.AddListener(() => { ToggleCard((uint)index); button.image.color = selectedCards.Contains((uint)index) ? new Color(.15f, .8f, .75f) : new Color(.16f, .28f, .38f); });
            }
            confirm = MakeButton(panel, "确定", new Vector2(85, -panel.sizeDelta.y / 2 + 36), new Vector2(150, 60), ConfirmCards);
            if (cancelable) MakeButton(panel, "取消", new Vector2(-85, -panel.sizeDelta.y / 2 + 36), new Vector2(150, 60), () => Submit(DuelResponseDto.Integer(-1)));
            UpdateConfirm();
        }
        public void ToggleCard(uint index)
        {
            if (index >= values.Count) return;
            if (!selectedCards.Remove(index) && selectedCards.Count < maximum) selectedCards.Add(index);
            UpdateConfirm();
        }
        private void UpdateConfirm()
        {
            if (confirm == null) return;
            int weight = selectedCards.Sum(i => values[(int)i]);
            confirm.interactable = selectedCards.Count <= maximum && (tribute ? weight >= minimum : selectedCards.Count >= minimum);
        }
        public void ConfirmCards()
        {
            if (!CanConfirm) return;
            Submit(DuelResponseDto.SelectCards(selectedCards.OrderBy(i => i).ToArray()));
        }
        private void Submit(DuelResponseDto response)
        {
            if (adapter == null) return;
            var prompt = presented; Clear();
            DuelPromptResponder.TrySubmit(adapter, prompt, response);
        }
        private void EnsureUi()
        {
            if (canvas != null) return;
            font = UiFontProvider.Create(24);
            var root = new GameObject("Selection Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster)); root.transform.SetParent(transform, false);
            root.AddComponent<SafeAreaFitter>();
            canvas = root.GetComponent<RectTransform>(); root.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            root.GetComponent<Canvas>().sortingOrder = 10;
            var scaler = root.GetComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; scaler.referenceResolution = new Vector2(1024, 576);
            scaler.matchWidthOrHeight = 0.5f;
            if (EventSystem.current == null) new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
        }
        private RectTransform Panel(string name, Transform parent, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image)); go.transform.SetParent(parent, false);
            var rect = go.GetComponent<RectTransform>(); rect.sizeDelta = size; go.GetComponent<Image>().color = new Color(.04f, .07f, .12f, .96f); return rect;
        }
        private Button MakeButton(Transform parent, string text, Vector2 position, Vector2 size, Action action)
        {
            var rect = Panel(text, parent, size); rect.anchoredPosition = position;
            rect.GetComponent<Image>().color = new Color(.16f, .28f, .38f); var button = rect.gameObject.AddComponent<Button>();
            Label(rect, text, Vector2.zero, 16); if (action != null) button.onClick.AddListener(() => action()); return button;
        }
        private void Label(Transform parent, string value, Vector2 position, int size)
        {
            var go = new GameObject("Label", typeof(RectTransform), typeof(Text)); go.transform.SetParent(parent, false);
            var text = go.GetComponent<Text>(); text.font = font; text.text = value; text.fontSize = size; text.alignment = TextAnchor.MiddleCenter; text.raycastTarget = false;
            text.rectTransform.anchoredPosition = position; text.rectTransform.sizeDelta = parent is RectTransform rect ? rect.sizeDelta : new Vector2(200, 40);
        }
        private static Material MakeHighlight()
        {
            var mat = new Material(Shader.Find("Universal Render Pipeline/Lit")); mat.color = new Color(.05f, .9f, 1, .55f);
            mat.SetFloat("_Surface", 1); mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha); mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            mat.SetFloat("_ZWrite", 0); mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); mat.renderQueue = (int)RenderQueue.Transparent; return mat;
        }
        private void Clear()
        {
            foreach (var zone in zones) { zone.SetActive(false); Destroy(zone); } zones.Clear(); selectedPlaces.Clear(); selectedCards.Clear(); values.Clear();
            placePrompt = null; confirm = null; presented = null;
            if (panel != null) { panel.gameObject.SetActive(false); Destroy(panel.gameObject); panel = null; }
        }
        public sealed class ZoneChoice : MonoBehaviour { public byte Controller, Location, Sequence; }
    }
}
