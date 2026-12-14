using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Duelverse.Core;
using Duelverse.Presentation;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace Duelverse.UI
{
    /// <summary>Runtime P4 deck builder backed by the same validated deck repository used by the lobby.</summary>
    public sealed class DeckBuilderUi : MonoBehaviour
    {
        private readonly Dictionary<(DeckSection,uint),int> entries = new Dictionary<(DeckSection,uint),int>();
        private readonly Dictionary<uint,SqliteCard> cards = new Dictionary<uint,SqliteCard>();
        private readonly Dictionary<uint,int> tiers = new Dictionary<uint,int>();
        private readonly Dictionary<DeckSection,RectTransform> deckContents = new Dictionary<DeckSection,RectTransform>();
        private readonly Dictionary<DeckSection,Text> deckSummaries = new Dictionary<DeckSection,Text>();
        private readonly List<GameObject> catalogTiles = new List<GameObject>();
        private Font font;
        private RectTransform canvas;
        private RectTransform catalogGrid;
        private InputField nameField;
        private InputField searchField;
        private Text status;
        private Button attributeButton, kindButton, tierButton;
        private int attributeMask, cardKind=1, tier, page;
        private string deckId, deckName="我的卡组";
        private string databasePath, decksPath;
        private Action<DuelDeckDefinition> saved;
        private Action closed;
        private RectTransform rowActionPanel;

        public string DeckId => deckId;
        public string DeckName => deckName;
        public int MainCount => Count(DeckSection.Main);
        public int ExtraCount => Count(DeckSection.Extra);
        public int SideCount => Count(DeckSection.Side);
        public int FilteredCardCount => Filtered().Count;

        public void Bind(IReadOnlyList<SqliteCard> cardCatalog,IReadOnlyDictionary<uint,int> visualTiers,
            string duelverseDatabase,string decksDirectory,DuelDeckDefinition initial,Action<DuelDeckDefinition> onSaved,Action onClosed)
        {
            if(cardCatalog==null || visualTiers==null) throw new ArgumentNullException("Deck builder catalog");
            databasePath=duelverseDatabase ?? throw new ArgumentNullException(nameof(duelverseDatabase));
            decksPath=decksDirectory ?? throw new ArgumentNullException(nameof(decksDirectory));
            saved=onSaved; closed=onClosed;
            foreach(var card in cardCatalog) cards[(uint)card.Id]=card;
            foreach(var pair in visualTiers) tiers[pair.Key]=pair.Value;
            if(initial!=null)
            {
                deckId=initial.DeckId; deckName=initial.Name;
                foreach(var entry in initial.Cards) entries[(entry.Section,entry.CardId)]=entry.Quantity;
            }
            else deckId=NewDeckId();
            BuildUi(); RefreshDeckPanels(); RefreshCatalog();
        }

        public bool TryAdd(uint cardId,DeckSection section,out string message)
        {
            if(!cards.TryGetValue(cardId,out var card)) {message="未知卡牌";return false;}
            bool extra=DeckRules.IsExtraDeck((uint)card.Type);
            if(extra && section!=DeckSection.Extra) {message="额外卡组卡只能放入额外卡组";return false;}
            if(!extra && section==DeckSection.Extra) {message="主卡组卡不能放入额外卡组";return false;}
            int total=entries.Where(pair=>pair.Key.Item2==cardId).Sum(pair=>pair.Value);
            if(total>=DeckRules.SameNameLimit) {message=card.Name+" 已达同名 3 张上限";return false;}
            if(section==DeckSection.Main && Count(section)>=DeckRules.MainDeckSize) {message="主卡组已满 20 张";return false;}
            if(section==DeckSection.Extra && Count(section)>=DeckRules.ExtraDeckLimit) {message="额外卡组已满 15 张";return false;}
            if(section==DeckSection.Side && Count(section)>=DeckRules.SideDeckLimit) {message="副卡组已满 15 张";return false;}
            var key=(section,cardId); entries[key]=entries.TryGetValue(key,out int copy)?copy+1:1;
            message=card.Name+" +1"; RefreshDeckPanels(); return true;
        }

        public bool TryRemove(uint cardId,DeckSection section,out string message)
        {
            var key=(section,cardId);
            if(!entries.TryGetValue(key,out int copy) || copy<=0) {message="卡组中没有这张卡";return false;}
            if(copy==1) entries.Remove(key); else entries[key]=copy-1;
            message="已移除 "+(cards.TryGetValue(cardId,out var card)?card.Name:cardId.ToString()); RefreshDeckPanels(); return true;
        }

        public void SetFilters(string name,uint attribute,int kind,int visualTier)
        {
            attributeMask=checked((int)attribute); cardKind=kind; tier=visualTier;
            if(searchField!=null) searchField.SetTextWithoutNotify(name ?? "");
            page=0; RefreshFilterLabels(); RefreshCatalog();
        }

        public DuelDeckDefinition CreateDefinition()=>new DuelDeckDefinition(deckId,deckName,"MR5",DateTimeOffset.UtcNow.ToString("O"),
            entries.OrderBy(pair=>pair.Key.Item1).ThenBy(pair=>pair.Key.Item2)
                .Select(pair=>new DeckCardEntry(pair.Key.Item1,pair.Key.Item2,pair.Value)));

        public bool Save(out string message)
        {
            deckName=nameField==null || string.IsNullOrWhiteSpace(nameField.text)?"我的卡组":nameField.text.Trim();
            var definition=CreateDefinition();
            var validation=DeckRules.Validate(definition,cards);
            if(!validation.IsValid) {message=string.Join("\n",validation.Errors);ShowStatus(message);return false;}
            try
            {
                using(var repository=new DeckRepository(databasePath)) repository.SaveDeck(definition,cards);
                DeckRepository.ExportYdk(definition,Path.Combine(decksPath,deckId+".ydk"));
                message="已保存 "+definition.Name+"（主 "+definition.Count(DeckSection.Main)+" / 额外 "+definition.Count(DeckSection.Extra)+"）";
                ShowStatus(message); saved?.Invoke(definition); return true;
            }
            catch(Exception exception) {message="保存失败："+exception.Message;ShowStatus(message);return false;}
        }

        public void ShowStatus(string message)
        {
            if(status!=null) status.text=message ?? "";
        }

        private void BuildUi()
        {
            font=UiFontProvider.Create(24);
            if(EventSystem.current==null) new GameObject("Deck Builder EventSystem",typeof(EventSystem),typeof(InputSystemUIInputModule));
            var root=new GameObject("Deck Builder",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler),typeof(GraphicRaycaster));
            root.transform.SetParent(transform,false); canvas=root.GetComponent<RectTransform>();
            root.AddComponent<SafeAreaFitter>();
            var component=root.GetComponent<Canvas>(); component.renderMode=RenderMode.ScreenSpaceOverlay; component.sortingOrder=70;
            var scaler=root.GetComponent<CanvasScaler>(); scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize; scaler.referenceResolution=new Vector2(1024,576);
            scaler.matchWidthOrHeight = 0.5f;
            var background=Panel("Background",canvas,new Vector2(850,470),Vector2.zero,new Color(.025f,.045f,.075f,.99f));
            Label(background,"卡组构筑器",new Vector2(-350,200),22,new Vector2(150,50),TextAnchor.MiddleLeft);
            nameField=Input(background,new Vector2(-200,200),new Vector2(150,60),"卡组名称",deckName);
            nameField.onValueChanged.AddListener(value=>deckName=value);
            Button(background,"新卡组",new Vector2(-70,200),new Vector2(100,60),NewDeck);
            Button(background,"保存并导出 YDK",new Vector2(90,200),new Vector2(200,60),()=>Save(out _));
            Button(background,"关闭",new Vector2(300,200),new Vector2(80,60),Close);

            var catalogPanel=Panel("Catalog",background,new Vector2(420,440),new Vector2(-215,-5),new Color(.05f,.09f,.14f,.98f));
            searchField=Input(catalogPanel,new Vector2(-140,175),new Vector2(130,60),"按卡名筛选","");
            searchField.onValueChanged.AddListener(_=>{page=0;RefreshCatalog();});
            attributeButton=Button(catalogPanel,"属性：全部",new Vector2(-20,175),new Vector2(78,60),()=>{CycleAttribute();RefreshCatalog();});
            kindButton=Button(catalogPanel,"类型：怪兽",new Vector2(74,175),new Vector2(78,60),()=>{CycleKind();RefreshCatalog();});
            tierButton=Button(catalogPanel,"3D：全部",new Vector2(167,175),new Vector2(76,60),()=>{CycleTier();RefreshCatalog();});
            RefreshFilterLabels();
            catalogGrid=Panel("Card Grid",catalogPanel,new Vector2(410,250),new Vector2(0,-20),Color.clear);
            Button(catalogPanel,"上一页",new Vector2(-80,-190),new Vector2(140,60),()=>{page=Mathf.Max(0,page-1);RefreshCatalog();});
            Button(catalogPanel,"下一页",new Vector2(80,-190),new Vector2(140,60),()=>{page=Mathf.Min(Mathf.Max(0,PageCount()-1),page+1);RefreshCatalog();});

            BuildDeckPanel(background,DeckSection.Main,"主卡组",new Vector2(65,-10));
            BuildDeckPanel(background,DeckSection.Extra,"额外卡组",new Vector2(205,-10));
            BuildDeckPanel(background,DeckSection.Side,"副卡组",new Vector2(345,-10));
            status=Label(background,"",new Vector2(-210,-212),11,new Vector2(400,40),TextAnchor.MiddleLeft);
            Label(background,"拖拽卡牌到右侧区域，或点击 + / −。主卡组 20 张，同名最多 3 张。",
                new Vector2(210,-212),10,new Vector2(400,40),TextAnchor.MiddleLeft);
        }

        private void BuildDeckPanel(RectTransform parent,DeckSection section,string title,Vector2 position)
        {
            var panel=Panel(section.ToString(),parent,new Vector2(130,400),position,new Color(.055f,.115f,.16f,.98f));
            var zone=panel.gameObject.AddComponent<DeckDropZone>(); zone.Configure(this,section);
            deckSummaries[section]=Label(panel,title,new Vector2(0,178),12,new Vector2(120,30),TextAnchor.MiddleCenter);
            var viewport=Panel("Viewport",panel,new Vector2(120,240),new Vector2(0,0),Color.clear);
            viewport.gameObject.AddComponent<RectMask2D>();
            var content=Panel("Content",viewport,new Vector2(120,240),Vector2.zero,Color.clear);
            content.anchorMin=new Vector2(.5f,1);content.anchorMax=new Vector2(.5f,1);content.pivot=new Vector2(.5f,1);
            content.anchoredPosition=Vector2.zero;
            var scroll=viewport.gameObject.AddComponent<ScrollRect>();
            scroll.viewport=viewport;scroll.content=content;scroll.horizontal=false;scroll.vertical=true;
            scroll.movementType=ScrollRect.MovementType.Clamped;scroll.scrollSensitivity=26;
            deckContents[section]=content;
            Button(panel,"清空",new Vector2(0,-170),new Vector2(110,60),()=>Clear(section));
        }

        private void RefreshCatalog()
        {
            foreach(var tile in catalogTiles) if(tile!=null) Destroy(tile);
            catalogTiles.Clear();
            var visible=Filtered(); int pages=PageCount(); page=Mathf.Clamp(page,0,Mathf.Max(0,pages-1));
            for(int index=page*8;index<Mathf.Min(visible.Count,(page+1)*8);index++)
            {
                int slot=index-page*8; var card=visible[index]; uint id=(uint)card.Id;
                float x=(slot%2)*205-102, y=94-(slot/2)*64;
                var tile=Panel("Card "+id,catalogGrid,new Vector2(200,60),new Vector2(x,y),new Color(.09f,.18f,.24f,.98f));
                tile.gameObject.AddComponent<DeckCardButton>().Configure(id);
                tile.gameObject.AddComponent<DeckCardDragSource>().Configure(this,id);
                var cardName=Label(tile,card.Name,new Vector2(-25,10),12,new Vector2(130,24),TextAnchor.MiddleLeft);
                cardName.resizeTextForBestFit=true;cardName.resizeTextMinSize=8;cardName.resizeTextMaxSize=12;
                Label(tile,Metadata(card),new Vector2(-25,-10),8,new Vector2(130,20),TextAnchor.MiddleLeft);
                Button(tile,"+",new Vector2(70,0),new Vector2(60,60),()=>{
                    var section=DeckRules.IsExtraDeck((uint)card.Type)?DeckSection.Extra:DeckSection.Main;
                    TryAdd(id,section,out string message); ShowStatus(message);
                });
                catalogTiles.Add(tile.gameObject);
            }
            if(status!=null) status.text=visible.Count==0?"没有符合条件的卡牌":$"第 {page+1}/{Mathf.Max(1,pages)} 页 · {visible.Count} 张";
        }

        private List<SqliteCard> Filtered()
        {
            string query=searchField==null? "":searchField.text.Trim();
            return cards.Values.Where(card=>{
                if(query.Length>0 && card.Name.IndexOf(query,StringComparison.OrdinalIgnoreCase)<0) return false;
                if(attributeMask!=0 && card.Attribute!=attributeMask) return false;
                if(cardKind==1 && (card.Type&0x7)!=0x1) return false;
                if(cardKind==2 && (card.Type&0x2)==0) return false;
                if(cardKind==3 && (card.Type&0x4)==0) return false;
                return tier==0 || tiers.GetValueOrDefault((uint)card.Id,3)==tier;
            }).OrderBy(card=>card.Id).ToList();
        }

        private void RefreshDeckPanels()
        {
            foreach(var pair in deckContents)
            {
                foreach(Transform child in pair.Value) Destroy(child.gameObject);
                var rows=entries.Where(entry=>entry.Key.Item1==pair.Key).OrderBy(entry=>entry.Key.Item2).ToArray();
                var content=pair.Value;
                content.sizeDelta=new Vector2(120,Mathf.Max(240,rows.Length*60+8));
                for(int index=0;index<rows.Length;index++)
                {
                    uint id=rows[index].Key.Item2; DeckSection section=pair.Key;
                    string name=cards.TryGetValue(id,out var card)?card.Name:id.ToString();
                    var row=Panel("Row "+id,content,new Vector2(120,60),new Vector2(0,-index*60),new Color(0,0,0,0));
                    row.anchorMin=new Vector2(0,1);row.anchorMax=new Vector2(1,1);row.pivot=new Vector2(.5f,1);
                    row.sizeDelta=new Vector2(0,60);
                    var rowLabel=Label(row,name+" ×"+rows[index].Value,new Vector2(-30,0),9,new Vector2(54,56),TextAnchor.MiddleLeft);
                    rowLabel.resizeTextForBestFit=true;rowLabel.resizeTextMinSize=7;rowLabel.resizeTextMaxSize=9;
                    Button(row,"−1",new Vector2(30,0),new Vector2(60,60),()=>{TryRemove(id,section,out string message);ShowStatus(message);});
                    row.gameObject.AddComponent<DeckRowTouchActions>().Configure(this,id,section,row);
                }
            }
            UpdateSummary(DeckSection.Main,"主卡组"); UpdateSummary(DeckSection.Extra,"额外卡组"); UpdateSummary(DeckSection.Side,"副卡组");
        }

        private void UpdateSummary(DeckSection section,string title)
            => deckSummaries[section].text=title+"  "+Count(section)+" 张";
        public void ShowRowActions(uint cardId,DeckSection section,RectTransform row)
        {
            if(rowActionPanel!=null){Destroy(rowActionPanel.gameObject);rowActionPanel=null;}
            if(row==null || canvas==null)return;
            rowActionPanel=Panel("Card Actions",canvas,new Vector2(310,60),Vector2.zero,new Color(.03f,.08f,.13f,.99f));
            Vector2 screen=RectTransformUtility.WorldToScreenPoint(null,row.position);
            RectTransformUtility.ScreenPointToLocalPointInRectangle(canvas,screen,null,out Vector2 local);
            rowActionPanel.anchoredPosition=local+new Vector2(0,34);
            Button(rowActionPanel,"−1 移出",new Vector2(-102,0),new Vector2(96,60),()=>{
                TryRemove(cardId,section,out string message);ShowStatus(message);CloseRowActions();
            });
            Button(rowActionPanel,"详情",new Vector2(0,0),new Vector2(96,60),()=>{
                if(cards.TryGetValue(cardId,out var card))ShowStatus(card.Name+" · "+Metadata(card)+"\n"+card.Description);
            });
            Button(rowActionPanel,"+1 复制",new Vector2(102,0),new Vector2(96,60),()=>{
                TryAdd(cardId,section,out string message);ShowStatus(message);CloseRowActions();
            });
        }
        private void CloseRowActions()
        {
            if(rowActionPanel!=null){Destroy(rowActionPanel.gameObject);rowActionPanel=null;}
        }
        private int Count(DeckSection section)=>entries.Where(pair=>pair.Key.Item1==section).Sum(pair=>pair.Value);
        private int PageCount()=>(Filtered().Count+7)/8;
        private string Metadata(SqliteCard card)
            => $"ID {card.Id} · 属性 {AttributeName(card.Attribute)} · 3D T{tiers.GetValueOrDefault((uint)card.Id,3)}";
        private static string AttributeName(long attribute)=>attribute switch{1=>"地",2=>"水",4=>"炎",8=>"风",16=>"光",32=>"暗",64=>"神",_=>"无"};
        private void CycleAttribute(){uint[] values={0,16,32,1,2,4,8,64};int index=Mathf.Max(0,Array.IndexOf(values,checked((uint)attributeMask)));attributeMask=(int)values[(index+1)%values.Length];page=0;RefreshFilterLabels();}
        private void CycleKind(){cardKind=(cardKind+1)%4;page=0;RefreshFilterLabels();}
        private void CycleTier(){tier=(tier+1)%4;page=0;RefreshFilterLabels();}
        private void RefreshFilterLabels()
        {
            string attribute=checked((uint)attributeMask) switch {0=>"全部",16=>"光",32=>"暗",1=>"地",2=>"水",4=>"炎",8=>"风",64=>"神",_=>"其它"};
            string kind=cardKind switch {0=>"全部",1=>"怪兽",2=>"魔法",3=>"陷阱",_=>"全部"};
            string visual=tier==0?"全部":"T"+tier;
            SetButtonLabel(attributeButton,"属性："+attribute);
            SetButtonLabel(kindButton,"类型："+kind);
            SetButtonLabel(tierButton,"3D："+visual);
        }
        private static void SetButtonLabel(Button button,string value)
        {
            if(button==null)return;
            var label=button.GetComponentInChildren<Text>();if(label!=null)label.text=value;
        }
        private void Clear(DeckSection section){foreach(var key in entries.Keys.Where(key=>key.Item1==section).ToArray())entries.Remove(key);RefreshDeckPanels();}

        private void NewDeck()
        {
            entries.Clear(); deckId=NewDeckId(); deckName="我的卡组"; nameField.SetTextWithoutNotify(deckName);
            RefreshDeckPanels(); ShowStatus("已开始新卡组");
        }
        private static string NewDeckId()=>"custom-"+Guid.NewGuid().ToString("N").Substring(0,10);
        public void Close()
        {
            var callback = closed;
            gameObject.SetActive(false);
            Destroy(gameObject);
            entries.Clear();
            cards.Clear();
            tiers.Clear();
            deckContents.Clear();
            deckSummaries.Clear();
            catalogTiles.Clear();
            rowActionPanel = null;
            font = null;
            canvas = null;
            catalogGrid = null;
            nameField = null;
            searchField = null;
            status = null;
            attributeButton = null;
            kindButton = null;
            tierButton = null;
            saved = null;
            closed = null;
            if (callback == null) return;
            var gate = new GameObject("Deck Builder Close Gate");
            gate.AddComponent<DeckBuilderCloseGate>().Initialize(callback);
        }

        private RectTransform Panel(string name,Transform parent,Vector2 size,Vector2 position,Color color)
        {
            var obj=new GameObject(name,typeof(RectTransform),typeof(Image));obj.transform.SetParent(parent,false);
            var rect=obj.GetComponent<RectTransform>();rect.sizeDelta=size;rect.anchoredPosition=position;obj.GetComponent<Image>().color=color;return rect;
        }
        private Text Label(Transform parent,string value,Vector2 position,int size,Vector2 dimensions,TextAnchor alignment)
        {
            var obj=new GameObject("Label",typeof(RectTransform),typeof(Text));obj.transform.SetParent(parent,false);
            var text=obj.GetComponent<Text>();text.font=font;text.text=value;text.fontSize=size;text.alignment=alignment;text.color=Color.white;text.raycastTarget=false;
            text.rectTransform.anchoredPosition=position;text.rectTransform.sizeDelta=dimensions;return text;
        }
        private Button Button(Transform parent,string value,Vector2 position,Vector2 size,Action action)
        {
            var rect=Panel(value,parent,size,position,new Color(.10f,.40f,.50f,.98f));var button=rect.gameObject.AddComponent<Button>();button.onClick.AddListener(()=>action());
            Label(rect,value,Vector2.zero,12,size- new Vector2(6,4),TextAnchor.MiddleCenter);
            return button;
        }
        private InputField Input(Transform parent,Vector2 position,Vector2 size,string placeholder,string value)
        {
            var rect=Panel("Input",parent,size,position,new Color(.90f,.94f,.97f,.98f));var input=rect.gameObject.AddComponent<InputField>();
            var text=Label(rect,value,Vector2.zero,13,size-new Vector2(10,6),TextAnchor.MiddleLeft);text.color=Color.black;text.raycastTarget=false;
            var hint=Label(rect,placeholder,Vector2.zero,12,size-new Vector2(10,6),TextAnchor.MiddleLeft);hint.color=new Color(.25f,.28f,.32f,.7f);hint.raycastTarget=false;
            input.textComponent=text;input.placeholder=hint;input.text=value;input.lineType=InputField.LineType.SingleLine;return input;
        }
    }

    internal sealed class DeckBuilderCloseGate : MonoBehaviour
    {
        private Action callback;

        public void Initialize(Action value)
        {
            callback = value;
            StartCoroutine(InvokeNextFrame());
        }

        private IEnumerator InvokeNextFrame()
        {
            yield return null;
            callback?.Invoke();
            Destroy(gameObject);
        }
    }

    /// <summary>Touch-friendly row action strip; no right-click requirement.</summary>
    public sealed class DeckRowTouchActions : MonoBehaviour, IPointerClickHandler
    {
        private DeckBuilderUi owner;
        private uint cardId;
        private DeckSection section;
        private RectTransform row;
        public void Configure(DeckBuilderUi builder,uint id,DeckSection deckSection,RectTransform rowRect)
        { owner=builder;cardId=id;section=deckSection;row=rowRect; }
        public void OnPointerClick(PointerEventData eventData)
        {
            if(eventData == null || eventData.button != PointerEventData.InputButton.Left) return;
            if(eventData.pointerPress != gameObject) return;
            owner?.ShowRowActions(cardId,section,row);
        }
    }
}
