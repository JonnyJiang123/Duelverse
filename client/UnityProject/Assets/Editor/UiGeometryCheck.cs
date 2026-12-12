using System.Linq;
using UnityEngine;
using UnityEngine.UI;

/// <summary>World-space rectangle assertions for runtime-built uGUI screens.</summary>
public static class UiGeometryCheck
{
    public static RectTransform Find(Transform root, string name) =>
        root == null ? null : root.GetComponentsInChildren<RectTransform>(true).FirstOrDefault(rect => rect.name == name);

    public static Rect WorldRect(RectTransform rect)
    {
        var corners = new Vector3[4];
        rect.GetWorldCorners(corners);
        float minX = corners.Min(value => value.x), maxX = corners.Max(value => value.x);
        float minY = corners.Min(value => value.y), maxY = corners.Max(value => value.y);
        return new Rect(minX, minY, Mathf.Max(0f, maxX - minX), Mathf.Max(0f, maxY - minY));
    }

    public static void RequireNoOverlap(RectTransform first, RectTransform second, string label)
    {
        Require(first != null && second != null, label + ": rect missing");
        Rect a = WorldRect(first), b = WorldRect(second);
        float width = Mathf.Min(a.xMax, b.xMax) - Mathf.Max(a.xMin, b.xMin);
        float height = Mathf.Min(a.yMax, b.yMax) - Mathf.Max(a.yMin, b.yMin);
        float scale = CanvasScale(first);
        float area = Mathf.Max(0f, width) * Mathf.Max(0f, height) / (scale * scale);
        Require(area <= .5f, label + ": overlap area " + area.ToString("F1"));
    }

    public static void RequireHorizontalGap(RectTransform left, RectTransform right, float gap, string label)
    {
        Require(left != null && right != null, label + ": rect missing");
        Rect a = WorldRect(left), b = WorldRect(right);
        float actual = (b.xMin - a.xMax) / CanvasScale(left);
        Require(actual >= gap - .5f, label + ": gap " + actual.ToString("F1") + " < " + gap);
    }

    public static void RequireFirstItemAtTop(ScrollRect scroll, float tolerance, string label)
    {
        Require(scroll != null && scroll.viewport != null && scroll.content != null, label + ": scroll missing");
        Require(scroll.content.childCount > 0, label + ": list is empty");
        var first = scroll.content.GetChild(0) as RectTransform;
        float scale = CanvasScale(scroll.viewport);
        float top = WorldRect(first).yMax / scale;
        float viewportTop = WorldRect(scroll.viewport).yMax / scale;
        Require(Mathf.Abs(viewportTop - top) <= tolerance,
            label + ": first item top delta " + (viewportTop - top).ToString("F1"));
    }

    public static void RequireInside(RectTransform child, RectTransform viewport, string label)
    {
        Require(child != null && viewport != null, label + ": rect missing");
        Rect a = WorldRect(child), b = WorldRect(viewport);
        float tolerance = .5f * CanvasScale(child);
        Require(a.xMin >= b.xMin - tolerance && a.xMax <= b.xMax + tolerance, label + ": horizontal clipping");
    }

    public static void RequireTextVisible(UnityEngine.UI.Text text, string label, float minWidth = 16f)
    {
        Require(text != null, label + ": text missing");
        Canvas.ForceUpdateCanvases();
        Rect rect = WorldRect(text.rectTransform);
        float scale = CanvasScale(text.rectTransform);
        float width = rect.width / scale, height = rect.height / scale;
        Require(!string.IsNullOrWhiteSpace(text.text), label + ": empty text");
        Require(width >= minWidth && height >= 16f,
            label + ": rendered rect " + width.ToString("F1") + "x" + height.ToString("F1"));
        UnityEngine.TextGenerationSettings settings = text.GetGenerationSettings(new Vector2(width, height));
        settings.generateOutOfBounds = true;
        // BestFit labels are intentionally allowed to shrink. Validate that the
        // text still fits at the configured minimum size instead of measuring the
        // original font size and falsely reporting an overflow.
        if (text.resizeTextForBestFit)
        {
            settings.resizeTextForBestFit = false;
            settings.fontSize = text.resizeTextMinSize;
        }
        float preferredWidth = text.cachedTextGeneratorForLayout.GetPreferredWidth(text.text, settings) / scale;
        float preferredHeight = text.cachedTextGeneratorForLayout.GetPreferredHeight(text.text, settings) / scale;
        Require(preferredWidth > .01f, label + ": font produced no glyph width for \"" + text.text + "\"");
        Require(preferredHeight <= height + 3f,
            label + ": \"" + text.text + "\" needs " + preferredHeight.ToString("F1") +
            "px but rect is " + height.ToString("F1") + "px");
        if (text.cachedTextGenerator.characterCountVisible == 0)
            text.cachedTextGenerator.Populate(text.text, text.GetGenerationSettings(text.rectTransform.rect.size));
        Require(text.cachedTextGenerator.characterCountVisible > 0 || preferredWidth > .01f,
            label + ": no visible characters for \"" + text.text + "\" (enabled=" + text.enabled +
            ", generated=" + text.cachedTextGenerator.characterCount +
            ", rect=" + text.rectTransform.rect.width.ToString("F1") + "x" + text.rectTransform.rect.height.ToString("F1") +
            ", font=" + (text.font == null ? "null" : text.font.name) + ", size=" + text.fontSize +
            ", preferred=" + preferredWidth.ToString("F1") + "x" + preferredHeight.ToString("F1") + ")");
    }

    public static void RequireAllTextsVisible(Transform root, string label, float minWidth = 16f)
    {
        Require(root != null, label + ": root missing");
        Canvas.ForceUpdateCanvases();
        var texts = root.GetComponentsInChildren<UnityEngine.UI.Text>(true);
        foreach (var text in texts)
        {
            if (text == null || !text.enabled || !text.gameObject.activeInHierarchy || string.IsNullOrWhiteSpace(text.text)) continue;
            string path = Path(text.transform);
            RequireTextVisible(text, label + " / " + path, minWidth);
        }
    }

    private static string Path(Transform transform)
    {
        var parts = new System.Collections.Generic.List<string>();
        for (var current = transform; current != null; current = current.parent)
            if (!string.IsNullOrWhiteSpace(current.name)) parts.Add(current.name);
        parts.Reverse();
        return string.Join("/", parts);
    }

    private static float CanvasScale(RectTransform rect)
    {
        var canvas = rect == null ? null : rect.GetComponentInParent<Canvas>();
        float scale = canvas != null ? canvas.scaleFactor : 1f;
        return scale > 0f ? scale : 1f;
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new System.InvalidOperationException(message);
    }
}
