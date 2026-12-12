// Shapes on a mesh the shader cannot open: a depth trigger drives them
// instead. The depth syncs, since the client runs this contact on the
// wearer's machine only.
#if CVR_CCK_EXISTS
using System.Collections.Generic;
using System.Linq;
using ABI.CCK.Components;
using AvatarBridge.Yaps;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace AvatarBridge
{
    public static class YapsSocketReactions
    {
        const string HostName = "YAPS Depth";
        public const string WidthHostName = "YAPS Width";

        // A YAPS plug's tip, carrying its width as the pointer's value. Its own
        // type: the TPS width pointer sits at the base, so it only reaches a
        // socket's box once the plug is all the way in.
        public const string WidthType = "YAPS_Pen_Width";

        // The plug tips a socket answers to. VRCFury's variants included.
        static readonly string[] TipTypes =
        {
            "TPS_Pen_Penetrating", "TPS_Pen_Penetrating_SelfNotOnHips",
            "SPSLL_Pen_Penetrating", "SPSLL_Pen_Penetrating_SelfNotOnHips",
        };

        // When no plug on the avatar says how long a plug is, this deep is 1.
        public const float DefaultReach = 0.25f;

        // Synced, and named after the bone. No '#', no spaces: CVR takes
        // neither.
        public static string Parameter(YapsSocket socket) => ParameterFor(Unique(socket));
        internal static string ParameterFor(string socketName) => "YAPS/" + Machine(socketName) + "/Depth";

        public static string LegacyParameter(YapsSocket socket) => LegacyParameterFor(socket.name);
        internal static string LegacyParameterFor(string socketName) => "#YAPS/" + Sanitise(socketName) + "/Depth";

        public static string LayerName(YapsSocket socket) => "YAPS " + Unique(socket) + " reactions";

        public static string AnimationsLayerName(YapsSocket socket) => "YAPS " + Unique(socket) + " animations";

        // The label, " 2" and on for later sockets sharing it (the converter's
        // numbering), or two sockets on one bone share one layer.
        static string Unique(YapsSocket socket)
        {
            string label = YapsToggles.LabelFor(socket);
            if (socket == null) return label;
            var avatar = socket.GetComponentInParent<CVRAvatar>(true);
            var top = avatar != null ? avatar.transform : socket.transform.root;
            int earlier = top.GetComponentsInChildren<YapsSocket>(true).TakeWhile(s => s != socket)
                .Count(s => YapsToggles.LabelFor(s) == label);
            return earlier == 0 ? label : label + " " + (earlier + 1);
        }

        // Always 1: the weight each clip's tree gets in the animations layer's
        // direct tree. Local, since every client already agrees on 1.
        public const string One = "#YAPS/One";

        // The uploaded controller and its CCK base, or why there are none.
        static List<AnimatorController> Targets(YapsSocket socket, out Animator animator, out CVRAvatar avatar,
                                                out string failure)
        {
            avatar = socket.GetComponentInParent<CVRAvatar>(true);
            // The avatar's own Animator, whose controllers the layer goes into: the nearest one
            // up can be an accessory's, and clips pathed from there bind nothing.
            animator = avatar != null ? avatar.GetComponent<Animator>() : null;
            failure = null;
            if (avatar == null || animator == null)
            {
                failure = $"✗ {socket.name}: it needs a CVRAvatar and an Animator above the socket";
                return null;
            }
            // Every writer comes through here, the inspector's own rebuilds included.
            if (YapsNativeBuilder.CopyBaseController(avatar)?.StartsWith("✗") == true)
            {
                failure = $"✗ {socket.name}: the option to build into a copy is on, and the copy failed";
                return null;
            }
            var controllers = YapsOwner.Targets(avatar)
                .Where(c => !string.IsNullOrEmpty(AssetDatabase.GetAssetPath(c))).ToList();
            if (controllers.Count == 0)
            {
                // Targets leaves the CCK's own controller out, which is not the same as none.
                failure = CvrSetup.SharedController(YapsOwner.Shipped(avatar))
                    ? $"✗ {socket.name}: the avatar runs the CCK's own controller, which YAPS never writes into: set a copy " +
                      "of it as the avatar's Base Controller and create its own from that in Advanced Avatar Settings"
                    : $"✗ {socket.name}: the avatar has no animator controller on disk to put the layer in";
                return null;
            }
            return controllers;
        }

        // Has the animations layer been built: it is in a controller.
        public static bool AnimationsExist(YapsSocket socket)
        {
            if (socket == null) return false;
            string layerName = AnimationsLayerName(socket);
            return Controllers(socket).Any(c => c.layers.Any(l => l.name == layerName
                || (!string.IsNullOrEmpty(socket.builtAnimations) && l.name == socket.builtAnimations)));
        }

        // The author's clips by the same synced depth: a direct tree of 1D
        // trees, empty at start to the clip at start + fade, so each keeps its
        // range. Write defaults on, so bindings rest with no plug in (hence
        // "animate what nothing else does"). Its own layer: shader-opened
        // shapes build no reactions layer, but clips need the animator.
        public static string BuildAnimations(YapsSocket socket)
        {
            if (socket == null) return null;
            var clips = socket.depthAnimations.Where(a => a != null && a.clip != null)
                .Select(a => (clip: a.clip, from: a.startsAt, fade: a.fadeOver)).ToList();
            int authored = clips.Count;
            var ranged = Ranged(socket);
            if (clips.Count + ranged.Count == 0 && !AnimationsExist(socket)) return null;
            var controllers = Targets(socket, out _, out var avatar, out string failure);
            if (controllers == null) return failure;

            string layerName = AnimationsLayerName(socket);
            string parameter = Parameter(socket);
            AnimationClip empty = null;
            if (clips.Count + ranged.Count > 0)
            {
                string dir = YapsNativeBuilder.OutputRoot + "/" + Sanitise(avatar.name);
                YapsNativeBuilder.EnsureFolderPublic(dir);
                string emptyPath = dir + "/YAPS Empty.anim";
                empty = AssetDatabase.LoadAssetAtPath<AnimationClip>(emptyPath);
                if (empty == null)
                {
                    empty = new AnimationClip { name = "YAPS Empty" };
                    AssetDatabase.CreateAsset(empty, emptyPath);
                }
                foreach (var r in ranged) clips.Add((Setter(dir, r.name), r.from, r.to - r.from));
            }

            // A layer's trees and machine belong to one controller asset, so
            // each controller gets its own.
            foreach (var controller in controllers)
            {
                var layers = controller.layers.ToList();
                int existing = layers.FindIndex(l => l.name == layerName);
                if (existing < 0 && !string.IsNullOrEmpty(socket.builtAnimations) && socket.builtAnimations != layerName)
                    existing = layers.FindIndex(l => l.name == socket.builtAnimations);
                var old = existing >= 0 ? YapsOwner.Embedded(controller, new[] { layers[existing].stateMachine }) : null;

                // Every clip removed: the layer goes, and the parameters with it
                // once nothing else reads them.
                if (clips.Count == 0)
                {
                    if (existing >= 0) layers.RemoveAt(existing);
                    controller.layers = layers.ToArray();
                    YapsOwner.DropUnreached(controller, old);
                    foreach (string name in new[] { One, parameter })
                    {
                        var p = controller.parameters.FirstOrDefault(x => x.name == name);
                        if (p != null && !YapsRemover.ParameterUsed(controller, name)) controller.RemoveParameter(p);
                    }
                    EditorUtility.SetDirty(controller);
                    continue;
                }

                if (!controller.parameters.Any(p => p.name == parameter))
                    controller.AddParameter(parameter, AnimatorControllerParameterType.Float);
                if (!controller.parameters.Any(p => p.name == One))
                    controller.AddParameter(new AnimatorControllerParameter
                        { name = One, type = AnimatorControllerParameterType.Float, defaultFloat = 1f });

                var direct = new BlendTree
                {
                    name = layerName, blendType = BlendTreeType.Direct, hideFlags = HideFlags.HideInHierarchy,
                };
                foreach (var a in clips)
                {
                    float from = Mathf.Clamp(a.from, 0f, 0.99f);
                    float to = Mathf.Min(1f, from + Mathf.Max(0.01f, a.fade));
                    var ramp = new BlendTree
                    {
                        name = a.clip.name, blendType = BlendTreeType.Simple1D, blendParameter = parameter,
                        useAutomaticThresholds = false, hideFlags = HideFlags.HideInHierarchy,
                    };
                    ramp.AddChild(empty, from);
                    ramp.AddChild(a.clip, to);
                    direct.AddChild(ramp);
                }
                var children = direct.children;
                for (int i = 0; i < children.Length; i++) children[i].directBlendParameter = One;
                direct.children = children;

                var machine = new AnimatorStateMachine { name = layerName, hideFlags = HideFlags.HideInHierarchy };
                var state = machine.AddState("Depth");
                state.writeDefaultValues = true;
                state.motion = direct;
                machine.defaultState = state;
                var layer = new AnimatorControllerLayer { name = layerName, defaultWeight = 1f, stateMachine = machine };
                if (existing >= 0) layers[existing] = layer; else layers.Add(layer);
                controller.layers = layers.ToArray();
                AnimatorAssetSaver.EmbedLayer(layer, controller);
                YapsOwner.DropUnreached(controller, old);
                EditorUtility.SetDirty(controller);
            }

            if (clips.Count == 0)
            {
                Undo.RecordObject(socket, "YAPS socket animations");
                socket.builtAnimations = "";
                // Clear ran first and kept the contact for this layer, which
                // was still reading its parameter then.
                string host = DropUnreadHost(socket, controllers);
                AssetDatabase.SaveAssets();
                return $"✓ {socket.name}: no depth animations left, layer \"{layerName}\" taken out" +
                       (host != null ? ", and " + host : "");
            }
            // After the layer is replaced, so a name only its old self read
            // is not kept.
            var also = AlsoRead(socket, parameter, controllers);
            EnsureTrigger(socket, parameter, also);
            if (socket.builtAnimations != layerName)
            {
                Undo.RecordObject(socket, "YAPS socket animations");
                socket.builtAnimations = layerName;
                EditorUtility.SetDirty(socket);
            }
            AssetDatabase.SaveAssets();
            string what = string.Join(" and ", new[]
            {
                authored > 0 ? BridgeElements.Count(authored, "depth animation", "depth animations") : null,
                ranged.Count > 0 ? string.Join(", ", ranged.Select(r => $"{r.name} over {r.from:0.00} to {r.to:0.00}")) : null,
            }.Where(x => x != null));
            return $"✓ {socket.name}: {what} in layer \"{layerName}\", driven by the " +
                   $"synced parameter {parameter}, depth 1 at {ReachOf(socket):0.00} m in" + AlsoNote(also);
        }

        // A built depth name with a part of full depth of its own. The contact
        // cannot clamp, so the animations layer ramps it from 0 to 1 the way it
        // ramps a clip, and the contact leaves it alone.
        // All of full depth too when another socket ranges the name: its layer
        // drives the parameter by curve, which a contact's write loses to.
        internal static List<(string name, float from, float to)> Ranged(YapsSocket socket)
        {
            var list = new List<(string, float, float)>();
            foreach (string name in Own(socket.builtDepthParameters))
            {
                var (from, to) = RangeOf(socket, name);
                if (Part(from, to) || Siblings(socket).Any(s => Own(s.builtDepthParameters).Contains(name)
                                                              && Part(RangeOf(s, name).from, RangeOf(s, name).to)))
                    list.Add((name, from, to));
            }
            return list;
        }

        static (float from, float to) RangeOf(YapsSocket socket, string name)
        {
            int i = socket.depthParameters.FindIndex(n => n?.Trim() == name);
            if (i < 0 || i >= socket.depthParameterRanges.Count) return (0f, 1f);
            var r = socket.depthParameterRanges[i];
            float from = Mathf.Clamp(r.x, 0f, 0.99f);
            return (from, Mathf.Clamp(r.y, from + 0.01f, 1f));
        }

        static bool Part(float from, float to) => from > 0.001f || to < 0.999f;

        static IEnumerable<YapsSocket> Siblings(YapsSocket socket)
        {
            var avatar = socket.GetComponentInParent<CVRAvatar>(true);
            var top = avatar != null ? avatar.transform : socket.transform.root;
            return top.GetComponentsInChildren<YapsSocket>(true).Where(s => s != socket);
        }

        static bool sharing;

        // The depth names the contact writes itself.
        static List<string> OnContact(YapsSocket socket) =>
            Own(socket.builtDepthParameters).Except(Ranged(socket).Select(r => r.name)).ToList();

        // A clip holding one animator parameter at 1, which the layer's ramp scales.
        static AnimationClip Setter(string dir, string name)
        {
            string path = dir + "/YAPS Set " + Sanitise(name).Replace("/", "_") + ".anim";
            var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
            var binding = EditorCurveBinding.FloatCurve("", typeof(Animator), name);
            if (clip != null && AnimationUtility.GetEditorCurve(clip, binding) != null) return clip;
            if (clip == null)
            {
                clip = new AnimationClip { name = "YAPS Set " + name };
                AssetDatabase.CreateAsset(clip, path);
            }
            AnimationUtility.SetEditorCurve(clip, binding, AnimationCurve.Constant(0f, 1f / 60f, 1f));
            return clip;
        }

        // Sync tally for the report. Past the cap the client drops the
        // parameter and only the wearer sees the shapes.
        static string SyncRoom(CVRAvatar avatar)
        {
            if (avatar == null) return "";
            try
            {
                // (current overrides, after autogeneration): two totals, not
                // halves. The CCK gates on the second, less clip-driven floats,
                // which it counts and the client never syncs.
                var usage = avatar.GetParameterSyncUsage();
                int used = usage.Item2;
                if (avatar.avatarSettings?.baseController is AnimatorController based)
                    used -= 32 * CvrParameterNames.CurveDriven(based)
                        .Count(n => !n.StartsWith("#") && !CvrParameterNames.Core.Contains(n));
                if (used >= 3200)
                    return $"; ⚠ THE AVATAR IS AT THE 3200-BIT SYNC CAP ({used}), so ChilloutVR will not register this " +
                           "parameter and only the wearer will see the shapes: free some bits and build again";
                if (used > 3100)
                    return $"; ⚠ {used} of 3200 sync bits used, so there is barely room for it";
                return $"; {used} of 3200 sync bits used";
            }
            catch
            {
                return "";
            }
        }

        // A YAPS depth parameter by shape, whoever wrote it: this build's
        // synced form, the local one older builds used, or a hand edit of
        // either.
        public static bool IsDepthName(string name) =>
            !string.IsNullOrEmpty(name)
            && (name.StartsWith("YAPS/", System.StringComparison.Ordinal) || name.StartsWith("#YAPS/", System.StringComparison.Ordinal))
            && name.EndsWith("/Depth", System.StringComparison.Ordinal);

        // A parameter-safe name: letters, digits, dash and underscore.
        static string Machine(string s)
        {
            string clean = System.Text.RegularExpressions.Regex.Replace(s ?? "", "[^A-Za-z0-9_-]+", "");
            return string.IsNullOrEmpty(clean) ? "Socket" : clean;
        }

        // How far in counts as depth 1, in metres. A contact cannot know a
        // visiting plug's length, so this stands in for it.
        public static float ReachOf(YapsSocket socket)
        {
            if (socket == null) return DefaultReach;
            if (socket.depthReach > 0f) return socket.depthReach;
            var avatar = socket.GetComponentInParent<CVRAvatar>(true);
            var top = avatar != null ? avatar.transform : socket.transform.root;
            float longest = LongestPlugOn(top);
            return longest > 0f ? longest : DefaultReach;
        }

        // The longest baked plug under an object, hidden ones included, in
        // metres; 0 when there is none.
        public static float LongestPlugOn(Transform top)
        {
            float longest = 0f;
            if (top == null) return 0f;
            foreach (var r in top.GetComponentsInChildren<Renderer>(true))
            {
                foreach (var m in r.sharedMaterials)
                {
                    if (m == null || !m.HasProperty("_YAPS_Bake") || m.GetTexture("_YAPS_Bake") == null || !m.HasProperty("_YAPS_Length")) continue;
                    // A socket's own mesh carries a bake too, with the deform off and a power.
                    if (m.HasProperty("_YAPS_SocketPower") && m.GetFloat("_YAPS_SocketPower") > 0f
                        && m.HasProperty("_YAPS_Enabled") && m.GetFloat("_YAPS_Enabled") <= 0f) continue;
                    longest = Mathf.Max(longest, YapsNativeBuilder.WorldLength(r, m));
                }
            }
            return longest;
        }

        // The trigger's box, in the socket's frame: from the socket plane
        // to the reach behind it, the reach wide. In the socket's own units:
        // the game scales the box with the object, so metres on a scaled
        // avatar put depth 1 at reach x scale.
        public static void TriggerBox(YapsSocket socket, out Vector3 offset, out Vector3 size)
        {
            float reach = ReachOf(socket);
            float wide = Mathf.Max(reach, 0.15f);
            var t = socket.transform;
            var unit = new Vector3(Metres(t, Vector3.right), Metres(t, Vector3.up), Metres(t, Vector3.forward));
            offset = new Vector3(0f, 0f, -reach * 0.5f / unit.z);
            size = new Vector3(wide / unit.x, wide / unit.y, reach / unit.z);
        }

        // World length of one local unit along an axis.
        public static float Metres(Transform t, Vector3 axis) => Mathf.Max(t.TransformVector(axis).magnitude, 1e-6f);

        // The controllers a socket's avatar plays: the uploaded one and its
        // base, and the animator's own, where older builds wrote.
        static List<AnimatorController> Controllers(YapsSocket socket)
        {
            var avatar = socket.GetComponentInParent<CVRAvatar>(true);
            var animator = socket.GetComponentInParent<Animator>(true);
            var list = YapsOwner.Targets(avatar);
            // Through any override: it wraps a controller rather than being one.
            var own = animator != null ? BridgeContext.Underlying(animator.runtimeAnimatorController) : null;
            if (own != null && !list.Contains(own)) list.Add(own);
            return list;
        }

        // Has Build run for this socket: its layer is in a controller.
        public static bool Exists(YapsSocket socket)
        {
            if (socket == null) return false;
            string layerName = LayerName(socket);
            return Controllers(socket).Any(c => c.layers.Any(l => l.name == layerName || (!string.IsNullOrEmpty(socket.builtLayer) && l.name == socket.builtLayer)));
        }

        // Null when the socket has nothing to react with. Strength lives in
        // the clips: a partial layer weight creeps to full in game. With no
        // shapes left the layer goes, and the parameter and contact too unless
        // something still reads them (a converted avatar's depth animations).
        public static string Clear(YapsSocket socket)
        {
            if (socket == null) return null;
            var controllers = Targets(socket, out _, out _, out _);
            var host = socket.transform.Find(HostName);
            if (controllers == null) return null;

            bool played = socket.depthAnimations.Any(a => a != null && a.clip != null);
            var names = NamesOf(socket, host);
            var done = new List<string>();
            foreach (var controller in controllers)
            {
                string layerName = LayerName(socket);
                var layers = controller.layers.ToList();
                int at = layers.FindIndex(l => l.name == layerName);
                if (at < 0 && !string.IsNullOrEmpty(socket.builtLayer))
                {
                    layerName = socket.builtLayer;
                    at = layers.FindIndex(l => l.name == layerName);
                }
                if (at >= 0)
                {
                    var old = YapsOwner.Embedded(controller, new[] { layers[at].stateMachine });
                    layers.RemoveAt(at);
                    controller.layers = layers.ToArray();
                    YapsOwner.DropUnreached(controller, old);
                    EditorUtility.SetDirty(controller);
                    string line = $"layer \"{layerName}\" taken out";
                    if (!done.Contains(line)) done.Add(line);
                }
                if (played) continue;
                foreach (string parameter in names.Except(Own(socket.builtDepthParameters)))
                {
                    if (YapsRemover.ParameterUsed(controller, parameter)) continue;
                    var p = controller.parameters.FirstOrDefault(x => x.name == parameter);
                    if (p != null)
                    {
                        controller.RemoveParameter(p);
                        EditorUtility.SetDirty(controller);
                        if (!done.Contains("its depth parameter")) done.Add("its depth parameter");
                    }
                }
            }
            // The contact only once no controller still reads anything it writes.
            if (!played)
            {
                string contact = DropUnreadHost(socket, controllers);
                if (contact != null) done.Add(contact);
            }
            if (!string.IsNullOrEmpty(socket.builtLayer) || !string.IsNullOrEmpty(socket.builtParameter))
            {
                Undo.RecordObject(socket, "YAPS socket reactions");
                socket.builtLayer = "";
                socket.builtParameter = "";
                EditorUtility.SetDirty(socket);
            }
            if (done.Count == 0) return null;
            AssetDatabase.SaveAssets();
            return string.Join(", ", done);
        }

        // This build's, the last build's and the trigger's names: a converted
        // trigger writes the converter's name ("#" or numbered), which the
        // author's layers read. Never another socket's current name: swapped
        // sockets kept both contacts writing both parameters.
        static List<string> NamesOf(YapsSocket socket, Transform host)
        {
            var avatar = socket.GetComponentInParent<CVRAvatar>(true);
            var top = avatar != null ? avatar.transform : socket.transform.root;
            var others = new HashSet<string>(top.GetComponentsInChildren<YapsSocket>(true)
                .Where(s => s != socket).Select(Parameter));
            return new[] { Parameter(socket), socket.builtParameter }.Concat(Written(host))
                .Where(n => !string.IsNullOrEmpty(n) && !others.Contains(n)).Distinct().ToList();
        }

        static List<string> Written(Transform host)
        {
            var trigger = host != null ? host.GetComponent<CVRAdvancedAvatarSettingsTrigger>() : null;
            if (trigger == null || trigger.stayTasks == null) return new List<string>();
            return trigger.stayTasks.Where(t => t != null && !string.IsNullOrEmpty(t.settingName))
                .Select(t => t.settingName).Distinct().ToList();
        }

        // Other names still read by a controller (the converter's, or this
        // socket's layer before a rename rebuild), so the note names no owner.
        static List<string> AlsoRead(YapsSocket socket, string parameter, List<AnimatorController> controllers) =>
            NamesOf(socket, socket.transform.Find(HostName))
                .Where(n => n != parameter && !Own(socket.builtDepthParameters).Contains(n)
                            && controllers.Any(c => YapsRemover.ParameterUsed(c, n))).ToList();

        static string AlsoNote(List<string> also) =>
            also.Count > 0 ? $"; the contact also writes {string.Join(", ", also)}, which a layer still reads" : "";

        // The contact once no controller reads anything it writes. Null when
        // it stays, then writing only the names still read, so a rebuilt
        // conversion goes back to the one name it was converted with.
        static string DropUnreadHost(YapsSocket socket, List<AnimatorController> controllers)
        {
            var host = socket.transform.Find(HostName);
            if (host == null) return null;
            var names = NamesOf(socket, host);
            var own = OnContact(socket);
            if (own.Count > 0 || controllers.Any(c => names.Any(n => YapsRemover.ParameterUsed(c, n))))
            {
                var written = Written(host);
                var read = written.Where(n => !own.Contains(n) && names.Contains(n)
                                              && controllers.Any(c => YapsRemover.ParameterUsed(c, n))).ToList();
                var want = read.Concat(own).Distinct().ToList();
                if (want.Count > 0 && !(want.Count == written.Count && want.All(written.Contains))) EnsureTrigger(socket, null, read);
                return null;
            }
            Undo.DestroyObjectImmediate(host.gameObject);
            return "the depth contact";
        }

        public static string Build(YapsSocket socket)
        {
            if (socket == null) return null;
            var renderer = socket.renderer;
            var stages = socket.shapes.Where(s => s != null && !string.IsNullOrEmpty(s.blendshape)).ToList();
            if (renderer == null || stages.Count == 0 || renderer.sharedMesh == null) return Clear(socket);

            var controllers = Targets(socket, out var animator, out var avatar, out string failure);
            if (controllers == null) return failure;

            var known = new HashSet<string>(Enumerable.Range(0, renderer.sharedMesh.blendShapeCount)
                .Select(renderer.sharedMesh.GetBlendShapeName));
            var missing = stages.Where(s => !known.Contains(s.blendshape)).Select(s => s.blendshape).ToList();
            stages = stages.Where(s => known.Contains(s.blendshape)).ToList();
            if (stages.Count == 0)
                return $"✗ {socket.name}: none of the named shapes are on \"{renderer.name}\"";

            string parameter = Parameter(socket);

            // Depth parameters no socket owns and no layer reads go with
            // it, or they pile up one per rename.
            var owned = new HashSet<string>();
            foreach (var s in avatar.GetComponentsInChildren<YapsSocket>(true))
            {
                owned.Add(Parameter(s));
                owned.Add(LegacyParameter(s));
            }
            owned.Remove(LegacyParameter(socket));   // this socket's old one is ours to drop

            // One blend tree over depth, a breakpoint at every stage edge.
            // Strength is the layer's weight, so it moves without a rebuild.
            string dir = YapsNativeBuilder.OutputRoot + "/" + Sanitise(avatar.name);
            YapsNativeBuilder.EnsureFolderPublic(dir);
            string rendererPath = AnimationUtility.CalculateTransformPath(renderer.transform, animator.transform);
            var depths = new SortedSet<float> { 0f, 1f };
            foreach (var s in stages)
            {
                depths.Add(Mathf.Clamp01(s.startsAt));
                depths.Add(Mathf.Clamp01(s.startsAt + Mathf.Max(0.01f, s.fadeOver)));
            }

            string layerName = LayerName(socket);
            // Each shape opens from its authored weight, so an avatar with no
            // plug in it looks as its author left it. Read past the editor's
            // test, which may be holding the mesh at a test depth.
            var floor = new Dictionary<string, float>();
            foreach (var s in stages)
            {
                int shapeIndex = renderer.sharedMesh.GetBlendShapeIndex(s.blendshape);
                floor[s.blendshape] = shapeIndex >= 0 ? YapsShapeSim.AuthoredWeight(renderer, shapeIndex) : 0f;
            }
            var points = new List<(AnimationClip clip, float depth)>();
            int index = 0;
            foreach (float depth in depths)
            {
                var clip = new AnimationClip { name = $"{layerName} {index}" };
                foreach (var s in stages)
                {
                    float opening = Mathf.Clamp01((depth - s.startsAt) / Mathf.Max(0.01f, s.fadeOver));
                    // Strength in the CLIP: a partial layer weight creeps to full.
                    float weight = Mathf.Lerp(floor[s.blendshape], 100f, opening * Mathf.Clamp01(socket.shapePower));
                    clip.SetCurve(rendererPath, typeof(SkinnedMeshRenderer), "blendShape." + s.blendshape,
                        AnimationCurve.Constant(0f, 1f / 60f, weight));
                }
                string clipPath = $"{dir}/{Sanitise(layerName)} {index}.anim";
                var saved = AssetDatabase.LoadAssetAtPath<AnimationClip>(clipPath);
                if (saved != null) { clip.name = saved.name; EditorUtility.CopySerialized(clip, saved); clip = saved; }
                else AssetDatabase.CreateAsset(clip, clipPath);
                points.Add((clip, depth));
                index++;
            }

            // A layer's tree and machine belong to one controller asset, so
            // each controller gets its own.
            int cleared = 0;
            foreach (var controller in controllers)
            {
                // The parameter, synced, so remote viewers see the shapes move.
                if (!controller.parameters.Any(p => p.name == parameter))
                {
                    controller.AddParameter(parameter, AnimatorControllerParameterType.Float);
                }
                foreach (var p in controller.parameters.ToList())
                {
                    if (!IsDepthName(p.name) || p.name == parameter || owned.Contains(p.name)) continue;
                    if (YapsRemover.ParameterUsed(controller, p.name)) continue;
                    controller.RemoveParameter(p);
                    cleared++;
                }

                // The last build's name, so a rename replaces rather than duplicates.
                var layers = controller.layers.ToList();
                int existing = layers.FindIndex(l => l.name == layerName);
                if (existing < 0 && !string.IsNullOrEmpty(socket.builtLayer) && socket.builtLayer != layerName)
                    existing = layers.FindIndex(l => l.name == socket.builtLayer);
                var tree = new BlendTree
                {
                    name = layerName,
                    blendType = BlendTreeType.Simple1D,
                    blendParameter = parameter,
                    useAutomaticThresholds = false,
                    hideFlags = HideFlags.HideInHierarchy,
                };
                foreach (var (clip, depth) in points) tree.AddChild(clip, depth);
                var machine = new AnimatorStateMachine { name = layerName, hideFlags = HideFlags.HideInHierarchy };
                var state = machine.AddState("Depth");
                state.writeDefaultValues = true;
                state.motion = tree;
                machine.defaultState = state;
                var layer = new AnimatorControllerLayer
                {
                    name = layerName, defaultWeight = 1f, stateMachine = machine,
                };
                var old = existing >= 0 ? YapsOwner.Embedded(controller, new[] { layers[existing].stateMachine }) : null;
                if (existing >= 0) layers[existing] = layer; else layers.Add(layer);
                controller.layers = layers.ToArray();
                AnimatorAssetSaver.EmbedLayer(layer, controller);
                YapsOwner.DropUnreached(controller, old);
                EditorUtility.SetDirty(controller);
            }
            // After the layer is replaced, so a name only its old self read
            // is not kept.
            var also = AlsoRead(socket, parameter, controllers);
            EnsureTrigger(socket, parameter, also);
            // What it is called now, so the next build can find it after a
            // rename and Remove knows what to take out.
            if (socket.builtLayer != layerName || socket.builtParameter != parameter)
            {
                Undo.RecordObject(socket, "YAPS socket reactions");
                socket.builtLayer = layerName;
                socket.builtParameter = parameter;
                EditorUtility.SetDirty(socket);
            }
            AssetDatabase.SaveAssets();

            string note = $"✓ {socket.name}: {BridgeElements.Count(stages.Count, "shape", "shapes")} on \"{renderer.name}\" react to a plug's tip through a contact, " +
                          $"depth 1 at {ReachOf(socket):0.00} m in (layer \"{layerName}\", synced parameter {parameter}, 32 bits{SyncRoom(avatar)})" +
                          AlsoNote(also);
            if (cleared > 0) note += $"; cleared {BridgeElements.Count(cleared, "stale depth parameter", "stale depth parameters")} no layer read";
            if (missing.Count > 0) note += $"; not on the mesh: {string.Join(", ", missing)}";
            return note;
        }

        // Trigger and parameter only, for conversions whose reactions are the
        // author's layers. A box one reach deep behind the plane, Set From
        // Position on Z: 0 at the plane, 1 a reach in.
        public static string EnsureDepthChannel(YapsSocket socket, UnityEditor.Animations.AnimatorController controller,
            string parameter = null)
        {
            if (socket == null) return null;
            if (string.IsNullOrEmpty(parameter)) parameter = Parameter(socket);
            EnsureTrigger(socket, parameter);
            if (controller != null && !controller.parameters.Any(p => p.name == parameter))
            {
                controller.AddParameter(parameter, AnimatorControllerParameterType.Float);
            }
            return parameter;
        }

        // One stay and one exit task per name, all fed the same depth. The
        // socket's own names, as last built, always ride along.
        static void EnsureTrigger(YapsSocket socket, string parameter, IEnumerable<string> also = null)
        {
            var names = new[] { parameter }.Concat(also ?? Enumerable.Empty<string>()).Concat(OnContact(socket))
                .Where(n => !string.IsNullOrEmpty(n)).Distinct().ToList();
            // The width contact keeps the same box.
            var width = socket.transform.Find(WidthHostName);
            if (width != null) EnsureWidthTrigger(socket, Written(width));
            TriggerBox(socket, out var offset, out var size);
            var old = socket.transform.Find(HostName);
            if (old != null)
            {
                var have = old.GetComponent<CVRAdvancedAvatarSettingsTrigger>();
                if (have != null && have.stayTasks.Select(t => t.settingName).SequenceEqual(names)
                    && have.stayTasks.All(t => t.updateMethod == CVRAdvancedAvatarSettingsTriggerTaskStay.UpdateMethod.SetFromPosition)
                    && have.sampleDirection == CVRAdvancedAvatarSettingsTrigger.SampleDirection.ZNegative
                    && have.allowedTypes != null && have.allowedTypes.SequenceEqual(TipTypes)
                    && have.areaSize == size && have.areaOffset == offset)
                    return;
                Undo.DestroyObjectImmediate(old.gameObject);
            }
            var host = new GameObject(HostName);
            Undo.RegisterCreatedObjectUndo(host, "YAPS socket reactions");
            host.transform.SetParent(socket.transform, false);
            var trigger = host.AddComponent<CVRAdvancedAvatarSettingsTrigger>();
            trigger.useAdvancedTrigger = true;
            trigger.isLocalInteractable = true;
            trigger.isNetworkInteractable = true;
            trigger.allowedTypes = TipTypes.ToArray();
            trigger.areaSize = size;
            trigger.areaOffset = offset;
            trigger.sampleDirection = CVRAdvancedAvatarSettingsTrigger.SampleDirection.ZNegative;
            foreach (string name in names)
            {
                trigger.stayTasks.Add(new CVRAdvancedAvatarSettingsTriggerTaskStay
                {
                    updateMethod = CVRAdvancedAvatarSettingsTriggerTaskStay.UpdateMethod.SetFromPosition,
                    settingName = name,
                    minValue = 0f,
                    maxValue = 1f,
                });
                trigger.exitTasks.Add(new CVRAdvancedAvatarSettingsTriggerTask
                {
                    updateMethod = CVRAdvancedAvatarSettingsTriggerTask.UpdateMethod.Override,
                    settingName = name,
                    settingValue = 0f,
                });
            }
        }

        // Names as typed, minus blanks and repeats. Never rewritten: another
        // system already reads them by that exact name.
        internal static List<string> Own(List<string> names) =>
            (names ?? new List<string>()).Select(n => n?.Trim()).Where(n => !string.IsNullOrEmpty(n)).Distinct().ToList();

        // Whether the socket's own parameters differ from what the last build made.
        public static bool OwnParametersUnbuilt(YapsSocket socket) =>
            socket != null && (!Own(socket.depthParameters).SequenceEqual(Own(socket.builtDepthParameters))
                               || !Own(socket.widthParameters).Except(Own(socket.depthParameters))
                                   .SequenceEqual(Own(socket.builtWidthParameters)));

        // The socket's own parameters: more names fed the depth, and names fed
        // the width of the plug in it. Null when there are none and none were built.
        public static string BuildOwnParameters(YapsSocket socket)
        {
            if (socket == null) return null;
            var depth = Own(socket.depthParameters);
            var width = Own(socket.widthParameters).Except(depth).ToList();
            var wanted = depth.Concat(width).ToList();
            var built = Own(socket.builtDepthParameters).Concat(Own(socket.builtWidthParameters)).Distinct().ToList();
            var stale = built.Except(wanted).ToList();
            if (wanted.Count == 0 && stale.Count == 0 && socket.transform.Find(WidthHostName) == null) return null;
            var controllers = Targets(socket, out _, out var avatar, out string failure);
            if (controllers == null) return failure;

            Undo.RecordObject(socket, "YAPS socket parameters");
            var notFloat = new List<string>();
            foreach (string name in wanted)
            {
                if (controllers.All(c => c.parameters.All(p => p.name != name)) && !socket.addedParameters.Contains(name))
                    socket.addedParameters.Add(name);
                foreach (var controller in controllers)
                {
                    var have = controller.parameters.FirstOrDefault(p => p.name == name);
                    if (have == null) controller.AddParameter(name, AnimatorControllerParameterType.Float);
                    else if (have.type != AnimatorControllerParameterType.Float && !notFloat.Contains(name)) notFloat.Add(name);
                }
            }
            foreach (string name in stale) DropOwnParameter(socket, controllers, name);
            foreach (var controller in controllers) EditorUtility.SetDirty(controller);

            // Recorded before the contacts, which write what was built. The depth
            // contact keeps what the rest of the build wrote into it.
            socket.builtDepthParameters = depth;
            socket.builtWidthParameters = width;
            EditorUtility.SetDirty(socket);
            var host = socket.transform.Find(HostName);
            var keep = Written(host).Where(n => !built.Contains(n) && !wanted.Contains(n)).ToList();
            if (keep.Count + OnContact(socket).Count > 0) EnsureTrigger(socket, null, keep);
            else if (host != null) Undo.DestroyObjectImmediate(host.gameObject);
            EnsureWidthTrigger(socket, width);
            // Ranged names ride the animations layer; a range taken back off rebuilds it without them.
            string ramps = Ranged(socket).Count > 0 || AnimationsExist(socket) ? BuildAnimations(socket) : null;
            // A name ranged here, or no longer, moves between contact and layer on
            // every socket that shares it.
            if (!sharing)
            {
                sharing = true;
                try
                {
                    foreach (var s in Siblings(socket).Where(s => Own(s.builtDepthParameters).Intersect(built.Concat(depth)).Any()).ToList())
                        BuildOwnParameters(s);
                }
                finally { sharing = false; }
            }
            AssetDatabase.SaveAssets();

            string label = YapsToggles.LabelFor(socket);
            if (wanted.Count == 0) return $"✓ {label}: your own parameters taken out";
            var parts = new List<string>();
            var ranged = Ranged(socket);
            if (depth.Count > 0) parts.Add("the depth also goes to " + string.Join(", ", depth.Select(n =>
                ranged.Any(r => r.name == n) ? $"{n} (0 to 1 over {ranged.First(r => r.name == n).from:0.00} to {ranged.First(r => r.name == n).to:0.00} of full depth)" : n)));
            if (ranged.Count > 0) parts.Add($"ranged ones ramp in layer \"{AnimationsLayerName(socket)}\" from the synced {Parameter(socket)}");
            if (width.Count > 0) parts.Add($"the plug's width goes to {string.Join(", ", width)}");
            int synced = wanted.Count(n => !n.StartsWith("#"));
            string note = $"✓ {label}: {string.Join("; ", parts)}" +
                          (synced > 0 ? $" ({synced * 32} synced bits{SyncRoom(avatar)})" : " (local, no sync cost)");
            if (ramps != null && ramps.StartsWith("✗")) note += "; " + ramps;
            if (notFloat.Count > 0)
                note += $"; ⚠ {string.Join(", ", notFloat)} {(notFloat.Count == 1 ? "is" : "are")} not a Float in the controller, " +
                        "so it reads only whole numbers: make it a Float";
            return note;
        }

        // Out of the controllers only if this socket added it, no layer reads
        // it and no other socket lists it: the name may be the author's own,
        // read by something outside the animator.
        internal static void DropOwnParameter(YapsSocket socket, List<AnimatorController> controllers, string name)
        {
            if (!socket.addedParameters.Contains(name)) return;
            socket.addedParameters.Remove(name);
            var avatar = socket.GetComponentInParent<CVRAvatar>(true);
            var top = avatar != null ? avatar.transform : socket.transform.root;
            if (top.GetComponentsInChildren<YapsSocket>(true).Any(s => s != socket
                    && (Own(s.depthParameters).Contains(name) || Own(s.widthParameters).Contains(name)
                        || s.builtDepthParameters.Contains(name) || s.builtWidthParameters.Contains(name))))
                return;
            foreach (var controller in controllers)
            {
                var p = controller.parameters.FirstOrDefault(x => x.name == name);
                if (p != null && !YapsRemover.ParameterUsed(controller, name)) controller.RemoveParameter(p);
            }
        }

        // Set From Pointer: a YAPS plug's tip carries its width in metres, read
        // while it is in the box and 0 once it leaves.
        static void EnsureWidthTrigger(YapsSocket socket, List<string> names)
        {
            var old = socket.transform.Find(WidthHostName);
            if (names.Count == 0)
            {
                if (old != null) Undo.DestroyObjectImmediate(old.gameObject);
                return;
            }
            TriggerBox(socket, out var offset, out var size);
            if (old != null)
            {
                var have = old.GetComponent<CVRAdvancedAvatarSettingsTrigger>();
                if (have != null && have.stayTasks.Select(t => t.settingName).SequenceEqual(names)
                    && have.stayTasks.All(t => t.updateMethod == CVRAdvancedAvatarSettingsTriggerTaskStay.UpdateMethod.SetFromPointer)
                    && have.allowedTypes != null && have.allowedTypes.SequenceEqual(new[] { WidthType })
                    && have.areaSize == size && have.areaOffset == offset)
                    return;
                Undo.DestroyObjectImmediate(old.gameObject);
            }
            var host = new GameObject(WidthHostName);
            Undo.RegisterCreatedObjectUndo(host, "YAPS socket parameters");
            host.transform.SetParent(socket.transform, false);
            var trigger = host.AddComponent<CVRAdvancedAvatarSettingsTrigger>();
            trigger.useAdvancedTrigger = true;
            trigger.isLocalInteractable = true;
            trigger.isNetworkInteractable = true;
            trigger.allowedTypes = new[] { WidthType };
            trigger.areaSize = size;
            trigger.areaOffset = offset;
            foreach (string name in names)
            {
                trigger.stayTasks.Add(new CVRAdvancedAvatarSettingsTriggerTaskStay
                {
                    updateMethod = CVRAdvancedAvatarSettingsTriggerTaskStay.UpdateMethod.SetFromPointer,
                    settingName = name,
                });
                trigger.exitTasks.Add(new CVRAdvancedAvatarSettingsTriggerTask
                {
                    updateMethod = CVRAdvancedAvatarSettingsTriggerTask.UpdateMethod.Override,
                    settingName = name,
                    settingValue = 0f,
                });
            }
        }

        static string Sanitise(string s)
        {
            foreach (char c in System.IO.Path.GetInvalidFileNameChars()) s = s.Replace(c, '_');
            return s;
        }
    }
}
#endif
