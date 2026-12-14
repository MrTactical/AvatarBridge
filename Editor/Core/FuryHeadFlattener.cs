// Removes VRCFury's "vrcfAlwaysVisibleHead" copy, which CVR does not need and which arrives
// switched off waiting for a deleted Fury service, so anything on it (a mouth socket) answers
// nobody. Its children move to the Head bone, world positions kept, and animation paths follow.
#if VRC_SDK_VRCSDK3 && CVR_CCK_EXISTS
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace AvatarBridge
{
    public static class FuryHeadFlattener
    {
        const string Category = "VRCFury";
        const string CopyName = "vrcfAlwaysVisibleHead";

        // This run's renames, kept for RepointOnOurCopies: a clip that is still the source's own
        // file is only repointed once self-containment has copied it.
        static List<KeyValuePair<string, string>> _renames;

        public static void Run(BridgeContext ctx)
        {
            _renames = null;
            var copies = ctx.Target.GetComponentsInChildren<Transform>(true)
                .Where(t => t != null && t.name.StartsWith(CopyName, System.StringComparison.Ordinal))
                .ToList();
            if (copies.Count == 0) return;

            var head = ctx.TargetAnimator != null && ctx.TargetAnimator.isHuman
                ? ctx.TargetAnimator.GetBoneTransform(HumanBodyBones.Head)
                : null;
            if (head == null)
            {
                ctx.Report.Approximated(Category, $"{BridgeElements.Count(copies.Count, "always-visible head", "always-visible heads")} left alone",
                    "There is no humanoid Head bone to move their contents onto, so removing them " +
                    "would take whatever they carry with them.");
                return;
            }

            int moved = 0, deleted = 0, repointed = 0, references = 0;
            var renames = new List<KeyValuePair<string, string>>();
            var names = new List<string>();

            foreach (var copy in copies)
            {
                if (copy == null || copy == head || head.IsChildOf(copy)) continue;

                // Its children move and references to it are repointed below, so the only mesh
                // deleting it can take is a renderer on the copy itself.
                if (copy.GetComponent<Renderer>() != null)
                {
                    ctx.Report.Approximated(Category, "Always-visible head kept",
                        "It carries a mesh of its own, which removing it would take along. " +
                        "Left exactly as found.");
                    continue;
                }

                // Children first, and by index rather than by iterating the
                // live collection: reparenting mutates it as you walk.
                foreach (var child in copy.Cast<Transform>().ToList())
                {
                    string was = ctx.PathInTarget(child);
                    child.SetParent(head, worldPositionStays: true);
                    string now = ctx.PathInTarget(child);
                    if (was != now) renames.Add(new KeyValuePair<string, string>(was, now));
                    if (names.Count < 6) names.Add(child.name);
                    moved++;
                }

                renames.Add(new KeyValuePair<string, string>(ctx.PathInTarget(copy), null));
                references += RepointReferences(ctx.Target, copy, head);
                Object.DestroyImmediate(copy.gameObject);
                deleted++;
            }

            repointed = Repoint(ctx, renames);
            _renames = renames;

            ctx.Report.Converted(Category, $"{BridgeElements.Count(deleted, "always-visible head", "always-visible heads")} removed",
                (moved > 0
                    ? $"{BridgeElements.Count(moved, "object", "objects")} moved onto the Head bone: " + string.Join(", ", names) +
                      (moved > names.Count ? ", …" : "") + ". "
                    : "") +
                "VRCFury's second head has no job here, and anything on it stayed off. It now sits on the " +
                $"head bone, same place, with {BridgeElements.Count(repointed, "animation curve", "animation curves")} repointed" +
                (references > 0 ? $" and {BridgeElements.Count(references, "reference", "references")} to it, such as bone slots, moved to the head bone." : "."));
        }

        // References to the copy move to the head, or they read null and skinned vertices collapse.
        // Transforms are skipped: their links are Unity's own bookkeeping.
        static int RepointReferences(GameObject root, Transform copy, Transform head)
        {
            int changed = 0;
            foreach (var component in root.GetComponentsInChildren<Component>(true))
            {
                if (component == null || component is Transform || component.transform == copy) continue;
                var so = new SerializedObject(component);
                var it = so.GetIterator();
                bool any = false;
                while (it.Next(true))
                {
                    if (it.propertyType != SerializedPropertyType.ObjectReference) continue;
                    var value = it.objectReferenceValue;
                    if (value == null) continue;
                    if (value == copy) it.objectReferenceValue = head;
                    else if (value == copy.gameObject) it.objectReferenceValue = head.gameObject;
                    else continue;
                    any = true;
                    changed++;
                }
                if (any) so.ApplyModifiedPropertiesWithoutUndo();
            }
            return changed;
        }

        // Runs after self-containment, for the curves Run had to leave alone.
        public static void RepointOnOurCopies(BridgeContext ctx)
        {
            var renames = _renames;
            _renames = null;
            if (renames == null) return;

            int repointed = Repoint(ctx, renames);
            if (repointed > 0)
            {
                ctx.Report.Converted(Category, $"{BridgeElements.Count(repointed, "more curve", "more curves")} followed the removed head",
                    "They sat in the avatar's own animation files, so they were repointed on this " +
                    "conversion's copies, leaving the originals untouched.");
            }
        }

        // Curves addressing the old paths, moved to the new ones. A rename to
        // null is a delete: the object is gone and the curve with it.
        static int Repoint(BridgeContext ctx, List<KeyValuePair<string, string>> renames)
        {
            if (ctx.MergedController == null || renames.Count == 0) return 0;

            var clips = new HashSet<AnimationClip>();
            foreach (var clip in ctx.MergedController.animationClips)
            {
                if (clip != null && Owned(ctx, clip)) clips.Add(clip);
            }

            int changed = 0;
            foreach (var clip in clips)
            {
                foreach (var binding in AnimationUtility.GetCurveBindings(clip))
                {
                    var rename = Match(renames, binding.path);
                    if (rename.Key == null) continue;

                    var curve = AnimationUtility.GetEditorCurve(clip, binding);
                    AnimationUtility.SetEditorCurve(clip, binding, null);
                    if (rename.Value == null) { changed++; continue; }

                    var moved = binding;
                    moved.path = rename.Value + binding.path.Substring(rename.Key.Length);
                    AnimationUtility.SetEditorCurve(clip, moved, curve);
                    changed++;
                }
                foreach (var binding in AnimationUtility.GetObjectReferenceCurveBindings(clip))
                {
                    var rename = Match(renames, binding.path);
                    if (rename.Key == null) continue;

                    var keys = AnimationUtility.GetObjectReferenceCurve(clip, binding);
                    AnimationUtility.SetObjectReferenceCurve(clip, binding, null);
                    if (rename.Value == null) { changed++; continue; }

                    var moved = binding;
                    moved.path = rename.Value + binding.path.Substring(rename.Key.Length);
                    AnimationUtility.SetObjectReferenceCurve(clip, moved, keys);
                    changed++;
                }
            }
            return changed;
        }

        // Only a clip this run may edit: in memory, in the output folder, or bake output that
        // is rebuilt every bake. Anything else is still somebody's own file on disk.
        static bool Owned(BridgeContext ctx, AnimationClip clip)
        {
            string path = AssetDatabase.GetAssetPath(clip).Replace('\\', '/');
            string output = (ctx.OutputDir ?? string.Empty).Replace('\\', '/').TrimEnd('/');
            return path.Length == 0
                   || (output.Length > 0 && path.StartsWith(output + "/", System.StringComparison.OrdinalIgnoreCase))
                   || path.Contains("__Generated")
                   || path.Contains("GeneratedAssets")
                   || path.Contains("/VRCFury/Generated");
        }

        // The longest old path this binding sits under, so a child's own
        // rename wins over its parent's delete.
        // Where an object sat before this run's renames, for a pass that reads the source's
        // own clips before RepointOnOurCopies moves their curves. Null when it did not move.
        internal static string FormerPath(string path)
        {
            if (_renames == null || path == null) return null;
            KeyValuePair<string, string> best = default;
            foreach (var rename in _renames)
            {
                if (rename.Value == null || (path != rename.Value
                    && !path.StartsWith(rename.Value + "/", System.StringComparison.Ordinal))) continue;
                if (best.Value == null || rename.Value.Length > best.Value.Length) best = rename;
            }
            return best.Value == null ? null : best.Key + path.Substring(best.Value.Length);
        }

        static KeyValuePair<string, string> Match(List<KeyValuePair<string, string>> renames, string path)
        {
            var best = new KeyValuePair<string, string>(null, null);
            foreach (var rename in renames)
            {
                if (path != rename.Key
                    && !path.StartsWith(rename.Key + "/", System.StringComparison.Ordinal))
                {
                    continue;
                }
                if (best.Key == null || rename.Key.Length > best.Key.Length) best = rename;
            }
            return best;
        }
    }
}
#endif
