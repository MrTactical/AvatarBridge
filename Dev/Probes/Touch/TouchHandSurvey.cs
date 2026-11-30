// Measures real avatar hands for the Touch dent's guessed hand: every humanoid ChilloutVR avatar
// prefab in the project, posed into each of ChilloutVR's gestures with the CCK's own hand clips.
// Read only: prefabs are loaded and unloaded, never saved.
//
//   -executeMethod AvatarBridge.Regression.TouchHandSurvey.Run -thOut <dir>
//
// Writes <dir>/<project>.tsv, one row per avatar, side, gesture and finger point, in the hand's
// own frame (f along the hand to the middle knuckle, t toward the thumb, p toward the palm) and
// in units of the avatar's viewpoint height, which is what the player arrays' root w carries.
// Also body rows (where the shoulder sits from the chest) and thickness rows (finger radius and
// palm skin, from the meshes the bones skin).
#if UNITY_EDITOR && CVR_CCK_EXISTS
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using ABI.CCK.Components;
using UnityEditor;
using UnityEngine;

namespace AvatarBridge.Regression
{
    public static class TouchHandSurvey
    {
        // ChilloutVR's gesture value in the hand's w, and the CCK clip that poses it.
        static readonly (float value, string clip)[] Gestures =
        {
            (-1, "Open"), (0, "Relaxed"), (1, "Fist"), (2, "Thumbsup"),
            (3, "Gun"), (4, "Point"), (5, "Peace"), (6, "Rocknroll"),
        };
        const string ClipDir = "Assets/CVR.CCK/Assets/Avatar/Animations/Hands/";
        static readonly string[] Fingers = { "Thumb", "Index", "Middle", "Ring", "Little" };
        static readonly string[] Joints = { "Proximal", "Intermediate", "Distal", "Tip" };

        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        static void Log(string s) => Debug.Log("[TouchHandSurvey] " + s);

        static string Arg(string name)
        {
            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, name);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        }

        public static void Run()
        {
            int code = 0;
            try { Survey(Arg("-thOut") ?? "D:/Claude/scratch/touch-hands"); }
            catch (Exception e) { Debug.LogException(e); code = 1; }
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        static string F(float x) => float.IsNaN(x) ? "nan" : x.ToString("0.#####", Inv);

        static void Survey(string outDir)
        {
            Directory.CreateDirectory(outDir);
            string project = new DirectoryInfo(Path.GetDirectoryName(Application.dataPath)).Name;

            // Muscle values per gesture and side, from the CCK's clips.
            var muscleIndex = new Dictionary<string, int>();
            for (int i = 0; i < HumanTrait.MuscleCount; i++) muscleIndex[HumanTrait.MuscleName[i]] = i;
            var poses = new Dictionary<(int, bool), List<(int, float)>>();
            for (int g = 0; g < Gestures.Length; g++)
            {
                foreach (bool right in new[] { false, true })
                {
                    string path = ClipDir + "Hand" + (right ? "Right" : "Left") + Gestures[g].clip + ".anim";
                    var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
                    if (clip == null) { Log("FAIL no clip " + path); return; }
                    var values = new List<(int, float)>();
                    foreach (var b in AnimationUtility.GetCurveBindings(clip))
                    {
                        string name = b.propertyName.Replace("RightHand.", "Right ").Replace("LeftHand.", "Left ").Replace('.', ' ');
                        if (!muscleIndex.TryGetValue(name, out int m)) continue;
                        values.Add((m, AnimationUtility.GetEditorCurve(clip, b).Evaluate(0)));
                    }
                    poses[(g, right)] = values;
                }
            }

            // Avatar prefabs: the text holds CVRAvatar's script GUID. Variants are skipped.
            string avatarScript = AssetDatabase.FindAssets("CVRAvatar t:MonoScript")
                .Select(AssetDatabase.GUIDToAssetPath)
                .Where(p => Path.GetFileNameWithoutExtension(p) == "CVRAvatar")
                .Select(AssetDatabase.AssetPathToGUID).FirstOrDefault();
            if (string.IsNullOrEmpty(avatarScript)) { Log("FAIL CVRAvatar script not found"); return; }
            var prefabs = AssetDatabase.FindAssets("t:Prefab", new[] { "Assets" })
                .Select(AssetDatabase.GUIDToAssetPath)
                .Where(p => !p.Contains("/AvatarBridge/") && File.ReadAllText(p).Contains("guid: " + avatarScript))
                .OrderBy(p => p).ToList();
            Log($"{project}: {prefabs.Count} avatar prefabs");

            var rows = new StringBuilder();
            rows.AppendLine("project\tavatar\tkind\tside\tgesture\tname\tf\tt\tp\textra");
            var seen = new HashSet<string>();
            int measured = 0;
            foreach (var path in prefabs)
            {
                GameObject root = null;
                try
                {
                    root = PrefabUtility.LoadPrefabContents(path);
                    var animator = root.GetComponent<Animator>();
                    var cvr = root.GetComponent<CVRAvatar>();
                    if (animator == null || animator.avatar == null || !animator.avatar.isHuman || cvr == null) continue;
                    // One row set per rig: converted copies share their source's Avatar asset.
                    string key = AssetDatabase.GetAssetPath(animator.avatar) + "|" + animator.avatar.name;
                    if (!seen.Add(key)) continue;
                    float view = cvr.viewPosition.y * root.transform.lossyScale.y;
                    if (view < 0.05f) continue;
                    string name = Path.GetFileNameWithoutExtension(path);
                    if (Measure(project, name, root, animator, view, poses, rows)) measured++;
                }
                catch (Exception e) { Log($"skip {path}: {e.GetType().Name} {e.Message}"); }
                finally
                {
                    if (root != null) PrefabUtility.UnloadPrefabContents(root);
                }
            }
            string file = Path.Combine(outDir, project + ".tsv");
            File.WriteAllText(file, rows.ToString());
            Log($"{project}: {measured} rigs measured into {file}");
        }

        // An end bone, when the rig has one; otherwise the caller extrapolates the last segment.
        static Transform Tip(Transform distal, out bool estimated)
        {
            estimated = distal.childCount == 0;
            return estimated ? null : distal.GetChild(0);
        }

        static bool Measure(string project, string avatar, GameObject root, Animator animator, float view,
            Dictionary<(int, bool), List<(int, float)>> poses, StringBuilder rows)
        {
            var handler = new HumanPoseHandler(animator.avatar, animator.transform);
            var pose = new HumanPose();
            handler.GetHumanPose(ref pose);
            var rest = (float[]) pose.muscles.Clone();
            bool any = false;

            void Row(string kind, string side, string gesture, string name, Vector3 v, string extra = "")
            {
                rows.Append(project).Append('\t').Append(avatar).Append('\t').Append(kind).Append('\t').Append(side).Append('\t')
                    .Append(gesture).Append('\t').Append(name).Append('\t').Append(F(v.x)).Append('\t').Append(F(v.y)).Append('\t')
                    .Append(F(v.z)).Append('\t').Append(extra).Append('\n');
            }

            // Body: where the upper arms sit from the chest bones, up and out, over the viewpoint height.
            var head = animator.GetBoneTransform(HumanBodyBones.Head);
            foreach (var (chestBone, label) in new[] { (HumanBodyBones.Chest, "chest"), (HumanBodyBones.UpperChest, "upperchest") })
            {
                var chest = animator.GetBoneTransform(chestBone);
                if (chest == null || head == null) continue;
                Vector3 up = (head.position - chest.position).normalized;
                foreach (var (arm, side) in new[] { (HumanBodyBones.LeftUpperArm, "L"), (HumanBodyBones.RightUpperArm, "R") })
                {
                    var a = animator.GetBoneTransform(arm);
                    if (a == null) continue;
                    Vector3 o = a.position - chest.position;
                    float u = Vector3.Dot(o, up);
                    Row("body", side, "", "shoulder_from_" + label,
                        new Vector3(u / view, (o - up * u).magnitude / view, (head.position - chest.position).magnitude / view));
                }
            }

            foreach (bool right in new[] { false, true })
            {
                string side = right ? "R" : "L";
                string prefix = right ? "Right" : "Left";
                var hand = animator.GetBoneTransform(right ? HumanBodyBones.RightHand : HumanBodyBones.LeftHand);
                Transform Bone(string finger, string joint) =>
                    Enum.TryParse(prefix + finger + joint, out HumanBodyBones b) ? animator.GetBoneTransform(b) : null;
                var middle = Bone("Middle", "Proximal");
                var index = Bone("Index", "Proximal");
                var little = Bone("Little", "Proximal");
                if (hand == null || middle == null || index == null || little == null) continue;

                // The hand's frame, from bones the gestures never move.
                Vector3 o = hand.position;
                Vector3 f = (middle.position - o).normalized;
                Vector3 t = index.position - little.position;
                t = (t - f * Vector3.Dot(t, f)).normalized;
                Vector3 p = right ? Vector3.Cross(f, t) : Vector3.Cross(t, f);
                Vector3 Local(Vector3 w) { Vector3 d = w - o; return new Vector3(Vector3.Dot(d, f), Vector3.Dot(d, t), Vector3.Dot(d, p)) / view; }

                for (int g = 0; g < Gestures.Length; g++)
                {
                    var muscles = (float[]) rest.Clone();
                    foreach (var (m, value) in poses[(g, right)]) muscles[m] = value;
                    pose.muscles = muscles;
                    handler.SetHumanPose(ref pose);
                    string gesture = Gestures[g].value.ToString(Inv);
                    foreach (var finger in Fingers)
                    {
                        Transform prox = Bone(finger, "Proximal"), mid = Bone(finger, "Intermediate"), dist = Bone(finger, "Distal");
                        if (prox == null || mid == null || dist == null) continue;
                        var end = Tip(dist, out bool estimated);
                        Vector3 tip = end != null ? end.position : dist.position + (dist.position - mid.position) * 0.75f;
                        Row("joint", side, gesture, finger + "Proximal", Local(prox.position));
                        Row("joint", side, gesture, finger + "Intermediate", Local(mid.position));
                        Row("joint", side, gesture, finger + "Distal", Local(dist.position));
                        Row("joint", side, gesture, finger + "Tip", Local(tip), estimated ? "estimated" : "bone");
                        any = true;
                    }
                }

                // Thickness, in the open pose: skin vertices each finger bone and the hand bone own.
                var open = (float[]) rest.Clone();
                foreach (var (m, value) in poses[(0, right)]) open[m] = value;
                pose.muscles = open;
                handler.SetHumanPose(ref pose);
                Thickness(animator, right, hand, f, t, p, view, (name, v, extra) => Row("thick", side, "-1", name, v, extra));
            }
            pose.muscles = rest;
            handler.SetHumanPose(ref pose);
            handler.Dispose();
            return any;
        }

        // Finger radius: median distance from the bone segment of the vertices that bone owns most.
        // Palm: the 10th and 90th percentile of those the hand bone owns, along p (palm side
        // positive) and along t (width).
        static void Thickness(Animator animator, bool right, Transform hand, Vector3 f, Vector3 t, Vector3 p, float view,
            Action<string, Vector3, string> row)
        {
            string prefix = right ? "Right" : "Left";
            var owner = new Dictionary<Transform, string>();
            var segEnd = new Dictionary<Transform, Transform>();
            owner[hand] = "Palm";
            foreach (var finger in Fingers)
            {
                Transform[] chain = new Transform[3];
                for (int j = 0; j < 3; j++)
                    chain[j] = Enum.TryParse(prefix + finger + Joints[j], out HumanBodyBones b) ? animator.GetBoneTransform(b) : null;
                for (int j = 0; j < 3; j++)
                {
                    if (chain[j] == null) continue;
                    owner[chain[j]] = finger + Joints[j];
                    segEnd[chain[j]] = j < 2 ? chain[j + 1] : (chain[j].childCount > 0 ? chain[j].GetChild(0) : null);
                }
            }

            var dist = new Dictionary<string, List<float>>();
            var palmP = new List<float>();
            var palmT = new List<float>();
            foreach (var smr in animator.GetComponentsInChildren<SkinnedMeshRenderer>(false))
            {
                if (!smr.enabled || smr.sharedMesh == null) continue;
                var bones = smr.bones;
                var weights = smr.sharedMesh.boneWeights;
                if (weights == null || weights.Length == 0) continue;
                bool touches = false;
                foreach (var b in bones) if (b != null && owner.ContainsKey(b)) { touches = true; break; }
                if (!touches) continue;

                // Skinned by hand from the bind poses: BakeMesh's output space read wrong on half the rigs.
                var verts = smr.sharedMesh.vertices;
                var bind = smr.sharedMesh.bindposes;
                var mats = new Matrix4x4[bones.Length];
                for (int b = 0; b < bones.Length; b++)
                    mats[b] = bones[b] != null && b < bind.Length ? bones[b].localToWorldMatrix * bind[b] : Matrix4x4.zero;
                Vector3 Skin(BoneWeight w, Vector3 v) =>
                    mats[w.boneIndex0].MultiplyPoint3x4(v) * w.weight0 + mats[w.boneIndex1].MultiplyPoint3x4(v) * w.weight1 +
                    mats[w.boneIndex2].MultiplyPoint3x4(v) * w.weight2 + mats[w.boneIndex3].MultiplyPoint3x4(v) * w.weight3;

                for (int i = 0; i < verts.Length && i < weights.Length; i++)
                {
                    var w = weights[i];
                    if (w.weight0 < 0.5f) continue;
                    int bi = w.boneIndex0;
                    if (bi < 0 || bi >= bones.Length || bones[bi] == null || !owner.TryGetValue(bones[bi], out string what)) continue;
                    Vector3 at = Skin(w, verts[i]);
                    if (what == "Palm")
                    {
                        Vector3 d = at - hand.position;
                        palmP.Add(Vector3.Dot(d, p) / view);
                        palmT.Add(Vector3.Dot(d, t) / view);
                        continue;
                    }
                    var a = bones[bi].position;
                    var bEnd = segEnd[bones[bi]];
                    Vector3 b2 = bEnd != null ? bEnd.position : a;
                    Vector3 ab = b2 - a;
                    float u = ab.sqrMagnitude > 1e-10f ? Mathf.Clamp01(Vector3.Dot(at - a, ab) / ab.sqrMagnitude) : 0;
                    if (!dist.TryGetValue(what, out var list)) dist[what] = list = new List<float>();
                    list.Add((at - (a + ab * u)).magnitude / view);
                }
            }

            float Pct(List<float> l, float q) { if (l.Count == 0) return float.NaN; l.Sort(); return l[Mathf.Clamp((int) (q * (l.Count - 1)), 0, l.Count - 1)]; }
            foreach (var kv in dist)
                row(kv.Key, new Vector3(Pct(kv.Value, 0.5f), Pct(kv.Value, 0.25f), Pct(kv.Value, 0.75f)), "n=" + kv.Value.Count);
            if (palmP.Count > 0)
            {
                row("PalmP", new Vector3(Pct(palmP, 0.1f), Pct(palmP, 0.5f), Pct(palmP, 0.9f)), "n=" + palmP.Count);
                row("PalmT", new Vector3(Pct(palmT, 0.1f), Pct(palmT, 0.5f), Pct(palmT, 0.9f)), "n=" + palmT.Count);
            }
        }
    }
}
#endif
