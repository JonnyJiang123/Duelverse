using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Duelverse.Core;
using Duelverse.EngineAdapter;
using Duelverse.Protocol;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace Duelverse.Presentation
{
    /// <summary>Read-only presentation of viewer-filtered engine snapshots.</summary>
    public sealed class VisualBoardState : MonoBehaviour
    {
        private static readonly PropertyInfo GpuDrivenRenderingProperty = typeof(Renderer).GetProperty(
            "allowGPUDrivenRendering", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        [SerializeField] private BoardLayoutConfig layout;
        [SerializeField] private MonsterVisualFactory factory;
        [SerializeField] private Material deckMaterial;
        [SerializeField] private float travelSeconds = .3f;
        private readonly Dictionary<string, CardView> cards = new Dictionary<string, CardView>();
        private readonly List<DuelEvent> pendingEvents = new List<DuelEvent>();
        private readonly List<PendingGpuCompatibilityRenderer> pendingGpuCompatibilityRestore =
            new List<PendingGpuCompatibilityRenderer>();
        private readonly GameObject[] decks = new GameObject[2];
        private readonly TextMesh[] graves = new TextMesh[2];
        private IDuelEngineAdapter adapter;
        private int viewer;
        private bool dirty;
        private Material shieldMaterial;
        public AuthoritativeDuelState Snapshot { get; private set; }
        public int ViewCount => cards.Count;

        private void Awake()
        {
            foreach (var root in gameObject.scene.GetRootGameObjects())
            {
                ConfigureArenaShadows(root);
                DisableGpuDrivenRenderingForUnsupportedShaders(root, true);
            }
        }

        private sealed class CardView
        {
            public GameObject Root, Shield, Monster, CardId;
            public MeshRenderer CardIdRenderer;
            public uint Code;
            public Vector3 Target;
            public bool HideAtTarget;
        }
        private sealed class PendingGpuCompatibilityRenderer
        {
            public Renderer Renderer;
            public int RestoreFrame;
        }

        public void Configure(BoardLayoutConfig board, MonsterVisualFactory visualFactory, Material pileMaterial)
        { layout = board; factory = visualFactory; deckMaterial = pileMaterial; }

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
                if (view.HideAtTarget && (view.Root.transform.position - view.Target).sqrMagnitude < .0004f)
                {
                    view.Root.SetActive(false);
                    DisableGpuDrivenRendering(view.CardIdRenderer);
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
            for (int p = 0; p < 2; p++)
            {
                float height = Snapshot.DeckCounts[p] * .025f;
                decks[p].transform.localScale = new Vector3(1.35f, Mathf.Max(.001f, height), 1.7f);
                var pos = layout.GetSlot(BoardZone.Deck, p).position;
                decks[p].transform.position = pos + Vector3.up * (height * .5f + .05f);
                decks[p].SetActive(Snapshot.DeckCounts[p] != 0);
                graves[p].text = "GY " + Snapshot.Cards.Count(c => c.Controller == p && c.Location == 0x10);
            }
            var needed = new HashSet<string>();
            foreach (var card in Snapshot.Cards)
            {
                if (!TryTarget(card.Controller, card.Location, card.Sequence, out Vector3 target, out float yaw)) continue;
                string key = Key(card.Controller, card.Location, card.Sequence); needed.Add(key);
                if (!cards.TryGetValue(key, out CardView view) || view.Code != card.CardCode)
                {
                    if (view != null) Destroy(view.Root);
                    view = CreateView(card.CardCode, card.Location == 4); cards[key] = view;
                    view.Root.transform.position = Origin(card, events, target);
                }
                view.Target = target;
                view.HideAtTarget = card.Location == 2 && card.Controller == viewer;
                if (!view.HideAtTarget && !view.Root.activeSelf) view.Root.SetActive(true);
                var hover = view.Root.GetComponent<CardHoverTarget>();
                hover.Player = card.Controller; hover.Location = card.Location; hover.Sequence = card.Sequence;
                bool defense = card.Location == 4 && (card.Position & 0xC) != 0;
                view.Root.transform.rotation = Quaternion.Euler(0, yaw + (defense ? 90 : 0), 0);
                view.Shield.SetActive(defense);
                bool hidden = card.CardCode == 0 || ((card.Position & 0xA) != 0 && card.Location != 2);
                view.Root.transform.Find("Front").gameObject.SetActive(!hidden);
                view.CardId.SetActive(!hidden);
                DisableGpuDrivenRendering(view.CardIdRenderer);
            }
            foreach (var key in cards.Keys.Where(k => !needed.Contains(k)).ToArray())
            { Destroy(cards[key].Root); cards.Remove(key); }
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

        private CardView CreateView(uint code, bool isMonster)
        {
            var root = factory.Create(code, transform);
            ConfigureCardShadows(root);
            root.AddComponent<CardHoverTarget>();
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
            var monster = isMonster && code != 0 ? factory.CreateMonster(code, root.transform) : null;
            if (monster != null) ConfigureCardShadows(monster);
            DisableGpuDrivenRenderingForUnsupportedShaders(root, true);
            var cardId = root.transform.Find("Card ID").gameObject;
            return new CardView
            {
                Root = root,
                Shield = shield,
                Monster = monster,
                CardId = cardId,
                CardIdRenderer = cardId.GetComponent<MeshRenderer>(),
                Code = code
            };
        }
        private void EnsurePiles()
        {
            for (int p = 0; p < 2; p++) if (decks[p] == null)
            {
                decks[p] = GameObject.CreatePrimitive(PrimitiveType.Cube); decks[p].name = "Deck " + p;
                if (deckMaterial == null) throw new InvalidOperationException("Deck material is required.");
                var deckRenderer = decks[p].GetComponent<Renderer>();
                deckRenderer.sharedMaterial = deckMaterial;
                deckRenderer.shadowCastingMode = ShadowCastingMode.Off;
                deckRenderer.receiveShadows = false;
                decks[p].transform.SetParent(transform); Destroy(decks[p].GetComponent<Collider>());
                var label = new GameObject("Grave Count " + p); label.transform.SetParent(transform);
                label.transform.position = layout.GetSlot(BoardZone.Graveyard, p).position + Vector3.up * .2f;
                label.transform.rotation = Quaternion.Euler(90, 0, 0);
                graves[p] = label.AddComponent<TextMesh>(); graves[p].anchor = TextAnchor.MiddleCenter; graves[p].characterSize = .08f; graves[p].fontSize = 48;
                DisableGpuDrivenRenderingForUnsupportedShaders(label, true);
            }
        }
        private void DisableGpuDrivenRenderingForUnsupportedShaders(GameObject root, bool hideForCurrentFrame)
        {
            foreach (var renderer in root.GetComponentsInChildren<Renderer>(true))
            {
                string shaderName = renderer.sharedMaterial?.shader?.name ?? string.Empty;
                bool legacyText = renderer.GetComponent<TextMesh>() != null || shaderName == "GUI/Text Shader";
                bool unsupportedGraph = shaderName.StartsWith("Shader Graphs/glTF-", StringComparison.Ordinal);
                bool unsupportedParticle = shaderName == "Duelverse/InstancedParticle";
                if (!legacyText && !unsupportedGraph && !unsupportedParticle) continue;
                GpuDrivenRenderingProperty?.SetValue(renderer, false);
                bool hideUntilNextFrame = legacyText || unsupportedGraph;
                if (!hideForCurrentFrame || !hideUntilNextFrame ||
                    pendingGpuCompatibilityRestore.Exists(value => value.Renderer == renderer))
                    continue;
                renderer.enabled = false;
                pendingGpuCompatibilityRestore.Add(new PendingGpuCompatibilityRenderer
                {
                    Renderer = renderer,
                    RestoreFrame = Time.frameCount + 1
                });
            }
        }
        private void RestoreGpuCompatibilityRenderers()
        {
            for (int index = pendingGpuCompatibilityRestore.Count - 1; index >= 0; index--)
            {
                var pending = pendingGpuCompatibilityRestore[index];
                if (pending.Renderer == null)
                {
                    pendingGpuCompatibilityRestore.RemoveAt(index);
                    continue;
                }
                if (Time.frameCount < pending.RestoreFrame) continue;
                pending.Renderer.enabled = true;
                pendingGpuCompatibilityRestore.RemoveAt(index);
            }
        }
        private static void DisableGpuDrivenRendering(Renderer renderer)
        {
            if (renderer != null) GpuDrivenRenderingProperty?.SetValue(renderer, false);
        }
        private static void ConfigureCardShadows(GameObject root)
        {
            foreach (var renderer in root.GetComponentsInChildren<Renderer>(true))
            {
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }
        }
        private static void ConfigureArenaShadows(GameObject root)
        {
            foreach (var renderer in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                string objectName = renderer.gameObject.name;
                if (objectName != "Board Base" &&
                    objectName != "Player 0 Platform" &&
                    objectName != "Player 1 Platform") continue;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }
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
        private static string Key(byte player, uint location, uint sequence) => player + ":" + location + ":" + sequence;
    }
}
