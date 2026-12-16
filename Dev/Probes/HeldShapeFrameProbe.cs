// The per-vertex frame, recovered on the CPU exactly as the deform does it:
// each vertex's baked position, normal and tangent plus every baked shape
// at the material's weight, against the same vertex as Unity skinned it on
// the GPU with the renderer's own blendshape weights. A plug that holds
// together recovers one root and one skin scale for every vertex; a vertex
// whose root lands elsewhere is bent round the wrong place. Straight it is
// rebuilt exactly whatever its root, so the tear shows only once it bends.
// A vertex with no basis is not deformed at all and stays where it is.
//
// Run: -executeMethod AvatarBridge.Regression.HeldShapeFrameProbe.Run -yapsAvatar <prefab path>
//      [-yapsPlug <plug or mesh name>] [-yapsWeight "Shape=50,Other=20"]
// -yapsWeight sets the renderer and the bake's slot alike, the slot on an unsaved copy.
// Twice: as shipped, then with every shape released on both sides. With
// -rebake, baked again by this build and measured a third time.
#if CVR_CCK_EXISTS
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace AvatarBridge.Regression
{
    public static class HeldShapeFrameProbe
    {
        public static void Run()
        {
            try
            {
                string path = Arg("-yapsAvatar");
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (prefab == null) throw new Exception("no prefab at " + path);
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                var go = (GameObject) PrefabUtility.InstantiatePrefab(prefab);
                go.transform.position = Vector3.zero;
                string only = Arg("-yapsPlug");
                var plugs = go.GetComponentsInChildren<AvatarBridge.Yaps.YapsPlug>(true);
                foreach (var r in go.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    if (only != null && r.name != only && !plugs.Any(p => p.name == only && p.Target == r)) continue;
                    var m = r.sharedMaterials.FirstOrDefault(x => x != null && x.HasProperty("_YAPS_Bake")
                        && x.GetTexture("_YAPS_Bake") is Texture2D && x.GetFloat("_YAPS_VertexCount") > 0);
                    if (m == null) continue;
                    for (var t = r.transform; t != null; t = t.parent) t.gameObject.SetActive(true);
                    if (Arg("-yapsWeight") != null) m = Weigh(r, m, plugs.FirstOrDefault(p => p.Target == r), Arg("-yapsWeight"));
                    r.enabled = true;
                    Log($"renderer {r.name}, material {m.name}, {r.sharedMesh.blendShapeCount} shape(s) on the mesh");
                    Measure(r, m, "as shipped", false);
                    Measure(r, m, "every shape released", true);
                    Compare(r, m);
                    if (Arg("-rebake") == null) continue;

                    // Baked again by this build the way the plug's own Bake button does it: its
                    // shapes, axis, slot, length and copies. A bare YapsBaker.Bake took every shape
                    // and measured a 0.449 m tongue at 0.195.
                    var plug = plugs.First(p => p.Target == r);
                    var outcome = YapsNativeBuilder.Bake(plug);
                    if (!outcome.Ok) throw new Exception("rebake failed: " + outcome.Message);
                    AssetDatabase.SaveAssets();
                    var rebaked = r.sharedMaterials.FirstOrDefault(x => x != null && x.HasProperty("_YAPS_Bake") && x.GetTexture("_YAPS_Bake") != null) ?? m;
                    Log($"rebaked as its Bake button does: {plug.bakedShapes.Count} shape(s), length {outcome.Length:0.###} m, material {rebaked.name}");
                    Measure(r, rebaked, "rebaked", false);
                    Compare(r, rebaked);
                }
            }
            catch (Exception e)
            {
                Debug.LogException(e);
            }
            if (Application.isBatchMode) EditorApplication.Exit(0);
        }

        // The bake as the shader reads it: entries from _YAPS_BakeFirst on, shape
        // slots flipped for the second plug on a mesh.
        class Bake
        {
            // The float layout, half precision shape entries unpacked.
            public float[] Fl;
            public int First, Total, Shapes;
            public bool Lane2;
            public Vector4[] Packs;
            public float F(int i) => Fl[i];
            public Vector3 F3(int i) => new Vector3(F(i), F(i + 1), F(i + 2));
            public int Entry(int v) => v - First >= 0 && v - First < Total ? v - First : -1;
            public float W(int s) { int k = Lane2 ? 15 ^ s : s; return Packs[k / 4][k % 4]; }
            public int Shape(int s, int e) => 1 + Total * 10 + s * Total * 9 + e * 9;
            // The blocks slot s reads at material weight w and their shares, as the deform:
            // the header's frame table, else the slot's block at the weight clamped to 0..1.
            public List<(int block, float share)> Reads(int s, float w)
            {
                var reads = new List<(int, float)>();
                if (w <= 0.0001f) return reads;
                int table = (int) F(0);
                int record = table > 0 ? (int) F(table + 1 + s) : 0;
                if (record == 0) { reads.Add((s, Mathf.Clamp01(w))); return reads; }
                record += table;
                int frames = (int) F(record);
                int earlier = (int) F(record + frames + 1);
                var share = YapsBaker.FrameShares(Enumerable.Range(0, frames).Select(f => F(record + 1 + f)).ToArray(), w * 100f);
                for (int f = 0; f < frames; f++)
                    if (share[f] != 0f) reads.Add((f + 1 == frames ? s : earlier + f, share[f]));
                return reads;
            }

            public Bake(Material m)
            {
                First = m.HasProperty("_YAPS_BakeFirst") ? Mathf.Max((int) m.GetFloat("_YAPS_BakeFirst"), 0) : 0;
                Total = (int) m.GetFloat("_YAPS_VertexCount");
                Shapes = Mathf.Max((int) m.GetFloat("_YAPS_ShapeCount"), 0);
                // Raw bytes into floats: a pair of halves can read as a NaN pattern.
                var words = Pixels((Texture2D) m.GetTexture("_YAPS_Bake")).Select(c => (uint) (c.r | c.g << 8 | c.b << 16 | c.a << 24)).ToArray();
                var raw = new float[words.Length];
                Buffer.BlockCopy(words, 0, raw, 0, raw.Length * 4);
                Fl = YapsBaker.Unpack(raw, Total, Shapes);
                Lane2 = m.HasProperty("_YAPS_PlugLane") && m.GetFloat("_YAPS_PlugLane") > 0.5f;
                Packs = new[] { "_YAPS_ShapeWeights", "_YAPS_ShapeWeights2", "_YAPS_ShapeWeights3", "_YAPS_ShapeWeights4" }
                    .Select(n => m.HasProperty(n) ? m.GetVector(n) : Vector4.zero).ToArray();
            }
        }

        static void Measure(SkinnedMeshRenderer r, Material m, string label, bool release)
        {
            var mesh = r.sharedMesh;
            var held = new float[mesh.blendShapeCount];
            for (int s = 0; s < held.Length; s++)
            {
                held[s] = r.GetBlendShapeWeight(s);
                if (release) r.SetBlendShapeWeight(s, 0f);
            }

            var b = new Bake(m);
            float W(int s) => release ? 0f : b.W(s);
            bool lane2 = b.Lane2;
            float girth = Mathf.Max(m.GetFloat(lane2 ? "_YAPS_BakeGirth2" : "_YAPS_BakeGirth"), 0.0001f);
            float scale = Mathf.Max(m.GetFloat(lane2 ? "_YAPS_BakeScale2" : "_YAPS_BakeScale"), 0.0001f);
            float skinAtBake = m.HasProperty("_YAPS_BakeSkinScale") ? m.GetFloat("_YAPS_BakeSkinScale") : 0f;
            float length = m.GetFloat("_YAPS_Length");
            var tex = (Texture2D) m.GetTexture("_YAPS_Bake");
            Log($"  {label}: header {b.F(0)}, texture {tex.width}x{tex.height} {tex.format}, ids {b.First} to {b.First + b.Total - 1} of {mesh.vertexCount}, " +
                $"lane {(lane2 ? 2 : 1)}, girth {girth}, scale {scale}, skin scale at bake {skinAtBake}, length {length}, " +
                $"frame from vertex {m.GetFloat("_YAPS_FrameFromVertex")}, renderer lossy scale {r.transform.lossyScale}");
            Log($"  {label}: {b.Shapes} baked shape(s), weights " +
                string.Join(" ", Enumerable.Range(0, b.Shapes).Select(s => W(s).ToString("0.##"))) +
                $"; renderer holds " + string.Join(", ", Enumerable.Range(0, held.Length)
                    .Where(s => r.GetBlendShapeWeight(s) != 0).Select(s => $"{mesh.GetBlendShapeName(s)} {r.GetBlendShapeWeight(s)}")));

            Skinned(r, label, out var sp, out var sn, out var st);

            // Which mesh shapes move each vertex, for grouping.
            var movedBy = new List<string>[mesh.vertexCount];
            var dv = new Vector3[mesh.vertexCount];
            for (int s = 0; s < mesh.blendShapeCount; s++)
            {
                if (held[s] == 0) continue;
                mesh.GetBlendShapeFrameVertices(s, mesh.GetBlendShapeFrameCount(s) - 1, dv, new Vector3[mesh.vertexCount], new Vector3[mesh.vertexCount]);
                for (int v = 0; v < dv.Length; v++)
                    if (dv[v].sqrMagnitude > 1e-12f) (movedBy[v] ??= new List<string>()).Add(mesh.GetBlendShapeName(s));
            }

            int n = mesh.vertexCount;
            var roots = new Vector3[n];
            // The same with the bake's shape-blended normal length divided out of the skin
            // scale: a shape that turns a normal shortens it between its ends, live and
            // baked alike, so only the ratio is skin.
            var roots2 = new Vector3[n];
            var ok = new bool[n];
            var skinScale = new float[n];
            var zFrac = new float[n];
            var activeOf = new float[n];
            var shapeMm = new float[n];
            int outside = 0, inactive = 0, behind = 0, noBasis = 0;
            var noBasisAt = new List<int>();
            for (int v = 0; v < n && v < sp.Length; v++)
            {
                int e = b.Entry(v);
                if (e < 0) { outside++; continue; }
                int at = 1 + e * 10;
                var bp = b.F3(at);
                var bn = b.F3(at + 3);
                var bt = b.F3(at + 6);
                float active = b.F(at + 9);
                var shaped = Vector3.zero;
                for (int s = 0; s < b.Shapes; s++)
                    foreach (var (block, w) in b.Reads(s, W(s)))
                    {
                        int sa = b.Shape(block, e);
                        shaped += b.F3(sa) * w;
                        bn += b.F3(sa + 3) * w;
                        bt += b.F3(sa + 6) * w;
                    }
                bp += shaped;
                if (active <= 0) { inactive++; continue; }
                if (bp.z < 0) { behind++; continue; }
                activeOf[v] = active;
                zFrac[v] = length > 0 ? bp.z / length : 0f;
                shapeMm[v] = shaped.magnitude * 1000f;
                bp = Vector3.Scale(bp, new Vector3(girth, girth, scale));
                if (!Basis(bn, bt, sn[v], st[v], out var a1, out var a2, out var a3, out var b1, out var b2, out var b3))
                {
                    noBasis++;
                    noBasisAt.Add(v);
                    continue;
                }
                // The shader's skin scale: the live normal's length over the bake's.
                float k = 1f, k2 = 1f;
                if (skinAtBake > 0)
                {
                    var boned = Vector3.Scale(a1, new Vector3(girth, girth, scale));
                    k = sn[v].magnitude / Mathf.Max(skinAtBake * boned.magnitude, 1e-6f);
                    k2 = k / Mathf.Max(bn.magnitude, 1e-6f);
                }
                skinScale[v] = k;
                var c = new Vector3(Vector3.Dot(a1, bp), Vector3.Dot(a2, bp), Vector3.Dot(a3, bp));
                roots[v] = sp[v] - (b1 * c.x + b2 * c.y + b3 * c.z) * k;
                roots2[v] = sp[v] - (b1 * c.x + b2 * c.y + b3 * c.z) * k2;
                ok[v] = true;
            }
            Log($"  {label}: skipped {outside} outside the bake's ids, {inactive} inactive, {behind} behind the base, " +
                $"{noBasis} with no basis (left undeformed: {Bands(noBasisAt.Select(v => zFrac[v]))})");

            // The root the untouched vertices agree on, else all of them.
            var all = Enumerable.Range(0, n).Where(v => ok[v]).ToList();
            var clean = all.Where(v => movedBy[v] == null).ToList();
            var basis = clean.Count >= 20 ? clean : all;
            if (basis.Count == 0) { Log($"  {label}: no vertex recovered a frame"); Restore(r, held); return; }
            var reference = new Vector3(Median(basis.Select(v => roots[v].x)), Median(basis.Select(v => roots[v].y)), Median(basis.Select(v => roots[v].z)));
            float Dev(int v) => (roots[v] - reference).magnitude * 1000f;
            var reference2 = new Vector3(Median(basis.Select(v => roots2[v].x)), Median(basis.Select(v => roots2[v].y)), Median(basis.Select(v => roots2[v].z)));
            float Dev2(int v) => (roots2[v] - reference2).magnitude * 1000f;
            // The include itself on the GPU over the same skin, against this mirror's root.
            // Released, the material still holds its weights, so only as shipped.
            var gpu = release ? null : GpuRoots(r, m);
            if (gpu != null)
            {
                var gd = all.Select(v => (new Vector3(gpu[v].x, gpu[v].y, gpu[v].z) - roots2[v]).magnitude * 1000f).OrderBy(x => x).ToList();
                Log($"  {label}: GPU deform roots against the CPU's (normal length divided out), {gd.Count} vertices: median {Pct(gd, 0.5f):0.000} mm, " +
                    $"99% {Pct(gd, 0.99f):0.000} mm, max {gd.LastOrDefault():0.000} mm; recovery refused on the GPU {all.Count(v => gpu[v].w < 1.5f)}");
            }
            string Fixed(IEnumerable<int> vs)
            {
                var d2 = vs.Select(Dev2).OrderBy(x => x).ToList();
                return $"normal length divided out: median {Pct(d2, 0.5f):0.0} mm, 90% {Pct(d2, 0.9f):0.0} mm, max {d2.LastOrDefault():0.0} mm, past 5 mm {d2.Count(x => x > 5f)}";
            }
            var cleanDev = clean.Select(Dev).OrderBy(d => d).ToList();
            Log($"  {label}: reference from {(basis == clean ? "untouched" : "every")} vertex ({basis.Count}); untouched {clean.Count}, " +
                $"root spread median {Pct(cleanDev, 0.5f):0.00} mm, 99% {Pct(cleanDev, 0.99f):0.00} mm, max {cleanDev.LastOrDefault():0.00} mm");
            var groups = all.Where(v => movedBy[v] != null).GroupBy(v => string.Join("+", movedBy[v]));
            foreach (var g in groups.OrderByDescending(g => g.Count()))
            {
                var d = g.Select(Dev).OrderBy(x => x).ToList();
                Log($"    moved by {g.Key}: {d.Count} vertices, root off median {Pct(d, 0.5f):0.0} mm, 90% {Pct(d, 0.9f):0.0} mm, max {d.Last():0.0} mm, past 5 mm {d.Count(x => x > 5f)}; {Fixed(g)}");
            }

            // Along the shaft: a tip that tears shows as its own band.
            foreach (var band in all.GroupBy(v => Mathf.Clamp(Mathf.FloorToInt(zFrac[v] * 10f), 0, 10)).OrderBy(g => g.Key))
            {
                var d = band.Select(Dev).OrderBy(x => x).ToList();
                var k = band.Select(v => skinScale[v]).OrderBy(x => x).ToList();
                Log($"    shaft {band.Key * 10}-{band.Key * 10 + 10}%: {d.Count} vertices, root off median {Pct(d, 0.5f):0.0} mm, 90% {Pct(d, 0.9f):0.0} mm, " +
                    $"max {d.Last():0.0} mm, past 5 mm {d.Count(x => x > 5f)}; skin scale median {Pct(k, 0.5f):0.000} ({k.First():0.000} to {k.Last():0.000}); " +
                    $"active below 1: {band.Count(v => activeOf[v] < 0.999f)}; {Fixed(band)}");
            }

            // The worst, with what holds them.
            var bones = r.bones;
            var weights = mesh.boneWeights;
            string Bone(int i) => i >= 0 && i < bones.Length && bones[i] != null ? bones[i].name : "#" + i;
            string Held(int v)
            {
                if (v >= weights.Length) return "?";
                var w = weights[v];
                return string.Join(" ", new[] { (w.boneIndex0, w.weight0), (w.boneIndex1, w.weight1), (w.boneIndex2, w.weight2), (w.boneIndex3, w.weight3) }
                    .Where(x => x.Item2 > 0.001f).Select(x => $"{Bone(x.Item1)} {x.Item2:0.00}"));
            }
            foreach (int v in all.OrderByDescending(Dev).Take(12))
                Log($"    worst {v}: off {Dev(v):0.0} mm, shaft {zFrac[v] * 100f:0}%, active {activeOf[v]:0.000}, skin scale {skinScale[v]:0.000}, " +
                    $"live normal {sn[v].magnitude:0.000}, shapes moved it {shapeMm[v]:0.0} mm; {Held(v)}");
            var far = all.Where(v => Dev(v) > 5f).ToList();
            if (far.Count > 0)
            {
                var byBone = new Dictionary<string, float>();
                foreach (int v in far)
                {
                    if (v >= weights.Length) continue;
                    var w = weights[v];
                    foreach (var (i, x) in new[] { (w.boneIndex0, w.weight0), (w.boneIndex1, w.weight1), (w.boneIndex2, w.weight2), (w.boneIndex3, w.weight3) })
                        if (x > 0.001f) byBone[Bone(i)] = (byBone.TryGetValue(Bone(i), out var y) ? y : 0f) + x;
                }
                Log($"  {label}: {far.Count} vertices off past 5 mm, their weight by bone: " +
                    string.Join(", ", byBone.OrderByDescending(x => x.Value).Take(8).Select(x => $"{x.Key} {x.Value:0.0}")));
            }
            Restore(r, held);
        }

        internal static Material Weigh(SkinnedMeshRenderer r, Material m, AvatarBridge.Yaps.YapsPlug plug, string set)
        {
            var copy = new Material(m) { name = m.name + " (weighed)" };
            bool lane2 = copy.HasProperty("_YAPS_PlugLane") && copy.GetFloat("_YAPS_PlugLane") > 0.5f;
            var packs = new[] { "_YAPS_ShapeWeights", "_YAPS_ShapeWeights2", "_YAPS_ShapeWeights3", "_YAPS_ShapeWeights4" };
            foreach (var pair in set.Split(','))
            {
                var kv = pair.Split('=');
                string name = kv[0].Trim();
                float weight = float.Parse(kv[1], System.Globalization.CultureInfo.InvariantCulture);
                int index = r.sharedMesh.GetBlendShapeIndex(name);
                if (index < 0) throw new Exception("no shape " + name + " on " + r.name);
                r.SetBlendShapeWeight(index, weight);
                int slot = plug != null ? plug.bakedShapes.IndexOf(name) : -1;
                if (slot < 0) { Log($"{name} at {weight} on the renderer; the bake does not hold it"); continue; }
                int k = lane2 ? 15 ^ slot : slot;
                var v = copy.GetVector(packs[k / 4]);
                v[k % 4] = weight * 0.01f;
                copy.SetVector(packs[k / 4], v);
                Log($"{name} at {weight} on the renderer and bake slot {slot}");
            }
            r.sharedMaterials = r.sharedMaterials.Select(x => x == m ? copy : x).ToArray();
            return copy;
        }

        static void Restore(SkinnedMeshRenderer r, float[] held)
        {
            for (int s = 0; s < held.Length; s++) r.SetBlendShapeWeight(s, held[s]);
        }

        static string Bands(IEnumerable<float> fracs)
        {
            var l = fracs.ToList();
            if (l.Count == 0) return "none";
            return string.Join(", ", l.GroupBy(f => Mathf.Clamp(Mathf.FloorToInt(f * 10f), 0, 10)).OrderBy(g => g.Key)
                .Select(g => $"{g.Count()} at {g.Key * 10}%"));
        }

        // Each vertex's root as the deform include recovers it on the GPU: YapsRootReadback
        // runs it over the renderer's skin buffer. Null when the shader or buffer is missing.
        internal static Vector4[] GpuRoots(SkinnedMeshRenderer r, Material m)
        {
            var shader = Shader.Find("Hidden/AvatarBridge/YapsRootReadback");
            if (shader == null || !shader.isSupported) { Log("  no GPU root readback: YapsRootReadback.shader missing or unsupported"); return null; }
            var probe = new Material(shader);
            probe.CopyPropertiesFromMaterial(m);
            var camera = new GameObject("probe camera").AddComponent<Camera>();
            var target = RenderTexture.GetTemporary(8, 8, 0);
            var roots = new ComputeBuffer(r.sharedMesh.vertexCount, 16);
            var was = RenderTexture.active;
            try
            {
                r.vertexBufferTarget |= GraphicsBuffer.Target.Raw;
                r.enabled = false;
                r.enabled = true;
                var bounds = r.bounds;
                camera.transform.position = bounds.center - Vector3.forward * (bounds.extents.magnitude * 3f + 1f);
                camera.transform.LookAt(bounds.center);
                camera.targetTexture = target;
                camera.Render();
                using (var skin = r.GetVertexBuffer())
                {
                    if (skin == null) { Log("  no GPU root readback: no skin buffer"); return null; }
                    probe.SetBuffer("_Skin", skin);
                    probe.SetFloat("_Stride", skin.stride);
                    RenderTexture.active = target;
                    Graphics.ClearRandomWriteTargets();
                    Graphics.SetRandomWriteTarget(1, roots, false);
                    probe.SetPass(0);
                    Graphics.DrawProceduralNow(MeshTopology.Points, r.sharedMesh.vertexCount);
                    Graphics.ClearRandomWriteTargets();
                }
                var data = new Vector4[r.sharedMesh.vertexCount];
                roots.GetData(data);
                return data;
            }
            finally
            {
                RenderTexture.active = was;
                roots.Release();
                camera.targetTexture = null;
                RenderTexture.ReleaseTemporary(target);
                UnityEngine.Object.DestroyImmediate(camera.gameObject);
                UnityEngine.Object.DestroyImmediate(probe);
            }
        }

        // What the vertex stage receives: the GPU skin's output, read back. BakeMesh
        // is the fallback, and its distance from the GPU is logged, since the two
        // need not agree on normal length.
        static void Skinned(SkinnedMeshRenderer r, string label, out Vector3[] p, out Vector3[] n, out Vector3[] t)
        {
            var baked = new Mesh();
            r.BakeMesh(baked, false);
            var q = r.transform.rotation;
            var cp = baked.vertices.Select(v => r.transform.position + q * v).ToArray();
            var cn = baked.normals.Select(v => q * v).ToArray();
            var ct = baked.tangents.Select(v => q * (Vector3) v).ToArray();
            UnityEngine.Object.DestroyImmediate(baked);
            p = cp; n = cn; t = ct;

            r.vertexBufferTarget |= GraphicsBuffer.Target.Raw;
            r.updateWhenOffscreen = true;
            // A second render in the same editor frame reused the first state's skin.
            r.enabled = false;
            r.enabled = true;
            var camera = new GameObject("probe camera").AddComponent<Camera>();
            var target = RenderTexture.GetTemporary(64, 64, 24);
            try
            {
                var bounds = r.bounds;
                camera.transform.position = bounds.center - Vector3.forward * (bounds.extents.magnitude * 3f + 1f);
                camera.transform.LookAt(bounds.center);
                camera.targetTexture = target;
                camera.Render();
                using (var buffer = r.GetVertexBuffer())
                {
                    if (buffer == null) { Log($"  {label}: no GPU skin buffer, using BakeMesh"); return; }
                    var request = AsyncGPUReadback.Request(buffer);
                    request.WaitForCompletion();
                    if (request.hasError) { Log($"  {label}: GPU readback failed, using BakeMesh"); return; }
                    var data = request.GetData<byte>().ToArray();
                    int stride = buffer.stride, count = r.sharedMesh.vertexCount;
                    if (stride < 40 || data.Length < count * stride) { Log($"  {label}: GPU skin stride {stride}, using BakeMesh"); return; }
                    Vector3 Read(int at) => new Vector3(BitConverter.ToSingle(data, at), BitConverter.ToSingle(data, at + 4), BitConverter.ToSingle(data, at + 8));
                    var gp = new Vector3[count];
                    var gn = new Vector3[count];
                    var gt = new Vector3[count];
                    for (int v = 0; v < count; v++)
                    {
                        gp[v] = Read(v * stride);
                        gn[v] = Read(v * stride + 12);
                        gt[v] = Read(v * stride + 24);
                    }
                    var gap = Enumerable.Range(0, Mathf.Min(count, cp.Length)).Select(v => (gp[v] - cp[v]).magnitude * 1000f).OrderBy(x => x).ToList();
                    var nl = gn.Select(x => x.magnitude).OrderBy(x => x).ToList();
                    Log($"  {label}: GPU skin read back, stride {stride}; against BakeMesh in world median {Pct(gap, 0.5f):0.00} mm, max {gap.Last():0.00} mm; " +
                        $"live normal length median {Pct(nl, 0.5f):0.000} ({nl.First():0.000} to {nl.Last():0.000})");
                    p = gp; n = gn; t = gt;
                }
            }
            finally
            {
                camera.targetTexture = null;
                RenderTexture.ReleaseTemporary(target);
                UnityEngine.Object.DestroyImmediate(camera.gameObject);
            }
        }

        // Where a held shape disagrees: its position delta, and the normal and
        // tangent it leaves, each set against Unity's own skinning. Both sides
        // are turned into the world by the frame the released state recovers,
        // which holds for every vertex.
        static void Compare(SkinnedMeshRenderer r, Material m)
        {
            var mesh = r.sharedMesh;
            var held = Enumerable.Range(0, mesh.blendShapeCount).Select(r.GetBlendShapeWeight).ToArray();
            var b = new Bake(m);

            Vector3[] P, N, T;
            void Skin(out Vector3[] p, out Vector3[] n, out Vector3[] t)
            {
                var baked = new Mesh();
                r.BakeMesh(baked, false);
                var q = r.transform.rotation;
                p = baked.vertices.Select(v => r.transform.position + q * v).ToArray();
                n = baked.normals.Select(v => q * v).ToArray();
                t = baked.tangents.Select(v => q * (Vector3) v).ToArray();
            }
            Skin(out var pHeld, out var nHeld, out var tHeld);
            for (int s = 0; s < held.Length; s++) r.SetBlendShapeWeight(s, 0f);
            Skin(out P, out N, out T);
            Restore(r, held);

            var moved = new List<string>[mesh.vertexCount];
            var dv = new Vector3[mesh.vertexCount];
            for (int s = 0; s < mesh.blendShapeCount; s++)
            {
                if (held[s] == 0) continue;
                mesh.GetBlendShapeFrameVertices(s, 0, dv, new Vector3[mesh.vertexCount], new Vector3[mesh.vertexCount]);
                for (int v = 0; v < dv.Length; v++)
                    if (dv[v].sqrMagnitude > 1e-12f) (moved[v] ??= new List<string>()).Add(mesh.GetBlendShapeName(s));
            }

            var rows = new Dictionary<string, List<(float ratio, float cos, float nAngle, float tAngle, float uLen, float bLen)>>();
            var turns = new Dictionary<string, List<(float unityTurn, float bakeTurn, float meshDn, float bakeDn)>>();
            var dnMesh = new Vector3[mesh.vertexCount];
            var dnSum = new Vector3[mesh.vertexCount];
            for (int s = 0; s < mesh.blendShapeCount; s++)
            {
                if (held[s] == 0) continue;
                var weights = Enumerable.Range(0, mesh.GetBlendShapeFrameCount(s)).Select(f => mesh.GetBlendShapeFrameWeight(s, f)).ToArray();
                var share = YapsBaker.FrameShares(weights, held[s]);
                for (int f = 0; f < share.Length; f++)
                {
                    if (share[f] == 0f) continue;
                    mesh.GetBlendShapeFrameVertices(s, f, new Vector3[mesh.vertexCount], dnMesh, new Vector3[mesh.vertexCount]);
                    for (int v = 0; v < dnMesh.Length; v++) dnSum[v] += dnMesh[v] * share[f];
                }
            }
            var meshN = mesh.normals;
            for (int v = 0; v < P.Length; v++)
            {
                int e = b.Entry(v);
                if (e < 0 || moved[v] == null) continue;
                int at = 1 + e * 10;
                var bn = b.F3(at + 3);
                var bt = b.F3(at + 6);
                if (!Basis(bn, bt, N[v], T[v], out var a1, out var a2, out var a3, out var b1, out var b2, out var b3)) continue;
                Vector3 Turn(Vector3 x) { var c = new Vector3(Vector3.Dot(a1, x), Vector3.Dot(a2, x), Vector3.Dot(a3, x)); return b1 * c.x + b2 * c.y + b3 * c.z; }
                Vector3 dp = Vector3.zero, dn = Vector3.zero, dt = Vector3.zero;
                for (int k = 0; k < b.Shapes; k++)
                    foreach (var (block, w) in b.Reads(k, b.W(k)))
                    {
                        int sa = b.Shape(block, e);
                        dp += b.F3(sa) * w; dn += b.F3(sa + 3) * w; dt += b.F3(sa + 6) * w;
                    }
                var bakeDelta = Turn(dp);
                var unityDelta = pHeld[v] - P[v];
                var bakeN = Turn((bn + dn).normalized);
                var bakeT = Turn((bt + dt).normalized);
                string key = string.Join("+", moved[v]);
                if (!rows.TryGetValue(key, out var list)) rows[key] = list = new List<(float, float, float, float, float, float)>();
                if (!turns.TryGetValue(key, out var tl)) turns[key] = tl = new List<(float, float, float, float)>();
                tl.Add((Vector3.Angle(nHeld[v], N[v]), Vector3.Angle(bakeN, Turn(bn.normalized)), dnSum[v].magnitude / Mathf.Max(meshN[v].magnitude, 1e-6f), dn.magnitude / Mathf.Max(bn.magnitude, 1e-6f)));
                list.Add((unityDelta.magnitude > 1e-7f ? bakeDelta.magnitude / unityDelta.magnitude : 0f,
                    unityDelta.magnitude > 1e-7f && bakeDelta.magnitude > 1e-7f ? Vector3.Dot(bakeDelta.normalized, unityDelta.normalized) : 0f,
                    Vector3.Angle(bakeN, nHeld[v]), Vector3.Angle(bakeT, tHeld[v]), unityDelta.magnitude * 1000f, bakeDelta.magnitude * 1000f));
            }
            foreach (var kv in rows.OrderByDescending(k => k.Value.Count))
            {
                var l = kv.Value;
                float Med(Func<(float ratio, float cos, float nAngle, float tAngle, float uLen, float bLen), float> f) => Median(l.Select(f));
                Log($"  compare {kv.Key}: {l.Count} vertices; delta unity {Med(x => x.uLen):0.0} mm vs bake {Med(x => x.bLen):0.0} mm, " +
                    $"ratio {Med(x => x.ratio):0.000}, direction cos {Med(x => x.cos):0.000}; normal off {Med(x => x.nAngle):0.0} deg, tangent off {Med(x => x.tAngle):0.0} deg " +
                    $"(90%: {Pct(l.Select(x => x.nAngle).OrderBy(x => x).ToList(), 0.9f):0.0} / {Pct(l.Select(x => x.tAngle).OrderBy(x => x).ToList(), 0.9f):0.0})");
                var tl = turns[kv.Key];
                Log($"    normal turned by unity {Median(tl.Select(x => x.unityTurn)):0.0} deg, by the bake {Median(tl.Select(x => x.bakeTurn)):0.0} deg; " +
                    $"delta against its normal: mesh {Median(tl.Select(x => x.meshDn)):0.000}, bake {Median(tl.Select(x => x.bakeDn)):0.000}");
            }
        }

        // A bake saved unreadable comes back through the GPU, one texel each.
        static Color32[] Pixels(Texture2D tex)
        {
            if (tex.isReadable) return tex.GetPixels32();
            var rt = RenderTexture.GetTemporary(tex.width, tex.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
            Graphics.Blit(tex, rt);
            var copy = new Texture2D(tex.width, tex.height, TextureFormat.RGBA32, false, true);
            RenderTexture.active = rt;
            copy.ReadPixels(new Rect(0, 0, tex.width, tex.height), 0, 0);
            RenderTexture.active = null;
            RenderTexture.ReleaseTemporary(rt);
            var px = copy.GetPixels32();
            UnityEngine.Object.DestroyImmediate(copy);
            return px;
        }

        static bool Basis(Vector3 bn, Vector3 bt, Vector3 sn, Vector3 st,
            out Vector3 a1, out Vector3 a2, out Vector3 a3, out Vector3 b1, out Vector3 b2, out Vector3 b3)
        {
            a1 = a2 = a3 = b1 = b2 = b3 = Vector3.zero;
            if (bn.sqrMagnitude < 1e-12f || bt.sqrMagnitude < 1e-12f || sn.sqrMagnitude < 1e-12f || st.sqrMagnitude < 1e-12f) return false;
            a1 = bn.normalized;
            var aFlat = bt - a1 * Vector3.Dot(bt, a1);
            b1 = sn.normalized;
            var bFlat = st - b1 * Vector3.Dot(st, b1);
            if (aFlat.sqrMagnitude < 1e-8f || bFlat.sqrMagnitude < 1e-8f) return false;
            a2 = aFlat.normalized;
            a3 = Vector3.Cross(a1, a2);
            b2 = bFlat.normalized;
            b3 = Vector3.Cross(b1, b2);
            return true;
        }

        static float Median(IEnumerable<float> xs)
        {
            var l = xs.OrderBy(x => x).ToList();
            return l.Count == 0 ? 0f : l[l.Count / 2];
        }

        static float Pct(List<float> sorted, float p) =>
            sorted.Count == 0 ? 0f : sorted[Mathf.Clamp((int) (p * (sorted.Count - 1)), 0, sorted.Count - 1)];

        static void Log(string s) => Debug.Log("[HeldShapeFrame] " + s);

        static string Arg(string name)
        {
            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, name);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        }
    }
}
#endif
