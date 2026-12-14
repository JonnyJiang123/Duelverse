using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using Duelverse.Core;
using Duelverse.EngineAdapter;
using Duelverse.EngineAdapter.Native;
using Duelverse.Protocol;
using UnityEngine;

namespace Duelverse.App
{
    /// <summary>
    /// Read-only content pack discovery and card-catalog merging, split out of
    /// DuelSessionManager. User data always resolves under persistentDataPath.
    /// </summary>
    public static class ContentCatalogService
    {
        public static string FindContentRoot()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            string unpacked = AndroidContentUnpacker.Root;
            if (Directory.Exists(Path.Combine(unpacked, "packs"))) return unpacked;
            throw new DirectoryNotFoundException("Android content bundle has not been unpacked yet.");
#else
            string packaged = Path.Combine(Application.streamingAssetsPath, "Duelverse");
            if (Directory.Exists(Path.Combine(packaged, "packs"))) return packaged;
#if UNITY_EDITOR
            string local = Path.GetFullPath(Path.Combine(Application.dataPath, "../../../content"));
            if (Directory.Exists(Path.Combine(local, "packs"))) return local;
#endif
            throw new DirectoryNotFoundException("Duelverse card pack is missing.");
#endif
        }

        public static DuelDeckDefinition ToDefinition(CardDeck deck)
            => new DuelDeckDefinition(deck.Name, deck.Name, "MR5", "",
                deck.Main.GroupBy(id => id).Select(group => new DeckCardEntry(DeckSection.Main, group.Key, group.Count()))
                    .Concat(deck.Extra.GroupBy(id => id).Select(group => new DeckCardEntry(DeckSection.Extra, group.Key, group.Count())))
                    .Concat(deck.Side.GroupBy(id => id).Select(group => new DeckCardEntry(DeckSection.Side, group.Key, group.Count()))));

        public static ICardRepository CreateCardRepository(IEnumerable<CardPack> packs, string contentRoot)
            => new CompositeCardRepository(packs
                .OrderBy(value => value.Manifest.Priority)
                .ThenBy(value => value.Manifest.PackId, StringComparer.Ordinal)
                .Select(value => new PackCardRepository(value, Path.Combine(contentRoot, "shared/ignis"))));

        public static IReadOnlyList<string> PresentationDirectories(IEnumerable<CardPack> packs)
            => packs.OrderBy(value => value.Manifest.Priority)
                .ThenBy(value => value.Manifest.PackId, StringComparer.Ordinal)
                .Select(value => Path.Combine(value.DirectoryPath, value.Manifest.PresentationsDir)).ToArray();

        public static List<SqliteCard> MergeCardCatalog(IEnumerable<CardPack> packs)
        {
            var merged = new Dictionary<uint, SqliteCard>();
            foreach (var candidate in packs.OrderBy(value => value.Manifest.Priority)
                .ThenBy(value => value.Manifest.PackId, StringComparer.Ordinal))
                using (var cards = new SqliteRepository(Path.Combine(candidate.DirectoryPath, candidate.Manifest.Database)))
                    foreach (var card in cards.ReadAllCards()) merged[checked((uint)card.Id)] = card;
            return merged.Values.OrderBy(card => card.Id).ToList();
        }

        public static string EnsureUserDatabase(string baseDatabasePath)
        {
            Directory.CreateDirectory(Application.persistentDataPath);
            string userDatabase = Path.Combine(Application.persistentDataPath, "duelverse_user.db");
            if (!File.Exists(userDatabase))
            {
                // Copy through a fresh writable stream: File.Copy preserves the source
                // POSIX mode (0444 inside a read-only .app), which would make the first
                // save fail with "attempt to write a readonly database".
                using (var source = File.OpenRead(baseDatabasePath))
                using (var target = new FileStream(userDatabase, FileMode.Create, FileAccess.Write, FileShare.None))
                    source.CopyTo(target);
                RestoreWritable(userDatabase);
            }
            else
            {
                RestoreWritable(userDatabase);
            }
            return userDatabase;
        }

        private static void RestoreWritable(string path)
        {
            File.SetAttributes(path, FileAttributes.Normal);
#if UNITY_STANDALONE_OSX || UNITY_STANDALONE_LINUX || UNITY_EDITOR_OSX
            try
            {
                // 0644: owner read/write, group/other read. .NET Standard 2.1 has no
                // File.SetUnixFileMode, so call the POSIX chmod directly.
                chmod(path, 0x1A4);
            }
            catch (DllNotFoundException) { }
            catch (EntryPointNotFoundException) { }
#endif
        }

#if UNITY_STANDALONE_OSX || UNITY_STANDALONE_LINUX || UNITY_EDITOR_OSX
        [DllImport("libc", EntryPoint = "chmod", SetLastError = true)]
        private static extern int chmod(string path, uint mode);
#endif
    }
}
