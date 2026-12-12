using System;
using System.Collections;
using System.IO;
using System.Linq;
using Duelverse.App;
using Duelverse.Core;
using Duelverse.EngineAdapter;
using Duelverse.Presentation;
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

        // Enter the real 3D DuelArena replay stage and verify it builds the board,
        // exposes controls, and tears every transient object down on return.
        manager.OpenReplayTheatre();
        yield return null;
        theatre=UnityEngine.Object.FindFirstObjectByType<ReplayTheatreUi>();
        Require(theatre!=null,"replay theatre did not reopen");
        manager.OpenReplayArena(path);
        deadline=Time.realtimeSinceStartup+15;
        while(SceneManager.GetActiveScene().name!="DuelArena" && Time.realtimeSinceStartup<deadline)yield return null;
        Require(SceneManager.GetActiveScene().name=="DuelArena","3D replay did not enter DuelArena");
        deadline=Time.realtimeSinceStartup+10;
        while(UnityEngine.Object.FindFirstObjectByType<ReplaySessionController>()==null && Time.realtimeSinceStartup<deadline)yield return null;
        var controller=UnityEngine.Object.FindFirstObjectByType<ReplaySessionController>();
        Require(controller!=null,"3D replay controller was not created");
        Require(UnityEngine.Object.FindFirstObjectByType<FreeCameraController>()!=null,"3D replay free camera was not created");
        yield return new WaitForSecondsRealtime(.4f);
        Require(UnityEngine.Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None)
            .Any(canvas=>canvas.name=="Replay Controls"),"3D replay controls were not shown in the arena");
        var replayCanvas=UnityEngine.Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None)
            .Single(canvas=>canvas.name=="Replay Controls");
        Canvas.ForceUpdateCanvases();
        var replayBar=UiGeometryCheck.Find(replayCanvas.transform,"Replay Bar");
        var hudTransform=UnityEngine.Object.FindFirstObjectByType<DuelHud>()?.transform;
        Require(hudTransform!=null,"3D replay HUD was not created");
        var life0=UiGeometryCheck.Find(hudTransform,"Life 0");
        var life1=UiGeometryCheck.Find(hudTransform,"Life 1");
        var phase=UiGeometryCheck.Find(hudTransform,"Phase Bar");
        var handFan=UiGeometryCheck.Find(UnityEngine.Object.FindFirstObjectByType<HandFanController>()?.transform,"Hand Fan");
        UiGeometryCheck.RequireNoOverlap(replayBar,life0,"replay bar/life 0");
        UiGeometryCheck.RequireNoOverlap(replayBar,life1,"replay bar/life 1");
        UiGeometryCheck.RequireNoOverlap(replayBar,phase,"replay bar/phase");
        if(handFan!=null)
            UiGeometryCheck.RequireNoOverlap(replayBar,handFan,"replay bar/hand fan");
        UiGeometryCheck.RequireAllTextsVisible(replayBar,"replay bar text");
        var boardLayout=UnityEditor.AssetDatabase.LoadAssetAtPath<BoardLayoutConfig>("Assets/Game/Arena/BoardLayoutConfig.asset");
        var barRect=UiGeometryCheck.WorldRect(replayBar);
        int coveredSlots=0;
        foreach(var slot in boardLayout.Slots)
        {
            var rotation=Quaternion.Euler(0,slot.yaw,0);
            foreach(var corner in new[]{Vector3.zero,new Vector3(.65f,0,.875f),new Vector3(-.65f,0,.875f),new Vector3(.65f,0,-.875f),new Vector3(-.65f,0,-.875f)})
                if(barRect.Contains(Camera.main.WorldToScreenPoint(slot.position+rotation*corner)))
                {
                    coveredSlots++;break;
                }
        }
        Debug.Log($"REPLAY_BAR_GEOMETRY bar={barRect.xMin:F0},{barRect.yMin:F0},{barRect.width:F0},{barRect.height:F0} covered={coveredSlots}");
        Require(coveredSlots==0,"replay bar covers "+coveredSlots+" board slots");
        var freeCamera=UnityEngine.Object.FindFirstObjectByType<FreeCameraController>();
        var homePosition=freeCamera.transform.position;
        var homeRotation=freeCamera.transform.rotation;
        freeCamera.Enabled=true;
        freeCamera.transform.position+=new Vector3(3f,2f,1f);
        freeCamera.Enabled=false;
        Require(Vector3.Distance(freeCamera.transform.position,homePosition)<.01f &&
            Quaternion.Angle(freeCamera.transform.rotation,homeRotation)<.01f,
            "free camera did not restore its spectator transform");
        manager.ReturnToLobby();
        deadline=Time.realtimeSinceStartup+10;
        while(SceneManager.GetActiveScene().name!="Lobby" && Time.realtimeSinceStartup<deadline)yield return null;
        Require(SceneManager.GetActiveScene().name=="Lobby","could not leave the 3D replay");
        yield return null;
        Require(UnityEngine.Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None)
            .All(canvas=>canvas.name!="Replay Controls"),"Replay Controls leaked after leaving the 3D replay");
        Require(UnityEngine.Object.FindFirstObjectByType<ReplaySessionController>()==null,"ReplaySessionController leaked after leaving the 3D replay");
        Require(UnityEngine.Object.FindFirstObjectByType<FreeCameraController>()==null,"FreeCameraController leaked after leaving the 3D replay");
        if(File.Exists(path))File.Delete(path);
        Debug.Log("REPLAY_THEATRE_PLAYMODE_PASSED auto-save, deterministic replay, 3D arena entry, pause, speed, free camera and clean teardown");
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
