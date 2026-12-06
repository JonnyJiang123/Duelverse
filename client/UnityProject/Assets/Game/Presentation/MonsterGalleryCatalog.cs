using System;
using System.Collections.Generic;
using UnityEngine;

namespace Duelverse.Presentation
{
    /// <summary>Build-safe references for the six authored monster previews.</summary>
    public sealed class MonsterGalleryCatalog : ScriptableObject
    {
        [Serializable]
        public sealed class Entry
        {
            public uint cardCode;
            public GameObject prefab;
        }

        [SerializeField] private Entry[] entries = Array.Empty<Entry>();

        public IReadOnlyList<Entry> Entries => entries;
    }
}
