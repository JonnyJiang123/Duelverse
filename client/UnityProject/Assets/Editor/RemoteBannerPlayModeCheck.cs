using System;
using System.Collections;
using System.Linq;
using Duelverse.App;
using UnityEngine;

/// <summary>
/// Verifies that the reconnect banner cannot survive a full-screen view
/// transition or an explicit session-flow hide. The runtime reconnect branch
/// in DuelSessionManager calls HideBanner once the socket reports Connected;
/// this gate covers the UI lifecycle half of that contract.
/// </summary>
public static class RemoteBannerPlayModeCheck
{
    public static bool Passed { get; private set; }
    public static void Pass() => Passed = true;

    public static void Start()
    {
        Passed = false;
        new GameObject("Remote banner check").AddComponent<RemoteBannerCheckRunner>();
    }
}

public sealed class RemoteBannerCheckRunner : MonoBehaviour
{
    private IEnumerator Start()
    {
        DontDestroyOnLoad(gameObject);
        var manager = DuelSessionManager.GetOrCreate();
        var flow = manager.GetComponent<SessionFlowUi>();
        Require(flow != null, "session flow UI is missing");

        flow.ShowBanner("网络重连中…");
        Require(flow.BannerVisible, "reconnect banner did not appear");

        flow.ShowError("测试错误", () => { });
        yield return null;
        Require(!flow.BannerVisible, "banner survived the error view transition");
        Require(!FindBanner(), "Network Banner object leaked after ShowError");

        flow.ShowBanner("网络重连中…");
        Require(flow.BannerVisible, "reconnect banner did not reappear");
        flow.Hide();
        yield return null;
        Require(!flow.BannerVisible, "banner survived session-flow Hide");
        Require(!FindBanner(), "Network Banner object leaked after Hide");

        Debug.Log("REMOTE_BANNER_PLAYMODE_PASSED banner appears and clears on view transitions");
        RemoteBannerPlayModeCheck.Pass();
    }

    private static bool FindBanner() =>
        UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsSortMode.None)
            .Any(transform => transform.name == "Network Banner");

    private static void Require(bool value, string message)
    {
        if (!value) throw new InvalidOperationException(message);
    }
}
