// The atlas helpers carry a 1000 m box so no camera culls them. ChilloutVR sets the
// nameplate from the avatar's height, measured on the uploaded prefab from every renderer
// switched on there, and a MeshRenderer counts its whole box, so one helper puts the
// nameplate at its cap (two thirds of the head height above the head, plus 0.3 m).
// The upload's copy carries them switched off, and a layer of their own switches them
// back on. A helper only goes out off when that layer is in the controller that ships:
// off without it, YAPS would be dead in game, which is worse than a high nameplate.
#if CVR_CCK_EXISTS
using System.Collections.Generic;
using System.Linq;
using ABI.CCK.Components;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace AvatarBridge
{
    [InitializeOnLoad]
    public static class YapsAtlasSwitch
    {
        const string LayerName = "YAPS atlas on";

        static YapsAtlasSwitch()
        {
            // The legacy event, not CCKBuildProcessor: every CCK 4 raises it on the copy it
            // uploads, and skips it when building for Play mode.
#pragma warning disable CS0618
            ABI.CCK.Scripts.Editor.CCK_BuildUtility.PreAvatarBundleEvent.AddListener(OnUpload);
#pragma warning restore CS0618
        }

        // Every renderer whose box would count: on a MeshRenderer, with a YAPS atlas shader.
        public static List<MeshRenderer> Helpers(GameObject root) =>
            root == null ? new List<MeshRenderer>() : root.GetComponentsInChildren<MeshRenderer>(true)
                .Where(r => r.sharedMaterials.Any(m => m != null && m.shader != null && m.shader.name.StartsWith("YAPS/Atlas")))
                .ToList();

        // Idempotent, from YapsOwner.Wire: rebuilt after every plug or socket change.
        public static void Wire(GameObject root, AnimatorController controller)
        {
            if (root == null || controller == null) return;
            var parts = YapsOwner.Embedded(controller, controller.layers.Where(l => l.name == LayerName).Select(l => l.stateMachine));
            string path = AssetDatabase.GetAssetPath(controller);
            // By name, so a clip from an earlier build goes too.
            if (!string.IsNullOrEmpty(path))
                parts.AddRange(AssetDatabase.LoadAllAssetsAtPath(path).Where(o => o is AnimationClip && o.name == LayerName));
            for (int i = controller.layers.Length - 1; i >= 0; i--)
                if (controller.layers[i].name == LayerName) controller.RemoveLayer(i);
            YapsOwner.DropUnreached(controller, parts);

            var helpers = Helpers(root);
            if (helpers.Count == 0)
            {
                EditorUtility.SetDirty(controller);
                return;
            }
            var clip = new AnimationClip { name = LayerName };
            foreach (var r in helpers)
                clip.SetCurve(AnimationUtility.CalculateTransformPath(r.transform, root.transform), typeof(MeshRenderer),
                    "m_Enabled", AnimationCurve.Constant(0f, 1f / 60f, 1f));
            var machine = new AnimatorStateMachine { name = LayerName, hideFlags = HideFlags.HideInHierarchy };
            if (!string.IsNullOrEmpty(path))
            {
                AssetDatabase.AddObjectToAsset(machine, controller);
                AssetDatabase.AddObjectToAsset(clip, controller);
            }
            var state = machine.AddState("On");
            state.motion = clip;
            state.writeDefaultValues = false;
            machine.defaultState = state;
            var layers = controller.layers.ToList();
            layers.Add(new AnimatorControllerLayer { name = LayerName, defaultWeight = 1f, stateMachine = machine });
            controller.layers = layers.ToArray();
            EditorUtility.SetDirty(controller);
        }

        // On the upload's copy only. Returns how many went out switched off, and names
        // any left on because nothing in the shipped controller switches them back.
        public static int OnUpload(GameObject avatar, List<string> leftOn = null)
        {
            var cvr = avatar != null ? avatar.GetComponent<CVRAvatar>() : null;
            if (cvr == null) return 0;
            var helpers = Helpers(avatar).Where(r => r.enabled).ToList();
            if (helpers.Count == 0) return 0;
            var switched = SwitchedOn(AvatarSurvey.ShippedController(cvr, avatar.GetComponent<Animator>()));
            int off = 0;
            foreach (var r in helpers)
            {
                string at = AnimationUtility.CalculateTransformPath(r.transform, avatar.transform);
                if (switched.Contains(at))
                {
                    r.enabled = false;
                    off++;
                }
                else
                {
                    leftOn?.Add(at);
                }
            }
            if (helpers.Count > off)
                Debug.LogWarning($"[YAPS] {helpers.Count - off} atlas helper(s) uploaded switched on, so ChilloutVR will place " +
                                 "this avatar's nameplate too high. The controller that ships has no \"" + LayerName +
                                 "\" layer for them. Build YAPS again on this avatar to fix it.");
            return off;
        }

        static void OnUpload(GameObject avatar) => OnUpload(avatar, null);

        // Paths some layer's default state switches on and keeps on.
        static HashSet<string> SwitchedOn(AnimatorController controller)
        {
            var paths = new HashSet<string>();
            if (controller == null) return paths;
            foreach (var layer in controller.layers)
            {
                if (layer.name != LayerName || layer.stateMachine == null) continue;
                if (!(layer.stateMachine.defaultState?.motion is AnimationClip clip)) continue;
                foreach (var b in AnimationUtility.GetCurveBindings(clip))
                {
                    if (b.propertyName != "m_Enabled" || !typeof(Renderer).IsAssignableFrom(b.type)) continue;
                    var curve = AnimationUtility.GetEditorCurve(clip, b);
                    if (curve != null && curve.keys.Length > 0 && curve.keys.All(k => k.value >= 0.5f)) paths.Add(b.path);
                }
            }
            return paths;
        }
    }
}
#endif
