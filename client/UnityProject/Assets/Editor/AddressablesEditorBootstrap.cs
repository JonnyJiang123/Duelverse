using System;
using System.Linq;
using UnityEditor;
using UnityEditor.AddressableAssets;

/// <summary>
/// PlayMode gates must resolve Addressables from the asset database even when a
/// developer previously selected "Use Existing Build" in the Addressables window.
/// </summary>
[InitializeOnLoad]
public static class AddressablesEditorBootstrap
{
    static AddressablesEditorBootstrap()
    {
        if (!Environment.GetCommandLineArgs().Any(argument =>
                argument.StartsWith("-", StringComparison.Ordinal) &&
                (argument.EndsWith("Check", StringComparison.OrdinalIgnoreCase) ||
                 argument.Equals("-duelversePerformance", StringComparison.OrdinalIgnoreCase))))
            return;
        var settings = AddressableAssetSettingsDefaultObject.Settings;
        if (settings == null) return;
        int index = settings.DataBuilders.FindIndex(builder =>
            builder != null && builder.GetType().Name == "BuildScriptFastMode");
        if (index >= 0) settings.ActivePlayModeDataBuilderIndex = index;
    }
}
