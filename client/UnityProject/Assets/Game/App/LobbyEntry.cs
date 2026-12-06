using UnityEngine;

namespace Duelverse.App
{
    public sealed class LobbyEntry : MonoBehaviour
    {
        private void Awake() { DuelSessionManager.GetOrCreate(); }
    }
}
