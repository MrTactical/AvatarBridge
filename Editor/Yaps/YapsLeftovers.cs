// What a squash or live tissue build from YAPS 5.0.3 or earlier left on an avatar. Both are out of
// YAPS for now; Clean up leftovers runs this so such an avatar goes back on its own materials.
#if CVR_CCK_EXISTS
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using ABI.CCK.Components;
using AvatarBridge.Yaps;
using UnityEditor;
using UnityEngine;

namespace AvatarBridge
{
    internal static class YapsLeftovers
    {
        // On each squash copy's importer, before the material it was copied from.
        internal const string Mark = "squash:";
        static readonly string[] SquashNodes = { "YAPS squash (shader)", "YAPS squash follow", "YAPS squash rest", "YAPS squash back" };
        // The live tissue's objects: one per part named after it, older builds' single spike, and
        // the ends of colliders it took out of the part's cloth.
        const string Worn = "Jelly_Spike", Collider = "Jelly collider ", ListedMark = "Jelly listed in ", RadiusMark = "Jelly radius ";
        static readonly string[] JellyEntries = { "Jelly twitch", "Jelly probes (debug)" };

        static bool JellyNode(string name) => name.StartsWith(Worn) || name == "Jelly Spike" || name.StartsWith("Jelly Region") || name.StartsWith(Collider);

        internal static bool Has(Transform root) =>
            root != null && (root.GetComponentInChildren<YapsSquashSettings>(true) != null
                             || root.GetComponentsInChildren<Transform>(true).Any(t => SquashNodes.Contains(t.name) || JellyNode(t.name))
                             || root.GetComponentsInChildren<SkinnedMeshRenderer>(true).Any(r => r.sharedMaterials.Any(m => SourceOf(m) != null)));

        // The live tissue first, while its parts' cloth can still be found, then the squash. One
        // line per kind of thing taken off.
        internal static List<string> Strip(Transform root)
        {
            var done = new List<string>();
            var avatar = root.GetComponentInChildren<CVRAvatar>(true);
            var on = new List<string>();
            foreach (var worn in root.GetComponentsInChildren<Transform>(true).Where(t => t.name.StartsWith(Worn + " ")))
            {
                // A part carrying its own mass switched its cloth off.
                var anchors = worn.GetComponentsInChildren<CVRMaterialDataProvider>(true).FirstOrDefault(q => q.transforms != null && q.transforms.Length > 0);
                if (anchors != null && anchors.materials.Any(m => m != null && m.HasProperty("_MassCarried") && m.GetFloat("_MassCarried") < 0.5f))
                    on.AddRange(PairPhysics(root, PartOf(worn.name.Substring(Worn.Length + 1))));
            }
            if (on.Count > 0) done.Add("live tissue: switched back on " + string.Join(", ", on));
            int stale = Unworn(root);
            if (stale > 0) done.Add($"live tissue: {BridgeElements.Count(stale, "object", "objects")} taken off");
            if (avatar != null) done.AddRange(Unwire(avatar));

            var clips = YapsSwapFollow.RunnableClips(root);
            var skipped = new SortedSet<string>();
            int slots = 0, keys = 0;
            foreach (var smr in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var mats = smr.sharedMaterials;
                string path = AnimationUtility.CalculateTransformPath(smr.transform, root);
                bool any = false;
                for (int i = 0; i < mats.Length; i++)
                {
                    foreach (var keyed in Keyed(clips, path, i))
                        if (SourceOf(keyed) != null) keys += YapsSwapFollow.RepointInClips(clips, path, i, keyed, Original(keyed), skipped);
                    if (SourceOf(mats[i]) == null) continue;
                    mats[i] = Original(mats[i]);
                    any = true;
                    slots++;
                }
                if (!any) continue;
                Undo.RecordObject(smr, "Clean up YAPS leftovers");
                smr.sharedMaterials = mats;
            }
            // Swaps whose copy was deleted by hand: the copy's mark went with it, the clip's own
            // record did not.
            keys += YapsSwapFollow.RestoreMissing(clips);
            if (slots > 0) done.Add($"squash: {BridgeElements.Count(slots, "layer", "layers")} back on {(slots == 1 ? "its" : "their")} own material");
            if (keys > 0) done.Add($"squash: {BridgeElements.Count(keys, "toggle key", "toggle keys")} pointed back");
            if (skipped.Count > 0) done.Add("squash: left alone in clips this tool may not edit: " + string.Join(", ", skipped));
            var nodes = root.GetComponentsInChildren<Transform>(true).Where(t => SquashNodes.Contains(t.name)).Select(t => t.gameObject).ToList();
            foreach (var node in nodes)
                if (node != null) Undo.DestroyObjectImmediate(node);
            if (nodes.Count > 0) done.Add($"squash: {BridgeElements.Count(nodes.Count, "object", "objects")} taken off");
            var settings = root.GetComponentsInChildren<YapsSquashSettings>(true);
            foreach (var s in settings) Undo.DestroyObjectImmediate(s);
            if (settings.Length > 0) done.Add("squash: the YAPS Squash component removed");
            return done;
        }

        // The material a squash copy was made from, or null when it is not one.
        static Material SourceOf(Material m)
        {
            string data = m == null ? null : AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(m))?.userData;
            if (data == null || !data.StartsWith(Mark) || !GlobalObjectId.TryParse(data.Substring(Mark.Length), out var id)) return null;
            return GlobalObjectId.GlobalObjectIdentifierToObjectSlow(id) as Material;
        }

        // The first material in a chain of copies: a build over an earlier one copied the copy.
        static Material Original(Material m)
        {
            for (int guard = 0; guard < 8; guard++)
            {
                var from = SourceOf(m);
                if (from == null) return m;
                m = from;
            }
            return m;
        }

        // Every material a clip keys into this path and slot, once each.
        static List<Material> Keyed(IEnumerable<AnimationClip> clips, string path, int slot)
        {
            var seen = new List<Material>();
            foreach (var clip in clips.Where(c => c != null).Distinct())
                foreach (var binding in AnimationUtility.GetObjectReferenceCurveBindings(clip))
                {
                    if (binding.path != path || YapsSwapFollow.SlotIndex(binding.propertyName) != slot) continue;
                    foreach (var key in AnimationUtility.GetObjectReferenceCurve(clip, binding) ?? new ObjectReferenceKeyframe[0])
                        if (key.value is Material m && !seen.Contains(m)) seen.Add(m);
                }
            return seen;
        }

        // The live tissue's parameters out of every controller the avatar plays, and its menu toggles.
        static List<string> Unwire(CVRAvatar avatar)
        {
            var done = new List<string>();
            foreach (var controller in YapsAasAnimator.ControllersOf(avatar))
            {
                var had = controller.parameters.Where(q => q.name.StartsWith("#Jelly/")).ToList();
                if (had.Count == 0) continue;
                Undo.RegisterCompleteObjectUndo(controller, "Clean up YAPS leftovers");
                foreach (var p in had) controller.RemoveParameter(p);
                EditorUtility.SetDirty(controller);
                done.Add($"live tissue: {BridgeElements.Count(had.Count, "parameter", "parameters")} out of \"{controller.name}\"");
            }
            var settings = avatar.avatarSettings?.settings;
            foreach (var entry in settings?.Where(e => e != null && JellyEntries.Contains(e.name)).ToList() ?? new List<ABI.CCK.Scripts.CVRAdvancedSettingsEntry>())
            {
                Undo.RecordObject(avatar, "Clean up YAPS leftovers");
                settings.Remove(entry);
                YapsAasAnimator.Unwire(avatar, entry.machineName);
                EditorUtility.SetDirty(avatar);
                done.Add($"live tissue: the \"{entry.name}\" toggle taken out");
            }
            return done;
        }

        // The colliders that pressed instead, back in their part's cloth, the cloth's balls back to
        // their size, and the tissue's objects gone; how many objects.
        static int Unworn(Transform avatar)
        {
            // Their ends name the part, the breasts when they name none.
            var ends = avatar.GetComponentsInChildren<Transform>(true).Where(t => t.name.StartsWith(Collider) && t.parent != null).ToList();
            var skeleton = Skeleton(avatar.GetComponentInChildren<Animator>());
            foreach (var pair in ends.GroupBy(t => t.name.Split(new[] { ' ' }, 5).ElementAtOrDefault(4)))
            {
                // By the bones its tissue rode, else by its name.
                var worn = avatar.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => pair.Key != null && t.name == Worn + " " + pair.Key);
                var carrier = worn != null ? worn.GetComponentsInChildren<CVRMaterialDataProvider>(true).FirstOrDefault(q => q.transforms != null && q.transforms.Length > 0)?.transforms[0] : null;
                var part = carrier != null && !carrier.IsChildOf(worn) ? PartFrom(carrier, skeleton) : null;
                // Into the cloth each came out of, as its ends' marks list; a build from before the
                // marks lists none, and it goes into every cloth of its kind. A plane never left.
                foreach (var held in pair.GroupBy(t => t.parent))
                {
                    var listed = held.SelectMany(t => t.GetComponentsInChildren<Transform>(true)).Where(t => t.name.StartsWith(ListedMark))
                        .Select(t => ClothAt(avatar, t.name.Substring(ListedMark.Length))).Where(b => b != null).ToList();
                    Collide(avatar, part ?? (pair.Key != null ? PartOf(pair.Key) : Breast),
                        held.Key.GetComponents<Component>().Where(c => IsCollider(c) && !IsPlane(c)), listed.Count > 0 ? listed : null);
                }
            }
            foreach (var end in ends) Undo.DestroyObjectImmediate(end.gameObject);
            var stale = avatar.GetComponentsInChildren<Transform>(true).Where(t => JellyNode(t.name) && !t.name.StartsWith(Collider)).Select(t => t.gameObject).ToList();
            foreach (var mark in stale.SelectMany(o => o.GetComponentsInChildren<Transform>(true)).Where(t => t.name.StartsWith(RadiusMark)).ToList())
                Unshrink(avatar, mark.name);
            foreach (var old in stale)
                if (old != null) Undo.DestroyObjectImmediate(old);
            return stale.Count + ends.Count;
        }

        static readonly Regex Breast = new Regex("breast|boob", RegexOptions.IgnoreCase);
        static readonly Regex SideOf = new Regex(@"left|right|[._ ]?[lr](?=$|[._ ])", RegexOptions.IgnoreCase);
        static Regex PartOf(string name) => new Regex(Regex.Escape(name), RegexOptions.IgnoreCase);

        static HashSet<Transform> Skeleton(Animator animator) => new HashSet<Transform>(animator != null && animator.isHuman
            ? Enumerable.Range(0, (int) HumanBodyBones.LastBone).Select(b => animator.GetBoneTransform((HumanBodyBones) b)).Where(t => t != null)
            : Enumerable.Empty<Transform>());

        // A part's chain as the name search named it: the topmost bone naming a side that the carrier
        // hangs from, its side taken out. Null when the skeleton itself carries it.
        static Regex PartFrom(Transform carrier, ICollection<Transform> skeleton)
        {
            if (carrier == null || skeleton.Count == 0 || skeleton.Contains(carrier)) return null;
            var top = carrier;
            while (top.parent != null && !skeleton.Contains(top.parent) && SideOf.IsMatch(top.parent.name)) top = top.parent;
            string word = SideOf.Replace(top.name, "").Trim('.', '_', ' ', '-');
            return word.Length > 0 ? PartOf(word) : null;
        }

        // The cloth and dynamic bones rooted on the part's chains, found by name and side, or on a
        // bone naming the part with no side above them.
        static List<Behaviour> PairCloth(Transform root, Regex part)
        {
            bool Sided(Transform t) => t != null && part.IsMatch(t.name) && SideOf.IsMatch(t.name);
            var tops = root.GetComponentsInChildren<Transform>(true).Where(t => Sided(t) && !Sided(t.parent)).ToList();
            var chains = new HashSet<Transform>(tops.SelectMany(t => t.GetComponentsInChildren<Transform>(true)));
            bool Above(Transform t) => part.IsMatch(t.name) && tops.Any(c => c != t && c.IsChildOf(t));
            var found = new List<Behaviour>();
            foreach (var b in root.GetComponentsInChildren<Behaviour>(true))
            {
                string type = b != null ? b.GetType().Name : "";
                if (type != "MagicaCloth" && type != "DynamicBone") continue;
                if (RootsOf(b).Any(t => t != null && (chains.Contains(t) || Above(t)))) found.Add(b);
            }
            return found;
        }

        static List<Transform> RootsOf(Behaviour b)
        {
            var so = new SerializedObject(b);
            var roots = new List<Transform>();
            foreach (var path in new[] { "serializeData.rootBones", "m_Roots" })
            {
                var list = so.FindProperty(path);
                if (list != null && list.isArray)
                    for (int i = 0; i < list.arraySize; i++) roots.Add(list.GetArrayElementAtIndex(i).objectReferenceValue as Transform);
            }
            if (so.FindProperty("m_Root")?.objectReferenceValue is Transform one) roots.Add(one);
            return roots;
        }

        static List<string> PairPhysics(Transform root, Regex part)
        {
            var said = new List<string>();
            foreach (var b in PairCloth(root, part).Where(b => !b.enabled))
            {
                Undo.RecordObject(b, "Clean up YAPS leftovers");
                b.enabled = true;
                said.Add($"{b.GetType().Name} on {b.name}");
            }
            return said;
        }

        // These colliders back in the part's cloth, each cloth its own kind, only those in `only` when given.
        static void Collide(Transform root, Regex part, IEnumerable<Component> colliders, ICollection<Behaviour> only)
        {
            var set = colliders.ToList();
            if (set.Count == 0) return;
            foreach (var b in PairCloth(root, part))
            {
                if (only != null && !only.Contains(b)) continue;
                bool magica = b.GetType().Name == "MagicaCloth";
                var so = new SerializedObject(b);
                var list = so.FindProperty(magica ? "serializeData.colliderCollisionConstraint.colliderList" : "m_Colliders");
                if (list == null || !list.isArray) continue;
                var have = Enumerable.Range(0, list.arraySize).Select(i => list.GetArrayElementAtIndex(i).objectReferenceValue as Component).ToList();
                var want = have.Concat(set.Where(c => !have.Contains(c) && c.GetType().Name.StartsWith("Magica") == magica)).ToList();
                if (want.Count == have.Count) continue;
                list.arraySize = want.Count;
                for (int i = 0; i < want.Count; i++) list.GetArrayElementAtIndex(i).objectReferenceValue = want[i];
                so.ApplyModifiedProperties();
            }
        }

        static bool IsCollider(Component c) => c != null && (c.GetType().Name == "MagicaCapsuleCollider" || c.GetType().Name == "MagicaSphereCollider" || c.GetType().Name == "DynamicBoneCollider"
                                                            || c.GetType().Name == "MagicaPlaneCollider" || c.GetType().Name == "DynamicBonePlaneCollider");

        static bool IsPlane(Component c) => c.GetType().Name == "MagicaPlaneCollider" || c.GetType().Name == "DynamicBonePlaneCollider";

        // "<type> <nth of its type there> <path>" back to the cloth or dynamic bone.
        static Behaviour ClothAt(Transform root, string mark)
        {
            var bits = mark.Split(new[] { ' ' }, 3);
            if (bits.Length < 3 || !int.TryParse(bits[1], out int nth)) return null;
            // By path, not Find: a slash in a name reads as missing to Find.
            var at = root.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => AnimationUtility.CalculateTransformPath(t, root) == bits[2]);
            return at != null ? at.GetComponents<Behaviour>().Where(x => x != null && x.GetType().Name == bits[0]).ElementAtOrDefault(nth) : null;
        }

        // A mark's ball back to the size it keeps: "<size> <type> <nth> <path>".
        static void Unshrink(Transform root, string mark)
        {
            var bits = mark.Substring(RadiusMark.Length).Split(new[] { ' ' }, 4);
            if (bits.Length < 4 || !float.TryParse(bits[0], NumberStyles.Float, CultureInfo.InvariantCulture, out float size) || !int.TryParse(bits[2], out int nth)) return;
            var at = root.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => AnimationUtility.CalculateTransformPath(t, root) == bits[3]);
            var b = at != null ? at.GetComponents<Behaviour>().Where(x => x != null && x.GetType().Name == bits[1]).ElementAtOrDefault(nth) : null;
            if (b == null) return;
            var so = new SerializedObject(b);
            var r = so.FindProperty(bits[1] == "MagicaCloth" ? "serializeData.radius.value" : "m_Radius");
            if (r == null) return;
            r.floatValue = size;
            so.ApplyModifiedProperties();
        }
    }
}
#endif
