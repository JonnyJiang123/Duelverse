using Duelverse.Presentation;
using Duelverse.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

public static class HologramPrefabBuilder
{
    const string Root = "Assets/Game/Presentation/";
    [MenuItem("Duelverse/Build Hologram Prefab")]
    public static void Build()
    {
        var frontMat = Material("HologramFace", new Color(.35f, .72f, .85f, 1), false);
        var backMat = Material("HologramBack", new Color(.04f, .08f, .18f, 1), false);
        var glowMat = Material("HologramGlow", new Color(.1f, .85f, 1, .3f), true);
        var root = new GameObject("HologramCard");
        Part("Back", root.transform, PrimitiveType.Cube, new Vector3(0, 1.45f, 0), new Vector3(1.25f, 1.8f, .08f), backMat);
        var front = Part("Front", root.transform, PrimitiveType.Cube, new Vector3(0, 1.45f, -.045f), new Vector3(1.18f, 1.73f, .015f), frontMat);
        var ring = new GameObject("HoverGlow"); ring.transform.SetParent(root.transform); ring.transform.localPosition = new Vector3(0, .18f, 0);
        ring.AddComponent<MeshFilter>().sharedMesh = RingMesh(); ring.AddComponent<MeshRenderer>().sharedMaterial = glowMat;
        Part("Pedestal", root.transform, PrimitiveType.Cylinder, Vector3.zero, new Vector3(1.25f, .06f, 1.25f), backMat);
        var label = new GameObject("Card ID").AddComponent<TextMesh>(); label.transform.SetParent(root.transform);
        label.transform.localPosition = new Vector3(0, .75f, -.06f); label.anchor = TextAnchor.MiddleCenter;
        label.alignment = TextAlignment.Center; label.characterSize = .08f; label.fontSize = 48; label.color = Color.white;
        root.AddComponent<HologramCardVisual>().Configure(front.GetComponent<Renderer>(), label);
        var prefab = PrefabUtility.SaveAsPrefabAsset(root, Root + "HologramCard.prefab"); Object.DestroyImmediate(root);
        var scene = EditorSceneManager.OpenScene("Assets/Game/Arena/DuelArena.unity");
        var factory = Object.FindFirstObjectByType<MonsterVisualFactory>();
        if (factory == null) factory = new GameObject("Monster Visual Factory").AddComponent<MonsterVisualFactory>();
        factory.Configure(prefab);
        var board = Object.FindFirstObjectByType<VisualBoardState>();
        if (board == null) board = new GameObject("Visual Board State").AddComponent<VisualBoardState>();
        board.Configure(AssetDatabase.LoadAssetAtPath<BoardLayoutConfig>("Assets/Game/Arena/BoardLayoutConfig.asset"), factory, backMat);
        if (Object.FindFirstObjectByType<HandFanController>() == null) new GameObject("Hand Fan Controller").AddComponent<HandFanController>();
        var selections = Object.FindFirstObjectByType<DuelSelectionController>();
        if (selections == null) selections = new GameObject("Duel Selection Controller").AddComponent<DuelSelectionController>();
        selections.Configure(AssetDatabase.LoadAssetAtPath<BoardLayoutConfig>("Assets/Game/Arena/BoardLayoutConfig.asset"));
        var attack = Object.FindFirstObjectByType<AttackArrowController>();
        if (attack == null) attack = new GameObject("Attack Arrow Controller").AddComponent<AttackArrowController>();
        attack.Configure(AssetDatabase.LoadAssetAtPath<BoardLayoutConfig>("Assets/Game/Arena/BoardLayoutConfig.asset"), Material("AttackArrow", new Color(.15f, .95f, 1), false));
        if (Object.FindFirstObjectByType<ChainResponseOverlay>() == null) new GameObject("Chain Response Overlay").AddComponent<ChainResponseOverlay>();
        if (Object.FindFirstObjectByType<DuelHud>() == null) new GameObject("Duel HUD").AddComponent<DuelHud>();
        if (Object.FindFirstObjectByType<DuelActionPanel>() == null) new GameObject("Duel Action Panel").AddComponent<DuelActionPanel>();
        EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets(); Debug.Log("Hologram prefab and scene factory generated.");
    }
    static Mesh RingMesh()
    {
        const int segments = 64; var vertices = new Vector3[segments * 2]; var indices = new int[segments * 6];
        for (int i = 0; i < segments; i++)
        {
            float angle = i * Mathf.PI * 2 / segments; var direction = new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle));
            vertices[i * 2] = direction * .73f; vertices[i * 2 + 1] = direction * .9f;
            int next = (i + 1) % segments, k = i * 6;
            indices[k] = i * 2; indices[k + 1] = next * 2; indices[k + 2] = i * 2 + 1;
            indices[k + 3] = i * 2 + 1; indices[k + 4] = next * 2; indices[k + 5] = next * 2 + 1;
        }
        string path = Root + "HologramRing.asset"; var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (mesh == null) { mesh = new Mesh { name = "HologramRing" }; AssetDatabase.CreateAsset(mesh, path); }
        mesh.Clear(); mesh.vertices = vertices; mesh.triangles = indices; mesh.RecalculateNormals(); mesh.RecalculateBounds(); EditorUtility.SetDirty(mesh); return mesh;
    }
    static GameObject Part(string name, Transform parent, PrimitiveType type, Vector3 position, Vector3 scale, Material material)
    {
        var obj = GameObject.CreatePrimitive(type); obj.name = name; obj.transform.SetParent(parent);
        obj.transform.localPosition = position; obj.transform.localScale = scale; obj.GetComponent<Renderer>().sharedMaterial = material;
        Object.DestroyImmediate(obj.GetComponent<Collider>()); return obj;
    }
    static Material Material(string name, Color color, bool transparent)
    {
        string path = Root + name + ".mat"; var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null) { mat = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(mat, path); }
        mat.color = color;
        if (transparent)
        {
            mat.SetFloat("_Surface", 1); mat.SetFloat("_Blend", 0); mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha); mat.SetFloat("_ZWrite", 0);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); mat.renderQueue = (int)RenderQueue.Transparent;
        }
        EditorUtility.SetDirty(mat); return mat;
    }
}
