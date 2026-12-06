using UnityEngine;
using UnityEngine.Rendering;

namespace Duelverse.Presentation
{
    /// <summary>Ground rune or shockwave decal layered under instanced VFX particles.</summary>
    public sealed class DuelVfxDecal : MonoBehaviour
    {
        private MaterialPropertyBlock decalProperties;
        private DuelVfxKind kind;
        private DuelVfxElement element;
        private MeshRenderer meshRenderer;
        private Material material;
        private float born;

        public static DuelVfxDecal Create(DuelVfxKind kind,DuelVfxElement element,Transform parent)
        {
            var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            quad.name = kind == DuelVfxKind.ImpactBurst ? "Impact Shockwave" : "Summon Rune Circle";
            quad.transform.SetParent(parent,false);
            quad.transform.localPosition = new Vector3(0,.025f,0);
            quad.transform.localRotation = Quaternion.Euler(90,0,0);
            quad.transform.localScale = Vector3.one * (kind==DuelVfxKind.ImpactBurst ? .5f : 2.8f);
            Object.Destroy(quad.GetComponent<Collider>());
            var decal = quad.AddComponent<DuelVfxDecal>();
            decal.Configure(kind,element);
            return decal;
        }

        private void Configure(DuelVfxKind decalKind,DuelVfxElement decalElement)
        {
            kind=decalKind;element=decalElement;born=Time.time;
            meshRenderer=GetComponent<MeshRenderer>();
            meshRenderer.shadowCastingMode=ShadowCastingMode.Off;meshRenderer.receiveShadows=false;
            material=new Material(DuelVfxTextures.Decal(element)){hideFlags=HideFlags.DontSave};
            material.SetTexture("_BaseMap",kind==DuelVfxKind.ImpactBurst?DuelVfxTextures.Shockwave:DuelVfxTextures.RuneCircle);
            material.SetTexture("_MainTex",kind==DuelVfxKind.ImpactBurst?DuelVfxTextures.Shockwave:DuelVfxTextures.RuneCircle);
            meshRenderer.sharedMaterial=material;
        }

        private void Update()
        {
            float elapsed=Time.time-born;
            if(kind==DuelVfxKind.SummonCircle)
            {
                transform.localRotation=Quaternion.Euler(90,elapsed*32f,0);
                float pulse=2.75f+Mathf.Sin(elapsed*4.2f)*.18f;
                transform.localScale=new Vector3(pulse,pulse,1f);
            }
            else
            {
                float t=Mathf.Clamp01(elapsed/1.05f);
                float scale=Mathf.Lerp(.6f,4.2f,t*t*.7f+t*.3f);
                transform.localScale=new Vector3(scale,scale,1f);
                var color=element==DuelVfxElement.Light?new Color(1.4f,.8f,.2f,1-t):new Color(.5f,.2f,1.5f,1-t);
                if (decalProperties == null) decalProperties = new MaterialPropertyBlock();
                decalProperties.SetColor("_BaseColor",color);
                meshRenderer.SetPropertyBlock(decalProperties);
            }
        }

        private void OnDestroy()
        {
            if(material!=null)Destroy(material);
        }
    }
}
