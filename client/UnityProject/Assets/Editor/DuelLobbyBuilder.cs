using Duelverse.App;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class DuelLobbyBuilder
{
    [MenuItem("Duelverse/Build Lobby")]
    public static void Build()
    {
        PlayerSettings.companyName = "Duelverse";
        PlayerSettings.productName = "Duelverse";
        PlayerSettings.applicationIdentifier = "com.duelverse.game";
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        new GameObject("Lobby Entry").AddComponent<LobbyEntry>();
        var camera = new GameObject("Main Camera").AddComponent<Camera>(); camera.tag = "MainCamera";
        camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(.025f, .05f, .095f);
        EditorSceneManager.SaveScene(scene, "Assets/Scenes/Lobby.unity");
        EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene("Assets/Scenes/Lobby.unity", true), new EditorBuildSettingsScene("Assets/Game/Arena/DuelArena.unity", true) };
        AssetDatabase.SaveAssets(); Debug.Log("Lobby and build scene list generated.");
    }
    public static void BuildAll() { HologramPrefabBuilder.Build(); Build(); }
}
