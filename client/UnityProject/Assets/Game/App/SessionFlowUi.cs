using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace Duelverse.App
{
    public sealed class SessionFlowUi : MonoBehaviour
    {
        private RectTransform canvas, panel;
        private Font font;
        public string View { get; private set; } = "";
        public void Hide() { View = ""; if (panel != null) { panel.gameObject.SetActive(false); Destroy(panel.gameObject); panel = null; } }
        public void ShowLobby(Action quickDuel,Action previousDeck,Action nextDeck,Action openDeckBuilder,
            Action openMonsterGallery,Action openReplayTheatre,Action openRemoteDuel,Action cycleAi,string selectedDeck,string aiName)
        {
            Build("Lobby", "DUELVERSE", "当前卡组：" + selectedDeck);
            Button("快速开战", new Vector2(0, -45), quickDuel);
            Button("◀", new Vector2(-150, -125), previousDeck, new Vector2(70, 54));
            Button("切换卡组", new Vector2(0, -125), nextDeck);
            Button("▶", new Vector2(150, -125), nextDeck, new Vector2(70, 54));
            Button("构筑卡组", new Vector2(0, -200), openDeckBuilder);
            Button("3D 怪兽图鉴", new Vector2(0, -265), openMonsterGallery);
            Button("决斗回放剧场", new Vector2(0, -330), openReplayTheatre);
            Button("AI 对手：" + aiName, new Vector2(0, -395), cycleAi);
            Button("在线对战（本机测试）", new Vector2(0, -460), openRemoteDuel);
        }
        public void ShowResult(byte winner, Action replay, Action lobby)
        {
            Build("Result", winner == 0 ? "胜利" : winner == 1 ? "失败" : "平局", "决斗结束");
            Button("再来一局", new Vector2(-130, -70), replay); Button("返回大厅", new Vector2(130, -70), lobby);
        }
        public void ShowError(string message, Action lobby)
        {
            Build("Error", "对局中断", message); Button("返回大厅", new Vector2(0, -70), lobby);
        }
        private void Build(string view, string heading, string subtitle)
        {
            EnsureUi(); Hide(); View = view;
            if (EventSystem.current == null) new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
            panel = Panel(view, canvas, new Vector2(740, view == "Lobby" ? 620 : 500));
            Label(panel, heading, new Vector2(0, 130), 48, new Vector2(700, 80));
            Label(panel, subtitle, new Vector2(0, 55), 24, new Vector2(650, 80));
        }
        private void EnsureUi()
        {
            if (canvas != null) return;
            font = Font.CreateDynamicFontFromOSFont(new[] { "PingFang SC", "Arial" }, 32);
            var root = new GameObject("Session Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster)); root.transform.SetParent(transform, false);
            canvas = root.GetComponent<RectTransform>(); var c = root.GetComponent<Canvas>(); c.renderMode = RenderMode.ScreenSpaceOverlay; c.sortingOrder = 50;
            var scaler = root.GetComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; scaler.referenceResolution = new Vector2(1920, 1080);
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
