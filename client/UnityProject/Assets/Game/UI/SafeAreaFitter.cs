using System.Collections.Generic;
using UnityEngine;

namespace Duelverse.UI
{
    /// <summary>
    /// Fits UI content inside Screen.safeArea (notches, punch holes and gesture
    /// bars). A Canvas root cannot be re-anchored directly because Unity drives
    /// its RectTransform to the full screen, so a Canvas root gets a generated
    /// "Safe Area" container and every direct child is adopted into it. Nested
    /// RectTransforms are fitted in place.
    /// </summary>
    [RequireComponent(typeof(RectTransform))]
    public sealed class SafeAreaFitter : MonoBehaviour
    {
        [SerializeField] private float leftPadding;
        [SerializeField] private float rightPadding;
        [SerializeField] private float topPadding;
        [SerializeField] private float bottomPadding;

        private RectTransform rect;
        private RectTransform content;
        private bool canvasRoot;
        private Rect lastSafeArea;
        private Vector2Int lastScreen;
        private readonly List<RectTransform> children = new List<RectTransform>();

        public Rect SafeArea => Screen.safeArea;
        public RectTransform Content => content;
        public bool IsCanvasRoot => canvasRoot;

        private void Awake()
        {
            rect = GetComponent<RectTransform>();
            canvasRoot = GetComponent<Canvas>() != null;
            if (canvasRoot) EnsureContent();
        }

        private void OnEnable()
        {
            if (rect == null) rect = GetComponent<RectTransform>();
            if (rect == null) return;
            canvasRoot = GetComponent<Canvas>() != null;
            if (canvasRoot) EnsureContent();
            Apply();
        }

        private void LateUpdate()
        {
            if (rect == null) return;
            if (canvasRoot) AdoptChildren();
            if (Screen.safeArea != lastSafeArea ||
                lastScreen.x != Screen.width || lastScreen.y != Screen.height ||
                content == null && canvasRoot)
                Apply();
        }

        private void EnsureContent()
        {
            if (content != null) return;
            var child = new GameObject("Safe Area", typeof(RectTransform));
            content = child.GetComponent<RectTransform>();
            content.SetParent(rect, false);
            content.anchorMin = Vector2.zero;
            content.anchorMax = Vector2.one;
            content.offsetMin = Vector2.zero;
            content.offsetMax = Vector2.zero;
            content.SetAsFirstSibling();
        }

        private void AdoptChildren()
        {
            if (content == null) return;
            children.Clear();
            for (int index = 0; index < rect.childCount; index++)
            {
                if (rect.GetChild(index) is RectTransform child && child != content)
                    children.Add(child);
            }
            foreach (RectTransform child in children)
            {
                if (child == null || child.parent != rect) continue;
                child.SetParent(content, false);
            }
        }

        public void Apply()
        {
            if (rect == null) rect = GetComponent<RectTransform>();
            if (rect == null || Screen.width <= 0 || Screen.height <= 0) return;
            if (canvasRoot && content == null) EnsureContent();
            var target = canvasRoot ? content : rect;
            if (target == null) return;
            Rect safe = Screen.safeArea;
            lastSafeArea = safe;
            lastScreen = new Vector2Int(Screen.width, Screen.height);
            Vector2 min = safe.position;
            Vector2 max = safe.position + safe.size;
            min.x = Mathf.Clamp(min.x + leftPadding, 0, Screen.width);
            max.x = Mathf.Clamp(max.x - rightPadding, 0, Screen.width);
            min.y = Mathf.Clamp(min.y + bottomPadding, 0, Screen.height);
            max.y = Mathf.Clamp(max.y - topPadding, 0, Screen.height);
            target.anchorMin = new Vector2(min.x / Screen.width, min.y / Screen.height);
            target.anchorMax = new Vector2(max.x / Screen.width, max.y / Screen.height);
            target.offsetMin = Vector2.zero;
            target.offsetMax = Vector2.zero;
        }
    }
}
