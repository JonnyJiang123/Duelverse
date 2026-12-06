using System;
using System.IO;
using System.Runtime.InteropServices;
using UnityEngine;
namespace Duelverse.Presentation.PoC
{
    public sealed class NativeVersionSmoke : MonoBehaviour
    {
        [DllImport("ocgcore", CallingConvention = CallingConvention.Cdecl)]
        private static extern void OCG_GetVersion(out int major, out int minor);
        private string result = "";
        public string CheckVersion()
        {
            OCG_GetVersion(out int major, out int minor);
            result = $"OCGCore {major}.{minor}";
            Debug.Log(result);
            return result;
        }
        private void OnGUI()
        {
            if (GUI.Button(new Rect(20,20,200,35), "Check OCGCore version")) CheckVersion();
            if (!string.IsNullOrEmpty(result)) GUI.Label(new Rect(20,60,220,30), result);
        }
        private void Start()
        {
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-duelverse-smoke") < 0) return;
            try { File.WriteAllText("/tmp/duelverse-native-player-result.txt", CheckVersion()); Application.Quit(); }
            catch (Exception e) { File.WriteAllText("/tmp/duelverse-native-player-result.txt", e.ToString()); Application.Quit(1); }
        }
    }
}
