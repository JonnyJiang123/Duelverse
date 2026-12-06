using System;
using System.Collections.Generic;
using UnityEngine;

namespace Duelverse.Presentation
{
    public enum BoardZone { Monster, SpellTrap, ExtraMonster, Field, Deck, ExtraDeck, Graveyard, Banished }

    [Serializable]
    public struct BoardSlot
    {
        public BoardZone zone;
        public int player;
        public int sequence;
        public Vector3 position;
        public float yaw;
    }

    [CreateAssetMenu(menuName = "Duelverse/Board Layout")]
    public sealed class BoardLayoutConfig : ScriptableObject
    {
        [SerializeField] private List<BoardSlot> slots = new List<BoardSlot>();
        public IReadOnlyList<BoardSlot> Slots => slots;

        // Extra monster zones are shared: team 1's sequence 5 is team 0's sequence 6.
        public BoardSlot GetSlot(BoardZone zone, int player, int sequence = 0)
        {
            if (player < 0 || player > 1) throw new ArgumentOutOfRangeException(nameof(player));
            if (zone == BoardZone.ExtraMonster && player == 1) sequence = 11 - sequence;
            foreach (var slot in slots)
                if (slot.zone == zone && slot.player == (zone == BoardZone.ExtraMonster ? 0 : player) && slot.sequence == sequence)
                {
                    var result = slot;
                    result.player = player;
                    if (zone == BoardZone.ExtraMonster && player == 1) { result.sequence = 11 - sequence; result.yaw = 180; }
                    return result;
                }
            throw new ArgumentException($"Unknown board slot: {zone}, player {player}, sequence {sequence}");
        }

#if UNITY_EDITOR
        public void SetSlots(List<BoardSlot> value) { slots = value; }
#endif
    }
}
