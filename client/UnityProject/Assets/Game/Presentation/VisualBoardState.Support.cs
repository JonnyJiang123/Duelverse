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
    public sealed partial class VisualBoardState
    {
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
                var banishedLabel = new GameObject("Banished Count " + p); banishedLabel.transform.SetParent(transform);
                banishedLabel.transform.position = layout.GetSlot(BoardZone.Banished, p).position + Vector3.up * .25f;
                banishedLabel.transform.rotation = Quaternion.Euler(90, 0, 0);
                banished[p] = banishedLabel.AddComponent<TextMesh>(); banished[p].anchor = TextAnchor.MiddleCenter;
                banished[p].characterSize = .08f; banished[p].fontSize = 44; banished[p].color = new Color(.7f,.85f,1f);
                DisableGpuDrivenRenderingForUnsupportedShaders(banishedLabel, true);
                graveHover[p] = CreateAreaHover("Graveyard Hover " + p, layout.GetSlot(BoardZone.Graveyard, p).position, p, 0x10);
                banishedHover[p] = CreateAreaHover("Banished Hover " + p, layout.GetSlot(BoardZone.Banished, p).position, p, 0x20);
            }
        }
        private AreaBrowserTrigger CreateAreaHover(string name,Vector3 position,int player,uint location)
        {
            var obj=new GameObject(name);obj.transform.SetParent(transform);obj.transform.position=position;
            var collider=obj.AddComponent<BoxCollider>();collider.isTrigger=true;collider.size=new Vector3(1.7f,.5f,1.7f);
            var trigger=obj.AddComponent<AreaBrowserTrigger>();
            trigger.Configure(player,location,(clickedPlayer,clickedLocation)=>AreaClicked?.Invoke(clickedPlayer,clickedLocation));
            return trigger;
        }
        private static void UpdateAreaHover(AreaBrowserTrigger trigger, int count, uint topSequence)
        {
            if (trigger == null) return;
            trigger.Sequence = count == 0 ? 0 : topSequence;
            trigger.gameObject.SetActive(count > 0);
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
            // The arena is a stylized emissive board; realtime shadow casters only
            // duplicate batch submissions and gain nothing under the dark backdrop.
            foreach (var renderer in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }
        }
        // Card visual construction and address resolution live in this partial file
        // so the per-frame controller stays within the 400-line review budget.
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
            cardView.Back = FindChild(root, "Back");
            cardView.Pedestal = FindChild(root, "Pedestal");
            cardView.HoverGlow = FindChild(root, "HoverGlow");
            return cardView;
        }
        private static GameObject FindChild(GameObject root, string name)
        {
            var child = root.transform.Find(name);
            return child != null ? child.gameObject : null;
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
}
