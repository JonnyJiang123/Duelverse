using System;
using System.Linq;
using Duelverse.Presentation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

[InitializeOnLoad]
public static class DuelArenaPlayModeCheck
{
    const string ScenePath = "Assets/Game/Arena/DuelArena.unity";
    const string LayoutPath = "Assets/Game/Arena/BoardLayoutConfig.asset";
    static int errors;
    static double finishAt;
    static DuelArenaPlayModeCheck()
    {
        if (!Environment.GetCommandLineArgs().Contains("-duelArenaCheck")) return;
        Application.logMessageReceived += Capture;
        EditorApplication.playModeStateChanged += Changed;
        if (EditorApplication.isPlaying) SchedulePlayModeCheck();
        else ScheduleStart();
    }
    public static void BeginLobbyLoop()
    {
        BeginCommandLineCheck("-lobbyLoopCheck");
    }
    public static void BeginDeckBuilder()
    {
        BeginCommandLineCheck("-deckBuilderCheck");
    }
    public static void BeginMonsterGallery()
    {
        BeginCommandLineCheck("-monsterGalleryCheck");
    }
    public static void BeginReplayTheatre()
    {
        BeginCommandLineCheck("-replayTheatreCheck");
    }
    public static void BeginByoc()
    {
        BeginCommandLineCheck("-byocCheck");
    }
    public static void BeginWindBot()
    {
        BeginCommandLineCheck("-windBotCheck");
    }
    public static void BeginRemoteWebSocket()
    {
        BeginCommandLineCheck("-remoteWebSocketCheck");
    }
    public static void BeginVisualBoardAllocation()
    {
        BeginCommandLineCheck("-visualBoardAllocationCheck");
    }
    public static void BeginVisualBoard()
    {
        errors=0;
        SessionState.EraseBool("DuelArenaCheckStarted");
        SessionState.EraseBool("DuelArenaPlayModeCheckStarted");
        Application.logMessageReceived -= Capture; Application.logMessageReceived += Capture;
        EditorApplication.playModeStateChanged -= Changed; EditorApplication.playModeStateChanged += Changed;
        ScheduleStart();
    }
    private static void BeginCommandLineCheck(string flag)
    {
        Require(Environment.GetCommandLineArgs().Contains(flag), "Missing "+flag+".");
        errors=0;
        SessionState.EraseBool("DuelArenaCheckStarted");
        SessionState.EraseBool("DuelArenaPlayModeCheckStarted");
        Application.logMessageReceived -= Capture;
        Application.logMessageReceived += Capture;
        EditorApplication.playModeStateChanged -= Changed;
        EditorApplication.playModeStateChanged += Changed;
        ScheduleStart();
    }
    static void ScheduleStart()
    {
        if (SessionState.GetBool("DuelArenaCheckStarted", false)) return;
        SessionState.SetBool("DuelArenaCheckStarted", true);
        EditorApplication.delayCall += () =>
        {
            bool openLobby=Environment.GetCommandLineArgs().Contains("-lobbyLoopCheck") ||
                Environment.GetCommandLineArgs().Contains("-deckBuilderCheck") ||
                Environment.GetCommandLineArgs().Contains("-monsterGalleryCheck") ||
                Environment.GetCommandLineArgs().Contains("-replayTheatreCheck") ||
                Environment.GetCommandLineArgs().Contains("-byocCheck") ||
                Environment.GetCommandLineArgs().Contains("-windBotCheck") ||
                Environment.GetCommandLineArgs().Contains("-remoteWebSocketCheck") ||
                Environment.GetCommandLineArgs().Contains("-remoteBannerCheck");
            EditorSceneManager.OpenScene(openLobby ? "Assets/Scenes/Lobby.unity" : ScenePath);
            EditorApplication.isPlaying = true;
            EditorApplication.update += WaitForPlayMode;
        };
    }
    static void WaitForPlayMode()
    {
        if (!EditorApplication.isPlaying) return;
        EditorApplication.update -= WaitForPlayMode;
        SchedulePlayModeCheck();
    }
    static void Capture(string message, string stack, LogType type)
    {
        if (type == LogType.Warning || type == LogType.Error || type == LogType.Exception || type == LogType.Assert) errors++;
    }
    static void Changed(PlayModeStateChange state)
    {
        if (state != PlayModeStateChange.EnteredPlayMode) return;
        SchedulePlayModeCheck();
    }
    static void SchedulePlayModeCheck()
    {
        if (!EditorApplication.isPlaying || SessionState.GetBool("DuelArenaPlayModeCheckStarted", false)) return;
        SessionState.SetBool("DuelArenaPlayModeCheckStarted", true);
        EditorApplication.delayCall += BeginPlayModeCheck;
    }
    static void BeginPlayModeCheck()
    {
        if (!EditorApplication.isPlaying) return;
        bool lobbyCheck = Environment.GetCommandLineArgs().Contains("-lobbyLoopCheck");
        bool deckBuilderCheck = Environment.GetCommandLineArgs().Contains("-deckBuilderCheck");
        bool monsterGalleryCheck = Environment.GetCommandLineArgs().Contains("-monsterGalleryCheck");
        bool replayTheatreCheck = Environment.GetCommandLineArgs().Contains("-replayTheatreCheck");
        bool byocCheck = Environment.GetCommandLineArgs().Contains("-byocCheck");
        bool windBotCheck = Environment.GetCommandLineArgs().Contains("-windBotCheck");
        bool remoteWebSocketCheck = Environment.GetCommandLineArgs().Contains("-remoteWebSocketCheck");
        bool remoteBannerCheck = Environment.GetCommandLineArgs().Contains("-remoteBannerCheck");
        bool remoteLifecycleCheck = Environment.GetCommandLineArgs().Contains("-remoteLifecycleCheck");
        bool visualBoardAllocationCheck = Environment.GetCommandLineArgs().Contains("-visualBoardAllocationCheck");
        Debug.Log("DUEL_ARENA_ENTERED_PLAYMODE lobby=" + lobbyCheck);
        try { if (lobbyCheck) LobbyLoopPlayModeCheck.Start(); else if (!deckBuilderCheck && !monsterGalleryCheck && !replayTheatreCheck && !byocCheck && !windBotCheck && !remoteWebSocketCheck && !remoteBannerCheck && !remoteLifecycleCheck && !visualBoardAllocationCheck) Validate(); }
        catch (Exception ex) { Debug.LogException(ex); }
        if (deckBuilderCheck)
        {
            try { DeckBuilderPlayModeCheck.Start(); }
            catch (Exception ex) { Debug.LogException(ex); }
        }
        if (monsterGalleryCheck)
        {
            try { MonsterGalleryPlayModeCheck.Start(); }
            catch (Exception ex) { Debug.LogException(ex); }
        }
        if (replayTheatreCheck)
        {
            try { ReplayTheatrePlayModeCheck.Start(); }
            catch (Exception ex) { Debug.LogException(ex); }
        }
        if (byocCheck)
        {
            try { ByocPlayModeCheck.Start(); }
            catch (Exception ex) { Debug.LogException(ex); }
        }
        if (windBotCheck)
        {
            try { WindBotPlayModeCheck.Start(); }
            catch (Exception ex) { Debug.LogException(ex); }
        }
        if (visualBoardAllocationCheck)
        {
            try { VisualBoardAllocationCheck.Start(); }
            catch (Exception ex) { Debug.LogException(ex); }
        }
        if (remoteWebSocketCheck)
        {
            try { RemoteWebSocketPlayModeCheck.Start(); }
            catch (Exception ex) { Debug.LogException(ex); }
        }
        if (remoteBannerCheck)
        {
            try { RemoteBannerPlayModeCheck.Start(); }
            catch (Exception ex) { Debug.LogException(ex); }
        }
        if (remoteLifecycleCheck)
        {
            try { RemoteLifecyclePlayModeCheck.Start(); }
            catch (Exception ex) { Debug.LogException(ex); }
        }
        if (Environment.GetCommandLineArgs().Contains("-attackPointerCheck"))
        {
            try { AttackArrowPointerCheck.Start(); }
            catch (Exception ex) { Debug.LogException(ex); }
        }
        if (Environment.GetCommandLineArgs().Contains("-chainPointerCheck"))
        {
            try { ChainOverlayPointerCheck.Start(); }
            catch (Exception ex) { Debug.LogException(ex); }
        }
        if (Environment.GetCommandLineArgs().Contains("-hudPointerCheck"))
        {
            try { DuelHudPointerCheck.Start(); }
            catch (Exception ex) { Debug.LogException(ex); }
        }
        bool pointerCheck=Environment.GetCommandLineArgs().Contains("-handFanCheck") || Environment.GetCommandLineArgs().Contains("-attackPointerCheck") || Environment.GetCommandLineArgs().Contains("-chainPointerCheck") || Environment.GetCommandLineArgs().Contains("-hudPointerCheck");
        finishAt = EditorApplication.timeSinceStartup + (lobbyCheck ? 55 : deckBuilderCheck ? 30 : monsterGalleryCheck ? 18 : replayTheatreCheck ? 55 : byocCheck ? 35 : windBotCheck ? 125 : remoteWebSocketCheck ? 45 : remoteBannerCheck ? 8 : remoteLifecycleCheck ? 120 : pointerCheck ? 8 : 2);
        EditorApplication.update += Finish;
    }
    static void Finish()
    {
        if (Environment.GetCommandLineArgs().Contains("-lobbyLoopCheck") && LobbyLoopPlayModeCheck.Passed) finishAt = 0;
        if (Environment.GetCommandLineArgs().Contains("-deckBuilderCheck") && DeckBuilderPlayModeCheck.Passed) finishAt = 0;
        if (Environment.GetCommandLineArgs().Contains("-monsterGalleryCheck") && MonsterGalleryPlayModeCheck.Passed) finishAt = 0;
        if (Environment.GetCommandLineArgs().Contains("-replayTheatreCheck") && ReplayTheatrePlayModeCheck.Passed) finishAt = 0;
        if (Environment.GetCommandLineArgs().Contains("-byocCheck") && ByocPlayModeCheck.Passed) finishAt = 0;
        if (Environment.GetCommandLineArgs().Contains("-windBotCheck") && WindBotPlayModeCheck.Passed) finishAt = 0;
        if (Environment.GetCommandLineArgs().Contains("-remoteWebSocketCheck") && RemoteWebSocketPlayModeCheck.Passed) finishAt = 0;
        if (Environment.GetCommandLineArgs().Contains("-remoteBannerCheck") && RemoteBannerPlayModeCheck.Passed) finishAt = 0;
        if (Environment.GetCommandLineArgs().Contains("-remoteLifecycleCheck") && RemoteLifecyclePlayModeCheck.Passed) finishAt = 0;
        if (EditorApplication.timeSinceStartup < finishAt) return;
        Debug.Log("DUEL_ARENA_PLAYMODE_CHECK " + (errors == 0 ? "PASS" : "FAIL") + " warnings/errors=" + errors);
        EditorApplication.Exit(errors == 0 ? 0 : 1);
    }
    static void Require(bool condition, string message) { if (!condition) throw new Exception(message); }
    static void Validate()
    {
        var config = AssetDatabase.LoadAssetAtPath<BoardLayoutConfig>(LayoutPath);
        Require(config != null && config.Slots.Count == 32, "Expected 32 physical slots");
        for (int p = 0; p < 2; p++)
        {
            float s = p == 0 ? 1 : -1;
            for (int i = 0; i < 5; i++)
            {
                Check(config.GetSlot(BoardZone.Monster, p, i), new Vector3(s * (-4.3f + 2.15f * i), 0, -2 * s), p * 180);
                Check(config.GetSlot(BoardZone.SpellTrap, p, i), new Vector3(s * (-4.3f + 2.15f * i), 0, -4.9f * s), p * 180);
            }
            Check(config.GetSlot(BoardZone.Field, p), new Vector3(-6.8f * s, 0, -2 * s), p * 180);
            Check(config.GetSlot(BoardZone.Deck, p), new Vector3(6.8f * s, 0, -4.9f * s), p * 180);
            Check(config.GetSlot(BoardZone.ExtraDeck, p), new Vector3(-6.8f * s, 0, -4.9f * s), p * 180);
            Check(config.GetSlot(BoardZone.Graveyard, p), new Vector3(6.8f * s, 0, -2 * s), p * 180);
            Check(config.GetSlot(BoardZone.Banished, p), new Vector3(6.8f * s, .05f, 1f * s), p * 180);
            Check(config.GetSlot(BoardZone.ExtraMonster, p, 5), new Vector3(-2.15f * s, 0, 0), p * 180);
            Check(config.GetSlot(BoardZone.ExtraMonster, p, 6), new Vector3(2.15f * s, 0, 0), p * 180);
        }
        var board = GameObject.Find("Duel Board"); Require(board != null, "Board missing");
        var markers = board.GetComponentsInChildren<Collider>().Where(c => c.name.Contains("_P")).ToArray();
        Require(markers.Length == 32, "Expected 32 marker colliders");
        for (int i = 0; i < markers.Length; i++) for (int j = i + 1; j < markers.Length; j++)
            Require(!markers[i].bounds.Intersects(markers[j].bounds), "Overlapping markers: " + markers[i].name + ", " + markers[j].name);
        Require(Camera.main != null && RenderSettings.skybox != null, "Camera or skybox missing");
        if (Environment.GetCommandLineArgs().Contains("-hologramCheck")) CheckHolograms();
        if (Environment.GetCommandLineArgs().Contains("-visualBoardCheck")) VisualBoardPlayModeCheck.Run();
        if (Environment.GetCommandLineArgs().Contains("-handFanCheck")) HandFanPlayModeCheck.Run();
        if (Environment.GetCommandLineArgs().Contains("-selectionCheck")) DuelSelectionPlayModeCheck.Run();
        if (Environment.GetCommandLineArgs().Contains("-nativeSelectionCheck")) NativeSelectionPlayModeCheck.Run();
        if (Environment.GetCommandLineArgs().Contains("-attackArrowCheck")) AttackArrowPlayModeCheck.Run();
        if (Environment.GetCommandLineArgs().Contains("-chainOverlayCheck")) ChainOverlayPlayModeCheck.Run();
        if (Environment.GetCommandLineArgs().Contains("-duelHudCheck")) DuelHudPlayModeCheck.Run();
        if (Environment.GetCommandLineArgs().Contains("-actionPanelCheck")) ActionPanelPlayModeCheck.Run();
        Debug.Log("Validated 32 markers, mirrored team coordinates, shared zones, camera and skybox in PlayMode.");
    }
    static void CheckHolograms()
    {
        var fallback = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Presentation/HologramCard.prefab");
        var template = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Monsters/PoC/Dragon/Dragon.prefab");
        Require(fallback != null && template != null, "Missing hologram or CC0 template prefab");
        var factory = UnityEngine.Object.FindFirstObjectByType<MonsterVisualFactory>();
        Require(factory != null, "Scene visual factory missing"); var factoryObject = factory.gameObject;
        var face = Texture2D.whiteTexture;
        for (uint id = 90000001; id <= 90000024; id++)
        {
            var visual = factory.Create(id, factoryObject.transform, null, face);
            Require(visual != null && visual.GetComponent<HologramCardVisual>() != null, "Missing fallback visual " + id);
            Require(visual.GetComponentInChildren<TextMesh>().text == id.ToString(), "Incorrect card label " + id);
            var front = visual.transform.Find("Front").GetComponent<Renderer>(); var block = new MaterialPropertyBlock(); front.GetPropertyBlock(block);
            Require(block.GetTexture("_BaseMap") == face, "Card face texture missing " + id);
        }
        Require(factory.Create(90000001, factoryObject.transform, template) != null, "Missing template visual");
        Require(factory.Create(12345678, factoryObject.transform) != null, "Unknown card fallback failed");
        Debug.Log("Validated all 24 card IDs, supplied face textures, unknown-card fallback and CC0 template in PlayMode.");
    }
    static void Check(BoardSlot slot, Vector3 expected, float yaw)
        => Require(Vector3.Distance(slot.position, expected) < .001f && Mathf.Abs(Mathf.DeltaAngle(slot.yaw, yaw)) < .001f, "Incorrect slot: " + slot.zone + " " + slot.player + " " + slot.sequence);
}
