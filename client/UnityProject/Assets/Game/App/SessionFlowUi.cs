using System;
using Duelverse.Presentation;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;
using Duelverse.UI;
using Duelverse.Input;

namespace Duelverse.App
{
    public sealed class SessionFlowUi : MonoBehaviour
    {
        private RectTransform canvas, panel;
        private RectTransform banner;
        private RectTransform settingsPanel;
        private InputField gatewayField;
        private Text settingsStatus;
        private Text settingsFpsLabel;
        private Action<bool> settingsSetFps;
        private Func<string, string> settingsSaveGateway;
        private Action settingsClose;
        private RectTransform quitConfirmPanel;
        private Font font;
        public string View { get; private set; } = "";
        public bool BannerVisible => banner != null && banner.gameObject.activeInHierarchy;
        public bool SettingsOpen => settingsPanel != null;
        public bool QuitConfirmVisible => quitConfirmPanel != null;

        private void Update()
        {
            // TC-UI-06: Android system back key semantics. In the lobby the
            // back key raises a quit confirmation instead of force-exiting;
            // chain/selection overlays handle their own Cancel paths.
            if (View != "Lobby" || quitConfirmPanel != null) return;
            if (MobilePointerInput.BackPressed) ShowQuitConfirm();
        }

        public void ShowQuitConfirm()
        {
            EnsureUi();
            if (quitConfirmPanel != null) return;
            quitConfirmPanel = Panel("Quit Confirm", canvas, new Vector2(620, 300));
            quitConfirmPanel.GetComponent<Image>().color = new Color(.03f, .05f, .09f, .97f);
            Label(quitConfirmPanel, "确认退出游戏？", new Vector2(0, 90), 28, new Vector2(560, 60));
            ButtonOn(quitConfirmPanel, "取消", new Vector2(-140, -55), () =>
            {
                if (quitConfirmPanel != null) Destroy(quitConfirmPanel.gameObject);
                quitConfirmPanel = null;
            }, new Vector2(240, 60));
            ButtonOn(quitConfirmPanel, "退出", new Vector2(140, -55), () =>
            {
                Application.Quit();
            }, new Vector2(240, 60));
        }

        private void ButtonOn(RectTransform parent, string text, Vector2 position, Action action, Vector2 size)
        {
            var rect = Panel(text, parent, size);
            rect.anchoredPosition = position;
            rect.GetComponent<Image>().color = new Color(.12f, .45f, .55f);
            rect.gameObject.AddComponent<Button>().onClick.AddListener(() => action());
            Label(rect, text, Vector2.zero, 20, rect.sizeDelta);
        }

        public void HideQuitConfirm()
        {
            if (quitConfirmPanel != null)
            {
                Destroy(quitConfirmPanel.gameObject);
                quitConfirmPanel = null;
            }
        }
        public void Hide()
        {
            View = "";
            if (quitConfirmPanel != null)
            {
                Destroy(quitConfirmPanel.gameObject);
                quitConfirmPanel = null;
            }
            HideBanner();
            settingsPanel = null;
            gatewayField = null;
            settingsStatus = null;
            settingsFpsLabel = null;
            settingsSetFps = null;
            settingsSaveGateway = null;
            settingsClose = null;
            if (panel != null)
            {
                var preview = panel.GetComponentInChildren<LobbyMonsterPreview>();
                if (preview != null) preview.Release();
                panel.gameObject.SetActive(false);
                Destroy(panel.gameObject);
                panel = null;
            }
        }
        public void ShowLobby(Action quickDuel,Action previousDeck,Action nextDeck,Action openDeckBuilder,
            Action openMonsterGallery,Action openReplayTheatre,Action openRemoteDuel,Action cycleAi,
            string selectedDeck,string aiName,Action resumeOnline=null,uint aceCardCode=90000001,
            Action importUserPack=null,Action toggleFps=null,string fpsLabel=null,
            Action openSettings=null)
        {
            Build("Lobby", "DUELVERSE", "当前卡组：" + selectedDeck);
            BuildLobbyPreview(panel, aceCardCode);
            if(openSettings!=null) Button("⚙ 设置", new Vector2(370, 200), openSettings, new Vector2(100, 60));
            Button("快速开战", new Vector2(30, 58), quickDuel);
            Button("构筑卡组", new Vector2(300, 58), openDeckBuilder);
            Button("3D 怪兽图鉴", new Vector2(30, -6), openMonsterGallery);
            Button("决斗回放剧场", new Vector2(300, -6), openReplayTheatre);
            Button("AI 对手：" + aiName, new Vector2(30, -70), cycleAi);
            Button("在线对战（本机）", new Vector2(300, -70), openRemoteDuel);
            if(importUserPack!=null) Button("导入外挂卡包", new Vector2(30, -134), importUserPack);
            if(toggleFps!=null) Button(fpsLabel ?? "性能模式", new Vector2(300, -134), toggleFps, new Vector2(240, 60));
            if(resumeOnline!=null) Button("恢复上局联机对战", new Vector2(30, -198), resumeOnline);
            Button("◀", new Vector2(-68, 125), previousDeck, new Vector2(60, 60));
            Button("切换卡组", new Vector2(100, 125), nextDeck, new Vector2(240, 60));
            Button("▶", new Vector2(268, 125), nextDeck, new Vector2(60, 60));
        }
        public void ShowSettings(string gatewayUrl,bool smoothMode,Action<bool> setFps,
            Func<string,string> saveGateway,Action close)
        {
            if (panel == null) return;
            if (settingsPanel != null) Destroy(settingsPanel.gameObject);
            settingsPanel = Panel("Settings", panel, new Vector2(700, 440));
            settingsPanel.GetComponent<Image>().color = new Color(.025f,.055f,.095f,.995f);
            Label(settingsPanel, "设置", new Vector2(0, 165), 30, new Vector2(500, 60));
            Label(settingsPanel, "在线对战服务器地址", new Vector2(0, 105), 18, new Vector2(600, 40));
            gatewayField = Input(settingsPanel, new Vector2(0, 60), new Vector2(600, 60),
                "ws://127.0.0.1:8080/ws", gatewayUrl);
            settingsStatus = Label(settingsPanel, "", new Vector2(0, 12), 15,
                new Vector2(620, 40));
            string fpsText = smoothMode ? "流畅模式：60 FPS" : "省电模式：30 FPS";
            settingsFpsLabel = Label(settingsPanel, fpsText, new Vector2(-160, -55), 18,
                new Vector2(280, 60));
            Button("切换帧率", new Vector2(160, -55),
                () => ToggleSettingsFps(), new Vector2(220, 60));
            Button("保存连接地址", new Vector2(-160, -145),
                () => SubmitSettingsGateway(), new Vector2(280, 60));
            Button("关闭", new Vector2(160, -145),
                () => CloseSettings(), new Vector2(220, 60));
            settingsSetFps = setFps;
            settingsSaveGateway = saveGateway;
            settingsClose = close;
        }
        public void SetSettingsGatewayText(string value)
        {
            if (gatewayField != null) gatewayField.text = value ?? "";
        }
        public void SubmitSettingsGateway()
        {
            if (gatewayField == null || settingsStatus == null) return;
            string result = settingsSaveGateway == null
                ? "设置尚未就绪"
                : settingsSaveGateway(gatewayField.text);
            settingsStatus.text = result ?? "";
            settingsStatus.color = string.IsNullOrEmpty(result) ||
                result.StartsWith("已保存", StringComparison.Ordinal)
                ? new Color(.55f, .95f, .68f)
                : new Color(1f, .62f, .55f);
        }
        public void ToggleSettingsFps()
        {
            if (settingsSetFps == null || settingsFpsLabel == null) return;
            bool smooth = !settingsFpsLabel.text.Contains("60");
            settingsSetFps(smooth);
            settingsFpsLabel.text = smooth ? "流畅模式：60 FPS" : "省电模式：30 FPS";
        }
        public void CloseSettings()
        {
            var callback = settingsClose;
            settingsPanel = null;
            gatewayField = null;
            settingsStatus = null;
            settingsFpsLabel = null;
            settingsSetFps = null;
            settingsSaveGateway = null;
            settingsClose = null;
            if (panel != null)
            {
                var existing = panel.Find("Settings");
                if (existing != null) Destroy(existing.gameObject);
            }
            if (callback == null) return;
            var gate = new GameObject("Settings Close Gate");
            gate.AddComponent<SettingsCloseGate>().Initialize(callback);
        }
        public void ShowResult(byte winner,int localSeat, Action replay, Action lobby)
        {
            string outcome = winner > 1 ? "平局" : winner == localSeat ? "胜利" : "失败";
            Build("Result", outcome, "决斗结束");
            Button("再来一局", new Vector2(-140, -70), replay); Button("返回大厅", new Vector2(140, -70), lobby);
        }
        public void ShowMatching(string message,Action cancel)
        {
            Build("Matching", "联机匹配", message);
            if(cancel!=null) Button("取消",new Vector2(0,-70),cancel,new Vector2(240,60));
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
                banner = Panel("Network Banner", canvas, new Vector2(760, 60));
                banner.anchorMin = new Vector2(.5f, 1); banner.anchorMax = new Vector2(.5f, 1);
                banner.pivot = new Vector2(.5f, 1); banner.anchoredPosition = new Vector2(0, -18);
                banner.GetComponent<Image>().color = new Color(.42f, .08f, .08f, .94f);
                Label(banner, "", Vector2.zero, 18, new Vector2(740, 56));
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
            panel = Panel(view, canvas, new Vector2(view=="Lobby"?850:700, view == "Lobby" ? 480 : 340));
            Label(panel, heading, new Vector2(view=="Lobby"?-300:0, view=="Lobby" ? 200 : 100), view=="Lobby"?36:36, new Vector2(300, 60));
            Label(panel, subtitle, new Vector2(view=="Lobby"?-300:0, view=="Lobby" ? 165 : 35), view=="Lobby"?14:20, new Vector2(300, 30));
        }
        private void BuildLobbyPreview(RectTransform parent,uint aceCardCode)
        {
            var previewObject = new GameObject("Lobby 3D Ace Preview",typeof(RectTransform),typeof(RawImage));
            previewObject.transform.SetParent(parent,false);
            var rect = previewObject.GetComponent<RectTransform>();
            rect.sizeDelta = new Vector2(250,340);
            rect.anchoredPosition = new Vector2(-300,-20);
            var raw = previewObject.GetComponent<RawImage>();
            raw.color = new Color(.006f,.014f,.035f);
            var preview = previewObject.AddComponent<LobbyMonsterPreview>();
            var catalog = Resources.Load<Duelverse.Presentation.MonsterGalleryCatalog>("MonsterGalleryCatalog");
            preview.Bind(catalog,raw,aceCardCode);
            Label(previewObject.transform,"王牌预览 · 拖拽旋转",new Vector2(0,-160),14,new Vector2(240,30));
        }
        private void EnsureUi()
        {
            if (canvas != null) return;
            font = UiFontProvider.Create(32);
            var root = new GameObject("Session Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster)); root.transform.SetParent(transform, false);
            root.AddComponent<SafeAreaFitter>();
            canvas = root.GetComponent<RectTransform>(); var c = root.GetComponent<Canvas>(); c.renderMode = RenderMode.ScreenSpaceOverlay; c.sortingOrder = 50;
            var scaler = root.GetComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; scaler.referenceResolution = new Vector2(1024, 576);
            scaler.matchWidthOrHeight = 0.5f;
            if (EventSystem.current == null) new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
        }
        private RectTransform Panel(string name, Transform parent, Vector2 size)
        {
            var obj = new GameObject(name, typeof(RectTransform), typeof(Image)); obj.transform.SetParent(parent, false);
            var rect = obj.GetComponent<RectTransform>(); rect.sizeDelta = size; obj.GetComponent<Image>().color = new Color(.035f, .07f, .13f, .97f); return rect;
        }
        private void Button(string text, Vector2 position, Action action) => Button(text,position,action,new Vector2(240,60));
        private void Button(string text, Vector2 position, Action action,Vector2 size)
        {
            var rect = Panel(text, panel, size); rect.anchoredPosition = position; rect.GetComponent<Image>().color = new Color(.12f, .45f, .55f);
            rect.gameObject.AddComponent<Button>().onClick.AddListener(() => action()); Label(rect, text, Vector2.zero, 22, rect.sizeDelta);
        }
        private InputField Input(Transform parent,Vector2 position,Vector2 size,string placeholder,string value)
        {
            var rect=Panel("Input",parent,size);rect.anchoredPosition=position;
            rect.GetComponent<Image>().color=new Color(.90f,.94f,.97f,.98f);
            var input=rect.gameObject.AddComponent<InputField>();
            var text=Label(rect,value ?? "",Vector2.zero,18,size-new Vector2(18,8));
            text.color=Color.black;text.raycastTarget=false;
            var hint=Label(rect,placeholder,Vector2.zero,16,size-new Vector2(18,8));
            hint.color=new Color(.25f,.28f,.32f,.7f);hint.raycastTarget=false;
            input.textComponent=text;input.placeholder=hint;input.text=value ?? "";
            input.lineType=InputField.LineType.SingleLine;
            return input;
        }
        private Text Label(Transform parent, string text, Vector2 position, int size, Vector2 dimensions)
        {
            var obj = new GameObject("Label", typeof(RectTransform), typeof(Text)); obj.transform.SetParent(parent, false);
            var t = obj.GetComponent<Text>(); t.font = font; t.text = text; t.fontSize = size; t.alignment = TextAnchor.MiddleCenter; t.raycastTarget = false;
            t.rectTransform.anchoredPosition = position; t.rectTransform.sizeDelta = dimensions;
            return t;
        }
    }

    internal sealed class SettingsCloseGate : MonoBehaviour
    {
        private Action callback;

        public void Initialize(Action value)
        {
            callback = value;
            StartCoroutine(InvokeNextFrame());
        }

        private System.Collections.IEnumerator InvokeNextFrame()
        {
            yield return null;
            callback?.Invoke();
            Destroy(gameObject);
        }
    }
}
