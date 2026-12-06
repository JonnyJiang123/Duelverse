using System;
using System.IO;
using System.Linq;
using Duelverse.App;
using Duelverse.Core;
using Duelverse.EngineAdapter;
using Duelverse.Protocol;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public static class LobbyLoopPlayModeCheck
{
    static int completed, frame, steps;
    static double deadline;
    static HeuristicDuelBot humanBot;
    static bool started, returning;
    public static bool Passed { get; private set; }
    public static void Start()
    {
        completed = frame = steps = 0; started = returning = Passed = false;
        Debug.Log("T39_LOBBY_START");
        string root = Path.GetFullPath(Path.Combine(Application.dataPath, "../../.."));
        var pack = new CardPackLoader().Scan(Path.Combine(root, "content/packs")).Single();
        humanBot = new HeuristicDuelBot(new PackCardRepository(pack, Path.Combine(root, "content/shared/ignis")));
        deadline = EditorApplication.timeSinceStartup + 50; EditorApplication.update += Tick;
    }
    static void Tick()
    {
        try
        {
            if (EditorApplication.timeSinceStartup > deadline) throw new TimeoutException("Lobby loop timed out after " + steps + " user decisions");
            if (Time.frameCount <= frame) return; frame = Time.frameCount;
            var manager = DuelSessionManager.Instance; if (manager == null) return;
            var flow = manager.GetComponent<SessionFlowUi>();
            if (manager.Error != null) throw new InvalidOperationException(manager.Error);
            if (!started)
            {
                if (flow.View != "Lobby") return;
                Click(flow, "快速开战"); started = true; return;
            }
            if (returning)
            {
                if (SceneManager.GetActiveScene().name != "Lobby" || flow.View != "Lobby") return;
                Require(completed == 3 && manager.Adapter == null, "Lobby did not release the duel");
                Passed = true; Debug.Log("Validated lobby → three complete local duels → replay → return to lobby; decisions=" + steps);
                EditorApplication.update -= Tick; return;
            }
            if (flow.View == "Result")
            {
                completed++; Require(manager.HasResult, "Result shown without authoritative win");
                Debug.Log("T39_LOBBY_DUEL_COMPLETE " + completed);
                if (completed < 3) { humanBot = NewBot(); Click(flow, "再来一局"); }
                else { returning = true; Click(flow, "返回大厅"); }
                return;
            }
            var adapter = manager.Adapter; var prompt = manager.CurrentPrompt;
            if (adapter == null || prompt == null || manager.HasResult || Player(prompt) != 0) return;
            var response = humanBot.Decide(prompt, adapter.QueryAuthoritativeSnapshot(0));
            if (Environment.GetCommandLineArgs().Contains("-lobbyUiCheck")) HumanUiDriver.Respond(adapter, prompt, response);
            else { adapter.SubmitResponse(response); adapter.StepUntilAwaitingOrEnd(); }
            steps++;
        }
        catch (Exception ex) { Debug.LogException(ex); EditorApplication.update -= Tick; }
    }
    static HeuristicDuelBot NewBot()
    {
        string root = Path.GetFullPath(Path.Combine(Application.dataPath, "../../.."));
        var pack = new CardPackLoader().Scan(Path.Combine(root, "content/packs")).Single();
        return new HeuristicDuelBot(new PackCardRepository(pack, Path.Combine(root, "content/shared/ignis")));
    }
    static void Click(SessionFlowUi flow, string name)
    {
        var button = flow.GetComponentsInChildren<Button>().Single(b => b.gameObject.activeInHierarchy && b.name == name); button.onClick.Invoke();
    }
    static byte Player(DuelPrompt p)
    {
        if (p is IdleCommandPrompt a) return a.Player; if (p is BattleCommandPrompt b) return b.Player;
        if (p is ChainPrompt c) return c.Player; if (p is EffectYesNoPrompt d) return d.Player;
        if (p is YesNoPrompt e) return e.Player; if (p is OptionPrompt f) return f.Player;
        if (p is PositionPrompt g) return g.Player; if (p is PlacePrompt h) return h.Player;
        if (p is CardSelectionPrompt i) return i.Player; if (p is TributePrompt j) return j.Player;
        if (p is SelectUnselectPrompt k) return k.Player; if (p is SumSelectionPrompt l) return l.Player;
        throw new InvalidOperationException("Unexpected prompt " + p.GetType().Name);
    }
    static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
}
