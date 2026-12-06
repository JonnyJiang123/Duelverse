using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Duelverse.Core;
using Duelverse.Presentation;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace Duelverse.UI
{
    public enum MonsterGalleryAction { Idle, Summon, Ultimate, Hit, Destroy }

    /// <summary>Lobby-only model and presentation laboratory; it never creates or mutates duel state.</summary>
    public sealed class MonsterGalleryUi : MonoBehaviour
    {
        private readonly Dictionary<uint,GameObject> prefabs = new Dictionary<uint,GameObject>();
        private readonly Dictionary<uint,SqliteCard> cards = new Dictionary<uint,SqliteCard>();
        private readonly List<GameObject> socketGuides = new List<GameObject>();
        private PresentationResolver resolver;
        private Action closed;
        private Font font;
        private RectTransform canvas;
        private Transform modelRoot;
        private GameObject currentModel;
        private GameObject target;
        private Animator currentAnimator;
        private Camera galleryCamera;
        private RenderTexture previewTexture;
        private PresentationDirector director;
        private PresentationTemplate lastTemplate;
        private Text title;
        private Text details;
        private Text status;
        private RawImage viewport;
        private ScrollRect monsterListScroll;
        private uint currentCardId;
        private float yaw, pitch = 16, distance = 6.2f;
        private bool socketsVisible;
        private bool allCompleted;
        private int playedUltimateCount;

        public bool Ready { get; private set; }
        public int MonsterCount => prefabs.Count;
        public IReadOnlyList<uint> MonsterIds => prefabs.Keys.OrderBy(id=>id).ToArray();
        public uint CurrentCardId => currentCardId;
        public float CameraYaw => yaw;
        public float CameraPitch => pitch;
        public float CameraDistance => distance;
        public bool SocketsVisible => socketsVisible;
        public int SocketGuideCount => socketGuides.Count;
        public MonsterGalleryAction LastAction { get; private set; }
        public bool IsPlayingAll => playingAll;
        public bool AllUltimatesCompleted => allCompleted;
        public int PlayedUltimateCount => playedUltimateCount;
        public PresentationDirector Director => director;
        private bool playingAll;

        public void Bind(IReadOnlyList<SqliteCard> cardCatalog,IReadOnlyList<MonsterGalleryCatalog.Entry> catalog,
            PresentationResolver presentationResolver,Action onClosed)
        {
            if(cardCatalog==null) throw new ArgumentNullException(nameof(cardCatalog));
            if(catalog==null) throw new ArgumentNullException(nameof(catalog));
            resolver=presentationResolver ?? throw new ArgumentNullException(nameof(presentationResolver));
            closed=onClosed;
            foreach(var card in cardCatalog) cards[checked((uint)card.Id)]=card;
            foreach(var entry in catalog)
                if(entry?.prefab!=null) prefabs[entry.cardCode]=entry.prefab;
            if(prefabs.Count==0) throw new InvalidOperationException("Monster gallery requires at least one authored model.");
            BuildUi();
            BuildStage();
            SelectMonster(MonsterIds[0]);
            Ready=true;
        }

        public void SelectMonster(uint cardId)
        {
            if(!prefabs.TryGetValue(cardId,out var prefab)) throw new ArgumentException("Unknown gallery monster "+cardId,nameof(cardId));
            StopPresentation();
            DestroyCurrentModel();
            currentCardId=cardId;
            currentModel=Instantiate(prefab,modelRoot);
            currentModel.name="Gallery Monster "+cardId;
            MonsterVisualFactory.PreparePreviewModel(currentModel);
            currentModel.transform.localPosition=Vector3.zero;
            currentAnimator=currentModel.GetComponentInChildren<Animator>();
            if(currentAnimator==null) throw new InvalidOperationException("Gallery monster has no Animator: "+cardId);
            currentAnimator.CrossFade("Idle",0f);
            cards.TryGetValue(cardId,out var card);
            string name=card==null?cardId.ToString():card.Name;
            title.text=name+" · "+cardId;
            details.text=card==null?"":$"ATK {card.Attack} / DEF {card.Defense} · {AttributeName(checked((uint)card.Attribute))} · 模型与演出独立预览";
            status.text="待机预览";
            UpdateCamera();
            if(socketsVisible) RebuildSocketGuides();
        }

        public void Rotate(Vector2 delta)
        {
            yaw=(yaw+delta.x*.28f)%360f;
            pitch=Mathf.Clamp(pitch-delta.y*.2f,-12f,72f);
            UpdateCamera();
        }

        public void Zoom(float scrollDelta)
        {
            distance=Mathf.Clamp(distance-scrollDelta*.35f,3.4f,10f);
            UpdateCamera();
        }

        public bool ToggleSockets()
        {
            socketsVisible=!socketsVisible;
            if(socketsVisible) RebuildSocketGuides(); else ClearSocketGuides();
            status.text=socketsVisible?"Socket 辅助线：开":"Socket 辅助线：关";
            return socketsVisible;
        }

        public void SetSpeedMode(PresentationSpeedMode mode)
        {
            director.SetSpeedMode(mode);
            status.text="演出速度："+(mode==PresentationSpeedMode.Instant?"极速":mode==PresentationSpeedMode.Double?"2x":"1x");
        }

        public bool PlayAction(MonsterGalleryAction action)
        {
            if(currentModel==null || currentAnimator==null) return false;
            LastAction=action;
            if(action==MonsterGalleryAction.Idle)
            {
                currentAnimator.CrossFade("Idle",.1f);
                status.text="待机";
                return true;
            }
            if(action==MonsterGalleryAction.Hit || action==MonsterGalleryAction.Destroy)
            {
                currentAnimator.SetTrigger(action==MonsterGalleryAction.Hit?"Hit":"Destroy");
                status.text=action==MonsterGalleryAction.Hit?"受击":"破坏";
                return true;
            }
            var kind=action==MonsterGalleryAction.Summon?PresentationEventKind.Summon:PresentationEventKind.AttackCommitImpact;
            uint attribute=cards.TryGetValue(currentCardId,out var card)?(uint)card.Attribute:0;
            lastTemplate=resolver.Resolve(new PresentationEvent(kind,currentCardId,default),attribute);
            if(lastTemplate==null)
            {
                status.text="没有可用的演出模板";
                return false;
            }
            director.Play(lastTemplate,new PresentationContext(currentModel.transform,target.transform,galleryCamera));
            status.text=action==MonsterGalleryAction.Summon?"召唤演出":"必杀演出 · "+lastTemplate.id;
            return true;
        }

        public void PlayAllUltimates()
        {
            if(!playingAll) StartCoroutine(PlayAllSequence());
        }

        public void Close()
        {
            StopPresentation();
            ClearSocketGuides();
            closed?.Invoke();
            Destroy(gameObject);
        }

        private void OnDestroy()
        {
            StopPresentation();
            ClearSocketGuides();
            if (galleryCamera != null) galleryCamera.targetTexture = null;
            if (viewport != null) viewport.texture = null;
            if (previewTexture != null) { previewTexture.Release(); Destroy(previewTexture); previewTexture = null; }
            if (font != null) { Destroy(font); font = null; }
        }

        private IEnumerator PlayAllSequence()
        {
            playingAll=true; allCompleted=false; playedUltimateCount=0;
            foreach(uint id in MonsterIds)
            {
                SelectMonster(id);
                if(!PlayAction(MonsterGalleryAction.Ultimate)) continue;
                playedUltimateCount++;
                float duration=lastTemplate.duration/director.PlaybackScale+.2f;
                yield return new WaitForSecondsRealtime(duration);
            }
            status.text=$"全部必杀演出完成：{playedUltimateCount}/{MonsterCount}";
            allCompleted=true; playingAll=false;
        }

        private void BuildUi()
        {
            if(EventSystem.current==null)new GameObject("EventSystem",typeof(EventSystem),typeof(InputSystemUIInputModule));
            font=Font.CreateDynamicFontFromOSFont(new[]{"PingFang SC","Arial"},24);
            var root=new GameObject("Monster Gallery Canvas",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler),typeof(GraphicRaycaster));
            root.transform.SetParent(transform,false);
            canvas=root.GetComponent<RectTransform>();var canvasComponent=root.GetComponent<Canvas>();
            canvasComponent.renderMode=RenderMode.ScreenSpaceOverlay;canvasComponent.sortingOrder=60;
            var scaler=root.GetComponent<CanvasScaler>();scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution=new Vector2(1920,1080);
            var background=Panel("Background",canvas,new Vector2(1860,1030),Vector2.zero,new Color(.018f,.035f,.065f,.98f));
            Label(background,"3D 怪兽图鉴与演出实验室",new Vector2(-570,465),38,new Vector2(700,70),TextAnchor.MiddleLeft);
            Button(background,"返回大厅",new Vector2(765,465),new Vector2(220,54),Close);
            var list=Panel("Monster List",background,new Vector2(390,820),new Vector2(-710,0),new Color(.04f,.09f,.13f,.99f));
            Label(list,"怪兽目录 · "+prefabs.Count,new Vector2(0,365),25,new Vector2(340,54),TextAnchor.MiddleLeft);
            // ScrollRect keeps the catalogue usable as the monster roster grows past six.
            var viewportRectObj=new GameObject("Monster List Viewport",typeof(RectTransform),typeof(Image),typeof(RectMask2D));
            viewportRectObj.transform.SetParent(list,false);
            var listViewport=viewportRectObj.GetComponent<RectTransform>();
            listViewport.sizeDelta=new Vector2(340,720);listViewport.anchoredPosition=new Vector2(0,0);
            viewportRectObj.GetComponent<Image>().color=new Color(0,0,0,0.01f);
            var content=new GameObject("Monster List Content",typeof(RectTransform));content.transform.SetParent(viewportRectObj.transform,false);
            var listContent=content.GetComponent<RectTransform>();
            listContent.anchorMin=new Vector2(0,1);listContent.anchorMax=new Vector2(1,1);listContent.pivot=new Vector2(.5f,1);
            listContent.sizeDelta=new Vector2(0,Mathf.Max(720,prefabs.Count*96+20));listContent.anchoredPosition=Vector2.zero;
            monsterListScroll=viewportRectObj.AddComponent<ScrollRect>();
            monsterListScroll.viewport=listViewport;monsterListScroll.content=listContent;
            monsterListScroll.horizontal=false;monsterListScroll.vertical=true;monsterListScroll.movementType=ScrollRect.MovementType.Clamped;
            monsterListScroll.scrollSensitivity=30;
            int index=0;
            foreach(var pair in prefabs.OrderBy(pair=>pair.Key))
            {
                uint id=pair.Key;string name=cards.TryGetValue(id,out var card)?card.Name:id.ToString();
                Button(listContent,name+"\n"+id,new Vector2(0,-52-index*92),new Vector2(320,80),()=>SelectMonster(id));
                index++;
            }
            var viewportObject=new GameObject("Preview",typeof(RectTransform),typeof(RawImage));
            viewportObject.transform.SetParent(background,false);
            var viewportRect=viewportObject.GetComponent<RectTransform>();
            viewportRect.sizeDelta=new Vector2(1060,770);viewportRect.anchoredPosition=new Vector2(80,0);
            viewport=viewportObject.GetComponent<RawImage>();viewport.color=Color.white;viewport.raycastTarget=true;
            viewport.gameObject.AddComponent<MonsterGalleryInput>().Configure(this);
            var actions=Panel("Actions",background,new Vector2(310,820),new Vector2(765,0),new Color(.04f,.09f,.13f,.99f));
            title=Label(actions,"",new Vector2(0,385),21,new Vector2(285,56),TextAnchor.MiddleLeft);
            details=Label(actions,"",new Vector2(0,295),15,new Vector2(285,120),TextAnchor.UpperLeft);
            Button(actions,"待机",new Vector2(0,175),new Vector2(270,54),()=>PlayAction(MonsterGalleryAction.Idle));
            Button(actions,"召唤演出",new Vector2(0,105),new Vector2(270,54),()=>PlayAction(MonsterGalleryAction.Summon));
            Button(actions,"必杀演出",new Vector2(0,35),new Vector2(270,54),()=>PlayAction(MonsterGalleryAction.Ultimate));
            Button(actions,"受击",new Vector2(0,-35),new Vector2(270,54),()=>PlayAction(MonsterGalleryAction.Hit));
            Button(actions,"破坏",new Vector2(0,-105),new Vector2(270,54),()=>PlayAction(MonsterGalleryAction.Destroy));
            Button(actions,socketsVisible?"关闭 Socket":"显示 Socket",new Vector2(0,-175),new Vector2(270,54),()=>ToggleSockets());
            Button(actions,"连播全部必杀",new Vector2(0,-245),new Vector2(270,54),PlayAllUltimates);
            status=Label(actions,"拖拽旋转 · 滚轮缩放",new Vector2(0,-345),17,new Vector2(280,80),TextAnchor.MiddleCenter);
        }

        private void BuildStage()
        {
            var stage=new GameObject("Monster Gallery Stage");stage.transform.SetParent(transform,false);
            modelRoot=new GameObject("Model Root").transform;modelRoot.SetParent(stage.transform,false);
            target=new GameObject("Presentation Target");target.transform.SetParent(stage.transform,false);
            target.transform.position=new Vector3(0,1.2f,3.4f);
            galleryCamera=new GameObject("Gallery Camera",typeof(Camera)).GetComponent<Camera>();
            galleryCamera.transform.SetParent(stage.transform,false);galleryCamera.clearFlags=CameraClearFlags.SolidColor;
            galleryCamera.backgroundColor=new Color(.008f,.016f,.035f);galleryCamera.fieldOfView=34;
            if(FindFirstObjectByType<AudioListener>()==null)galleryCamera.gameObject.AddComponent<AudioListener>();
            if (previewTexture == null)
            {
                previewTexture=new RenderTexture(1280,800,24,RenderTextureFormat.ARGB32){name="Monster Gallery RenderTexture"};
                previewTexture.Create();
            }
            galleryCamera.targetTexture=previewTexture;viewport.texture=previewTexture;
            var lightObject=new GameObject("Gallery Key Light",typeof(Light));lightObject.transform.SetParent(stage.transform,false);
            var light=lightObject.GetComponent<Light>();light.type=LightType.Directional;light.intensity=1.35f;
            lightObject.transform.rotation=Quaternion.Euler(42,-32,0);
            director=stage.AddComponent<PresentationDirector>();
            UpdateCamera();
        }

        private void UpdateCamera()
        {
            if(galleryCamera==null)return;
            Vector3 pivot=new Vector3(0,1.25f,0);
            float yawRadians=yaw*Mathf.Deg2Rad,pitchRadians=pitch*Mathf.Deg2Rad;
            Vector3 offset=new Vector3(Mathf.Sin(yawRadians)*Mathf.Cos(pitchRadians),Mathf.Sin(pitchRadians),
                -Mathf.Cos(yawRadians)*Mathf.Cos(pitchRadians))*distance;
            galleryCamera.transform.position=pivot+offset;
            galleryCamera.transform.LookAt(pivot);
        }

        private void RebuildSocketGuides()
        {
            ClearSocketGuides();
            if(currentModel==null)return;
            Transform root=currentModel.transform;
            // Prefer the authored Socket_* attachments so guides land on real mount points.
            var candidates=currentModel.GetComponentsInChildren<Transform>(true)
                .Where(t=>t!=null && t.name.StartsWith("Socket_",StringComparison.OrdinalIgnoreCase))
                .Take(5).ToArray();
            if(candidates.Length==0)
                candidates=currentModel.GetComponentsInChildren<Transform>(true)
                    .Where(t=>t!=null && (Contains(t.name,"mouth") || Contains(t.name,"head") || Contains(t.name,"hand") || Contains(t.name,"weapon")))
                    .Take(5).ToArray();
            if(candidates.Length==0)candidates=new[]{root};
            foreach(var socket in candidates)
            {
                Vector3 end=socket==root?root.position+new Vector3(0,1.65f,0):socket.position;
                AddGuide("Socket "+socket.name,root.position,end);
            }
            AddGuide("Target",target.transform.position,target.transform.position+Vector3.up*.45f);
        }

        private void AddGuide(string label,Vector3 start,Vector3 end)
        {
            var guide=new GameObject("Gallery Socket Guide "+label);guide.transform.SetParent(transform,false);
            var line=guide.AddComponent<LineRenderer>();line.useWorldSpace=true;line.positionCount=2;
            line.SetPosition(0,start);line.SetPosition(1,end);line.startWidth=.025f;line.endWidth=.025f;
            line.startColor=new Color(.1f,.95f,1f,.95f);line.endColor=new Color(1f,.65f,.1f,.95f);
            line.material=new Material(Shader.Find("Sprites/Default"));
            socketGuides.Add(guide);
        }

        private void DestroyCurrentModel()
        {
            if(currentAnimator!=null){currentAnimator.SetBool("IsHoldingCharge",false);currentAnimator=null;}
            if(currentModel!=null){Destroy(currentModel);currentModel=null;}
        }

        private void StopPresentation()
        {
            if(director!=null)director.Stop();
        }

        private void ClearSocketGuides()
        {
            foreach(var guide in socketGuides)
            {
                if(guide==null)continue;
                var line=guide.GetComponent<LineRenderer>();
                if(line!=null && line.material!=null)Destroy(line.material);
                Destroy(guide);
            }
            socketGuides.Clear();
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

        private void Button(Transform parent,string value,Vector2 position,Vector2 size,Action action)
        {
            var rect=Panel(value,parent,size,position,new Color(.08f,.31f,.43f,.98f));
            rect.gameObject.AddComponent<Button>().onClick.AddListener(()=>action());
            Label(rect,value,Vector2.zero,17,size-new Vector2(12,6),TextAnchor.MiddleCenter);
        }

        private static bool Contains(string value,string pattern)=>value?.IndexOf(pattern,StringComparison.OrdinalIgnoreCase)>=0;
        private static string AttributeName(uint attribute)=>attribute switch
        {
            1=>"地",2=>"水",4=>"炎",8=>"风",16=>"光",32=>"暗",64=>"神",_=>"无属性"
        };
    }
}
