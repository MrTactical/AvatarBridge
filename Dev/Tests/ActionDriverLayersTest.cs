#if VRC_SDK_VRCSDK3 && CVR_CCK_EXISTS
using System.Collections.Generic;
using System.Linq;
using ABI.CCK.Components;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using VRC.SDK3.Avatars.Components;
using VRC.SDK3.Avatars.ScriptableObjects;
using VRC.SDK3.Dynamics.PhysBone.Components;
using VRC.SDKBase;

namespace AvatarBridge.Regression
{
    // VRCFury keeps "wear this, take that off", its blink timer and its PIN lock in the Action
    // controller, as layers of nothing but parameter drivers. Action is off by default, so a default
    // conversion lost all of them. Those layers convert either way; anything that poses still waits
    // for the tick.
    //
    // Run: -executeMethod AvatarBridge.Regression.ActionDriverLayersTest.Run
    public static class ActionDriverLayersTest
    {
        const string Dir = "Assets/__ActionDriverLayersTest";
        const string Output = Dir + "/Output";

        [MenuItem("Tools/Avatar Bridge/Dev/Tests/Action layers that only drive parameters")]
        public static void Run()
        {
            int fail = 0;
            int Check(string label, bool ok)
            {
                Debug.Log($"[ActionDriverLayersTest] {(ok ? "ok  " : "WRONG")} {label}");
                return ok ? 0 : 1;
            }

            AssetDatabase.DeleteAsset(Dir);
            AssetDatabase.CreateFolder("Assets", "__ActionDriverLayersTest");
            AssetDatabase.CreateFolder(Dir, "Output");
            var made = new List<GameObject>();
            try
            {
                var off = Convert(made, "off", false, true);
                Log("Action off", off.report);
                string names = string.Join(", ", off.layers.Select(l => l.name));
                var rule = off.layers.FirstOrDefault(l => l.name.Contains("Exclusive Tag"));
                fail += Check($"the outfit rule converts with Action off ({names})", rule != null);
                fail += Check("it stays at weight 0", rule != null && rule.defaultWeight == 0f);
                var tasks = rule == null ? new List<string>() : rule.stateMachine.states
                    .SelectMany(s => s.state.behaviours.OfType<AnimatorDriver>().SelectMany(d => d.EnterTasks
                        .Select(t => $"{s.state.name}: {t.targetName}={t.aValue} {t.targetType}"))).ToList();
                fail += Check($"each outfit switches the other off ({string.Join("; ", tasks)})",
                    tasks.Count == 2 && tasks.Contains("Outfit A: OutfitB=0 Bool") && tasks.Contains("Outfit B: OutfitA=0 Bool"));
                fail += Check($"both outfits keep their menu toggle ({string.Join(", ", off.menu)})",
                    off.menu.Contains("OutfitA") && off.menu.Contains("OutfitB") && off.menu.Contains("SecurityInput"));
                fail += Check("the PIN lock converts too", off.layers.Any(l => l.name.Contains("Security Lock")));
                fail += Check("a number only the PIN lock reads is declared", off.parameters.Any(p => p.TrimStart('#') == "SecurityDigit0"));
                fail += Check("the layer that poses the body still waits for the tick", !off.layers.Any(l => l.name.Contains("Dance")));
                fail += Check("so does one that hands the head over", !off.layers.Any(l => l.name.Contains("Head")));
                fail += Check("GoGo's own stays out", !off.layers.Any(l => l.name.Contains("Stance")));
                fail += Check("nothing only those read is left behind", !off.parameters.Any(p => p.Contains("DanceOn") || p.Contains("Go/")));
                fail += Check("the layers left out are still reported, without the rules",
                    off.report.Entries.Any(e => e.Status == ReportStatus.Warning && e.Subject.Contains("Action layer is NOT being converted")
                                                && e.Detail.Contains("3 layers")));
                bool Still(string bone) => off.report.Entries.Any(e => e.Subject.Contains(bone) && e.Subject.Contains("NO active physics"));
                fail += Check("a chain its own toggle wakes is not called dead", !Still("Tail")
                    && off.report.Entries.Any(e => e.Subject.Contains("\"Tail\" starts with its physics off")));
                fail += Check("one nothing wakes still is", Still("Stub"));
                fail += Check($"the advice counts only what is left out ({off.advice})", off.advice != null && off.advice.Contains("(3 layers)"));
                fail += Check("the native blink took over", off.blinks);
                fail += Check("and the blink timer went with the blink it fed", !off.layers.Any(l => l.name.Contains("Blink"))
                    && !off.parameters.Any(p => p.Contains("Blink")));

                var rules = Convert(made, "rules", false, false);
                Log("only rules", rules.report);
                fail += Check("an Action controller of nothing but rules is not reported as left out",
                    rules.layers.Any(l => l.name.Contains("Exclusive Tag"))
                    && !rules.report.Entries.Any(e => e.Subject.Contains("Action layer is NOT being converted")));

                fail += Check($"and there is no advice about it ({rules.advice})", rules.advice == null);

                var on = Convert(made, "on", true, true);
                Log("Action on", on.report);
                fail += Check("with Action on the rule is there once", on.layers.Count(l => l.name.Contains("Exclusive Tag")) == 1);
                fail += Check("and is not called a feature that cannot be posed",
                    !on.report.Entries.Any(e => e.Subject.Contains("cannot pose") && e.Detail.Contains("Exclusive Tag")));
                fail += Check("the empty states of a rule are not reported as missing motions",
                    !rules.report.Entries.Any(e => e.Subject.Contains("empty motion slot")));
                fail += Check("the dance converts", on.layers.Any(l => l.name.Contains("Dance")));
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
                ? "[ActionDriverLayersTest] PASS: rules convert with Action off, poses do not."
                : $"[ActionDriverLayersTest] FAIL: {fail} case(s) wrong.");
            if (Application.isBatchMode) EditorApplication.Exit(fail == 0 ? 0 : 1);
        }

        static void Log(string which, BridgeReport report)
        {
            foreach (var e in report.Entries.Where(e => e.Category == "Animator"))
                Debug.Log($"[ActionDriverLayersTest]   {which}: {e.Status} {e.Subject}: {e.Detail}");
        }

        static (AnimatorControllerLayer[] layers, List<string> parameters, BridgeReport report, bool blinks,
            List<string> menu, string advice) Convert(
            List<GameObject> made, string tag, bool action, bool withPoses)
        {
            string dir = $"{Dir}/{tag}";
            AssetDatabase.CreateFolder(Dir, tag);
            var (src, _) = FloorAdjusterTest.Humanoid("Action Rules " + tag, made);
            foreach (var n in new[] { "A", "B" })
            {
                var wear = new GameObject("Outfit " + n);
                wear.transform.SetParent(src.transform, false);
                wear.SetActive(false);
            }
            var body = new GameObject("Body");
            body.transform.SetParent(src.transform, false);
            var mesh = new Mesh { vertices = new[] { Vector3.zero, Vector3.up, Vector3.right }, triangles = new[] { 0, 1, 2 } };
            mesh.AddBlendShapeFrame("Blink", 100f, new[] { Vector3.up, Vector3.up, Vector3.up }, null, null);
            AssetDatabase.CreateAsset(mesh, dir + "/body.asset");
            var smr = body.AddComponent<SkinnedMeshRenderer>();
            smr.sharedMesh = mesh;

            AnimationClip Clip(string name, string path, System.Type type, string prop, float value)
            {
                var clip = new AnimationClip { name = name };
                AnimationUtility.SetEditorCurve(clip, new EditorCurveBinding { path = path, type = type, propertyName = prop },
                    AnimationCurve.Constant(0f, 0f, value));
                AssetDatabase.CreateAsset(clip, $"{dir}/{name}.anim");
                return clip;
            }
            void On(AnimatorStateTransition t, params (string p, AnimatorConditionMode mode, float at)[] when)
            {
                t.hasExitTime = when.Length == 0; t.exitTime = 0f; t.duration = 0f; t.canTransitionToSelf = false;
                foreach (var (p, mode, at) in when) t.AddCondition(mode, at, p);
            }
            void Drive(AnimatorState state, params (string p, float value)[] sets)
            {
                var d = state.AddStateMachineBehaviour<VRCAvatarParameterDriver>();
                d.localOnly = true;
                foreach (var (p, value) in sets)
                    d.parameters.Add(new VRC_AvatarParameterDriver.Parameter { name = p, value = value, type = VRC_AvatarParameterDriver.ChangeType.Set });
            }
            AnimatorStateMachine Layer(AnimatorController c, string name)
            {
                c.AddLayer(name);
                return c.layers.Last().stateMachine;
            }
            const AnimatorConditionMode If = AnimatorConditionMode.If, Not = AnimatorConditionMode.IfNot, Eq = AnimatorConditionMode.Equals;

            var fx = AnimatorController.CreateAnimatorControllerAtPath(dir + "/fx.controller");
            foreach (var n in new[] { "OutfitA", "OutfitB", "BlinkTrigger", "Unlocked" }) fx.AddParameter(n, AnimatorControllerParameterType.Bool);
            foreach (var n in new[] { "A", "B" })
            {
                var m = Layer(fx, "Outfit " + n);
                var hide = m.AddState("Off"); hide.motion = Clip("Hide" + n, "Outfit " + n, typeof(GameObject), "m_IsActive", 0f);
                var show = m.AddState("On"); show.motion = Clip("Show" + n, "Outfit " + n, typeof(GameObject), "m_IsActive", 1f);
                On(hide.AddTransition(show), ("Outfit" + n, If, 0)); On(show.AddTransition(hide), ("Outfit" + n, Not, 0));
            }
            var receiver = Layer(fx, "Blink - Receiver");
            var open = receiver.AddState("Open");
            var shut = receiver.AddState("Shut"); shut.motion = Clip("Shut", "Body", typeof(SkinnedMeshRenderer), "blendShape.Blink", 100f);
            On(open.AddTransition(shut), ("BlinkTrigger", If, 0)); On(shut.AddTransition(open), ("BlinkTrigger", Not, 0));

            var act = AnimatorController.CreateAnimatorControllerAtPath(dir + "/action.controller");
            foreach (var n in new[] { "OutfitA", "OutfitB", "BlinkTrigger", "Unlocked", "DanceOn" }) act.AddParameter(n, AnimatorControllerParameterType.Bool);
            foreach (var n in new[] { "SecurityInput", "SecurityDigit0", "BlinkCounter" }) act.AddParameter(n, AnimatorControllerParameterType.Int);
            act.AddParameter("Go/Stance", AnimatorControllerParameterType.Float);

            var tagLayer = Layer(act, "[VF1] Exclusive Tag - outfits");
            tagLayer.AddState("Idle");
            foreach (var (me, other) in new[] { ("A", "B"), ("B", "A") })
            {
                var s = tagLayer.AddState("Outfit " + me);
                On(tagLayer.AddAnyStateTransition(s), ("Outfit" + me, If, 0));
                Drive(s, ("Outfit" + other, 0f));
            }
            // The empty motion VRCFury fills in: a curve on an object that does not exist.
            var filler = Clip("noop", "__vrcf_length", typeof(GameObject), "m_IsActive", 0f);
            var pin = Layer(act, "[VF2] Security Lock");
            var wait = pin.AddState("Entry"); wait.motion = filler;
            var typed = pin.AddState("Input"); Drive(typed, ("SecurityDigit0", 3f));
            var unlocked = pin.AddState("Unlocked"); Drive(unlocked, ("Unlocked", 1f));
            On(wait.AddTransition(typed), ("SecurityInput", Eq, 3)); On(typed.AddTransition(wait), ("SecurityInput", Eq, 0));
            On(wait.AddTransition(unlocked), ("SecurityDigit0", Eq, 3));

            var timer = Layer(act, "[VF3] Blink - Generator");
            var tick = timer.AddState("Trigger 1"); Drive(tick, ("BlinkTrigger", 1f), ("BlinkCounter", 1f));
            var tock = timer.AddState("Trigger 0"); Drive(tock, ("BlinkTrigger", 0f), ("BlinkCounter", 0f));
            On(tick.AddTransition(tock), ("BlinkCounter", Eq, 1)); On(tock.AddTransition(tick), ("BlinkCounter", Eq, 0));

            if (withPoses)
            {
                var dance = Layer(act, "Dance");
                var still = dance.AddState("Idle");
                var move = dance.AddState("Dance"); move.motion = Clip("Dance", "", typeof(Animator), "Spine Front-Back", 0.5f);
                Drive(move, ("OutfitA", 0f));
                On(still.AddTransition(move), ("DanceOn", If, 0)); On(move.AddTransition(still), ("DanceOn", Not, 0));
                var head = Layer(act, "Head hand-off");
                var hold = head.AddState("Hold");
                Drive(hold, ("OutfitB", 0f));
                hold.AddStateMachineBehaviour<VRCAnimatorTrackingControl>().trackingHead = VRC_AnimatorTrackingControl.TrackingType.Animation;
                var gogo = Layer(act, "Stance");
                var stand = gogo.AddState("Stand");
                var sit = gogo.AddState("Sit"); Drive(sit, ("Go/Stance", 1f));
                On(stand.AddTransition(sit), ("Go/Stance", AnimatorConditionMode.Greater, 0.5f));
            }
            // Two chains with every variant off: outfit A switches one of the first on, nothing the second.
            foreach (var n in new[] { "Tail", "Stub" })
            {
                var bone = new GameObject(n).transform;
                bone.SetParent(src.transform, false);
                new GameObject(n + "1").transform.SetParent(bone, false);
                bone.GetChild(0).localPosition = Vector3.back * 0.2f;
                for (int i = 0; i < 2; i++) bone.gameObject.AddComponent<VRCPhysBone>().enabled = false;
            }
            AnimationUtility.SetEditorCurve(AssetDatabase.LoadAssetAtPath<AnimationClip>(dir + "/ShowA.anim"),
                EditorCurveBinding.FloatCurve("Tail", typeof(VRCPhysBone), "m_Enabled"), AnimationCurve.Constant(0f, 0f, 1f));
            AssetDatabase.SaveAssets();

            var expressions = ScriptableObject.CreateInstance<VRCExpressionParameters>();
            expressions.parameters = new[] { "OutfitA", "OutfitB", "Unlocked" }.Select(n => new VRCExpressionParameters.Parameter
                { name = n, valueType = VRCExpressionParameters.ValueType.Bool, saved = true, networkSynced = true })
                .Append(new VRCExpressionParameters.Parameter { name = "SecurityInput", valueType = VRCExpressionParameters.ValueType.Int })
                .ToArray();
            AssetDatabase.CreateAsset(expressions, dir + "/params.asset");
            var menu = ScriptableObject.CreateInstance<VRCExpressionsMenu>();
            foreach (var n in new[] { "OutfitA", "OutfitB" })
                menu.controls.Add(new VRCExpressionsMenu.Control
                {
                    name = n, type = VRCExpressionsMenu.Control.ControlType.Toggle, value = 1f,
                    parameter = new VRCExpressionsMenu.Control.Parameter { name = n },
                });
            menu.controls.Add(new VRCExpressionsMenu.Control
            {
                name = "3", type = VRCExpressionsMenu.Control.ControlType.Button, value = 3f,
                parameter = new VRCExpressionsMenu.Control.Parameter { name = "SecurityInput" },
            });
            AssetDatabase.CreateAsset(menu, dir + "/menu.asset");

            var descriptor = src.GetComponent<VRCAvatarDescriptor>();
            descriptor.customExpressions = true;
            descriptor.expressionParameters = expressions;
            descriptor.expressionsMenu = menu;
            descriptor.customizeAnimationLayers = true;
            VRCAvatarDescriptor.CustomAnimLayer Slot(VRCAvatarDescriptor.AnimLayerType type, AnimatorController c) =>
                new VRCAvatarDescriptor.CustomAnimLayer { type = type, isDefault = c == null, animatorController = c };
            descriptor.baseAnimationLayers = new[]
            {
                Slot(VRCAvatarDescriptor.AnimLayerType.Base, null), Slot(VRCAvatarDescriptor.AnimLayerType.Additive, null),
                Slot(VRCAvatarDescriptor.AnimLayerType.Gesture, null), Slot(VRCAvatarDescriptor.AnimLayerType.Action, act),
                Slot(VRCAvatarDescriptor.AnimLayerType.FX, fx),
            };

            string advice = AvatarAdvisor.Analyse(descriptor, new BridgeSettings { convertActionLayer = action })
                .FirstOrDefault(a => a.Setting.StartsWith("Action"))?.Finding;
            var report = BridgeConverter.Convert(descriptor, new BridgeSettings { outputFolder = Output, convertActionLayer = action });
            var cvr = report.ConvertedRoot.GetComponent<CVRAvatar>();
            made.Add(cvr.gameObject);
            var controller = (AnimatorController) cvr.overrides.runtimeAnimatorController;
            return (controller.layers, controller.parameters.Select(p => p.name).ToList(), report, cvr.useBlinkBlendshapes,
                cvr.avatarSettings.settings.Select(e => e.machineName).ToList(), advice);
        }
    }
}
#endif
