using System;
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
    public sealed class DuelSessionManager : MonoBehaviour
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
        private int humanSeat;
        private const string BeginnerAi = "beginner";
        private const string WindBotAi = "windbot";
        public IDuelEngineAdapter Adapter => adapter;
        public DuelPrompt CurrentPrompt => prompt;
        public bool HasResult => result != null;
        public byte Winner => result == null ? (byte)255 : result.Player;
        public string Error { get; private set; }
        public string SelectedDeckId => selectedDeckId ?? "";
        public string LastReplayPath { get; private set; } = "";
        public static string ReplayDirectory => Path.Combine(Application.persistentDataPath,"Replays");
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
            StopDuel(); pendingRemoteConnection = null; Error = null; result = null; resultShown = false; prompt = null; launchPending = true;
            flow.Hide(); SceneManager.LoadScene("DuelArena");
        }
        public void StartRemoteDuel(string url,string playerId,string displayName,string deckId)
        {
            EnsureLobbyData();
            if(!deckChoices.Any(deck=>deck.DeckId==deckId))throw new InvalidOperationException("Select a valid deck before joining an online duel.");
            StopDuel(); pendingRemoteConnection=new RemoteDuelConnection(url,playerId,displayName,deckId);
            Error=null;result=null;resultShown=false;prompt=null;launchPending=true;
            flow.Hide();SceneManager.LoadScene("DuelArena");
        }
        public void ReturnToLobby()
        {
            launchPending = false; StopDuel(); result = null; prompt = null; Error = null;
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
            if(pendingRemoteConnection!=null){InitializeRemote(pendingRemoteConnection);return;}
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
            adapter.InitializeDuel(new DuelStartConfig(seeds,
                Shuffle(playerDeck.Expanded(DeckSection.Main).ToArray(), seed),
                Shuffle(opponentDeck.Expanded(DeckSection.Main).ToArray(), seed),
                playerDeck.Expanded(DeckSection.Extra).ToArray(),
                opponentDeck.Expanded(DeckSection.Extra).ToArray()));
            humanSeat=0;
            BindScene(humanSeat); adapter.StepUntilAwaitingOrEnd();
        }
        private void InitializeRemote(RemoteDuelConnection connection)
        {
            adapter=new RemoteWebSocketAdapter(connection,Debug.LogWarning);
            adapter.OnPromptRequested+=OnPrompt;adapter.OnEventsProduced+=OnEvents;
            adapter.InitializeDuel(new DuelStartConfig(new ulong[]{1,1,1,1},Array.Empty<uint>(),Array.Empty<uint>()));
            humanSeat=((RemoteWebSocketAdapter)adapter).ViewerSeat;
            BindScene(humanSeat);
        }
        private static uint[] Shuffle(uint[] cards, System.Random random)
        {
            for (int i = cards.Length - 1; i > 0; i--)
            {
                int j = random.Next(i + 1); uint value = cards[i]; cards[i] = cards[j]; cards[j] = value;
            }
            return cards;
        }
        private void BindScene(int seat)
        {
            var board = Require<VisualBoardState>(); var hand = Require<HandFanController>(); var selections = Require<DuelSelectionController>();
            var attack = Require<AttackArrowController>(); var chain = Require<ChainResponseOverlay>(); var hud = Require<DuelHud>();
            hud.SetCardCatalog(cardCatalog); hand.ConfigureDetails(hud, cardCatalog); Require<DuelActionPanel>().SetCardCatalog(cardCatalog);
            board.Bind(adapter, seat);
            presentation = gameObject.AddComponent<DuelPresentationBridge>();
            presentation.Bind(adapter, board, PresentationResolver.LoadDirectories(PresentationDirectories()), cardCatalog, seat);
            Camera.main.gameObject.AddComponent<Duelverse.UI.PresentationControlOverlay>().Bind(presentation);
            hand.Bind(adapter, seat); selections.Bind(adapter, seat); attack.Bind(adapter, seat); chain.Bind(adapter, seat); hud.Bind(adapter, seat);
            Require<DuelActionPanel>().Bind(adapter, seat);
        }
        private static T Require<T>() where T : UnityEngine.Object
        {
            var value = UnityEngine.Object.FindFirstObjectByType<T>();
            if (value == null) throw new InvalidOperationException("Arena component missing: " + typeof(T).Name);
            return value;
        }
        private void OnPrompt(DuelPrompt value) { prompt = value; }
        private void OnEvents(System.Collections.Generic.IReadOnlyList<DuelEvent> events)
        { foreach (var e in events) if (e is WinEvent win) result = win; }
        private void Update()
        {
            if (adapter == null || resultShown) return;
            if (result != null)
            {
                resultShown = true; SaveCurrentReplay(); UnbindScene(); flow.ShowResult(result.Player, QuickDuel, ReturnToLobby); return;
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
            flow.ShowLobby(QuickDuel,()=>CycleDeck(-1),()=>CycleDeck(1),OpenDeckBuilder,OpenMonsterGallery,
                OpenReplayTheatre,OpenRemoteDuel,CycleAiDifficulty,selected.Name+" · "+selected.DeckId,AiDisplayName);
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
            StartRemoteDuel(url,playerId,displayName,selectedDeckId);
        }
        private static string CommandLineValue(string name)
        {
            var args=Environment.GetCommandLineArgs();
            for(int index=0;index<args.Length-1;index++)
                if(args[index]==name)return args[index+1];
            return null;
        }
        private void EnsureLobbyData()
        {
            if(lobbyDataLoaded) return;
            aiDifficulty=PlayerPrefs.GetString("Duelverse.AiDifficulty",BeginnerAi);
            if(aiDifficulty!=BeginnerAi && aiDifficulty!=WindBotAi) aiDifficulty=BeginnerAi;
            contentRoot=FindContentRoot();
            packs.AddRange(new CardPackLoader().ScanRoots(Path.Combine(contentRoot,"packs"),Path.Combine(contentRoot,"user_packs")));
            pack=packs.Single(candidate=>candidate.Manifest.PackId=="astral_genesis");
            var mergedCards=new Dictionary<uint,SqliteCard>();
            foreach(var candidate in packs.OrderBy(value=>value.Manifest.Priority).ThenBy(value=>value.Manifest.PackId,StringComparer.Ordinal))
                using(var cards=new SqliteRepository(Path.Combine(candidate.DirectoryPath,candidate.Manifest.Database)))
                    foreach(var card in cards.ReadAllCards())mergedCards[checked((uint)card.Id)]=card;
            cardCatalog=mergedCards.Values.OrderBy(card=>card.Id).ToList();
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
                foreach(var deck in candidate.Decks)discoveredDecks[deck.Name]=ToDefinition(deck);
            foreach(var deck in discoveredDecks.Values.OrderBy(deck=>deck.Name,StringComparer.Ordinal))
            {
                deckChoices.Add(deck); builtInDeckIds.Add(deck.DeckId);
            }
            string database=Path.Combine(pack.DirectoryPath,"duelverse.db");
            using(var repository=new DeckRepository(database,true))
            {
                foreach(var tier in repository.LoadCardTiers()) visualTiers[tier.Key]=tier.Value;
                var catalog=cardCatalog.ToDictionary(card=>(uint)card.Id);
                foreach(var deck in repository.LoadDecks())
                    if(DeckRules.Validate(deck,catalog).IsValid) deckChoices.Add(deck);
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
        private IDuelBot CreateBot(ICardRepository repository)
        {
            if(aiDifficulty!=WindBotAi)return new HeuristicDuelBot(repository);
            string worker=FindWindBotWorker();
            string cardsDatabase=Path.Combine(pack.DirectoryPath,"cards.cdb");
            string dotnet=worker.EndsWith(".dll",StringComparison.OrdinalIgnoreCase)?FindDotnet():null;
            return new WindBotAdapter(dotnet,worker,cardsDatabase,Path.GetDirectoryName(worker),Debug.LogWarning);
        }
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
        public void OpenDeckBuilder()
        {
            EnsureLobbyData(); flow.Hide();
            DuelDeckDefinition initial=builtInDeckIds.Contains(selectedDeckId ?? "")?null:SelectedDeck();
            var builder=new GameObject("Deck Builder UI").AddComponent<DeckBuilderUi>();
            builder.transform.SetParent(transform,false);
            builder.Bind(cardCatalog,visualTiers,Path.Combine(pack.DirectoryPath,"duelverse.db"),
                Path.Combine(pack.DirectoryPath,pack.Manifest.DecksDir),initial,
                deck=>LoadDeckChoices(deck.DeckId),
                ()=>{LoadDeckChoices(selectedDeckId);ShowLobbyHome();});
        }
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
                CloseReplayTheatre);
        }
        private void CloseReplayTheatre()
        {
            if(replayTheatre!=null){Destroy(replayTheatre.gameObject);replayTheatre=null;}
            ShowLobbyHome();
        }
        private static DuelDeckDefinition ToDefinition(CardDeck deck)
            =>new DuelDeckDefinition(deck.Name,deck.Name,"MR5","",
                deck.Main.GroupBy(id=>id).Select(group=>new DeckCardEntry(DeckSection.Main,group.Key,group.Count()))
                    .Concat(deck.Extra.GroupBy(id=>id).Select(group=>new DeckCardEntry(DeckSection.Extra,group.Key,group.Count())))
                    .Concat(deck.Side.GroupBy(id=>id).Select(group=>new DeckCardEntry(DeckSection.Side,group.Key,group.Count()))));
        private ICardRepository CreateCardRepository()
            =>new CompositeCardRepository(packs.OrderBy(value=>value.Manifest.Priority).ThenBy(value=>value.Manifest.PackId,StringComparer.Ordinal)
                .Select(value=>new PackCardRepository(value,Path.Combine(contentRoot,"shared/ignis"))));
        private IReadOnlyList<string> PresentationDirectories()
            =>packs.OrderBy(value=>value.Manifest.Priority).ThenBy(value=>value.Manifest.PackId,StringComparer.Ordinal)
                .Select(value=>Path.Combine(value.DirectoryPath,value.Manifest.PresentationsDir)).ToArray();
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
            var hud = FindFirstObjectByType<DuelHud>(); if (hud != null) hud.Unbind();
            var actions = FindFirstObjectByType<DuelActionPanel>(); if (actions != null) actions.Unbind();
        }
        private static string FindContentRoot()
        {
            string packaged = Path.Combine(Application.streamingAssetsPath, "Duelverse");
            if (Directory.Exists(Path.Combine(packaged, "packs"))) return packaged;
#if UNITY_EDITOR
            string local = Path.GetFullPath(Path.Combine(Application.dataPath, "../../../content"));
            if (Directory.Exists(Path.Combine(local, "packs"))) return local;
#endif
            throw new DirectoryNotFoundException("Duelverse card pack is missing.");
        }
    }
}
