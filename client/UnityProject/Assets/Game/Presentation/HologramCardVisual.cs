using System.Collections.Generic;
using UnityEngine;

namespace Duelverse.Presentation
{
    public sealed class HologramCardVisual : MonoBehaviour
    {
        // One shared procedural frame keeps VRAM O(1) as the catalogue grows; the
        // per-card hue arrives as a MaterialPropertyBlock tint instead of a new texture.
        private static Texture2D sharedFace;
        private static MaterialPropertyBlock properties;
        [SerializeField] private Renderer front;
        [SerializeField] private TextMesh label;
        public void Configure(Renderer face, TextMesh cardLabel) { front = face; label = cardLabel; }
        public void SetCard(uint cardId, Texture face, long cardType = 0)
        {
            label.text = cardId.ToString();
            if (face == null) face = SharedFace();
            if (properties == null) properties = new MaterialPropertyBlock();
            front.GetPropertyBlock(properties);
            properties.Clear();
            properties.SetTexture("_BaseMap", face);
            properties.SetTexture("_MainTex", face);
            bool monster = (cardType & 0x1) != 0;
            bool spell = (cardType & 0x2) != 0;
            bool trap = (cardType & 0x4) != 0;
            Color band = monster ? new Color(1f,.66f,.18f,1f) :
                spell ? new Color(.24f,.92f,.55f,1f) :
                trap ? new Color(1f,.33f,.58f,1f) :
                new Color(.55f,.78f,1f,1f);
            properties.SetColor("_BaseColor", band);
            properties.SetColor("_EmissionColor", band * .12f);
            front.SetPropertyBlock(properties);
        }

        /// <summary>Original procedural card frame used where no authored face exists.</summary>
        private static Texture2D SharedFace()
        {
            if (sharedFace != null) return sharedFace;
            const int width = 128, height = 160;
            var texture = new Texture2D(width,height,TextureFormat.RGBA32,false)
            {
                name = "Duelverse Shared Card Frame",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            Color accent = new Color(.86f,.92f,1f);
            Color dark = new Color(.10f,.13f,.20f);
            var pixels = new Color32[width*height];
            int borderInset = Mathf.Max(1, width / 26);
            int frameInset = Mathf.Max(2, width / 12);
            for(int y=0;y<height;y++) for(int x=0;x<width;x++)
            {
                bool border = x<borderInset || y<borderInset || x>=width-borderInset || y>=height-borderInset;
                bool frame = x<frameInset || y<frameInset || x>=width-frameInset || y>=height-frameInset;
                float distance = Vector2.Distance(new Vector2(x,y),new Vector2(width*.5f,height*.46f));
                float ring = Mathf.Clamp01(1f-Mathf.Abs(distance-height*.30f)/(height*.057f));
                float gradient = y/(float)height;
                Color color = border ? new Color(.06f,.08f,.13f) :
                    Color.Lerp(dark,accent*(.35f+.4f*gradient),Mathf.Clamp01(ring*.9f+gradient*.2f));
                if(frame && !border) color = Color.Lerp(color,new Color(1f,.82f,.3f),Mathf.Clamp01(1f-distance/(height*.47f))*.25f);
                pixels[y*width+x]=color;
            }
            texture.SetPixels32(pixels);
            texture.Apply(false,true);
            sharedFace=texture;
            return texture;
        }
    }
}
