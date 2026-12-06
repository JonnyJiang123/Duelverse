using UnityEngine;
using UnityEngine.EventSystems;

namespace Duelverse.UI
{
    /// <summary>Routes pointer drags and wheel input from the RenderTexture surface to the gallery.</summary>
    public sealed class MonsterGalleryInput : MonoBehaviour, IDragHandler, IScrollHandler
    {
        private MonsterGalleryUi gallery;

        public void Configure(MonsterGalleryUi owner) => gallery = owner;

        public void OnDrag(PointerEventData eventData)
        {
            if (gallery != null) gallery.Rotate(eventData.delta);
        }

        public void OnScroll(PointerEventData eventData)
        {
            if (gallery != null) gallery.Zoom(eventData.scrollDelta.y);
        }
    }
}
