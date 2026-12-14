#if !UNITY_ANDROID || UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using Duelverse.Core;
using Duelverse.EngineAdapter;
using Duelverse.Protocol;
using Duelverse.UI;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Duelverse.App
{
    /// <summary>
    /// Drives one packaged Duelverse process through a real Gateway duel so
    /// release-package reconnect can be verified without Editor adapters.
    /// The runner is dormant unless -duelverseRemoteSmoke is supplied.
    /// </summary>
    public sealed class PlayerRemoteSmokeRunner : MonoBehaviour
    {
        private DuelSessionManager manager;
        private HeuristicDuelBot pilot;
        private RemoteWebSocketAdapter remote;
        private int decisions;
        private bool resumed;
        private bool failed;
        private string progressPath;

        private void Awake()
        {
            DontDestroyOnLoad(gameObject);
            Application.runInBackground = true;
            progressPath = Environment.GetEnvironmentVariable("DUELVERSE_REMOTE_PROGRESS");
            Progress("runner-awake pid=" + System.Diagnostics.Process.GetCurrentProcess().Id);
        }

        private IEnumerator Start() => Run();

        private IEnumerator Run()
        {
            yield return WaitUntil(() => DuelSessionManager.Instance != null &&
                DuelSessionManager.Instance.GetComponent<SessionFlowUi>() != null &&
                DuelSessionManager.Instance.GetComponent<SessionFlowUi>().View == "Lobby", 30);
            if (failed) yield break;
            manager = DuelSessionManager.Instance;
            try { pilot = CreatePilot(); }
            catch (Exception exception) { Fail(exception); yield break; }

            var saved = OnlineSessionStore.Load();
            if (saved != null)
            {
                resumed = true;
                Progress("resume-room=" + saved.roomId + " last-sequence=" + saved.lastRoomSequence);
                manager.ResumeOnlineSession();
            }
            else
            {
                string url = Value("--remote-url") ??
                    Environment.GetEnvironmentVariable("DUELVERSE_REMOTE_URL") ??
                    "ws://127.0.0.1:8080/ws";
                string playerId = Value("--remote-player") ??
                    Environment.GetEnvironmentVariable("DUELVERSE_REMOTE_PLAYER") ??
                    "remote-smoke-" + System.Diagnostics.Process.GetCurrentProcess().Id;
                string displayName = Value("--remote-name") ?? playerId;
                string deckId = Value("--remote-deck") ?? manager.SelectedDeckId;
                if (string.IsNullOrWhiteSpace(deckId))
                {
                    Fail(new InvalidOperationException("No deck is available for the remote smoke duel."));
                    yield break;
                }
                Progress("join url=" + url + " player=" + playerId + " deck=" + deckId);
                manager.StartRemoteDuel(url, playerId, displayName, deckId);
            }

            yield return WaitUntil(() =>
            {
                remote = manager.Adapter as RemoteWebSocketAdapter;
                return SceneManager.GetActiveScene().name == "DuelArena" &&
                    remote != null && remote.HasSnapshot && remote.ViewerSeat >= 0;
            }, 45);
            if (failed) yield break;
            int seat = remote.ViewerSeat;
            Progress("seat=" + seat + " resumed=" + (resumed ? 1 : 0));
            double deadline = Time.realtimeSinceStartupAsDouble + 360;
            while (!manager.HasResult)
            {
                if (manager.Error != null) { Fail(new InvalidOperationException(manager.Error)); yield break; }
                if (Time.realtimeSinceStartupAsDouble > deadline)
                {
                    Fail(new TimeoutException("Remote packaged duel exceeded 360 seconds."));
                    yield break;
                }
                var prompt = remote.CurrentPrompt;
                if (prompt == null)
                {
                    manager.ConsumePendingPrompt();
                    yield return null;
                    continue;
                }
                if (prompt != null && Player(prompt) == seat)
                {
                    try
                    {
                        var response = pilot.Decide(prompt, remote.QueryAuthoritativeSnapshot(seat));
                        if (remote.TrySubmitResponse(response))
                        {
                            remote.StepUntilAwaitingOrEnd();
                            decisions++;
                            if (decisions % 10 == 0)
                                Progress("decisions=" + decisions + " turn=" +
                                    remote.QueryAuthoritativeSnapshot(seat).TurnNumber);
                        }
                    }
                    catch (Exception exception) { Fail(exception); yield break; }
                }
                yield return null;
            }

            int winner = manager.Winner;
            Progress("PASS seat=" + seat + " winner=" + winner + " decisions=" + decisions +
                " resumed=" + (resumed ? 1 : 0));
            WriteResult(seat, winner);
            Application.Quit(0);
        }

        private HeuristicDuelBot CreatePilot()
        {
            string root = Path.Combine(Application.streamingAssetsPath, "Duelverse");
            var pack = new CardPackLoader().Scan(Path.Combine(root, "packs")).Single();
            return new HeuristicDuelBot(new PackCardRepository(pack, Path.Combine(root, "shared/ignis")));
        }

        private void WriteResult(int seat, int winner)
        {
            string path = Environment.GetEnvironmentVariable("DUELVERSE_REMOTE_RESULT");
            if (string.IsNullOrWhiteSpace(path)) return;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllText(path,
                    "{\"passed\":true,\"seat\":" + seat + ",\"winner\":" + winner +
                    ",\"decisions\":" + decisions + ",\"resumed\":" +
                    (resumed ? "true" : "false") + "}");
            }
            catch (Exception exception) { Progress("result-write-failed " + exception.Message); }
        }

        private static string Value(string name)
        {
            var args = Environment.GetCommandLineArgs();
            for (int index = 0; index < args.Length - 1; index++)
                if (string.Equals(args[index], name, StringComparison.Ordinal))
                    return args[index + 1];
            return null;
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

        private IEnumerator WaitUntil(Func<bool> condition, float seconds)
        {
            double deadline = Time.realtimeSinceStartupAsDouble + seconds;
            while (!condition())
            {
                if (Time.realtimeSinceStartupAsDouble > deadline)
                {
                    Fail(new TimeoutException("Remote smoke state did not arrive in time."));
                    yield break;
                }
                yield return null;
            }
        }

        private void Fail(Exception exception)
        {
            failed = true;
            Debug.LogException(exception);
            Progress("FAIL " + exception.GetType().Name + ": " + exception.Message);
            Application.Quit(1);
        }

        private void Progress(string message)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(progressPath)) return;
                Directory.CreateDirectory(Path.GetDirectoryName(progressPath));
                File.AppendAllText(progressPath,
                    DateTime.UtcNow.ToString("O") + " " + message + Environment.NewLine);
            }
            catch { /* Diagnostic logging must not change the tested flow. */ }
        }
    }
}
#endif
