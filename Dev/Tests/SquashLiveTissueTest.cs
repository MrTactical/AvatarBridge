#if CVR_CCK_EXISTS && AVATARBRIDGE_YAPS
using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace AvatarBridge.Regression
{
    // Live Tissue off builds the squash alone, on puts the parts on the jelly, and off again
    // takes them off. A converted avatar's prefab, unpacked into the open scene, never saved.
    // The build writes into the avatar's output folder and controllers: back that folder up
    // before the run and put it back after.
    //   -executeMethod AvatarBridge.Regression.SquashLiveTissueTest.Run -abPrefab <path>
    public static class SquashLiveTissueTest
    {
        public static void Run()
        {
            int fail = 0;
            int Check(string label, bool ok)
            {
                Debug.Log($"[SquashLiveTissueTest] {(ok ? "ok  " : "WRONG")} {label}");
                return ok ? 0 : 1;
            }
            var args = Environment.GetCommandLineArgs();
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(args[Array.IndexOf(args, "-abPrefab") + 1]);
            var generated = GeneratedFiles.Snapshot();
            GameObject made = null;
            try
            {
                made = (GameObject) PrefabUtility.InstantiatePrefab(prefab);
                PrefabUtility.UnpackPrefabInstance(made, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                var root = made.transform;
                var s = YapsSquash.Ensure(root);
                int Jellied() => root.GetComponentsInChildren<Transform>(true).Count(t => t.name.StartsWith(YapsJelly.Worn + " "));
                // Every squash shader declares the jelly's properties; only the role compiles its code in.
                bool NoJellyShader() => YapsSquash.Materials(root).All(m => (YapsShaderPatcher.RolesOf(m.shader) & YapsShaderPatcher.Roles.Jelly) == 0);
                Debug.Log($"[SquashLiveTissueTest] as converted: {Jellied()} part(s) on the jelly, switch {s.liveTissue}");

                s.liveTissue = false;
                if (Jellied() > 0)
                    fail += Check("a build still on the jelly with the switch off asks for a rebuild",
                        YapsSquash.Status(root, out _).Contains("Live tissue is off"));
                YapsSquash.Build(root, out bool built);
                fail += Check("off: the squash builds", built && YapsSquash.Has(root));
                fail += Check($"off: no part on the jelly ({Jellied()})", Jellied() == 0);
                fail += Check("off: no squash material carries the jelly", NoJellyShader());
                fail += Check($"off: up to date after the build ({YapsSquash.Status(root, out _)})", YapsSquash.Status(root, out _).StartsWith("Up to date"));

                s.liveTissue = true;
                fail += Check("turning it on asks for a rebuild", YapsSquash.Status(root, out _).StartsWith("Needs a rebuild"));
                YapsSquash.Build(root, out built);
                fail += Check($"on: parts on the jelly ({Jellied()})", built && Jellied() > 0);

                s.liveTissue = false;
                fail += Check("turning it off asks for a rebuild", YapsSquash.Status(root, out _).Contains("Live tissue is off"));
                YapsSquash.Build(root, out built);
                fail += Check($"off again: taken off the jelly ({Jellied()})", built && Jellied() == 0 && NoJellyShader());
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                fail++;
            }
            finally
            {
                if (made != null) UnityEngine.Object.DestroyImmediate(made);
                GeneratedFiles.DeleteNew(generated);
                Debug.Log(fail == 0 ? "[SquashLiveTissueTest] PASS" : $"[SquashLiveTissueTest] FAIL ({fail})");
            }
        }
    }
}
#endif
