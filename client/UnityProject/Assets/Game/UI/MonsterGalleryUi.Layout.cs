using System;
using System.Linq;
using Duelverse.Presentation;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace Duelverse.UI
{
    public sealed partial class MonsterGalleryUi
    {
        private void BuildUi()
        {
            if(EventSystem.current==null)new GameObject("EventSystem",typeof(EventSystem),typeof(InputSystemUIInputModule));
            font=UiFontProvider.Create(24);
            var root=new GameObject("Monster Gallery Canvas",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler),typeof(GraphicRaycaster));
            root.transform.SetParent(transform,false);
            root.AddComponent<SafeAreaFitter>();
            canvas=root.GetComponent<RectTransform>();var canvasComponent=root.GetComponent<Canvas>();
            canvasComponent.renderMode=RenderMode.ScreenSpaceOverlay;canvasComponent.sortingOrder=60;
            var scaler=root.GetComponent<CanvasScaler>();scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution=new Vector2(1024,576);
            scaler.matchWidthOrHeight = 0.5f;
            var background=Panel("Background",canvas,new Vector2(900,480),Vector2.zero,new Color(.018f,.035f,.065f,.98f));
            Label(background,"3D 怪兽图鉴与演出实验室",new Vector2(-270,195),24,new Vector2(520,50),TextAnchor.MiddleLeft);
            Button(background,"返回大厅",new Vector2(360,195),new Vector2(160,60),Close);
            var list=Panel("Monster List",background,new Vector2(240,380),new Vector2(-320,-10),new Color(.04f,.09f,.13f,.99f));
            Label(list,"怪兽目录 · "+prefabs.Count,new Vector2(0,160),17,new Vector2(210,40),TextAnchor.MiddleLeft);
            // ScrollRect keeps the catalogue usable as the monster roster grows past six.
            var viewportRectObj=new GameObject("Monster List Viewport",typeof(RectTransform),typeof(Image),typeof(RectMask2D));
            viewportRectObj.transform.SetParent(list,false);
            var listViewport=viewportRectObj.GetComponent<RectTransform>();
            listViewport.anchorMin=new Vector2(.5f,1);listViewport.anchorMax=new Vector2(.5f,1);listViewport.pivot=new Vector2(.5f,1);
            listViewport.sizeDelta=new Vector2(220,310);listViewport.anchoredPosition=new Vector2(0,-40);
            viewportRectObj.GetComponent<Image>().color=new Color(0,0,0,0.01f);
            var content=new GameObject("Monster List Content",typeof(RectTransform));content.transform.SetParent(viewportRectObj.transform,false);
            var listContent=content.GetComponent<RectTransform>();
            listContent.anchorMin=new Vector2(0,1);listContent.anchorMax=new Vector2(1,1);listContent.pivot=new Vector2(.5f,1);
            listContent.sizeDelta=Vector2.zero;listContent.anchoredPosition=Vector2.zero;
            var layout=listContent.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.padding=new RectOffset(6,6,0,8);layout.spacing=8;
            layout.childAlignment=TextAnchor.UpperCenter;
            layout.childControlWidth=true;layout.childControlHeight=false;
            layout.childForceExpandWidth=true;layout.childForceExpandHeight=false;
            var fitter=listContent.gameObject.AddComponent<ContentSizeFitter>();
            fitter.verticalFit=ContentSizeFitter.FitMode.PreferredSize;
            monsterListScroll=viewportRectObj.AddComponent<ScrollRect>();
            monsterListScroll.viewport=listViewport;monsterListScroll.content=listContent;
            monsterListScroll.horizontal=false;monsterListScroll.vertical=true;monsterListScroll.movementType=ScrollRect.MovementType.Clamped;
            monsterListScroll.scrollSensitivity=30;
            foreach(var pair in prefabs.OrderBy(pair=>pair.Key))
            {
                uint id=pair.Key;string name=cards.TryGetValue(id,out var card)?card.Name:id.ToString();
                ListItem(listContent,name,()=>SelectMonster(id));
            }
            var viewportObject=new GameObject("Preview",typeof(RectTransform),typeof(RawImage));
            viewportObject.transform.SetParent(background,false);
            var viewportRect=viewportObject.GetComponent<RectTransform>();
            viewportRect.sizeDelta=new Vector2(400,380);viewportRect.anchoredPosition=new Vector2(10,-10);
            viewport=viewportObject.GetComponent<RawImage>();viewport.color=Color.white;viewport.raycastTarget=true;
            viewport.gameObject.AddComponent<MonsterGalleryInput>().Configure(this);
            var actions=Panel("Actions",background,new Vector2(220,380),new Vector2(320,-10),new Color(.04f,.09f,.13f,.99f));
            title=Label(actions,"",new Vector2(0,170),16,new Vector2(200,32),TextAnchor.MiddleLeft);
            details=Label(actions,"",new Vector2(0,120),11,new Vector2(200,70),TextAnchor.UpperLeft);
            status=Label(actions,"单指旋转 · 双指缩放",new Vector2(0,82),10,new Vector2(200,20),TextAnchor.MiddleCenter);
            var actionViewportObject=new GameObject("Action List",typeof(RectTransform),typeof(Image),typeof(RectMask2D));
            actionViewportObject.transform.SetParent(actions,false);
            var actionViewport=actionViewportObject.GetComponent<RectTransform>();
            actionViewport.anchorMin=new Vector2(.5f,1);actionViewport.anchorMax=new Vector2(.5f,1);actionViewport.pivot=new Vector2(.5f,1);
            actionViewport.sizeDelta=new Vector2(204,214);actionViewport.anchoredPosition=new Vector2(0,-72);
            actionViewportObject.GetComponent<Image>().color=new Color(0,0,0,0.01f);
            var actionContentObject=new GameObject("Action List Content",typeof(RectTransform));
            actionContentObject.transform.SetParent(actionViewport,false);
            var actionContent=actionContentObject.GetComponent<RectTransform>();
            actionContent.anchorMin=new Vector2(0,1);actionContent.anchorMax=new Vector2(1,1);actionContent.pivot=new Vector2(.5f,1);
            actionContent.sizeDelta=Vector2.zero;actionContent.anchoredPosition=Vector2.zero;
            var actionLayout=actionContentObject.AddComponent<VerticalLayoutGroup>();
            actionLayout.padding=new RectOffset(2,2,0,4);actionLayout.spacing=4;
            actionLayout.childControlWidth=true;actionLayout.childControlHeight=false;
            actionLayout.childForceExpandWidth=true;actionLayout.childForceExpandHeight=false;
            actionContentObject.AddComponent<ContentSizeFitter>().verticalFit=ContentSizeFitter.FitMode.PreferredSize;
            var actionScroll=actionViewportObject.AddComponent<ScrollRect>();
            actionScroll.viewport=actionViewport;actionScroll.content=actionContent;actionScroll.horizontal=false;
            actionScroll.vertical=true;actionScroll.movementType=ScrollRect.MovementType.Clamped;actionScroll.scrollSensitivity=24;
            ActionButton(actionContent,"待机",()=>PlayAction(MonsterGalleryAction.Idle));
            ActionButton(actionContent,"召唤演出",()=>PlayAction(MonsterGalleryAction.Summon));
            ActionButton(actionContent,"必杀演出",()=>PlayAction(MonsterGalleryAction.Ultimate));
            ActionButton(actionContent,"受击",()=>PlayAction(MonsterGalleryAction.Hit));
            ActionButton(actionContent,"破坏",()=>PlayAction(MonsterGalleryAction.Destroy));
            socketButton=ActionButton(actionContent,socketsVisible?"关闭 Socket":"显示 Socket",()=>ToggleSockets());
            ActionButton(actionContent,"连播全部必杀",PlayAllUltimates);
            Button(actions,"缩小",new Vector2(-70,-160),new Vector2(64,60),()=>Zoom(-2f));
            Button(actions,"复位视角",new Vector2(0,-160),new Vector2(64,60),ResetCamera);
            Button(actions,"放大",new Vector2(70,-160),new Vector2(64,60),()=>Zoom(2f));
        }

        private void BuildStage()
        {
            var stage=new GameObject("Monster Gallery Stage");stage.transform.SetParent(transform,false);
            modelRoot=new GameObject("Model Root").transform;modelRoot.SetParent(stage.transform,false);
            target=new GameObject("Presentation Target");target.transform.SetParent(stage.transform,false);
            galleryCamera=new GameObject("Gallery Camera",typeof(Camera)).GetComponent<Camera>();
            galleryCamera.transform.SetParent(stage.transform,false);galleryCamera.clearFlags=CameraClearFlags.SolidColor;
            // Keep the laboratory thousands of world units away from the lobby
            // stage so the lobby camera can never see a giant gallery model.
            stage.transform.position = new Vector3(0,-4000,0);
            galleryCamera.cullingMask = 1 << 31;
            galleryCamera.backgroundColor=new Color(.008f,.016f,.035f);galleryCamera.fieldOfView=34;
            if(FindFirstObjectByType<AudioListener>()==null)galleryCamera.gameObject.AddComponent<AudioListener>();
            if (previewTexture == null)
            {
                previewTexture=new RenderTexture(768,480,16,RenderTextureFormat.ARGB32){name="Monster Gallery RenderTexture"};
                previewTexture.Create();
            }
            galleryCamera.targetTexture=previewTexture;viewport.texture=previewTexture;
            var lightObject=new GameObject("Gallery Key Light",typeof(Light));lightObject.transform.SetParent(stage.transform,false);
            var light=lightObject.GetComponent<Light>();light.type=LightType.Directional;light.intensity=1.35f;
            lightObject.transform.rotation=Quaternion.Euler(42,-32,0);
            director=stage.AddComponent<PresentationDirector>();
            UpdateCamera();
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
            return button;
        }

        private Button ActionButton(Transform parent,string value,Action action)
        {
            var rect=Panel(value,parent,new Vector2(200,60),Vector2.zero,new Color(.08f,.31f,.43f,.98f));
            rect.anchorMin=new Vector2(0,1);rect.anchorMax=new Vector2(1,1);rect.pivot=new Vector2(.5f,1);
            rect.sizeDelta=new Vector2(0,60);
            var button=rect.gameObject.AddComponent<Button>();
            button.onClick.AddListener(()=>action());
            Label(rect,value,Vector2.zero,14,new Vector2(0,58),TextAnchor.MiddleCenter);
            return button;
        }

        private void ListItem(Transform parent,string value,Action action)
        {
            var rect=Panel(value,parent,new Vector2(0,64),Vector2.zero,new Color(.08f,.31f,.43f,.98f));
            rect.anchorMin=new Vector2(0,1);rect.anchorMax=new Vector2(1,1);rect.pivot=new Vector2(.5f,1);
            rect.sizeDelta=new Vector2(0,64);
            rect.gameObject.AddComponent<Button>().onClick.AddListener(()=>action());
            var label=Label(rect,value,Vector2.zero,14,new Vector2(0,64),TextAnchor.MiddleCenter);
            Stretch(label.rectTransform,12,4);
            label.horizontalOverflow=HorizontalWrapMode.Overflow;
            label.verticalOverflow=VerticalWrapMode.Truncate;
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
