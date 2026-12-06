using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Duelverse.Core;
using Duelverse.EngineAdapter;
using Duelverse.Protocol;
using Duelverse.UI;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public static class HandFanPlayModeCheck
{
    public static void Run()
    {
        var hand = UnityEngine.Object.FindFirstObjectByType<HandFanController>();
        Require(hand != null, "Hand controller missing from arena");
        var hud = UnityEngine.Object.FindFirstObjectByType<DuelHud>();
        string root = Path.GetFullPath(Path.Combine(Application.dataPath, "../../.."));
        var pack = new CardPackLoader().Scan(Path.Combine(root, "content/packs")).Single();
        using (var db = new SqliteRepository(Path.Combine(pack.DirectoryPath, pack.Manifest.Database)))
        { var catalog = db.ReadAllCards(); hud.SetCardCatalog(catalog); hand.ConfigureDetails(hud, catalog); }
        var adapter = new FakeAdapter(); hand.Bind(adapter, 0);
        var summon = new[] { new PromptCard(90000001, 0, 2, 0) };
        var effect = new[] { new EffectOption(new PromptCard(90000002, 0, 2, 1), 123, 0) };
        var none = Array.Empty<PromptCard>();
        var prompt = new IdleCommandPrompt(0, summon, none, none, none, none, effect, false, true, false);
        for (int count = 1; count <= 10; count++)
        {
            var cards = Enumerable.Range(0, count).Select(i => new DuelCardState((uint)(90000001 + i), 0, 0, 2, (uint)i, 1, false)).ToArray();
            adapter.State = new AuthoritativeDuelState(new uint[] { 8000, 8000 }, new uint[] { 20, 20 }, cards, 1, 0, 0);
            hand.Render(adapter.State, prompt);
            Canvas.ForceUpdateCanvases(); Require(hand.Cards.Count == count, "Wrong hand count");
            for (int i = 1; i < count; i++)
            {
                var left = new Vector3[4]; var right = new Vector3[4];
                hand.Cards[i - 1].Rect.GetWorldCorners(left); hand.Cards[i].Rect.GetWorldCorners(right);
                Require(left.Max(x => x.x) < right.Min(x => x.x), "Hand cards overlap at " + count);
            }
            Require(hand.Cards[0].Border.color.g > .9f, "Legal summon should be green");
            if (count > 1) Require(hand.Cards[1].Border.color.r > .9f && hand.Cards[1].Border.color.g < .9f, "Legal effect should be gold");
            if (count > 2) Require(hand.Cards[2].Border.color.g < .3f, "Illegal card was highlighted");
        }
        var pointer = new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left };
        hud.ShowSnapshot(adapter.State);
        var card = hand.Cards[0]; var original = card.Rect.anchoredPosition;
        card.OnPointerEnter(pointer); Require(card.Rect.anchoredPosition.y > original.y && card.Rect.localScale.x > 1, "Hover not raised/scaled");
        Require(hud.DetailText.Contains("星辉剑龙"), "Hand hover does not show card details");
        card.OnPointerExit(pointer); Require(card.Rect.anchoredPosition == original && card.Rect.localScale == Vector3.one, "Hover did not reset");
        hand.Cards[2].OnPointerClick(pointer); Require(hand.MenuOptionCount == 0, "Illegal card has action menu");
        adapter.Raise(prompt);
        var readyAt = UnityEditor.EditorApplication.timeSinceStartup + 2;
        UnityEditor.EditorApplication.CallbackFunction check = null;
        check = () => {
        if (UnityEditor.EditorApplication.timeSinceStartup < readyAt) return;
        UnityEditor.EditorApplication.update -= check;
        try {
        card = hand.Cards[0];
        Canvas.ForceUpdateCanvases();
        pointer.position = RectTransformUtility.WorldToScreenPoint(null, card.Rect.position);
        var results = new List<RaycastResult>(); EventSystem.current.RaycastAll(pointer, results);
        Debug.Log($"Hand raycast screen={Screen.width}x{Screen.height} position={pointer.position} hits={results.Count} canvas={card.GetComponentInParent<Canvas>().pixelRect}");
        var graphic = card.GetComponent<Image>(); var raycaster = card.GetComponentInParent<GraphicRaycaster>();
        var direct = new List<RaycastResult>(); raycaster.Raycast(pointer, direct);
        Debug.Log($"Hand raycast details active={card.gameObject.activeInHierarchy} graphic={graphic.isActiveAndEnabled} cull={graphic.canvasRenderer.cull} depth={graphic.depth} raycaster={raycaster.isActiveAndEnabled} direct={direct.Count} contains={RectTransformUtility.RectangleContainsScreenPoint(card.Rect, pointer.position)}");
        Require(results.Count > 0 && results[0].gameObject.transform.IsChildOf(card.transform), "Hand card cannot be raycast");
        var hit = results[0];
        ExecuteEvents.ExecuteHierarchy(hit.gameObject, pointer, ExecuteEvents.pointerClickHandler);
        Require(hand.MenuOptionCount == 1, "Summon action menu missing");
        var button = hand.GetComponentsInChildren<Button>().Single(b => b.gameObject.activeInHierarchy); button.onClick.Invoke();
        Require(adapter.Response != null && adapter.Steps == 1, "Hand command not submitted");
        var field = typeof(DuelResponseDto).GetProperty("Bytes", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        var data = (byte[])field.GetValue(adapter.Response); Require(BitConverter.ToInt32(data, 0) == 0, "Incorrect summon command encoding");
        hand.Unbind();
        CheckNativeCommand(hand, pointer);
        Debug.Log("Validated 1-10 non-overlapping hand cards, legal highlights, hover, menu and engine response in PlayMode.");
        } catch (Exception ex) { Debug.LogException(ex); }
        };
        UnityEditor.EditorApplication.update += check;
    }
    static void CheckNativeCommand(HandFanController hand, PointerEventData pointer)
    {
        string root = Path.GetFullPath(Path.Combine(Application.dataPath, "../../.."));
        var pack = new CardPackLoader().Scan(Path.Combine(root, "content/packs")).Single();
        var repo = new PackCardRepository(pack, Path.Combine(root, "content/shared/ignis"));
        var bots = new[] { new HeuristicDuelBot(repo), new HeuristicDuelBot(repo) };
        DuelPrompt prompt = null; bool submitted = false;
        using (var adapter = new LocalOcgCoreAdapter(repo, _ => { }))
        {
            adapter.OnPromptRequested += p => prompt = p;
            var a = pack.Decks[0]; var b = pack.Decks[1];
            adapter.InitializeDuel(new DuelStartConfig(new ulong[] { 1, 18, 115, 1000 }, a.Main.ToArray(), b.Main.ToArray(), a.Extra.ToArray(), b.Extra.ToArray()));
            hand.Bind(adapter, 0);
            for (int i = 0; i < 100 && !submitted; i++)
            {
                prompt = null; adapter.StepUntilAwaitingOrEnd();
                Require(prompt != null && !(prompt is RetryPrompt), "Native game did not produce a valid prompt");
                if (prompt is IdleCommandPrompt idle && idle.Player == 0 && idle.Summon.Count > 0 && idle.Summon[0].Location == 2)
                {
                    hand.Render(adapter.QueryAuthoritativeSnapshot(0), idle);
                    var card = hand.Cards.Single(c => c.Sequence == idle.Summon[0].Sequence);
                    card.OnPointerClick(pointer);
                    var button = hand.GetComponentsInChildren<Button>().Single(x => x.gameObject.activeInHierarchy && x.name == "Action 0:0");
                    prompt = null; button.onClick.Invoke();
                    Require(!(prompt is RetryPrompt), "Native engine rejected hand summon command");
                    Require(prompt != null, "Native engine did not advance to next prompt");
                    submitted = true; break;
                }
                byte player = PromptPlayer(prompt);
                adapter.SubmitResponse(bots[player].Decide(prompt, adapter.QueryAuthoritativeSnapshot(player)));
            }
            hand.Unbind();
        }
        Require(submitted, "No native hand summon was tested");
        Debug.Log("Native engine accepted the hand menu's summon command and advanced to the next prompt.");
    }
    static byte PromptPlayer(DuelPrompt prompt)
    {
        if (prompt is IdleCommandPrompt a) return a.Player; if (prompt is BattleCommandPrompt b) return b.Player;
        if (prompt is ChainPrompt c) return c.Player; if (prompt is EffectYesNoPrompt d) return d.Player;
        if (prompt is YesNoPrompt e) return e.Player; if (prompt is OptionPrompt f) return f.Player;
        if (prompt is PositionPrompt g) return g.Player; if (prompt is PlacePrompt h) return h.Player;
        if (prompt is CardSelectionPrompt i) return i.Player; if (prompt is TributePrompt j) return j.Player;
        if (prompt is SelectUnselectPrompt k) return k.Player;
        throw new InvalidOperationException("Unexpected prompt " + prompt.GetType().Name);
    }
    static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
    sealed class FakeAdapter : IDuelEngineAdapter
    {
        public event Action<IReadOnlyList<DuelEvent>> OnEventsProduced { add { } remove { } }
        public event Action<DuelPrompt> OnPromptRequested;
        public AuthoritativeDuelState State;
        public void Raise(DuelPrompt prompt) { OnPromptRequested?.Invoke(prompt); }
        public DuelResponseDto Response; public int Steps;
        public void InitializeDuel(DuelStartConfig config) { }
        public void StepUntilAwaitingOrEnd() { Steps++; }
        public void SubmitResponse(DuelResponseDto response) { Response = response; }
        public AuthoritativeDuelState QueryAuthoritativeSnapshot(int viewerTeam) => State.ForViewer(viewerTeam);
        public void Dispose() { }
    }
}
