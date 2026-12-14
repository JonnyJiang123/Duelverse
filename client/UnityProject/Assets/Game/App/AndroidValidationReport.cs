#if DUELVERSE_ANDROID_VALIDATION && UNITY_ANDROID && !UNITY_EDITOR
using System;

namespace Duelverse.App
{
    [Serializable]
    internal sealed class FeatureReport
    {
        public DeckFeature deck = new DeckFeature();
        public GalleryFeature gallery = new GalleryFeature();
        public ReplayFeature replay = new ReplayFeature();
        public WindBotFeature windbot = new WindBotFeature();
        public SettingsFeature settings = new SettingsFeature();
        public PerformanceFeature performance = new PerformanceFeature();
        public TrimFeature trim = new TrimFeature();
        public LongRunFeature longRun = new LongRunFeature();
        public QuotaFeature quota = new QuotaFeature();
        public MechanicsFeature mechanics = new MechanicsFeature();
        public LobbyFeature lobby = new LobbyFeature();
        public HandFeature hand = new HandFeature();
        public AreaFeature area = new AreaFeature();
        public AttackFeature attack = new AttackFeature();
        public PeakFeature peak = new PeakFeature();
        public OnlineFeature online = new OnlineFeature();
        public UiFeature ui = new UiFeature();
        public SafFeature saf = new SafFeature();
        public ThermalFeature thermal = new ThermalFeature();

        public bool AllPassed() => deck.passed && gallery.passed && replay.passed &&
            windbot.passed && settings.passed && performance.passed && trim.passed &&
            longRun.passed && quota.passed && mechanics.passed && lobby.passed &&
            hand.passed && area.passed && attack.passed && peak.passed;
    }

    [Serializable]
    internal sealed class OnlineFeature
    {
        public bool passed;
        public bool requested;
        public bool matched;
        public bool duelCompleted;
        public int decisions;
        public byte winner;
        public string playerId = "";
        public string opponent = "";
        public string gatewayUrl = "";
        public bool fogChecked;
        public int hiddenEnemyCards;
        public int leakedEnemyCards;
        public bool reconnectRequested;
        public bool backgrounded;
        public bool resumed;
        public bool reconnectObserved;
        public int reconnectSequenceBefore;
        public int reconnectSequenceAfter;
        public float resumeSeconds;
        public bool reconnectPassed;
        public string error = "";
    }

    [Serializable]
    internal sealed class UiFeature
    {
        public bool passed;
        public bool requested;
        public bool rotationRequested;
        public int screenWidth;
        public int screenHeight;
        public float dpi;
        public string orientation = "";
        public string safeArea = "";
        public float canvasScale;
        public float minTouchUnits;
        public int surfaces;
        public int interactables;
        public int undersized;
        public int clipped;
        public int fitters;
        public int fitterOutside;
        public float minTouchDp;
        public string worst = "";
        public string clippedWorst = "";
        public string rotationSamples = "";
        public bool rotationPassed;
        public bool gesturesPassed;
        public bool attackCaptionAbove;
        public float attackCaptionOffsetPx;
        public bool galleryRotateChanged;
        public bool galleryPinchClamped;
        public bool galleryResetPassed;
        public bool replayFreeCameraReset;
        public bool landscapeOnly;
        public bool rotatedBothLandscapes;
        public bool safeAreaChanged;
        public bool portraitStayedLandscape = true;
        public string error = "";
        public System.Collections.Generic.List<UiSurfaceMetric> surfaceList =
            new System.Collections.Generic.List<UiSurfaceMetric>();
    }

    [Serializable]
    internal sealed class UiSurfaceMetric
    {
        public string name = "";
        public int interactables;
        public int undersized;
        public int clipped;
        public float minTouchDp;
        public string worst = "";
        public string clippedWorst = "";
    }

    [Serializable]
    internal sealed class SafFeature
    {
        public bool passed;
        public bool requested;
        public bool pickerOpened;
        public bool imported;
        public bool catalogHasCard;
        public bool searchFound;
        public bool added;
        public bool saved;
        public bool duelStarted;
        public bool duelCompleted;
        public bool tier3Hologram;
        public string packId = "";
        public string importMessage = "";
        public int elapsedSeconds;
        public string error = "";
    }

    [Serializable]
    internal sealed class ThermalFeature
    {
        public bool passed = true;
        public bool requested;
        public bool batteryAvailable;
        public float batteryTempC;
        public float tailFps;
        public string curve = "";
        public string error = "";
    }

    [Serializable]
    internal sealed class DeckFeature
    {
        public bool passed;
        public bool limitRejected;
        public bool savePassed;
        public bool ydkExists;
        public bool selected;
        public bool customDeckDuelPassed;
        public int mainCount;
        public int extraCount;
        public int lobbyBeforePssKb;
        public int peakPssKb;
        public int afterPssKb;
        public string deckId = "";
        public string limitMessage = "";
        public string saveMessage = "";
        public string error = "";
    }

    [Serializable]
    internal sealed class GalleryFeature
    {
        public bool passed;
        public bool ready;
        public bool allActionsPlayed;
        public bool socketsVisible;
        public int monsterCount;
        public int ultimateCount;
        public int lobbyBeforePssKb;
        public int peakPssKb;
        public int afterPssKb;
        public string error = "";
    }

    [Serializable]
    internal sealed class ReplayFeature
    {
        public bool passed;
        public bool loaded;
        public bool complete;
        public bool paused;
        public bool freeCamera;
        public bool arenaOpened;
        public int replayCount;
        public int stepCount;
        public int turnNumber;
        public int lifePoints0;
        public int lifePoints1;
        public int lobbyBeforePssKb;
        public int peakPssKb;
        public int afterPssKb;
        public float speed;
        public string error = "";
    }

    [Serializable]
    internal sealed class WindBotFeature
    {
        public bool passed;
        public bool completed;
        public bool inProcess;
        public bool noChildProcess;
        public int decisions;
        public int turns;
        public int winner;
        public string opponent = "";
        public string error = "";
    }

    [Serializable]
    internal sealed class SettingsFeature
    {
        public bool passed;
        public bool smoothEnabled;
        public bool smoothPrefSaved;
        public bool powerSaveEnabled;
        public bool powerSavePrefSaved;
        public bool settingsUiOpened;
        public bool fpsToggledFromUi;
        public bool gatewaySavedFromUi;
        public bool restartPersisted;
        public bool restartRequested;
        public int smoothTargetFps;
        public int powerSaveTargetFps;
        public string persistedGatewayUrl = "";
        public string error = "";
    }

    [Serializable]
    internal sealed class PerformanceFeature
    {
        public bool passed;
        public int samples;
        public int idleFrameSamples;
        public float durationSeconds;
        public float avgFps;
        public float jankPct;
        public float cpuAvgPct;
        public float cpuP95Pct;
        public float cpuPeakPct;
        public int targetFps;
        public float uiCpuAvgPct;
        public float uiCpuP95Pct;
        public float uiCpuPeakPct;
        public int uiCpuSamples;
        public float smoothAvgFps;
        public int smoothFrameSamples;
        public float smoothCpuAvgPct;
        public float smoothCpuP95Pct;
        public float smoothCpuPeakPct;
        public int smoothCpuSamples;
        public bool smoothPassed;
        public float idleCpuAvgPct;
        public float idleCpuP95Pct;
        public float idleCpuPeakPct;
        public int idleCpuSamples;
        public bool idleDuelPassed;
        public int speedModesCycled;
        public int skipsExecuted;
        public bool speedSkipPassed;
        public bool backKeyQuitConfirm;
        public bool backKeyPassed;
        public string error = "";
    }

    [Serializable]
    internal sealed class TrimFeature
    {
        public bool passed = true;
        public bool requested;
        public bool callbackObserved;
        public int lowMemoryCountBefore;
        public int lowMemoryCountAfter;
        public bool sessionAliveAfter;
        public string error = "";
    }

    [Serializable]
    internal sealed class LongRunFeature
    {
        public bool passed = true;
        public bool requested;
        public int minutes;
        public int duels;
        public int finalPssKb;
        public int growthKb;
        public string curve = "";
        public string error = "";
    }

    [Serializable]
    internal sealed class QuotaFeature
    {
        public bool passed = true;
        public bool requested;
        public bool oversizedRejected;
        public bool smallPermitted;
        public long quotaBytes;
        public long projectedBytes;
        public string rejectReason = "";
        public string error = "";
    }

    [Serializable]
    internal sealed class MechanicsFeature
    {
        public bool passed;
        public bool requested;
        public int duels;
        public int tributes;
        public int specialSummons;
        public int directAttacks;
        public int synchroSums;
        public int fieldSpells;
        public int equips;
        public int revives;
        public int searches;
        public int effectActivations;
        public int retries;
        public string error = "";
    }

    [Serializable]
    internal sealed class LobbyFeature
    {
        public bool passed;
        public bool deckSwitched;
        public bool aceChanged;
        public bool yawChanged;
        public string beforeAce = "";
        public string afterAce = "";
        public float yawBefore;
        public float yawAfter;
        public string error = "";
    }

    [Serializable]
    internal sealed class HandFeature
    {
        public bool passed;
        public bool cardLifted;
        public bool longPressed;
        public bool menuShown;
        public bool enemyFaceUpDetails;
        public bool enemyFaceDownHidden;
        public bool detailContainsAtk;
        public string detailText = "";
        public string error = "";
    }

    [Serializable]
    internal sealed class AreaFeature
    {
        public bool passed;
        public bool browserOpened;
        public bool rowsPresent;
        public bool tier1Monster;
        public bool tier2Monster;
        public bool tier3Hologram;
        public int graveRowCount;
        public string error = "";
    }

    [Serializable]
    internal sealed class AttackFeature
    {
        public bool passed;
        public bool threeLinkChain;
        public bool playerUsedOverlay;
        public int stackCount;
        public string chainCodes = "";
        public string error = "";
    }

    [Serializable]
    internal sealed class PeakFeature
    {
        public bool passed;
        public bool requested;
        public bool overSixMonsters;
        public long peakPssKb;
        public int samples;
        public string error = "";
    }
}
#endif
