using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Duelverse.Core;
using Duelverse.EngineAdapter;
using Duelverse.EngineAdapter.Native;
using Duelverse.Presentation;
using Duelverse.Protocol;
using Duelverse.UI;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Duelverse.App
{
    public sealed partial class DuelSessionManager
    {
        private IDuelBot CreateBot(ICardRepository repository)
        {
            if(aiDifficulty!=WindBotAi)return new HeuristicDuelBot(repository);
            string cardsDatabase=Path.Combine(pack.DirectoryPath,"cards.cdb");
#if UNITY_ANDROID && !UNITY_EDITOR
            return new InProcessWindBotAdapter(cardsDatabase);
#else
            string worker=FindWindBotWorker();
            string dotnet=worker.EndsWith(".dll",StringComparison.OrdinalIgnoreCase)?FindDotnet():null;
            return new WindBotAdapter(dotnet,worker,cardsDatabase,Path.GetDirectoryName(worker),Debug.LogWarning);
#endif
        }
#if !UNITY_ANDROID || UNITY_EDITOR
        private static string FindWindBotWorker()
        {
            string streaming=Path.Combine(Application.streamingAssetsPath,"Duelverse","tools","windbot");
            string repository=Path.GetFullPath(Path.Combine(Application.dataPath,"../../.."));
            bool windows=Application.platform==RuntimePlatform.WindowsPlayer||Application.platform==RuntimePlatform.WindowsEditor;
            string executable="Duelverse.WindBotWorker"+(windows?".exe":"");
            string runtime=windows?"win-x64":"osx-arm64";
            string[] candidates={
                Path.Combine(streaming,executable),
                Path.Combine(streaming,"Duelverse.WindBotWorker.dll"),
                Path.Combine(repository,"tools","windbot","publish",runtime,executable),
                Path.Combine(repository,"tools","windbot","publish",runtime,"Duelverse.WindBotWorker.dll"),
                Path.Combine(repository,"tools","windbot","publish",executable),
                Path.Combine(repository,"tools","windbot","publish","Duelverse.WindBotWorker.dll"),
                Path.Combine(repository,"engine",".build","Duelverse.WindBotWorker","bin","Release","net8.0","Duelverse.WindBotWorker.dll"),
                Path.Combine(repository,"engine",".build","Duelverse.WindBotWorker","bin","Debug","net8.0","Duelverse.WindBotWorker.dll")
            };
            string worker=candidates.FirstOrDefault(File.Exists);
            if(worker==null)throw new FileNotFoundException("WindBot worker is missing. Run the matching tools/build_windbot_<platform>.sh script once.");
            return worker;
        }
        private static string FindDotnet()
        {
            string environment=Environment.GetEnvironmentVariable("DOTNET_HOST_PATH");
            if(!string.IsNullOrWhiteSpace(environment) && File.Exists(environment))return environment;
            string home=Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            string[] candidates={"/opt/homebrew/bin/dotnet","/usr/local/bin/dotnet",Path.Combine(home,".dotnet","dotnet")};
            string executable=candidates.FirstOrDefault(File.Exists);
            if(executable==null)throw new FileNotFoundException(".NET 8 runtime is required for advanced AI. Run the matching tools/build_windbot_<platform>.sh script once.");
            return executable;
        }
#endif
        private void CancelRemoteMatch()
        {
            if (remoteMatchRoutine != null) { StopCoroutine(remoteMatchRoutine); remoteMatchRoutine = null; }
            ClearOnlineSession();
            ReturnToLobby();
        }

        private void RepeatRemoteDuel()
        {
            if (!remoteSessionActive || pendingRemoteConnection == null) { QuickDuel(); return; }
            var previous = pendingRemoteConnection;
            StartRemoteDuel(previous.Url,previous.PlayerId,previous.DisplayName,previous.DeckId,
                previous.DeckMain,previous.DeckExtra);
        }

        private string lastSavedOnlineRoom = "";
        private ulong lastSavedOnlineSequence;

        private void SaveOnlineSession(RemoteWebSocketAdapter remote)
        {
            var connection = remote.Connection;
            if (string.IsNullOrWhiteSpace(connection.RoomId) || string.IsNullOrWhiteSpace(connection.ReconnectToken)) return;
            if (connection.RoomId == lastSavedOnlineRoom && connection.LastRoomSequence == lastSavedOnlineSequence) return;
            OnlineSessionStore.Save(new OnlineSessionStore.OnlineSessionRecord
            {
                url = connection.Url, playerId = connection.PlayerId, displayName = connection.DisplayName,
                deckId = connection.DeckId, roomId = connection.RoomId,
                reconnectToken = connection.ReconnectToken,
                lastRoomSequence = connection.LastRoomSequence.ToString(),
                savedAtUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
                main = connection.DeckMain, extra = connection.DeckExtra
            });
            lastSavedOnlineRoom = connection.RoomId; lastSavedOnlineSequence = connection.LastRoomSequence;
        }

        private static OnlineSessionStore.OnlineSessionRecord LoadOnlineSession() => OnlineSessionStore.Load();

        private static bool HasSavedOnlineSession() => OnlineSessionStore.HasSaved();

        private static void ClearOnlineSession() => OnlineSessionStore.Clear();

        /// <summary>Public entry used by the packaged remote smoke runner and
        /// by the lobby's "恢复上局联机对战" action.</summary>
        public void ResumeOnlineSession() => ResumeRemoteDuel();

        private void ResumeRemoteDuel()
        {
            var record = LoadOnlineSession();
            if (record == null) return;
            StopDuel();
            ulong.TryParse(record.lastRoomSequence, out ulong sequence);
            pendingRemoteConnection = new RemoteDuelConnection(record.url,record.playerId,record.displayName,
                record.deckId,record.main,record.extra)
            {
                RoomId = record.roomId,
                ReconnectToken = record.reconnectToken,
                LastRoomSequence = sequence
            };
            remoteSessionActive = true;
            Error = null; result = null; resultShown = false; prompt = null; launchPending = true;
            flow.ShowMatching("正在恢复上局联机对战…",CancelRemoteMatch);
            SceneManager.LoadScene("DuelArena");
        }
    }
}
