using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Duelverse.Core;
using Duelverse.EngineAdapter;
using Duelverse.Input;
using Duelverse.Protocol;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

namespace Duelverse.Presentation
{
    /// <summary>Drag feedback and responses for attacks offered by the authoritative engine.</summary>
    [DefaultExecutionOrder(-100)]
    public sealed class AttackArrowController : MonoBehaviour
    {
        private static readonly PropertyInfo GpuDrivenRenderingProperty = typeof(Renderer).GetProperty(
            "allowGPUDrivenRendering", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        [SerializeField] private BoardLayoutConfig layout;
        [SerializeField] private Material arrowMaterial;
        private IDuelEngineAdapter adapter;
        private int viewer;
        private BattleCommandPrompt battle;
        private DuelPrompt pendingPrompt;
        private bool attackPending, attackTargetHint, dragging, direct;
        private int attackerIndex;
        private byte targetPlayer;
        private uint targetSequence;
        private Vector3 start;
        private LineRenderer line;
        private GameObject tip;
        private TextMesh caption;
        private Material material;
        private Mesh tipMesh;
        public string Preview { get; private set; } = "";
        public bool IsDragging => dragging;
        public bool AwaitingAttackTarget => attackPending;
        public BoardLayoutConfig Layout => layout;
        public Vector3 CaptionWorldPosition => caption != null ? caption.transform.position : Vector3.zero;
        public bool CaptionVisible => caption != null && caption.gameObject.activeSelf;
        public bool StartDragForProbe(Vector3 point) => BeginDragAt(point);
        public void UpdateDragForProbe(Vector3 point) => UpdateDragAt(point);

        public void Configure(BoardLayoutConfig board, Material template) { layout = board; arrowMaterial = template; }
        public void Bind(IDuelEngineAdapter source, int viewerTeam)
        {
            if (source == null) throw new ArgumentNullException(nameof(source));
            if (viewerTeam < 0 || viewerTeam > 1) throw new ArgumentOutOfRangeException(nameof(viewerTeam));
            Unbind(); adapter = source; viewer = viewerTeam;
            adapter.OnPromptRequested += OnPrompt; adapter.OnEventsProduced += OnEvents;
            EnsureVisuals();
        }
        public void Unbind()
        {
            if (adapter != null) { adapter.OnPromptRequested -= OnPrompt; adapter.OnEventsProduced -= OnEvents; }
            adapter = null; battle = null; pendingPrompt = null; attackPending = false; attackTargetHint = false; StopDrag();
        }
        private void OnDestroy()
        {
            Unbind(); if (material != null) Destroy(material); if (tipMesh != null) Destroy(tipMesh);
        }
        private void OnPrompt(DuelPrompt prompt)
        {
            battle = prompt as BattleCommandPrompt;
            if (attackPending) pendingPrompt = prompt;
        }
        private void OnEvents(IReadOnlyList<DuelEvent> events)
        {
            foreach (var e in events)
            {
                if (e is HintEvent hint && hint.HintType == 3)
                    attackTargetHint = hint.Player == viewer && hint.Value == 549;
                if (e is AttackEvent || e is WinEvent) { attackPending = false; pendingPrompt = null; attackTargetHint = false; }
            }
        }
        private void LateUpdate()
        {
            ProcessPending();
            if (adapter == null || Camera.main == null) return;
            if (MobilePointerInput.TryPrimaryPress(out var downScreen) &&
                (EventSystem.current == null || !EventSystem.current.IsPointerOverGameObject()) &&
                PointOnBoard(downScreen, out var down)) BeginDragAt(down);
            if (dragging && PointOnBoard(MobilePointerInput.Position, out var point))
            {
                UpdateDragAt(point);
                if (MobilePointerInput.TryPrimaryRelease(out _)) EndDragAt(point);
            }
            else if (dragging && MobilePointerInput.TryPrimaryRelease(out _)) StopDrag();
        }
        public bool BeginDragAt(Vector3 point)
        {
            if (adapter == null || layout == null || battle == null || battle.Player != viewer || attackPending) return false;
            var state = adapter.QueryAuthoritativeSnapshot(viewer);
            for (int i = 0; i < battle.Attackers.Count; i++)
            {
                var card = battle.Attackers[i].Card;
                if (card.Controller != viewer || card.Location != 4 || card.Sequence > 6) continue;
                if (!state.Cards.Any(c => c.Controller == viewer && c.Location == 4 && c.Sequence == card.Sequence)) continue;
                var p = MonsterPosition(card.Controller, card.Sequence);
                if (FlatDistance(p, point) > 1.15f) continue;
                attackerIndex = i; start = p + Vector3.up * .45f; dragging = true;
                EnsureVisuals(); line.gameObject.SetActive(true); tip.SetActive(true); caption.gameObject.SetActive(true); UpdateDragAt(point); return true;
            }
            return false;
        }
        public void UpdateDragAt(Vector3 point)
        {
            if (!dragging) return;
            var end = new Vector3(point.x, .5f, point.z); var control = (start + end) * .5f + Vector3.up * 1.8f;
            const int segments = 32; line.positionCount = segments + 1;
            for (int i = 0; i <= segments; i++) { float t = i / (float)segments; line.SetPosition(i, (1-t)*(1-t)*start + 2*(1-t)*t*control + t*t*end); }
            var tangent = end - line.GetPosition(segments - 1); tip.transform.position = end;
            if (tangent.sqrMagnitude > .0001f) tip.transform.rotation = Quaternion.LookRotation(tangent);
            // Lift the preview well above the thumb on touch screens (about
            // 120 px at the mobile arena camera distance) so it is never
            // covered by the dragging finger.
            caption.transform.position = end + Vector3.up * 3.5f;
            if (Camera.main != null) caption.transform.rotation = Quaternion.LookRotation(caption.transform.position - Camera.main.transform.position);
            Preview = Describe(point, out _, out _); caption.text = Preview;
        }
        public bool EndDragAt(Vector3 point)
        {
            if (!dragging) return false;
            string description = Describe(point, out var target, out bool directAttack);
            if (string.IsNullOrEmpty(description)) { StopDrag(); return false; }
            direct = directAttack; targetPlayer = target?.Controller ?? 0; targetSequence = target?.Sequence ?? 0;
            var command = DuelResponseDto.Command(1, checked((ushort)attackerIndex));
            StopDrag(); attackPending = true; attackTargetHint = false; pendingPrompt = null;
            adapter.SubmitResponse(command); adapter.StepUntilAwaitingOrEnd();
            return true;
        }
        public void ProcessPending()
        {
            if (!attackPending || pendingPrompt == null || adapter == null) return;
            var prompt = pendingPrompt; pendingPrompt = null;
            DuelResponseDto response = null;
            if (prompt is YesNoPrompt yes && yes.Player == viewer && yes.Description == 31)
                response = DuelResponseDto.Integer(direct ? 1 : 0);
            else if (!direct && attackTargetHint && prompt is CardSelectionPrompt cards && cards.Player == viewer && cards.Min == 1 && cards.Max == 1)
            {
                int index = -1;
                for (int i = 0; i < cards.Cards.Count; i++)
                {
                    var loc = cards.Cards[i].Location;
                    if (loc.Controller == targetPlayer && loc.Location == 4 && loc.Sequence == targetSequence) { index = i; break; }
                }
                if (index >= 0) response = DuelResponseDto.SelectCards((uint)index);
            }
            attackTargetHint = false;
            if (response == null) { attackPending = false; return; }
            adapter.SubmitResponse(response); adapter.StepUntilAwaitingOrEnd();
        }
        private string Describe(Vector3 point, out DuelCardState target, out bool directAttack)
        {
            target = null; directAttack = false;
            var state = adapter.QueryAuthoritativeSnapshot(viewer);
            target = state.Cards.Where(c => c.Controller != viewer && c.Location == 4 && c.Sequence < 7)
                .OrderBy(c => FlatDistance(MonsterPosition(c.Controller, c.Sequence), point)).FirstOrDefault();
            if (target != null && FlatDistance(MonsterPosition(target.Controller, target.Sequence), point) <= 1.15f)
            {
                var a = battle.Attackers[attackerIndex].Card;
                var attacker = state.Cards.FirstOrDefault(c => c.Controller == a.Controller && c.Location == a.Location && c.Sequence == a.Sequence);
                if (target.CardCode == 0 || attacker == null) return "战斗数值未知";
                int opposing = (target.Position & 0xC) != 0 ? target.Defense : target.Attack;
                int delta = attacker.Attack - opposing; return "ATK 差值 " + (delta > 0 ? "+" : "") + delta;
            }
            target = null;
            if (battle.Attackers[attackerIndex].DirectAttackable && (viewer == 0 ? point.z > 0 : point.z < 0))
            { directAttack = true; return "直接攻击"; }
            return "";
        }
        private Vector3 MonsterPosition(int player, uint sequence)
            => layout.GetSlot(sequence < 5 ? BoardZone.Monster : BoardZone.ExtraMonster, player, (int)sequence).position;
        private static float FlatDistance(Vector3 a, Vector3 b) => Vector2.Distance(new Vector2(a.x, a.z), new Vector2(b.x, b.z));
        private static bool PointOnBoard(Vector2 screen, out Vector3 point)
        {
            var plane = new Plane(Vector3.up, new Vector3(0, .1f, 0)); var ray = Camera.main.ScreenPointToRay(screen);
            if (plane.Raycast(ray, out float distance)) { point = ray.GetPoint(distance); return true; }
            point = default; return false;
        }
        private void StopDrag()
        {
            dragging = false; Preview = "";
            if (line != null) line.gameObject.SetActive(false);
            if (tip != null) tip.SetActive(false);
            if (caption != null) caption.gameObject.SetActive(false);
        }
        private void EnsureVisuals()
        {
            if (line != null) return;
            if (arrowMaterial == null) throw new InvalidOperationException("Attack arrow material is required.");
            material = new Material(arrowMaterial);
            var lineObject = new GameObject("Attack Arrow Curve"); lineObject.transform.SetParent(transform); line = lineObject.AddComponent<LineRenderer>();
            line.useWorldSpace = true; line.material = material; line.startWidth = .13f; line.endWidth = .2f; line.numCapVertices = 3;
            tip = new GameObject("Attack Arrow Tip"); tip.transform.SetParent(transform);
            tipMesh = new Mesh { name = "Attack Arrow Tip" };
            tipMesh.vertices = new[] { new Vector3(-.3f, 0, -.3f), new Vector3(.3f, 0, -.3f), new Vector3(0, 0, .4f), new Vector3(0, .15f, -.2f) };
            tipMesh.triangles = new[] { 0, 2, 1, 0, 3, 2, 2, 3, 1, 1, 3, 0 }; tipMesh.RecalculateNormals();
            tip.AddComponent<MeshFilter>().sharedMesh = tipMesh;
            var tipRenderer = tip.AddComponent<MeshRenderer>();
            tipRenderer.sharedMaterial = material;
            caption = new GameObject("Attack Preview").AddComponent<TextMesh>(); caption.transform.SetParent(transform);
            caption.anchor = TextAnchor.MiddleCenter; caption.alignment = TextAlignment.Center; caption.characterSize = .055f; caption.fontSize = 48; caption.color = Color.white;
            caption.font = UiFontProvider.Create(48); caption.GetComponent<MeshRenderer>().sharedMaterial = caption.font.material;
            StopDrag();
            GpuDrivenRenderingProperty?.SetValue(caption.GetComponent<MeshRenderer>(), false);
        }
    }
}
