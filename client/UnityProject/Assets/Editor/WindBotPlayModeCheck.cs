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

public static class WindBotPlayModeCheck
{
    static int frame, decisions;
    static double deadline;
    static HeuristicDuelBot playerBot;
    static bool selected, started, returning;
    public static bool Passed { get; private set; }

    public static void Start()
    {
        frame = decisions = 0;
        selected = started = returning = Passed = false;
        string root = Path.GetFullPath(Path.Combine(Application.dataPath, "../../.."));
        var pack = new CardPackLoader().Scan(Path.Combine(root, "content/packs")).Single();
        playerBot = new HeuristicDuelBot(new PackCardRepository(pack, Path.Combine(root, "content/shared/ignis")));
        deadline = EditorApplication.timeSinceStartup + 120;
        Debug.Log("T45_WINBOT_START");
        EditorApplication.update += Tick;
    }

    static void Tick()
    {
        try
        {
            if (EditorApplication.timeSinceStartup > deadline)
                throw new TimeoutException("WindBot duel timed out after " + decisions + " player decisions.");
            if (Time.frameCount <= frame) return;
            frame = Time.frameCount;
            var manager = DuelSessionManager.Instance;
            if (manager == null) return;
            var flow = manager.GetComponent<SessionFlowUi>();
            if (manager.Error != null) throw new InvalidOperationException(manager.Error);
            if (!selected)
            {
                if (flow.View != "Lobby") return;
                manager.SelectAiDifficulty("beginner");
                flow = manager.GetComponent<SessionFlowUi>();
                var button = flow.GetComponentsInChildren<Button>().Single(candidate =>
                    candidate.gameObject.activeInHierarchy &&
                    candidate.GetComponentInChildren<Text>().text.Contains("AI 对手", StringComparison.Ordinal));
                button.onClick.Invoke();
                Require(manager.AiDifficulty == "windbot" && manager.AiDisplayName.Contains("WindBot", StringComparison.Ordinal),
                    "Lobby did not select advanced WindBot AI.");
                selected = true;
                return;
            }
            if (returning)
            {
                if (SceneManager.GetActiveScene().name != "Lobby" || flow.View != "Lobby") return;
                Require(decisions > 0 && manager.Adapter == null, "WindBot session was not released.");
                Require(manager.SelectAiDifficulty("beginner"), "Could not restore beginner AI.");
                Passed = true;
                Debug.Log("T45_WINBOT_PASS decisions=" + decisions);
                EditorApplication.update -= Tick;
                return;
            }
            if (flow.View == "Result")
            {
                Require(manager.HasResult, "Result shown without an authoritative winner.");
                Require(manager.ActiveOpponentName == "WindBot-Ignite", "Completed duel did not use WindBot.");
                returning = true;
                Click(flow, "返回大厅");
                return;
            }
            if (!started)
            {
                Click(flow, "快速开战");
                started = true;
                return;
            }
            var adapter = manager.Adapter;
            var prompt = manager.CurrentPrompt;
            if (adapter == null || prompt == null || manager.HasResult || Player(prompt) != 0) return;
            Require(manager.ActiveOpponentName == "WindBot-Ignite", "WindBot adapter was not active.");
            adapter.SubmitResponse(playerBot.Decide(prompt, adapter.QueryAuthoritativeSnapshot(0)));
            adapter.StepUntilAwaitingOrEnd();
            decisions++;
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
            EditorApplication.update -= Tick;
        }
    }

    static void Click(SessionFlowUi flow, string name)
    {
        var button = flow.GetComponentsInChildren<Button>().Single(candidate =>
            candidate.gameObject.activeInHierarchy && candidate.gameObject.name == name);
        button.onClick.Invoke();
    }

    static byte Player(DuelPrompt prompt)
    {
        if (prompt is IdleCommandPrompt idle) return idle.Player;
        if (prompt is BattleCommandPrompt battle) return battle.Player;
        if (prompt is ChainPrompt chain) return chain.Player;
        if (prompt is EffectYesNoPrompt effectYesNo) return effectYesNo.Player;
        if (prompt is YesNoPrompt yesNo) return yesNo.Player;
        if (prompt is OptionPrompt option) return option.Player;
        if (prompt is PositionPrompt position) return position.Player;
        if (prompt is PlacePrompt place) return place.Player;
        if (prompt is CardSelectionPrompt cards) return cards.Player;
        if (prompt is TributePrompt tribute) return tribute.Player;
        if (prompt is SelectUnselectPrompt select) return select.Player;
        if (prompt is SumSelectionPrompt sum) return sum.Player;
        throw new InvalidOperationException("Unexpected prompt " + prompt.MessageType);
    }

    static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
