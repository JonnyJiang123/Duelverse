using Duelverse.Core;
using UnityEngine;
using UnityEngine.EventSystems;

namespace Duelverse.UI
{
    public sealed class DeckCardDragSource : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        private DeckBuilderUi owner;
        private uint cardId;
        private RectTransform rect;
        private Vector2 startPosition;

        public void Configure(DeckBuilderUi value,uint id)
        {
            owner=value; cardId=id; rect=GetComponent<RectTransform>();
        }
        public void OnBeginDrag(PointerEventData eventData)
        {
            startPosition=rect.anchoredPosition; rect.localScale=Vector3.one*.94f;
        }
        public void OnDrag(PointerEventData eventData) { }
        public void OnEndDrag(PointerEventData eventData)
        {
            rect.anchoredPosition=startPosition; rect.localScale=Vector3.one;
            foreach(var zone in FindObjectsByType<DeckDropZone>(FindObjectsSortMode.None))
                if(RectTransformUtility.RectangleContainsScreenPoint(zone.Rect,eventData.position,eventData.pressEventCamera))
                {
                    owner.TryAdd(cardId,zone.Section,out string message);
                    owner.ShowStatus(message);
                    return;
                }
        }
    }

    public sealed class DeckDropZone : MonoBehaviour, IDropHandler
    {
        private DeckBuilderUi owner;
        public DeckSection Section { get; private set; }
        public RectTransform Rect { get; private set; }
        public void Configure(DeckBuilderUi value,DeckSection section)
        {
            owner=value; Section=section; Rect=GetComponent<RectTransform>();
        }
        public void OnDrop(PointerEventData eventData)
        {
            var source=eventData.pointerDrag == null ? null : eventData.pointerDrag.GetComponent<DeckCardDragSource>();
            if(source==null) return;
            uint cardId=source.GetComponent<DeckCardButton>().CardId;
            owner.TryAdd(cardId,Section,out string message); owner.ShowStatus(message);
        }
    }

    public sealed class DeckCardButton : MonoBehaviour
    {
        public uint CardId { get; private set; }
        public void Configure(uint id){CardId=id;}
    }
}
