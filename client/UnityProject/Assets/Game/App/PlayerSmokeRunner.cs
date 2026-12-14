#if !UNITY_ANDROID || UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using Duelverse.Core;
using Duelverse.EngineAdapter;
using Duelverse.Presentation;
using Duelverse.Protocol;
using UnityEngine;
using System.Collections;

namespace Duelverse.App
{
    /// <summary>Development-player end-to-end smoke test for packaged data and native plugin.</summary>
    public sealed class PlayerSmokeRunner : MonoBehaviour
    {
        private DuelSessionManager session;
        private HeuristicDuelBot player;
        private float deadline;
        private int decisions;
        private bool addressablesStarted, addressablesDone;
        private float addressablesDeadline;
        private IEnumerator Start()
        {
            // Keep the lobby up long enough for the Wine gate to capture a
            // readable screenshot, then run a full local OCGCore duel.
            Debug.Log("DUELVERSE_PLAYER_SMOKE_LOBBY");
            yield return new WaitForSecondsRealtime(6f);
            try
            {
                string root = Path.Combine(Application.streamingAssetsPath, "Duelverse");
                var pack = new CardPackLoader().Scan(Path.Combine(root, "packs")).Single();
                string userDatabase = ContentCatalogService.EnsureUserDatabase(
                    Path.Combine(pack.DirectoryPath, "duelverse.db"));
                using (var writable = new DeckRepository(userDatabase)) writable.VerifyWritable();
                Debug.Log("DUELVERSE_SQLITE_WRITE_OK path=" + userDatabase);
                player = new HeuristicDuelBot(new PackCardRepository(pack, Path.Combine(root, "shared/ignis")));
                session = DuelSessionManager.Instance; deadline = Time.realtimeSinceStartup + 30; session.QuickDuel();
                Debug.Log("DUELVERSE_PLAYER_SMOKE_ARENA");
            }
            catch (Exception e) { Fail(e); }
        }
        private void Update()
        {
            if (session == null) return;
            try
            {
                    if (!addressablesStarted && session.Adapter != null)
                    {
                        addressablesStarted = true;
                        addressablesDeadline = Time.realtimeSinceStartup + 20;
                        var factory = FindFirstObjectByType<MonsterVisualFactory>();
                        if (factory == null) throw new InvalidOperationException("Monster factory missing.");
                        factory.CreateMonsterAsync(90000001, factory.transform, loaded =>
                        {
                            if (loaded == null) { Fail(new InvalidOperationException("Addressables monster probe failed.")); return; }
                            if (MonsterVisualFactory.PeakActiveAddressableHandles <= 0)
                            { Fail(new InvalidOperationException("Addressables handle peak stayed zero.")); return; }
                            factory.ReleaseMonster(loaded);
                            if (MonsterVisualFactory.ActiveAddressableMonsterHandles != 0)
                            { Fail(new InvalidOperationException("Addressables handles leaked after release.")); return; }
                            addressablesDone = true;
                        });
                    }
                    if (addressablesStarted && !addressablesDone && Time.realtimeSinceStartup > addressablesDeadline)
                        throw new TimeoutException("Addressables monster probe timed out.");
                if (Time.realtimeSinceStartup > deadline) throw new TimeoutException("Packaged duel timed out");
                if (session.Error != null) throw new InvalidOperationException(session.Error);
                if (session.HasResult && session.GetComponent<SessionFlowUi>().View == "Result")
                { Debug.Log("DUELVERSE_PLAYER_SMOKE_PASS decisions=" + decisions + " winner=" + session.Winner); Application.Quit(0); return; }
                var adapter = session.Adapter; var prompt = session.CurrentPrompt;
                if (adapter == null || prompt == null || session.HasResult || Player(prompt) != 0) return;
                adapter.SubmitResponse(player.Decide(prompt, adapter.QueryAuthoritativeSnapshot(0))); adapter.StepUntilAwaitingOrEnd(); decisions++;
            }
            catch (Exception e) { Fail(e); }
        }
        private static byte Player(DuelPrompt p)
        {
            if (p is IdleCommandPrompt a) return a.Player; if (p is BattleCommandPrompt b) return b.Player;
            if (p is ChainPrompt c) return c.Player; if (p is EffectYesNoPrompt d) return d.Player;
            if (p is YesNoPrompt e) return e.Player; if (p is OptionPrompt f) return f.Player;
            if (p is PositionPrompt g) return g.Player; if (p is PlacePrompt h) return h.Player;
            if (p is CardSelectionPrompt i) return i.Player; if (p is TributePrompt j) return j.Player;
            if (p is SelectUnselectPrompt k) return k.Player; if (p is SumSelectionPrompt l) return l.Player;
            throw new InvalidOperationException("Unexpected prompt " + p.MessageType);
        }
        private static void Fail(Exception e) { Debug.LogException(e); Application.Quit(1); }
    }
}
#endif
