#if CVR_CCK_EXISTS
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace AvatarBridge.Regression
{
    // Shapes with in-between frames, or one frame at a weight other than 100. Unity blends the
    // two frames either side of the weight; a bake that held the last frame scaled in a
    // straight line put the plug's vertices elsewhere at any other weight, and it tore when bent.
    // The bake read back the way the deform reads it must land on Unity's own skinning at every
    // weight, held shapes folded in and all.
    public static class YapsShapeFramesTest
    {
        const string Dir = "Assets/__YapsShapeFramesTest";
        const string Tag = "[YapsShapeFramesTest] ";

        public static void Run()
        {
            int fail = 0;
            int Check(string label, bool ok)
            {
                Debug.Log(Tag + (ok ? "ok   " : "FAIL ") + label);
                return ok ? 0 : 1;
            }

            GameObject root = null;
            try
            {
                fail += Rule(Check);
                fail += HalfRoundTrip(Check);

                root = new GameObject("__YapsShapeFramesTest");
                var bone = new GameObject("Plug").transform;
                bone.SetParent(root.transform, false);
                const int n = 12;
                var mesh = new Mesh { name = "ShapeFramesStrip" };
                var vertices = new Vector3[n];
                var weights = new BoneWeight[n];
                for (int i = 0; i < n; i++)
                {
                    vertices[i] = new Vector3(i % 2 == 0 ? 0.01f : -0.01f, 0f, i * 0.05f);
                    weights[i] = new BoneWeight { boneIndex0 = 0, weight0 = 1f };
                }
                mesh.vertices = vertices;
                // UVs, or the tangents come out zero and no frame is recovered on the GPU.
                mesh.uv = vertices.Select(x => new Vector2(x.x * 10f, x.z)).ToArray();
                var triangles = new int[(n - 2) * 3];
                // One winding throughout, or a vertex between opposite faces gets a zero normal.
                for (int t = 0; t < n - 2; t++)
                {
                    triangles[t * 3] = t % 2 == 0 ? t : t + 1;
                    triangles[t * 3 + 1] = t % 2 == 0 ? t + 1 : t;
                    triangles[t * 3 + 2] = t + 2;
                }
                mesh.triangles = triangles;
                mesh.RecalculateNormals();
                mesh.RecalculateTangents();
                mesh.boneWeights = weights;
                mesh.bindposes = new[] { bone.worldToLocalMatrix * root.transform.localToWorldMatrix };

                Vector3[] At(int[] ids, Vector3 d) { var a = new Vector3[n]; foreach (int i in ids) a[i] = d; return a; }
                var tip = new[] { 8, 9, 10, 11 };
                // Three frames, each moving and turning the tip its own way.
                mesh.AddBlendShapeFrame("Out", 35f, At(tip, new Vector3(0.05f, 0, 0)), At(tip, new Vector3(0.6f, 0, 0)), null);
                mesh.AddBlendShapeFrame("Out", 60f, At(tip, new Vector3(0, 0.05f, 0)), At(tip, new Vector3(0, 0.6f, 0)), null);
                mesh.AddBlendShapeFrame("Out", 100f, At(tip, new Vector3(0, 0, 0.1f)), At(tip, new Vector3(0.3f, 0.3f, 0)), null);
                mesh.AddBlendShapeFrame("Half", 50f, At(new[] { 6 }, new Vector3(0.02f, 0, 0)), At(new[] { 6 }, new Vector3(0, 0.5f, 0)), null);
                mesh.AddBlendShapeFrame("Plain", 100f, At(new[] { 4 }, new Vector3(0, 0.03f, 0)), null, null);
                // Held and not baked: folded into the rest pose at its in-between weight.
                mesh.AddBlendShapeFrame("HeldFrames", 30f, At(new[] { 2 }, new Vector3(0.04f, 0, 0)), null, null);
                mesh.AddBlendShapeFrame("HeldFrames", 100f, At(new[] { 2 }, new Vector3(0, 0.04f, 0)), null, null);

                var skin = root.AddComponent<SkinnedMeshRenderer>();
                skin.sharedMesh = mesh;
                skin.bones = new[] { bone };
                skin.rootBone = bone;
                skin.SetBlendShapeWeight(3, 50f);

                var wanted = new[] { "Out", "Half", "Plain" };
                var result = YapsBaker.Bake(skin, bone, Dir, null, out string failure, wanted, keepPixels: true);
                fail += Check($"the strip bakes ({failure ?? "ok"})", result != null && result.Pixels != null);
                if (result == null || result.Pixels == null) throw new Exception("no bake");
                fail += Check($"the shape entries are halves, two to a texel (header {result.Pixels[0]})", result.Pixels[0] < 0f);
                var px = YapsBaker.Unpack(result.Pixels, result.VertexCount, result.Shapes.Count);
                fail += Check($"...so the bake is smaller than its floats ({result.Pixels.Length} texels for {px.Length})",
                    result.Pixels.Length < px.Length);
                int total = result.VertexCount, first = result.First, slots = result.Shapes.Count;
                int table = (int) px[0];
                fail += Check($"the header points at a frame table ({table})", table > 0);
                int Record(string shape) => (int) px[table + 1 + result.Shapes.IndexOf(shape)];
                fail += Check("a plain shape (one frame at 100) has no record", Record("Plain") == 0);
                fail += Check("an in-between shape and an off-100 one have records", Record("Out") > 0 && Record("Half") > 0);

                // The deform's read: blocks and shares per slot at a material weight.
                List<(int block, float share)> Reads(int s, float w)
                {
                    var reads = new List<(int, float)>();
                    if (w <= 0.0001f) return reads;
                    int record = (int) px[table + 1 + s];
                    if (record == 0) { reads.Add((s, Mathf.Clamp01(w))); return reads; }
                    record += table;
                    int frames = (int) px[record];
                    int earlier = (int) px[record + frames + 1];
                    var share = YapsBaker.FrameShares(Enumerable.Range(0, frames).Select(f => px[record + 1 + f]).ToArray(), w * 100f);
                    for (int f = 0; f < frames; f++)
                        if (share[f] != 0f) reads.Add((f + 1 == frames ? s : earlier + f, share[f]));
                    return reads;
                }
                Vector3 F3(int i) => new Vector3(px[i], px[i + 1], px[i + 2]);

                float worstMm = 0f, worstDeg = 0f;
                foreach (float w in new[] { 0f, 10f, 20f, 35f, 47.5f, 50f, 60f, 80f, 100f, 130f })
                {
                    foreach (string shape in wanted) skin.SetBlendShapeWeight(mesh.GetBlendShapeIndex(shape), w);
                    var live = new Mesh();
                    skin.BakeMesh(live, true);
                    // Into the bake's own frame, fitted to the shaft rather than the mesh's axes.
                    var toPlug = Quaternion.Inverse(result.Rotation);
                    var unityP = live.vertices.Select(x => toPlug * (root.transform.TransformPoint(x) - result.Origin)).ToArray();
                    var unityN = live.normals.Select(x => toPlug * root.transform.TransformDirection(x)).ToArray();
                    for (int v = first; v < first + total; v++)
                    {
                        int e = v - first, at = 1 + e * 10;
                        Vector3 p = F3(at), nrm = F3(at + 3);
                        for (int s = 0; s < slots; s++)
                            foreach (var (block, share) in Reads(s, w * 0.01f))
                            {
                                int sa = 1 + total * 10 + block * total * 9 + e * 9;
                                p += F3(sa) * share;
                                nrm += F3(sa + 3) * share;
                            }
                        float mm = (p - unityP[v]).magnitude * 1000f, deg = Vector3.Angle(nrm, unityN[v]);
                        if (mm > 0.01f || deg > 0.05f)
                            Debug.Log(Tag + $"  vertex {v} at {w}: bake {p.x:0.00000} {p.y:0.00000} {p.z:0.00000} unity {unityP[v].x:0.00000} {unityP[v].y:0.00000} {unityP[v].z:0.00000}, {deg:0.000} deg");
                        worstMm = Mathf.Max(worstMm, mm);
                        worstDeg = Mathf.Max(worstDeg, deg);
                    }
                    UnityEngine.Object.DestroyImmediate(live);
                }
                // Halves: up to 1/2048 of the 100 mm frame per axis, the bar twice that.
                fail += Check($"the bake read as the deform reads it lands on Unity's skin at 0 to 130 (worst {worstMm:0.0000} mm)", worstMm < 0.11f);
                fail += Check($"...and turns the normals as Unity does (worst {worstDeg:0.000} deg)", worstDeg < 0.1f);

                // The include itself, on the GPU: every shaft vertex recovers the plug's own root.
                // Read twice: the halves as baked, then the same values as floats, the format of
                // every bake before halves, which must read as it did.
                var readback = new Material(Shader.Find("Hidden/AvatarBridge/YapsRootReadback"));
                YapsBaker.Apply(result, readback, true);
                var asFloats = new float[YapsBaker.Texels(px.Length, out int floatWidth)];
                Array.Copy(px, asFloats, px.Length);
                var floatBake = YapsBaker.BakeTexture(asFloats, floatWidth);
                float worstRoot = 0f, worstPair = 0f;
                int refused = 0, read = 0;
                foreach (float w in new[] { 0f, 20f, 35f, 47.5f, 60f, 80f, 100f, 130f })
                {
                    foreach (string shape in wanted) skin.SetBlendShapeWeight(mesh.GetBlendShapeIndex(shape), w);
                    readback.SetVector("_YAPS_ShapeWeights", new Vector4(w * 0.01f, w * 0.01f, w * 0.01f, 0f));
                    readback.SetTexture("_YAPS_Bake", result.Bake);
                    var roots = HeldShapeFrameProbe.GpuRoots(skin, readback);
                    readback.SetTexture("_YAPS_Bake", floatBake);
                    var asRead = HeldShapeFrameProbe.GpuRoots(skin, readback);
                    if (roots == null || asRead == null) break;
                    read++;
                    for (int v = first + 1; v < first + total; v++)
                    {
                        worstPair = Mathf.Max(worstPair, ((Vector3) roots[v] - (Vector3) asRead[v]).magnitude * 1000f);
                        float off = ((Vector3) roots[v] - result.Origin).magnitude * 1000f;
                        if (roots[v].w < 1.5f || off > 0.1f)
                            Debug.Log(Tag + $"  at {w} vertex {v}: root {roots[v].x:0.0000} {roots[v].y:0.0000} {roots[v].z:0.0000} recovered {roots[v].w}, plug origin {result.Origin:F4}");
                        if (roots[v].w < 1.5f) { refused++; continue; }
                        worstRoot = Mathf.Max(worstRoot, off);
                    }
                }
                UnityEngine.Object.DestroyImmediate(readback);
                UnityEngine.Object.DestroyImmediate(floatBake);
                fail += Check($"on the GPU the deform recovers the plug's root from every vertex at 0 to 130 " +
                              $"(worst {worstRoot:0.000} mm, {refused} refused, {read} of 8 weights read)", read == 8 && refused == 0 && worstRoot < 0.1f);
                fail += Check($"...and reads the same values stored as floats alike (worst {worstPair:0.0000} mm apart)", read == 8 && worstPair < 0.001f);

                // Two at once grows the bake for copied vertices; the frame table moves whole.
                var from = new[] { first + 8, first + 9 };
                var packed = YapsDuplicate.ExtendBake(result.Pixels, total, first, from, slots, out _);
                fail += Check("the grown bake keeps its halves", packed[0] < 0f);
                var grown = YapsBaker.Unpack(packed, total + from.Length, slots);
                var grownFloats = YapsDuplicate.ExtendBake(px, total, first, from, slots, out _);
                fail += Check("...and a bake in floats grows in floats to the same values",
                    grownFloats[0] >= 0f && Enumerable.Range(0, grown.Length).All(i => grownFloats[i] == grown[i]));
                int blocks = (table - 1 - total * 10) / (total * 9);
                int grownTotal = total + from.Length, grownTable = (int) grown[0];
                int length = (int) px[table];
                fail += Check($"the grown bake's header points past its {blocks} blocks",
                    grownTable == 1 + grownTotal * 10 + blocks * grownTotal * 9);
                fail += Check("...and the table comes across unchanged",
                    Enumerable.Range(0, length).All(i => grown[grownTable + i] == px[table + i]));
                int lastEarlier = blocks - 1;
                fail += Check("...and a copied vertex keeps an earlier frame's deltas",
                    Enumerable.Range(0, 9).All(i => grown[1 + grownTotal * 10 + lastEarlier * grownTotal * 9 + total * 9 + i]
                                                 == px[1 + total * 10 + lastEarlier * total * 9 + (from[0] - first) * 9 + i]));
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                fail++;
            }
            finally
            {
                if (root != null) UnityEngine.Object.DestroyImmediate(root);
                AssetDatabase.DeleteAsset(Dir);
            }

            Debug.Log(fail == 0
                ? Tag + "PASS: a bake follows a shape's frames as Unity does."
                : Tag + $"FAIL: {fail} case(s) wrong.");
            if (Application.isBatchMode) EditorApplication.Exit(fail == 0 ? 0 : 1);
        }

        // FrameShares against Unity's own blend, read off a vertex each frame moves along its own axis.
        // Pack and Unpack over values from subnormal to the half range, an odd number of
        // halves and a frame table: every value comes back rounded to the nearest half.
        static int HalfRoundTrip(Func<string, bool, int> check)
        {
            const int count = 1, blocks = 3;
            int start = 1 + count * 10, halves = blocks * count * 9;
            var values = new[] { 0f, 1e-7f, -3e-6f, 6.1e-5f, 0.001f, -0.0123f, 0.05f, 0.0999f, 0.1f, -0.3333f, 1f, 2.71828f,
                                 -17.5f, 123.456f, 1000.1f, -4096.7f, 30000.3f, 65504f, -0.06103f, 0.5f, 0.70711f, -1e-4f, 3e-5f,
                                 7.77f, -0.00042f, 0.0625f, 0.125f };
            var table = new[] { 4f, 0f, 3f, 2f };
            var logical = new float[start + halves + table.Length];
            for (int i = 1; i < start; i++) logical[i] = i * 0.1f;
            Array.Copy(values, 0, logical, start, halves);
            Array.Copy(table, 0, logical, start + halves, table.Length);
            logical[0] = start + halves;
            var texels = YapsBaker.Pack(logical, count, blocks, out _);
            var back = YapsBaker.Unpack(texels, count, blocks);
            int fail = check($"halves pack two to a texel ({texels.Length} texels for {logical.Length} floats)",
                texels.Length == start + (halves + 1) / 2 + table.Length);
            fail += check("...the base entries and the table come back exactly",
                back.Length == logical.Length && back[0] == logical[0]
                && Enumerable.Range(1, start - 1).All(i => back[i] == logical[i])
                && Enumerable.Range(0, table.Length).All(i => back[start + halves + i] == table[i]));
            // Nearest: half a step of the 11-bit significand, or of the subnormal step 2^-24.
            float worst = 0f;
            for (int i = 0; i < halves; i++)
            {
                float x = values[i], err = Mathf.Abs(back[start + i] - x);
                float allowed = Mathf.Max(Mathf.Abs(x) * Mathf.Pow(2f, -11f), Mathf.Pow(2f, -25f)) * 1.0001f;
                worst = Mathf.Max(worst, err / allowed);
            }
            fail += check($"...and each shape value rounds to the nearest half (worst {worst:0.000} of the allowed error)", worst <= 1f);
            return fail;
        }

        static int Rule(Func<string, bool, int> check)
        {
            var go = new GameObject("__frames");
            try
            {
                var mesh = new Mesh { vertices = new[] { Vector3.zero, Vector3.right, Vector3.up }, triangles = new[] { 0, 1, 2 } };
                mesh.boneWeights = Enumerable.Repeat(new BoneWeight { weight0 = 1 }, 3).ToArray();
                mesh.bindposes = new[] { Matrix4x4.identity };
                var axes = new[] { Vector3.right, Vector3.up, Vector3.forward };
                var shapes = new[] { new[] { 35f, 60f, 100f }, new[] { 50f }, new[] { 20f, 80f } };
                for (int s = 0; s < shapes.Length; s++)
                    for (int f = 0; f < shapes[s].Length; f++)
                    {
                        var d = new Vector3[3];
                        d[0] = axes[f];
                        mesh.AddBlendShapeFrame("S" + s, shapes[s][f], d, null, null);
                    }
                var skin = go.AddComponent<SkinnedMeshRenderer>();
                skin.sharedMesh = mesh;
                skin.bones = new[] { go.transform };
                float worst = 0f;
                for (int s = 0; s < shapes.Length; s++)
                    foreach (float w in new[] { -20f, 0f, 10f, 35f, 47.5f, 50f, 60f, 80f, 90f, 100f, 130f })
                    {
                        for (int k = 0; k < shapes.Length; k++) skin.SetBlendShapeWeight(k, k == s ? w : 0f);
                        var baked = new Mesh();
                        skin.BakeMesh(baked, true);
                        var share = YapsBaker.FrameShares(shapes[s], w);
                        var want = Vector3.zero;
                        for (int f = 0; f < share.Length; f++) want += axes[f] * share[f];
                        worst = Mathf.Max(worst, (baked.vertices[0] - want).magnitude);
                        UnityEngine.Object.DestroyImmediate(baked);
                    }
                return check($"frame shares match Unity's blend, below 0 to past the last frame (worst {worst:0.000000})", worst < 1e-5f);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
        }
    }
}
#endif
