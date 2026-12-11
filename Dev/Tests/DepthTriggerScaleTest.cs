#if CVR_CCK_EXISTS && AVATARBRIDGE_YAPS
using ABI.CCK.Components;
using AvatarBridge.Yaps;
using UnityEditor;
using UnityEngine;

namespace AvatarBridge.Regression
{
    // A socket's depth contact is a box in the socket's own frame, which the game scales with the
    // object. Sized in metres with no allowance for that, a scaled avatar put depth 1 at
    // reach x scale instead of at Full depth.
    public static class DepthTriggerScaleTest
    {
        static int failures;

        [MenuItem("Tools/Avatar Bridge/Dev/Tests/Depth contact keeps its size on a scaled avatar")]
        public static void Run()
        {
            failures = 0;
            foreach (var scale in new[] { Vector3.one, Vector3.one * 0.5f, Vector3.one * 2f, new Vector3(1f, 2f, 0.5f) })
                Measure(scale);
            Debug.Log(failures == 0 ? "[DepthTriggerScaleTest] PASS" : $"[DepthTriggerScaleTest] FAIL: {failures}");
            if (Application.isBatchMode) EditorApplication.Exit(failures == 0 ? 0 : 1);
        }

        static void Measure(Vector3 scale)
        {
            const float reach = 0.4f;
            var root = new GameObject("DepthTriggerScaleAvatar");
            try
            {
                root.transform.localScale = scale;
                var bone = new GameObject("Hips");
                bone.transform.SetParent(root.transform, false);
                bone.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);
                var holder = new GameObject("Socket");
                holder.transform.SetParent(bone.transform, false);
                var socket = holder.AddComponent<YapsSocket>();
                socket.depthReach = reach;

                YapsSocketReactions.EnsureDepthChannel(socket, null);
                var trigger = holder.GetComponentInChildren<CVRAdvancedAvatarSettingsTrigger>(true);
                Check(trigger != null, $"{scale}: the depth contact is built");
                if (trigger == null) return;

                // World size of the box along the socket's own axes.
                var t = trigger.transform;
                float depth = trigger.areaSize.z * t.TransformVector(Vector3.forward).magnitude;
                float wide = trigger.areaSize.x * t.TransformVector(Vector3.right).magnitude;
                float tall = trigger.areaSize.y * t.TransformVector(Vector3.up).magnitude;
                Vector3 centre = t.TransformPoint(trigger.areaOffset) - holder.transform.position;
                float along = Vector3.Dot(centre, holder.transform.forward);
                float aside = Vector3.Dot(centre, holder.transform.right);
                Check(Mathf.Abs(depth - reach) < 1e-4f, $"{scale}: depth 1 lands {reach} m in (box {depth:0.0000} m deep)");
                Check(Mathf.Abs(wide - reach) < 1e-4f && Mathf.Abs(tall - reach) < 1e-4f,
                    $"{scale}: the box is {reach} m across ({wide:0.0000} x {tall:0.0000})");
                Check(Mathf.Abs(along + reach * 0.5f) < 1e-4f && Mathf.Abs(aside) < 1e-4f,
                    $"{scale}: the box starts at the opening (centre {along:0.0000} m along, {aside:0.0000} aside)");

                // A second build with nothing changed leaves the contact as it is.
                var before = trigger;
                YapsSocketReactions.EnsureDepthChannel(socket, null);
                Check(holder.GetComponentInChildren<CVRAdvancedAvatarSettingsTrigger>(true) == before,
                    $"{scale}: a rebuild keeps the same contact");
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        static void Check(bool ok, string what)
        {
            if (!ok) failures++;
            Debug.Log($"[DepthTriggerScaleTest] {(ok ? "ok   " : "WRONG")} {what}");
        }
    }
}
#endif
