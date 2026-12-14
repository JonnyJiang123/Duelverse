using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Duelverse.UI
{
    public sealed class HandFanCard : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler,
        IPointerDownHandler, IPointerUpHandler, IPointerClickHandler
    {
        public Action<HandFanCard> Clicked;
        public Action<HandFanCard> LongPressed;
        public Action<HandFanCard, bool> Hovered;
        public RectTransform Rect { get; private set; }
        public Image Border { get; private set; }
        public uint Sequence { get; private set; }
        private Vector2 rest;
        private bool pressed;
        private float pressedAt;
        private bool longPressed;
        public void Initialize(uint sequence, RectTransform rect, Image border)
        { Sequence = sequence; Rect = rect; Border = border; rest = rect.anchoredPosition; }
        public void OnPointerEnter(PointerEventData eventData)
        {
            if (pressed) return;
            Raise(true);
            Hovered?.Invoke(this, true);
        }
        public void OnPointerExit(PointerEventData eventData)
        {
            if (pressed || longPressed) return;
            Raise(false);
            Hovered?.Invoke(this, false);
        }
        public void OnPointerDown(PointerEventData eventData)
        {
            if (eventData != null && eventData.button != PointerEventData.InputButton.Left) return;
            pressed = true;
            longPressed = false;
            pressedAt = Time.unscaledTime;
            Raise(true);
        }
        public void OnPointerUp(PointerEventData eventData)
        {
            if (!pressed || (eventData != null && eventData.button != PointerEventData.InputButton.Left)) return;
            pressed = false;
            if (Time.unscaledTime - pressedAt >= .35f)
            {
                longPressed = true;
                LongPressed?.Invoke(this);
            }
        }
        public void OnPointerClick(PointerEventData eventData)
        {
            if (eventData != null && eventData.button != PointerEventData.InputButton.Left) return;
            if (longPressed)
            {
                longPressed = false;
                Raise(false);
                return;
            }
            Clicked?.Invoke(this);
        }
        public void Raise(bool value)
        {
            if (Rect == null) return;
            Rect.anchoredPosition = value ? rest + Vector2.up * 35 : rest;
            Rect.localScale = value ? Vector3.one * 1.12f : Vector3.one;
            if (value) transform.SetAsLastSibling();
        }
    }
}
