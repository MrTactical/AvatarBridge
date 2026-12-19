using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace AvatarBridge.Regression
{
    // Unity refuses the same file names on every system, but Path.GetInvalidFileNameChars holds
    // only '/' and NUL on Linux and macOS, so a layer called "SPS: ..." stopped a conversion there.
    public static class SafeFileNameTest
    {
        const string Folder = "Assets/AvatarBridgeOutput/SafeFileNameTest";
        const BindingFlags Hidden = BindingFlags.NonPublic | BindingFlags.Static;
        static int failures;

        [MenuItem("Tools/Avatar Bridge/Dev/Tests/Safe file names")]
        public static void Run()
        {
            failures = 0;
            OutputAssetPaths.Reset();
            OutputAssetPaths.EnsureFolder(Folder);
            try
            {
                var ours = typeof(OutputAssetPaths).GetField("InvalidNameChars", Hidden)?.GetValue(null) as char[] ?? new char[0];
                var refused = Enumerable.Range(32, 95).Select(i => (char) i)
                    .Where(c => !char.IsLetterOrDigit(c) && !Creates($"a{c}b")).ToArray();
                Check(refused.Length > 0 && refused.All(ours.Contains),
                    $"every character Unity refuses is on the list (refused: {new string(refused)})");
                if (Application.platform == RuntimePlatform.WindowsEditor)
                {
                    Check(new HashSet<char>(ours).SetEquals(Path.GetInvalidFileNameChars()),
                        "the list is the one Windows gives, so names there stay as they were");
                }

                string sources = Path.Combine(Application.dataPath, "AvatarBridge/Editor");
                var asking = Directory.GetFiles(sources, "*.cs", SearchOption.AllDirectories)
                    .Where(f => !f.Replace('\\', '/').Contains("/DevTools/") && File.ReadAllText(f).Contains("GetInvalidFileNameChars()"))
                    .Select(Path.GetFileName).ToArray();
                Check(asking.Length == 0, $"no file asks the system for its own list ({asking.Length}: {string.Join(", ", asking)})");

                var clean = typeof(AnimatorMerger).GetMethod("SanitizeFileName", Hidden);
                foreach (string name in new[]
                    { "SPS: Auto Contacts (sampled at 100%) restore", "VF_Ydw3K7i0_Stuff_Head Squish_<color=green>Enable == 0 restore" })
                {
                    Check(!Creates(name.Replace('/', '_')), $"the Linux list leaves a name Unity refuses: {name}");
                    Check(Creates((string) clean.Invoke(null, new object[] { name })), "the merger's name for it is created");
                }

                // A model's material is named by its author, not by a file.
                var shader = Shader.Find("Standard");
                var material = new Material(shader) { name = "Skin: Body/Arm" };
                string made;
                try
                {
                    made = AssetDatabase.GetAssetPath((Material) typeof(ShaderSpiPatcher).GetMethod("Repoint", Hidden)
                        .Invoke(null, new object[] { material, shader, Folder, new Dictionary<Material, Material>() }));
                }
                catch (TargetInvocationException e)
                {
                    made = "";
                    Debug.Log("[SafeFileNameTest] " + e.InnerException.Message);
                }
                Check(made == Folder + "/Skin_ Body_Arm_SPI.mat", $"a stereo-patched material with such a name is saved (\"{made}\")");
                UnityEngine.Object.DestroyImmediate(material);
            }
            finally
            {
                AssetDatabase.DeleteAsset(Folder);
            }
            Debug.Log(failures == 0 ? "[SafeFileNameTest] PASS" : $"[SafeFileNameTest] FAIL: {failures}");
            if (Application.isBatchMode) EditorApplication.Exit(failures == 0 ? 0 : 1);
        }

        static bool Creates(string name)
        {
            string path = $"{Folder}/{name}.anim";
            try
            {
                AssetDatabase.CreateAsset(new AnimationClip(), path);
            }
            catch (UnityException)
            {
                return false;
            }
            return AssetDatabase.DeleteAsset(path);
        }

        static void Check(bool ok, string what)
        {
            if (!ok) failures++;
            Debug.Log($"[SafeFileNameTest] {(ok ? "ok   " : "WRONG")} {what}");
        }
    }
}
