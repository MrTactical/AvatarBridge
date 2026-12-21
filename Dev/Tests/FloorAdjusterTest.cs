#if VRC_SDK_VRCSDK3 && CVR_CCK_EXISTS
using System.Collections.Generic;
using System.Linq;
using ABI.CCK.Components;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using VRC.SDK3.Avatars.Components;

// Stand-ins named as Floor Adjuster's components, which the converter reads by type name.
// With the plugin installed the test uses its real components instead, and the bake really
// moves and scales; without it the bake changes nothing, so the by-scale case scales the
// source by hand the way the plugin would and the cases that need the bake are skipped.
namespace Narazaka.VRChat.FloorAdjuster
{
    public class SkeletalFloorAdjuster : MonoBehaviour, VRC.SDKBase.IEditorOnly { }
    public class FloorAdjuster : MonoBehaviour, VRC.SDKBase.IEditorOnly
    {
        public float Height;
        public Transform Hips;
    }
}

namespace AvatarBridge.Regression
{
    // "Apply Floor Adjuster": on, the converted body is moved by the adjuster's shift and the
    // humanoid rig rebuilt to it, and a rebind does not put it back; off, nothing moves.
    //
    // Run: -executeMethod AvatarBridge.Regression.FloorAdjusterTest.Run
    public static class FloorAdjusterTest
    {
        const string Output = "Assets/FloorAdjusterTestOutput";
        static int failures;

        [MenuItem("Tools/Avatar Bridge/Dev/Tests/Floor Adjuster moves the converted body")]
        public static void Run()
        {
            failures = 0;
            var made = new List<GameObject>();
            try
            {
                // No Floor Adjuster: nothing reported, nothing moved.
                {
                    var (src, hips) = Humanoid("Floor Test None", made);
                    var (report, cvr) = Convert(src, true, made);
                    Check(!report.Entries.Any(e => e.Category == "Floor Adjuster"), "no Floor Adjuster, no Floor Adjuster entry");
                    Check(Near(HipsY(cvr), 1f), $"and the hips stay ({HipsY(cvr):0.###})");
                }

                Debug.Log(RealPlugin ? "[FloorAdjusterTest] with the real Floor Adjuster plugin"
                    : "[FloorAdjusterTest] with stand-ins: the by-scale-off cases need the real plugin and are skipped");
                if (RealPlugin && WithModularAvatar == null)
                    Debug.Log("[FloorAdjusterTest] no Modular Avatar: the by-scale-off cases are skipped");

                // By skeleton, off: the avatar stands where the model puts it.
                {
                    var (src, hips) = Humanoid("Floor Test Off", made);
                    Floor(src, -0.2f);
                    var (report, cvr) = Convert(src, false, made);
                    Check(report.Entries.Any(e => e.Category == "Floor Adjuster" && e.Status == ReportStatus.Skipped),
                        "off: reported as found and left off");
                    Check(Near(HipsY(cvr), 1f), $"off: the hips stay ({HipsY(cvr):0.###})");
                    var view = cvr.GetComponent<CVRAvatar>().viewPosition;
                    Check(Near(view.y, 1.6f), $"off: the viewpoint stays ({view.y:0.###})");
                }

                // By skeleton, on: 20 cm up, the rig and the viewpoint with it.
                {
                    var (src, hips) = Humanoid("Floor Test Skeleton", made);
                    Floor(src, -0.2f);
                    var (report, cvr) = Convert(src, true, made);
                    Check(report.Entries.Any(e => e.Category == "Floor Adjuster" && e.Status == ReportStatus.Converted),
                        "on: reported as applied: " + Entries(report));
                    Check(Near(HipsY(cvr), 1.2f), $"on: the hips are 20 cm up ({HipsY(cvr):0.###})");
                    var animator = cvr.GetComponent<Animator>();
                    var armature = Skeleton(animator, "Armature");
                    Check(Near(armature.position.y, 0.2f), $"the rig records the moved armature ({armature.position.y:0.###})");
                    animator.Rebind();
                    Check(Near(HipsY(cvr), 1.2f), $"a rebind keeps the move ({HipsY(cvr):0.###})");
                    var view = cvr.GetComponent<CVRAvatar>().viewPosition;
                    Check(Near(view.y, 1.8f), $"the viewpoint moved with it ({view.y:0.###})");
                }

                // By scale, on: the bake scales the armature and un-scales the hips; the rig takes both.
                {
                    var (src, hips) = Humanoid("Floor Test Scale", made);
                    var armature = hips.parent;
                    ByScale(armature, hips);
                    if (!RealPlugin)
                    {
                        armature.localScale = Vector3.one * 1.25f;
                        hips.localScale = Vector3.one * 0.8f;
                    }
                    var (report, cvr) = Convert(src, true, made);
                    Check(report.Entries.Any(e => e.Category == "Floor Adjuster" && e.Status == ReportStatus.Converted),
                        "by scale: reported as applied: " + Entries(report));
                    var animator = cvr.GetComponent<Animator>();
                    var a = Skeleton(animator, "Armature");
                    var h = Skeleton(animator, "Hips");
                    Check(Near(a.scale.x, 1.25f) && Near(h.scale.x, 0.8f),
                        $"the rig records the armature at {a.scale.x:0.###} and the hips at {h.scale.x:0.###}");
                    Check(Near(HipsY(cvr), 1.25f), $"the hips stand at the scaled height ({HipsY(cvr):0.###})");
                    if (RealPlugin)
                    {
                        var view = cvr.GetComponent<CVRAvatar>().viewPosition;
                        Check(Near(view.y, 1.85f), $"by scale: the viewpoint moved with it ({view.y:0.###})");
                    }
                }

                // By scale, off, on a Modular Avatar avatar: the bake runs for MA and scales the
                // armature anyway; it is put back.
                if (RealPlugin && WithModularAvatar != null)
                {
                    var (src, hips) = Humanoid("Floor Test Scale Off", made);
                    src.AddComponent(WithModularAvatar);
                    ByScale(hips.parent, hips);
                    var (report, cvr) = Convert(src, false, made);
                    var armature = cvr.transform.Find("Armature");
                    Check(Near(armature.localScale.x, 1f), $"by scale, off: the armature's scale is put back ({armature.localScale.x:0.###})");
                    Check(Near(HipsY(cvr), 1f), $"by scale, off: the hips stay ({HipsY(cvr):0.###})");
                    var view = cvr.GetComponent<CVRAvatar>().viewPosition;
                    Check(Near(view.y, 1.6f), $"by scale, off: the viewpoint stays ({view.y:0.###})");
                }

                // By scale, off, no humanoid rig: the scale needs no rig, so it is put back all the same.
                if (RealPlugin && WithModularAvatar != null)
                {
                    var (src, hips) = Humanoid("Floor Test Scale Generic", made);
                    src.AddComponent(WithModularAvatar);
                    src.GetComponent<Animator>().avatar = null;
                    // Without a rig or a mesh every bone counts as unused and is pruned.
                    var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    Object.DestroyImmediate(cube.GetComponent<Collider>());
                    cube.transform.SetParent(hips, false);
                    ByScale(hips.parent, hips);
                    var (report, cvr) = Convert(src, false, made);
                    var armature = cvr.transform.Find("Armature");
                    Check(armature != null, "no humanoid rig, off: the copy keeps its armature: "
                        + string.Join(", ", cvr.GetComponentsInChildren<Transform>(true).Take(6).Select(t => t.name)) + " / " + Entries(report));
                    if (armature != null) Check(Near(armature.localScale.x, 1f), $"no humanoid rig, off: the armature's scale is put back ({armature.localScale.x:0.###})");
                }
            }
            catch (System.Exception e)
            {
                failures++;
                Debug.LogException(e);
            }
            finally
            {
                foreach (var go in made) if (go != null) Object.DestroyImmediate(go);
                AssetDatabase.DeleteAsset(Output);
            }
            Debug.Log(failures == 0 ? "[FloorAdjusterTest] PASS" : $"[FloorAdjusterTest] FAIL: {failures}");
            if (Application.isBatchMode) EditorApplication.Exit(failures == 0 ? 0 : 1);
        }

        // The window's toggle, pressed: shown only for an avatar with a Floor Adjuster, it writes
        // the setting, flips the notice and the window settles. The window saves its settings to
        // the user's EditorPrefs, so they are put back after.
        //
        // Run: -executeMethod AvatarBridge.Regression.FloorAdjusterTest.RunUi
        [MenuItem("Tools/Avatar Bridge/Dev/Tests/Floor Adjuster toggle in the window")]
        public static void RunUi()
        {
            failures = 0;
            var made = new List<GameObject>();
            string key = CvrSetup.SettingsPrefsKey;
            bool had = EditorPrefs.HasKey(key);
            string saved = EditorPrefs.GetString(key);
            UiOffscreenProbe.Mounted mounted = null;
            try
            {
                var type = typeof(AvatarBridgeWindow);
                var avatarField = type.GetField("avatar", UiOffscreenProbe.Any);
                var settingsField = type.GetField("settings", UiOffscreenProbe.Any);
                UiOffscreenProbe.Mounted Open(GameObject src) => UiOffscreenProbe.Mount(type, 520, 2600, false, w =>
                {
                    avatarField.SetValue(w, src.GetComponent<VRCAvatarDescriptor>());
                    ((BridgeSettings)settingsField.GetValue(w)).applyFloorAdjuster = false;
                });

                var (plain, _) = Humanoid("Floor UI None", made);
                mounted = Open(plain);
                mounted.Pump();
                Check(Toggle(mounted) == null, "no Floor Adjuster, no toggle");
                mounted.Dispose();

                var (src, _) = Humanoid("Floor UI", made);
                Floor(src, -0.2f);
                mounted = Open(src);
                mounted.Pump();
                var toggle = Toggle(mounted);
                Check(toggle != null && !toggle.value, "the toggle shows, off");
                Check(Notice(mounted, "found and off"), "with the off notice");
                UiOffscreenProbe.ShotIfAsked(mounted, 520, 2600, "floor-adjuster-off");
                if (toggle != null)
                {
                    toggle.value = true;
                    mounted.Pump(6);
                    var settings = (BridgeSettings)settingsField.GetValue(mounted.Window);
                    Check(settings.applyFloorAdjuster, "ticking it sets the option");
                    var after = Toggle(mounted);
                    Check(after != null && after.value, "the rebuilt toggle shows it on");
                    Check(Notice(mounted, "will be applied"), "and the notice says it will be applied");
                    UiOffscreenProbe.ShotIfAsked(mounted, 520, 2600, "floor-adjuster-on");
                    if (after != null)
                    {
                        mounted.Pump(20);
                        Check(after.panel != null, "the window settles after the press");
                    }
                }
            }
            catch (System.Exception e)
            {
                failures++;
                Debug.LogException(e);
            }
            finally
            {
                mounted?.Dispose();
                foreach (var go in made) if (go != null) Object.DestroyImmediate(go);
                if (had) EditorPrefs.SetString(key, saved);
                else EditorPrefs.DeleteKey(key);
            }
            Debug.Log(failures == 0 ? "[FloorAdjusterTest] PASS" : $"[FloorAdjusterTest] FAIL: {failures}");
            if (Application.isBatchMode) EditorApplication.Exit(failures == 0 ? 0 : 1);
        }

        static UnityEngine.UIElements.Toggle Toggle(UiOffscreenProbe.Mounted m) =>
            m.Content.Query<UnityEngine.UIElements.Toggle>().ToList().FirstOrDefault(t => t.label == "Apply Floor Adjuster");

        static bool Notice(UiOffscreenProbe.Mounted m, string text) =>
            m.Content.Query<UnityEngine.UIElements.Label>().ToList().Any(l => l.text != null && l.text.Contains(text));

        static (BridgeReport, GameObject) Convert(GameObject src, bool apply, List<GameObject> made)
        {
            var settings = new BridgeSettings { outputFolder = Output, applyFloorAdjuster = apply };
            var report = BridgeConverter.Convert(src.GetComponent<VRCAvatarDescriptor>(), settings);
            var cvr = Object.FindObjectsOfType<CVRAvatar>(true).Select(c => c.gameObject)
                .First(g => g.name == src.name + " (ChilloutVR)");
            made.Add(cvr);
            return (report, cvr);
        }

        static void Floor(GameObject src, float y)
        {
            var floor = new GameObject("FloorAdjuster");
            floor.transform.SetParent(src.transform, false);
            floor.transform.localPosition = new Vector3(0, y, 0);
            floor.AddComponent(Type("SkeletalFloorAdjuster"));
        }

        // Height 0.25 over hips 1 m above the armature: the plugin scales by 1.25.
        static void ByScale(Transform armature, Transform hips)
        {
            var adjuster = armature.gameObject.AddComponent(Type("FloorAdjuster"));
            adjuster.GetType().GetField("Hips").SetValue(adjuster, hips);
            adjuster.GetType().GetField("Height").SetValue(adjuster, 0.25f);
        }

        // The plugin's own component when it is installed, else the stand-in in this file.
        static System.Type Type(string name)
        {
            var full = "Narazaka.VRChat.FloorAdjuster." + name;
            return System.AppDomain.CurrentDomain.GetAssemblies()
                .Where(a => a != typeof(FloorAdjusterTest).Assembly)
                .Select(a => a.GetType(full)).FirstOrDefault(t => t != null)
                ?? typeof(FloorAdjusterTest).Assembly.GetType(full);
        }

        // Any MA component makes the bake run with the option off; this one does nothing alone.
        static System.Type WithModularAvatar => System.AppDomain.CurrentDomain.GetAssemblies()
            .Select(a => a.GetType("nadena.dev.modular_avatar.core.ModularAvatarParameters")).FirstOrDefault(t => t != null);

        static bool RealPlugin => Type("FloorAdjuster").Assembly != typeof(FloorAdjusterTest).Assembly;

        // Fifteen required bones and a chest, rig built from the hierarchy as it stands.
        internal static (GameObject, Transform) Humanoid(string name, List<GameObject> made)
        {
            var root = new GameObject(name);
            made.Add(root);
            Transform B(string n, Transform parent, float x, float y)
            {
                var t = new GameObject(n).transform;
                t.SetParent(parent, false);
                t.localPosition = new Vector3(x, y, 0);
                return t;
            }
            var armature = B("Armature", root.transform, 0, 0);
            var hips = B("Hips", armature, 0, 1f);
            var spine = B("Spine", hips, 0, 0.1f);
            var chest = B("Chest", spine, 0, 0.15f);
            var neck = B("Neck", chest, 0, 0.2f);
            var head = B("Head", neck, 0, 0.1f);
            var map = new Dictionary<string, Transform>
            {
                ["Hips"] = hips, ["Spine"] = spine, ["Chest"] = chest, ["Neck"] = neck, ["Head"] = head,
            };
            foreach (var (side, sx) in new[] { ("Left", 1f), ("Right", -1f) })
            {
                var upperArm = B(side + "UpperArm", chest, 0.2f * sx, 0.15f);
                var lowerArm = B(side + "LowerArm", upperArm, 0.25f * sx, 0);
                var hand = B(side + "Hand", lowerArm, 0.25f * sx, 0);
                var upperLeg = B(side + "UpperLeg", hips, 0.1f * sx, -0.05f);
                var lowerLeg = B(side + "LowerLeg", upperLeg, 0, -0.45f);
                var foot = B(side + "Foot", lowerLeg, 0, -0.45f);
                foreach (var t in new[] { upperArm, lowerArm, hand, upperLeg, lowerLeg, foot }) map[t.name] = t;
            }
            var description = new HumanDescription
            {
                human = map.Select(kv => new HumanBone
                {
                    humanName = HumanName(kv.Key), boneName = kv.Value.name, limit = new HumanLimit { useDefaultValues = true },
                }).ToArray(),
                skeleton = root.GetComponentsInChildren<Transform>(true).Select(t => new SkeletonBone
                    { name = t.name, position = t.localPosition, rotation = t.localRotation, scale = t.localScale }).ToArray(),
                upperArmTwist = 0.5f, lowerArmTwist = 0.5f, upperLegTwist = 0.5f, lowerLegTwist = 0.5f,
                armStretch = 0.05f, legStretch = 0.05f,
            };
            var rig = AvatarBuilder.BuildHumanAvatar(root, description);
            rig.name = name + " Rig";
            var animator = root.AddComponent<Animator>();
            animator.avatar = rig;
            var descriptor = root.AddComponent<VRCAvatarDescriptor>();
            descriptor.ViewPosition = new Vector3(0, 1.6f, 0.05f);
            // The SDK's inspector fills these; one added by script has none.
            descriptor.baseAnimationLayers = new VRCAvatarDescriptor.CustomAnimLayer[0];
            descriptor.specialAnimationLayers = new VRCAvatarDescriptor.CustomAnimLayer[0];
            return (root, hips);
        }

        // HumanTrait spells them with spaces: "Left Upper Arm".
        static string HumanName(string bone) =>
            HumanTrait.BoneName.First(n => n.Replace(" ", "") == bone);

        static SkeletonBone Skeleton(Animator animator, string name) =>
            animator.avatar.humanDescription.skeleton.First(b => b.name == name);

        static float HipsY(GameObject cvr)
        {
            var animator = cvr.GetComponent<Animator>();
            return cvr.transform.InverseTransformPoint(animator.GetBoneTransform(HumanBodyBones.Hips).position).y;
        }

        static string Entries(BridgeReport r) => string.Join(" / ", r.Entries
            .Where(e => e.Category == "Floor Adjuster" || e.Category == "Humanoid rig" || e.Category == "Modular Avatar").Select(e => $"{e.Status} {e.Subject}"));

        static bool Near(float a, float b) => Mathf.Abs(a - b) < 0.005f;

        static void Check(bool ok, string what)
        {
            if (!ok) failures++;
            Debug.Log($"[FloorAdjusterTest] {(ok ? "ok   " : "WRONG")} {what}");
        }
    }
}
#endif
