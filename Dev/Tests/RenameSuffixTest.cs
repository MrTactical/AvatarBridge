#if CVR_CCK_EXISTS && AVATARBRIDGE_YAPS
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace AvatarBridge.Regression
{
    // Poiyomi's Rename Animated suffixes a property on lock ("_Color_Skin0") and clips bind that.
    // The suffix is the material's name unless a tag pins it, so a renamed YAPS copy got a new one:
    // unlock lost the values, relock moved the property off every clip. A copy keeps its source's
    // suffix. Needs Poiyomi; it locks.
    //
    // Run: -executeMethod AvatarBridge.Regression.RenameSuffixTest.Run
    public static class RenameSuffixTest
    {
        const string Dir = "Assets/RenameSuffixTest";

        [MenuItem("Tools/Avatar Bridge/Dev/Tests/Poiyomi rename suffix on YAPS copies")]
        public static void Run()
        {
            int failures = 0;
            void Check(bool ok, string what)
            {
                if (!ok) failures++;
                Debug.Log($"[RenameSuffixTest] {(ok ? "ok   " : "WRONG")} {what}");
            }

            var poiyomi = Shader.Find(".poiyomi/Poiyomi Toon");
            var optimizer = System.AppDomain.CurrentDomain.GetAssemblies()
                .Select(a => a.GetType("Thry.ThryEditor.ShaderOptimizer", false) ?? a.GetType("Thry.ShaderOptimizer", false))
                .FirstOrDefault(t => t != null);
            var suffixOf = optimizer?.GetMethod("GetRenamedPropertySuffix", BindingFlags.Public | BindingFlags.Static);
            var lockCall = YapsLock.LockCall(out _);
            if (poiyomi == null || YapsLock.ThryLocked(poiyomi) != false || suffixOf == null || lockCall == null)
            {
                Debug.Log("[RenameSuffixTest] SKIP: no unlocked Poiyomi Toon with its lock in the project");
                if (Application.isBatchMode) EditorApplication.Exit(0);
                return;
            }
            string Suffix(Material m) => (string)suffixOf.Invoke(null, new object[] { m });

            var generated = GeneratedFiles.Snapshot();
            var made = new List<string>();
            try
            {
                foreach (bool lockFirst in new[] { false, true })
                {
                    string how = lockFirst ? "locked" : "unlocked";
                    string dir = $"{Dir}/{how}";
                    // The bake writes its copy here.
                    Directory.CreateDirectory(dir + "/Out");
                    AssetDatabase.Refresh();
                    var source = new Material(poiyomi) { name = "Skin 0" };
                    source.SetColor("_Color", new Color(0.2f, 0.4f, 0.6f, 1f));
                    source.SetOverrideTag("_ColorAnimated", "2");
                    AssetDatabase.CreateAsset(source, dir + "/Skin 0.mat");
                    if (lockFirst)
                    {
                        lockCall(new List<Material> { source });
                        made.Add(Path.GetDirectoryName(AssetDatabase.GetAssetPath(source.shader)).Replace('\\', '/'));
                        Check(YapsLock.ThryLocked(source.shader) == true && source.HasProperty("_Color_Skin0"),
                            "the author's lock renamed _Color to _Color_Skin0");
                    }
                    var basis = YapsLock.Basis(source);

                    // The bake's copy.
                    var patched = YapsShaderPatcher.Patch(source, null, out string refusal, out _);
                    var baked = patched != null ? YapsBaker.Generated(source, patched, dir + "/Out/Skin 0 baked.mat") : null;
                    Check(baked != null && Suffix(baked) == "Skin0",
                        $"{how}: the bake copy's suffix is the source's (\"{(baked != null ? Suffix(baked) : refusal)}\")");
                }
            }
            catch (System.Exception e)
            {
                Debug.LogException(e);
                failures++;
            }
            finally
            {
                foreach (string path in made.Where(p => !string.IsNullOrEmpty(p)).Distinct()) AssetDatabase.DeleteAsset(path);
                AssetDatabase.DeleteAsset(Dir);
                GeneratedFiles.DeleteNew(generated);
            }
            Debug.Log(failures == 0 ? "[RenameSuffixTest] PASS" : $"[RenameSuffixTest] FAIL: {failures}");
            if (Application.isBatchMode) EditorApplication.Exit(failures == 0 ? 0 : 1);
        }
    }
}
#endif
