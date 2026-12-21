#if VRC_SDK_VRCSDK3 && CVR_CCK_EXISTS
using System.Collections.Generic;
using System.Linq;
using ABI.CCK.Components;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using VRC.SDK3.Avatars.Components;
using VRC.SDK3.Avatars.ScriptableObjects;

namespace AvatarBridge.Regression
{
    // A gesture layer whose fist state is a blend tree: what the tree moves must go back
    // when the hand opens. Built like a real hand layer (AnyState per gesture, a bool picking
    // a second fist tree), converted, then played on the controller ChilloutVR ships.
    //
    // Run: -executeMethod AvatarBridge.Regression.GestureTreeRestoreTest.Run
    public static class GestureTreeRestoreTest
    {
        const string Dir = "Assets/__GestureTreeRestoreTest";
        const string Output = Dir + "/Output";

        [MenuItem("Tools/Avatar Bridge/Dev/Tests/Gesture fist trees put things back")]
        public static void Run()
        {
            int fail = 0;
            int Check(string label, bool ok)
            {
                Debug.Log($"[GestureTreeRestoreTest] {(ok ? "ok  " : "WRONG")} {label}");
                return ok ? 0 : 1;
            }

            AssetDatabase.DeleteAsset(Dir);
            AssetDatabase.CreateFolder("Assets", "__GestureTreeRestoreTest");
            AssetDatabase.CreateFolder(Dir, "Output");
            var made = new List<GameObject>();
            try
            {
                var (src, _) = FloorAdjusterTest.Humanoid("Gesture Tree Test", made);
                var head = src.GetComponentsInChildren<Transform>(true).First(t => t.name == "Head");
                var tongue = new GameObject("Bigtongue");
                tongue.transform.SetParent(head, false);
                tongue.SetActive(false);
                var body = new GameObject("Body");
                body.transform.SetParent(src.transform, false);
                var mesh = new Mesh { vertices = new[] { Vector3.zero, Vector3.up, Vector3.right }, triangles = new[] { 0, 1, 2 } };
                var deltas = new[] { Vector3.up, Vector3.up, Vector3.up };
                foreach (var shape in new[] { "TongueOut", "Smile", "Wink", "Frown" })
                {
                    mesh.AddBlendShapeFrame(shape, 100f, deltas, null, null);
                }
                AssetDatabase.CreateAsset(mesh, Dir + "/body.asset");
                var smr = body.AddComponent<SkinnedMeshRenderer>();
                smr.sharedMesh = mesh;

                var fx = AnimatorController.CreateAnimatorControllerAtPath(Dir + "/fx.controller");
                fx.AddParameter("GestureLeft", AnimatorControllerParameterType.Int);
                fx.AddParameter("GestureRight", AnimatorControllerParameterType.Int);
                fx.AddParameter("GestureRightWeight", AnimatorControllerParameterType.Float);
                fx.AddParameter("BTongue", AnimatorControllerParameterType.Bool);
                var layers = fx.layers;
                layers[0].name = "Right Hand";
                fx.layers = layers;
                var machine = fx.layers[0].stateMachine;

                AnimationClip Clip(string name, params (string path, System.Type type, string prop, float value)[] curves)
                {
                    var clip = new AnimationClip { name = name };
                    foreach (var (path, type, prop, value) in curves)
                    {
                        AnimationUtility.SetEditorCurve(clip, new EditorCurveBinding { path = path, type = type, propertyName = prop },
                            AnimationCurve.Constant(0f, 0f, value));
                    }
                    AssetDatabase.CreateAsset(clip, $"{Dir}/{name}.anim");
                    return clip;
                }
                var smrType = typeof(SkinnedMeshRenderer);
                string tonguePath = AnimationUtility.CalculateTransformPath(tongue.transform, src.transform);
                var neutral = Clip("Neutral", ("Body", smrType, "blendShape.Smile", 0f));
                var smile = Clip("Smile", ("Body", smrType, "blendShape.Smile", 100f));
                var wink = Clip("Wink", ("Body", smrType, "blendShape.Wink", 100f));
                var frown = Clip("Frown", ("Body", smrType, "blendShape.Frown", 100f));
                var tongueHalf = Clip("TongueHalf", (tonguePath, typeof(GameObject), "m_IsActive", 1f),
                    ("Body", smrType, "blendShape.TongueOut", 40f));
                var tongueFull = Clip("TongueFull", (tonguePath, typeof(GameObject), "m_IsActive", 1f),
                    ("Body", smrType, "blendShape.TongueOut", 100f));

                BlendTree Tree(string name, params (Motion motion, float threshold)[] kids)
                {
                    var tree = new BlendTree
                    {
                        name = name, blendType = BlendTreeType.Simple1D, blendParameter = "GestureRightWeight",
                        useAutomaticThresholds = false,
                    };
                    AssetDatabase.AddObjectToAsset(tree, fx);
                    tree.children = kids.Select(k => new ChildMotion { motion = k.motion, threshold = k.threshold, timeScale = 1f }).ToArray();
                    return tree;
                }
                AnimatorState State(string name, Motion motion)
                {
                    var state = machine.AddState(name);
                    state.motion = motion;
                    state.writeDefaultValues = true;
                    return state;
                }
                var idle = State("Idle", neutral);
                var fist = State("Fist", Tree("Fist", (neutral, 0f), (smile, 0.5f), (smile, 1f)));
                var fistTongue = State("Fist - BigTongue", Tree("Fist - BigTongue", (neutral, 0f), (tongueHalf, 0.2f), (tongueFull, 1f)));
                var open = State("Open", wink);
                var point = State("Point", frown);
                var peace = State("Peace", smile);
                var gun = State("Gun", neutral);
                var rock = State("RockNRoll", wink);
                var thumbs = State("Thumbs up", frown);
                machine.defaultState = idle;

                void Any(AnimatorState to, bool self, float duration, params (string p, AnimatorConditionMode mode, float threshold)[] conditions)
                {
                    var t = machine.AddAnyStateTransition(to);
                    t.canTransitionToSelf = self;
                    t.duration = duration;
                    t.hasExitTime = false;
                    foreach (var (p, mode, threshold) in conditions) t.AddCondition(mode, threshold, p);
                }
                const AnimatorConditionMode Eq = AnimatorConditionMode.Equals, NotEq = AnimatorConditionMode.NotEqual;
                Any(rock, true, 0.25f, ("GestureRight", Eq, 5));
                Any(peace, true, 0.25f, ("GestureRight", Eq, 4));
                Any(idle, false, 0.1f, ("GestureRight", Eq, 0));
                Any(gun, true, 0.25f, ("GestureRight", Eq, 6));
                Any(point, true, 0.25f, ("GestureRight", Eq, 3));
                Any(fist, true, 0.25f, ("GestureRight", Eq, 1), ("BTongue", AnimatorConditionMode.IfNot, 0));
                Any(open, true, 0.25f, ("GestureRight", Eq, 2));
                Any(thumbs, true, 0.25f, ("GestureRight", Eq, 7), ("GestureLeft", NotEq, 7));
                Any(fistTongue, true, 0.25f, ("GestureRight", Eq, 1), ("BTongue", AnimatorConditionMode.If, 0));
                Any(idle, false, 0f, ("GestureLeft", Eq, 7), ("GestureRight", Eq, 7));
                AssetDatabase.SaveAssets();

                var expressions = ScriptableObject.CreateInstance<VRCExpressionParameters>();
                expressions.parameters = new[]
                {
                    new VRCExpressionParameters.Parameter
                        { name = "BTongue", valueType = VRCExpressionParameters.ValueType.Bool, saved = true, networkSynced = true },
                };
                AssetDatabase.CreateAsset(expressions, Dir + "/params.asset");
                var menu = ScriptableObject.CreateInstance<VRCExpressionsMenu>();
                menu.controls.Add(new VRCExpressionsMenu.Control
                {
                    name = "Big Tongue", type = VRCExpressionsMenu.Control.ControlType.Toggle,
                    parameter = new VRCExpressionsMenu.Control.Parameter { name = "BTongue" }, value = 1f,
                });
                AssetDatabase.CreateAsset(menu, Dir + "/menu.asset");

                var descriptor = src.GetComponent<VRCAvatarDescriptor>();
                descriptor.customExpressions = true;
                descriptor.expressionParameters = expressions;
                descriptor.expressionsMenu = menu;
                descriptor.customizeAnimationLayers = true;
                descriptor.baseAnimationLayers = new[]
                {
                    new VRCAvatarDescriptor.CustomAnimLayer { type = VRCAvatarDescriptor.AnimLayerType.Base, isDefault = true },
                    new VRCAvatarDescriptor.CustomAnimLayer { type = VRCAvatarDescriptor.AnimLayerType.Additive, isDefault = true },
                    new VRCAvatarDescriptor.CustomAnimLayer { type = VRCAvatarDescriptor.AnimLayerType.Gesture, isDefault = true },
                    new VRCAvatarDescriptor.CustomAnimLayer { type = VRCAvatarDescriptor.AnimLayerType.Action, isDefault = true },
                    new VRCAvatarDescriptor.CustomAnimLayer
                        { type = VRCAvatarDescriptor.AnimLayerType.FX, isDefault = false, animatorController = fx },
                };

                var report = BridgeConverter.Convert(descriptor, new BridgeSettings { outputFolder = Output });
                foreach (var e in report.Entries.Where(e => e.Category == "Animator" || e.Subject.Contains("Hand")))
                {
                    Debug.Log($"[GestureTreeRestoreTest]   {e.Status} [{e.Category}] {e.Subject}: {e.Detail}");
                }
                var cvr = Object.FindObjectsOfType<CVRAvatar>(true).First(c => c.gameObject.name == src.name + " (ChilloutVR)");
                made.Add(cvr.gameObject);
                var copyTongue = cvr.transform.GetComponentsInChildren<Transform>(true).First(t => t.name == "Bigtongue").gameObject;
                var copyBody = cvr.transform.Find("Body").GetComponent<SkinnedMeshRenderer>();

                var animator = cvr.GetComponent<Animator>();
                animator.runtimeAnimatorController = cvr.overrides;
                animator.Rebind();
                animator.Update(0f);
                string weight = animator.parameters.Any(p => p.name == "#GestureRightWeight") ? "#GestureRightWeight" : "GestureRightWeight";
                // ChilloutVR's gesture float (-1 open, 0 to 1 fist, 4 point, 5 peace); the weight feed's
                // driver only runs in play mode, so set by hand.
                void Hand(float gesture, float squeeze, bool bigTongue)
                {
                    animator.SetBool("BTongue", bigTongue);
                    animator.SetFloat("GestureRight", gesture);
                    animator.SetFloat(weight, squeeze);
                    for (int i = 0; i < 30; i++) animator.Update(0.05f);
                }
                string Read() => $"object {(copyTongue.activeSelf ? "shown" : "hidden")}, TongueOut {copyBody.GetBlendShapeWeight(0):0}";
                bool In() => !copyTongue.activeSelf && copyBody.GetBlendShapeWeight(0) < 0.5f;

                Hand(0f, 0f, true);
                fail += Check($"at rest the tongue is in ({Read()})", In());
                Hand(1f, 1f, true);
                fail += Check($"a full fist with Big Tongue on sticks it out ({Read()})", copyTongue.activeSelf && copyBody.GetBlendShapeWeight(0) > 99f);
                Hand(0f, 0f, true);
                fail += Check($"opening to neutral puts it back ({Read()})", In());
                Hand(0.6f, 0.6f, true);
                Hand(-1f, 1f, true);
                fail += Check($"a fist straight to an open hand puts it back ({Read()})", In());
                Hand(1f, 1f, true);
                Hand(1f, 1f, false);
                fail += Check($"Big Tongue off while holding the fist puts it back ({Read()})", In());
                Hand(1f, 1f, true);
                Hand(5f, 1f, true);
                fail += Check($"a fist straight to a peace sign puts it back ({Read()})", In());
                Hand(1f, 1f, true);
                Hand(0.05f, 0.05f, true);
                fail += Check($"a fist relaxed to a light grip puts it back ({Read()})", In());
                // The other way round: a pose another state set must not linger inside the fist tree.
                Hand(4f, 1f, false);
                fail += Check($"pointing frowns ({copyBody.GetBlendShapeWeight(3):0})", copyBody.GetBlendShapeWeight(3) > 99f);
                Hand(1f, 1f, false);
                fail += Check($"a fist after pointing drops the frown ({copyBody.GetBlendShapeWeight(3):0})", copyBody.GetBlendShapeWeight(3) < 0.5f);
                var fallback = report.Entries.FirstOrDefault(e => e.Subject.Contains("can still fall back"));
                fail += Check($"nothing in the hand layer is left to fall back ({fallback?.Detail})",
                    fallback == null || !fallback.Detail.Contains("Right Hand"));

            }
            catch (System.Exception e)
            {
                fail++;
                Debug.LogException(e);
            }
            finally
            {
                foreach (var go in made) if (go != null) Object.DestroyImmediate(go);
                AssetDatabase.DeleteAsset(Dir);
            }

            Debug.Log(fail == 0
                ? "[GestureTreeRestoreTest] PASS: what a gesture tree moves goes back when the hand changes."
                : $"[GestureTreeRestoreTest] FAIL: {fail} case(s) wrong.");
            if (Application.isBatchMode) EditorApplication.Exit(fail == 0 ? 0 : 1);
        }
    }
}
#endif
