using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Duelverse.Core;
using Duelverse.EngineAdapter;
using Duelverse.Protocol;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace Duelverse.Presentation
{
    /// <summary>Read-only presentation of viewer-filtered engine snapshots.</summary>
    public sealed partial class VisualBoardState : MonoBehaviour
    {
        private static readonly PropertyInfo GpuDrivenRenderingProperty = typeof(Renderer).GetProperty(
            "allowGPUDrivenRendering", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        [SerializeField] private BoardLayoutConfig layout;
        [SerializeField] private MonsterVisualFactory factory;
        [SerializeField] private Material deckMaterial;
        [SerializeField] private float travelSeconds = .3f;
        private readonly Dictionary<CardKey, CardView> cards = new Dictionary<CardKey, CardView>();
        private readonly HashSet<CardKey> neededKeys = new HashSet<CardKey>();
        private readonly List<CardKey> removeBuffer = new List<CardKey>(16);
        private MaterialPropertyBlock ringProperties;
        private Camera mainCamera;
        private readonly List<DuelEvent> pendingEvents = new List<DuelEvent>();
        private readonly List<PendingGpuCompatibilityRenderer> pendingGpuCompatibilityRestore =
            new List<PendingGpuCompatibilityRenderer>();
        private readonly Dictionary<uint,string> cardNames = new Dictionary<uint,string>();
        private readonly GameObject[] decks = new GameObject[2];
        private readonly TextMesh[] graves = new TextMesh[2];
        private readonly TextMesh[] banished = new TextMesh[2];
        private readonly int[] graveShown = new int[2] { -1, -1 };
        private readonly int[] banishShown = new int[2] { -1, -1 };
        private readonly AreaBrowserTrigger[] graveHover = new AreaBrowserTrigger[2];
        private readonly AreaBrowserTrigger[] banishedHover = new AreaBrowserTrigger[2];
        private IDuelEngineAdapter adapter;
        private int viewer;
        private bool dirty;
        private Material shieldMaterial;
        private Material ringMaterial;
        public AuthoritativeDuelState Snapshot { get; private set; }
        public int ViewCount => cards.Count;
        public event Action<int,uint> AreaClicked;

        private void Awake()
        {
            ringProperties = new MaterialPropertyBlock();
            mainCamera = Camera.main;
            var camera = mainCamera;
            if (camera != null && camera.GetComponent<PhysicsRaycaster>() == null) camera.gameObject.AddComponent<PhysicsRaycaster>();
            foreach (var root in gameObject.scene.GetRootGameObjects())
            {
                ConfigureArenaShadows(root);
                DisableGpuDrivenRenderingForUnsupportedShaders(root, true);
            }
        }

        private readonly struct CardKey : IEquatable<CardKey>
        {
            public readonly byte Player;
            public readonly uint Location;
            public readonly uint Sequence;
            public CardKey(byte player, uint location, uint sequence)
            { Player = player; Location = location; Sequence = sequence; }
            public bool Equals(CardKey other) => Player == other.Player && Location == other.Location && Sequence == other.Sequence;
            public override bool Equals(object value) => value is CardKey other && Equals(other);
            public override int GetHashCode() => unchecked((int)(Player * 397u ^ Location * 31u ^ Sequence));
        }
        private sealed class CardView
        {
            public GameObject Root, Shield, Monster, CardId;
            public GameObject GroundRing;
            public MeshRenderer CardIdRenderer;
            public TextMesh CardIdLabel;
            public Transform Front;
            public CardHoverTarget Hover;
            public uint Code;
            public Vector3 Target;
            public bool HideAtTarget;
            public bool GpuDrivenDisabled;
            public Renderer RingRenderer;
            public string LabelText;
            public int LabelAttack, LabelDefense;
            public bool LastDefense;
            public DuelCardState PendingCard;
            public float PendingYaw;
        }
        private sealed class PendingGpuCompatibilityRenderer
        {
            public Renderer Renderer;
            public int RestoreFrame;
        }

        public void Configure(BoardLayoutConfig board, MonsterVisualFactory visualFactory, Material pileMaterial)
        { layout = board; factory = visualFactory; deckMaterial = pileMaterial; }

        public void SetCardCatalog(IEnumerable<SqliteCard> catalog)
        {
            cardNames.Clear();
            if(catalog!=null) foreach(var card in catalog)
                if(card!=null && card.Id>=0 && card.Id<=uint.MaxValue) cardNames[checked((uint)card.Id)]=card.Name;
        }

        public void Bind(IDuelEngineAdapter source, int viewerTeam)
        {
            if (source == null) throw new ArgumentNullException(nameof(source));
            if (viewerTeam < 0 || viewerTeam > 1) throw new ArgumentOutOfRangeException(nameof(viewerTeam));
            Unbind(); adapter = source; viewer = viewerTeam;
            adapter.OnEventsProduced += OnEvents; dirty = true;
        }
        public void Unbind()
        {
            if (adapter != null) adapter.OnEventsProduced -= OnEvents;
            adapter = null; pendingEvents.Clear(); dirty = false;
        }
        private void OnDestroy()
        {
            Unbind();
            if (shieldMaterial != null) Destroy(shieldMaterial);
            if (ringMaterial != null) Destroy(ringMaterial);
            foreach (var view in cards.Values)
                if (view.Monster != null && factory != null) factory.ReleaseMonster(view.Monster);
            cards.Clear();
        }
        // Adapter callbacks must not reenter the engine. Reconcile once its step returns.
        private void OnEvents(IReadOnlyList<DuelEvent> events)
        {
            foreach (var e in events)
                if (e is DrawEvent || e is MoveEvent || e is PositionChangeEvent || e is CardLocationEvent || e is ShuffleCardsEvent || e is ShuffleDeckEvent)
                { pendingEvents.Add(e); dirty = true; }
        }
        private void LateUpdate()
        {
            SynchronizeAfterStep();
            float amount = travelSeconds <= 0 ? 1 : Mathf.Clamp01(Time.deltaTime / travelSeconds * 4);
            foreach (var view in cards.Values)
            {
                view.Root.transform.position = Vector3.Lerp(view.Root.transform.position, view.Target, amount);
                if (view.GroundRing != null && view.Root.activeSelf)
                    view.GroundRing.transform.position = new Vector3(view.Root.transform.position.x,.06f,view.Root.transform.position.z);
                if (view.CardId != null && view.CardId.activeSelf && mainCamera != null)
                    view.CardId.transform.rotation = Quaternion.LookRotation(
                        view.CardId.transform.position - mainCamera.transform.position,Vector3.up);
                if (view.HideAtTarget && (view.Root.transform.position - view.Target).sqrMagnitude < .0004f)
                {
                    view.Root.SetActive(false);
                    if (view.GroundRing != null) view.GroundRing.SetActive(false);
                    if (!view.GpuDrivenDisabled) { DisableGpuDrivenRendering(view.CardIdRenderer); view.GpuDrivenDisabled = true; }
                }
            }
            RestoreGpuCompatibilityRenderers();
        }
        public void SynchronizeAfterStep()
        {
            if (dirty && adapter != null)
            {
                Reconcile(adapter.QueryAuthoritativeSnapshot(viewer), pendingEvents);
                pendingEvents.Clear(); dirty = false;
            }
        }

        public void Reconcile(AuthoritativeDuelState visibleSnapshot, IReadOnlyList<DuelEvent> events = null)
        {
            if (layout == null || factory == null) throw new InvalidOperationException("Visual board requires layout and factory.");
            if (visibleSnapshot == null) throw new ArgumentNullException(nameof(visibleSnapshot));
            // Enforce filtering here as well, even when a caller supplies an unrestricted snapshot.
            Snapshot = visibleSnapshot.ForViewer(viewer);
            EnsurePiles();
            // Single pass computes graveyard/banished counts and top sequences without LINQ arrays.
            int graveCount0 = 0, graveCount1 = 0, banishCount0 = 0, banishCount1 = 0;
            uint graveSeq0 = 0, graveSeq1 = 0, banishSeq0 = 0, banishSeq1 = 0;
            foreach (var c in Snapshot.Cards)
            {
                if (c.Location == 0x10)
                {
                    if (c.Controller == 0) { graveCount0++; if (c.Sequence > graveSeq0) graveSeq0 = c.Sequence; }
                    else { graveCount1++; if (c.Sequence > graveSeq1) graveSeq1 = c.Sequence; }
                }
                else if (c.Location == 0x20)
                {
                    if (c.Controller == 0) { banishCount0++; if (c.Sequence > banishSeq0) banishSeq0 = c.Sequence; }
                    else { banishCount1++; if (c.Sequence > banishSeq1) banishSeq1 = c.Sequence; }
                }
            }
            for (int p = 0; p < 2; p++)
            {
                float height = Snapshot.DeckCounts[p] * .025f;
                decks[p].transform.localScale = new Vector3(1.35f, Mathf.Max(.001f, height), 1.7f);
                var pos = layout.GetSlot(BoardZone.Deck, p).position;
                decks[p].transform.position = pos + Vector3.up * (height * .5f + .05f);
                decks[p].SetActive(Snapshot.DeckCounts[p] != 0);
                int graveCount = p == 0 ? graveCount0 : graveCount1;
                int banishCount = p == 0 ? banishCount0 : banishCount1;
                if (graveShown[p] != graveCount) { graves[p].text = "墓地 " + graveCount; graveShown[p] = graveCount; }
                if (banishShown[p] != banishCount) { banished[p].text = "除外 " + banishCount; banishShown[p] = banishCount; }
                UpdateAreaHover(graveHover[p], graveCount, p == 0 ? graveSeq0 : graveSeq1);
                UpdateAreaHover(banishedHover[p], banishCount, p == 0 ? banishSeq0 : banishSeq1);
            }
            neededKeys.Clear(); removeBuffer.Clear();
            foreach (var card in Snapshot.Cards)
            {
                if (!TryTarget(card.Controller, card.Location, card.Sequence, out Vector3 target, out float yaw)) continue;
                var key = new CardKey(card.Controller, card.Location, card.Sequence); neededKeys.Add(key);
                if (!cards.TryGetValue(key, out CardView view) || view.Code != card.CardCode)
                {
                    if (view != null)
                    {
                        if (view.Monster != null) factory.ReleaseMonster(view.Monster);
                        Destroy(view.Root);
                    }
                    view = CreateView(card.CardCode, card.Location == 4, card, yaw); cards[key] = view;
                    view.Root.transform.position = Origin(card, events, target);
                }
                view.Target = target;
                view.HideAtTarget = card.Location == 2 && card.Controller == viewer;
                if (!view.HideAtTarget && !view.Root.activeSelf) view.Root.SetActive(true);
                var hover = view.Hover;
                hover.Player = card.Controller; hover.Location = card.Location; hover.Sequence = card.Sequence;
                ApplyMonsterPresentation(view, card, yaw);
            }
            foreach (var entry in cards)
                if (!neededKeys.Contains(entry.Key)) removeBuffer.Add(entry.Key);
            foreach (var key in removeBuffer)
            {
                var view = cards[key];
                if (view.GroundRing != null) Destroy(view.GroundRing);
                if (view.Monster != null) factory.ReleaseMonster(view.Monster);
                Destroy(view.Root); cards.Remove(key);
            }
        }

        private void ApplyMonsterPresentation(CardView view, DuelCardState card, float yaw)
        {
                bool defense = card.Location == 4 && (card.Position & 0xC) != 0;
                bool faceDown = (card.Position & 0xA) != 0;
                bool hidden = card.CardCode == 0 || ((card.Position & 0xA) != 0 && card.Location != 2);
                bool threeDMonster = card.Location == 4 && view.Monster != null && !faceDown && card.CardCode != 0;
                float facing = card.Controller * 180f;
                if (card.Location == 8)
                    view.Root.transform.rotation = Quaternion.Euler(90, yaw, 0);
                else if (faceDown && card.Location == 4)
                    view.Root.transform.rotation = Quaternion.Euler(75, facing, 0);
                else if (threeDMonster)
                    view.Root.transform.rotation = Quaternion.Euler(0, facing, 0);
                else
                    view.Root.transform.rotation = Quaternion.Euler(0, yaw, 0);
                view.Shield.SetActive(threeDMonster && defense);
                if (view.Front != null) view.Front.gameObject.SetActive(!hidden && !threeDMonster);
                view.CardId.SetActive(threeDMonster && !hidden);
                if (view.CardIdLabel != null)
                {
                    string known = cardNames.TryGetValue(card.CardCode, out string cachedName) && !string.IsNullOrWhiteSpace(cachedName)
                        ? cachedName : "怪兽";
                    if (view.LabelText != known || view.LabelAttack != card.Attack ||
                        view.LabelDefense != card.Defense)
                    {
                        view.CardIdLabel.text = known + "\nATK " + card.Attack + " / DEF " + card.Defense;
                        view.LabelText = known; view.LabelAttack = card.Attack;
                        view.LabelDefense = card.Defense;
                    }
                    if (view.LastDefense != defense)
                    {
                        view.CardIdLabel.color = defense ? new Color(.55f,.85f,1f) : new Color(1f,.9f,.55f);
                        view.LastDefense = defense;
                    }
                }
                UpdateGroundRing(view, threeDMonster, defense);
                if (!view.GpuDrivenDisabled) { DisableGpuDrivenRendering(view.CardIdRenderer); view.GpuDrivenDisabled = true; }
        }
        public Transform MonsterAt(byte player, uint location, uint sequence)
        {
            return cards.TryGetValue(Key(player, location, sequence), out var view) && view.Monster != null ? view.Monster.transform : null;
        }
        public Vector3 TargetOf(byte player, uint location, uint sequence)
            => cards[Key(player, location, sequence)].Target;
        public Vector3 PositionOf(byte player, uint location, uint sequence)
            => cards[Key(player, location, sequence)].Root.transform.position;
        public float YawOf(byte player, uint location, uint sequence)
            => cards[Key(player, location, sequence)].Root.transform.eulerAngles.y;
        public bool FaceVisible(byte player, uint location, uint sequence)
            => cards[Key(player, location, sequence)].Root.transform.Find("Front").gameObject.activeSelf;
        public bool ShieldVisible(byte player, uint location, uint sequence)
            => cards[Key(player, location, sequence)].Shield.activeSelf;
        public uint GraveCount(int player) => (uint)Snapshot.Cards.Count(c => c.Controller == player && c.Location == 0x10);
        public float DeckHeight(int player) => decks[player].transform.localScale.y;

        private CardView CreateView(uint code, bool isMonster, DuelCardState card, float yaw)
        {
            var root = factory.Create(code, transform);
            ConfigureCardShadows(root);
            var hover = root.AddComponent<CardHoverTarget>();
            var hoverCollider = root.AddComponent<BoxCollider>(); hoverCollider.isTrigger = true;
            hoverCollider.center = new Vector3(0, 1.45f, 0); hoverCollider.size = new Vector3(1.25f, 1.8f, .2f);
            var shield = GameObject.CreatePrimitive(PrimitiveType.Sphere); shield.name = "Defense Shield";
            Destroy(shield.GetComponent<Collider>()); shield.transform.SetParent(root.transform, false);
            shield.transform.localPosition = new Vector3(0, 1.35f, 0); shield.transform.localScale = new Vector3(1.55f, 2.2f, .35f);
            if (shieldMaterial == null)
            {
                shieldMaterial = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                shieldMaterial.color = new Color(.15f, .55f, 1f, .28f); shieldMaterial.SetFloat("_Surface", 1);
                shieldMaterial.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha); shieldMaterial.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                shieldMaterial.SetFloat("_ZWrite", 0); shieldMaterial.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); shieldMaterial.renderQueue = (int)RenderQueue.Transparent;
            }
            shield.GetComponent<Renderer>().sharedMaterial = shieldMaterial;
            var cardView = new CardView { Root = root, Shield = shield, Code = code, PendingCard = card, PendingYaw = yaw, Hover = hover };
            var monster = isMonster && code != 0 ? factory.CreateMonster(code, root.transform) : null;
            if (monster != null)
            {
                ConfigureCardShadows(monster);
                cardView.Monster = monster;
            }
            else if (isMonster && code != 0)
            {
                factory.CreateMonsterAsync(code, root.transform, loaded =>
                {
                    if (loaded == null || root == null) return;
                    if (cardView.Root == root)
                    {
                        cardView.Monster = loaded;
                        ConfigureCardShadows(loaded);
                        DisableGpuDrivenRenderingForUnsupportedShaders(root, true);
                        if (cardView.PendingCard != null)
                            ApplyMonsterPresentation(cardView, cardView.PendingCard, cardView.PendingYaw);
                    }
                });
            }
            DisableGpuDrivenRenderingForUnsupportedShaders(root, true);
            var cardId = root.transform.Find("Card ID").gameObject;
            var cardIdLabel = cardId.GetComponent<TextMesh>();
            if (cardIdLabel != null)
            {
                cardIdLabel.anchor = TextAnchor.LowerCenter;
                cardIdLabel.alignment = TextAlignment.Center;
                cardIdLabel.characterSize = .028f;
                cardIdLabel.fontSize = 48;
                cardIdLabel.color = new Color(1f,.9f,.55f);
                cardId.transform.localPosition = new Vector3(0,2.35f,0);
                cardId.transform.localScale = Vector3.one * .8f;
            }
            cardView.CardId = cardId;
            cardView.CardIdRenderer = cardId.GetComponent<MeshRenderer>();
            cardView.CardIdLabel = cardIdLabel;
            cardView.Front = root.transform.Find("Front");
            return cardView;
        }
        private void UpdateGroundRing(CardView view, bool visible, bool defense)
        {
            if (!visible)
            {
                if (view.GroundRing != null) view.GroundRing.SetActive(false);
                return;
            }
            if (view.GroundRing == null)
            {
                view.GroundRing = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                view.GroundRing.name = "Summon Ground Ring";
                Destroy(view.GroundRing.GetComponent<Collider>());
                view.GroundRing.transform.SetParent(transform, false);
                view.GroundRing.transform.localScale = new Vector3(1.35f,.006f,1.5f);
                var renderer = view.GroundRing.GetComponent<Renderer>();
                view.RingRenderer = renderer;
                renderer.sharedMaterial = RingMaterial();
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }
            view.GroundRing.SetActive(true);
            view.GroundRing.transform.position = new Vector3(view.Target.x,.06f,view.Target.z);
            ringProperties.SetColor("_BaseColor", defense ? new Color(.1f,.5f,1.2f,.55f) : new Color(1.1f,.75f,.15f,.55f));
            ringProperties.SetColor("_EmissionColor", defense ? new Color(.05f,.35f,1.4f) : new Color(1.6f,.85f,.05f));
            view.RingRenderer.SetPropertyBlock(ringProperties);
        }
        private Material RingMaterial()
        {
            if (ringMaterial != null) return ringMaterial;
            var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null) throw new InvalidOperationException("URP shader is required for board rings.");
            ringMaterial = new Material(shader)
            {
                name = "Duelverse Ground Ring",
                enableInstancing = true
            };
            ringMaterial.SetFloat("_Surface",1);
            ringMaterial.SetFloat("_SrcBlend",(float)BlendMode.SrcAlpha);
            ringMaterial.SetFloat("_DstBlend",(float)BlendMode.OneMinusSrcAlpha);
            ringMaterial.SetFloat("_ZWrite",0);
            ringMaterial.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            ringMaterial.EnableKeyword("_EMISSION");
            ringMaterial.renderQueue = (int)RenderQueue.Transparent;
            return ringMaterial;
        }
        private Vector3 Origin(DuelCardState card, IReadOnlyList<DuelEvent> events, Vector3 fallback)
        {
            if (events == null) return fallback;
            foreach (var e in events.Reverse())
            {
                if (e is MoveEvent m && m.Current.Controller == card.Controller && m.Current.Location == card.Location && m.Current.Sequence == card.Sequence &&
                    TryTarget(m.Previous.Controller, m.Previous.Location, m.Previous.Sequence, out Vector3 old, out _)) return old;
                if (e is MoveEvent move && move.Current.Controller == card.Controller && move.Current.Location == card.Location && move.Current.Sequence == card.Sequence && move.Previous.Location == 1)
                    return layout.GetSlot(BoardZone.Deck, move.Previous.Controller).position;
                if (e is DrawEvent draw && card.Location == 2 && draw.Player == card.Controller)
                    return layout.GetSlot(BoardZone.Deck, card.Controller).position;
            }
            return fallback;
        }
        private bool TryTarget(byte player, uint location, uint sequence, out Vector3 position, out float yaw)
        {
            position = default; yaw = player * 180;
            if (player > 1) return false;
            if (location == 2)
            {
                float sign = player == 0 ? 1 : -1;
                position = new Vector3(sign * ((int)sequence - 2) * 1.1f, .08f, -7.1f * sign); return true;
            }
            BoardZone zone; int seq = (int)sequence;
            if (location == 4 && seq < 5) zone = BoardZone.Monster;
            else if (location == 4 && seq < 7) zone = BoardZone.ExtraMonster;
            else if (location == 8 && seq < 5) zone = BoardZone.SpellTrap;
            else if (location == 8 && seq == 5) { zone = BoardZone.Field; seq = 0; }
            else return false;
            var slot = layout.GetSlot(zone, player, seq); position = slot.position + Vector3.up * .08f; yaw = slot.yaw; return true;
        }
        private static CardKey Key(byte player, uint location, uint sequence) => new CardKey(player, location, sequence);
    }

    /// <summary>World-space graveyard/banished pile click target; presentation never owns UI.</summary>
    public sealed class AreaBrowserTrigger : MonoBehaviour, IPointerClickHandler
    {
        public byte Player { get; private set; }
        public uint Location { get; private set; }
        public uint Sequence { get; set; }
        private Action<int,uint> onClick;
        public void Configure(int player,uint location,Action<int,uint> handler)
        { Player=checked((byte)player);Location=location;onClick=handler; }
        public void OnPointerClick(PointerEventData eventData)
        {
            if(eventData==null || eventData.button != PointerEventData.InputButton.Left) return;
            onClick?.Invoke(Player,Location);
        }
    }
}
