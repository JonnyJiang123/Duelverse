using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

[Serializable]
public sealed class MonsterImportRecord
{
    public string path;
    public string[] missingSockets;
    public bool imported;
}

[FilePath("Library/Duelverse/MonsterImportAudit.asset", FilePathAttribute.Location.ProjectFolder)]
public sealed class MonsterImportAudit : ScriptableSingleton<MonsterImportAudit>
{
    [SerializeField] private List<MonsterImportRecord> records = new List<MonsterImportRecord>();
    public IReadOnlyList<MonsterImportRecord> Records => records;
    public void UpdateRecord(string path, bool imported, string[] missing)
    {
        records.RemoveAll(r => r.path == path);
        records.Add(new MonsterImportRecord { path = path, imported = imported, missingSockets = missing });
        Persist();
    }
    public void RemoveRecord(string path) { if (records.RemoveAll(r => r.path == path) > 0) Persist(); }
    private void Persist() { Directory.CreateDirectory("Library/Duelverse"); Save(true); }
}

public sealed class MonsterImportAuditWindow : EditorWindow
{
    private Vector2 scroll;
    [MenuItem("Duelverse/Monster Import Audit")]
    public static void ShowWindow() { GetWindow<MonsterImportAuditWindow>("Monster Import Audit"); }
    private void OnGUI()
    {
        EditorGUILayout.LabelField("怪兽资源检查", EditorStyles.boldLabel);
        EditorGUILayout.HelpBox("通过的怪兽资源自动加入 Duelverse Monsters 分组；缺少挂点或无法导入的资源不会自动入组。", MessageType.Info);
        scroll = EditorGUILayout.BeginScrollView(scroll);
        foreach (var record in MonsterImportAudit.instance.Records.OrderBy(r => r.path, StringComparer.Ordinal))
        {
            EditorGUILayout.LabelField(record.path, EditorStyles.boldLabel);
            EditorGUILayout.LabelField(!record.imported ? "未能导入为模型" : record.missingSockets.Length == 0 ? "通过" : "缺少：" + string.Join(", ", record.missingSockets));
        }
        EditorGUILayout.EndScrollView();
    }
}
