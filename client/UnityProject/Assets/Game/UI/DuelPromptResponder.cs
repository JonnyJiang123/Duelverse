using Duelverse.EngineAdapter;
using Duelverse.Protocol;

namespace Duelverse.UI
{
    /// <summary>
    /// Stale-safe prompt submission shared by every UI responder.
    /// </summary>
    public static class DuelPromptResponder
    {
        /// <summary>
        /// Answers <paramref name="prompt"/> only while the adapter still awaits
        /// that exact prompt instance. A prompt can already be consumed by
        /// another responder (automation pilot, reconnect snapshot, another
        /// panel, countdown auto-cancel) by the time the player answers.
        /// Submitting then would either throw or answer a different prompt, so a
        /// stale answer is dropped instead of corrupting the authoritative duel.
        /// </summary>
        public static bool TrySubmit(IDuelEngineAdapter adapter, DuelPrompt prompt, DuelResponseDto response)
        {
            if (adapter == null || prompt == null || response == null) return false;
            if (adapter is RemoteWebSocketAdapter remote)
            {
                if (!object.ReferenceEquals(remote.CurrentPrompt, prompt)) return false;
                if (!remote.TrySubmitResponse(response)) return false;
                remote.StepUntilAwaitingOrEnd();
                return true;
            }
            adapter.SubmitResponse(response);
            adapter.StepUntilAwaitingOrEnd();
            return true;
        }
    }
}
