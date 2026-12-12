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
        Canvas.ForceUpdateCanvases();
        var list=UiGeometryCheck.Find(gallery.transform,"Monster List");
        var preview=UiGeometryCheck.Find(gallery.transform,"Preview");
        var actions=UiGeometryCheck.Find(gallery.transform,"Actions");
        UiGeometryCheck.RequireNoOverlap(list,preview,"gallery list/preview");
        UiGeometryCheck.RequireNoOverlap(preview,actions,"gallery preview/actions");
        var listViewport=UiGeometryCheck.Find(list,"Monster List Viewport");
        var listContent=UiGeometryCheck.Find(list,"Monster List Content");
        Require(listContent.childCount==6,"gallery list rendered "+listContent.childCount+"/6 cards");
        UiGeometryCheck.RequireFirstItemAtTop(listViewport.GetComponent<UnityEngine.UI.ScrollRect>(),20,"gallery list rows");
        UiGeometryCheck.RequireAllTextsVisible(list,"gallery list text",180f);
        var stage=UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsSortMode.None)
            .FirstOrDefault(value=>value.name=="Monster Gallery Stage");
        Require(stage!=null && Mathf.Abs(stage.position.y+4000f)<.01f,"gallery stage was not isolated from the lobby world origin");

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
            yield return null;
            RequireFramed(gallery,FindModel(),id);
            Require(gallery.PlayAction(MonsterGalleryAction.Idle) && gallery.LastAction==MonsterGalleryAction.Idle,"idle preview failed for "+id);
            Require(gallery.PlayAction(MonsterGalleryAction.Hit),"hit preview failed for "+id);
            Require(gallery.PlayAction(MonsterGalleryAction.Destroy),"destroy preview failed for "+id);
            yield return new WaitForSecondsRealtime(.9f);
            Require(Dissolved(FindModel()),"destroy preview did not run the Toon dissolve for "+id);
            gallery.PlayAction(MonsterGalleryAction.Idle);
            Require(!Dissolved(FindModel()),"idle preview did not restore _Dissolve=0 for "+id);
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

    private static bool Dissolved(GameObject model)
    {
        if(model==null)return false;
        bool found=false;
        foreach(var renderer in model.GetComponentsInChildren<Renderer>(true))
        {
            if(!(renderer is MeshRenderer) && !(renderer is SkinnedMeshRenderer))continue;
            foreach(var material in renderer.materials)
            {
                if(material==null || !material.HasProperty("_Dissolve"))continue;
                found=true;
                if(material.GetFloat("_Dissolve")<.99f)return false;
            }
        }
        return found;
    }

    private static void RequireFramed(MonsterGalleryUi gallery,GameObject model,uint id)
    {
        var camera=gallery.GetComponentsInChildren<Camera>(true).FirstOrDefault(value=>(value.cullingMask&(1<<31))!=0);
        Require(camera!=null,"gallery preview camera is missing for "+id);
        var renderers=model.GetComponentsInChildren<Renderer>(true)
            .Where(value=>value is MeshRenderer||value is SkinnedMeshRenderer).ToArray();
        Require(renderers.Length>0,"gallery model has no renderers for "+id);
        var bounds=renderers[0].bounds;
        foreach(var renderer in renderers.Skip(1))bounds.Encapsulate(renderer.bounds);
        var target=gallery.GetComponentsInChildren<Transform>(true).FirstOrDefault(value=>value.name=="Presentation Target");
        Require(target!=null,"gallery presentation target is missing for "+id);
        var toTarget=target.position-model.transform.position;
        Require(Vector3.Dot(model.transform.forward,toTarget)>.5f*toTarget.magnitude,
            "gallery ultimate target is behind the model for "+id);
        for(int i=0;i<8;i++)
        {
            var corner=new Vector3(
                (i&1)==0?bounds.min.x:bounds.max.x,
                (i&2)==0?bounds.min.y:bounds.max.y,
                (i&4)==0?bounds.min.z:bounds.max.z);
            var viewport=camera.WorldToViewportPoint(corner);
            Require(viewport.z>0f&&viewport.x>=.08f&&viewport.x<=.92f&&viewport.y>=.08f&&viewport.y<=.92f,
                $"gallery model {id} is clipped: viewport=({viewport.x:F2},{viewport.y:F2})");
        }
    }

    private static void Require(bool value,string message){if(!value)throw new InvalidOperationException(message);}
}
