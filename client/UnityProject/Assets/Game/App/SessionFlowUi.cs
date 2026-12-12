using System;
using Duelverse.Presentation;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;
using Duelverse.UI;

namespace Duelverse.App
{
    public sealed class SessionFlowUi : MonoBehaviour
    {
        private RectTransform canvas, panel;
        private RectTransform banner;
        private Font font;
        public string View { get; private set; } = "";
        public bool BannerVisible => banner != null && banner.gameObject.activeInHierarchy;
        public void Hide()
        {
            View = "";
            HideBanner();
            if (panel != null) { panel.gameObject.SetActive(false); Destroy(panel.gameObject); panel = null; }
        }
        public void ShowLobby(Action quickDuel,Action previousDeck,Action nextDeck,Action openDeckBuilder,
            Action openMonsterGallery,Action openReplayTheatre,Action openRemoteDuel,Action cycleAi,
            string selectedDeck,string aiName,Action resumeOnline=null,uint aceCardCode=90000001)
        {
            Build("Lobby", "DUELVERSE", "当前卡组：" + selectedDeck);
            BuildLobbyPreview(panel, aceCardCode);
            Button("快速开战", new Vector2(240, 250), quickDuel);
            Button("◀", new Vector2(90, 175), previousDeck, new Vector2(70, 54));
            Button("切换卡组", new Vector2(240, 175), nextDeck);
            Button("▶", new Vector2(390, 175), nextDeck, new Vector2(70, 54));
            Button("构筑卡组", new Vector2(240, 100), openDeckBuilder);
            Button("3D 怪兽图鉴", new Vector2(240, 25), openMonsterGallery);
            Button("决斗回放剧场", new Vector2(240, -50), openReplayTheatre);
            Button("AI 对手：" + aiName, new Vector2(240, -125), cycleAi);
            Button("在线对战（本机测试）", new Vector2(240, -200), openRemoteDuel);
            if(resumeOnline!=null) Button("恢复上局联机对战", new Vector2(240, -275), resumeOnline);
        }
        public void ShowResult(byte winner,int localSeat, Action replay, Action lobby)
        {
            string outcome = winner > 1 ? "平局" : winner == localSeat ? "胜利" : "失败";
            Build("Result", outcome, "决斗结束");
            Button("再来一局", new Vector2(-130, -70), replay); Button("返回大厅", new Vector2(130, -70), lobby);
        }
        public void ShowMatching(string message,Action cancel)
        {
            Build("Matching", "联机匹配", message);
            if(cancel!=null) Button("取消",new Vector2(0,-70),cancel,new Vector2(230,60));
        }
        public void ShowError(string message, Action lobby)
        {
            Build("Error", "对局中断", message); Button("返回大厅", new Vector2(0, -70), lobby);
        }
        public void ShowBanner(string message)
        {
            EnsureUi();
            if (banner == null)
            {
                banner = Panel("Network Banner", canvas, new Vector2(760, 54));
                banner.anchorMin = new Vector2(.5f, 1); banner.anchorMax = new Vector2(.5f, 1);
                banner.pivot = new Vector2(.5f, 1); banner.anchoredPosition = new Vector2(0, -18);
                banner.GetComponent<Image>().color = new Color(.42f, .08f, .08f, .94f);
                Label(banner, "", Vector2.zero, 20, new Vector2(740, 50));
            }
            var text = banner.GetComponentInChildren<Text>();
            if (text != null) text.text = message;
        }
        public void HideBanner()
        {
            if (banner == null) return;
            Destroy(banner.gameObject);
            banner = null;
        }
        private void Build(string view, string heading, string subtitle)
        {
            EnsureUi(); Hide(); View = view;
            if (EventSystem.current == null) new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
            panel = Panel(view, canvas, new Vector2(view=="Lobby"?1180:760, view == "Lobby" ? 980 : 500));
            Label(panel, heading, new Vector2(view=="Lobby"?240:0, view=="Lobby" ? 410 : 130), 48, new Vector2(700, 80));
            Label(panel, subtitle, new Vector2(view=="Lobby"?240:0, view=="Lobby" ? 340 : 55), 24, new Vector2(650, 80));
        }
        private void BuildLobbyPreview(RectTransform parent,uint aceCardCode)
        {
            var previewObject = new GameObject("Lobby 3D Ace Preview",typeof(RectTransform),typeof(RawImage));
            previewObject.transform.SetParent(parent,false);
            var rect = previewObject.GetComponent<RectTransform>();
            rect.sizeDelta = new Vector2(430,680);
            rect.anchoredPosition = new Vector2(-345,-15);
            var raw = previewObject.GetComponent<RawImage>();
            raw.color = new Color(.006f,.014f,.035f);
            var preview = previewObject.AddComponent<LobbyMonsterPreview>();
            var catalog = Resources.Load<Duelverse.Presentation.MonsterGalleryCatalog>("MonsterGalleryCatalog");
            preview.Bind(catalog,raw,aceCardCode);
            Label(previewObject.transform,"王牌预览 · 拖拽旋转",new Vector2(0,-290),17,new Vector2(380,40));
        }
        private void EnsureUi()
        {
            if (canvas != null) return;
            font = UiFontProvider.Create(32);
            var root = new GameObject("Session Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster)); root.transform.SetParent(transform, false);
            canvas = root.GetComponent<RectTransform>(); var c = root.GetComponent<Canvas>(); c.renderMode = RenderMode.ScreenSpaceOverlay; c.sortingOrder = 50;
            var scaler = root.GetComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;
            if (EventSystem.current == null) new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
        }
        private RectTransform Panel(string name, Transform parent, Vector2 size)
        {
            var obj = new GameObject(name, typeof(RectTransform), typeof(Image)); obj.transform.SetParent(parent, false);
            var rect = obj.GetComponent<RectTransform>(); rect.sizeDelta = size; obj.GetComponent<Image>().color = new Color(.035f, .07f, .13f, .97f); return rect;
        }
        private void Label(Transform parent, string text, Vector2 position, int size, Vector2 dimensions)
        {
            var obj = new GameObject("Label", typeof(RectTransform), typeof(Text)); obj.transform.SetParent(parent, false);
            var t = obj.GetComponent<Text>(); t.font = font; t.text = text; t.fontSize = size; t.alignment = TextAnchor.MiddleCenter; t.raycastTarget = false;
            t.rectTransform.anchoredPosition = position; t.rectTransform.sizeDelta = dimensions;
        }
        private void Button(string text, Vector2 position, Action action) => Button(text,position,action,new Vector2(230,60));
        private void Button(string text, Vector2 position, Action action,Vector2 size)
        {
            var rect = Panel(text, panel, size); rect.anchoredPosition = position; rect.GetComponent<Image>().color = new Color(.12f, .45f, .55f);
            rect.gameObject.AddComponent<Button>().onClick.AddListener(() => action()); Label(rect, text, Vector2.zero, 22, rect.sizeDelta);
        }
    }
}
