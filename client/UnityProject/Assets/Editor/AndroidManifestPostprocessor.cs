using System.IO;
using UnityEditor;
using UnityEditor.Android;

/// <summary>
/// Unity's autorotation setting emits userLandscape. Duelverse requires
/// sensorLandscape so both landscape directions work without ever switching
/// to portrait, plus network-state access for reconnect diagnostics.
/// </summary>
public sealed class AndroidManifestPostprocessor : IPostGenerateGradleAndroidProject
{
    public int callbackOrder => 100;

    public void OnPostGenerateGradleAndroidProject(string path)
    {
        if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android) return;
        string gradleRoot = Path.GetFullPath(Path.Combine(path, ".."));
        foreach (string manifest in new[]
                 {
                     Path.Combine(path, "src/main/AndroidManifest.xml"),
                     Path.Combine(gradleRoot, "launcher/src/main/AndroidManifest.xml")
                 })
        {
            if (!File.Exists(manifest)) continue;
            string text = File.ReadAllText(manifest);
            text = text.Replace(
                "android:screenOrientation=\"userLandscape\"",
                "android:screenOrientation=\"sensorLandscape\"");
            if (!text.Contains("android.permission.ACCESS_NETWORK_STATE"))
            {
                text = text.Replace(
                    "<uses-permission android:name=\"android.permission.INTERNET\" />",
                    "<uses-permission android:name=\"android.permission.INTERNET\" />\n" +
                    "  <uses-permission android:name=\"android.permission.ACCESS_NETWORK_STATE\" />");
            }
            File.WriteAllText(manifest, text);
        }
    }
}
