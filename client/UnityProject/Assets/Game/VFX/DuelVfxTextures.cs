using UnityEngine;
using UnityEngine.Rendering;

namespace Duelverse.Presentation
{
    /// <summary>Procedural, original VFX textures; no third-party imagery is shipped.</summary>
    public static class DuelVfxTextures
    {
        private static Texture2D softGlow, runeCircle, shockwave, beamStreak;
        private static Material decalLight, decalDark;

        public static Texture2D SoftGlow => softGlow != null ? softGlow : softGlow = Generate(128, SoftGlowPixel);
        public static Texture2D RuneCircle => runeCircle != null ? runeCircle : runeCircle = Generate(256, RunePixel);
        public static Texture2D Shockwave => shockwave != null ? shockwave : shockwave = Generate(256, ShockwavePixel);
        public static Texture2D BeamStreak => beamStreak != null ? beamStreak : beamStreak = Generate(256, BeamPixel);

        public static Material Decal(DuelVfxElement element)
        {
            if (element == DuelVfxElement.Light && decalLight != null) return decalLight;
            if (element == DuelVfxElement.Dark && decalDark != null) return decalDark;
            var shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null) shader = Shader.Find("Sprites/Default");
            var material = new Material(shader) { name = "Duelverse Decal "+element, hideFlags = HideFlags.DontSave };
            material.SetTexture("_BaseMap",RuneCircle);
            material.SetTexture("_MainTex",RuneCircle);
            material.SetColor("_BaseColor",element==DuelVfxElement.Light ? new Color(1.2f,.7f,.16f,.85f) : new Color(.4f,.2f,1.4f,.85f));
            material.SetFloat("_Surface",1); material.SetFloat("_Blend",1);
            material.SetFloat("_SrcBlend",(float)BlendMode.SrcAlpha); material.SetFloat("_DstBlend",(float)BlendMode.One);
            material.SetFloat("_ZWrite",0); material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.renderQueue=(int)RenderQueue.Transparent;
            if (element == DuelVfxElement.Light) decalLight = material; else decalDark = material;
            return material;
        }

        private static Texture2D Generate(int size,System.Func<float,float,Color32> pixel)
        {
            var texture = new Texture2D(size,size,TextureFormat.RGBA32,false)
            { wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Bilinear,hideFlags=HideFlags.DontSave };
            var pixels=new Color32[size*size];
            for(int y=0;y<size;y++) for(int x=0;x<size;x++)
                pixels[y*size+x]=pixel(x/(float)(size-1),y/(float)(size-1));
            // Keep the CPU copy readable so the Editor VFX builder can serialize
            // the same authored textures into importable PNG assets.
            texture.SetPixels32(pixels); texture.Apply(false); return texture;
        }
        private static Color32 SoftGlowPixel(float x,float y)
        {
            float d=Vector2.Distance(new Vector2(x,y),new Vector2(.5f,.5f))/.5f;
            float inner=Mathf.Clamp01(1f-d), alpha=inner*inner*(3f-2f*inner);
            float core=Mathf.Clamp01(1f-d*3.2f);
            byte rgb=(byte)Mathf.RoundToInt(Mathf.Clamp01(alpha*.8f+core*.2f)*255f);
            return new Color32(rgb,rgb,rgb,(byte)Mathf.RoundToInt(alpha*255f));
        }
        private static Color32 RunePixel(float x,float y)
        {
            Vector2 p=new Vector2(x-.5f,y-.5f);float radius=p.magnitude/.5f;float angle=Mathf.Atan2(p.y,p.x);
            bool outer=Mathf.Abs(radius-.86f)<.018f||Mathf.Abs(radius-.70f)<.012f;
            bool inner=Mathf.Abs(radius-.44f)<.014f;
            float hex=Mathf.Abs(Mathf.Cos(angle*3f));
            bool star=(radius>.18f&&radius<.66f&&hex>.90f);
            bool spokes=radius>.16f&&radius<.68f&&Mathf.Abs(Mathf.Sin(angle*6f))>.985f;
            bool arc=radius>.72f&&radius<.83f&&Mathf.Repeat(angle/6.28318f*48f,1f)<.13f;
            if(!(outer||inner||star||spokes||arc)) return new Color32(0,0,0,0);
            float edge=1f-Mathf.Clamp01(radius);
            return new Color32(255,225,160,(byte)Mathf.RoundToInt(Mathf.Clamp01(.55f+edge)*255f));
        }
        private static Color32 ShockwavePixel(float x,float y)
        {
            float d=Vector2.Distance(new Vector2(x,y),new Vector2(.5f,.5f))/.5f;
            float ring=Mathf.Clamp01(1f-Mathf.Abs(d-.78f)/.16f);
            float alpha=ring*ring*(3f-2f*ring);
            return new Color32(255,240,190,(byte)Mathf.RoundToInt(alpha*255f));
        }
        private static Color32 BeamPixel(float x,float y)
        {
            // U follows the beam length and V is the radial width for
            // LineRenderer.Stretch. Keep RGB white everywhere so additive
            // blending can never paint a black rectangle behind the beam.
            float along=Mathf.Abs(x-.5f)*2f;
            float across=Mathf.Abs(y-.5f)*2f;
            float radial=Mathf.Clamp01(1f-across);
            radial*=radial;
            float ends=Mathf.SmoothStep(0f,1f,Mathf.Clamp01(x/.09f))
                *Mathf.SmoothStep(0f,1f,Mathf.Clamp01((1f-x)/.09f));
            float core=Mathf.Clamp01(1f-across*4f);
            float alpha=Mathf.Clamp01(radial*.82f+core*.18f)*ends;
            return new Color32(255,255,255,(byte)Mathf.RoundToInt(alpha*255f));
        }
    }
}
