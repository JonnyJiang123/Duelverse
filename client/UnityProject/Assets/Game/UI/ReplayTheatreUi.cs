using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Duelverse.EngineAdapter;
using Duelverse.Protocol;
using Duelverse.Presentation;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace Duelverse.UI
{
    /// <summary>Lobby replay theatre with deterministic stepping, pause, speed and camera mode controls.</summary>
    public sealed class ReplayTheatreUi : MonoBehaviour
    {
        private readonly List<GameObject> replayButtons = new List<GameObject>();
        private Font font;
        private RectTransform canvas;
        private RectTransform listPanel;
        private RectTransform replayListContent;
        private Text title;
        private Text stateText;
        private Text status;
        private Func<IDuelEngineAdapter> createAdapter;
        private Action closed;
        private Action<string> openArena;
        private Func<uint,string> cardName;
        private string replayDirectory;
        private ReplayPlaybackAdapter playback;
        private DuelReplay replay;
        private Coroutine playingRoutine;
        private int eventCount;
        private string loadedPath;
        private Button enterReplayButton;

        public bool Ready { get; private set; }
        public bool IsPlaying => playingRoutine!=null;
        public bool IsComplete => playback?.IsComplete??false;
        public bool IsPaused => playback?.IsPaused??false;
        public float PlaybackSpeed => playback?.PlaybackSpeed??1f;
        public bool FreeCameraEnabled => playback?.FreeCameraEnabled??false;
        public string LoadedReplayId => replay?.DuelId??"";
        public int VisibleReplayCount => replayButtons.Count;
        public int ResponseIndex => playback?.ResponseIndex??0;
        public int ResponseCount => playback?.ResponseCount??0;
        public DuelReplaySnapshot LastSnapshot => playback?.LastSnapshot;
        public int LoadedStepCount => replay?.Steps.Count??0;

        public void Bind(string directory,Func<IDuelEngineAdapter> adapterFactory,Action onClosed,Action<string> onOpenArena=null,Func<uint,string> nameLookup=null)
        {
            if(string.IsNullOrWhiteSpace(directory))throw new ArgumentException("A replay directory is required.",nameof(directory));
            replayDirectory=directory;
            createAdapter=adapterFactory ?? throw new ArgumentNullException(nameof(adapterFactory));
            closed=onClosed;
            openArena=onOpenArena;
            cardName=nameLookup;
            BuildUi();
            RefreshReplayList(replayDirectory);
            Ready=true;
        }

        public bool LoadReplay(string path)
        {
            StopPlayback();
            try
            {
                replay=DuelReplayCodec.Load(path);
                loadedPath=path;
                playback=new ReplayPlaybackAdapter(replay,createAdapter);
                playback.OnEventsProduced+=events=>{eventCount+=events.Count;UpdateState();};
                playback.Begin();
                title.text=replay.DuelId+"\n"+replay.CreatedAtUtc;
                status.text="回放已载入 · 响应 "+replay.Steps.Count;
                UpdateState();UpdateEnterButton();return true;
            }
            catch(Exception exception)
            {
                status.text="无法读取回放："+exception.Message;
                replay=null;playback=null;loadedPath=null;UpdateEnterButton();return false;
            }
        }

        public void StartPlayback()
        {
            if(playback==null || playback.IsComplete)return;
            if(playback.IsPaused)playback.Resume();
            if(playingRoutine==null)playingRoutine=StartCoroutine(PlayLoop());
        }

        public void TogglePause()
        {
            if(playback==null)return;
            if(playback.IsPaused){playback.Resume();status.text="回放继续";}
            else{playback.Pause();status.text="回放已暂停";}
        }

        public void SetSpeed(float speed)
        {
            if(playback==null)return;
            playback.SetSpeed(speed);
            status.text="回放速度 "+playback.PlaybackSpeed.ToString("0.0")+"x";
        }

        public void CycleSpeed()
        {
            float current=PlaybackSpeed;
            SetSpeed(current<.75f?1f:current<1.5f?2f:current<3f?4f:.5f);
        }

        public bool ToggleFreeCamera()
        {
            if(playback==null)return false;
            bool enabled=playback.ToggleFreeCamera();
            status.text=enabled?"自由摄影机：开":"自由摄影机：关";
            return enabled;
        }

        public void Close()
        {
            StopPlayback();
            closed?.Invoke();
            Destroy(gameObject);
        }

        private IEnumerator PlayLoop()
        {
            while(playback!=null && !playback.IsComplete)
            {
                if(!playback.IsPaused)
                {
                    playback.AdvanceOneResponse();
                    UpdateState();
                }
                yield return new WaitForSecondsRealtime(.18f/playback.PlaybackSpeed);
            }
            playingRoutine=null;
            status.text=IsComplete?"回放完成":"回放停止";
        }

        private void RefreshReplayList(string directory)
        {
            foreach(var button in replayButtons)if(button!=null)Destroy(button);
            replayButtons.Clear();
            if(!Directory.Exists(directory))
            {
                status.text="暂无回放";loadedPath=null;UpdateEnterButton();return;
            }
            string newest=null;
            foreach(string path in Directory.GetFiles(directory,"*.dvr").OrderByDescending(File.GetLastWriteTimeUtc).Take(6))
            {
                if(newest==null)newest=path;
                try
                {
                    var summary=DuelReplayCodec.Load(path);
                    string label=(string.IsNullOrWhiteSpace(summary.DuelId)?Path.GetFileNameWithoutExtension(path):summary.DuelId)
                        +"\n"+(summary.Winner==0?"红方胜":summary.Winner==1?"蓝方胜":"平局")+" · "+summary.Steps.Count+" 决策";
                    string captured=path;
                    Button(replayListContent,label,Vector2.zero,new Vector2(210,64),()=>LoadReplay(captured));
                }
                catch(Exception exception){Debug.LogWarning("Skipping invalid replay "+path+": "+exception.Message);}
            }
            if(newest!=null)LoadReplay(newest);
            else
            {
                status.text="暂无回放";loadedPath=null;UpdateEnterButton();
            }
        }

        private void UpdateState()
        {
            if(stateText==null)return;
            if(playback==null || playback.LastSnapshot==null){stateText.text="请选择一局回放";return;}
            var snapshot=playback.LastSnapshot;
            int hand0=snapshot.Cards.Count(card=>card.Controller==0 && card.Location==2);
            int hand1=snapshot.Cards.Count(card=>card.Controller==1 && card.Location==2);
            string field=string.Join("\n",snapshot.Cards.Where(IsPublicField).Take(12)
                .Select(card=>$"P{card.Controller} · {NameOf(card.CardCode)} · ATK {card.Attack}/{card.Defense}"));
            stateText.text=$"回合 {snapshot.TurnNumber} · 玩家 {snapshot.TurnPlayer}\n"
                +$"LP  红 {snapshot.LifePoints[0]}   蓝 {snapshot.LifePoints[1]}\n"
                +$"DECK  红 {snapshot.DeckCounts[0]}   蓝 {snapshot.DeckCounts[1]}\n"
                +$"HAND  红 {hand0}   蓝 {hand1}\n\n公开场面\n{(field.Length==0?"等待抽卡与召唤":"")}\n{field}";
            status.text=$"响应 {playback.ResponseIndex}/{playback.ResponseCount} · 事件 {eventCount}"
                +" · "+(playback.IsPaused?"暂停":playback.IsComplete?"完成":playback.PlaybackSpeed+"x");
        }

        private static bool IsPublicField(Duelverse.Core.DuelCardState card)
            =>card.Location==4 || card.Location==8 || card.Location==64;

        private void BuildUi()
        {
            if(EventSystem.current==null)new GameObject("EventSystem",typeof(EventSystem),typeof(InputSystemUIInputModule));
            font=UiFontProvider.Create(24);
            var root=new GameObject("Replay Theatre Canvas",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler),typeof(GraphicRaycaster));
            root.transform.SetParent(transform,false);
            root.AddComponent<SafeAreaFitter>();
            canvas=root.GetComponent<RectTransform>();var component=root.GetComponent<Canvas>();
            component.renderMode=RenderMode.ScreenSpaceOverlay;component.sortingOrder=65;
            var scaler=root.GetComponent<CanvasScaler>();scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution=new Vector2(1024,576);
            scaler.matchWidthOrHeight = 0.5f;
            var background=Panel("Background",canvas,new Vector2(900,480),Vector2.zero,new Color(.018f,.035f,.065f,.985f));
            Label(background,"决斗回放剧场",new Vector2(-300,195),26,new Vector2(420,50),TextAnchor.MiddleLeft);
            Button(background,"返回大厅",new Vector2(350,195),new Vector2(160,60),Close);
            listPanel=Panel("Replay List",background,new Vector2(240,400),new Vector2(-320,-5),new Color(.04f,.09f,.13f,.99f));
            Label(listPanel,"最近回放",new Vector2(0,170),17,new Vector2(210,40),TextAnchor.MiddleLeft);
            var listViewportObject=new GameObject("Replay List Viewport",typeof(RectTransform),typeof(Image),typeof(RectMask2D));
            listViewportObject.transform.SetParent(listPanel,false);
            var listViewport=listViewportObject.GetComponent<RectTransform>();
            listViewport.anchorMin=new Vector2(.5f,1);listViewport.anchorMax=new Vector2(.5f,1);listViewport.pivot=new Vector2(.5f,1);
            listViewport.sizeDelta=new Vector2(210,320);listViewport.anchoredPosition=new Vector2(0,-45);
            listViewportObject.GetComponent<Image>().color=new Color(0,0,0,0.01f);
            var listContentObject=new GameObject("Replay List Content",typeof(RectTransform));
            listContentObject.transform.SetParent(listViewport,false);
            replayListContent=listContentObject.GetComponent<RectTransform>();
            replayListContent.anchorMin=new Vector2(0,1);replayListContent.anchorMax=new Vector2(1,1);
            replayListContent.pivot=new Vector2(.5f,1);replayListContent.sizeDelta=Vector2.zero;replayListContent.anchoredPosition=Vector2.zero;
            var listLayout=listContentObject.AddComponent<VerticalLayoutGroup>();
            listLayout.padding=new RectOffset(2,2,0,4);listLayout.spacing=4;
            listLayout.childControlWidth=true;listLayout.childControlHeight=false;
            listLayout.childForceExpandWidth=true;listLayout.childForceExpandHeight=false;
            listContentObject.AddComponent<ContentSizeFitter>().verticalFit=ContentSizeFitter.FitMode.PreferredSize;
            var listScroll=listViewportObject.AddComponent<ScrollRect>();
            listScroll.viewport=listViewport;listScroll.content=replayListContent;listScroll.horizontal=false;
            listScroll.vertical=true;listScroll.movementType=ScrollRect.MovementType.Clamped;listScroll.scrollSensitivity=24;
            var content=Panel("Authoritative State",background,new Vector2(400,400),new Vector2(5,-5),new Color(.025f,.055f,.09f,.99f));
            title=Label(content,"请选择一局回放",new Vector2(0,165),16,new Vector2(380,50),TextAnchor.MiddleLeft);
            stateText=Label(content,"",new Vector2(0,10),12,new Vector2(380,280),TextAnchor.UpperLeft);
            status=Label(content,"0.5x / 1x / 2x / 4x",new Vector2(0,-180),11,new Vector2(380,24),TextAnchor.MiddleCenter);
            var controls=Panel("Controls",background,new Vector2(220,400),new Vector2(320,-5),new Color(.04f,.09f,.13f,.99f));
            Button(controls,"播放",new Vector2(0,160),new Vector2(200,60),StartPlayback);
            Button(controls,"暂停 / 继续",new Vector2(0,96),new Vector2(200,60),TogglePause);
            Button(controls,"切换速度",new Vector2(0,32),new Vector2(200,60),CycleSpeed);
            Button(controls,"自由摄影机",new Vector2(0,-32),new Vector2(200,60),()=>ToggleFreeCamera());
            Button(controls,"回到初始状态",new Vector2(0,-96),new Vector2(200,60),ReloadCurrent);
            enterReplayButton=Button(controls,"进入 3D 回放",new Vector2(0,-160),new Vector2(200,60),OpenArena);
            enterReplayButton.interactable=false;
        }

        private string NameOf(uint code)
        {
            if(code==0)return "隐藏";
            if(cardName!=null)
            {
                string name=cardName(code);
                if(!string.IsNullOrWhiteSpace(name))return name;
            }
            return "未知卡";
        }

        private void OpenArena()
        {
            if(string.IsNullOrWhiteSpace(loadedPath) || !File.Exists(loadedPath))
            {
                status.text="暂无回放";
                return;
            }
            openArena?.Invoke(loadedPath);
        }

        private void UpdateEnterButton()
        {
            if(enterReplayButton!=null)enterReplayButton.interactable=!string.IsNullOrWhiteSpace(loadedPath);
        }

        private void ReloadCurrent()
        {
            if(replay==null)return;
            string id=replay.DuelId;
            string path=Directory.GetFiles(replayDirectory,"*.dvr")
                .FirstOrDefault(file=>{try{return DuelReplayCodec.Load(file).DuelId==id;}catch{return false;}});
            if(path!=null)LoadReplay(path);
        }

        private void StopPlayback()
        {
            if(playingRoutine!=null){StopCoroutine(playingRoutine);playingRoutine=null;}
            if(playback!=null)playback.Dispose();
            playback=null;replay=null;eventCount=0;
        }

        private RectTransform Panel(string name,Transform parent,Vector2 size,Vector2 position,Color color)
        {
            var obj=new GameObject(name,typeof(RectTransform),typeof(Image));obj.transform.SetParent(parent,false);
            var rect=obj.GetComponent<RectTransform>();rect.sizeDelta=size;rect.anchoredPosition=position;
            obj.GetComponent<Image>().color=color;return rect;
        }
        private Text Label(Transform parent,string value,Vector2 position,int size,Vector2 dimensions,TextAnchor alignment)
        {
            var obj=new GameObject("Label",typeof(RectTransform),typeof(Text));obj.transform.SetParent(parent,false);
            var text=obj.GetComponent<Text>();text.font=font;text.text=value;text.fontSize=size;text.alignment=alignment;
            text.color=new Color(.92f,.97f,1f);text.raycastTarget=false;text.horizontalOverflow=HorizontalWrapMode.Wrap;
            text.rectTransform.anchoredPosition=position;text.rectTransform.sizeDelta=dimensions;return text;
        }
        private Button Button(Transform parent,string value,Vector2 position,Vector2 size,Action action)
        {
            var rect=Panel(value,parent,size,position,new Color(.08f,.31f,.43f,.98f));
            var button=rect.gameObject.AddComponent<Button>();
            button.onClick.AddListener(()=>action());
            Label(rect,value,Vector2.zero,14,size-new Vector2(10,6),TextAnchor.MiddleCenter);
            if(parent==replayListContent)replayButtons.Add(rect.gameObject);
            return button;
        }

        private void OnDestroy()
        {
            StopPlayback();
        }
    }
}
