using System;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

[InitializeOnLoad]
public static class MonsterTemplatePlayCheck
{
    static MonsterTemplatePlayCheck()
    {
        if (!Environment.GetCommandLineArgs().Contains("-monsterTemplateCheck")) return;
        EditorApplication.playModeStateChanged += Changed;
        EditorApplication.delayCall += () => EditorApplication.isPlaying = true;
    }
    static void Changed(PlayModeStateChange change)
    {
        if (change != PlayModeStateChange.EnteredPlayMode) return;
        try
        {
            foreach (var id in new[] { "90000001", "90000002", "90000003", "90000004", "90000005", "90000009", "template_serpent", "template_floating" }) Check(id);
            Debug.Log("MONSTER_TEMPLATE_PLAY_CHECK_PASSED six cards plus serpent and floating templates");
            EditorApplication.Exit(0);
        }
        catch (Exception e) { Debug.LogError("MONSTER_TEMPLATE_PLAY_CHECK_FAILED " + e); EditorApplication.Exit(1); }
    }
    static void Check(string id)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Monsters/AstralGenesis/" + id + ".prefab");
        if (prefab == null) throw new Exception("Missing prefab " + id);
        var instance = UnityEngine.Object.Instantiate(prefab);
        var animator = instance.GetComponent<Animator>();
        if (animator == null || animator.runtimeAnimatorController == null) throw new Exception("Missing animator " + id);
        var controller = animator.runtimeAnimatorController as AnimatorController;
        if (controller == null || controller.layers[0].stateMachine.states.Any(s => s.state.motion == null))
            throw new Exception("Missing animation motion " + id);
        var names = instance.GetComponentsInChildren<Transform>(true).Select(t => t.name).ToArray();
        if (MonsterAssetPostprocessor.RequiredSockets.Any(socket => !names.Contains(socket)))
            throw new Exception("Missing socket " + id);
        animator.Update(.01f);
        animator.SetBool("IsHoldingCharge", true); animator.SetTrigger("Charge");
        AssertState(animator, "Charge", id);
        AssertState(animator, "ChargeHold", id, 120);
        animator.SetTrigger("ReleaseAttack"); animator.SetBool("IsHoldingCharge", false);
        AssertState(animator, "ReleaseAttack", id);
        AssertState(animator, "Idle", id, 120);
        animator.SetTrigger("Hit"); AssertState(animator, "Hit", id);
        animator.SetTrigger("Destroy"); AssertState(animator, "Destroy", id);
        UnityEngine.Object.DestroyImmediate(instance);
    }
    static void AssertState(Animator animator, string name, string id, int limit = 20)
    {
        for (int i = 0; i < limit; i++)
        {
            animator.Update(.05f);
            if (animator.GetCurrentAnimatorStateInfo(0).IsName(name)) return;
        }
        throw new Exception(id + " never reached " + name);
    }
}
