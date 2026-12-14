using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Duelverse.Core;
using Duelverse.Presentation;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace Duelverse.UI
{
    public enum MonsterGalleryAction { Idle, Summon, Ultimate, Hit, Destroy }

    /// <summary>Lobby-only model and presentation laboratory; it never creates or mutates duel state.</summary>
    public sealed partial class MonsterGalleryUi : MonoBehaviour
    {
        private readonly Dictionary<uint,GameObject> prefabs = new Dictionary<uint,GameObject>();
        private readonly Dictionary<uint,SqliteCard> cards = new Dictionary<uint,SqliteCard>();
        private readonly List<GameObject> socketGuides = new List<GameObject>();
        private PresentationResolver resolver;
        private Action closed;
        private Font font;
        private RectTransform canvas;
        private Transform modelRoot;
        private Button socketButton;
        private GameObject currentModel;
        private GameObject target;
        private Animator currentAnimator;
        private Camera galleryCamera;
        private RenderTexture previewTexture;
        private PresentationDirector director;
        private PresentationTemplate lastTemplate;
        private Text title;
        private Text details;
        private Text status;
        private RawImage viewport;
        private ScrollRect monsterListScroll;
        private uint currentCardId;
        private float yaw, pitch = 16, distance = 6.2f;
        private Vector3 cameraPivot = new Vector3(0,1.25f,0);
        private float minimumDistance = 3.4f, maximumDistance = 10f;
        private bool socketsVisible;
        private bool allCompleted;
        private int playedUltimateCount;
        private float lastInteraction;

        public bool Ready { get; private set; }
        public int MonsterCount => prefabs.Count;
        public IReadOnlyList<uint> MonsterIds => prefabs.Keys.OrderBy(id=>id).ToArray();
        public uint CurrentCardId => currentCardId;
        public float CameraYaw => yaw;
        public float CameraPitch => pitch;
        public float CameraDistance => distance;
        public float CameraMinimumDistance => minimumDistance;
        public float CameraMaximumDistance => maximumDistance;
        public bool SocketsVisible => socketsVisible;
        public int SocketGuideCount => socketGuides.Count;
        public MonsterGalleryAction LastAction { get; private set; }
        public bool IsPlayingAll => playingAll;
        public bool AllUltimatesCompleted => allCompleted;
        public int PlayedUltimateCount => playedUltimateCount;
        public PresentationDirector Director => director;
        private bool playingAll;

        public void Bind(IReadOnlyList<SqliteCard> cardCatalog,IReadOnlyList<MonsterGalleryCatalog.Entry> catalog,
            PresentationResolver presentationResolver,Action onClosed)
        {
            if(cardCatalog==null) throw new ArgumentNullException(nameof(cardCatalog));
            if(catalog==null) throw new ArgumentNullException(nameof(catalog));
            resolver=presentationResolver ?? throw new ArgumentNullException(nameof(presentationResolver));
            closed=onClosed;
            foreach(var card in cardCatalog) cards[checked((uint)card.Id)]=card;
            foreach(var entry in catalog)
                if(entry?.prefab!=null) prefabs[entry.cardCode]=entry.prefab;
            if(prefabs.Count==0) throw new InvalidOperationException("Monster gallery requires at least one authored model.");
            BuildUi();
            BuildStage();
            SelectMonster(MonsterIds[0]);
            Ready=true;
        }

        public void SelectMonster(uint cardId)
        {
            TouchInteraction();
            if(!prefabs.TryGetValue(cardId,out var prefab)) throw new ArgumentException("Unknown gallery monster "+cardId,nameof(cardId));
            StopPresentation();
            DestroyCurrentModel();
            currentCardId=cardId;
            currentModel=Instantiate(prefab,modelRoot);
            currentModel.name="Gallery Monster "+cardId;
            MonsterVisualFactory.PreparePreviewModel(currentModel);
            currentModel.transform.localPosition=Vector3.zero;
            currentModel.transform.localRotation=Quaternion.Euler(0,180f,0);
            SetLayerRecursively(currentModel,31);
            currentAnimator=currentModel.GetComponentInChildren<Animator>();
            if(currentAnimator==null) throw new InvalidOperationException("Gallery monster has no Animator: "+cardId);
            currentAnimator.CrossFade("Idle",0f);
            FrameCurrentModel();
            UpdatePresentationTarget();
            cards.TryGetValue(cardId,out var card);
            string name=card==null?cardId.ToString():card.Name;
            title.text=name+" · "+cardId;
            details.text=card==null?"":$"ATK {card.Attack} / DEF {card.Defense} · {AttributeName(checked((uint)card.Attribute))} · 模型与演出独立预览";
            status.text="待机预览";
            UpdateCamera();
            if(socketsVisible) RebuildSocketGuides();
        }

        public void Rotate(Vector2 delta)
        {
            TouchInteraction();
            yaw=(yaw+delta.x*.28f)%360f;
            pitch=Mathf.Clamp(pitch-delta.y*.2f,-12f,72f);
            UpdateCamera();
        }

        public void Zoom(float scrollDelta)
        {
            TouchInteraction();
            distance=Mathf.Clamp(distance-scrollDelta*.35f,minimumDistance,maximumDistance);
            UpdateCamera();
        }

        public void ResetCamera()
        {
            TouchInteraction();
            yaw=0f;
            pitch=16f;
            FrameCurrentModel();
            UpdateCamera();
            status.text="视角已复位 · 单指旋转 · 双指缩放";
        }

        public bool ToggleSockets()
        {
            socketsVisible=!socketsVisible;
            if(socketsVisible) RebuildSocketGuides(); else ClearSocketGuides();
            status.text=socketsVisible?"Socket 辅助线：开":"Socket 辅助线：关";
            if(socketButton!=null)
            {
                var label=socketButton.GetComponentInChildren<Text>();
                if(label!=null)label.text=socketsVisible?"关闭 Socket":"显示 Socket";
            }
            return socketsVisible;
        }

        public void SetSpeedMode(PresentationSpeedMode mode)
        {
            director.SetSpeedMode(mode);
            status.text="演出速度："+(mode==PresentationSpeedMode.Instant?"极速":mode==PresentationSpeedMode.Double?"2x":"1x");
        }

        public bool PlayAction(MonsterGalleryAction action)
        {
            TouchInteraction();
            if(currentModel==null || currentAnimator==null) return false;
            LastAction=action;
            if(action==MonsterGalleryAction.Idle)
            {
                ResetDissolve();
                currentAnimator.CrossFade("Idle",.1f);
                status.text="待机";
                return true;
            }
            if(action==MonsterGalleryAction.Hit || action==MonsterGalleryAction.Destroy)
            {
                if(action==MonsterGalleryAction.Destroy) MonsterDissolveEffect.Begin(currentModel,.8f);
                currentAnimator.SetTrigger(action==MonsterGalleryAction.Hit?"Hit":"Destroy");
                status.text=action==MonsterGalleryAction.Hit?"受击":"破坏";
                return true;
            }
            ResetDissolve();
            var kind=action==MonsterGalleryAction.Summon?PresentationEventKind.Summon:PresentationEventKind.AttackCommitImpact;
            uint attribute=cards.TryGetValue(currentCardId,out var card)?(uint)card.Attribute:0;
            lastTemplate=resolver.Resolve(new PresentationEvent(kind,currentCardId,default),attribute);
            if(lastTemplate==null)
            {
                status.text="没有可用的演出模板";
                return false;
            }
            director.Play(lastTemplate,new PresentationContext(currentModel.transform,target.transform,galleryCamera));
            status.text=action==MonsterGalleryAction.Summon?"召唤演出":"必杀演出 · "+lastTemplate.id;
            return true;
        }

        public void PlayAllUltimates()
        {
            if(!playingAll) StartCoroutine(PlayAllSequence());
        }

        public void Close()
        {
            StopPresentation();
            ClearSocketGuides();
            closed?.Invoke();
            Destroy(gameObject);
        }

        private void OnDestroy()
        {
            StopPresentation();
            ClearSocketGuides();
            if (galleryCamera != null) galleryCamera.targetTexture = null;
            if (viewport != null) viewport.texture = null;
            if (previewTexture != null) { previewTexture.Release(); Destroy(previewTexture); previewTexture = null; }
            font = null;
        }

        private IEnumerator PlayAllSequence()
        {
            playingAll=true; allCompleted=false; playedUltimateCount=0;
            foreach(uint id in MonsterIds)
            {
                SelectMonster(id);
                if(!PlayAction(MonsterGalleryAction.Ultimate)) continue;
                playedUltimateCount++;
                float duration=lastTemplate.duration/director.PlaybackScale+.2f;
                yield return new WaitForSecondsRealtime(duration);
            }
            status.text=$"全部必杀演出完成：{playedUltimateCount}/{MonsterCount}";
            allCompleted=true; playingAll=false;
        }

        private void TouchInteraction()
        {
            lastInteraction=Time.unscaledTime;
        }

        private void Update()
        {
            if(galleryCamera==null)return;
            bool active=playingAll || (director!=null && director.IsPlaying) ||
                Time.unscaledTime-lastInteraction<.5f;
            if(galleryCamera.enabled!=active)galleryCamera.enabled=active;
        }

        private void UpdateCamera()
        {
            if(galleryCamera==null)return;
            float yawRadians=yaw*Mathf.Deg2Rad,pitchRadians=pitch*Mathf.Deg2Rad;
            Vector3 offset=new Vector3(Mathf.Sin(yawRadians)*Mathf.Cos(pitchRadians),Mathf.Sin(pitchRadians),
                -Mathf.Cos(yawRadians)*Mathf.Cos(pitchRadians))*distance;
            galleryCamera.transform.position=cameraPivot+offset;
            galleryCamera.transform.LookAt(cameraPivot);
        }

        private void FrameCurrentModel()
        {
            if(currentModel==null){cameraPivot=new Vector3(0,1.25f,0);distance=6.2f;return;}
            var renderers=currentModel.GetComponentsInChildren<Renderer>(true)
                .Where(renderer=>renderer!=null && renderer.enabled).ToArray();
            if(renderers.Length==0){cameraPivot=new Vector3(0,1.25f,0);return;}
            Bounds bounds=renderers[0].bounds;
            foreach(var renderer in renderers.Skip(1))bounds.Encapsulate(renderer.bounds);
            cameraPivot=bounds.center;
            float radius=Mathf.Max(bounds.extents.x,bounds.extents.y,bounds.extents.z);
            // Use the sphere's near side, not its center: the camera sits at
            // `fit` from the pivot, so the closest surface is `fit - radius`.
            // The extra factor keeps every projected corner inside the 8% safe
            // area even for long models such as the dragon's snout and tail.
            float fit=radius/Mathf.Tan(galleryCamera.fieldOfView*.5f*Mathf.Deg2Rad)*2.35f;
            minimumDistance=Mathf.Max(3.4f,fit*.75f);
            maximumDistance=Mathf.Max(12f,fit*2.2f);
            distance=Mathf.Clamp(fit,minimumDistance,maximumDistance);
        }

        private void UpdatePresentationTarget()
        {
            if(target==null)return;
            Transform anchor=currentModel==null?modelRoot:currentModel.transform;
            Vector3 forward=anchor.forward.sqrMagnitude>.001f?anchor.forward:Vector3.forward;
            // The target lives in the monster's actual forward hemisphere. A
            // fixed +Z target made hound/guard models fire through their spines.
            Vector3 side=Quaternion.Euler(0,24f,0)*forward;
            target.transform.position=anchor.position+side.normalized*4.2f+Vector3.up*1.2f;
        }

        private void ResetDissolve()
        {
            if(currentModel==null)return;
            var effect=currentModel.GetComponent<MonsterDissolveEffect>();
            if(effect!=null)Destroy(effect);
            foreach(var renderer in currentModel.GetComponentsInChildren<Renderer>(true))
            {
                if(!(renderer is MeshRenderer) && !(renderer is SkinnedMeshRenderer))continue;
                foreach(var material in renderer.materials)
                    if(material!=null && material.HasProperty("_Dissolve"))material.SetFloat("_Dissolve",0f);
            }
        }

        private static void SetLayerRecursively(GameObject root,int layer)
        {
            if(root==null)return;
            root.layer=layer;
            foreach(Transform child in root.transform)SetLayerRecursively(child.gameObject,layer);
        }

        private void RebuildSocketGuides()
        {
            ClearSocketGuides();
            if(currentModel==null)return;
            Transform root=currentModel.transform;
            // Prefer the authored Socket_* attachments so guides land on real mount points.
            var candidates=currentModel.GetComponentsInChildren<Transform>(true)
                .Where(t=>t!=null && t.name.StartsWith("Socket_",StringComparison.OrdinalIgnoreCase))
                .Take(5).ToArray();
            if(candidates.Length==0)
                candidates=currentModel.GetComponentsInChildren<Transform>(true)
                    .Where(t=>t!=null && (Contains(t.name,"mouth") || Contains(t.name,"head") || Contains(t.name,"hand") || Contains(t.name,"weapon")))
                    .Take(5).ToArray();
            if(candidates.Length==0)candidates=new[]{root};
            foreach(var socket in candidates)
            {
                Vector3 end=socket==root?root.position+new Vector3(0,1.65f,0):socket.position;
                AddGuide("Socket "+socket.name,root.position,end);
            }
            AddGuide("Target",target.transform.position,target.transform.position+Vector3.up*.45f);
        }

        private void AddGuide(string label,Vector3 start,Vector3 end)
        {
            var guide=new GameObject("Gallery Socket Guide "+label);guide.transform.SetParent(transform,false);
            var line=guide.AddComponent<LineRenderer>();line.useWorldSpace=true;line.positionCount=2;
            line.SetPosition(0,start);line.SetPosition(1,end);line.startWidth=.025f;line.endWidth=.025f;
            line.startColor=new Color(.1f,.95f,1f,.95f);line.endColor=new Color(1f,.65f,.1f,.95f);
            line.material=new Material(Shader.Find("Sprites/Default"));
            socketGuides.Add(guide);
        }

        private void DestroyCurrentModel()
        {
            if(currentAnimator!=null){currentAnimator.SetBool("IsHoldingCharge",false);currentAnimator=null;}
            if(currentModel!=null){Destroy(currentModel);currentModel=null;}
        }

        private void StopPresentation()
        {
            if(director!=null)director.Stop();
        }

        private void ClearSocketGuides()
        {
            foreach(var guide in socketGuides)
            {
                if(guide==null)continue;
                var line=guide.GetComponent<LineRenderer>();
                if(line!=null && line.material!=null)Destroy(line.material);
                Destroy(guide);
            }
            socketGuides.Clear();
        }

        private static bool Contains(string value,string pattern)=>value?.IndexOf(pattern,StringComparison.OrdinalIgnoreCase)>=0;
        private static string AttributeName(uint attribute)=>attribute switch
        {
            1=>"地",2=>"水",4=>"炎",8=>"风",16=>"光",32=>"暗",64=>"神",_=>"无属性"
        };
    }
}
