using Duelverse.Presentation;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Duelverse.UI
{
    /// <summary>Runtime presentation speed and skip controls, rendered with uGUI (no IMGUI).</summary>
    public sealed class PresentationControlOverlay : MonoBehaviour
    {
        private DuelPresentationBridge bridge;
        private GameObject canvasObject;
        private Text status;
        private PresentationSpeedMode shownMode;

        public void Bind(DuelPresentationBridge value)
        {
            bridge = value ?? throw new System.ArgumentNullException(nameof(value));
            Build();
        }

        private void Start() => Build();

        private void Update()
        {
            if (bridge == null) return;
            if (Keyboard.current != null)
            {
                if (Keyboard.current.digit1Key.wasPressedThisFrame) bridge.SetSpeedMode(PresentationSpeedMode.Normal);
                if (Keyboard.current.digit2Key.wasPressedThisFrame) bridge.SetSpeedMode(PresentationSpeedMode.Double);
                if (Keyboard.current.digit3Key.wasPressedThisFrame) bridge.SetSpeedMode(PresentationSpeedMode.Instant);
                if (Keyboard.current.spaceKey.wasPressedThisFrame) bridge.RequestSkipCurrent();
            }
            if (status != null && bridge.SpeedMode != shownMode)
            {
                shownMode = bridge.SpeedMode;
                status.text = "演出速度：" + Label(shownMode);
            }
        }

        private void Build()
        {
            if (canvasObject != null || bridge == null) return;
            canvasObject = new GameObject("Presentation Controls", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasObject.transform.SetParent(transform, false);
            canvasObject.AddComponent<SafeAreaFitter>();
            var canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 30;
            var scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1024, 576);
            scaler.matchWidthOrHeight = 0.5f;

            var panel = Panel(canvasObject.transform, "Toolbar", new Vector2(1, 1), new Vector2(1, 1), new Vector2(1, 1),
                new Vector2(-24, -24), new Vector2(520, 140));
            // Buttons already carry their own backgrounds; a full-width bar
            // here is pure overdraw on the mobile software renderer.
            var strip = Panel(panel, "Status Plate", new Vector2(0, 1), new Vector2(0, 1), new Vector2(0, 1),
                new Vector2(8, -78), new Vector2(496, 44));
            strip.gameObject.AddComponent<Image>().color = new Color(0.04f, 0.07f, 0.14f, 0.8f);

            float x = 12;
            Button(panel, "1x", ref x, () => bridge.SetSpeedMode(PresentationSpeedMode.Normal));
            Button(panel, "2x", ref x, () => bridge.SetSpeedMode(PresentationSpeedMode.Double));
            Button(panel, "极速", ref x, () => bridge.SetSpeedMode(PresentationSpeedMode.Instant));
            Button(panel, "跳过 ⏭", ref x, () => bridge.RequestSkipCurrent(), 120);

            shownMode = bridge.SpeedMode;
            status = Text(panel, "演出速度：" + Label(shownMode), 12, -82, 496, 50);
            status.alignment = TextAnchor.MiddleLeft;
        }

        private void OnDestroy()
        {
            if (canvasObject != null) Destroy(canvasObject);
            canvasObject = null;
            status = null;
        }

        private static string Label(PresentationSpeedMode mode) => mode switch
        {
            PresentationSpeedMode.Double => "2x",
            PresentationSpeedMode.Instant => "极速",
            _ => "1x"
        };

        private static RectTransform Panel(Transform parent, string name, Vector2 anchorMin, Vector2 anchorMax,
            Vector2 pivot, Vector2 anchoredPosition, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rect = go.GetComponent<RectTransform>();
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.pivot = pivot;
            rect.anchoredPosition = anchoredPosition;
            rect.sizeDelta = size;
            return rect;
        }

        private static void Button(RectTransform parent, string label, ref float x, System.Action onClick, float width = 80)
        {
            var go = new GameObject("Button " + label, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            var rect = go.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(0, 1);
            rect.anchorMax = new Vector2(0, 1);
            rect.pivot = new Vector2(0, 1);
            rect.anchoredPosition = new Vector2(x, -12);
            rect.sizeDelta = new Vector2(width, 60);
            go.GetComponent<Image>().color = new Color(0.12f, 0.24f, 0.44f, 1f);
            go.GetComponent<Button>().onClick.AddListener(() => onClick());
            var text = Text(go.transform as RectTransform, label, 0, 0, width, 58);
            text.alignment = TextAnchor.MiddleCenter;
            x += width + 8;
        }

        private static Text Text(RectTransform parent, string value, float x, float y, float width, float height)
        {
            var go = new GameObject("Text", typeof(RectTransform), typeof(Text));
            go.transform.SetParent(parent, false);
            var rect = go.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(0, 1);
            rect.anchorMax = new Vector2(0, 1);
            rect.pivot = new Vector2(0, 1);
            rect.anchoredPosition = new Vector2(x, y);
            rect.sizeDelta = new Vector2(width, height);
            var text = go.GetComponent<Text>();
            text.font = UiFontProvider.Create(24);
            text.fontSize = 18;
            text.color = Color.white;
            text.text = value;
            return text;
        }
    }
}
