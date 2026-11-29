// Drops the double-wide stereo variants of YAPS patches from a build.
//
// ChilloutVR always draws single-pass instanced, so the double-wide copy Unity compiles
// for a bundle is never drawn, and on an avatar with many patches it cost minutes of
// compile. Patches only ship to ChilloutVR; other shaders are left alone.
#if CVR_CCK_EXISTS
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Rendering;
using UnityEngine;
using UnityEngine.Rendering;

namespace AvatarBridge
{
    class YapsStereoStrip : IPreprocessShaders
    {
        static readonly ShaderKeyword DoubleWide = new ShaderKeyword("UNITY_SINGLE_PASS_STEREO");

        public int callbackOrder => 0;

        public void OnProcessShader(Shader shader, ShaderSnippetData snippet, IList<ShaderCompilerData> data)
        {
            if (!AssetDatabase.GetAssetPath(shader).StartsWith(YapsShaderPatcher.SharedFolder + "/", StringComparison.OrdinalIgnoreCase)) return;
            for (int i = data.Count - 1; i >= 0; i--)
                if (data[i].shaderKeywordSet.IsEnabled(DoubleWide)) data.RemoveAt(i);
        }
    }
}
#endif
