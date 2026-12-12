using System;
using System.Collections.Generic;
using System.Linq;
using Duelverse.Core;
using Duelverse.EngineAdapter;
using Duelverse.Presentation;
using Duelverse.UI;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace Duelverse.App
{
    /// <summary>Drives authoritative replay playback on the real 3D DuelArena stage.</summary>
    public sealed class ReplaySessionController : MonoBehaviour
    {
        private DuelSessionManager manager;
        private ReplayPlaybackAdapter playback;
        private VisualBoardState board;
        private DuelHud hud;
        private IReadOnlyList<SqliteCard> catalog;
        private Action exit;
        private Font font;
        private RectTransform canvas;
        private Text status, hands;
        private bool playing = true;
        private float speed = 1f, accumulator;
        private FreeCameraController freeCamera;

        public void Bind(DuelSessionManager owner, ReplayPlaybackAdapter adapter, VisualBoardState visualBoard,
            DuelHud duelHud, IReadOnlyList<SqliteCard> cards, Action onExit)
        {
            manager = owner; playback = adapter; board = visualBoard; hud = duelHud;
            catalog = cards ?? Array.Empty<SqliteCard>(); exit = onExit;
            BuildUi();
            freeCamera = Camera.main == null ? null : Camera.main.gameObject.AddComponent<FreeCameraController>();
            UpdateText();
        }

        private void Update()
        {
            if (playback == null || !playing || playback.IsComplete) return;
            accumulator += Time.unscaledDeltaTime * speed;
            if (accumulator < .32f) return;
            accumulator = 0f;
            bool advanced = playback.AdvanceOneResponse();
            board?.SynchronizeAfterStep();
            hud?.Synchronize();
            UpdateText();
            if (!advanced && playback.IsComplete) { playing = false; UpdateText(); }
        }

        private void BuildUi()
        {
            if (EventSystem.current == null) new GameObject("Replay EventSystem",typeof(EventSystem),typeof(InputSystemUIInputModule));
            font = UiFontProvider.Create(22);
            var root = new GameObject("Replay Controls",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler),typeof(GraphicRaycaster));
            root.transform.SetParent(transform,false);
            canvas = root.GetComponent<RectTransform>();
            var canvasComponent = root.GetComponent<Canvas>();
            canvasComponent.renderMode = RenderMode.ScreenSpaceOverlay; canvasComponent.sortingOrder = 40;
            var scaler = root.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; scaler.referenceResolution = new Vector2(1920,1080);
            scaler.matchWidthOrHeight = 0.5f;
            // Keep the replay bar in the empty top strip above the phase bar so
            // it never covers the opponent's field row, own LP strip, or hand fan.
            var bar = Panel("Replay Bar",canvas,new Vector2(820,86),Vector2.zero,new Color(.02f,.04f,.08f,.94f));
            bar.anchorMin=bar.anchorMax=new Vector2(.5f,1);
            bar.pivot=new Vector2(.5f,1);
            bar.anchoredPosition=new Vector2(0,-12);
            Button(bar,"重头",new Vector2(-370,17),new Vector2(56,32),Reset);
            Button(bar,"播放/暂停",new Vector2(-294,17),new Vector2(84,32),()=>{playing=!playing;UpdateText();});
            Button(bar,"单步",new Vector2(-222,17),new Vector2(48,32),Step);
            Button(bar,"倍速",new Vector2(-168,17),new Vector2(48,32),CycleSpeed);
            Button(bar,"自由摄影机",new Vector2(-90,17),new Vector2(96,32),ToggleFreeCamera);
            Button(bar,"返回大厅",new Vector2(374,17),new Vector2(72,32),()=>exit?.Invoke());
            status = Label(bar,"",new Vector2(130,17),new Vector2(280,32),17);
            status.alignment=TextAnchor.MiddleCenter;
            status.resizeTextForBestFit=true;
            status.resizeTextMinSize=10;
            status.resizeTextMaxSize=17;
            hands = Label(bar,"",new Vector2(0,-22),new Vector2(760,20),15);
            hands.alignment=TextAnchor.MiddleCenter;
            hands.resizeTextForBestFit=true;
            hands.resizeTextMinSize=9;
            hands.resizeTextMaxSize=15;
        }

        private void Reset()
        {
            if (manager != null && !string.IsNullOrWhiteSpace(manager.LastReplayPath))
                manager.StartReplay(manager.LastReplayPath);
        }

        private void Step()
        {
            if (playback == null || playback.IsComplete) return;
            playback.AdvanceOneResponse();
            board?.SynchronizeAfterStep(); hud?.Synchronize(); UpdateText();
        }

        private void CycleSpeed()
        {
            speed = speed < .75f ? 1f : speed < 1.5f ? 2f : speed < 3f ? 4f : .5f;
            UpdateText();
        }

        private void ToggleFreeCamera()
        {
            if (freeCamera == null) return;
            freeCamera.Enabled = !freeCamera.Enabled;
            UpdateText();
        }

        private void UpdateText()
        {
            if (status == null || playback == null) return;
            var snapshot = playback.LastSnapshot;
            status.text = (playback.IsComplete ? "回放完成" : playing ? "播放中" : "已暂停")
                + $" · {speed:0.#}x · 响应 {playback.ResponseIndex}/{playback.ResponseCount}"
                + (freeCamera != null && freeCamera.Enabled ? " · 自由摄影机" : "")
                + (snapshot == null ? "" : $" · 回合 {snapshot.TurnNumber} · LP {snapshot.LifePoints[0]}/{snapshot.LifePoints[1]}");
            hands.text = HandText();
        }

        private string HandText()
        {
            if (playback == null) return "";
            var names = catalog.GroupBy(card => checked((uint)card.Id)).ToDictionary(g => g.Key, g => g.First().Name);
            string Side(int seat) => string.Join(" ", playback.QueryAuthoritativeSnapshot(seat).Cards
                .Where(card => card.Controller == seat && card.Location == 2)
                .Select(card => names.TryGetValue(card.CardCode, out var name) ? name : "隐藏"));
            return "P0 手牌 " + Side(0) + "\nP1 手牌 " + Side(1);
        }

        private RectTransform Panel(string name,Transform parent,Vector2 size,Vector2 position,Color color)
        {
            var go=new GameObject(name,typeof(RectTransform),typeof(Image));go.transform.SetParent(parent,false);
            var rect=go.GetComponent<RectTransform>();rect.sizeDelta=size;rect.anchoredPosition=position;go.GetComponent<Image>().color=color;return rect;
        }
        private Text Label(Transform parent,string value,Vector2 position,Vector2 size,int fontSize)
        {
            var go=new GameObject("Label",typeof(RectTransform),typeof(Text));go.transform.SetParent(parent,false);
            var text=go.GetComponent<Text>();text.font=font;text.text=value;text.fontSize=fontSize;text.alignment=TextAnchor.MiddleLeft;
            text.color=new Color(.9f,.96f,1f);text.raycastTarget=false;text.horizontalOverflow=HorizontalWrapMode.Wrap;
            text.rectTransform.anchoredPosition=position;text.rectTransform.sizeDelta=size;return text;
        }
        private void Button(Transform parent,string value,Vector2 position,Vector2 size,Action action)
        {
            var rect=Panel(value,parent,size,position,new Color(.08f,.32f,.44f,.98f));
            rect.gameObject.AddComponent<Button>().onClick.AddListener(()=>action());
            var label=Label(rect,value,Vector2.zero,size,17);
            label.alignment=TextAnchor.MiddleCenter;
            label.horizontalOverflow=HorizontalWrapMode.Overflow;
        }

        private void OnDestroy()
        {
            if (canvas != null && canvas.gameObject != null) Destroy(canvas.gameObject);
            canvas = null;
            if (freeCamera != null) { Destroy(freeCamera); freeCamera = null; }
            status = null;
            hands = null;
            font = null;
            playback?.Dispose();
            playback = null;
        }
    }

    /// <summary>Orbit/pan/zoom camera used by the replay theatre's free camera mode.</summary>
    public sealed class FreeCameraController : MonoBehaviour
    {
        private bool active;
        private Vector3 homePosition;
        private Quaternion homeRotation;
        private bool homeCaptured;
        public bool Enabled
        {
            get => active;
            set
            {
                if (active == value) return;
                if (value)
                {
                    CaptureHome();
                    active = true;
                }
                else
                {
                    active = false;
                    RestoreHome();
                }
            }
        }
        private Vector3 pivot = new Vector3(0,0,-1.5f);
        private float yaw = 20f, pitch = 42f, distance = 17f;

        private void Awake() => CaptureHome();

        private void OnDisable()
        {
            if (!active) return;
            active = false;
            RestoreHome();
        }

        private void CaptureHome()
        {
            if (homeCaptured) return;
            homePosition = transform.position;
            homeRotation = transform.rotation;
            homeCaptured = true;
        }

        private void RestoreHome()
        {
            if (!homeCaptured) CaptureHome();
            transform.SetPositionAndRotation(homePosition, homeRotation);
        }

        private void Update()
        {
            if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame) Enabled = false;
            if (!Enabled || Mouse.current == null) return;
            if (Mouse.current.rightButton.isPressed)
            {
                Vector2 delta = Mouse.current.delta.ReadValue();
                yaw += delta.x * .18f;
                pitch = Mathf.Clamp(pitch - delta.y * .14f,12f,78f);
            }
            float scroll = Mouse.current.scroll.ReadValue().y;
            if (Mathf.Abs(scroll) > .01f) distance = Mathf.Clamp(distance - scroll * .01f,6f,30f);
            if (Keyboard.current != null)
            {
                Vector3 move = Vector3.zero;
                if (Keyboard.current.wKey.isPressed) move += Vector3.forward;
                if (Keyboard.current.sKey.isPressed) move += Vector3.back;
                if (Keyboard.current.aKey.isPressed) move += Vector3.left;
                if (Keyboard.current.dKey.isPressed) move += Vector3.right;
                if (move.sqrMagnitude > 0) pivot += Quaternion.Euler(0,yaw,0) * move.normalized * (Time.unscaledDeltaTime * 6f);
            }
            Apply();
        }

        private void Apply()
        {
            float y = yaw * Mathf.Deg2Rad, p = pitch * Mathf.Deg2Rad;
            Vector3 offset = new Vector3(Mathf.Sin(y)*Mathf.Cos(p),Mathf.Sin(p),-Mathf.Cos(y)*Mathf.Cos(p)) * distance;
            transform.position = pivot + offset;
            transform.LookAt(pivot);
        }
    }
}
