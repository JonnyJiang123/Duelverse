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
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace Duelverse.UI
{
    /// <summary>Read-only HUD using a player-filtered authoritative snapshot.</summary>
    public sealed class DuelHud : MonoBehaviour
    {
        private readonly Dictionary<uint, SqliteCard> catalog = new Dictionary<uint, SqliteCard>();
        private readonly Text[] lpText = new Text[2];
        private readonly Image[] lpFill = new Image[2];
        private readonly Text[] phaseText = new Text[6];
        private readonly float[] displayed = new float[2];
        private readonly uint[] life = new uint[2];
        private IDuelEngineAdapter adapter;
        private AuthoritativeDuelState snapshot;
        private int viewer, hoveredPlayer = -1;
        private uint hoveredLocation, hoveredSequence;
        private bool dirty, initialized;
        private bool lifeAnimationSettled;
        private bool handHovered;
        private Font font;
        private Sprite white;
        private Text turn, details;
        private RectTransform canvas, detailPanel, areaPanel;
        public string DetailText => details == null ? "" : details.text;
        public string TurnText => turn == null ? "" : turn.text;
        public float DisplayedLife(int player) => displayed[player];
        public int ActivePhase { get; private set; } = -1;
        public bool AreaBrowserOpen => areaPanel != null;
        public int AreaRowCount
        {
            get
            {
                if (areaPanel == null) return 0;
                var list = areaPanel.Find("Area List");
                if (list == null) return 0;
                var content = list.Find("Area List Content");
                if (content == null) return 0;
                int rows = 0;
                foreach (Transform child in content)
                    if (child != null && child.name.StartsWith("Area Row ", StringComparison.Ordinal))
                        rows++;
                return rows;
            }
        }
        public bool HandHovered => handHovered;

        public void SetCardCatalog(IEnumerable<SqliteCard> cards)
        {
            catalog.Clear(); if (cards != null) foreach (var card in cards) if (card.Id >= 0 && card.Id <= uint.MaxValue) catalog[(uint)card.Id] = card;
            RefreshDetails();
        }
        public void Bind(IDuelEngineAdapter source, int viewerTeam)
        {
            if (source == null) throw new ArgumentNullException(nameof(source));
            if (viewerTeam < 0 || viewerTeam > 1) throw new ArgumentOutOfRangeException(nameof(viewerTeam));
            Unbind(); viewer = viewerTeam; adapter = source; adapter.OnEventsProduced += OnEvents; adapter.OnPromptRequested += OnPrompt;
            EnsureUi(); dirty = true;
        }
        public void Unbind()
        {
            if (adapter != null) { adapter.OnEventsProduced -= OnEvents; adapter.OnPromptRequested -= OnPrompt; }
            adapter = null; snapshot = null; dirty = false; initialized = false; hoveredPlayer = -1; handHovered = false;
            if (canvas != null) canvas.gameObject.SetActive(false);
        }
        private void OnDestroy() { Unbind(); if (white != null) Destroy(white); }
        private void OnEvents(IReadOnlyList<DuelEvent> events) { dirty = true; }
        private void OnPrompt(DuelPrompt prompt) { dirty = true; }
        private void LateUpdate()
        {
            Synchronize(); Tick(Time.unscaledDeltaTime);
            if (adapter == null || Camera.main == null || !MobilePointerInput.TryTap(out var pointer)) return;
            if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject()) return;
            var ray = Camera.main.ScreenPointToRay(pointer);
            CardHoverTarget nearest = null;
            float nearestDistance = float.MaxValue;
            foreach (var hit in Physics.RaycastAll(ray, Mathf.Infinity, ~0, QueryTriggerInteraction.Collide))
            {
                if (hit.distance >= nearestDistance) continue;
                var target = hit.collider == null ? null : hit.collider.GetComponent<CardHoverTarget>();
                if (target == null) continue;
                nearest = target; nearestDistance = hit.distance;
            }
            if (nearest != null) Hover(nearest.Player, nearest.Location, nearest.Sequence);
            else ClearHover();
        }
        public void Synchronize()
        {
            if (!dirty || adapter == null) return;
            dirty = false; ShowSnapshot(adapter.QueryAuthoritativeSnapshot(viewer));
        }
        public void ShowSnapshot(AuthoritativeDuelState value)
        {
            if (value == null) throw new ArgumentNullException(nameof(value));
            EnsureUi(); canvas.gameObject.SetActive(true); snapshot = value.ForViewer(viewer);
            for (int p = 0; p < 2; p++)
            {
                life[p] = snapshot.LifePoints[p];
                if (!initialized) displayed[p] = life[p];
                var panel = (RectTransform)lpText[p].transform.parent;
                panel.anchorMin = panel.anchorMax = p == viewer ? new Vector2(0,0) : new Vector2(0,1);
                panel.pivot = p == viewer ? Vector2.zero : new Vector2(0,1);
                panel.anchoredPosition = p == viewer ? new Vector2(20,20) : new Vector2(20,-20);
            }
            initialized = true; turn.text = "回合 " + snapshot.TurnNumber + " · " + (snapshot.TurnPlayer == viewer ? "己方" : "对手");
            lifeAnimationSettled = false;
            ActivePhase = PhaseIndex(snapshot.Phase);
            for (int i = 0; i < phaseText.Length; i++) phaseText[i].color = i == ActivePhase ? new Color(1, .85f, .25f) : Color.white;
            RenderLife(); RefreshDetails();
        }
        public void Tick(float seconds)
        {
            if (!initialized) return;
            bool changed = false;
            for (int p = 0; p < 2; p++) displayed[p] = Mathf.MoveTowards(displayed[p], life[p], Mathf.Max(0, seconds) * 2400);
            for (int p = 0; p < 2; p++) changed |= !Mathf.Approximately(displayed[p], life[p]);
            if (changed || !lifeAnimationSettled)
            {
                lifeAnimationSettled = !changed;
                RenderLife();
            }
        }
        public void Hover(byte player, uint location, uint sequence)
        {
            if (snapshot == null) return;
            if (hoveredPlayer == player && hoveredLocation == location && hoveredSequence == sequence) return;
            hoveredPlayer = player; hoveredLocation = location; hoveredSequence = sequence; RefreshDetails();
        }
        public void ShowCardDetails(byte player, uint location, uint sequence) => Hover(player, location, sequence);
        public void HoverHand(uint sequence) { handHovered = true; Hover((byte)viewer, 2, sequence); }
        public void EndHandHover() { if (!handHovered) return; handHovered = false; ClearHover(); }
        public void ClearHover()
        {
            if (hoveredPlayer < 0) return;
            hoveredPlayer = -1; if (detailPanel != null) detailPanel.gameObject.SetActive(false);
        }
        public string NameOf(uint code) => code == 0 ? "未知里侧卡" : catalog.TryGetValue(code, out var card) ? card.Name : "卡片 " + code;
        public void ShowArea(int player,uint location)
        {
            if(snapshot==null || player<0 || player>1) return;
            EnsureUi();
            if(areaPanel!=null){Destroy(areaPanel.gameObject);areaPanel=null;}
            var cards=snapshot.Cards.Where(card=>card.Controller==player && card.Location==location)
                .OrderBy(card=>card.Sequence).ToList();
            areaPanel=Panel("Area Browser",canvas,new Vector2(480,470),new Color(.025f,.06f,.1f,.97f));
            areaPanel.anchorMin=areaPanel.anchorMax=new Vector2(1,.5f);
            areaPanel.anchoredPosition=new Vector2(-250,0);
            string title=location==0x10?"墓地":location==0x20?"除外区":"区域";
            Label(areaPanel,"玩家 "+(player==viewer?"己方":"对手")+" · "+title+"（"+cards.Count+" 张）",
                new Vector2(0,205),new Vector2(440,40),16);
            var listPanel=Panel("Area List",areaPanel,new Vector2(240,380),new Color(.03f,.07f,.12f,.8f));
            listPanel.anchoredPosition=new Vector2(-120,-15);
            listPanel.gameObject.AddComponent<RectMask2D>();
            var content=Panel("Area List Content",listPanel,new Vector2(230,0),Color.clear);
            content.anchorMin=new Vector2(0,1);content.anchorMax=new Vector2(1,1);content.pivot=new Vector2(.5f,1);
            content.anchoredPosition=Vector2.zero;
            var layout=content.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.padding=new RectOffset(6,6,4,6);layout.spacing=6;
            layout.childAlignment=TextAnchor.UpperCenter;
            layout.childControlWidth=true;layout.childControlHeight=false;
            layout.childForceExpandWidth=true;layout.childForceExpandHeight=false;
            content.gameObject.AddComponent<ContentSizeFitter>().verticalFit=ContentSizeFitter.FitMode.PreferredSize;
            var scroll=listPanel.gameObject.AddComponent<ScrollRect>();
            scroll.viewport=listPanel;scroll.content=content;scroll.horizontal=false;scroll.vertical=true;
            scroll.movementType=ScrollRect.MovementType.Clamped;scroll.scrollSensitivity=28;
            var areaDetails=Panel("Area Detail",areaPanel,new Vector2(210,380),new Color(.03f,.07f,.12f,.8f));
            areaDetails.anchoredPosition=new Vector2(125,-15);
            var detailText=Label(areaDetails,"选择左侧卡牌查看完整效果",Vector2.zero,new Vector2(190,360),14);
            detailText.alignment=TextAnchor.UpperLeft;detailText.horizontalOverflow=HorizontalWrapMode.Wrap;
            detailText.verticalOverflow=VerticalWrapMode.Truncate;
            foreach(var card in cards)
            {
                var captured=card;
                var row=Panel("Area Row "+card.Sequence,content,new Vector2(0,60),new Color(.06f,.14f,.2f,.95f));
                row.anchorMin=new Vector2(0,1);row.anchorMax=new Vector2(1,1);row.pivot=new Vector2(.5f,1);
                row.sizeDelta=new Vector2(0,60);
                var button=row.gameObject.AddComponent<Button>();
                button.onClick.AddListener(()=>ShowAreaDetail(detailText,captured));
                var rowLabel=Label(row,card.CardCode==0?"未知里侧卡":NameOf(card.CardCode),Vector2.zero,new Vector2(0,56),16);
                Stretch(rowLabel.rectTransform,12,4);
                rowLabel.horizontalOverflow=HorizontalWrapMode.Overflow;
            }
            if(cards.Count==0) Label(listPanel,"该区域目前没有卡片",Vector2.zero,new Vector2(220,50),15);
            var close=Panel("Close Area",areaPanel,new Vector2(160,60),new Color(.12f,.4f,.5f,.98f));
            close.anchoredPosition=new Vector2(0,-200);
            close.gameObject.AddComponent<Button>().onClick.AddListener(()=>{if(areaPanel!=null){Destroy(areaPanel.gameObject);areaPanel=null;}});
            Label(close,"关闭",Vector2.zero,new Vector2(150,56),16);
        }
        private void ShowAreaDetail(Text target, DuelCardState card)
        {
            if (target == null) return;
            if (card.CardCode == 0)
            {
                target.text = "未知里侧卡";
                return;
            }
            bool known = catalog.TryGetValue(card.CardCode, out var original);
            string name = known ? original.Name : "卡片 " + card.CardCode;
            string type = known ? CardTypeName(original.Type) : "未知类型";
            string stats = known ? "ATK " + card.Attack + " / DEF " + card.Defense : "";
            target.text = name + "\n" + type + "\n" + stats + "\n\n" + (known ? original.Description : "");
        }
        private static string CardTypeName(long type)
        {
            if ((type & 0x2) != 0) return (type & 0x10000) != 0 ? "速攻魔法" : "魔法";
            if ((type & 0x4) != 0) return (type & 0x20000) != 0 ? "反击陷阱" : "陷阱";
            if ((type & 0x2000) != 0) return "融合怪兽";
            if ((type & 0x800000) != 0) return "同调怪兽";
            if ((type & 0x4000000) != 0) return "连接怪兽";
            return "怪兽";
        }
        private void RefreshDetails()
        {
            if (details == null || snapshot == null || hoveredPlayer < 0) return;
            var card = snapshot.Cards.FirstOrDefault(c => c.Controller == hoveredPlayer && c.Location == hoveredLocation && c.Sequence == hoveredSequence);
            if (card == null) { ClearHover(); return; }
            detailPanel.gameObject.SetActive(true);
            if (card.CardCode == 0 || (card.Controller != viewer && (card.Position & 0xA) != 0))
            { details.text = "未知里侧卡"; return; }
            bool known = catalog.TryGetValue(card.CardCode, out var original);
            string name = known ? original.Name : "卡片 " + card.CardCode;
            string description = known ? original.Description : "";
            string attack = ColorStat(card.Attack, known ? (int?)original.Attack : null);
            string defense = ColorStat(card.Defense, known ? (int?)original.Defense : null);
            details.text = name + "\nATK " + attack + "  /  DEF " + defense + "\n" + description;
        }
        private static string ColorStat(int value, int? original)
        {
            if (!original.HasValue || value == original.Value) return value.ToString();
            return "<color=" + (value > original.Value ? "#75EF8A" : "#FF7777") + ">" + value + "</color>";
        }
        private static int PhaseIndex(ushort phase)
        {
            if (phase == 1) return 0; if (phase == 2) return 1; if (phase == 4) return 2;
            if ((phase & 0xF8) != 0) return 3; if (phase == 0x100) return 4; if (phase == 0x200) return 5; return -1;
        }
        private void RenderLife()
        {
            if (lpText[0] == null) return;
            for (int p = 0; p < 2; p++)
            {
                lpText[p].text = (p == viewer ? "己方 LP " : "对手 LP ") + Mathf.RoundToInt(displayed[p]);
                lpFill[p].fillAmount = Mathf.Clamp01(displayed[p] / Mathf.Max(8000, life[p]));
            }
        }
        private void EnsureUi()
        {
            if (canvas != null) return;
            font = UiFontProvider.Create(24);
            white = Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, 1, 1), new Vector2(.5f, .5f));
            var root = new GameObject("Duel HUD Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster)); root.transform.SetParent(transform, false);
            root.AddComponent<SafeAreaFitter>();
            canvas = root.GetComponent<RectTransform>(); var c = root.GetComponent<Canvas>(); c.renderMode = RenderMode.ScreenSpaceOverlay; c.sortingOrder = 2;
            var scaler = root.GetComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; scaler.referenceResolution = new Vector2(1024, 576);
            scaler.matchWidthOrHeight = 0.5f;
            if (EventSystem.current == null) new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
            for (int p = 0; p < 2; p++)
            {
                var panel = Panel("Life " + p, canvas, new Vector2(250, 48), new Color(.04f, .07f, .12f, .9f));
                panel.anchorMin = panel.anchorMax = p == viewer ? new Vector2(0,0) : new Vector2(0,1);
                panel.pivot = p == viewer ? Vector2.zero : new Vector2(0,1);
                panel.sizeDelta = new Vector2(240, 48);
                panel.anchoredPosition = p == viewer ? new Vector2(20,20) : new Vector2(20,-20);
                var bar = Panel("Bar", panel, new Vector2(220, 30), new Color(.1f, .58f, .75f, 1));
                var image = bar.GetComponent<Image>(); image.sprite = white; image.type = Image.Type.Filled; image.fillMethod = Image.FillMethod.Horizontal; image.raycastTarget = false; lpFill[p] = image;
                lpText[p] = Label(panel, "", Vector2.zero, new Vector2(220, 34), 16);
            }
            var phase = Panel("Phase Bar", canvas, new Vector2(360, 46), new Color(.04f, .07f, .12f, .85f));
            phase.anchorMin = phase.anchorMax = new Vector2(.5f, 1); phase.anchoredPosition = new Vector2(0, -145);
            var names = new[] { "DP", "SP", "MP1", "BP", "MP2", "EP" };
            for (int i = 0; i < 6; i++) phaseText[i] = Label(phase, names[i], new Vector2((i - 2.5f) * 56, 0), new Vector2(52, 40), 16);
            turn = Label(canvas, "", new Vector2(0, -190), new Vector2(260, 34), 15);
            turn.rectTransform.anchorMin = turn.rectTransform.anchorMax = new Vector2(.5f, 1);
            detailPanel = Panel("Card Details", canvas, new Vector2(250, 190), new Color(.04f, .07f, .12f, .94f));
            detailPanel.anchorMin = detailPanel.anchorMax = Vector2.zero; detailPanel.pivot = Vector2.zero;
            detailPanel.sizeDelta = new Vector2(250, 190); detailPanel.anchoredPosition = new Vector2(20, 84);
            details = Label(detailPanel, "", Vector2.zero, new Vector2(220, 150), 14); details.alignment = TextAnchor.UpperLeft; details.supportRichText = true;
            var close = Panel("Close Details", detailPanel, new Vector2(60, 60), new Color(.28f, .12f, .14f, .98f));
            close.anchorMin = close.anchorMax = Vector2.one;
            close.anchoredPosition = new Vector2(-32, -32);
            close.GetComponent<Image>().raycastTarget = true;
            close.gameObject.AddComponent<Button>().onClick.AddListener(ClearHover);
            Label(close, "×", Vector2.zero, new Vector2(50, 50), 20);
            detailPanel.gameObject.SetActive(false);
        }
        private RectTransform Panel(string name, Transform parent, Vector2 size, Color color)
        {
            var obj = new GameObject(name, typeof(RectTransform), typeof(Image)); obj.transform.SetParent(parent, false);
            var rect = obj.GetComponent<RectTransform>(); rect.sizeDelta = size; var image = obj.GetComponent<Image>(); image.color = color; image.raycastTarget = false; return rect;
        }
        private Text Label(Transform parent, string value, Vector2 position, Vector2 size, int fontSize)
        {
            var obj = new GameObject("Label", typeof(RectTransform), typeof(Text)); obj.transform.SetParent(parent, false);
            var text = obj.GetComponent<Text>(); text.font = font; text.text = value; text.fontSize = fontSize; text.alignment = TextAnchor.MiddleCenter; text.raycastTarget = false;
            text.rectTransform.anchoredPosition = position; text.rectTransform.sizeDelta = size; return text;
        }

        private static void Stretch(RectTransform rect,float horizontalPadding,float verticalPadding)
        {
            rect.anchorMin=Vector2.zero;
            rect.anchorMax=Vector2.one;
            rect.pivot=new Vector2(.5f,.5f);
            rect.offsetMin=new Vector2(horizontalPadding,verticalPadding);
            rect.offsetMax=new Vector2(-horizontalPadding,-verticalPadding);
        }
    }
}
