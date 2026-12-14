using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Duelverse.Core;
using Duelverse.Presentation;
using UnityEngine;

namespace Duelverse.App
{
    public sealed partial class DuelSessionManager
    {
        public bool SelectDeck(string deckId)
        {
            EnsureLobbyData();
            if(!deckChoices.Any(deck=>deck.DeckId==deckId)) return false;
            selectedDeckId=deckId; PlayerPrefs.SetString("Duelverse.SelectedDeck",selectedDeckId); PlayerPrefs.Save();
            if(flow.View=="Lobby") ShowLobbyHome();
            return true;
        }
        public void RefreshDeckChoices(string preferred=null) => LoadDeckChoices(preferred);
        public void ReloadContentPacks()
        {
            lobbyDataLoaded=false;pack=null;packs.Clear();cardCatalog=null;deckChoices.Clear();builtInDeckIds.Clear();visualTiers.Clear();
            EnsureLobbyData();ShowLobbyHome();
        }
        private void ShowLobbyHome()
        {
            EnsureLobbyData();
            var selected=SelectedDeck() ?? throw new InvalidOperationException("No deck is available.");
            string deckLabel=DeckDisplayName(selected);
            flow.ShowLobby(QuickDuel,()=>CycleDeck(-1),()=>CycleDeck(1),OpenDeckBuilder,OpenMonsterGallery,
                OpenReplayTheatre,OpenRemoteDuel,CycleAiDifficulty,deckLabel,AiDisplayName,
                HasSavedOnlineSession()?new Action(ResumeRemoteDuel):null,AceCardCode(selected),OpenUserPackImport,
                ToggleSmoothFps,SmoothFpsLabel,()=>OpenSettings());
        }

        private static string DeckDisplayName(DuelDeckDefinition deck) => deck.DeckId switch
        {
            "astral_dragon" => "星辉剑龙卡组",
            "shadow_mage" => "暗影魔导卡组",
            _ => string.Equals(deck.Name,deck.DeckId,StringComparison.Ordinal)
                ? deck.Name : deck.Name+" ("+deck.DeckId+")"
        };

        private uint AceCardCode(DuelDeckDefinition deck)
        {
            var catalog=Resources.Load<MonsterGalleryCatalog>("MonsterGalleryCatalog");
            if(catalog==null || deck==null)return 90000001;
            var ids=new HashSet<uint>(catalog.Entries.Where(entry=>entry!=null).Select(entry=>entry.cardCode));
            var ace=deck.Expanded(DeckSection.Main).Where(ids.Contains)
                .Select(code=>cardCatalog.FirstOrDefault(card=>checked((uint)card.Id)==code))
                .Where(card=>card!=null)
                .OrderByDescending(card=>card.Level).ThenByDescending(card=>card.Attack)
                .FirstOrDefault();
            return ace==null?90000001:checked((uint)ace.Id);
        }
        private void OpenRemoteDuel()
        {
            string url=CommandLineValue("--remote-url")??
                Environment.GetEnvironmentVariable("DUELVERSE_REMOTE_URL")??
                GatewayUrl;
            string playerId=CommandLineValue("--remote-player")??
                Environment.GetEnvironmentVariable("DUELVERSE_REMOTE_PLAYER");
            if(string.IsNullOrWhiteSpace(playerId))
            {
                playerId=PlayerPrefs.GetString("Duelverse.RemotePlayerId","");
                if(string.IsNullOrWhiteSpace(playerId))
                {
                    playerId="player-"+Guid.NewGuid().ToString("N").Substring(0,12);
                    PlayerPrefs.SetString("Duelverse.RemotePlayerId",playerId);PlayerPrefs.Save();
                }
            }
            string displayName=CommandLineValue("--remote-name")??playerId;
            var selected=SelectedDeck();
            StartRemoteDuel(url,playerId,displayName,selectedDeckId,
                selected?.Expanded(DeckSection.Main).ToArray(),selected?.Expanded(DeckSection.Extra).ToArray());
        }
        private void EnsureLobbyData()
        {
            if(lobbyDataLoaded) return;
            aiDifficulty=PlayerPrefs.GetString("Duelverse.AiDifficulty",BeginnerAi);
            if(aiDifficulty!=BeginnerAi && aiDifficulty!=WindBotAi) aiDifficulty=BeginnerAi;
            contentRoot=ContentCatalogService.FindContentRoot();
            Directory.CreateDirectory(UserPacksRoot);
            var packRoots = new List<string>{Path.Combine(contentRoot,"packs"),UserPacksRoot};
#if UNITY_EDITOR
            var devUserPacks = Path.GetFullPath(Path.Combine(Application.dataPath,"../../../content/user_packs"));
            if (devUserPacks != UserPacksRoot) packRoots.Add(devUserPacks);
#endif
            packs.AddRange(new CardPackLoader().ScanRoots(packRoots.ToArray()));
            pack=packs.Single(candidate=>candidate.Manifest.PackId=="astral_genesis");
            cardCatalog=ContentCatalogService.MergeCardCatalog(packs);
            LoadDeckChoices(null);
            lobbyDataLoaded=true;
        }
        private void LoadDeckChoices(string preferred)
        {
            string previous=preferred;
            if(string.IsNullOrWhiteSpace(previous)) previous=selectedDeckId;
            if(string.IsNullOrWhiteSpace(previous)) previous=PlayerPrefs.GetString("Duelverse.SelectedDeck","");
            deckChoices.Clear(); builtInDeckIds.Clear(); visualTiers.Clear();
            var discoveredDecks=new Dictionary<string,DuelDeckDefinition>(StringComparer.Ordinal);
            foreach(var candidate in packs.OrderBy(value=>value.Manifest.Priority).ThenBy(value=>value.Manifest.PackId,StringComparer.Ordinal))
                foreach(var deck in candidate.Decks)discoveredDecks[deck.Name]=ContentCatalogService.ToDefinition(deck);
            foreach(var deck in discoveredDecks.Values.OrderBy(deck=>deck.Name,StringComparer.Ordinal))
            {
                deckChoices.Add(deck); builtInDeckIds.Add(deck.DeckId);
            }
            using(var builtIn=new DeckRepository(Path.Combine(pack.DirectoryPath,"duelverse.db"),true))
            {
                foreach(var tier in builtIn.LoadCardTiers()) visualTiers[tier.Key]=tier.Value;
            }
            string userDatabase = EnsureUserDatabase();
            using(var repository=new DeckRepository(userDatabase,true))
            {
                var catalog=cardCatalog.ToDictionary(card=>(uint)card.Id);
                foreach(var deck in repository.LoadDecks())
                    if(!deckChoices.Any(existing=>existing.DeckId==deck.DeckId) && DeckRules.Validate(deck,catalog).IsValid)
                        deckChoices.Add(deck);
            }
            selectedDeckId=deckChoices.Select(deck=>deck.DeckId).FirstOrDefault(id=>id==previous)
                ?? deckChoices.Select(deck=>deck.DeckId).FirstOrDefault(id=>id=="astral_dragon")
                ?? deckChoices.FirstOrDefault()?.DeckId;
            if(!string.IsNullOrWhiteSpace(selectedDeckId))
            {
                PlayerPrefs.SetString("Duelverse.SelectedDeck",selectedDeckId); PlayerPrefs.Save();
            }
        }
        private DuelDeckDefinition SelectedDeck()
            => deckChoices.FirstOrDefault(deck=>deck.DeckId==selectedDeckId) ?? deckChoices.FirstOrDefault();
        private void CycleDeck(int direction)
        {
            if(deckChoices.Count==0) return;
            int current=Mathf.Max(0,deckChoices.FindIndex(deck=>deck.DeckId==selectedDeckId));
            SelectDeck(deckChoices[(current+direction+deckChoices.Count)%deckChoices.Count].DeckId);
        }
        public bool SelectAiDifficulty(string difficulty)
        {
            if(difficulty!=BeginnerAi && difficulty!=WindBotAi) return false;
            aiDifficulty=difficulty;PlayerPrefs.SetString("Duelverse.AiDifficulty",aiDifficulty);PlayerPrefs.Save();
            if(flow.View=="Lobby")ShowLobbyHome();
            return true;
        }
        private void CycleAiDifficulty()
            => SelectAiDifficulty(aiDifficulty==BeginnerAi?WindBotAi:BeginnerAi);
    }
}
