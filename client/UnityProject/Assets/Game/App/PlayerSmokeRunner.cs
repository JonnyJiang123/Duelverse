#if DEVELOPMENT_BUILD
using System;
using System.IO;
using System.Linq;
using Duelverse.Core;
using Duelverse.EngineAdapter;
using Duelverse.Protocol;
using UnityEngine;

namespace Duelverse.App
{
    /// <summary>Development-player end-to-end smoke test for packaged data and native plugin.</summary>
    public sealed class PlayerSmokeRunner : MonoBehaviour
    {
        private DuelSessionManager session;
        private HeuristicDuelBot player;
        private float deadline;
        private int decisions;
        private void Start()
        {
            try
            {
                string root = Path.Combine(Application.streamingAssetsPath, "Duelverse");
                var pack = new CardPackLoader().Scan(Path.Combine(root, "packs")).Single();
                player = new HeuristicDuelBot(new PackCardRepository(pack, Path.Combine(root, "shared/ignis")));
                session = DuelSessionManager.Instance; deadline = Time.realtimeSinceStartup + 30; session.QuickDuel();
            }
            catch (Exception e) { Fail(e); }
        }
        private void Update()
        {
            if (session == null) return;
            try
            {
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
