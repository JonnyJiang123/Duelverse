using System;
using System.IO;
using UnityEngine;

namespace Duelverse.App
{
    /// <summary>
    /// Persists the reconnect credential for an in-progress remote duel under
    /// Application.persistentDataPath so the signed bundle is never written to.
    /// </summary>
    public static class OnlineSessionStore
    {
        [Serializable]
        public sealed class OnlineSessionRecord
        {
            public string url = "";
            public string playerId = "";
            public string displayName = "";
            public string deckId = "";
            public string roomId = "";
            public string reconnectToken = "";
            public string lastRoomSequence = "0";
            public long savedAtUnix;
            public uint[] main = Array.Empty<uint>();
            public uint[] extra = Array.Empty<uint>();
        }

        public static string Path
        {
            get
            {
                // Two independent smoke-test .app processes share a macOS bundle
                // identifier and therefore persistentDataPath. The override lets
                // each process keep its own reconnect credential without weakening
                // the normal per-player file location.
                string overridePath = Environment.GetEnvironmentVariable("DUELVERSE_ONLINE_SESSION_PATH");
                return string.IsNullOrWhiteSpace(overridePath)
                    ? System.IO.Path.Combine(Application.persistentDataPath, "online_session.json")
                    : overridePath;
            }
        }

        public static void Save(OnlineSessionRecord record)
        {
            try
            {
                Directory.CreateDirectory(Application.persistentDataPath);
                File.WriteAllText(Path, JsonUtility.ToJson(record, true));
            }
            catch (Exception exception)
            {
                Debug.LogWarning("Unable to persist online session: " + exception.Message);
            }
        }

        public static OnlineSessionRecord Load()
        {
            try
            {
                if (!File.Exists(Path)) return null;
                var record = JsonUtility.FromJson<OnlineSessionRecord>(File.ReadAllText(Path));
                if (record == null || string.IsNullOrWhiteSpace(record.roomId) ||
                    string.IsNullOrWhiteSpace(record.reconnectToken))
                    return null;
                long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                if (record.savedAtUnix <= 0 || now - record.savedAtUnix > 600 || record.savedAtUnix > now + 60)
                    return null;
                return record;
            }
            catch { return null; }
        }

        public static bool HasSaved() => Load() != null;

        public static void Clear()
        {
            try { if (File.Exists(Path)) File.Delete(Path); } catch { }
        }
    }
}
