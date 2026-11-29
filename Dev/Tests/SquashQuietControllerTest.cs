#if CVR_CCK_EXISTS && AVATARBRIDGE_YAPS
using System;
using AvatarBridge.Yaps;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace AvatarBridge.Regression
{
    // A controller whose transitions name a parameter it lacks makes Unity log an error each time
    // it is built. Reading the avatar's clips built it, so the squash inspector logged the whole
    // list again on every redraw. The clips must all still be found, through an override too.
    //   -executeMethod AvatarBridge.Regression.SquashQuietControllerTest.Run
    public static class SquashQuietControllerTest
    {
        [MenuItem("Tools/Avatar Bridge/Dev/Tests/Squash reads a broken controller quietly")]
        public static void Run()
        {
            const string dir = "Assets/SquashQuietControllerTest";
            int errors = 0;
            void Count(string text, string _, LogType type)
            {
                if (type == LogType.Error && text.Contains("does not exist")) errors++;
            }
            var root = new GameObject("SquashQuietControllerTest");
            bool ok = false;
            try
            {
                AssetDatabase.CreateFolder("Assets", "SquashQuietControllerTest");
                var controller = AnimatorController.CreateAnimatorControllerAtPath(dir + "/Broken.controller");
                var a = new AnimationClip { name = "A" };
                var b = new AnimationClip { name = "B" };
                var swapped = new AnimationClip { name = "Swapped" };
                foreach (var clip in new[] { a, b, swapped }) AssetDatabase.AddObjectToAsset(clip, controller);
                var tree = new BlendTree { name = "Tree" };
                AssetDatabase.AddObjectToAsset(tree, controller);
                tree.AddChild(b);
                var machine = controller.layers[0].stateMachine;
                var from = machine.AddState("From");
                from.motion = a;
                var to = machine.AddStateMachine("Inner").AddState("To");
                to.motion = tree;
                controller.AddParameter("Gone", AnimatorControllerParameterType.Bool);
                from.AddTransition(to).AddCondition(AnimatorConditionMode.If, 0f, "Gone");
                controller.parameters = new AnimatorControllerParameter[0];
                var over = new AnimatorOverrideController(controller);
                over[a] = swapped;
                AssetDatabase.CreateAsset(over, dir + "/Over.overrideController");
                AssetDatabase.SaveAssets();
                root.AddComponent<Animator>().runtimeAnimatorController = over;
                var child = new GameObject("Child");
                child.transform.SetParent(root.transform);
                child.AddComponent<Animator>().runtimeAnimatorController = controller;

                // Changed since last built, as the jelly's build changes it: the next read rebuilds.
                controller.AddParameter("Told", AnimatorControllerParameterType.Float);
                Application.logMessageReceived += Count;
                var clips = YapsSwapFollow.RunnableClips(root.transform);
                Application.logMessageReceived -= Count;
                bool all = clips.Contains(a) && clips.Contains(b) && clips.Contains(swapped);
                ok = errors == 0 && all;
                Debug.Log($"[SquashQuietControllerTest] {(errors == 0 ? "ok  " : "WRONG")} {errors} errors logged reading the clips");
                Debug.Log($"[SquashQuietControllerTest] {(all ? "ok  " : "WRONG")} found {clips.Count} clips: {string.Join(", ", clips.ConvertAll(c => c.name))}");
            }
            catch (Exception e)
            {
                Debug.Log($"[SquashQuietControllerTest] WRONG threw {e}");
            }
            finally
            {
                Application.logMessageReceived -= Count;
                UnityEngine.Object.DestroyImmediate(root);
                AssetDatabase.DeleteAsset(dir);
                Debug.Log(ok ? "[SquashQuietControllerTest] PASS" : "[SquashQuietControllerTest] FAIL");
            }
        }
    }
}
#endif
