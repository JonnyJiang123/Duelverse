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
    }
}
