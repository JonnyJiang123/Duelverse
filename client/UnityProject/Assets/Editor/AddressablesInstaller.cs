using System;
using UnityEditor;
using UnityEditor.PackageManager;
using UnityEditor.PackageManager.Requests;
using UnityEngine;

public static class AddressablesInstaller
{
    private static AddRequest request;
    private static double deadline;
    public static void Install()
    {
        Begin("com.unity.addressables");
    }
    public static void InstallGltf()
    {
        Begin("com.unity.cloud.gltfast");
    }
    private static void Begin(string package)
    {
        request = Client.Add(package);
        deadline = EditorApplication.timeSinceStartup + 90;
        EditorApplication.update += Poll;
    }
    private static void Poll()
    {
        if (!request.IsCompleted && EditorApplication.timeSinceStartup < deadline) return;
        EditorApplication.update -= Poll;
        if (!request.IsCompleted || request.Status != StatusCode.Success)
        {
            Debug.LogError("Package installation failed: " + (request.Error == null ? "timed out" : request.Error.message));
            EditorApplication.Exit(1); return;
        }
        Debug.Log("Installed " + request.Result.name + " " + request.Result.version);
        EditorApplication.Exit(0);
    }
}
