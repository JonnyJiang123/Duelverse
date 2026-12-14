using UnityEngine;
using UnityEngine.EventSystems;
using Duelverse.Input;

namespace Duelverse.UI
{
    /// <summary>Routes single-finger drags, two-finger pinch and wheel input to the gallery.</summary>
    public sealed class MonsterGalleryInput : MonoBehaviour, IDragHandler, IScrollHandler
    {
        private MonsterGalleryUi gallery;

        public void Configure(MonsterGalleryUi owner) => gallery = owner;

        private void Update()
        {
            if (gallery == null) return;
            if (MobilePointerInput.TryPinch(out float delta, out _))
                gallery.Zoom(delta * .02f);
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (gallery != null && MobilePointerInput.TouchCount < 2) gallery.Rotate(eventData.delta);
        }

        public void OnScroll(PointerEventData eventData)
        {
            if (gallery != null) gallery.Zoom(eventData.scrollDelta.y);
        }
    }
}
