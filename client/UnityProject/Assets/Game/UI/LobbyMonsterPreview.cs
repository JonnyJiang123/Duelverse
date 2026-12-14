using System;
using Duelverse.Presentation;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Duelverse.UI
{
    /// <summary>Lobby-side rotating 3D ace preview rendered into a RawImage.</summary>
    public sealed class LobbyMonsterPreview : MonoBehaviour, IDragHandler, IPointerDownHandler
    {
        private Camera previewCamera;
        private RenderTexture texture;
        private GameObject model;
        private GameObject stage;
        private float yaw = 25f;
        private RawImage target;
        private bool rotating;
        public float CurrentYaw => yaw;
        public uint AceCode { get; private set; }

        public void Bind(MonsterGalleryCatalog catalog, RawImage rawImage, uint cardCode = 90000001)
        {
            target = rawImage ?? throw new ArgumentNullException(nameof(rawImage));
            if (catalog == null) { rawImage.color = new Color(.02f,.04f,.08f); return; }
            GameObject prefab = null;
            foreach (var entry in catalog.Entries)
                if (entry != null && entry.cardCode == cardCode) { prefab = entry.prefab; break; }
            if (prefab == null && catalog.Entries.Count > 0) prefab = catalog.Entries[0].prefab;
            if (prefab == null) return;
            // World-space stage far from the playable area: the preview never
            // inherits CanvasScaler scaling (which shrank it to 1/3 after
            // returning from the gallery) and the main camera can never see it.
            stage = new GameObject("Lobby Ace Stage");
            stage.transform.position = new Vector3(0f, -5000f, 0f);
            model = Instantiate(prefab, stage.transform);
            model.name = "Lobby Ace " + cardCode;
            AceCode = cardCode;
            MonsterVisualFactory.PreparePreviewModel(model);
            model.transform.localPosition = Vector3.zero;
            model.transform.localRotation = Quaternion.Euler(0f, 180f + yaw, 0f);
            previewCamera = new GameObject("Lobby Preview Camera", typeof(Camera)).GetComponent<Camera>();
            previewCamera.transform.SetParent(stage.transform, false);
            previewCamera.clearFlags = CameraClearFlags.SolidColor;
            previewCamera.backgroundColor = new Color(.006f,.014f,.035f);
            previewCamera.fieldOfView = 34f;
            previewCamera.farClipPlane = 50f;
            previewCamera.cullingMask = ~0;
            texture = new RenderTexture(384, 480, 16, RenderTextureFormat.ARGB32) { name = "Lobby Ace RenderTexture" };
            texture.Create();
            previewCamera.targetTexture = texture;
            previewCamera.enabled = false;
            rawImage.texture = texture;
            rawImage.color = Color.white;
            var lightObject = new GameObject("Lobby Preview Light", typeof(Light));
            lightObject.transform.SetParent(stage.transform, false);
            var light = lightObject.GetComponent<Light>();
            light.type = LightType.Directional; light.intensity = 1.4f;
            lightObject.transform.rotation = Quaternion.Euler(40,-35,0);
            var rim = new GameObject("Lobby Preview Rim", typeof(Light));
            rim.transform.SetParent(stage.transform, false);
            var rimLight = rim.GetComponent<Light>();
            rimLight.type = LightType.Directional; rimLight.intensity = .8f;
            rimLight.color = new Color(.35f,.7f,1f);
            rim.transform.rotation = Quaternion.Euler(15,150,0);
            var animator = model.GetComponentInChildren<Animator>();
            if (animator != null)
            {
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                if (animator.runtimeAnimatorController != null) animator.CrossFade("Idle",0f);
            }
            UpdateCamera();
            previewCamera.Render();
        }

        public void OnPointerDown(PointerEventData eventData) { if (target != null) target.raycastTarget = true; }
        public void OnDrag(PointerEventData eventData)
        {
            if (eventData == null) return;
            rotating = true;
            yaw = (yaw - eventData.delta.x * .35f) % 360f;
            if (model != null) model.transform.localRotation = Quaternion.Euler(0,180f + yaw, 0);
        }

        private float idleRenderAt;
        private void Update()
        {
            if (previewCamera == null) return;
            idleRenderAt -= Time.unscaledDeltaTime;
            if (!rotating && idleRenderAt > 0f) return;
            previewCamera.Render();
            idleRenderAt = rotating ? 0f : 1f / 15f;
            rotating = false;
        }

        private void UpdateCamera()
        {
            if (previewCamera == null) return;
            // The model lives under a UI RectTransform, so its world position is
            // not the origin. Focus the orbit camera on the model itself instead
            // of assuming (0,1.2,0), which rendered an empty frame in Player.
            Vector3 pivot = (model != null ? model.transform.position : transform.position) + Vector3.up * 1.2f;
            const float distance = 6f;
            previewCamera.transform.position = pivot + new Vector3(Mathf.Sin(.45f)*distance,1.7f,-Mathf.Cos(.45f)*distance);
            previewCamera.transform.LookAt(pivot);
        }

        public void Release()
        {
            if (previewCamera != null) previewCamera.targetTexture = null;
            if (target != null) target.texture = null;
            if (texture != null) { texture.Release(); Destroy(texture); texture = null; }
            if (stage != null) { Destroy(stage); stage = null; }
            model = null;
        }

        private void OnDestroy() => Release();
    }
}
