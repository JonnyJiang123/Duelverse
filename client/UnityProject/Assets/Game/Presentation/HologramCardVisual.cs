using UnityEngine;

namespace Duelverse.Presentation
{
    public sealed class HologramCardVisual : MonoBehaviour
    {
        [SerializeField] private Renderer front;
        [SerializeField] private TextMesh label;
        public void Configure(Renderer face, TextMesh cardLabel) { front = face; label = cardLabel; }
        public void SetCard(uint cardId, Texture face)
        {
            label.text = cardId.ToString();
            if (face == null) return;
            var properties = new MaterialPropertyBlock();
            front.GetPropertyBlock(properties);
            properties.SetTexture("_BaseMap", face);
            front.SetPropertyBlock(properties);
        }
    }
}
