using System;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

/// <summary>Creates controllers and prefabs from processed, animated monster GLBs.</summary>
public static class MonsterTemplateBuilder
{
    const string Root = "Assets/Game/Monsters/AstralGenesis/";
    public static void BuildAvailable()
    {
        Build("90000001", "winged_dragon", "Dragon_Flying", "Dragon_Attack2", "Dragon_Attack", "Dragon_Hit", "Dragon_Death");
        Build("90000002", "humanoid", "Idle", "Spell1", "Spell2", "RecieveHit", "Death");
        Build("90000003", "raptor", "Velociraptor_Idle", "Velociraptor_Attack", "Velociraptor_Attack", "Velociraptor_Jump", "Velociraptor_Death");
        Build("90000004", "humanoid_guard", "Idle", "Idle_swordRight", "swordAttackJump", "Roll", "Death");
        Build("90000005", "quadruped", "Idle", "Idle_2_HeadLow", "Attack", "Idle_HitReact_Left", "Death");
        Build("90000009", "mecha", "Idle", "Pickup", "Shoot", "HitRecieve_1", "Death");
        Build("template_serpent", "serpent", "Snake_Idle", "Snake_Jump", "Snake_Attack", "Snake_Walk", "Snake_Idle");
        Build("template_floating", "floating", "Wasp_Flying", "Wasp_Attack", "Wasp_Attack", "Wasp_Death", "Wasp_Death");
        AssetDatabase.SaveAssets();
        Debug.Log("Built available monster templates");
    }
    public static void Rebuild90000005()
    {
        Build("90000005", "quadruped", "Idle", "Idle_2_HeadLow", "Attack", "Idle_HitReact_Left", "Death", true);
        AssetDatabase.SaveAssets();
        Debug.Log("MONSTER_TEMPLATE_REBUILT 90000005");
    }
    static void Build(string id, string template, string idle, string charge, string attack, string hit, string death,
        bool force = false)
    {
        string path = Root + id + ".glb";
        var model = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (model == null)
        {
            Debug.Log("MONSTER_MODEL_MISSING " + path + " mainType=" +
                      (AssetDatabase.GetMainAssetTypeAtPath(path)?.FullName ?? "null"));
            foreach (var asset in AssetDatabase.LoadAllAssetsAtPath(path))
                Debug.Log("MONSTER_MODEL_ASSET " + asset.GetType().FullName + " " + asset.name);
            throw new InvalidOperationException("Model unavailable: " + path);
        }
        var clips = AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>().ToArray();
        AnimationClip Find(string suffix) => clips.FirstOrDefault(c => (c.name == suffix || c.name.EndsWith("|" + suffix, StringComparison.Ordinal)))
            ?? throw new InvalidOperationException("Missing " + suffix + " in " + path);
        string controllerPath = Root + template + ".controller";
        if (!force && AssetDatabase.LoadAssetAtPath<AnimatorController>(controllerPath) != null)
            return; // Preserve previously generated or user-edited controllers.
        if (force) AssetDatabase.DeleteAsset(controllerPath);
        var controller = AnimatorController.CreateAnimatorControllerAtPath(controllerPath);
        foreach (var trigger in new[] { "Summon", "Charge", "ReleaseAttack", "Hit", "Defend", "Destroy" })
            controller.AddParameter(trigger, AnimatorControllerParameterType.Trigger);
        controller.AddParameter("IsHoldingCharge", AnimatorControllerParameterType.Bool);
        var machine = controller.layers[0].stateMachine;
        var idleState = machine.AddState("Idle"); idleState.motion = Find(idle); machine.defaultState = idleState;
        var summonState = machine.AddState("Summon"); summonState.motion = Find(idle);
        var chargeState = machine.AddState("Charge"); chargeState.motion = Find(charge);
        var holdState = machine.AddState("ChargeHold"); holdState.motion = Find(idle);
        var attackState = machine.AddState("ReleaseAttack"); attackState.motion = Find(attack);
        var hitState = machine.AddState("Hit"); hitState.motion = Find(hit);
        var defendState = machine.AddState("Defend"); defendState.motion = Find(hit);
        var deathState = machine.AddState("Destroy"); deathState.motion = Find(death);
        Trigger(machine, summonState, "Summon"); Trigger(machine, chargeState, "Charge");
        Trigger(machine, attackState, "ReleaseAttack"); Trigger(machine, hitState, "Hit");
        Trigger(machine, defendState, "Defend"); Trigger(machine, deathState, "Destroy");
        ExitTo(summonState, idleState); ExitTo(attackState, idleState); ExitTo(hitState, idleState); ExitTo(defendState, idleState);
        var hold = chargeState.AddTransition(holdState); hold.hasExitTime = true; hold.exitTime = 0.9f;
        hold.AddCondition(AnimatorConditionMode.If, 0, "IsHoldingCharge");
        var noHold = chargeState.AddTransition(idleState); noHold.hasExitTime = true; noHold.exitTime = 0.9f;
        noHold.AddCondition(AnimatorConditionMode.IfNot, 0, "IsHoldingCharge");
        var cancel = holdState.AddTransition(idleState); cancel.hasExitTime = false;
        cancel.AddCondition(AnimatorConditionMode.IfNot, 0, "IsHoldingCharge");
        var instance = (GameObject)PrefabUtility.InstantiatePrefab(model);
        instance.name = id;
        var animator = instance.GetComponent<Animator>() ?? instance.AddComponent<Animator>();
        animator.runtimeAnimatorController = controller;
        PrefabUtility.SaveAsPrefabAsset(instance, Root + id + ".prefab");
        UnityEngine.Object.DestroyImmediate(instance);
    }
    static void Trigger(AnimatorStateMachine machine, AnimatorState destination, string name)
    {
        var transition = machine.AddAnyStateTransition(destination); transition.hasExitTime = false;
        transition.hasFixedDuration = true; transition.duration = 0.08f; transition.canTransitionToSelf = false;
        transition.AddCondition(AnimatorConditionMode.If, 0, name);
    }
    static void ExitTo(AnimatorState from, AnimatorState to)
    {
        var transition = from.AddTransition(to); transition.hasExitTime = true; transition.exitTime = 0.9f; transition.duration = 0.08f;
    }
}
