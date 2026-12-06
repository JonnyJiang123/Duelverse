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
    /// <summary>Owns one local duel and lets the engine, not the UI, decide its result.</summary>
    public sealed partial class DuelSessionManager : MonoBehaviour
    {
        public static DuelSessionManager Instance { get; private set; }
        private IDuelEngineAdapter adapter;
        private DuelReplayRecorder replayRecorder;
        private IDuelBot bot;
        private DuelPrompt prompt;
        private WinEvent result;
        private bool launchPending, resultShown;
        private CardPack pack;
        private readonly List<CardPack> packs = new List<CardPack>();
        private string contentRoot;
        private SessionFlowUi flow;
        private DuelPresentationBridge presentation;
        private MonsterGalleryUi monsterGallery;
        private ReplayTheatreUi replayTheatre;
        private readonly List<DuelDeckDefinition> deckChoices = new List<DuelDeckDefinition>();
        private readonly HashSet<string> builtInDeckIds = new HashSet<string>(StringComparer.Ordinal);
        private readonly Dictionary<uint,int> visualTiers = new Dictionary<uint,int>();
        private List<SqliteCard> cardCatalog;
        private string selectedDeckId;
        private bool lobbyDataLoaded;
        private string aiDifficulty = "beginner";
        private RemoteDuelConnection pendingRemoteConnection;
        private bool remoteSessionActive;
        private string pendingReplayPath;
        private bool replaySessionActive;
        public ReplayPlaybackAdapter ReplayPlayback { get; private set; }
        private int humanSeat;
        private const string BeginnerAi = "beginner";
        private const string WindBotAi = "windbot";
        public IDuelEngineAdapter Adapter => adapter;
        /// <summary>Main-deck codes passed to the native engine for the current duel.</summary>
        public IReadOnlyList<uint> LastSubmittedPlayerDeck { get; private set; } = Array.Empty<uint>();
        public DuelPrompt CurrentPrompt => prompt;
        /// <summary>Consumes one pending prompt for the packaged remote smoke
        /// runner; normal UI flows still consume prompts through Update().</summary>
        public DuelPrompt ConsumePendingPrompt() { var value = prompt; prompt = null; return value; }
        public bool HasResult => result != null;
        public byte Winner => result == null ? (byte)255 : result.Player;
        public string Error { get; private set; }
        public string SelectedDeckId => selectedDeckId ?? "";
        public string LastReplayPath { get; private set; } = "";
        public static string ReplayDirectory => Path.Combine(Application.persistentDataPath,"Replays");
        // Writable user data never lives inside the signed application bundle.
        public static string UserDataRoot => Application.persistentDataPath;
        public static string UserDatabasePath => Path.Combine(UserDataRoot,"duelverse_user.db");
        public static string UserPacksRoot => Path.Combine(UserDataRoot,"user_packs");
        public static string UserDecksRoot => Path.Combine(UserDataRoot,"Decks");
        public IReadOnlyList<string> AvailableDeckIds => deckChoices.Select(deck=>deck.DeckId).ToArray();
        public IReadOnlyList<string> AvailableDeckNames => deckChoices.Select(deck=>deck.Name).ToArray();
        public int LoadedPackCount => packs.Count;
        public string AiDifficulty => aiDifficulty;
        public string AiDisplayName => aiDifficulty == WindBotAi ? "进阶 WindBot AI" : "入门 AI";
        public string ActiveOpponentName => bot?.BotName ?? "";
        public IReadOnlyList<uint> CatalogCardCodes => cardCatalog?.Select(card=>checked((uint)card.Id)).ToArray() ?? Array.Empty<uint>();

        public static DuelSessionManager GetOrCreate()
        {
            if (Instance != null) return Instance;
            return new GameObject("Duel Session").AddComponent<DuelSessionManager>();
        }
        private void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this; DontDestroyOnLoad(gameObject); SceneManager.sceneLoaded += SceneLoaded;
            flow = gameObject.AddComponent<SessionFlowUi>();
#if DEVELOPMENT_BUILD
            if (Environment.GetCommandLineArgs().Contains("-duelverseSmoke")) gameObject.AddComponent<PlayerSmokeRunner>();
#endif
            // Kept in release builds: the packaged remote smoke runner is the
            // only path that can verify two independent .app processes, kill -9
            // recovery and the persisted reconnect credential end to end.
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-duelverseRemoteSmoke") >= 0)
                gameObject.AddComponent<PlayerRemoteSmokeRunner>();
        }
        private void Start()
        {
            if (SceneManager.GetActiveScene().name == "Lobby") ShowLobbyHome();
        }
        private void OnDestroy()
        {
            if (Instance != this) return;
            SceneManager.sceneLoaded -= SceneLoaded; StopDuel(); Instance = null;
        }
        public void QuickDuel()
        {
            StopDuel(); pendingRemoteConnection = null; pendingReplayPath=null; replaySessionActive=false;
            Error = null; result = null; resultShown = false; prompt = null; launchPending = true;
            flow.Hide(); SceneManager.LoadScene("DuelArena");
        }
        public void StartReplay(string replayPath)
        {
            if(string.IsNullOrWhiteSpace(replayPath) || !File.Exists(replayPath))
                throw new FileNotFoundException("Replay file is missing.",replayPath);
            StopDuel(); pendingRemoteConnection=null; pendingReplayPath=replayPath; replaySessionActive=true;
            LastReplayPath=replayPath;
            Error=null;result=null;resultShown=false;prompt=null;launchPending=true;
            flow.Hide(); SceneManager.LoadScene("DuelArena");
        }
        public void OpenReplayArena(string replayPath)
        {
            if(replayTheatre!=null){Destroy(replayTheatre.gameObject);replayTheatre=null;}
            StartReplay(replayPath);
        }
        public void StartRemoteDuel(string url,string playerId,string displayName,string deckId,
            uint[] deckMain=null,uint[] deckExtra=null)
        {
            EnsureLobbyData();
            if(!deckChoices.Any(deck=>deck.DeckId==deckId))throw new InvalidOperationException("Select a valid deck before joining an online duel.");
            StopDuel(); pendingRemoteConnection=new RemoteDuelConnection(url,playerId,displayName,deckId,deckMain,deckExtra);
            remoteSessionActive=true;
            Error=null;result=null;resultShown=false;prompt=null;launchPending=true;
            flow.ShowMatching("正在匹配中…",CancelRemoteMatch);SceneManager.LoadScene("DuelArena");
        }
        public void ReturnToLobby()
        {
            launchPending = false; StopDuel(); result = null; prompt = null; Error = null;
            remoteSessionActive=false; replaySessionActive=false; pendingReplayPath=null; ReplayPlayback=null;
            flow.Hide(); SceneManager.LoadScene("Lobby");
        }
        private void SceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (scene.name == "Lobby") { ShowLobbyHome(); return; }
            if (scene.name != "DuelArena" || !launchPending) return;
            launchPending = false;
            try { Initialize(); }
            catch (Exception e) { Fail(e); }
        }
        private void Initialize()
        {
            EnsureLobbyData();
            if(pendingRemoteConnection!=null){StartCoroutine(InitializeRemoteAsync(pendingRemoteConnection));return;}
            if(!string.IsNullOrWhiteSpace(pendingReplayPath)){InitializeReplay(pendingReplayPath);return;}
            var repository = CreateCardRepository();
            bot = CreateBot(repository);
            replayRecorder = new DuelReplayRecorder(
                new LocalOcgCoreAdapter(repository, s => Debug.LogWarning(s), (kind, text) => { if (kind == OcgLogType.Error || kind == OcgLogType.FromScript) Debug.LogError(text); }));
            adapter = replayRecorder;
            adapter.OnPromptRequested += OnPrompt; adapter.OnEventsProduced += OnEvents;
            var playerDeck = SelectedDeck() ?? throw new InvalidOperationException("Select a valid deck before starting a duel.");
            var opponentDeck = deckChoices.FirstOrDefault(deck=>deck.DeckId=="shadow_mage" && deck.DeckId!=playerDeck.DeckId)
                ?? deckChoices.FirstOrDefault(deck=>deck.DeckId=="astral_dragon" && deck.DeckId!=playerDeck.DeckId)
                ?? deckChoices.FirstOrDefault(deck=>deck.DeckId!=playerDeck.DeckId)
                ?? throw new InvalidOperationException("The demo requires an opponent deck.");
            var seed = new System.Random(Guid.NewGuid().GetHashCode());
            var seeds = Enumerable.Range(0, 4).Select(_ => (ulong)(uint)seed.Next() + 1).ToArray();
            var submittedMain = Shuffle(playerDeck.Expanded(DeckSection.Main).ToArray(), seed);
            LastSubmittedPlayerDeck = submittedMain;
            adapter.InitializeDuel(new DuelStartConfig(seeds,
                submittedMain,
                Shuffle(opponentDeck.Expanded(DeckSection.Main).ToArray(), seed),
                playerDeck.Expanded(DeckSection.Extra).ToArray(),
                opponentDeck.Expanded(DeckSection.Extra).ToArray()));
            humanSeat=0;
            BindScene(humanSeat); adapter.StepUntilAwaitingOrEnd();
        }
        private void InitializeReplay(string replayPath)
        {
            var replay=DuelReplayCodec.Load(replayPath);
            ReplayPlayback=new ReplayPlaybackAdapter(replay,()=>new LocalOcgCoreAdapter(
                CreateCardRepository(),
                message=>Debug.LogWarning(message),
                (kind,text)=>{if(kind==OcgLogType.Error||kind==OcgLogType.FromScript)Debug.LogError(text);}));
            adapter=ReplayPlayback; adapter.OnPromptRequested+=OnPrompt;adapter.OnEventsProduced+=OnEvents;
            ReplayPlayback.Begin(); humanSeat=0;
            BindReplayScene(humanSeat);
            pendingReplayPath=null;
            flow.Hide();
            var controller=gameObject.AddComponent<ReplaySessionController>();
            controller.Bind(this,ReplayPlayback,Require<VisualBoardState>(),Require<DuelHud>(),cardCatalog,ReturnToLobby);
        }

        private void BindReplayScene(int seat)
        {
            var board=Require<VisualBoardState>();var hand=Require<HandFanController>();var hud=Require<DuelHud>();
            hud.SetCardCatalog(cardCatalog);board.SetCardCatalog(cardCatalog);hand.ConfigureDetails(hud,cardCatalog);
            if(board.GetComponent<ArenaVisuals>()==null)board.gameObject.AddComponent<ArenaVisuals>();
            board.AreaClicked -= hud.ShowArea; board.AreaClicked += hud.ShowArea;
            board.Bind(adapter,seat);
            presentation=gameObject.AddComponent<DuelPresentationBridge>();
            presentation.Bind(adapter,board,PresentationResolver.LoadDirectories(PresentationDirectories()),cardCatalog,seat);
            hand.Bind(adapter,seat);hud.Bind(adapter,seat);
        }
        private IEnumerator InitializeRemoteAsync(RemoteDuelConnection connection)
        {
            var remote=new RemoteWebSocketAdapter(connection,Debug.LogWarning);
            adapter=remote; adapter.OnPromptRequested+=OnPrompt;adapter.OnEventsProduced+=OnEvents;
            remote.InitializeDuel(new DuelStartConfig(new ulong[]{1,1,1,1},Array.Empty<uint>(),Array.Empty<uint>()),waitForFirstSnapshot:false);
            double deadline=Time.realtimeSinceStartupAsDouble+20;
            while(!remote.HasSnapshot && !remote.Failed)
            {
                remote.Pump();
                if(Time.realtimeSinceStartupAsDouble>deadline){Fail(new TimeoutException("联机匹配超时。"));yield break;}
                yield return null;
            }
            if(remote.Failed){Fail(new InvalidOperationException(remote.LastError ?? "联机对局失败。"));yield break;}
            humanSeat=remote.ViewerSeat;
            flow.Hide();
            BindScene(humanSeat);
        }
        private void BindScene(int seat)
        {
            var board = Require<VisualBoardState>(); var hand = Require<HandFanController>(); var selections = Require<DuelSelectionController>();
            var attack = Require<AttackArrowController>(); var chain = Require<ChainResponseOverlay>(); var hud = Require<DuelHud>();
            hud.SetCardCatalog(cardCatalog); board.SetCardCatalog(cardCatalog);
            hand.ConfigureDetails(hud, cardCatalog); Require<DuelActionPanel>().SetCardCatalog(cardCatalog);
            chain.SetCardCatalog(cardCatalog); selections.SetCardCatalog(cardCatalog);
            if (board.GetComponent<ArenaVisuals>() == null) board.gameObject.AddComponent<ArenaVisuals>();
            board.AreaClicked -= hud.ShowArea; board.AreaClicked += hud.ShowArea;
            board.Bind(adapter, seat);
            presentation = gameObject.AddComponent<DuelPresentationBridge>();
            presentation.Bind(adapter, board, PresentationResolver.LoadDirectories(PresentationDirectories()), cardCatalog, seat);
            Camera.main.gameObject.AddComponent<Duelverse.UI.PresentationControlOverlay>().Bind(presentation);
            hand.Bind(adapter, seat); selections.Bind(adapter, seat); attack.Bind(adapter, seat); chain.Bind(adapter, seat); hud.Bind(adapter, seat);
            Require<DuelActionPanel>().Bind(adapter, seat);
        }
        private void OnPrompt(DuelPrompt value) { prompt = value; }
        private void OnEvents(System.Collections.Generic.IReadOnlyList<DuelEvent> events)
        { foreach (var e in events) if (e is WinEvent win) result = win; }
        private void Update()
        {
            if (adapter is RemoteWebSocketAdapter remote)
            {
                remote.Pump();
                SaveOnlineSession(remote);
            }
            if (adapter == null || resultShown) return;
            if (replaySessionActive) return;
            if (result != null)
            {
                resultShown = true; SaveCurrentReplay(); UnbindScene(); ClearOnlineSession();
                var replay = remoteSessionActive ? new Action(RepeatRemoteDuel) : QuickDuel;
                flow.ShowResult(result.Player,humanSeat,replay, ReturnToLobby); return;
            }
            if (prompt == null) return;
            try
            {
                var next = prompt;
                if (next is RetryPrompt || next is UnsupportedPrompt) throw new InvalidOperationException("Engine requested unsupported or invalid response: " + next.MessageType);
                if (bot == null || Player(next) != 1) return;
                if(Environment.GetCommandLineArgs().Contains("-windBotCheck") && next is PlacePrompt placePrompt)
                    Debug.Log("DUELVERSE_WINBOT_PROMPT place player="+placePrompt.Player+" count="+placePrompt.Count+" unavailable="+placePrompt.UnavailableMask);
                prompt = null;
                var response=bot.Decide(next, adapter.QueryAuthoritativeSnapshot(1));
                if(Environment.GetCommandLineArgs().Contains("-windBotCheck") && bot is WindBotAdapter)
                    Debug.Log("DUELVERSE_WINBOT_RESPONSE prompt="+next.MessageType+" bytes="+string.Join(",",response.ToArray()));
                adapter.SubmitResponse(response); adapter.StepUntilAwaitingOrEnd();
            }
            catch (Exception e) { Fail(e); }
        }
        private static byte Player(DuelPrompt p)
        {
            if (p is IdleCommandPrompt a) return a.Player; if (p is BattleCommandPrompt b) return b.Player;
            if (p is ChainPrompt c) return c.Player; if (p is EffectYesNoPrompt d) return d.Player;
            if (p is YesNoPrompt e) return e.Player; if (p is OptionPrompt f) return f.Player;
            if (p is PositionPrompt g) return g.Player; if (p is PlacePrompt h) return h.Player;
            if (p is CardSelectionPrompt i) return i.Player; if (p is TributePrompt j) return j.Player;
            if (p is SelectUnselectPrompt k) return k.Player; if (p is SumSelectionPrompt l) return l.Player;
            throw new InvalidOperationException("Unsupported engine prompt " + p.MessageType);
        }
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
            string deckLabel=string.Equals(selected.Name,selected.DeckId,StringComparison.Ordinal)
                ? selected.Name : selected.Name+" ("+selected.DeckId+")";
            flow.ShowLobby(QuickDuel,()=>CycleDeck(-1),()=>CycleDeck(1),OpenDeckBuilder,OpenMonsterGallery,
                OpenReplayTheatre,OpenRemoteDuel,CycleAiDifficulty,deckLabel,AiDisplayName,
                HasSavedOnlineSession()?new Action(ResumeRemoteDuel):null);
        }
        private void OpenRemoteDuel()
        {
            string url=CommandLineValue("--remote-url")??
                Environment.GetEnvironmentVariable("DUELVERSE_REMOTE_URL")??
                PlayerPrefs.GetString("Duelverse.RemoteUrl","ws://127.0.0.1:8080/ws");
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
