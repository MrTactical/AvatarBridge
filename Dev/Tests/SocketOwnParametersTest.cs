#if CVR_CCK_EXISTS && AVATARBRIDGE_YAPS
using System.Collections.Generic;
using System.Linq;
using ABI.CCK.Components;
using ABI.CCK.Scripts;
using AvatarBridge.Yaps;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace AvatarBridge.Regression
{
    // A socket feeds its depth, and the width of the plug in it, to parameters the author names
    // for other systems. Names in, names out, a name moved between the lists, a parameter that was
    // there first, two sockets sharing a name, and with the copy option on the author's own
    // controller is never written. A plug announces its width at its tip. A depth name with a
    // part of full depth of its own ramps over it, played through a real Animator.
    public static class SocketOwnParametersTest
    {
        const string Folder = "Assets/SocketOwnParametersTest";
        static int failures;
        static readonly List<GameObject> made = new List<GameObject>();

        [MenuItem("Tools/Avatar Bridge/Dev/Tests/Socket parameters of your own")]
        public static void Run()
        {
            failures = 0;
            bool copyWas = YapsNativeBuilder.CopyController;
            try
            {
                if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets", "SocketOwnParametersTest");
                Names();
                Ranges();
                Copies();
                Plug();
                Converted();
            }
            finally
            {
                YapsNativeBuilder.CopyController = copyWas;
                YapsNativeBuilder.Converting = false;
                foreach (var go in made) if (go != null) Object.DestroyImmediate(go);
                AssetDatabase.DeleteAsset(Folder);
                foreach (var n in new[] { "OwnNames", "OwnRanges", "OwnCopy", "OwnOverride", "OwnConverting", "OwnSpent" })
                    AssetDatabase.DeleteAsset(YapsNativeBuilder.OutputRoot + "/" + n);
            }
            Debug.Log(failures == 0 ? "[SocketOwnParametersTest] PASS" : $"[SocketOwnParametersTest] FAIL: {failures}");
            if (Application.isBatchMode) EditorApplication.Exit(failures == 0 ? 0 : 1);
        }

        static void Names()
        {
            YapsNativeBuilder.CopyController = false;
            var (avatar, mine) = Avatar("OwnNames");
            mine.AddParameter("Haptics", AnimatorControllerParameterType.Float);
            var socket = Socket(avatar, "Socket");
            var other = Socket(avatar, "Other");
            socket.depthReach = 0.3f;

            socket.depthParameters.AddRange(new[] { "Bulge/Depth", "#Plap", "Haptics", "Shared" });
            socket.widthParameters.Add("Bulge/Width");
            other.depthParameters.Add("Shared");
            Check(YapsSocketReactions.OwnParametersUnbuilt(socket), "typed names read as not built");
            Debug.Log("[SocketOwnParametersTest] note: " + YapsSocketReactions.BuildOwnParameters(socket));
            YapsSocketReactions.BuildOwnParameters(other);
            Check(!YapsSocketReactions.OwnParametersUnbuilt(socket), "built names read as built");
            Check(new[] { "Bulge/Depth", "#Plap", "Haptics", "Shared", "Bulge/Width" }.All(n =>
                      mine.parameters.Count(p => p.name == n && p.type == AnimatorControllerParameterType.Float) == 1),
                  "the controller has each name once, as a Float");

            var depth = Trigger(socket, "YAPS Depth");
            var width = Trigger(socket, YapsSocketReactions.WidthHostName);
            Check(depth != null && new[] { "Bulge/Depth", "#Plap", "Haptics", "Shared" }.All(n => Writes(depth, n)),
                  "the depth contact writes every depth name");
            Check(width != null && width.allowedTypes.SequenceEqual(new[] { YapsSocketReactions.WidthType })
                  && Writes(width, "Bulge/Width") && width.stayTasks.Count == 1
                  && width.stayTasks[0].updateMethod == CVRAdvancedAvatarSettingsTriggerTaskStay.UpdateMethod.SetFromPointer
                  && width.exitTasks.Count == 1 && width.exitTasks[0].settingValue == 0f,
                  "the width contact reads the plug's pointer, 0 once it leaves");
            Check(width != null && depth != null && width.areaSize == depth.areaSize && width.areaOffset == depth.areaOffset,
                  "both contacts share one box");

            // A full depth edit reaches the width contact too.
            socket.depthReach = 0.5f;
            YapsSocketReactions.BuildOwnParameters(socket);
            width = Trigger(socket, YapsSocketReactions.WidthHostName);
            Check(width != null && Mathf.Abs(width.areaSize.z - 0.5f) < 1e-4f, "the width box follows Full depth");

            // Moved from one list to the other: unbuilt until built, then in one contact only.
            socket.depthParameters.Remove("Bulge/Depth");
            socket.widthParameters.Add("Bulge/Depth");
            Check(YapsSocketReactions.OwnParametersUnbuilt(socket), "a name moved between the lists reads as not built");
            YapsSocketReactions.BuildOwnParameters(socket);
            Check(!Writes(Trigger(socket, "YAPS Depth"), "Bulge/Depth") && Writes(Trigger(socket, YapsSocketReactions.WidthHostName), "Bulge/Depth"),
                  "the moved name is fed by the width contact alone");

            // Names out: added ones leave, the one that was there first and the shared one stay.
            socket.depthParameters.Clear();
            socket.widthParameters.Clear();
            YapsSocketReactions.BuildOwnParameters(socket);
            Check(!mine.parameters.Any(p => p.name == "#Plap" || p.name == "Bulge/Width" || p.name == "Bulge/Depth"),
                  "names YAPS added leave the controller");
            Check(mine.parameters.Any(p => p.name == "Haptics"), "a parameter that was there first stays");
            Check(mine.parameters.Any(p => p.name == "Shared") && Writes(Trigger(other, "YAPS Depth"), "Shared"),
                  "a name another socket lists stays");
            Check(socket.transform.Find("YAPS Depth") == null && socket.transform.Find(YapsSocketReactions.WidthHostName) == null,
                  "no names, no contacts");
            Check(!YapsSocketReactions.OwnParametersUnbuilt(socket), "nothing listed, nothing built");

            // Another build path wires only names this socket's own build recorded.
            var typed = Socket(avatar, "Typed");
            typed.depthParameters.Add("Typed");
            YapsSocketReactions.EnsureDepthChannel(typed, null);
            var host = Trigger(typed, "YAPS Depth");
            Check(host != null && !Writes(host, "Typed"), "a typed name waits for its own build");
        }

        static void Ranges()
        {
            YapsNativeBuilder.CopyController = false;
            var (avatar, mine) = Avatar("OwnRanges");
            var socket = Socket(avatar, "Socket");
            socket.depthReach = 0.3f;
            socket.depthParameters.AddRange(new[] { "#Bulge", "#Plap" });
            socket.depthParameterRanges.AddRange(new[] { new Vector2(0.5f, 0.75f), new Vector2(0f, 1f) });
            Debug.Log("[SocketOwnParametersTest] note: " + YapsSocketReactions.BuildOwnParameters(socket));
            string depthName = YapsSocketReactions.Parameter(socket);
            var depth = Trigger(socket, "YAPS Depth");
            Check(Writes(depth, "#Plap") && !Writes(depth, "#Bulge") && Writes(depth, depthName),
                  "a full-range name rides the contact, a ranged one the synced depth");
            string layerName = YapsSocketReactions.AnimationsLayerName(socket);
            Check(mine.layers.Any(l => l.name == layerName), "a ranged name builds the animations layer");

            // Played, not read off the asset: the ramp must drive the parameter, clamped.
            var animator = avatar.GetComponent<Animator>();
            foreach (var (d, want) in new[] { (0f, 0f), (0.4f, 0f), (0.625f, 0.5f), (0.75f, 1f), (0.95f, 1f) })
            {
                animator.Rebind();
                animator.SetFloat(depthName, d);
                animator.Update(0.02f);
                animator.Update(0.02f);
                float got = animator.GetFloat("#Bulge");
                Check(Mathf.Abs(got - want) < 0.02f, $"depth {d:0.00}: #Bulge plays {got:0.000}, wants {want:0.00}");
            }

            // The range moved: the layer follows. Taken back to all of full depth: back on the contact.
            socket.depthParameterRanges[0] = new Vector2(0f, 0.5f);
            YapsSocketReactions.BuildOwnParameters(socket);
            animator.Rebind();
            animator.SetFloat(depthName, 0.25f);
            animator.Update(0.02f);
            animator.Update(0.02f);
            Check(Mathf.Abs(animator.GetFloat("#Bulge") - 0.5f) < 0.02f, $"a moved range is rebuilt ({animator.GetFloat("#Bulge"):0.000} at 0.25)");
            socket.depthParameterRanges[0] = new Vector2(0f, 1f);
            YapsSocketReactions.BuildOwnParameters(socket);
            Check(Writes(Trigger(socket, "YAPS Depth"), "#Bulge"), "all of full depth again: back on the contact");
            Check(!mine.layers.Any(l => l.name == layerName), "and the layer goes with nothing left to ramp");

            // An author's clip on the same layer keeps its own range.
            var clipSocket = Socket(avatar, "Clips");
            var clip = new AnimationClip { name = "Author" };
            AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve("", typeof(Animator), "#Clip"),
                AnimationCurve.Constant(0f, 1f / 60f, 1f));
            AssetDatabase.CreateAsset(clip, Folder + "/Author.anim");
            mine.AddParameter("#Clip", AnimatorControllerParameterType.Float);
            clipSocket.depthAnimations.Add(new YapsSocket.DepthAnimation { clip = clip, startsAt = 0.2f, fadeOver = 0.4f });
            YapsSocketReactions.BuildAnimations(clipSocket);
            animator.Rebind();
            animator.SetFloat(YapsSocketReactions.Parameter(clipSocket), 0.4f);
            animator.Update(0.02f);
            animator.Update(0.02f);
            Check(Mathf.Abs(animator.GetFloat("#Clip") - 0.5f) < 0.02f, $"an author's clip plays over its range ({animator.GetFloat("#Clip"):0.000} at 0.40)");

            // A socket from before ranges existed has names and no ranges.
            var old = Socket(avatar, "Old");
            old.depthParameters.Add("#Old");
            YapsSocketReactions.BuildOwnParameters(old);
            Check(Writes(Trigger(old, "YAPS Depth"), "#Old"), "a name with no range rides the contact");

            // Two holes ranging one name, and a third listing it over all of full depth: each drives
            // it, not only the layer that comes last.
            var holes = new[] { Socket(avatar, "HoleA"), Socket(avatar, "HoleB"), Socket(avatar, "HoleC") };
            for (int i = 0; i < holes.Length; i++)
            {
                holes[i].depthReach = 0.3f;
                holes[i].depthParameters.Add("#Shared");
                if (i < 2) holes[i].depthParameterRanges.Add(new Vector2(0f, 0.6f));
                YapsSocketReactions.BuildOwnParameters(holes[i]);
            }
            Check(!Writes(Trigger(holes[2], "YAPS Depth"), "#Shared"), "a name ranged on another socket leaves this one's contact");
            foreach (var (hole, d, want) in new[] { (holes[0], 0.3f, 0.5f), (holes[1], 0.3f, 0.5f), (holes[2], 0.5f, 0.5f), (holes[0], 0.9f, 1f) })
            {
                animator.Rebind();
                foreach (var h in holes) animator.SetFloat(YapsSocketReactions.Parameter(h), h == hole ? d : 0f);
                animator.Update(0.02f);
                animator.Update(0.02f);
                float got = animator.GetFloat("#Shared");
                Check(Mathf.Abs(got - want) < 0.02f, $"{hole.name} at {d:0.00}: shared #Shared plays {got:0.000}, wants {want:0.00}");
            }

            // Ranges taken back off both: every socket writes it from its contact again.
            holes[0].depthParameterRanges[0] = holes[1].depthParameterRanges[0] = new Vector2(0f, 1f);
            YapsSocketReactions.BuildOwnParameters(holes[1]);
            Check(holes.All(h => Writes(Trigger(h, "YAPS Depth"), "#Shared")), "no range left on any socket: back on every contact");
        }

        static void Copies()
        {
            YapsNativeBuilder.CopyController = true;

            // A plain controller, copied by a socket's own rebuild, not only by Build.
            var (avatar, mine) = Avatar("OwnCopy");
            var animator = avatar.GetComponent<Animator>();
            var socket = Socket(avatar, "Socket");
            socket.depthParameters.Add("Bulge/Depth");
            YapsSocketReactions.BuildOwnParameters(socket);
            var copy = avatar.avatarSettings.baseController as AnimatorController;
            Check(copy != null && copy != mine && AssetDatabase.GetAssetPath(copy).StartsWith(YapsNativeBuilder.OutputRoot + "/OwnCopy/"),
                  "the base controller is copied");
            Check(animator.runtimeAnimatorController == copy, "the Animator runs the copy");
            Check(copy != null && copy.parameters.Any(p => p.name == "Bulge/Depth") && mine.parameters.Length == 0,
                  "the copy is written, your own is untouched");
            Check(YapsNativeBuilder.CopyBaseController(avatar) == null, "a second build copies nothing");

            // An override controller as the base: both copied, the original under it untouched.
            var (wrapped, under) = Avatar("OwnOverride");
            var overrides = new AnimatorOverrideController(under);
            AssetDatabase.CreateAsset(overrides, Folder + "/OwnOverride.overrideController");
            wrapped.avatarSettings.baseController = overrides;
            wrapped.GetComponent<Animator>().runtimeAnimatorController = overrides;
            var s2 = Socket(wrapped, "Socket");
            s2.depthParameters.Add("Bulge/Depth");
            YapsSocketReactions.BuildOwnParameters(s2);
            var copied = wrapped.avatarSettings.baseController as AnimatorOverrideController;
            var copiedUnder = copied != null ? copied.runtimeAnimatorController as AnimatorController : null;
            Check(copied != null && copied != overrides && copiedUnder != null && copiedUnder != under,
                  "an override base is copied with the controller under it");
            Check(under.parameters.Length == 0 && copiedUnder != null && copiedUnder.parameters.Any(p => p.name == "Bulge/Depth"),
                  "the controller under your override is untouched");
            Check(wrapped.GetComponent<Animator>().runtimeAnimatorController == copied, "the Animator runs the copied override");

            // A conversion's output is already a copy.
            var (converted, output) = Avatar("OwnConverting");
            YapsNativeBuilder.Converting = true;
            Check(YapsNativeBuilder.CopyBaseController(converted) == null && converted.avatarSettings.baseController == output,
                  "a conversion is never copied");
            YapsNativeBuilder.Converting = false;
            YapsNativeBuilder.CopyController = false;
        }

        // A plug announces its width, the widest across, at its tip.
        static void Plug()
        {
            var plug = new GameObject("Plug");
            made.Add(plug);
            var markers = YapsNativeBuilder.AnnouncePlug(plug.transform, null, null, 0.2f, 0.02f);
            var pointer = markers.GetComponentsInChildren<CVRPointer>(true).FirstOrDefault(p => p.type == YapsSocketReactions.WidthType);
            Check(pointer != null && Mathf.Abs(pointer.value - 0.04f) < 1e-5f
                  && Mathf.Abs(pointer.transform.localPosition.z - 0.2f) < 1e-4f,
                  $"the plug's tip carries its width ({(pointer != null ? pointer.value : -1f)})");
            var quiet = YapsNativeBuilder.AnnouncePlug(new GameObject("Quiet").transform, null, null, 0.2f, 0.02f, pointers: false);
            made.Add(quiet.transform.parent.gameObject);
            Check(!quiet.GetComponentsInChildren<CVRPointer>(true).Any(), "pointers off, no width pointer");
        }

        // Converting with the author's depth animations shown to others: only a socket whose depth
        // some animation reads costs sync bits, and only that one is reported.
        static void Converted()
        {
            var (avatar, mine) = Avatar("OwnSpent");
            foreach (var n in new[] { "Read", "Unread" }) mine.AddParameter(n, AnimatorControllerParameterType.Float);
            mine.CreateBlendTreeInController("Bulge", out var tree);
            tree.blendParameter = "Read";
            tree.AddChild(new AnimationClip()); tree.AddChild(new AnimationClip());
            var report = new BridgeReport();
            var ctx = new BridgeContext
            {
                Target = avatar.gameObject, CvrAvatar = avatar, MergedController = mine, Report = report,
                Settings = new BridgeSettings { syncSocketDepthForOthers = true },
            };
            var specs = new Dictionary<Transform, YapsSocketRebuilder.Spec>();
            foreach (var (name, depth) in new[] { ("Mouth", "Read"), ("Left Hand", "Unread"), ("Right Hand", null) })
            {
                var spec = new YapsSocketRebuilder.Spec { Root = Socket(avatar, name).transform };
                if (depth != null) spec.DepthParams.Add(depth);
                specs[spec.Root] = spec;
            }
            YapsSocketRebuilder.Finish(ctx, specs);
            var built = specs.Keys.ToDictionary(t => t.name, t => t.GetComponent<YapsSocket>().builtParameter);
            Check(!built["Mouth"].StartsWith("#") && tree.blendParameter == built["Mouth"], $"a depth an animation reads syncs ({built["Mouth"]})");
            Check(built["Left Hand"].StartsWith("#") && built["Right Hand"].StartsWith("#"),
                  $"a depth nothing reads stays local ({built["Left Hand"]}, {built["Right Hand"]})");
            var kept = report.Entries.FirstOrDefault(e => e.Subject.Contains("depth reactions"))?.Subject;
            Check(kept == "Kept the depth reactions on 1 socket", $"only that one is reported ({kept})");
        }

        static (CVRAvatar, AnimatorController) Avatar(string name)
        {
            var mine = AnimatorController.CreateAnimatorControllerAtPath($"{Folder}/{name}.controller");
            var root = new GameObject(name);
            made.Add(root);
            root.AddComponent<Animator>().runtimeAnimatorController = mine;
            var avatar = root.AddComponent<CVRAvatar>();
            avatar.avatarSettings = new CVRAdvancedAvatarSettings
                { baseController = mine, settings = new List<CVRAdvancedSettingsEntry>(), initialized = true };
            return (avatar, mine);
        }

        static YapsSocket Socket(CVRAvatar avatar, string name)
        {
            var holder = new GameObject(name);
            holder.transform.SetParent(avatar.transform, false);
            return holder.AddComponent<YapsSocket>();
        }

        static CVRAdvancedAvatarSettingsTrigger Trigger(YapsSocket socket, string host) =>
            socket.transform.Find(host)?.GetComponent<CVRAdvancedAvatarSettingsTrigger>();

        static bool Writes(CVRAdvancedAvatarSettingsTrigger t, string name) =>
            t != null && t.stayTasks.Any(s => s.settingName == name);

        static void Check(bool ok, string what)
        {
            if (!ok) failures++;
            Debug.Log($"[SocketOwnParametersTest] {(ok ? "ok   " : "WRONG")} {what}");
        }
    }
}
#endif
