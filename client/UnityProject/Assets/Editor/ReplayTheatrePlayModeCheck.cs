using System;
using System.Collections;
using System.IO;
using System.Linq;
using Duelverse.App;
using Duelverse.Core;
using Duelverse.EngineAdapter;
using Duelverse.Protocol;
using Duelverse.UI;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class ReplayTheatrePlayModeCheck
{
    public static bool Passed { get; private set; }
    public static void Start()
    {
        Passed=false;
        new GameObject("Replay theatre check").AddComponent<ReplayTheatreCheckRunner>();
    }
    public static void Pass()=>Passed=true;
}

public sealed class ReplayTheatreCheckRunner : MonoBehaviour
{
    private IEnumerator Start()
    {
        DontDestroyOnLoad(gameObject);
        var manager=DuelSessionManager.GetOrCreate();
        string root=Path.GetFullPath(Path.Combine(Application.dataPath,"../../.."));
        var pack=new CardPackLoader().Scan(Path.Combine(root,"content/packs")).Single();
        var humanBot=new HeuristicDuelBot(new PackCardRepository(pack,Path.Combine(root,"content/shared/ignis")));
        manager.QuickDuel();
        double deadline=Time.realtimeSinceStartup+30;
        while(!manager.HasResult && Time.realtimeSinceStartup<deadline)
        {
            var prompt=manager.CurrentPrompt;
            if(manager.Error!=null)break;
            if(prompt!=null && Player(prompt)==0)
            {
                manager.Adapter.SubmitResponse(humanBot.Decide(prompt,manager.Adapter.QueryAuthoritativeSnapshot(0)));
                manager.Adapter.StepUntilAwaitingOrEnd();
            }
            yield return null;
        }
        Require(manager.Error==null,"live duel failed: "+manager.Error);
        Require(manager.HasResult,"live duel did not finish before timeout");
        deadline=Time.realtimeSinceStartup+5;
        while(string.IsNullOrWhiteSpace(manager.LastReplayPath) && Time.realtimeSinceStartup<deadline)yield return null;
        Require(!string.IsNullOrWhiteSpace(manager.LastReplayPath) && File.Exists(manager.LastReplayPath),"completed duel was not automatically saved");
        string path=manager.LastReplayPath;
        var recording=DuelReplayCodec.Load(path);
        Require(recording.Steps.Count>0,"saved replay contains no responses");

        manager.ReturnToLobby();
        deadline=Time.realtimeSinceStartup+10;
        while(SceneManager.GetActiveScene().name!="Lobby" && Time.realtimeSinceStartup<deadline)yield return null;
        Require(SceneManager.GetActiveScene().name=="Lobby","could not return to lobby for replay");
        manager.OpenReplayTheatre();
        yield return null;
        var theatre=UnityEngine.Object.FindFirstObjectByType<ReplayTheatreUi>();
        Require(theatre!=null && theatre.Ready,"replay theatre did not open");
        Require(theatre.VisibleReplayCount>0,"replay list is empty");
        Require(theatre.LoadReplay(path),"saved replay could not be loaded into the theatre");
        Require(theatre.ResponseCount==recording.Steps.Count,"theatre response count differs from the file");
        theatre.SetSpeed(8);theatre.StartPlayback();
        yield return null;
        theatre.TogglePause();Require(theatre.IsPaused,"pause control did not stop replay");
        yield return new WaitForSecondsRealtime(.08f);
        theatre.TogglePause();Require(!theatre.IsPaused,"resume control did not continue replay");
        Require(theatre.ToggleFreeCamera(),"free camera did not enable");
        yield return null;
        Require(!theatre.ToggleFreeCamera(),"free camera did not disable");
        deadline=Time.realtimeSinceStartup+20;
        while(!theatre.IsComplete && Time.realtimeSinceStartup<deadline)yield return null;
        Require(theatre.IsComplete,"replay did not complete");
        Require(theatre.ResponseIndex==theatre.ResponseCount,"replay did not consume every recorded response");
        Require(DuelReplaySnapshot.Equal(recording.FinalState,theatre.LastSnapshot),"replayed final state differs from the saved duel");

        theatre.Close();
        yield return null;
        Require(UnityEngine.Object.FindFirstObjectByType<ReplayTheatreUi>()==null,"replay theatre did not release its UI");
        if(File.Exists(path))File.Delete(path);
        Debug.Log("REPLAY_THEATRE_PLAYMODE_PASSED auto-save, deterministic replay, pause, speed and free camera");
        ReplayTheatrePlayModeCheck.Pass();
    }

    private static void Require(bool value,string message){if(!value)throw new InvalidOperationException(message);}
    private static byte Player(DuelPrompt prompt)=>prompt switch
    {
        IdleCommandPrompt value=>value.Player,BattleCommandPrompt value=>value.Player,ChainPrompt value=>value.Player,
        EffectYesNoPrompt value=>value.Player,YesNoPrompt value=>value.Player,OptionPrompt value=>value.Player,
        PositionPrompt value=>value.Player,PlacePrompt value=>value.Player,CardSelectionPrompt value=>value.Player,
        TributePrompt value=>value.Player,SelectUnselectPrompt value=>value.Player,SumSelectionPrompt value=>value.Player,
        _=>throw new InvalidOperationException("Unsupported replay check prompt "+prompt.MessageType)
    };
}
