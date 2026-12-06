using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Duelverse.UI
{
    public sealed class HandFanCard : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerClickHandler
    {
        public Action<HandFanCard> Clicked;
        public Action<HandFanCard, bool> Hovered;
        public RectTransform Rect { get; private set; }
        public Image Border { get; private set; }
        public uint Sequence { get; private set; }
        private Vector2 rest;
        public void Initialize(uint sequence, RectTransform rect, Image border)
        { Sequence = sequence; Rect = rect; Border = border; rest = rect.anchoredPosition; }
        public void OnPointerEnter(PointerEventData eventData) { Rect.anchoredPosition = rest + Vector2.up * 35; Rect.localScale = Vector3.one * 1.12f; transform.SetAsLastSibling(); Hovered?.Invoke(this, true); }
        public void OnPointerExit(PointerEventData eventData) { Rect.anchoredPosition = rest; Rect.localScale = Vector3.one; Hovered?.Invoke(this, false); }
        public void OnPointerClick(PointerEventData eventData) { if (eventData.button == PointerEventData.InputButton.Left) Clicked?.Invoke(this); }
    }
}
