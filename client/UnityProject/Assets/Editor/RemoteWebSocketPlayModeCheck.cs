using System;
using System.IO;
using System.Linq;
using Duelverse.Core;
using Duelverse.EngineAdapter;
using Duelverse.Protocol;
using UnityEditor;
using UnityEngine;

public static class RemoteWebSocketPlayModeCheck
{
    static double deadline;
    static int decisions;
    static bool won;
    static bool reconnected;
    static bool reconnecting;
    static int reconnectSeat;
    static RemoteWebSocketAdapter adapterA;
    static RemoteWebSocketAdapter adapterB;
    static HeuristicDuelBot[] bots;
    public static bool Passed { get; private set; }

    public static void Start()
    {
        decisions = 0;
        won = false;
        reconnected = false;
        reconnecting = false;
        Passed = false;
        deadline = EditorApplication.timeSinceStartup + 40;
        string root = Path.GetFullPath(Path.Combine(Application.dataPath, "../../.."));
        var pack = new CardPackLoader().Scan(Path.Combine(root, "content/packs")).Single();
        var repository = new PackCardRepository(pack, Path.Combine(root, "content/shared/ignis"));
        bots = new[] { new HeuristicDuelBot(repository), new HeuristicDuelBot(repository) };
        string url = Environment.GetEnvironmentVariable("DUELVERSE_GATEWAY_URL")
            ?? "ws://127.0.0.1:18090/ws";
        adapterA = new RemoteWebSocketAdapter(
            new RemoteDuelConnection(url, "unity-a", "Unity A", "astral_dragon"));
        adapterA.OnEventsProduced += OnEvents;
        adapterB = new RemoteWebSocketAdapter(
            new RemoteDuelConnection(url, "unity-b", "Unity B", "shadow_mage"));
        adapterB.OnEventsProduced += OnEvents;
        Debug.Log("T53_REMOTE_PLAYMODE_START");
        adapterA.InitializeDuel(LocalConfig(), false);
        adapterB.InitializeDuel(LocalConfig(), false);
        EditorApplication.update += Tick;
    }

    static void Tick()
    {
        try
        {
            adapterA?.Pump();
            adapterB?.Pump();
            if (EditorApplication.timeSinceStartup > deadline)
                throw new TimeoutException("Remote WebSocket PlayMode check timed out.");
            if (!adapterA.HasSnapshot || !adapterB.HasSnapshot)
            {
                if (adapterA.Failed) throw new InvalidOperationException(adapterA.LastError);
                if (adapterB.Failed) throw new InvalidOperationException(adapterB.LastError);
                return;
            }
            if (adapterA.CurrentPrompt == null && adapterB.CurrentPrompt == null && !won) return;

            if (!reconnected && !reconnecting)
            {
                var previous = adapterA.Connection;
                reconnectSeat = adapterA.ViewerSeat;
                adapterA.OnEventsProduced -= OnEvents;
                adapterA.Dispose();
                adapterA = new RemoteWebSocketAdapter(previous);
                adapterA.OnEventsProduced += OnEvents;
                adapterA.InitializeDuel(LocalConfig(), false);
                reconnecting = true;
                return;
            }
            if (reconnecting)
            {
                if (adapterA.Failed) throw new InvalidOperationException(adapterA.LastError);
                if (!adapterA.HasSnapshot) return;
                if (adapterA.ViewerSeat != reconnectSeat)
                    throw new InvalidOperationException("Reconnect changed the authoritative seat.");
                reconnecting = false; reconnected = true; Debug.Log("T53_RECONNECTED seat=" + adapterA.ViewerSeat);
            }

            if (won)
            {
                Passed = true;
                Debug.Log("T53_REMOTE_PLAYMODE_PASS decisions=" + decisions + " sequence=" + adapterA.LastRoomSequence);
                Cleanup();
                return;
            }

            IDuelEngineAdapter active = null;
            int activeSeat = -1;
            if (adapterA.CurrentPrompt != null)
            {
                active = adapterA;
                activeSeat = adapterA.ViewerSeat;
            }
            else if (adapterB.CurrentPrompt != null)
            {
                active = adapterB;
                activeSeat = adapterB.ViewerSeat;
            }
            if (active == null) return;
            DuelPrompt prompt = adapterA.CurrentPrompt ?? adapterB.CurrentPrompt;
            if (Player(prompt) != activeSeat)
                throw new InvalidOperationException("Remote prompt was routed to the wrong viewer.");
            active.SubmitResponse(bots[activeSeat].Decide(prompt, active.QueryAuthoritativeSnapshot(activeSeat)));
            active.StepUntilAwaitingOrEnd();
            decisions++;
            if (decisions > 2000) throw new InvalidOperationException("Remote decision limit exceeded.");
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
            Cleanup();
        }
    }

    static void OnEvents(System.Collections.Generic.IReadOnlyList<DuelEvent> events)
    {
        if (events.OfType<WinEvent>().Any()) won = true;
    }

    static DuelStartConfig LocalConfig()
        => new DuelStartConfig(new ulong[] { 1, 2, 3, 4 }, Array.Empty<uint>(), Array.Empty<uint>());

    static byte Player(DuelPrompt prompt)
    {
        if (prompt is IdleCommandPrompt idle) return idle.Player;
        if (prompt is BattleCommandPrompt battle) return battle.Player;
        if (prompt is ChainPrompt chain) return chain.Player;
        if (prompt is EffectYesNoPrompt effect) return effect.Player;
        if (prompt is YesNoPrompt yesNo) return yesNo.Player;
        if (prompt is OptionPrompt option) return option.Player;
        if (prompt is PositionPrompt position) return position.Player;
        if (prompt is PlacePrompt place) return place.Player;
        if (prompt is CardSelectionPrompt cards) return cards.Player;
        if (prompt is TributePrompt tribute) return tribute.Player;
        if (prompt is SelectUnselectPrompt select) return select.Player;
        if (prompt is SumSelectionPrompt sum) return sum.Player;
        throw new InvalidOperationException("Unsupported remote prompt " + prompt.MessageType);
    }

    static void Cleanup()
    {
        EditorApplication.update -= Tick;
        if (adapterA != null) { adapterA.OnEventsProduced -= OnEvents; adapterA.Dispose(); adapterA = null; }
        if (adapterB != null) { adapterB.OnEventsProduced -= OnEvents; adapterB.Dispose(); adapterB = null; }
    }
}
