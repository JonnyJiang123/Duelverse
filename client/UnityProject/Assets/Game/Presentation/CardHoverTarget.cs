using UnityEngine;

namespace Duelverse.Presentation
{
    /// <summary>Maps a rendered card's collider to a location in a filtered snapshot.</summary>
    public sealed class CardHoverTarget : MonoBehaviour
    {
        public byte Player;
        public uint Location, Sequence;
    }
}
