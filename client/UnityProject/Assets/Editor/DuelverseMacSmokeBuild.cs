using System;
using System.Diagnostics;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

public static class DuelverseMacSmokeBuild
{
    public static void Run()
    {
        string root=Directory.GetParent(Application.dataPath).FullName;
        string output=Path.Combine(root,"Builds/DuelverseNativeSmoke.app");
        Directory.CreateDirectory(Path.GetDirectoryName(output));
        var report=BuildPipeline.BuildPlayer(new BuildPlayerOptions {
            scenes=new[]{"Assets/Game/Monsters/PoC/NativeSmoke/NativeSmoke.unity"},
            locationPathName=output, target=BuildTarget.StandaloneOSX, options=BuildOptions.Development });
        if(report.summary.result!=BuildResult.Succeeded) throw new Exception("Unity build failed: "+report.summary.result);
        string executable=Path.Combine(output,"Contents/MacOS/"+PlayerSettings.productName);
        string thin=executable+".arm64";
        RunTool("/usr/bin/lipo", "-thin arm64 "+Quote(executable)+" -output "+Quote(thin));
        File.Delete(executable); File.Move(thin,executable);
        string plugins=Path.Combine(output,"Contents/PlugIns"); Directory.CreateDirectory(plugins);
        File.Copy(Path.Combine(Application.dataPath,"Plugins/macOS/libocgcore.dylib"),Path.Combine(plugins,"libocgcore.dylib"),true);
        RunTool("/usr/bin/codesign", "--force --sign - "+Quote(executable));
        RunTool("/usr/bin/codesign", "--force --sign - --deep "+Quote(output));
        RunTool("/usr/bin/codesign", "--verify --deep --strict "+Quote(output));
        UnityEngine.Debug.Log("ARM64 smoke application built: "+output);
    }
    private static string Quote(string value) => "\""+value.Replace("\\","\\\\").Replace("\"","\\\"")+"\"";
    private static void RunTool(string executable,string args)
    {
        var info=new ProcessStartInfo(executable,args){UseShellExecute=false,RedirectStandardError=true,RedirectStandardOutput=true};
        using(var process=Process.Start(info)) { string output=process.StandardOutput.ReadToEnd(); string error=process.StandardError.ReadToEnd(); process.WaitForExit(); if(process.ExitCode!=0) throw new Exception(executable+" failed: "+output+error); }
    }
}
