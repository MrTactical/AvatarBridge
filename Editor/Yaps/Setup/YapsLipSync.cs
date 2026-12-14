// Lip sync onto a plug's shapes. ChilloutVR writes viseme blendshapes past the animator, so
// the plug's material never hears their weight. It does write VisemeIdx (the loudest viseme)
// and VisemeLoudness into the animator, on the wearer and on remote copies alike, when the
// controller declares them. One layer per plug turns those into its shape weights.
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
    public static class YapsLipSync
    {
        const string LayerPrefix = "YAPS lip sync ";
        const string Index = "VisemeIdx", Loudness = "VisemeLoudness";

        // The viseme shapes a plug follows by lip sync: the avatar's own, on the mesh lip sync drives.
        public static HashSet<string> Shapes(YapsPlug plug)
        {
            var shapes = new HashSet<string>();
            var avatar = plug != null ? plug.GetComponentInParent<CVRAvatar>(true) : null;
            if (plug == null || !plug.followLipSync || avatar == null || !avatar.useVisemeLipsync
                || avatar.bodyMesh == null || avatar.bodyMesh != plug.Target || avatar.visemeBlendshapes == null) return shapes;
            foreach (string s in avatar.visemeBlendshapes)
                if (!string.IsNullOrEmpty(s) && s != "-none-") shapes.Add(s);
            return shapes;
        }

        // Every plug's layer written again, and any a plug no longer asks for taken out.
        // Returns a line for the log, or null.
        public static string Build(CVRAvatar avatar, AnimatorController controller)
        {
            if (avatar == null || controller == null) return null;
            var notes = new List<string>();
            var live = new HashSet<string>();
            foreach (var plug in avatar.GetComponentsInChildren<YapsPlug>(true))
            {
                if (plug == null || plug.Target == null) continue;
                string layer = LayerOf(avatar, plug);
                RemoveLayer(controller, layer);
                var feeds = Feeds(avatar, plug);
                if (feeds.Count == 0) continue;
                var clash = controller.parameters.FirstOrDefault(p =>
                    (p.name == Index && p.type != AnimatorControllerParameterType.Int)
                    || (p.name == Loudness && p.type != AnimatorControllerParameterType.Float));
                if (clash != null)
                {
                    notes.Add($"{YapsToggles.MenuLabelFor(plug)}: lip sync not wired, the controller's {clash.name} is a {clash.type}, " +
                              "and ChilloutVR writes it only as " + (clash.name == Index ? "an Int" : "a Float"));
                    continue;
                }
                live.Add(layer);
                AddLayer(avatar, controller, plug, layer, feeds);
                notes.Add($"{YapsToggles.MenuLabelFor(plug)}: lip sync moves {BridgeElements.Count(feeds.Count, "of its shapes", "of its shapes")}");
            }
            foreach (string stale in controller.layers.Select(l => l.name)
                         .Where(n => n.StartsWith(LayerPrefix, System.StringComparison.Ordinal) && !live.Contains(n)).ToList())
                RemoveLayer(controller, stale);
            return notes.Count > 0 ? string.Join("; ", notes.Distinct()) : null;
        }

        public static string LayerOf(CVRAvatar avatar, YapsPlug plug) =>
            LayerPrefix + AnimationUtility.CalculateTransformPath(plug.transform, avatar.transform);

        public static bool RemoveLayer(AnimatorController controller, string layer)
        {
            bool removed = false;
            for (int i = controller.layers.Length - 1; i >= 0; i--)
            {
                if (controller.layers[i].name != layer) continue;
                controller.RemoveLayer(i);
                removed = true;
            }
            if (removed) EditorUtility.SetDirty(controller);
            return removed;
        }

        // (viseme, slot) for each viseme shape the bake holds. A shape a clip already
        // animates is the curve mirror's: two layers writing one slot, the last wins.
        static List<(int viseme, int slot)> Feeds(CVRAvatar avatar, YapsPlug plug)
        {
            var feeds = new List<(int, int)>();
            var shapes = Shapes(plug);
            if (shapes.Count == 0) return feeds;
            var mats = plug.Target.sharedMaterials;
            Material mine = null;
            for (int i = 0; i < mats.Length && mine == null; i++)
                if (mats[i] != null && mats[i].HasProperty("_YAPS_ShapeCount") && YapsNativeBuilder.OwnsSlot(plug, plug.Target, i, mats[i])) mine = mats[i];
            if (mine == null) return feeds;
            int lane = YapsBaker.LaneOf(mine);
            int count = Mathf.RoundToInt(mine.GetFloat("_YAPS_ShapeCount"));
            var animRoot = YapsSwapFollow.AnimationRootOf(avatar.transform);
            var animated = YapsCurveMirror.AnimatedShapes(
                YapsSwapFollow.RunnableClips(avatar.transform).Where(YapsCurveMirror.UserOwned),
                animRoot != null ? AnimationUtility.CalculateTransformPath(plug.Target.transform, animRoot) : null);
            for (int k = 0; k < avatar.visemeBlendshapes.Length; k++)
            {
                string name = avatar.visemeBlendshapes[k];
                int at = string.IsNullOrEmpty(name) ? -1 : plug.bakedShapes.IndexOf(name);
                if (at < 0 || at >= count || animated.Contains(name)) continue;
                feeds.Add((k, YapsCurveMirror.ShapeSlot(at, lane)));
            }
            return feeds;
        }

        // A quiet state writing 0, and a state per viseme whose loudness blends its slot in.
        // Every clip writes every slot the layer feeds: ChilloutVR restores no Write Defaults.
        static void AddLayer(CVRAvatar avatar, AnimatorController controller, YapsPlug plug, string layer,
            List<(int viseme, int slot)> feeds)
        {
            if (!controller.parameters.Any(p => p.name == Index)) controller.AddParameter(Index, AnimatorControllerParameterType.Int);
            if (!controller.parameters.Any(p => p.name == Loudness)) controller.AddParameter(Loudness, AnimatorControllerParameterType.Float);

            string dir = YapsNativeBuilder.OutputRoot + "/" + Sanitise(avatar.name);
            YapsNativeBuilder.EnsureFolderPublic(dir);
            string stem = dir + "/" + Sanitise(YapsToggles.MenuLabelFor(plug)) + (YapsToggles.LaneOn(plug, plug.Target) > 0 ? " second" : "") + " lip sync ";
            // The plug's own mesh only: another mesh of the plug bakes its own shapes in its own order.
            var targets = new List<(string path, Renderer target)>
                { (AnimationUtility.CalculateTransformPath(plug.Target.transform, avatar.transform), plug.Target) };
            AnimationClip Weights(int on, string name)
            {
                string path = stem + name + ".anim";
                var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
                if (clip == null)
                {
                    clip = new AnimationClip();
                    AssetDatabase.CreateAsset(clip, path);
                }
                clip.ClearCurves();
                foreach (var (targetPath, target) in targets)
                    foreach (int slot in feeds.Select(f => f.slot).Distinct())
                        clip.SetCurve(targetPath, target.GetType(), "material." + Pack(slot) + "." + "xyzw"[slot & 3],
                            AnimationCurve.Constant(0f, 1f / 60f, slot == on ? 1f : 0f));
                EditorUtility.SetDirty(clip);
                return clip;
            }

            bool asset = !string.IsNullOrEmpty(AssetDatabase.GetAssetPath(controller));
            var quiet = Weights(-1, "quiet");
            var machine = new AnimatorStateMachine { name = layer, hideFlags = HideFlags.HideInHierarchy };
            if (asset) AssetDatabase.AddObjectToAsset(machine, controller);
            var rest = machine.AddState("Quiet");
            rest.writeDefaultValues = false;
            rest.motion = quiet;
            machine.defaultState = rest;
            foreach (var (viseme, slot) in feeds)
            {
                var tree = new BlendTree
                {
                    name = layer + " " + viseme, blendParameter = Loudness, blendType = BlendTreeType.Simple1D,
                    useAutomaticThresholds = false, hideFlags = HideFlags.HideInHierarchy,
                };
                if (asset) AssetDatabase.AddObjectToAsset(tree, controller);
                tree.AddChild(quiet, 0f);
                tree.AddChild(Weights(slot, "viseme " + viseme), 1f);
                var state = machine.AddState("Viseme " + viseme);
                state.writeDefaultValues = false;
                state.motion = tree;
                var to = machine.AddAnyStateTransition(state);
                to.hasExitTime = false;
                to.duration = 0.05f;
                to.canTransitionToSelf = false;
                to.AddCondition(AnimatorConditionMode.Equals, viseme, Index);
                var back = state.AddTransition(rest);
                back.hasExitTime = false;
                back.duration = 0.05f;
                back.AddCondition(AnimatorConditionMode.NotEqual, viseme, Index);
            }
            var layers = controller.layers.ToList();
            layers.Add(new AnimatorControllerLayer { name = layer, defaultWeight = 1f, stateMachine = machine });
            controller.layers = layers.ToArray();
            EditorUtility.SetDirty(controller);
        }

        static string Pack(int slot) => slot < 4 ? "_YAPS_ShapeWeights" : "_YAPS_ShapeWeights" + (slot / 4 + 1);

        static string Sanitise(string s)
        {
            foreach (char c in System.IO.Path.GetInvalidFileNameChars()) s = s.Replace(c, '_');
            return s.Trim();
        }
    }
}
#endif
