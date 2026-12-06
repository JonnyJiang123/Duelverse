using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Duelverse.Presentation;
using UnityEditor;
using UnityEngine;
using UnityEngine.VFX;

[InitializeOnLoad]
public static class AttackPresentationPlayCheck
{
    public static int Issues;

    static AttackPresentationPlayCheck()
    {
        if (!Environment.GetCommandLineArgs().Contains("-attackPresentationCheck")) return;
        EditorApplication.playModeStateChanged += state =>
        {
            if (state != PlayModeStateChange.EnteredPlayMode) return;
            Application.logMessageReceived += (_, __, type) =>
            {
                if (type == LogType.Warning || type == LogType.Error || type == LogType.Exception) Issues++;
            };
            new GameObject("Attack presentation test").AddComponent<AttackPresentationCheckRunner>();
        };
        EditorApplication.delayCall += () => EditorApplication.isPlaying = true;
    }

    public static void Fail(string message)
    {
        Debug.LogError("ATTACK_PRESENTATION_CHECK_FAILED " + message);
        EditorApplication.Exit(1);
    }
}

public sealed class AttackPresentationCheckRunner : MonoBehaviour
{
    private IEnumerator Start()
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Monsters/AstralGenesis/90000001.prefab");
        if (prefab == null) { AttackPresentationPlayCheck.Fail("missing dragon prefab"); yield break; }
        var dragon = Instantiate(prefab);
        var target = new GameObject("attack target");
        target.transform.position = new Vector3(0, 1, 5);
        var camera = new GameObject("camera").AddComponent<Camera>();
        camera.gameObject.AddComponent<AudioListener>();
        camera.transform.position = new Vector3(0, 3, -8);

        string repository = Path.GetFullPath(Path.Combine(Application.dataPath, "../../.."));
        var resolver = PresentationResolver.LoadDirectory(
            Path.Combine(repository, "content/packs/astral_genesis/presentations"));
        var charge = resolver.Resolve(new PresentationEvent(PresentationEventKind.AttackDeclared, 90000001, default), 16);
        var impact = resolver.Resolve(new PresentationEvent(PresentationEventKind.AttackCommitImpact, 90000001, default), 16);
        var abort = resolver.Resolve(new PresentationEvent(PresentationEventKind.AttackNegated, 90000001, default), 16);
        if (charge == null || impact == null || abort == null)
        { AttackPresentationPlayCheck.Fail("missing attack templates"); yield break; }

        var director = gameObject.AddComponent<PresentationDirector>();
        var controller = gameObject.AddComponent<AttackPresentationController>();
        var context = new PresentationContext(dragon.transform, target.transform, camera);
        var states = new List<AttackPresentationState>();
        controller.StateChanged += states.Add;

        controller.Begin(director, context, charge, impact, abort);
        yield return new WaitForSecondsRealtime(.2f);
        if (controller.State != AttackPresentationState.ChargeHoldLoop || dragon.GetComponent<Animator>().speed == 1)
        { AttackPresentationPlayCheck.Fail("charge hold did not start"); yield break; }

        controller.Abort(90000021, abort);
        yield return new WaitForSecondsRealtime(.25f);
        var chest = context.Socket("Chest");
        if (controller.State != AttackPresentationState.AbortedDissipate ||
            controller.NegatingCardCode != 90000021 ||
            chest.GetComponentInChildren<VisualEffect>() == null ||
            !states.Contains(AttackPresentationState.AbortedDissipate))
        { AttackPresentationPlayCheck.Fail("negation branch missing dissipating sparks"); yield break; }
        controller.CommitImpact();
        if (controller.State != AttackPresentationState.AbortedDissipate)
        { AttackPresentationPlayCheck.Fail("aborted attack incorrectly resumed"); yield break; }

        yield return new WaitForSecondsRealtime(1.1f);
        controller.ResetController();
        states.Clear();
        controller.Begin(director, context, charge, impact, abort);
        yield return new WaitForSecondsRealtime(.12f);
        controller.CommitImpact();
        yield return new WaitForSecondsRealtime(.4f);
        if (controller.State != AttackPresentationState.CommittingImpact ||
            context.Socket("Mouth").GetComponentInChildren<VisualEffect>() == null)
        { AttackPresentationPlayCheck.Fail("confirmed attack did not fire"); yield break; }

        yield return new WaitForSecondsRealtime(2.2f);
        if (controller.State != AttackPresentationState.Completed ||
            AttackPresentationPlayCheck.Issues != 0 ||
            Mathf.Abs(Time.timeScale - 1f) > .001f)
        { AttackPresentationPlayCheck.Fail("impact completion, console or time scale failed"); yield break; }
        Debug.Log("ATTACK_PRESENTATION_CHECK_PASSED hold, abort by 90000021, impact and cleanup");
        EditorApplication.Exit(0);
    }
}
