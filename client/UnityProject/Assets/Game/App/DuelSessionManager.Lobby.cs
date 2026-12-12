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
        public void OpenDeckBuilder()
        {
            EnsureLobbyData(); flow.Hide();
            DuelDeckDefinition initial=builtInDeckIds.Contains(selectedDeckId ?? "")?null:SelectedDeck();
            var builder=new GameObject("Deck Builder UI").AddComponent<DeckBuilderUi>();
            builder.transform.SetParent(transform,false);
            Directory.CreateDirectory(UserDecksRoot);
            builder.Bind(cardCatalog,visualTiers,EnsureUserDatabase(),UserDecksRoot,initial,
                deck=>LoadDeckChoices(deck.DeckId),
                ()=>{LoadDeckChoices(selectedDeckId);ShowLobbyHome();});
        }

        private string EnsureUserDatabase()
            => ContentCatalogService.EnsureUserDatabase(Path.Combine(pack.DirectoryPath,"duelverse.db"));
        public void OpenMonsterGallery()
        {
            if(monsterGallery!=null)return;
            EnsureLobbyData();
            var catalog=Resources.Load<MonsterGalleryCatalog>("MonsterGalleryCatalog");
            if(catalog==null)throw new InvalidOperationException("Monster gallery catalog resource is missing.");
            flow.Hide();
            monsterGallery=new GameObject("Monster Gallery UI").AddComponent<MonsterGalleryUi>();
            monsterGallery.transform.SetParent(transform,false);
            monsterGallery.Bind(cardCatalog,catalog.Entries,
                PresentationResolver.LoadDirectories(PresentationDirectories()),
                CloseMonsterGallery);
        }
        private void CloseMonsterGallery()
        {
            if(monsterGallery!=null){Destroy(monsterGallery.gameObject);monsterGallery=null;}
            ShowLobbyHome();
        }
        public void OpenReplayTheatre()
        {
            if(replayTheatre!=null)return;
            EnsureLobbyData();flow.Hide();
            replayTheatre=new GameObject("Replay Theatre UI").AddComponent<ReplayTheatreUi>();
            replayTheatre.transform.SetParent(transform,false);
            replayTheatre.Bind(ReplayDirectory,()=>new LocalOcgCoreAdapter(
                CreateCardRepository(),
                message=>Debug.LogWarning(message),
                (kind,text)=>{if(kind==OcgLogType.Error||kind==OcgLogType.FromScript)Debug.LogError(text);}),
                CloseReplayTheatre,OpenReplayArena,
                code=>cardCatalog.FirstOrDefault(card=>checked((uint)card.Id)==code)?.Name);
        }
        private void CloseReplayTheatre()
        {
            if(replayTheatre!=null){Destroy(replayTheatre.gameObject);replayTheatre=null;}
            ShowLobbyHome();
        }
        private ICardRepository CreateCardRepository()
            =>ContentCatalogService.CreateCardRepository(packs,contentRoot);
        private IReadOnlyList<string> PresentationDirectories()
            =>ContentCatalogService.PresentationDirectories(packs);
        private void SaveCurrentReplay()
        {
            if(replayRecorder==null || result==null)return;
            Directory.CreateDirectory(ReplayDirectory);
            string replayId="duel-"+DateTime.UtcNow.ToString("yyyyMMdd-HHmmss")+"-"+Guid.NewGuid().ToString("N").Substring(0,6);
            var replay=replayRecorder.Build(replayId,DateTimeOffset.UtcNow,result.Player);
            string path=Path.Combine(ReplayDirectory,replayId+".dvr");
            DuelReplayCodec.Save(path,replay);
            LastReplayPath=path;
            Debug.Log("DUEL_REPLAY_SAVED "+path+" responses="+replay.Steps.Count);
        }
        private void Fail(Exception e)
        {
            Error = e.Message; Debug.LogException(e); StopDuel(); flow.ShowError("对局无法继续：" + e.Message, ReturnToLobby);
        }
        private void StopDuel()
        {
            if (remoteMatchRoutine != null) { StopCoroutine(remoteMatchRoutine); remoteMatchRoutine = null; }
            remoteFailureSince = -1f;
            flow.HideBanner();
            var replayController=GetComponent<ReplaySessionController>();
            if(replayController!=null)Destroy(replayController);
            if (presentation != null) { presentation.Unbind(); Destroy(presentation); presentation = null; }
            UnbindScene();
            if (adapter != null) { adapter.OnPromptRequested -= OnPrompt; adapter.OnEventsProduced -= OnEvents; adapter.Dispose(); adapter = null; }
            replayRecorder = null;
            if(bot is IDisposable disposable)disposable.Dispose();
            bot = null; prompt = null;
        }
        private static void UnbindScene()
        {
            var board = FindFirstObjectByType<VisualBoardState>(); if (board != null) board.Unbind();
            var hand = FindFirstObjectByType<HandFanController>(); if (hand != null) hand.Unbind();
            var select = FindFirstObjectByType<DuelSelectionController>(); if (select != null) select.Unbind();
            var attack = FindFirstObjectByType<AttackArrowController>(); if (attack != null) attack.Unbind();
            var chain = FindFirstObjectByType<ChainResponseOverlay>(); if (chain != null) chain.Unbind();
            var hud = FindFirstObjectByType<DuelHud>();
            if (board != null && hud != null) board.AreaClicked -= hud.ShowArea;
            if (hud != null) hud.Unbind();
            var actions = FindFirstObjectByType<DuelActionPanel>(); if (actions != null) actions.Unbind();
        }
    }
}
