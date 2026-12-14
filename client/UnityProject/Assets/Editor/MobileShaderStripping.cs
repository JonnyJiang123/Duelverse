using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Rendering;
using UnityEngine;
using UnityEngine.Rendering;

namespace Duelverse.Editor
{
    /// <summary>Drops desktop-only ToonLit variants from the Android player.</summary>
    public sealed class MobileShaderStripping : IPreprocessShaders
    {
        private static readonly ShaderKeyword AdditionalLights = new ShaderKeyword("_ADDITIONAL_LIGHTS");
        private static readonly ShaderKeyword AdditionalLightsVertex = new ShaderKeyword("_ADDITIONAL_LIGHTS_VERTEX");
        private static readonly ShaderKeyword SoftShadows = new ShaderKeyword("_SHADOWS_SOFT");

        public int callbackOrder => 0;

        public void OnProcessShader(Shader shader, ShaderSnippetData snippet, IList<ShaderCompilerData> data)
        {
            if (shader == null || shader.name != "Duelverse/ToonLit" ||
                EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android) return;
            int removed = 0;
            for (int i = data.Count - 1; i >= 0; i--)
            {
                var keywords = data[i].shaderKeywordSet;
                if (!keywords.IsEnabled(AdditionalLights) &&
                    !keywords.IsEnabled(AdditionalLightsVertex) &&
                    !keywords.IsEnabled(SoftShadows)) continue;
                data.RemoveAt(i);
                removed++;
            }
            if (removed > 0)
                Debug.Log($"MOBILE_SHADER_STRIPPING {shader.name} {snippet.passType} removed={removed} remaining={data.Count}");
        }
    }
}
