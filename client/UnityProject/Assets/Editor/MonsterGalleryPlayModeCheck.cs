using System;
using System.Collections;
using System.Linq;
using Duelverse.App;
using Duelverse.Presentation;
using Duelverse.UI;
using UnityEngine;

public static class MonsterGalleryPlayModeCheck
{
    public static bool Passed { get; private set; }
    public static void Start()
    {
        Passed=false;
        new GameObject("Monster gallery check").AddComponent<MonsterGalleryCheckRunner>();
    }
    public static void Pass()=>Passed=true;
}

public sealed class MonsterGalleryCheckRunner : MonoBehaviour
{
    private IEnumerator Start()
    {
        DontDestroyOnLoad(gameObject);
        var manager=DuelSessionManager.GetOrCreate();
        manager.OpenMonsterGallery();
        yield return null;
        var gallery=UnityEngine.Object.FindFirstObjectByType<MonsterGalleryUi>();
        Require(gallery!=null && gallery.Ready,"gallery did not open through the lobby");
        Require(gallery.MonsterCount==6,"gallery does not expose all six authored monsters");
        Require(gallery.MonsterIds.SequenceEqual(new uint[]{90000001,90000002,90000003,90000004,90000005,90000009}),"monster catalog is incomplete");

        float originalYaw=gallery.CameraYaw,originalDistance=gallery.CameraDistance;
        gallery.Rotate(new Vector2(90,0));
        gallery.Zoom(2);
        Require(Mathf.Abs(Mathf.DeltaAngle(originalYaw,gallery.CameraYaw))>1,"pointer rotation did not orbit the camera");
        Require(gallery.CameraDistance<originalDistance-.1f,"wheel zoom did not move the camera");
        Require(gallery.ToggleSockets() && gallery.SocketGuideCount>=2,"socket guide overlay did not appear");
        Require(!gallery.ToggleSockets() && gallery.SocketGuideCount==0,"socket guide overlay did not clear");

        foreach(uint id in gallery.MonsterIds)
        {
            gallery.SelectMonster(id);
            Require(gallery.CurrentCardId==id,"monster selection failed for "+id);
            Require(FindModel()!=null && FindModel().GetComponentInChildren<Animator>()!=null,"selected monster lacks its model or Animator");
            Require(gallery.PlayAction(MonsterGalleryAction.Idle) && gallery.LastAction==MonsterGalleryAction.Idle,"idle preview failed for "+id);
            Require(gallery.PlayAction(MonsterGalleryAction.Hit),"hit preview failed for "+id);
            Require(gallery.PlayAction(MonsterGalleryAction.Destroy),"destroy preview failed for "+id);
        }

        gallery.SetSpeedMode(PresentationSpeedMode.Instant);
        gallery.PlayAllUltimates();
        double deadline=Time.realtimeSinceStartup+12;
        while(!gallery.AllUltimatesCompleted && Time.realtimeSinceStartup<deadline)yield return null;
        Require(gallery.AllUltimatesCompleted,"all-ultimate preview did not complete");
        Require(gallery.PlayedUltimateCount==6,"only "+gallery.PlayedUltimateCount+"/6 ultimate performances completed");
        Require(!gallery.Director.IsPlaying && Time.timeScale==1,"presentation director or time scale was not restored");

        gallery.Close();
        yield return null;
        Require(UnityEngine.Object.FindFirstObjectByType<MonsterGalleryUi>()==null,"gallery did not close and release its stage");
        Debug.Log("MONSTER_GALLERY_PLAYMODE_PASSED six models, orbit/zoom, five actions, sockets and all ultimates");
        MonsterGalleryPlayModeCheck.Pass();
    }

    private static GameObject FindModel()
    {
        var gallery=UnityEngine.Object.FindFirstObjectByType<MonsterGalleryUi>();
        return gallery==null?null:gallery.GetComponentsInChildren<Transform>(true)
            .Select(t=>t.gameObject).FirstOrDefault(go=>go.name=="Gallery Monster "+gallery.CurrentCardId);
    }

    private static void Require(bool value,string message){if(!value)throw new InvalidOperationException(message);}
}
