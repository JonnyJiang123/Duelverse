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
            canvas=root.GetComponent<RectTransform>();var canvasComponent=root.GetComponent<Canvas>();
            canvasComponent.renderMode=RenderMode.ScreenSpaceOverlay;canvasComponent.sortingOrder=60;
            var scaler=root.GetComponent<CanvasScaler>();scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution=new Vector2(1920,1080);
            scaler.matchWidthOrHeight = 0.5f;
            var background=Panel("Background",canvas,new Vector2(1860,1030),Vector2.zero,new Color(.018f,.035f,.065f,.98f));
            Label(background,"3D 怪兽图鉴与演出实验室",new Vector2(-570,465),38,new Vector2(700,70),TextAnchor.MiddleLeft);
            Button(background,"返回大厅",new Vector2(765,465),new Vector2(220,54),Close);
            var list=Panel("Monster List",background,new Vector2(390,820),new Vector2(-710,0),new Color(.04f,.09f,.13f,.99f));
            Label(list,"怪兽目录 · "+prefabs.Count,new Vector2(0,365),25,new Vector2(340,54),TextAnchor.MiddleLeft);
            // ScrollRect keeps the catalogue usable as the monster roster grows past six.
            var viewportRectObj=new GameObject("Monster List Viewport",typeof(RectTransform),typeof(Image),typeof(RectMask2D));
            viewportRectObj.transform.SetParent(list,false);
            var listViewport=viewportRectObj.GetComponent<RectTransform>();
            listViewport.anchorMin=new Vector2(.5f,1);listViewport.anchorMax=new Vector2(.5f,1);listViewport.pivot=new Vector2(.5f,1);
            listViewport.sizeDelta=new Vector2(340,720);listViewport.anchoredPosition=new Vector2(0,-56);
            viewportRectObj.GetComponent<Image>().color=new Color(0,0,0,0.01f);
            var content=new GameObject("Monster List Content",typeof(RectTransform));content.transform.SetParent(viewportRectObj.transform,false);
            var listContent=content.GetComponent<RectTransform>();
            listContent.anchorMin=new Vector2(0,1);listContent.anchorMax=new Vector2(1,1);listContent.pivot=new Vector2(.5f,1);
            listContent.sizeDelta=Vector2.zero;listContent.anchoredPosition=Vector2.zero;
            var layout=listContent.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.padding=new RectOffset(10,10,0,12);layout.spacing=12;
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
            socketButton=Button(actions,socketsVisible?"关闭 Socket":"显示 Socket",new Vector2(0,-175),new Vector2(270,54),()=>ToggleSockets());
            Button(actions,"连播全部必杀",new Vector2(0,-245),new Vector2(270,54),PlayAllUltimates);
            status=Label(actions,"拖拽旋转 · 滚轮缩放",new Vector2(0,-345),17,new Vector2(280,80),TextAnchor.MiddleCenter);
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
            Label(rect,value,Vector2.zero,17,size-new Vector2(12,6),TextAnchor.MiddleCenter);
            return button;
        }

        private void ListItem(Transform parent,string value,Action action)
        {
            var rect=Panel(value,parent,new Vector2(0,80),Vector2.zero,new Color(.08f,.31f,.43f,.98f));
            rect.anchorMin=new Vector2(0,1);rect.anchorMax=new Vector2(1,1);rect.pivot=new Vector2(.5f,1);
            rect.sizeDelta=new Vector2(0,80);
            rect.gameObject.AddComponent<Button>().onClick.AddListener(()=>action());
            var label=Label(rect,value,Vector2.zero,19,new Vector2(0,80),TextAnchor.MiddleCenter);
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
