#if CVR_CCK_EXISTS && AVATARBRIDGE_YAPS
using System;
using System.Collections.Generic;
using System.Linq;
using ABI.CCK.Components;
using AvatarBridge.Yaps;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace AvatarBridge.Regression
{
    // A bake holds only the vertices its plug bends, not the whole mesh, and the deform
    // reads it there exactly as it read a whole-mesh bake: drawn through the capture
    // shader, every vertex lands in the same place either way, with a shape at full weight.
    //
    // Run: -executeMethod AvatarBridge.Regression.BakeRangeTest.Run
    public static class BakeRangeTest
    {
        static int failures;
        const int Before = 3000, After = 2000, Strip = 12;

        [MenuItem("Tools/Avatar Bridge/Dev/Tests/A bake holds only what bends")]
        public static void Run()
        {
            failures = 0;
            var generated = GeneratedFiles.Snapshot();
            GameObject avatar = null, camGo = null;
            ComputeBuffer buffer = null;
            RenderTexture rt = null;
            try
            {
                avatar = new GameObject("Bake Range Avatar");
                avatar.AddComponent<CVRAvatar>();
                var hips = Bone("Hips", avatar.transform, Vector3.zero);
                var shaft = Bone("Shaft", hips, new Vector3(0, 0, 0.05f));
                var tip = Bone("Tip", shaft, new Vector3(0, 0, 0.15f));
                var bones = new[] { hips, shaft, tip };
                var body = Skin("Body", avatar.transform, BodyMesh(bones, out int stray), bones, 3);
                int strip0 = Before;

                var plug = shaft.gameObject.AddComponent<YapsPlug>();
                plug.renderer = body; plug.rootBone = shaft;
                // Nothing animates it, so only a list bakes it.
                plug.followShapes = new List<string> { "Stretch" };

                var o = YapsNativeBuilder.Bake(plug);
                Check(o.Ok, "the plug bakes: " + o.Message);
                var mat = body.sharedMaterials[1];
                int first = (int) mat.GetFloat("_YAPS_BakeFirst"), count = (int) mat.GetFloat("_YAPS_VertexCount");
                Check(first == strip0, $"the bake starts at the plug's first vertex ({first}, expected {strip0})");
                Check(first + count - 1 >= stray, $"and reaches the stray vertex weighted to the tip ({first + count - 1} >= {stray})");

                plug.materialSlot = 1;
                o = YapsNativeBuilder.Bake(plug);
                Check(o.Ok, "with the slot named it bakes again: " + o.Message);
                mat = body.sharedMaterials[1];
                first = (int) mat.GetFloat("_YAPS_BakeFirst");
                count = (int) mat.GetFloat("_YAPS_VertexCount");
                int shapes = (int) mat.GetFloat("_YAPS_ShapeCount");
                Check(first == strip0 && count == Strip,
                    $"a slot named holds only the vertices it draws ({first}+{count}, expected {strip0}+{Strip})");
                Check(shapes == 1, $"its shape is baked ({shapes})");
                var bake = (Texture2D) mat.GetTexture("_YAPS_Bake");
                // Shape entries as halves, two to a texel.
                int floats = 1 + Strip * 10 + (shapes * Strip * 9 + 1) / 2;
                Check(bake != null && bake.width * bake.height == YapsBaker.Texels(floats, out _) && bake.height == 1,
                    $"the texture holds those floats and no more ({(bake != null ? bake.width + "x" + bake.height : "none")} for {floats})");
                Check(o.Message.Contains($"{Strip} of {body.sharedMesh.vertexCount} vertices"), "the bake's message gives the share it holds");

                // The same bake's floats, and the whole-mesh layout built from them, in floats as
                // bakes before halves were: the two must draw alike.
                var report = new BridgeReport();
                var ranged = YapsBaker.Bake(body, shaft, "Assets/YAPS/Generated/Bake Range Avatar", report, out string failure,
                    new[] { "Stretch" }, keepPixels: true, slots: new[] { 1 });
                Check(ranged != null, "a direct bake keeps its floats: " + failure);
                int n = body.sharedMesh.vertexCount;
                var rp = YapsBaker.Unpack(ranged.Pixels, ranged.VertexCount, shapes);
                var full = new float[YapsBaker.Texels(1 + n * 10 + shapes * n * 9, out int width)];
                Array.Copy(rp, 1, full, 1 + ranged.First * 10, ranged.VertexCount * 10);
                for (int s = 0; s < shapes; s++)
                    Array.Copy(rp, 1 + ranged.VertexCount * 10 + s * ranged.VertexCount * 9,
                        full, 1 + n * 10 + s * n * 9 + ranged.First * 9, ranged.VertexCount * 9);
                var wholeBake = YapsBaker.BakeTexture(full, width);

                var shader = Shader.Find("Hidden/YapsBendCapture");
                Check(shader != null && shader.isSupported, "the capture shader compiled");
                var capture = new Material(shader);
                for (int i = 0; i < mat.shader.GetPropertyCount(); i++)
                {
                    string name = mat.shader.GetPropertyName(i);
                    if (!name.StartsWith("_YAPS_", StringComparison.Ordinal)) continue;
                    switch (mat.shader.GetPropertyType(i))
                    {
                        case ShaderPropertyType.Texture: capture.SetTexture(name, mat.GetTexture(name)); break;
                        case ShaderPropertyType.Vector:
                        case ShaderPropertyType.Color: capture.SetVector(name, mat.GetVector(name)); break;
                        default: capture.SetFloat(name, mat.GetFloat(name)); break;
                    }
                }
                capture.SetFloat("_YAPS_Enabled", 1f);
                // "Resolved by" with nothing resolved: every active vertex straightened to a
                // quarter of the length from the root it recovers from its bake entry.
                capture.SetFloat("_YAPS_Debug", 1f);
                capture.SetFloat("_YapsCaptureOn", 1f);
                var mats = body.sharedMaterials;
                mats[1] = capture;
                body.sharedMaterials = mats;
                body.updateWhenOffscreen = true;

                camGo = new GameObject("__Bake Range Camera");
                var cam = camGo.AddComponent<Camera>();
                rt = new RenderTexture(256, 256, 24);
                cam.targetTexture = rt;
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.fieldOfView = 100f;
                cam.nearClipPlane = 0.01f;
                camGo.transform.position = new Vector3(0.6f, 0.2f, 0.1f);
                camGo.transform.LookAt(new Vector3(0, 0, 0.12f));

                buffer = new ComputeBuffer(n + 64, 16);
                var zero = new Vector4[n + 64];
                Vector4[] Draw()
                {
                    buffer.SetData(zero);
                    Graphics.ClearRandomWriteTargets();
                    Graphics.SetRandomWriteTarget(1, buffer, false);
                    cam.Render();
                    Graphics.ClearRandomWriteTargets();
                    var got = new Vector4[n + 64];
                    buffer.GetData(got);
                    return got;
                }

                capture.SetFloat("_YAPS_VertexCount", 0f);
                var rest = Draw();
                capture.SetFloat("_YAPS_VertexCount", count);
                var shapeOff = Draw();
                // The shape's weight on the material and not on the mesh: the root it recovers
                // moves by the shape's delta, which only a read shape block gives.
                capture.SetVector("_YAPS_ShapeWeights", new Vector4(1, 0, 0, 0));
                var fromRange = Draw();
                capture.SetTexture("_YAPS_Bake", wholeBake);
                capture.SetFloat("_YAPS_BakeFirst", 0f);
                capture.SetFloat("_YAPS_VertexCount", n);
                var fromWhole = Draw();

                var drawn = Enumerable.Range(strip0, Strip).Where(i => fromRange[i].w > 0.5f).ToArray();
                Check(drawn.Length == Strip, $"every plug vertex drew ({drawn.Length} of {Strip})");
                float moved = drawn.Max(i => Vector3.Distance(fromRange[i], rest[i]));
                Check(moved > 1e-3f, $"the view moved the plug ({moved * 1000f:0.00} mm), so the bake was read");
                float shaped = drawn.Max(i => Vector3.Distance(fromRange[i], shapeOff[i]));
                Check(shaped > 1e-4f, $"the shape's weight moved it ({shaped * 1000f:0.00} mm), so its block was read");
                float worst = drawn.Max(i => Vector3.Distance(fromRange[i], fromWhole[i]));
                Check(worst < 1e-6f, $"the ranged bake draws where the whole-mesh bake does (worst {worst * 1e6f:0.###} um)");

                // A shader from before ranges reads from id 0: Apply switches such a material off
                // rather than let it tear, and nothing after may switch it back on.
                var legacy = new Material(Shader.Find("Unlit/Color"));
                legacy.SetFloat("_YAPS_Enabled", 1f);
                YapsBaker.Apply(ranged, legacy, true);
                Check(!YapsBaker.CanRead(legacy, ranged) && legacy.GetFloat("_YAPS_Enabled") == 0f,
                    "a material that cannot read the range is switched off, and says it cannot");

                // A second copy: its vertices sit at the mesh's end, past ids the bake skips.
                mats = body.sharedMaterials;
                mats[1] = mat;
                body.sharedMaterials = mats;
                int plain = body.sharedMesh.vertexCount;
                plug.twoAtOnce = true;
                o = YapsNativeBuilder.Bake(plug);
                Check(o.Ok, "with Two at once it bakes again: " + o.Message);
                mat = body.sharedMaterials[1];
                var dup = body.sharedMesh;
                int copies = dup.vertexCount - plain;
                first = (int) mat.GetFloat("_YAPS_BakeFirst");
                count = (int) mat.GetFloat("_YAPS_VertexCount");
                int shift = (int) mat.GetFloat("_YAPS_CopyShift"), start = (int) mat.GetFloat("_YAPS_CopyStart");
                Check(copies > 0 && start == plain && first == strip0 && count == Strip + copies && shift == plain - (strip0 + Strip),
                    $"the copies' entries follow the range's (start {start}, first {first}, entries {count} for {Strip} + {copies}, shift {shift})");

                var probeShader = Shader.Find("Hidden/YapsBakeIndexProbe");
                Check(probeShader != null && probeShader.isSupported, "the index probe compiled");
                var probe = new Material(probeShader);
                foreach (string name in new[] { "_YAPS_VertexCount", "_YAPS_BakeFirst", "_YAPS_CopyStart", "_YAPS_CopyShift" })
                    probe.SetFloat(name, mat.GetFloat(name));
                probe.EnableKeyword("YAPS_DUPLICATE");
                body.sharedMaterials = new[] { probe, probe, probe };
                int m = dup.vertexCount;
                buffer.Release();
                buffer = new ComputeBuffer(m, 16);
                buffer.SetData(new Vector4[m]);
                Graphics.ClearRandomWriteTargets();
                Graphics.SetRandomWriteTarget(1, buffer, false);
                cam.Render();
                Graphics.ClearRandomWriteTargets();
                var index = new Vector4[m];
                buffer.GetData(index);
                bool Skipped(int v) => index[v].z > 0.5f && index[v].x >= count && index[v].y < 0.5f;
                Check(Enumerable.Range(strip0, Strip).All(v => index[v].z > 0.5f && (int) index[v].x == v - strip0 && index[v].y < 0.5f),
                    "the plug's own vertices read their place in the range");
                Check(Enumerable.Range(plain, copies).All(v => index[v].z > 0.5f && (int) index[v].x == Strip + v - plain && index[v].y > 0.5f),
                    "each copy reads the entry after the range's, and is known as a copy");
                Check(Skipped(0) && Skipped(1) && Skipped(strip0 + Strip) && Skipped(stray),
                    $"the ids before the range and between it and the copies read nothing ({index[stray].x} for the stray vertex)");
            }
            catch (Exception e)
            {
                failures++;
                Debug.LogException(e);
            }
            finally
            {
                buffer?.Release();
                if (rt != null) rt.Release();
                if (camGo != null) UnityEngine.Object.DestroyImmediate(camGo);
                if (avatar != null) UnityEngine.Object.DestroyImmediate(avatar);
                GeneratedFiles.DeleteNew(generated);
            }
            Debug.Log(failures == 0 ? "[BakeRangeTest] PASS" : $"[BakeRangeTest] FAIL: {failures}");
            if (Application.isBatchMode) EditorApplication.Exit(failures == 0 ? 0 : 1);
        }

        static Transform Bone(string name, Transform parent, Vector3 at)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            t.localPosition = at;
            return t;
        }

        static SkinnedMeshRenderer Skin(string name, Transform parent, Mesh mesh, Transform[] bones, int slots)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var smr = go.AddComponent<SkinnedMeshRenderer>();
            mesh.bindposes = bones.Select(b => b.worldToLocalMatrix).ToArray();
            smr.sharedMesh = mesh;
            smr.bones = bones;
            smr.rootBone = bones[0];
            smr.sharedMaterials = Enumerable.Range(0, slots)
                .Select(_ => new Material(Shader.Find(YapsNativeBuilder.SimpleLitName))).ToArray();
            return smr;
        }

        // Body vertices on the hips in slot 0, the plug's strip in slot 1, more body in slot 2
        // ending in one vertex lightly weighted to the tip. A shape stretches the strip.
        static Mesh BodyMesh(Transform[] bones, out int stray)
        {
            var v = new List<Vector3>();
            var w = new List<BoneWeight>();
            var slot0 = new List<int>();
            var slot2 = new List<int>();
            void Grid(int vertices, float y, List<int> tris)
            {
                int start = v.Count, side = 50;
                for (int i = 0; i < vertices; i++)
                {
                    v.Add(new Vector3((i % side) * 0.004f - 0.1f, y, (i / side) * 0.004f - 0.1f));
                    w.Add(new BoneWeight { boneIndex0 = 0, weight0 = 1f });
                }
                for (int i = start; i + side + 1 < start + vertices; i++)
                    if ((i - start) % side != side - 1) tris.AddRange(new[] { i, i + side, i + 1 });
            }
            Grid(Before, -0.1f, slot0);
            int strip0 = v.Count;
            var origin = bones[1].position - bones[0].position;
            for (int i = 0; i < Strip / 2; i++)
            {
                float t = i / (Strip / 2 - 1f);
                v.Add(origin + new Vector3(-0.02f, 0, t * 0.15f));
                v.Add(origin + new Vector3(0.02f, 0, t * 0.15f));
                var bw = new BoneWeight { boneIndex0 = 1, weight0 = 1f - t, boneIndex1 = 2, weight1 = t };
                w.Add(bw); w.Add(bw);
            }
            Grid(After, -0.12f, slot2);
            stray = v.Count;
            v.Add(new Vector3(0, -0.12f, 0.1f));
            w.Add(new BoneWeight { boneIndex0 = 0, weight0 = 0.7f, boneIndex1 = 2, weight1 = 0.3f });
            slot2.AddRange(new[] { stray, stray - 1, stray - 2 });

            var mesh = new Mesh { name = "Bake Range Body", indexFormat = IndexFormat.UInt32 };
            mesh.SetVertices(v);
            mesh.boneWeights = w.ToArray();
            mesh.subMeshCount = 3;
            mesh.SetTriangles(slot0, 0);
            var strip = new List<int>();
            for (int i = 0; i < Strip / 2 - 1; i++)
            {
                int a = strip0 + i * 2;
                strip.AddRange(new[] { a, a + 2, a + 1, a + 1, a + 2, a + 3 });
            }
            mesh.SetTriangles(strip, 1);
            mesh.SetTriangles(slot2, 2);
            // Tangents need UVs, and the deform recovers its frame from them.
            mesh.SetUVs(0, v.Select(p => new Vector2(p.x, p.z + p.y)).ToList());
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            var dv = new Vector3[v.Count];
            // Along the shaft: a view straightens the plug along it, so the delta shows there.
            for (int i = strip0; i < strip0 + Strip; i++) dv[i] = new Vector3(0, 0, 0.01f);
            mesh.AddBlendShapeFrame("Stretch", 100f, dv, null, null);
            return mesh;
        }

        static void Check(bool ok, string what)
        {
            if (!ok) failures++;
            Debug.Log($"[BakeRangeTest] {(ok ? "ok   " : "WRONG")} {what}");
        }
    }
}
#endif
