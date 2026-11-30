// The Touch spike's editor half: what the hand dent costs, and what it looks like.
// Fake ChilloutVR player arrays stand in for the client's; player 0 is the viewer, far away.
//
//   -executeMethod AvatarBridge.Regression.TouchDentProbe.Run -tdOut <dir> [-tdWhat perf,film]
//
// perf: ns per vertex over a grid at the hands, the floor subtracted, for 0 to 255 players.
// film: frame_####.png in <dir>/film, a fake player's right hand pressing a dense ball and a
// low-poly one with each gesture. The wrist is placed from the same shoulder guess the shader
// makes (Shoulder below), so the press lands where it is aimed.
#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Debug = UnityEngine.Debug;

namespace AvatarBridge.Regression
{
    public static class TouchDentProbe
    {
        const int Cap = 255;
        static readonly Vector4[] Root = new Vector4[Cap], Head = new Vector4[Cap], Chest = new Vector4[Cap],
            Left = new Vector4[Cap], Right = new Vector4[Cap];

        static void Log(string s) => Debug.Log("[TouchDent] " + s);

        public static void Run()
        {
            string outDir = Arg("-tdOut") ?? "D:/Claude/scratch/touch-spike";
            string what = Arg("-tdWhat") ?? "perf,film";
            Directory.CreateDirectory(outDir);
            int code = 0;
            try
            {
                if (what.Contains("perf")) Perf();
                if (what.Contains("film")) Film(Path.Combine(outDir, "film"));
            }
            catch (Exception e) { Debug.LogException(e); code = 1; }
            Log("done");
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        static string Arg(string name)
        {
            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, name);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        }

        static void Publish(int count)
        {
            Shader.SetGlobalVectorArray("_CVR_PlayerRootPositions", Root);
            Shader.SetGlobalVectorArray("_CVR_PlayerHeadPositions", Head);
            Shader.SetGlobalVectorArray("_CVR_PlayerChestPositions", Chest);
            Shader.SetGlobalVectorArray("_CVR_PlayerLeftHandPositions", Left);
            Shader.SetGlobalVectorArray("_CVR_PlayerRightHandPositions", Right);
            Shader.SetGlobalVector("CVRGlobalParams1", new Vector4(0, count, 0, 0));
        }

        // A standing player at feet, facing +z, hands down at the sides.
        static void Stand(int i, Vector3 feet, float gesture = -1)
        {
            Root[i] = new Vector4(feet.x, feet.y, feet.z, 1.55f);
            Head[i] = feet + new Vector3(0, 1.62f, 0.05f);
            Chest[i] = feet + new Vector3(0, 1.33f, 0.08f);
            Left[i] = new Vector4(feet.x - 0.25f, feet.y + 0.85f, feet.z, gesture);
            Right[i] = new Vector4(feet.x + 0.25f, feet.y + 0.85f, feet.z, gesture);
        }

        // ---- perf -----------------------------------------------------------------

        static void Perf()
        {
            var shader = Shader.Find("Hidden/TouchDentPerf");
            if (shader == null || !shader.isSupported) { Log("FAIL Hidden/TouchDentPerf did not compile"); return; }
            var mat = new Material(shader);
            var target = new RenderTexture(256, 256, 24, RenderTextureFormat.ARGBHalf);
            var go = new GameObject("__TouchPerfCamera");
            var cam = go.AddComponent<Camera>();
            cam.targetTexture = target;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.cullingMask = 0;
            var sync = new Texture2D(1, 1, TextureFormat.RGBAHalf, false);
            var origin = new Vector3(0, 1.2f, 0);
            mat.SetVector("_PerfOrigin", origin);
            const int vertices = 1 << 20, draws = 16;
            try
            {
                double Time(int pass)
                {
                    var cb = new CommandBuffer();
                    for (int i = 0; i < draws; i++) cb.DrawProcedural(Matrix4x4.identity, mat, pass, MeshTopology.Points, vertices);
                    cam.AddCommandBuffer(CameraEvent.AfterEverything, cb);
                    double best = double.MaxValue;
                    for (int trial = 0; trial < 9; trial++)
                    {
                        var watch = Stopwatch.StartNew();
                        cam.Render();
                        // A readback waits for the GPU to finish everything before it.
                        RenderTexture.active = target;
                        sync.ReadPixels(new Rect(0, 0, 1, 1), 0, 0);
                        RenderTexture.active = null;
                        if (trial > 0) best = Math.Min(best, watch.Elapsed.TotalMilliseconds);
                    }
                    cam.RemoveCommandBuffer(CameraEvent.AfterEverything, cb);
                    cb.Release();
                    return best * 1e6 / ((double) draws * vertices);   // ns per vertex
                }

                Log($"GPU {SystemInfo.graphicsDeviceName}, {SystemInfo.graphicsDeviceType}");
                Publish(0);
                double floor = Time(1);
                Log($"floor {floor:0.000} ns a vertex");

                void Case(string label, int count, int near, float gesture)
                {
                    for (int i = 0; i < Cap; i++) Stand(i, new Vector3(3 + (i % 16) * 0.8f, 0, 3 + (i / 16) * 0.8f));
                    // Near players stand in front of the grid with both hands on it.
                    for (int i = 1; i <= near && i < count; i++)
                    {
                        Stand(i, origin + new Vector3(0.3f * (i - 1) - 0.15f, -1.2f, -0.55f));
                        Left[i] = new Vector4(origin.x - 0.06f, origin.y + 0.02f * i, origin.z - 0.08f, gesture);
                        Right[i] = new Vector4(origin.x + 0.06f, origin.y - 0.02f * i, origin.z - 0.08f, gesture);
                    }
                    Publish(count);
                    double ns = Time(0) - floor;
                    Log($"{label}: {ns:0.000} ns a vertex; a 20k-vertex part {ns * 20000 / 1000:0.0} us a pass, " +
                        $"a 60k body {ns * 60000 / 1000:0.0} us a pass");
                }

                Case("no players", 0, 0, -1);
                Case("viewer only, hands away", 1, 0, -1);
                Case("16 players, none near", 16, 0, -1);
                Case("64 players, none near", 64, 0, -1);
                Case("255 players, none near", 255, 0, -1);
                Case("1 toucher, both hands on it, open", 2, 1, -1);
                Case("1 toucher, both hands on it, point", 2, 1, 4);
                Case("2 touchers, 4 hands on it, open", 3, 2, -1);
                Case("255 players, 4 hands on it, open", 255, 2, -1);
            }
            finally
            {
                cam.targetTexture = null;
                target.Release();
                UnityEngine.Object.DestroyImmediate(go);
            }
        }

        // ---- film -----------------------------------------------------------------

        // The shader's shoulder guess (touch_dent.cginc, TouchHand), so a wrist can be placed for
        // a press: the hand points from here through the wrist.
        static Vector3 Shoulder(int i, Vector3 wrist)
        {
            Vector3 chest = Chest[i], up = ((Vector3) Head[i] - chest).normalized;
            Vector3 outward = wrist - chest, lateral = outward - up * Vector3.Dot(outward, up);
            return chest + up * 0.12f + (lateral.magnitude > 1e-4f ? lateral.normalized : Vector3.zero) * 0.16f;
        }

        // Where the wrist goes for a point `reach` metres along the hand to sit at `at`.
        static Vector3 WristFor(int i, Vector3 at, float reach)
        {
            Vector3 w = at - Vector3.forward * reach;
            for (int k = 0; k < 8; k++) w = at - (w - Shoulder(i, w)).normalized * reach;
            return w;
        }

        struct Press
        {
            public string Label;
            public float Gesture;
            public Vector3 Centre, Dir;     // the ball pressed, and where on it (from its centre)
            public float Reach;             // wrist to the hand's leading surface
            public float Slide;             // metres moved sideways while held
        }

        // The guessed hand as capsules, mirroring TouchHand in touch_dent.cginc with the palm toward
        // `skin` (the shader takes each vertex's own facing; near the contact they agree).
        struct Capsule { public Vector3 A, B; public float R; }

        static List<Capsule> HandShape(int i, Vector4 hand, int side, Vector3 skin)
        {
            var caps = new List<Capsule>();
            float s = Root[i].w > 0.05f ? Mathf.Clamp(Root[i].w / 1.55f, 0.15f, 6f) : 1f;
            Vector3 w = hand;
            Vector3 a = (w - Shoulder(i, w)).normalized;
            Vector3 pd = -skin - a * Vector3.Dot(-skin, a);
            pd = pd.sqrMagnitude > 1e-6f ? pd.normalized : Vector3.Cross(a, Mathf.Abs(a.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
            Vector3 b = Vector3.Cross(a, pd), thumb = side == 1 ? -b : b;
            float g = hand.w;
            int named = Mathf.RoundToInt(g);
            float curl = g < -0.5f ? 0 : g <= 1.5f ? Mathf.Lerp(0.25f, 1f, Mathf.Clamp01(g)) : 1f;
            var outFinger = named == 3 || named == 4 ? new Vector4(1, 0, 0, 0) : named == 5 ? new Vector4(1, 1, 0, 0)
                : named == 6 ? new Vector4(1, 0, 0, 1) : Vector4.zero;
            float thumbOut = named == 2 || named == 3 ? 1 : 1 - curl;
            void Add(Vector3 p0, Vector3 p1, float r) => caps.Add(new Capsule { A = p0, B = p1, R = r });

            Vector3 knuckles = w + a * (0.095f * s);
            Vector3 palmA = w + a * (0.025f * s), palmB = knuckles - a * (0.008f * s);
            Add(palmA + thumb * (0.016f * s), palmB + thumb * (0.016f * s), 0.019f * s);
            Add(palmA - thumb * (0.016f * s), palmB - thumb * (0.016f * s), 0.019f * s);
            float fistR = 0.021f * s * curl;
            if (fistR > 0.004f * s)
            {
                Vector3 front = knuckles + a * (0.012f * s) + pd * (0.01f * s * curl);
                Add(front + thumb * (0.026f * s), front - thumb * (0.026f * s), fistR);
            }
            float fingerR = 0.0085f * s;
            var length = new Vector4(0.075f, 0.085f, 0.080f, 0.065f) * s;
            var offset = new Vector4(0.027f, 0.009f, -0.009f, -0.027f) * s;
            var back = new Vector4(0, 0, 0.003f, 0.010f) * s;
            for (int f = 0; f < 4; f++)
            {
                float len = length[f] * Mathf.Max(outFinger[f], 1 - curl);
                if (len < fingerR) continue;
                Vector3 baseAt = knuckles + thumb * offset[f] - a * back[f];
                Add(baseAt, baseAt + a * (len - fingerR), fingerR);
            }
            float thumbLen = 0.06f * s * thumbOut;
            if (thumbLen > fingerR)
            {
                Vector3 tb = w + a * (0.03f * s) + thumb * (0.03f * s);
                Add(tb, tb + (a * 0.6f + thumb * 0.8f).normalized * thumbLen, 0.0095f * s);
            }
            return caps;
        }

        // Drawn a little thinner than the dent, so the skin it presses shows round it.
        static void DrawHand(List<GameObject> pool, List<Capsule> caps, Material mat)
        {
            int used = 0;
            GameObject Next(PrimitiveType type)
            {
                while (used >= pool.Count)
                {
                    var go = GameObject.CreatePrimitive(type);
                    UnityEngine.Object.DestroyImmediate(go.GetComponent<Collider>());
                    go.GetComponent<Renderer>().sharedMaterial = mat;
                    go.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
                    pool.Add(go);
                }
                var got = pool[used++];
                got.GetComponent<MeshFilter>().sharedMesh = PrimitiveMesh(type);
                got.SetActive(true);
                return got;
            }
            foreach (var c in caps)
            {
                float r = c.R * 0.9f;
                foreach (var end in new[] { c.A, c.B })
                {
                    var ball = Next(PrimitiveType.Sphere);
                    ball.transform.SetPositionAndRotation(end, Quaternion.identity);
                    ball.transform.localScale = Vector3.one * (2 * r);
                }
                Vector3 along = c.B - c.A;
                if (along.magnitude < 1e-4f) continue;
                var rod = Next(PrimitiveType.Cylinder);
                rod.transform.SetPositionAndRotation((c.A + c.B) * 0.5f, Quaternion.FromToRotation(Vector3.up, along));
                rod.transform.localScale = new Vector3(2 * r, along.magnitude * 0.5f, 2 * r);
            }
            for (int k = used; k < pool.Count; k++) pool[k].SetActive(false);
        }

        static readonly Dictionary<PrimitiveType, Mesh> Primitives = new Dictionary<PrimitiveType, Mesh>();
        static Mesh PrimitiveMesh(PrimitiveType type)
        {
            if (Primitives.TryGetValue(type, out var mesh)) return mesh;
            var go = GameObject.CreatePrimitive(type);
            mesh = go.GetComponent<MeshFilter>().sharedMesh;
            UnityEngine.Object.DestroyImmediate(go);
            return Primitives[type] = mesh;
        }

        static void Film(string dir)
        {
            var shader = Shader.Find("AvatarBridge/Touch Dent Test");
            if (shader == null || !shader.isSupported) { Log("FAIL AvatarBridge/Touch Dent Test did not compile"); return; }
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
            Directory.CreateDirectory(dir);

            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.3f, 0.3f, 0.34f);
            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.intensity = 1.15f;
            sun.shadows = LightShadows.Soft;
            sun.shadowBias = 0.005f;
            sun.shadowNormalBias = 0.05f;
            // From the toucher's side and the side camera's, so both views see a lit face.
            sun.transform.rotation = Quaternion.Euler(35, -40, 0);
            var fill = new GameObject("Fill").AddComponent<Light>();
            fill.type = LightType.Directional;
            fill.intensity = 0.3f;
            fill.transform.rotation = Quaternion.Euler(15, 150, 0);

            var dense = new Vector3(0, 1.25f, 0);
            var sparse = new Vector3(1.0f, 1.25f, 0);
            var mat = new Material(shader);
            Ball("Dense ball (40962 vertices)", dense, 0.09f, 6, mat);
            Ball("Low-poly ball (642 vertices)", sparse, 0.09f, 3, mat);

            var ghost = new Material(Shader.Find("Legacy Shaders/Transparent/Diffuse")) { color = new Color(0.45f, 0.7f, 1f, 0.3f) };
            var armMat = new Material(Shader.Find("Unlit/Color")) { color = new Color(1f, 0.75f, 0.1f) };
            var arm = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            arm.GetComponent<Renderer>().sharedMaterial = armMat;
            UnityEngine.Object.DestroyImmediate(arm.GetComponent<Collider>());
            var pool = new List<GameObject>();

            // Two views side by side: from the side, where a dent shows in outline, and three-quarter.
            Camera View(string name, Rect rect)
            {
                var cam = new GameObject(name).AddComponent<Camera>();
                cam.fieldOfView = 30;
                cam.nearClipPlane = 0.02f;
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = new Color(0.1f, 0.11f, 0.13f);
                cam.rect = rect;
                return cam;
            }
            var side = View("Side", new Rect(0, 0, 0.5f, 1));
            var quarter = View("Quarter", new Rect(0.5f, 0, 0.5f, 1));

            const int w = 1280, h = 720;
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            side.targetTexture = rt;
            quarter.targetTexture = rt;
            var read = new Texture2D(w, h, TextureFormat.RGB24, false);

            // Player 0 is the viewer, well away with hands down; player 1 touches, in front.
            Stand(0, new Vector3(2f, 0, -2f));
            const int toucher = 1;

            Vector3 front = new Vector3(-0.1f, 0.05f, -1f).normalized, top = new Vector3(0, 1f, -0.35f).normalized;
            var presses = new List<Press>
            {
                new Press { Label = "point: one fingertip", Gesture = 4, Centre = dense, Dir = front, Reach = 0.17f },
                new Press { Label = "open hand, laid on top", Gesture = -1, Centre = dense, Dir = top, Reach = 0.06f },
                new Press { Label = "fist", Gesture = 1, Centre = dense, Dir = front, Reach = 0.13f },
                new Press { Label = "victory: two fingers", Gesture = 5, Centre = dense, Dir = front, Reach = 0.18f },
                new Press { Label = "gun: index and thumb", Gesture = 3, Centre = dense, Dir = front, Reach = 0.17f },
                new Press { Label = "relaxed hand, stroked across the top", Gesture = 0, Centre = dense, Dir = top, Reach = 0.06f, Slide = 0.08f },
                new Press { Label = "open hand on 642 vertices", Gesture = -1, Centre = sparse, Dir = top, Reach = 0.06f },
            };

            const int perPress = 75;
            int frame = 0;
            var labels = new StringBuilder();
            foreach (var p in presses)
            {
                labels.AppendLine($"{frame}\t{frame + perPress - 1}\t{p.Label}");
                Stand(toucher, p.Centre + new Vector3(0.05f, -1.25f, -0.62f));
                Vector3 contact = p.Centre + p.Dir * 0.09f;
                side.transform.position = p.Centre + new Vector3(0.62f, 0.02f, contact.z - p.Centre.z);
                side.transform.LookAt(new Vector3(p.Centre.x, p.Centre.y + (contact.y - p.Centre.y) * 0.5f, p.Centre.z + (contact.z - p.Centre.z) * 0.5f));
                quarter.transform.position = contact + new Vector3(0.24f, 0.2f, -0.24f) + p.Dir * 0.14f;
                quarter.transform.LookAt(contact);
                for (int f = 0; f < perPress; f++, frame++)
                {
                    float t = f / (float) (perPress - 1);
                    // In over the first quarter, pressed 2.5 cm by 45%, held to 70%, out by the end.
                    float depth = t < 0.25f ? Mathf.Lerp(-0.12f, 0f, Smooth(t / 0.25f))
                                : t < 0.45f ? Mathf.Lerp(0f, 0.025f, Smooth((t - 0.25f) / 0.2f))
                                : t < 0.7f ? 0.025f
                                : Mathf.Lerp(0.025f, -0.12f, Smooth((t - 0.7f) / 0.3f));
                    float slide = p.Slide * (t < 0.45f ? -0.5f : t < 0.7f ? Mathf.Lerp(-0.5f, 0.5f, (t - 0.45f) / 0.25f) : 0.5f);
                    Vector3 surface = contact + Vector3.right * slide;
                    Vector3 at = surface - p.Dir * depth;
                    // A laid hand rests on its palm, which sits a palm's thickness above the press.
                    Vector3 wrist = p.Reach < 0.1f ? WristFor(toucher, at + p.Dir * 0.019f, p.Reach) : WristFor(toucher, at, p.Reach);
                    Right[toucher] = new Vector4(wrist.x, wrist.y, wrist.z, p.Gesture);
                    Publish(2);

                    DrawHand(pool, HandShape(toucher, Right[toucher], 1, p.Dir), ghost);
                    Vector3 shoulder = Shoulder(toucher, wrist), along = wrist - shoulder;
                    arm.transform.SetPositionAndRotation((shoulder + wrist) * 0.5f, Quaternion.FromToRotation(Vector3.up, along));
                    arm.transform.localScale = new Vector3(0.005f, along.magnitude * 0.5f, 0.005f);

                    side.Render();
                    quarter.Render();
                    RenderTexture.active = rt;
                    read.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                    RenderTexture.active = null;
                    File.WriteAllBytes(Path.Combine(dir, $"frame_{frame:0000}.png"), read.EncodeToPNG());
                }
            }
            side.targetTexture = null;
            quarter.targetTexture = null;
            rt.Release();
            File.WriteAllText(Path.Combine(dir, "labels.tsv"), labels.ToString());
            Log($"film: {frame} frames in {dir}");
        }

        static float Smooth(float x) { x = Mathf.Clamp01(x); return x * x * (3 - 2 * x); }

        static void Ball(string name, Vector3 at, float radius, int subdivisions, Material mat)
        {
            var go = new GameObject(name);
            go.transform.position = at;
            go.AddComponent<MeshFilter>().sharedMesh = Icosphere(radius, subdivisions);
            go.AddComponent<MeshRenderer>().sharedMaterial = mat;
        }

        internal static Mesh Icosphere(float radius, int subdivisions)
        {
            float t = (1 + Mathf.Sqrt(5)) / 2;
            var v = new List<Vector3>
            {
                new Vector3(-1, t, 0), new Vector3(1, t, 0), new Vector3(-1, -t, 0), new Vector3(1, -t, 0),
                new Vector3(0, -1, t), new Vector3(0, 1, t), new Vector3(0, -1, -t), new Vector3(0, 1, -t),
                new Vector3(t, 0, -1), new Vector3(t, 0, 1), new Vector3(-t, 0, -1), new Vector3(-t, 0, 1),
            };
            for (int i = 0; i < v.Count; i++) v[i] = v[i].normalized;
            var tris = new List<int>
            {
                0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11, 1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8,
                3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9, 4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1,
            };
            for (int s = 0; s < subdivisions; s++)
            {
                var cache = new Dictionary<long, int>();
                int Mid(int a, int b)
                {
                    long key = a < b ? ((long) a << 32) | (uint) b : ((long) b << 32) | (uint) a;
                    if (cache.TryGetValue(key, out int m)) return m;
                    v.Add(((v[a] + v[b]) * 0.5f).normalized);
                    cache[key] = v.Count - 1;
                    return v.Count - 1;
                }
                var next = new List<int>(tris.Count * 4);
                for (int i = 0; i < tris.Count; i += 3)
                {
                    int a = tris[i], b = tris[i + 1], c = tris[i + 2];
                    int ab = Mid(a, b), bc = Mid(b, c), ca = Mid(c, a);
                    next.AddRange(new[] { a, ab, ca, b, bc, ab, c, ca, bc, ab, bc, ca });
                }
                tris = next;
            }
            var mesh = new Mesh { indexFormat = IndexFormat.UInt32 };
            var pos = new Vector3[v.Count];
            for (int i = 0; i < v.Count; i++) pos[i] = v[i] * radius;
            mesh.vertices = pos;
            mesh.normals = v.ToArray();
            mesh.triangles = tris.ToArray();
            mesh.RecalculateBounds();
            // Dents move vertices up to 4 cm, past where the bounds would cull them.
            mesh.bounds = new Bounds(mesh.bounds.center, mesh.bounds.size + Vector3.one * 0.1f);
            return mesh;
        }
    }
}
#endif
