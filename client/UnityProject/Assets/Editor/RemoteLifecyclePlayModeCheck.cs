using System;
using System.Reflection;
using Duelverse.App;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>Exercises the packaged online-session lifecycle from the real
/// DuelSessionManager: cancel a pending match, then lose the Gateway while a
/// second match is pending and verify the localized error path.</summary>
public static class RemoteLifecyclePlayModeCheck
{
    private const string GatewayUrl = "ws://127.0.0.1:18090/ws";
    private const string DeckId = "astral_dragon";

    private static DuelSessionManager manager;
    private static SessionFlowUi flow;
    private static double deadline;
    private static float matchStartedAt;
    private static float cancelObservedAt;
    private static int phase;

    public static bool Passed { get; private set; }

    public static void Start()
    {
        Passed = false;
        phase = 0;
        manager = DuelSessionManager.GetOrCreate();
        flow = manager.GetComponent<SessionFlowUi>();
        if (flow == null) throw new InvalidOperationException("Session flow UI is missing.");
        Debug.Log("REMOTE_LIFECYCLE_START");
        StartMatch("lifecycle-cancel");
        deadline = EditorApplication.timeSinceStartup + 30;
        EditorApplication.update += Tick;
    }

    private static void StartMatch(string playerId)
    {
        matchStartedAt = Time.realtimeSinceStartup;
        manager.StartRemoteDuel(GatewayUrl, playerId, playerId, DeckId);
    }

    private static void Tick()
    {
        try
        {
            double now = EditorApplication.timeSinceStartup;
            if (now > deadline) throw new TimeoutException("Remote lifecycle phase " + phase + " timed out.");
            switch (phase)
            {
                case 0:
                    if (flow.View == "Matching" && Time.realtimeSinceStartup - matchStartedAt >= 3f)
                    {
                        Debug.Log("REMOTE_CANCEL_TRIGGERED");
                        CancelMatching();
                        cancelObservedAt = Time.realtimeSinceStartup;
                        phase = 1;
                        deadline = now + 30;
                    }
                    break;
                case 1:
                    if (manager.Error != null)
                        throw new InvalidOperationException("Cancel returned a late error: " + manager.Error);
                    if (SceneManager.GetActiveScene().name == "Lobby" && flow.View == "Lobby")
                    {
                        // The old matching coroutine used a 20 second deadline;
                        // stay past it so a late timeout cannot hide behind phase 2.
                        if (Time.realtimeSinceStartup - cancelObservedAt < 21f) break;
                        Debug.Log("REMOTE_CANCEL_CHECK_PASSED");
                        StartMatch("lifecycle-disconnect");
                        phase = 2;
                        deadline = now + 30;
                    }
                    break;
                case 2:
                    if (flow.View == "Matching" && manager.Adapter != null)
                    {
                        Debug.Log("REMOTE_DISCONNECT_READY");
                        KillGateway();
                        phase = 3;
                        deadline = now + 40;
                    }
                    break;
                case 3:
                    if (manager.Error == null) break;
                    if (!ContainsDisconnectText(manager.Error))
                        throw new InvalidOperationException("Unexpected disconnect message: " + manager.Error);
                    if (flow.View != "Error")
                        throw new InvalidOperationException("Disconnect did not show the error view.");
                    Debug.Log("REMOTE_DISCONNECT_CHECK_PASSED message=" + manager.Error);
                    Finish(0);
                    break;
            }
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
            Finish(1);
        }
    }

    private static void CancelMatching()
    {
        var method = typeof(DuelSessionManager).GetMethod(
            "CancelRemoteMatch", BindingFlags.Instance | BindingFlags.NonPublic);
        if (method == null) throw new MissingMethodException("CancelRemoteMatch was not found.");
        method.Invoke(manager, null);
    }

    private static void KillGateway()
    {
        string value = Environment.GetEnvironmentVariable("DUELVERSE_GATEWAY_PID");
        if (string.IsNullOrWhiteSpace(value) || !int.TryParse(value, out int pid))
            throw new InvalidOperationException("DUELVERSE_GATEWAY_PID is required for the disconnect phase.");
        using var process = System.Diagnostics.Process.GetProcessById(pid);
        process.Kill();
        Debug.Log("REMOTE_GATEWAY_KILLED pid=" + pid);
    }

    private static bool ContainsDisconnectText(string message) =>
        message.Contains("连接") || message.Contains("断开") || message.Contains("失败");

    private static void Finish(int code)
    {
        EditorApplication.update -= Tick;
        if (code == 0)
        {
            Passed = true;
            Debug.Log("REMOTE_LIFECYCLE_CHECK_PASSED");
        }
        else
        {
            Debug.LogError("REMOTE_LIFECYCLE_CHECK_FAILED");
        }
        EditorApplication.Exit(code);
    }
}
