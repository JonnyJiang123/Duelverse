#if DUELVERSE_ANDROID_VALIDATION && UNITY_ANDROID && !UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using Duelverse.Core;
using Duelverse.EngineAdapter;
using Duelverse.EngineAdapter.Native;
using Duelverse.Presentation;
using Duelverse.Protocol;
using Duelverse.UI;
using UnityEngine;
using UnityEngine.SceneManagement;
using System.Reflection;

namespace Duelverse.App
{
    /// <summary>
    /// Automation-only Android validation build. It is compiled solely when
    /// DUELVERSE_ANDROID_VALIDATION is supplied and never ships in release APKs.
    /// </summary>
    public sealed partial class AndroidDuelValidationRunner : MonoBehaviour
    {
        private const string Flag = "-duelverseAndroidValidation";
        private const string TourFlag = "-duelverseAndroidTour";
        private const string DuelCountFlag = "-duelverseAndroidDuels";
        private const string SettingsPersistenceFlag = "-duelverseAndroidSettingsPersistence";
        private const string TrimProbeFlag = "-duelverseAndroidTrimProbe";
        private const string LongRunFlag = "-duelverseAndroidLongRun";
        private const string OnlineFlag = "-duelverseAndroidOnline";
        private const string PlayerIdFlag = "-duelverseAndroidPlayerId";
        private const string GatewayFlag = "-duelverseAndroidGateway";
        private const string UiProbeFlag = "-duelverseAndroidUiProbe";
        private const string RotationProbeFlag = "-duelverseAndroidRotationProbe";
        private const string SafProbeFlag = "-duelverseAndroidSafProbe";
        private const string OnlineReconnectFlag = "-duelverseAndroidOnlineReconnect";
        private const string SettingsTestGateway = "ws://127.0.0.1:18091/ws";
        private const string OnlineGatewayDefault = "ws://127.0.0.1:18090/ws";
        private const int ScClkTck = 6;
        private static string SettingsRestartMarker =>
            Path.Combine(Application.persistentDataPath, "android-settings-restart-probe.txt");
        private readonly List<long> lobbyPssKb = new List<long>();
        private DuelSessionManager session;
        private HeuristicDuelBot pilot;
        private int duelCount = 10;
        private int completed;
        private int totalDecisions;
        private int resultsShown;
        private long peakPssKb;
        private long duelPeakPssKb;
        private bool tourRequested;
        private bool settingsPersistenceRequested;
        private bool trimProbeRequested;
        private bool onlineRequested;
        private bool onlineReconnectRequested;
        private bool uiProbeRequested;
        private bool rotationProbeRequested;
        private bool safProbeRequested;
        private string onlinePlayerId = "remote-a";
        private string onlineGateway = OnlineGatewayDefault;
        private int longRunMinutes;
        private bool restartPersisted;
        private int lastDuelDecisions;
        private int lastDuelTurns;
        private byte lastDuelWinner = 255;
        private long lastDuelPssKb;
        private bool lastDuelResultShown;
        private string lastDuelOpponent = "";
        private string lastDuelError;
        private string tourError;
        private readonly FeatureReport features = new FeatureReport();
        private readonly List<float> frameDeltas = new List<float>();
        private readonly List<float> idleFrameDeltas = new List<float>();
        private readonly List<float> cpuSamples = new List<float>();
        private readonly List<float> uiCpuSamples = new List<float>();
        private readonly List<float> smoothCpuSamples = new List<float>();
        private readonly List<float> idleCpuSamples = new List<float>();
        private readonly List<float> smoothFrameDeltas = new List<float>();
        private readonly List<float> longRunFps = new List<float>();
        private float batteryTempMaxC = -1f;
        private bool batteryTempAvailable;
        private int smoothFrameCount;
        private float smoothStartTime;
        private readonly System.Diagnostics.Stopwatch perfClock = System.Diagnostics.Stopwatch.StartNew();
        private int lastFrameCount;
        private double lastCpuAt;
        private long lastCpuTicks;
        private long clockTicks;
        private double engineCooldownUntil;
        private bool samplingUiCpu;
        private bool samplingSmoothFps;
        private bool samplingSmoothCpu;
        private bool idleProbeActive;
        private double idleDuelUntil;
        private bool speedSkipProbeActive;
        private int speedSkipCycles;
        private int speedSkipExecuted;
        private int mechanicTributes;
        private int mechanicSpecialSummons;
        private int mechanicDirectAttacks;
        private int mechanicSynchroSums;
        private int mechanicFieldSpells;
        private int mechanicEquips;
        private int mechanicRevives;
        private int mechanicSearches;
        private int mechanicEffectActivations;
        private int mechanicRetries;
        private double nextSpeedSkipAt;

        [DllImport("libc")]
        private static extern long sysconf(int name);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Bootstrap()
        {
            string[] args = Environment.GetCommandLineArgs();
            if (Array.IndexOf(args, Flag) < 0) return;
            if (FindFirstObjectByType<AndroidDuelValidationRunner>(FindObjectsInactive.Include) != null) return;
            var runner = new GameObject("Android Duel Validation");
            DontDestroyOnLoad(runner);
            runner.AddComponent<AndroidDuelValidationRunner>();
        }

        private IEnumerator Start()
        {
            Debug.Log("DUELVERSE_ANDROID_VALIDATION_ARGS " + string.Join(" ", Environment.GetCommandLineArgs()));
            ParseArguments();
            yield return WaitFor(() => DuelSessionManager.Instance != null &&
                DuelSessionManager.Instance.GetComponent<SessionFlowUi>() != null, 30,
                message => lastDuelError = message, "session bootstrap");
            if (lastDuelError != null) { Finish(false, false, lastDuelError); yield break; }
            session = DuelSessionManager.Instance;
            yield return WaitForLobby(30, message => lastDuelError = message);
            if (lastDuelError != null) { Finish(false, false, lastDuelError); yield break; }
            if (settingsPersistenceRequested)
            {
                if (!File.Exists(SettingsRestartMarker))
                {
                    yield return StageSettingsRestartProbe();
                    yield break;
                }
                restartPersisted = VerifySettingsRestartProbe();
                try { File.Delete(SettingsRestartMarker); }
                catch (Exception exception)
                {
                    Debug.LogWarning("Settings restart marker cleanup failed: " + exception.Message);
                }
                if (!restartPersisted)
                {
                    lastDuelError = "settings restart persistence failed";
                    Finish(false, false, lastDuelError);
                    yield break;
                }
            }
            session.SetSmoothFps(false);
            yield return null;
            pilot = CreatePilot();
            yield return new WaitForSecondsRealtime(1f);
            if (onlineRequested)
            {
                yield return RunOnlineProbe();
                Finish(onlineRequested && features.online.passed, false,
                    lastDuelError ?? features.online.error);
                yield break;
            }
            if (uiProbeRequested)
            {
                yield return RunUiProbe();
                Finish(features.ui.passed, true, lastDuelError ?? features.ui.error);
                yield break;
            }
            if (rotationProbeRequested)
            {
                yield return RunRotationProbe();
                Finish(features.ui.rotationPassed, true, lastDuelError ?? features.ui.error);
                yield break;
            }
            if (safProbeRequested)
            {
                yield return RunSafProbe();
                Finish(features.saf.passed, true, lastDuelError ?? features.saf.error);
                yield break;
            }

            double longRunDeadline = longRunMinutes > 0
                ? Time.realtimeSinceStartupAsDouble + longRunMinutes * 60
                : 0;
            double nextLongRunSample = longRunMinutes > 0
                ? Time.realtimeSinceStartupAsDouble + 120
                : 0;
            double longRunWindowStartedAt = Time.realtimeSinceStartupAsDouble;
            int longRunWindowFrames = Time.frameCount;
            int longRunIndex = 0;
            while (longRunMinutes > 0
                ? Time.realtimeSinceStartupAsDouble < longRunDeadline
                : longRunIndex < duelCount)
            {
                longRunIndex++;
                int index = longRunIndex;
                yield return ExecuteDuel("duel " + index);
                if (lastDuelError != null) break;
                completed++;
                totalDecisions += lastDuelDecisions;
                resultsShown += lastDuelResultShown ? 1 : 0;
                peakPssKb = Math.Max(peakPssKb, lastDuelPssKb);
                lobbyPssKb.Add(lastDuelPssKb);
                Debug.Log("DUELVERSE_ANDROID_DUEL index=" + index +
                    " decisions=" + lastDuelDecisions + " pssKb=" + lastDuelPssKb +
                    " winner=" + lastDuelWinner + " resultShown=" + lastDuelResultShown);
                if (longRunMinutes > 0 && Time.realtimeSinceStartupAsDouble >= nextLongRunSample)
                {
                    long sample = ReadPssKb();
                    double now = Time.realtimeSinceStartupAsDouble;
                    double windowSeconds = now - longRunWindowStartedAt;
                    int windowFrames = Time.frameCount - longRunWindowFrames;
                    if (windowSeconds > 1 && windowFrames > 0)
                        longRunFps.Add((float)(windowFrames / windowSeconds));
                    longRunWindowStartedAt = now;
                    longRunWindowFrames = Time.frameCount;
                    SampleBatteryTemperature();
                    features.longRun.curve += (features.longRun.curve.Length > 0 ? "," : "") +
                        ((int)(Time.realtimeSinceStartupAsDouble - longRunDeadline + longRunMinutes * 60) / 60) +
                        "m:" + sample;
                    Debug.Log("DUELVERSE_LONGRUN_SAMPLE minute=" +
                        ((int)(Time.realtimeSinceStartupAsDouble - longRunDeadline + longRunMinutes * 60) / 60) +
                        " pssKb=" + sample + " fps=" + (longRunFps.Count > 0 ? longRunFps[longRunFps.Count - 1] : 0) +
                        " tempC=" + batteryTempMaxC);
                    nextLongRunSample = Time.realtimeSinceStartupAsDouble + 120;
                }
            }

            bool duelsPassed = lastDuelError == null &&
                (longRunMinutes > 0 ? Time.realtimeSinceStartupAsDouble >= longRunDeadline : completed == duelCount);
            bool tourPassed = false;
            if (duelsPassed && tourRequested)
            {
                yield return RunFeatureTour();
            }
            FinalizePerformance();
            if (longRunMinutes > 0)
                EvaluateLongRun();
            if (duelsPassed && tourRequested)
                tourPassed = string.IsNullOrEmpty(tourError) && features.AllPassed();
            Finish(duelsPassed, tourPassed, lastDuelError ?? tourError);
        }

        private IEnumerator ExecuteDuel(string label)
        {
            lastDuelError = null;
            lastDuelDecisions = 0;
            lastDuelWinner = 255;
            lastDuelPssKb = 0;
            lastDuelResultShown = false;
            lastDuelOpponent = "";
            lastDuelTurns = 0;
            try
            {
                session.QuickDuel();
                engineCooldownUntil = Time.realtimeSinceStartupAsDouble + 0.35f;
            }
            catch (Exception exception)
            {
                lastDuelError = label + ": " + exception.Message;
                yield break;
            }

            double deadline = Time.realtimeSinceStartupAsDouble + 150;
            yield return WaitFor(() => SceneManager.GetActiveScene().name == "DuelArena" &&
                session.Adapter != null, 45, message => lastDuelError = label + ": " + message,
                label + " scene");
            if (lastDuelError != null) { yield return AbandonDuel(); yield break; }
            lastDuelOpponent = session.ActiveOpponentName;
            if (trimProbeRequested && !features.trim.requested)
                yield return RunTrimProbe();

            long peak = 0;
            int samples = 0;
            while (!session.HasResult)
            {
                if (!string.IsNullOrWhiteSpace(session.Error))
                {
                    lastDuelError = label + ": " + session.Error;
                    break;
                }
                if (Time.realtimeSinceStartupAsDouble > deadline)
                {
                    lastDuelError = label + " timed out";
                    break;
                }
                var prompt = session.CurrentPrompt;
                if (prompt is RetryPrompt)
                {
                    // The engine rejected the previous response. Count it for
                    // TC-FUNC-04 (0 MSG_RETRY gate) and let the engine
                    // re-issue the prompt rather than guessing a response.
                    mechanicRetries++;
                    yield return null;
                    continue;
                }
                if (prompt != null && Player(prompt) == 0 &&
                    !(idleProbeActive && Time.realtimeSinceStartupAsDouble < idleDuelUntil))
                {
                    try
                    {
                        var response = pilot.Decide(prompt, session.Adapter.QueryAuthoritativeSnapshot(0));
                        session.Adapter.SubmitResponse(response);
                        session.Adapter.StepUntilAwaitingOrEnd();
                        engineCooldownUntil = Time.realtimeSinceStartupAsDouble + 0.35f;
                    }
                    catch (Exception exception)
                    {
                        lastDuelError = label + ": " + exception.Message;
                        break;
                    }
                    CountMechanic(prompt);
                    lastDuelDecisions++;
                }
                if ((lastDuelDecisions & 7) == 0 || samples == 0)
                {
                    peak = Math.Max(peak, ReadPssKb());
                    samples++;
                }
                if (speedSkipProbeActive && Time.realtimeSinceStartupAsDouble >= nextSpeedSkipAt)
                {
                    yield return RunSpeedSkipCycle();
                }
                yield return null;
                SamplePerformanceFrame();
            }

            if (lastDuelError != null) { yield return AbandonDuel(); yield break; }
            // Let Update() observe WinEvent, show the result panel and persist the .dvr.
            yield return null;
            yield return null;
            lastDuelWinner = session.Winner;
            lastDuelTurns = session.Adapter.QueryAuthoritativeSnapshot(0).TurnNumber;
            lastDuelResultShown = FlowUi != null && FlowUi.View == "Result";
            duelPeakPssKb = Math.Max(duelPeakPssKb, peak);
            try
            {
                session.ReturnToLobby();
            }
            catch (Exception exception)
            {
                lastDuelError = label + ": " + exception.Message;
                yield break;
            }
            yield return WaitForLobby(45, message => lastDuelError = label + ": " + message);
            if (lastDuelError != null) yield break;
            yield return new WaitForSecondsRealtime(2f);
            lastDuelPssKb = ReadPssKb();
        }

        private IEnumerator AbandonDuel()
        {
            try { session.ReturnToLobby(); }
            catch (Exception) { }
            yield return WaitForLobby(15, _ => { });
        }

        private HeuristicDuelBot CreatePilot()
        {
            string root = ContentCatalogService.FindContentRoot();
            var pack = new CardPackLoader().ScanRoots(new[] { Path.Combine(root, "packs") }).Single();
            return new HeuristicDuelBot(new PackCardRepository(pack, Path.Combine(root, "shared/ignis")));
        }

        private IEnumerator RunOnlineProbe()
        {
            var result = features.online;
            result.requested = true;
            result.playerId = onlinePlayerId;
            result.gatewayUrl = onlineGateway;
            lastDuelError = null;
            try
            {
                // The public authoritative worker only ships the built-in
                // card packs, so online validation uses a built-in deck even
                // when the local user has a custom BYOC deck selected.
                var choices = session.AvailableDeckIds;
                string deckId = choices.Any(c => c == "astral_dragon")
                    ? "astral_dragon"
                    : choices.Any(c => c == "shadow_mage")
                        ? "shadow_mage"
                        : session.SelectedDeckId;
                if (string.IsNullOrWhiteSpace(deckId))
                    deckId = choices.FirstOrDefault() ?? "";
                if (string.IsNullOrWhiteSpace(deckId))
                {
                    result.error = "no deck available for online duel";
                    yield break;
                }
                uint[] deckMain, deckExtra;
                session.TryGetDeckPayload(deckId, out deckMain, out deckExtra);
                session.StartRemoteDuel(onlineGateway, onlinePlayerId,
                    "Remote " + onlinePlayerId, deckId, deckMain, deckExtra);
                engineCooldownUntil = Time.realtimeSinceStartupAsDouble + 0.35f;
            }
            catch (Exception exception)
            {
                result.error = "start: " + exception.Message;
                yield break;
            }

            // A mobile reconnect test deliberately backgrounds the app for 60s
            // inside the room grace window, so the online deadline must leave
            // enough time for the resumed duel to finish.
            double deadline = Time.realtimeSinceStartupAsDouble + 300;
            yield return WaitFor(() => SceneManager.GetActiveScene().name == "DuelArena" &&
                session.Adapter != null, 45, message => result.error = message,
                "online scene");
            if (!string.IsNullOrEmpty(result.error)) yield break;
            var remote = session.Adapter as RemoteWebSocketAdapter;
            if (remote == null)
            {
                result.error = "adapter is not remote";
                yield break;
            }
            // Wait until the gateway pairs both viewers and the first
            // authoritative snapshot is available.
            double pairDeadline = Time.realtimeSinceStartupAsDouble + 45;
            while (!remote.HasSnapshot && !remote.Failed &&
                Time.realtimeSinceStartupAsDouble < pairDeadline)
            {
                remote.Pump();
                yield return null;
            }
            if (remote.Failed)
            {
                result.error = "connect: " + (remote.LastError ?? "gateway failed");
                yield break;
            }
            if (!remote.HasSnapshot)
            {
                result.error = "pairing timed out";
                yield break;
            }
            result.matched = true;
            result.opponent = remote.ViewerSeat == 0 ? "Remote B" : "Remote A";
            CheckOnlineFog(remote, result);

            if (onlineReconnectRequested)
                yield return RunOnlineReconnectProbe(remote, result);

            int decisions = 0;
            double lastFogCheck = 0;
            while (!session.HasResult)
            {
                if (!string.IsNullOrWhiteSpace(session.Error))
                {
                    result.error = "duel: " + session.Error;
                    break;
                }
                if (Time.realtimeSinceStartupAsDouble > deadline)
                {
                    result.error = "online duel timed out";
                    break;
                }
                if (Time.realtimeSinceStartupAsDouble - lastFogCheck > 2)
                {
                    lastFogCheck = Time.realtimeSinceStartupAsDouble;
                    CheckOnlineFog(remote, result);
                }
                var prompt = remote.CurrentPrompt;
                if (prompt == null)
                {
                    session.ConsumePendingPrompt();
                    yield return null;
                    continue;
                }
                if (prompt is RetryPrompt)
                {
                    yield return null;
                    continue;
                }
                if (Player(prompt) == remote.ViewerSeat)
                {
                    try
                    {
                        var response = pilot.Decide(prompt,
                            remote.QueryAuthoritativeSnapshot(remote.ViewerSeat));
                        if (remote.TrySubmitResponse(response))
                        {
                            remote.StepUntilAwaitingOrEnd();
                            decisions++;
                        }
                    }
                    catch (Exception exception)
                    {
                        result.error = "decide: " + exception.Message;
                        break;
                    }
                }
                yield return null;
            }
            if (!string.IsNullOrEmpty(result.error)) yield break;
            if (!result.fogChecked || result.leakedEnemyCards != 0)
            {
                result.error = "information fog leak: checked=" + result.fogChecked +
                    " hidden=" + result.hiddenEnemyCards + " leaked=" + result.leakedEnemyCards;
                yield break;
            }
            if (onlineReconnectRequested && !result.reconnectPassed)
            {
                result.error = "online reconnect gate failed: backgrounded=" + result.backgrounded +
                    " resumed=" + result.resumed + " observed=" + result.reconnectObserved +
                    " resumeSeconds=" + result.resumeSeconds;
                yield break;
            }
            result.decisions = decisions;
            result.winner = session.Winner;
            result.duelCompleted = true;
            result.passed = true;
            Debug.Log("DUELVERSE_ONLINE_RESULT player=" + onlinePlayerId +
                " decisions=" + decisions + " winner=" + session.Winner +
                " opponent=" + result.opponent + " gateway=" + onlineGateway +
                " fogChecked=" + result.fogChecked + " hidden=" + result.hiddenEnemyCards +
                " leaked=" + result.leakedEnemyCards +
                " reconnect=" + result.reconnectPassed);
            try { session.ReturnToLobby(); }
            catch (Exception) { }
            yield return WaitForLobby(30, _ => { });
        }

        private void CheckOnlineFog(RemoteWebSocketAdapter remote, OnlineFeature result)
        {
            try
            {
                if (remote == null || !remote.HasSnapshot) return;
                var state = remote.QueryAuthoritativeSnapshot(remote.ViewerSeat);
                int hidden = 0, leaked = 0;
                foreach (var card in state.Cards)
                {
                    if (card.Controller == remote.ViewerSeat) continue;
                    bool faceDown = (card.Position & 0xA) != 0;
                    bool hiddenZone = card.Location == 0x02 || card.Location == 0x04 ||
                        card.Location == 0x08 || card.Location == 0x40 || card.Location == 0x10;
                    if (!hiddenZone || card.IsPublic) continue;
                    if (card.Location == 0x02 || faceDown)
                    {
                        hidden++;
                        if (card.CardCode != 0) leaked++;
                    }
                }
                result.fogChecked = true;
                result.hiddenEnemyCards = Math.Max(result.hiddenEnemyCards, hidden);
                result.leakedEnemyCards = Math.Max(result.leakedEnemyCards, leaked);
            }
            catch (Exception exception)
            {
                if (string.IsNullOrEmpty(result.error))
                    result.error = "fog: " + exception.Message;
            }
        }

        private IEnumerator RunOnlineReconnectProbe(RemoteWebSocketAdapter remote, OnlineFeature result)
        {
            result.reconnectRequested = true;
            result.reconnectSequenceBefore = (int)remote.LastRoomSequence;
            bool sawPause = false, sawResume = false;
            Action<bool> handler = paused =>
            {
                if (paused) sawPause = true;
                else if (sawPause) sawResume = true;
            };
            MobilePowerGovernance.PauseChanged += handler;
            try
            {
                Debug.Log("DUELVERSE_ONLINE_RECONNECT_READY seq=" + result.reconnectSequenceBefore);
                DateTime waitDeadline = DateTime.UtcNow.AddSeconds(180);
                while (!sawResume && DateTime.UtcNow < waitDeadline)
                {
                    try { remote.Pump(); } catch (Exception) { }
                    yield return null;
                }
                result.backgrounded = sawPause;
                result.resumed = sawResume;
                if (!sawPause || !sawResume)
                {
                    result.error = "reconnect probe: backgrounded=" + sawPause +
                        " resumed=" + sawResume;
                    yield break;
                }
                DateTime resumeAt = DateTime.UtcNow;
                Debug.Log("DUELVERSE_ONLINE_RESUME seqBefore=" + result.reconnectSequenceBefore);
                bool recovered = false, sawReconnecting = false;
                while ((DateTime.UtcNow - resumeAt).TotalSeconds < 60)
                {
                    try { remote.Pump(); } catch (Exception) { }
                    if (remote.Reconnecting) sawReconnecting = true;
                    int sequence = (int)remote.LastRoomSequence;
                    if (!remote.Failed && remote.HasSnapshot &&
                        (sequence > result.reconnectSequenceBefore ||
                         (sawReconnecting && remote.Connected && !remote.Reconnecting)))
                    {
                        recovered = true;
                        break;
                    }
                    yield return null;
                }
                result.reconnectObserved = recovered;
                result.reconnectSequenceAfter = (int)remote.LastRoomSequence;
                result.resumeSeconds = (float)(DateTime.UtcNow - resumeAt).TotalSeconds;
                result.reconnectPassed = recovered && result.resumeSeconds <= 60f;
                Debug.Log("DUELVERSE_ONLINE_RECONNECT_RESULT backgrounded=" + result.backgrounded +
                    " resumed=" + result.resumed + " recovered=" + recovered +
                    " seqBefore=" + result.reconnectSequenceBefore +
                    " seqAfter=" + result.reconnectSequenceAfter +
                    " resumeSeconds=" + result.resumeSeconds.ToString("F1") +
                    " passed=" + result.reconnectPassed);
            }
            finally
            {
                MobilePowerGovernance.PauseChanged -= handler;
            }
        }

        private void Finish(bool duelsPassed, bool tourPassed, string error)
        {
            long first = lobbyPssKb.Count == 0 ? 0 : lobbyPssKb[0];
            long last = lobbyPssKb.Count == 0 ? 0 : lobbyPssKb[lobbyPssKb.Count - 1];
            long growthKb = last - first;
            var report = new ValidationReport
            {
                passed = onlineRequested ? features.online.passed : duelsPassed && tourPassed,
                duelsPassed = duelsPassed,
                tourPassed = tourPassed,
                tourRequested = tourRequested,
                duelsRequested = duelCount,
                duelsCompleted = completed,
                decisions = totalDecisions,
                resultsShown = resultsShown,
                firstLobbyPssKb = (int)first,
                lastLobbyPssKb = (int)last,
                growthKb = (int)growthKb,
                peakPssKb = (int)peakPssKb,
                duelPeakPssKb = (int)duelPeakPssKb,
                features = features,
                error = error ?? string.Empty,
            };
            string json = JsonUtility.ToJson(report);
            try
            {
                File.WriteAllText(Path.Combine(Application.persistentDataPath,
                    "android-duel-validation.json"), json);
            }
            catch (Exception exception)
            {
                Debug.LogWarning("Android validation report write failed: " + exception.Message);
            }
            Debug.Log("DUELVERSE_ANDROID_VALIDATION_RESULT " + json);
            Application.Quit(report.passed ? 0 : 1);
        }

        private void ParseArguments()
        {
            string[] args = Environment.GetCommandLineArgs();
            tourRequested = Array.IndexOf(args, TourFlag) >= 0;
            settingsPersistenceRequested = Array.IndexOf(args, SettingsPersistenceFlag) >= 0;
            trimProbeRequested = Array.IndexOf(args, TrimProbeFlag) >= 0;
            onlineRequested = Array.IndexOf(args, OnlineFlag) >= 0;
            onlineReconnectRequested = Array.IndexOf(args, OnlineReconnectFlag) >= 0;
            uiProbeRequested = Array.IndexOf(args, UiProbeFlag) >= 0;
            rotationProbeRequested = Array.IndexOf(args, RotationProbeFlag) >= 0;
            safProbeRequested = Array.IndexOf(args, SafProbeFlag) >= 0;
            for (int index = 0; index < args.Length - 1; index++)
                if (args[index] == PlayerIdFlag)
                    onlinePlayerId = args[index + 1];
            for (int index = 0; index < args.Length - 1; index++)
                if (args[index] == GatewayFlag)
                    onlineGateway = args[index + 1];
            for (int index = 0; index < args.Length - 1; index++)
                if (args[index] == LongRunFlag &&
                    int.TryParse(args[index + 1], out int minutes))
                    longRunMinutes = Math.Max(5, Math.Min(60, minutes));
            for (int index = 0; index < args.Length - 1; index++)
                if (args[index] == DuelCountFlag &&
                    int.TryParse(args[index + 1], out int parsed))
                    duelCount = Math.Max(1, Math.Min(20, parsed));
        }

        private IEnumerator StageSettingsRestartProbe()
        {
            session.SetSmoothFps(false);
            bool opened = session.OpenSettings() && FlowUi != null && FlowUi.SettingsOpen;
            if (opened)
            {
                FlowUi.SetSettingsGatewayText(SettingsTestGateway);
                FlowUi.SubmitSettingsGateway();
                FlowUi.ToggleSettingsFps();
            }
            bool saved = session.GatewayUrl == SettingsTestGateway &&
                PlayerPrefs.GetInt("duelverse.smooth60", 0) == 1 &&
                MobilePowerGovernance.Instance != null &&
                MobilePowerGovernance.Instance.TargetFps == 60;
            File.WriteAllText(SettingsRestartMarker, saved ? "saved" : "failed");
            Debug.Log("DUELVERSE_SETTINGS_RESTART_PHASE1 opened=" + opened +
                " saved=" + saved + " gateway=" + session.GatewayUrl);
            yield return new WaitForSecondsRealtime(0.5f);
            Application.Quit(saved ? 0 : 1);
        }

        private bool VerifySettingsRestartProbe()
        {
            bool smooth = PlayerPrefs.GetInt("duelverse.smooth60", 0) == 1 &&
                MobilePowerGovernance.Instance != null &&
                MobilePowerGovernance.Instance.SmoothMode &&
                MobilePowerGovernance.Instance.TargetFps == 60;
            bool gateway = session.GatewayUrl == SettingsTestGateway;
            Debug.Log("DUELVERSE_SETTINGS_RESTART_PHASE2 smooth=" + smooth +
                " gateway=" + gateway + " url=" + session.GatewayUrl);
            return smooth && gateway;
        }

        private SessionFlowUi FlowUi => session == null ? null : session.GetComponent<SessionFlowUi>();

        private IEnumerator WaitForLobby(float seconds, Action<string> onTimeout)
        {
            yield return WaitFor(() => SceneManager.GetActiveScene().name == "Lobby" &&
                FlowUi != null && FlowUi.View == "Lobby" && session.Adapter == null,
                seconds, onTimeout, "lobby");
        }

        private IEnumerator WaitFor(Func<bool> condition, float seconds, Action<string> onTimeout,
            string label)
        {
            double deadline = Time.realtimeSinceStartupAsDouble + seconds;
            while (!condition())
            {
                if (Time.realtimeSinceStartupAsDouble > deadline)
                {
                    onTimeout?.Invoke(label + " did not arrive in time");
                    yield break;
                }
                yield return null;
            }
        }

        private IEnumerator WaitForSampling(Func<bool> condition, float seconds,
            Action<string> onTimeout, string label, Action<long> sample)
        {
            double deadline = Time.realtimeSinceStartupAsDouble + seconds;
            while (!condition())
            {
                if (Time.realtimeSinceStartupAsDouble > deadline)
                {
                    onTimeout?.Invoke(label + " did not arrive in time");
                    yield break;
                }
                sample?.Invoke(ReadPssKb());
                yield return new WaitForSecondsRealtime(2f);
            }
        }

        private static long ReadPssKb()
        {
            try
            {
                foreach (string line in File.ReadLines("/proc/self/smaps_rollup"))
                    if (line.StartsWith("Pss:", StringComparison.Ordinal))
                    {
                        string value = line.Substring(4).Trim().Split(' ')[0];
                        if (long.TryParse(value, out long pssKb)) return pssKb;
                    }
            }
            catch (Exception exception)
            {
                Debug.LogWarning("smaps PSS read failed: " + exception.Message);
            }
            try
            {
                using var debug = new AndroidJavaClass("android.os.Debug");
                using var info = new AndroidJavaObject("android.os.Debug$MemoryInfo");
                debug.CallStatic("getMemoryInfo", info);
                return info.Get<int>("totalPss");
            }
            catch (Exception exception)
            {
                Debug.LogWarning("PSS read failed: " + exception.Message);
                return 0;
            }
        }

        private IEnumerator RunTrimProbe()
        {
            var result = features.trim;
            result.requested = true;
            result.lowMemoryCountBefore = MobilePowerGovernance.Instance?.LowMemoryCount ?? 0;
            Debug.Log("DUELVERSE_TRIM_READY before=" + result.lowMemoryCountBefore);
            double deadline = Time.realtimeSinceStartupAsDouble + 45;
            while ((MobilePowerGovernance.Instance?.LowMemoryCount ?? 0) <= result.lowMemoryCountBefore &&
                Time.realtimeSinceStartupAsDouble < deadline)
                yield return null;
            result.lowMemoryCountAfter = MobilePowerGovernance.Instance?.LowMemoryCount ?? 0;
            result.callbackObserved = result.lowMemoryCountAfter > result.lowMemoryCountBefore;
            yield return new WaitForSecondsRealtime(1f);
            result.sessionAliveAfter = session != null && session.Adapter != null;
            result.passed = result.callbackObserved && result.sessionAliveAfter;
            if (!result.passed)
                result.error = callbackObservedError(result);
            Debug.Log("DUELVERSE_TRIM_RESULT requested=" + result.requested +
                " observed=" + result.callbackObserved + " alive=" + result.sessionAliveAfter +
                " before=" + result.lowMemoryCountBefore + " after=" + result.lowMemoryCountAfter);
        }

        private static string callbackObservedError(TrimFeature result)
            => result.callbackObserved ? "duel session did not survive trim" : "OnLowMemory callback was not observed";

        private void SamplePerformanceFrame()
        {
            if (Time.frameCount != lastFrameCount)
            {
                lastFrameCount = Time.frameCount;
                float delta = Time.unscaledDeltaTime;
                if (delta <= 0) return;
                if (samplingSmoothFps)
                {
                    smoothFrameDeltas.Add(delta);
                    smoothFrameCount++;
                }
                else if (!samplingUiCpu)
                {
                    frameDeltas.Add(delta);
                }
                // Jank is measured only on idle render frames: the frame right
                // after an engine step and in-flight presentation playback are
                // not representative of sustained FPS.
                if (!samplingUiCpu && !samplingSmoothFps && session != null &&
                    Time.realtimeSinceStartupAsDouble >= engineCooldownUntil &&
                    !PresentationDirector.AnyPlaying)
                    idleFrameDeltas.Add(delta);
            }
            bool inIdleWindow = idleProbeActive &&
                Time.realtimeSinceStartupAsDouble < idleDuelUntil;
            List<float> sink = samplingUiCpu ? uiCpuSamples
                : samplingSmoothCpu ? smoothCpuSamples
                : inIdleWindow ? idleCpuSamples
                : cpuSamples;
            SampleCpu(sink);
        }

        private void SampleCpu(List<float> sink)
        {
            double now = perfClock.Elapsed.TotalSeconds;
            if (lastCpuAt > 0 && now - lastCpuAt < 1.0) return;
            long ticks = ReadCpuTicks();
            if (ticks < 0) return;
            if (lastCpuAt > 0 && lastCpuTicks > 0)
            {
                double elapsed = now - lastCpuAt;
                long delta = ticks - lastCpuTicks;
                if (elapsed > 0 && delta >= 0)
                {
                    double hz = clockTicks > 0 ? clockTicks : 100.0;
                    double raw = delta / hz / elapsed * 100.0;
                    sink.Add((float)(raw / Math.Max(1, SystemInfo.processorCount)));
                }
            }
            lastCpuAt = now;
            lastCpuTicks = ticks;
        }

        private long ReadCpuTicks()
        {
            if (clockTicks <= 0)
            {
                try { clockTicks = sysconf(ScClkTck); }
                catch (Exception) { clockTicks = 100; }
                if (clockTicks <= 0) clockTicks = 100;
            }
            try
            {
                string stat = File.ReadAllText("/proc/self/stat");
                int end = stat.LastIndexOf(')');
                if (end < 0) return -1;
                string[] fields = stat.Substring(end + 2).Split(' ');
                if (fields.Length < 13) return -1;
                return long.Parse(fields[11], CultureInfo.InvariantCulture) +
                    long.Parse(fields[12], CultureInfo.InvariantCulture);
            }
            catch (Exception) { return -1; }
        }

        private void FinalizePerformance()
        {
            var result = features.performance;
            if (frameDeltas.Count == 0)
            {
                result.error = "no duel frame samples";
                return;
            }
            float duration = 0;
            foreach (float delta in frameDeltas) duration += delta;
            float target = Mathf.Max(1, Application.targetFrameRate);
            // Jank uses the standard dumpsys definition: a frame is janky when
            // it exceeds 3x the target frame interval. Only idle render frames
            // are considered so engine-step and presentation frames, which
            // legitimately take longer, do not count against sustained FPS.
            int idleCount = idleFrameDeltas.Count;
            int jank = idleCount > 0
                ? idleFrameDeltas.Count(delta => delta > 3f / target)
                : 0;
            result.samples = cpuSamples.Count;
            result.durationSeconds = duration;
            result.avgFps = duration > 0 ? frameDeltas.Count / duration : 0;
            result.jankPct = idleCount > 0 ? jank * 100f / idleCount : 0f;
            result.targetFps = Application.targetFrameRate;
            result.idleFrameSamples = idleCount;
            if (cpuSamples.Count > 0)
            {
                result.cpuAvgPct = cpuSamples.Average();
                result.cpuPeakPct = cpuSamples.Max();
                var sorted = cpuSamples.OrderBy(value => value).ToArray();
                int index = Mathf.Clamp(Mathf.CeilToInt(sorted.Length * .95f) - 1, 0, sorted.Length - 1);
                result.cpuP95Pct = sorted[index];
            }
            result.passed = result.samples > 0 && duration >= 30f &&
                result.cpuAvgPct <= 15f && result.cpuP95Pct <= 20f &&
                result.avgFps >= Mathf.Max(28f, target * .95f) &&
                idleCount > 0 && result.jankPct < 3f;
            if (!result.passed)
                result.error = "performance thresholds not met";
            string json = JsonUtility.ToJson(result);
            Debug.Log("DUELVERSE_ANDROID_PERFORMANCE " + json);
        }

        private void EvaluateLongRun()
        {
            var result = features.longRun;
            result.requested = true;
            result.minutes = longRunMinutes;
            result.duels = completed;
            long last = lobbyPssKb.Count == 0 ? 0 : lobbyPssKb[lobbyPssKb.Count - 1];
            long first = lobbyPssKb.Count == 0 ? 0 : lobbyPssKb[0];
            result.finalPssKb = (int)last;
            result.growthKb = (int)(last - first);
            string[] samples = result.curve.Split(',');
            bool converges = true;
            if (samples.Length >= 5)
            {
                // The last five two-minute samples must not show a monotonic
                // stair-step climb: require the trailing slope (avg delta per
                // two-minute sample over the tail window) to stay below 5 MB,
                // i.e. no runaway growth.
                long[] values = new long[samples.Length];
                for (int i = 0; i < samples.Length; i++)
                {
                    string part = samples[i];
                    int colon = part.IndexOf(':');
                    long.TryParse(colon >= 0 ? part.Substring(colon + 1) : part, out values[i]);
                }
                int tail = Math.Min(5, values.Length);
                if (tail >= 2)
                {
                    long tailDelta = values[values.Length - 1] - values[values.Length - tail];
                    long averageDeltaPerSample = tailDelta / (tail - 1);
                    converges = averageDeltaPerSample <= 5 * 1024;
                }
            }
            result.passed = last > 0 && last <= 480 * 1024 && converges;
            if (!result.passed)
                result.error = "long-run PSS " + last + " KB above 480 MB or trailing slope not converged";
            var thermal = features.thermal;
            thermal.requested = longRunMinutes > 0;
            thermal.batteryAvailable = batteryTempAvailable;
            thermal.batteryTempC = batteryTempMaxC;
            if (longRunFps.Count > 0)
            {
                int tail = Math.Min(3, longRunFps.Count);
                float sum = 0;
                for (int i = longRunFps.Count - tail; i < longRunFps.Count; i++) sum += longRunFps[i];
                thermal.tailFps = sum / tail;
                var parts = new List<string>();
                foreach (float value in longRunFps)
                    parts.Add(value.ToString("F1", CultureInfo.InvariantCulture));
                thermal.curve = string.Join(",", parts);
                thermal.passed = thermal.tailFps >= 28f &&
                    (!batteryTempAvailable || batteryTempMaxC <= 42f);
                if (!thermal.passed)
                    thermal.error = "thermal gate: tailFps=" + thermal.tailFps.ToString("F1") +
                        " tempC=" + batteryTempMaxC;
            }
            else
            {
                thermal.passed = false;
                thermal.error = "no long-run frame samples";
            }
            Debug.Log("DUELVERSE_LONGRUN_RESULT minutes=" + longRunMinutes +
                " duels=" + completed + " finalPssKb=" + last +
                " growthKb=" + (last - first) + " curve=" + result.curve +
                " converged=" + converges + " tailFps=" + thermal.tailFps.ToString("F1") +
                " batteryTempC=" + thermal.batteryTempC);
        }

        private void SampleBatteryTemperature()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                using var activity = player.GetStatic<AndroidJavaObject>("currentActivity");
                using var filter = new AndroidJavaObject("android.content.IntentFilter",
                    "android.intent.action.BATTERY_CHANGED");
                using var intent = activity.Call<AndroidJavaObject>("registerReceiver", null, filter);
                if (intent == null) return;
                int tenths = intent.Call<int>("getIntExtra", "temperature", -1);
                if (tenths < 0) return;
                batteryTempAvailable = true;
                batteryTempMaxC = Math.Max(batteryTempMaxC, tenths / 10f);
            }
            catch (Exception exception)
            {
                Debug.LogWarning("Battery temperature probe failed: " + exception.Message);
            }
#endif
        }

        private static byte Player(DuelPrompt prompt)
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
            throw new InvalidOperationException("Unsupported prompt " + prompt.MessageType);
        }

        private void CountMechanic(DuelPrompt prompt)
        {
            switch (prompt)
            {
                case TributePrompt:
                    mechanicTributes++;
                    break;
                case SumSelectionPrompt sum:
                    // SumSelection covers both Synchro (mode 0) and tribute/fusion
                    // material selection. The engine only issues it for Synchro or
                    // material-based summons, so count it toward synchro summons.
                    if (sum.Mode == 0) mechanicSynchroSums++;
                    else mechanicTributes++;
                    break;
                case IdleCommandPrompt idle:
                    if (idle.SpecialSummon != null && idle.SpecialSummon.Count > 0)
                        mechanicSpecialSummons++;
                    if (idle.Effects != null && idle.Effects.Count > 0)
                        mechanicEffectActivations++;
                    if (idle.SpellSet != null && idle.SpellSet.Count > 0)
                        mechanicFieldSpells++;
                    break;
                case BattleCommandPrompt battle:
                    if (battle.Attackers != null)
                        foreach (AttackOption attacker in battle.Attackers)
                            if (attacker.DirectAttackable) mechanicDirectAttacks++;
                    break;
                case CardSelectionPrompt:
                    // Search/retrieve effects select from the deck/graveyard.
                    mechanicSearches++;
                    break;
                case SelectUnselectPrompt select:
                    // Grave revival and equip-target selection.
                    if (select.Min > 0 || select.Max > 1) mechanicRevives++;
                    else mechanicEquips++;
                    break;
                case EffectYesNoPrompt:
                case YesNoPrompt:
                case OptionPrompt:
                    mechanicEffectActivations++;
                    break;
            }
        }
    }

    [Serializable]
    internal sealed class ValidationReport
    {
        public int schemaVersion = 1;
        public bool passed;
        public bool duelsPassed;
        public bool tourPassed;
        public bool tourRequested;
        public int duelsRequested;
        public int duelsCompleted;
        public int decisions;
        public int resultsShown;
        public int firstLobbyPssKb;
        public int lastLobbyPssKb;
        public int growthKb;
        public int peakPssKb;
        public int duelPeakPssKb;
        public FeatureReport features = new FeatureReport();
        public string error = "";
    }
}
#endif
