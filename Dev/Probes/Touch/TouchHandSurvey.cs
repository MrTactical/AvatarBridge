// Measures real avatar hands for the Touch dent's guessed hand: every humanoid ChilloutVR avatar
// prefab in the project, posed into each of ChilloutVR's gestures with the CCK's own hand clips.
// Read only: prefabs are loaded and unloaded, never saved.
//
//   -executeMethod AvatarBridge.Regression.TouchHandSurvey.Run -thOut <dir>
//
// Writes <dir>/<project>.tsv, one row per avatar, side, gesture and finger point, in the hand's
// own frame (f along the hand to the middle knuckle, t toward the thumb, p toward the palm) and
// in units of the avatar's viewpoint height, which is what the player arrays' root w carries.
// Also body rows (where the shoulder sits from the chest). And <dir>/<project>.skin.bin: the posed
// hand's skin in every gesture as voxels in the same frame, which the template takes its fingertips,
// finger thickness and palm from and is scored against.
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

            using var skinOut = new BinaryWriter(File.Create(Path.Combine(outDir, project + ".skin.bin")));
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
                    if (Measure(project, name, root, animator, view, poses, rows, skinOut)) measured++;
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
            Dictionary<(int, bool), List<(int, float)>> poses, StringBuilder rows, BinaryWriter skinOut)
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
                // Skin only for hands near the usual size (wrist to middle knuckle about 0.062 eye heights):
                // the template drops the rest, and a hand ten times too big fills millions of voxels.
                float knuckle = (middle.position - o).magnitude / view;
                var skin = knuckle > 0.035f && knuckle < 0.1f ? SkinPrep(animator, right, hand) : null;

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
                    if (skin != null) SkinSample(skin, o, f, t, p, view, skinOut, avatar, right, Gestures[g].value);
                }
            }
            pose.muscles = rest;
            handler.SetHumanPose(ref pose);
            handler.Dispose();
            return any;
        }

        // The hand's skin: triangles of every skinned mesh whose three corners the hand or a finger bone
        // owns most, sampled finer than the voxel and kept as voxels in the hand frame. Code per voxel:
        // 0 palm, 1 + finger * 3 + segment for the fingers, thumb first.
        const float Voxel = 0.0015f;   // viewpoint heights, about 2.3 mm at 1.55 m

        class SkinPart
        {
            public SkinnedMeshRenderer Smr;
            public Vector3[] Verts;
            public BoneWeight[] Weights;
            public int[] Tris;
            public sbyte[] Code;
        }

        static List<SkinPart> SkinPrep(Animator animator, bool right, Transform hand)
        {
            string prefix = right ? "Right" : "Left";
            var code = new Dictionary<Transform, sbyte> { [hand] = 0 };
            for (int f = 0; f < 5; f++)
                for (int j = 0; j < 3; j++)
                {
                    if (!Enum.TryParse(prefix + Fingers[f] + Joints[j], out HumanBodyBones hb)) continue;
                    var bone = animator.GetBoneTransform(hb);
                    if (bone != null) code[bone] = (sbyte) (1 + f * 3 + j);
                }
            var parts = new List<SkinPart>();
            foreach (var smr in animator.GetComponentsInChildren<SkinnedMeshRenderer>(false))
            {
                if (!smr.enabled || smr.sharedMesh == null) continue;
                var mesh = smr.sharedMesh;
                var bones = smr.bones;
                var weights = mesh.boneWeights;
                if (weights.Length != mesh.vertexCount) continue;
                var vc = new sbyte[weights.Length];
                bool any = false;
                for (int i = 0; i < weights.Length; i++)
                {
                    int bi = weights[i].boneIndex0;
                    vc[i] = bi >= 0 && bi < bones.Length && bones[bi] != null && code.TryGetValue(bones[bi], out sbyte c) ? c : (sbyte) -1;
                    any |= vc[i] >= 0;
                }
                if (!any) continue;
                var tris = new List<int>();
                for (int s = 0; s < mesh.subMeshCount; s++)
                {
                    if (mesh.GetTopology(s) != MeshTopology.Triangles) continue;
                    var tri = mesh.GetTriangles(s);
                    for (int k = 0; k + 2 < tri.Length; k += 3)
                        if (vc[tri[k]] >= 0 && vc[tri[k + 1]] >= 0 && vc[tri[k + 2]] >= 0)
                        {
                            tris.Add(tri[k]);
                            tris.Add(tri[k + 1]);
                            tris.Add(tri[k + 2]);
                        }
                }
                if (tris.Count > 0)
                    parts.Add(new SkinPart { Smr = smr, Verts = mesh.vertices, Weights = weights, Tris = tris.ToArray(), Code = vc });
            }
            return parts;
        }

        static void SkinSample(List<SkinPart> parts, Vector3 o, Vector3 f, Vector3 t, Vector3 p, float view,
            BinaryWriter w, string avatar, bool right, float gesture)
        {
            var voxels = new Dictionary<long, sbyte>();
            float step = Voxel * view * 0.7f, scale = 1 / (view * Voxel);
            foreach (var part in parts)
            {
                var bones = part.Smr.bones;
                var bind = part.Smr.sharedMesh.bindposes;
                var mats = new Matrix4x4[bones.Length];
                for (int b = 0; b < bones.Length; b++)
                    mats[b] = bones[b] != null && b < bind.Length ? bones[b].localToWorldMatrix * bind[b] : Matrix4x4.zero;
                var skinned = new Dictionary<int, Vector3>();
                Vector3 At(int i)
                {
                    if (skinned.TryGetValue(i, out var v)) return v;
                    var bw = part.Weights[i];
                    var x = part.Verts[i];
                    v = mats[bw.boneIndex0].MultiplyPoint3x4(x) * bw.weight0 + mats[bw.boneIndex1].MultiplyPoint3x4(x) * bw.weight1 +
                        mats[bw.boneIndex2].MultiplyPoint3x4(x) * bw.weight2 + mats[bw.boneIndex3].MultiplyPoint3x4(x) * bw.weight3;
                    return skinned[i] = v;
                }
                for (int k = 0; k < part.Tris.Length; k += 3)
                {
                    int ia = part.Tris[k], ib = part.Tris[k + 1], ic = part.Tris[k + 2];
                    Vector3 a = At(ia) - o, b = At(ib) - o, c = At(ic) - o;
                    float edge = Mathf.Max((b - a).magnitude, Mathf.Max((c - a).magnitude, (c - b).magnitude));
                    int n = Mathf.Clamp(Mathf.CeilToInt(edge / step), 1, 64);
                    for (int i = 0; i <= n; i++)
                        for (int j = 0; i + j <= n; j++)
                        {
                            float u = i / (float) n, v = j / (float) n, s = 1 - u - v;
                            Vector3 q = a * s + b * u + c * v;
                            int x = Mathf.RoundToInt(Vector3.Dot(q, f) * scale), y = Mathf.RoundToInt(Vector3.Dot(q, t) * scale),
                                z = Mathf.RoundToInt(Vector3.Dot(q, p) * scale);
                            if (Math.Abs(x) > 200 || Math.Abs(y) > 200 || Math.Abs(z) > 200) continue;   // 0.3 eye heights
                            long key = ((long) (x + 32768) << 32) | ((long) (y + 32768) << 16) | (long) (z + 32768);
                            if (!voxels.ContainsKey(key))
                                voxels[key] = s >= u && s >= v ? part.Code[ia] : u >= v ? part.Code[ib] : part.Code[ic];
                        }
                }
            }
            w.Write(avatar);
            w.Write((byte) (right ? 1 : 0));
            w.Write((sbyte) gesture);
            w.Write(view);
            w.Write(voxels.Count);
            foreach (var kv in voxels)
            {
                w.Write((short) ((kv.Key >> 32) - 32768));
                w.Write((short) (((kv.Key >> 16) & 0xffff) - 32768));
                w.Write((short) ((kv.Key & 0xffff) - 32768));
                w.Write(kv.Value);
            }
        }
    }
}
#endif
