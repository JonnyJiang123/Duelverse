using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Duelverse.Presentation;
using UnityEditor;
using UnityEngine;
using UnityEngine.VFX;
using UnityEngine.SceneManagement;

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
        DontDestroyOnLoad(gameObject);
        foreach (var root in SceneManager.GetActiveScene().GetRootGameObjects())
            if (root != gameObject) root.SetActive(false);
        foreach (var existing in FindObjectsByType<Camera>(FindObjectsSortMode.None))
            existing.gameObject.SetActive(false);
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Monsters/AstralGenesis/90000001.prefab");
        if (prefab == null) { AttackPresentationPlayCheck.Fail("missing dragon prefab"); yield break; }
        var dragon = Instantiate(prefab);
        // Match the real arena path so the Toon material (and its _Dissolve
        // channel) is present on the test subject.
        MonsterVisualFactory.PreparePreviewModel(dragon);
        var target = new GameObject("attack target");
        target.transform.position = new Vector3(0, 1, 5);
        var camera = new GameObject("camera").AddComponent<Camera>();
        camera.gameObject.AddComponent<AudioListener>();
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = new Color(.01f,.02f,.05f);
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
            !HasEffect(chest) ||
            !states.Contains(AttackPresentationState.AbortedDissipate))
        { AttackPresentationPlayCheck.Fail("negation branch missing dissipating sparks"); yield break; }
        yield return new WaitForSecondsRealtime(.9f);
        if (!FullyDissolved(dragon))
        { AttackPresentationPlayCheck.Fail("Toon dissolve did not reach _Dissolve >= 0.99"); yield break; }
        controller.CommitImpact();
        // The abort clip may naturally finish before CommitImpact arrives; what
        // matters is that a later commit cannot re-enter the impact branch.
        if (controller.State == AttackPresentationState.CommittingImpact)
        { AttackPresentationPlayCheck.Fail("aborted attack incorrectly resumed"); yield break; }

        yield return new WaitForSecondsRealtime(1.1f);
        controller.ResetController();
        states.Clear();
        ResetDissolve(dragon);
        controller.Begin(director, context, charge, impact, abort);
        yield return new WaitForSecondsRealtime(.12f);
        controller.CommitImpact();
        yield return new WaitForSecondsRealtime(.4f);
        if (controller.State != AttackPresentationState.CommittingImpact ||
            !HasEffect(context.Socket("Mouth")))
        { AttackPresentationPlayCheck.Fail("confirmed attack did not fire"); yield break; }
        RequireBeamLength(context.Socket("Mouth"),target.transform);

        yield return new WaitForSecondsRealtime(2.2f);
        if (controller.State != AttackPresentationState.Completed ||
            AttackPresentationPlayCheck.Issues != 0 ||
            Mathf.Abs(Time.timeScale - 1f) > .001f)
        { AttackPresentationPlayCheck.Fail("impact completion, console or time scale failed"); yield break; }
        Debug.Log("ATTACK_PRESENTATION_CHECK_PASSED hold, abort by 90000021, impact and cleanup");
        EditorApplication.Exit(0);
    }

    private static bool HasEffect(Transform socket)
    {
        if (socket == null) return false;
        return socket.GetComponentInChildren<VisualEffect>() != null ||
            socket.GetComponentInChildren<DuelVfxFallback>() != null;
    }

    private static bool FullyDissolved(GameObject root)
    {
        int found = 0;
        foreach (var renderer in root.GetComponentsInChildren<Renderer>(true))
        {
            if (!(renderer is MeshRenderer || renderer is SkinnedMeshRenderer)) continue;
            foreach (var material in renderer.materials)
            {
                if (material == null || !material.HasProperty("_Dissolve")) continue;
                found++;
                if (material.GetFloat("_Dissolve") < .99f) return false;
            }
        }
        return found > 0;
    }

    private static void RequireBeamLength(Transform socket,Transform target)
    {
        var effect=socket.GetComponentInChildren<VisualEffect>()?.gameObject
            ?? socket.GetComponentInChildren<DuelVfxFallback>()?.gameObject;
        if(effect==null)throw new InvalidOperationException("Energy beam effect is missing");
        float expected=Vector3.Distance(socket.position,target.position+Vector3.up*.9f);
        float authored=effect.transform.localScale.z*DuelVfxFallback.AuthoredBeamLength;
        if(Mathf.Abs(authored-expected)>expected*.05f)
            throw new InvalidOperationException(
                $"Energy beam length {authored:F2} differs from socket-target distance {expected:F2}");
    }

    private static void ResetDissolve(GameObject root)
    {
        var effect=root.GetComponent<MonsterDissolveEffect>();
        if(effect!=null)Destroy(effect);
        foreach(var renderer in root.GetComponentsInChildren<Renderer>(true))
        {
            if(!(renderer is MeshRenderer) && !(renderer is SkinnedMeshRenderer))continue;
            foreach(var material in renderer.materials)
                if(material!=null && material.HasProperty("_Dissolve"))material.SetFloat("_Dissolve",0f);
        }
    }
}
