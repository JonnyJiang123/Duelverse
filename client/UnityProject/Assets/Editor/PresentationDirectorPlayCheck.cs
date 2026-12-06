using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Duelverse.Presentation;
using Unity.Cinemachine;
using UnityEditor;
using UnityEngine;
using UnityEngine.VFX;

[InitializeOnLoad]
public static class PresentationDirectorPlayCheck
{
    public static int issues;
    static PresentationDirectorPlayCheck()
    {
        if (!Environment.GetCommandLineArgs().Contains("-presentationDirectorCheck")) return;
        EditorApplication.playModeStateChanged += state =>
        {
            if (state != PlayModeStateChange.EnteredPlayMode) return;
            Application.logMessageReceived += (_, __, type) => { if (type == LogType.Error || type == LogType.Exception || type == LogType.Warning) issues++; };
            new GameObject("Presentation Director Test").AddComponent<PresentationDirectorCheckRunner>();
        };
        EditorApplication.delayCall += () => EditorApplication.isPlaying = true;
    }
    public static void Fail(string message) { Debug.LogError("PRESENTATION_DIRECTOR_CHECK_FAILED " + message); EditorApplication.Exit(1); }
}
public sealed class PresentationDirectorCheckRunner : MonoBehaviour
{
    private IEnumerator Start()
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Monsters/AstralGenesis/90000001.prefab");
        if (prefab == null) { PresentationDirectorPlayCheck.Fail("missing monster prefab"); yield break; }
        var actor = Instantiate(prefab); var target = new GameObject("Target"); target.transform.position = new Vector3(0, 1, 5);
        var camera = new GameObject("Main Camera").AddComponent<Camera>(); camera.transform.position = new Vector3(0, 3, -9);
        var originalPosition = camera.transform.position;
        string repo = Path.GetFullPath(Path.Combine(Application.dataPath, "../../.."));
        var resolver = PresentationResolver.LoadDirectory(Path.Combine(repo, "content/packs/astral_genesis/presentations"));
        var director = gameObject.AddComponent<PresentationDirector>(); var seen = new HashSet<string>(); bool hitstopObserved = false;
        director.TrackStarted += track => { seen.Add(track.type + ":" + track.action); if (track.type == "hitstop" && Time.timeScale == 0) hitstopObserved = true; };
        var context = new PresentationContext(actor.transform, target.transform, camera);
        var summon = resolver.Resolve(new PresentationEvent(PresentationEventKind.Summon, 90000001, default), 16);
        director.Play(summon, context); yield return new WaitForSecondsRealtime(.35f);
        var brain = camera.GetComponent<CinemachineBrain>();
        if (brain == null || brain.ActiveVirtualCamera == null || (camera.transform.position - originalPosition).sqrMagnitude < .01f)
        { PresentationDirectorPlayCheck.Fail("summon camera did not cut"); yield break; }
        var attack = resolver.Resolve(new PresentationEvent(PresentationEventKind.AttackCommitImpact, 90000001, default), 16);
        director.Play(attack, context); yield return new WaitForSecondsRealtime(.4f);
        var mouth = context.Socket("Mouth"); var effect = mouth.GetComponentInChildren<VisualEffect>();
        if (effect == null || !seen.Contains("animation:ReleaseAttack") || !seen.Contains("vfx:EnergyBeam"))
        { PresentationDirectorPlayCheck.Fail("dragon attack or mouth beam missing"); yield break; }
        yield return new WaitForSecondsRealtime(2.2f);
        if (!hitstopObserved || !seen.Contains("audio:astral_burst") || !seen.Contains("vfx:ImpactBurst") || director.IsPlaying || Time.timeScale != 1f)
        { PresentationDirectorPlayCheck.Fail("track completion or hitstop incorrect"); yield break; }
        if (PresentationDirectorPlayCheck.issues != 0) { PresentationDirectorPlayCheck.Fail("Console errors or warnings: " + PresentationDirectorPlayCheck.issues); yield break; }
        Debug.Log("PRESENTATION_DIRECTOR_CHECK_PASSED summon camera, dragon mouth beam, animation, audio, impact and hitstop"); EditorApplication.Exit(0);
    }
}
