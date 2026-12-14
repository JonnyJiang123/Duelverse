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
        private Coroutine remoteMatchRoutine;
        private float remoteFailureSince = -1f;
        private int humanSeat;
        private bool contentReady;
        private const string BeginnerAi = "beginner";
        private const string WindBotAi = "windbot";
        public const string DefaultGatewayUrl = "ws://127.0.0.1:8080/ws";
        private const string GatewayUrlPreference = "Duelverse.RemoteUrl";
        private const float RemoteReconnectGraceSeconds = 120f;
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
        public string GatewayUrl => PlayerPrefs.GetString(GatewayUrlPreference, DefaultGatewayUrl);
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
            MobilePowerGovernance.Ensure();
            MobilePowerGovernance.PauseChanged += OnPowerPauseChanged;
            flow = gameObject.AddComponent<SessionFlowUi>();
#if !UNITY_ANDROID || UNITY_EDITOR
            // Shipped as well as development builds: tools/verify_windows_wine.sh
            // must be able to run a complete OCGCore duel against the release player.
            if (Environment.GetCommandLineArgs().Contains("-duelverseSmoke")) gameObject.AddComponent<PlayerSmokeRunner>();
            // Kept in release builds: the packaged remote smoke runner is the
            // only path that can verify two independent .app processes, kill -9
            // recovery and the persisted reconnect credential end to end.
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-duelverseRemoteSmoke") >= 0)
                gameObject.AddComponent<PlayerRemoteSmokeRunner>();
#endif
        }
        private IEnumerator Start()
        {
            if (AndroidContentUnpacker.IsAndroid)
                flow.ShowMatching("资源校验中…", null);
            bool installed = false;
            string installError = null;
            yield return AndroidContentUnpacker.EnsureInstalled((ok, error) => { installed = ok; installError = error; });
            if (!installed)
            {
                flow.ShowError("内置资源初始化失败：" + (installError ?? "未知错误"), () => { });
                yield break;
            }
            contentReady = true;
            if (SceneManager.GetActiveScene().name == "Lobby") ShowLobbyHome();
        }
        private void OnDestroy()
        {
            if (Instance != this) return;
            MobilePowerGovernance.PauseChanged -= OnPowerPauseChanged;
            SceneManager.sceneLoaded -= SceneLoaded; StopDuel(); Instance = null;
        }
        private void OnPowerPauseChanged(bool paused)
        {
            if (!(adapter is RemoteWebSocketAdapter remote) || !remoteSessionActive) return;
            if (paused)
            {
                SaveOnlineSession(remote);
                return;
            }
            remoteFailureSince = -1f;
            remote.ForceReconnect();
            flow.ShowBanner("网络重连中…");
        }
        public bool SmoothFpsEnabled => MobilePowerGovernance.Instance != null && MobilePowerGovernance.Instance.SmoothMode;
        public string SmoothFpsLabel => SmoothFpsEnabled ? "性能模式：60 FPS" : "省电模式：30 FPS";
        public void ToggleSmoothFps()
        {
            SetSmoothFps(!SmoothFpsEnabled);
        }
        public void SetSmoothFps(bool smooth)
        {
            MobilePowerGovernance.Ensure().SetSmoothMode(smooth);
            if (contentReady && SceneManager.GetActiveScene().name == "Lobby" &&
                flow != null && !flow.SettingsOpen)
                ShowLobbyHome();
        }
        public bool SetGatewayUrl(string url,out string error)
        {
            string candidate=(url ?? "").Trim();
            if(!Uri.TryCreate(candidate,UriKind.Absolute,out Uri parsed) ||
                (parsed.Scheme!="ws" && parsed.Scheme!="wss") ||
                string.IsNullOrWhiteSpace(parsed.Host))
            {
                error="连接地址必须是有效的 ws:// 或 wss:// URL";
                return false;
            }
            PlayerPrefs.SetString(GatewayUrlPreference,candidate);
            PlayerPrefs.Save();
            error="";
            return true;
        }
        public bool OpenSettings()
        {
            if(contentReady==false || SceneManager.GetActiveScene().name!="Lobby" || flow==null) return false;
            flow.ShowSettings(GatewayUrl,SmoothFpsEnabled,SetSmoothFps,
                value=>SetGatewayUrl(value,out string error)?"已保存连接地址":error,
                () => { if(flow.View=="Lobby") ShowLobbyHome(); });
            return true;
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
            if (string.IsNullOrWhiteSpace(replayPath) || !File.Exists(replayPath))
            {
                flow.ShowError("暂无可用回放。", ReturnToLobby);
                return;
            }
            if(replayTheatre!=null){Destroy(replayTheatre.gameObject);replayTheatre=null;}
            StartReplay(replayPath);
        }
        /// <summary>Returns the exact main/extra payload for a deck choice so
        /// online rooms and the authoritative worker can resolve user-made
        /// decks that are not present in the shipped pack.</summary>
        public bool TryGetDeckPayload(string deckId, out uint[] main, out uint[] extra)
        {
            EnsureLobbyData();
            var deck = deckChoices.FirstOrDefault(candidate => candidate.DeckId == deckId);
            if (deck == null)
            {
                main = Array.Empty<uint>();
                extra = Array.Empty<uint>();
                return false;
            }
            main = deck.Expanded(DeckSection.Main).ToArray();
            extra = deck.Expanded(DeckSection.Extra).ToArray();
            return true;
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
            if (scene.name == "Lobby") { if (contentReady) ShowLobbyHome(); return; }
            if (scene.name != "DuelArena" || !launchPending) return;
            launchPending = false;
            try { Initialize(); }
            catch (Exception e) { Fail(e); }
        }
        private void Initialize()
        {
            EnsureLobbyData();
            if(pendingRemoteConnection!=null){remoteMatchRoutine=StartCoroutine(InitializeRemoteAsync(pendingRemoteConnection));return;}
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
            var arenaVisuals=board.GetComponent<ArenaVisuals>() ?? board.gameObject.AddComponent<ArenaVisuals>();
            arenaVisuals.SetViewerSeat(seat);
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
            while(!remote.HasSnapshot && !remote.Failed && remoteSessionActive)
            {
                remote.Pump();
                if(Time.realtimeSinceStartupAsDouble>deadline){Fail(new TimeoutException("联机匹配超时。"));yield break;}
                yield return null;
            }
            remoteMatchRoutine=null;
            if(!remoteSessionActive){yield break;}
            if(remote.Failed){Fail(new InvalidOperationException("连接失败：" + (remote.LastError ?? "无法连接服务器。")));yield break;}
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
            var arenaVisuals = board.GetComponent<ArenaVisuals>() ?? board.gameObject.AddComponent<ArenaVisuals>();
            arenaVisuals.SetViewerSeat(seat);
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
                if (remoteSessionActive && !replaySessionActive)
                {
                    if (remote.Failed)
                    {
                        if (remoteFailureSince < 0f) remoteFailureSince = Time.realtimeSinceStartup;
                        flow.ShowBanner((remote.TerminalFailure ? "网络连接失败： " : "网络重连中… ") + (remote.LastError ?? "连接中断"));
                        if (remote.TerminalFailure)
                        {
                            Fail(new InvalidOperationException("与服务器的连接已断开：" + (remote.LastError ?? "连接中断")));
                            return;
                        }
                        if (Time.realtimeSinceStartup - remoteFailureSince > RemoteReconnectGraceSeconds)
                        {
                            Fail(new InvalidOperationException("与服务器的连接已断开：" + (remote.LastError ?? "连接中断")));
                            return;
                        }
                    }
                    else if (remote.Reconnecting || !remote.Connected)
                    {
                        if (remoteFailureSince < 0f) remoteFailureSince = Time.realtimeSinceStartup;
                        flow.ShowBanner("网络重连中…");
                        if (Time.realtimeSinceStartup - remoteFailureSince > RemoteReconnectGraceSeconds)
                        {
                            Fail(new InvalidOperationException("与服务器的连接已断开：重连超时"));
                            return;
                        }
                    }
                    else
                    {
                        if (remoteFailureSince >= 0f) { remoteFailureSince = -1f; flow.HideBanner(); }
                    }
                }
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
    }
}
