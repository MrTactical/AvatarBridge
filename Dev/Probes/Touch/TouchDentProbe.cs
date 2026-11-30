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
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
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

        // The measured hand the shader includes, read from its text so the ghost can never disagree.
        static Vector3[] Joint, FingerR;
        static Vector4[] Palm;
        static Vector4 PalmR;
        static Vector2 ShoulderAt;
        static void LoadTemplate()
        {
            if (Joint != null) return;
            string text = File.ReadAllText(Path.Combine(Application.dataPath, "AvatarBridge/Editor/Touch/touch_hand_template.cginc"));
            var v = new List<float[]>();
            foreach (Match m in Regex.Matches(text, @"float[234]\(([^)]*)\)"))
                v.Add(Array.ConvertAll(m.Groups[1].Value.Split(','), x => float.Parse(x, CultureInfo.InvariantCulture)));
            Vector3 V3(float[] x) => new Vector3(x[0], x[1], x[2]);
            Joint = v.GetRange(0, 160).ConvertAll(V3).ToArray();
            FingerR = v.GetRange(160, 5).ConvertAll(V3).ToArray();
            Palm = v.GetRange(165, 4).ConvertAll(x => new Vector4(x[0], x[1], x[2], x[3])).ToArray();
            PalmR = new Vector4(v[169][0], v[169][1], v[169][2], v[169][3]);
            ShoulderAt = new Vector2(v[170][0], v[170][1]);
        }

        static float Height(int i) => Root[i].w > 0.05f ? Mathf.Clamp(Root[i].w, 0.23f, 9.3f) : 1.55f;

        // The shader's shoulder guess (touch_dent.cginc, TouchHand), so a wrist can be placed for
        // a press: the hand points from here through the wrist.
        static Vector3 Shoulder(int i, Vector3 wrist)
        {
            LoadTemplate();
            float h = Height(i);
            Vector3 chest = Chest[i], up = ((Vector3) Head[i] - chest).normalized;
            return chest + up * (ShoulderAt.x * h) + OutDir(i, wrist, 1, up) * (ShoulderAt.y * h);
        }

        // The shader's side of the body for a hand: from the other hand, from the chest when close.
        static Vector3 OutDir(int i, Vector3 w, int side, Vector3 up)
        {
            Vector3 other = side == 1 ? (Vector3) Left[i] : (Vector3) Right[i];
            Vector3 across = other.sqrMagnitude > 1e-6f ? w - other : Vector3.zero;
            across -= up * Vector3.Dot(across, up);
            Vector3 own = w - (Vector3) Chest[i];
            own -= up * Vector3.Dot(own, up);
            Vector3 lateral = across + own * Mathf.Clamp01(1 - across.magnitude / (0.1f * Height(i)));
            return lateral.magnitude > 1e-4f ? lateral.normalized : Vector3.zero;
        }

        // The shader's hand frame (touch_dent.cginc, TouchHand): it points from the guessed shoulder
        // through the wrist; its palm faces the skin when laid along it, else a relaxed arm's way.
        static void Frame(int i, Vector3 w, Vector3 skin, int side, out Vector3 a, out Vector3 thumb, out Vector3 pd)
        {
            LoadTemplate();
            float h = Height(i);
            Vector3 chest = Chest[i], up = (Vector3) Head[i] - chest;
            up = up.sqrMagnitude > 1e-6f ? up.normalized : Vector3.up;
            Vector3 outDir = OutDir(i, w, side, up);
            a = w -(chest + up * (ShoulderAt.x * h) + outDir * (ShoulderAt.y * h));
            a = a.sqrMagnitude > 1e-8f ? a.normalized : -up;
            Vector3 rest = -up - outDir, pdRest = rest - a * Vector3.Dot(rest, a);
            pdRest = pdRest.sqrMagnitude > 1e-6f ? pdRest.normalized : Vector3.Cross(a, Mathf.Abs(a.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
            pd = -skin - a * Vector3.Dot(-skin, a);
            float lay = Smooth((pd.magnitude - 0.5f) / 0.35f);
            pd = Vector3.Lerp(pdRest, pd.sqrMagnitude > 1e-6f ? pd.normalized : pdRest, lay);
            pd = pd.sqrMagnitude > 1e-6f ? pd.normalized : pdRest;
            Vector3 b = Vector3.Cross(a, pd);
            thumb = side == 1 ? -b : b;
        }

        // The template point that meets the skin first when a gesture pushes straight in: the joint
        // furthest along the hand, a fingertip as it is, a knuckle plus its skin.
        static Vector3 Lead(float gesture)
        {
            LoadTemplate();
            int row = gesture > -0.5f && gesture < 1.5f ? (gesture < 0.5f ? 1 : 2) : Mathf.Clamp(Mathf.RoundToInt(gesture) + 1, 0, 7);
            Vector3 lead = Vector3.zero;
            for (int k = 0; k < 20; k++)
            {
                Vector3 j = Joint[row * 20 + k];
                if (k % 4 != 3) j.x += FingerR[k / 4].y;
                if (j.x > lead.x) lead = j;
            }
            return lead;
        }

        // Where the right wrist goes for template point `lead` to sit at `at`, in the frame the
        // shader builds against skin facing `skin`.
        static Vector3 WristFor(int i, Vector3 at, Vector3 lead, Vector3 skin)
        {
            float h = Height(i);
            Vector3 w = at - Vector3.forward * (lead.x * h);
            for (int k = 0; k < 12; k++)
            {
                Frame(i, w, skin, 1, out var a, out var thumb, out var pd);
                w = at - (a * lead.x + thumb * lead.y + pd * lead.z) * h;
            }
            return w;
        }

        struct Press
        {
            public string Label;
            public float Gesture;
            public Vector3 Centre, Dir;     // the ball pressed, and where on it (from its centre)
            public bool Flat;               // a plate instead: Centre is the point on it, Dir its facing
            public Vector3 Lead;            // the template point that meets the skin
            public float Slide;             // metres moved sideways while held
            public float Deep;              // metres pressed in when held, 0 for 2.5 cm
        }

        // The guessed hand as capsules, mirroring TouchHand in touch_dent.cginc against skin facing
        // `skin` (the shader takes each vertex's own facing; near the contact they agree).
        struct Capsule { public Vector3 A, B; public float R; }

        static List<Capsule> HandShape(int i, Vector4 hand, int side, Vector3 skin)
        {
            LoadTemplate();
            var caps = new List<Capsule>();
            float h = Height(i);
            Vector3 w = hand;
            Frame(i, w, skin, side, out var a, out var thumb, out var pd);
            Vector3 World(Vector3 j) => w + (a * j.x + thumb * j.y + pd * j.z) * h;
            float g = hand.w;
            bool squeeze = g > -0.5f && g < 1.5f;
            int g0 = squeeze ? 1 : Mathf.Clamp(Mathf.RoundToInt(g) + 1, 0, 7), g1 = squeeze ? 2 : g0;
            float t = squeeze ? Mathf.Clamp01(g) : 0;
            void Add(Vector3 p0, Vector3 p1, float r) => caps.Add(new Capsule { A = p0, B = p1, R = r });

            for (int m = 0; m < 4; m++)
                Add(World(new Vector3(Palm[m].x, Palm[m].z, Palm[m].w)), World(new Vector3(Palm[m].y, Palm[m].z, Palm[m].w)), PalmR[m] * h);
            for (int f = 0; f < 5; f++)
            {
                Vector3 r = FingerR[f] * h;
                int k0 = g0 * 20 + f * 4, k1 = g1 * 20 + f * 4;
                Vector3 J(int k) => World(Vector3.Lerp(Joint[k0 + k], Joint[k1 + k], t));
                Vector3 j0 = J(0), j1 = J(1), j2 = J(2), j3 = J(3), tipDir = j3 - j2;
                j3 -= tipDir * (r.z / Mathf.Max(tipDir.magnitude, r.z * 1.5f));
                Add(j0, j1, r.x);
                Add(j1, j2, r.y);
                Add(j2, j3, r.z);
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
            // Flat skin, 2 mm between vertices: a wall to poke and a table to lay a hand on.
            var wall = new Vector3(2.0f, 1.25f, 0);
            var table = new Vector3(3.0f, 1.1f, 0);
            Plate("Wall (22801 vertices)", wall, Vector3.back, mat);
            Plate("Table (22801 vertices)", table, Vector3.up, mat);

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
            // A laid hand meets the skin with its palm, a little short of the knuckles.
            LoadTemplate();
            var laid = new Vector3(0.035f, 0, Palm[1].w + PalmR.y);
            var presses = new List<Press>
            {
                new Press { Label = "point: one fingertip", Gesture = 4, Centre = dense, Dir = front, Lead = Lead(4) },
                new Press { Label = "open hand, laid on top", Gesture = -1, Centre = dense, Dir = top, Lead = laid },
                new Press { Label = "fist", Gesture = 1, Centre = dense, Dir = front, Lead = Lead(1) },
                new Press { Label = "victory: two fingers", Gesture = 5, Centre = dense, Dir = front, Lead = Lead(5) },
                new Press { Label = "gun: index and thumb", Gesture = 3, Centre = dense, Dir = front, Lead = Lead(3) },
                new Press { Label = "relaxed hand, stroked across the top", Gesture = 0, Centre = dense, Dir = top, Lead = laid, Slide = 0.08f },
                new Press { Label = "open hand on 642 vertices", Gesture = -1, Centre = sparse, Dir = top, Lead = laid },
                new Press { Label = "flat: point", Gesture = 4, Centre = wall, Dir = Vector3.back, Flat = true, Lead = Lead(4) },
                new Press { Label = "flat: fist", Gesture = 1, Centre = wall, Dir = Vector3.back, Flat = true, Lead = Lead(1) },
                new Press { Label = "flat: open hand laid down", Gesture = -1, Centre = table, Dir = Vector3.up, Flat = true, Lead = laid },
                new Press { Label = "flat: relaxed hand laid down", Gesture = 0, Centre = table, Dir = Vector3.up, Flat = true, Lead = laid },
                new Press { Label = "flat: point, 6 cm deep", Gesture = 4, Centre = wall, Dir = Vector3.back, Flat = true, Lead = Lead(4), Deep = 0.06f },
                new Press { Label = "flat: open hand laid down, 6 cm deep", Gesture = -1, Centre = table, Dir = Vector3.up, Flat = true, Lead = laid, Deep = 0.06f },
            };

            var printMat = new Material(Shader.Find("Hidden/TouchDentPerf"));
            var printRt = new RenderTexture(256, 256, 0, RenderTextureFormat.ARGBFloat);
            var printRead = new Texture2D(256, 256, TextureFormat.RGBAFloat, false);
            string printDir = Path.Combine(Path.GetDirectoryName(dir), "prints");
            Directory.CreateDirectory(printDir);
            int pressNo = 0;

            const int perPress = 75;
            int frame = 0;
            var labels = new StringBuilder();
            foreach (var p in presses)
            {
                pressNo++;
                labels.AppendLine($"{frame}\t{frame + perPress - 1}\t{p.Label}");
                Stand(toucher, p.Centre + new Vector3(0.05f, -1.25f, -0.62f));
                Vector3 contact = p.Flat ? p.Centre : p.Centre + p.Dir * 0.09f;
                side.transform.position = p.Centre + new Vector3(0.62f, 0.02f, contact.z - p.Centre.z);
                side.transform.LookAt(new Vector3(p.Centre.x, p.Centre.y + (contact.y - p.Centre.y) * 0.5f, p.Centre.z + (contact.z - p.Centre.z) * 0.5f));
                quarter.transform.position = contact + new Vector3(0.24f, 0.2f, -0.24f) + p.Dir * 0.14f;
                quarter.transform.LookAt(contact);
                for (int f = 0; f < perPress; f++, frame++)
                {
                    float t = f / (float) (perPress - 1);
                    // In over the first quarter, pressed 2.5 cm by 45%, held to 70%, out by the end.
                    float deep = p.Deep > 0 ? p.Deep : 0.025f;
                    float depth = t < 0.25f ? Mathf.Lerp(-0.12f, 0f, Smooth(t / 0.25f))
                                : t < 0.45f ? Mathf.Lerp(0f, deep, Smooth((t - 0.25f) / 0.2f))
                                : t < 0.7f ? deep
                                : Mathf.Lerp(deep, -0.12f, Smooth((t - 0.7f) / 0.3f));
                    float slide = p.Slide * (t < 0.45f ? -0.5f : t < 0.7f ? Mathf.Lerp(-0.5f, 0.5f, (t - 0.45f) / 0.25f) : 0.5f);
                    Vector3 surface = contact + Vector3.right * slide;
                    Vector3 at = surface - p.Dir * depth;
                    Vector3 wrist = WristFor(toucher, at, p.Lead, p.Dir);
                    Right[toucher] = new Vector4(wrist.x, wrist.y, wrist.z, p.Gesture);
                    Publish(2);

                    if (f == 41)
                        Print(printMat, printRt, printRead, p.Centre, p.Flat ? 0 : 0.09f, p.Dir, Path.Combine(printDir, $"print_{pressNo}.png"), p.Label);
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
            printRt.Release();
            File.WriteAllText(Path.Combine(dir, "labels.tsv"), labels.ToString());
            Log($"film: {frame} frames in {dir}");
        }

        // The dent's depth over a 20 cm patch round a contact, straight from the shader, seen from
        // outside: what the ghost hand hides in the film. Brightest is 25 mm. Radius 0: a plate.
        static void Print(Material mat, RenderTexture rt, Texture2D read, Vector3 centre, float radius, Vector3 dir, string path, string label)
        {
            Vector3 t1 = Vector3.Cross(Vector3.up, dir);
            t1 = (t1.sqrMagnitude > 1e-4f ? t1 : Vector3.Cross(Vector3.forward, dir)).normalized;
            Vector3 t2 = Vector3.Cross(dir, t1);
            mat.SetVector("_PrintCentre", new Vector4(centre.x, centre.y, centre.z, radius));
            mat.SetVector("_PrintDir", dir);
            mat.SetVector("_PrintT1", t1);
            mat.SetVector("_PrintT2", t2);
            var cb = new CommandBuffer();
            cb.SetRenderTarget(rt);
            cb.ClearRenderTarget(false, true, Color.clear);
            cb.DrawProcedural(Matrix4x4.identity, mat, 2, MeshTopology.Points, 256 * 256);
            Graphics.ExecuteCommandBuffer(cb);
            cb.Release();
            RenderTexture.active = rt;
            read.ReadPixels(new Rect(0, 0, 256, 256), 0, 0);
            read.Apply();
            RenderTexture.active = null;
            var px = read.GetPixels();
            var shade = new Color[px.Length];
            float max = 0, facing = 1;
            int dented = 0;
            for (int k = 0; k < px.Length; k++)
            {
                float d = px[k].r;
                max = Mathf.Max(max, d);
                if (d > 1e-5f) facing = Mathf.Min(facing, px[k].g);
                if (d > 0.002f) dented++;
                float g = Mathf.Clamp01(d / 0.025f);
                shade[k] = new Color(g, g * 0.8f, g * 0.55f);
            }
            var img = new Texture2D(256, 256, TextureFormat.RGB24, false);
            img.SetPixels(shade);
            File.WriteAllBytes(path, img.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(img);
            float cell = 20f / 256;   // cm a pixel
            // Facing: the least the bent normal still points the old way; below 0 it faces into the skin.
            Log($"print {label}: deepest {max * 1000:0.0} mm, {dented * cell * cell:0.0} cm2 over 2 mm, facing {facing:0.00}");
        }

        static float Smooth(float x) { x = Mathf.Clamp01(x); return x * x * (3 - 2 * x); }

        // A 30 cm square of skin facing `normal`, 150 cells a side.
        static void Plate(string name, Vector3 at, Vector3 normal, Material mat)
        {
            const int n = 150;
            const float size = 0.3f;
            var rot = Quaternion.FromToRotation(Vector3.forward, normal);
            var v = new Vector3[(n + 1) * (n + 1)];
            var nm = new Vector3[v.Length];
            for (int y = 0; y <= n; y++)
                for (int x = 0; x <= n; x++)
                {
                    v[y * (n + 1) + x] = rot * new Vector3((x / (float) n - 0.5f) * size, (y / (float) n - 0.5f) * size, 0);
                    nm[y * (n + 1) + x] = normal;
                }
            var tri = new int[n * n * 6];
            for (int y = 0, k = 0; y < n; y++)
                for (int x = 0; x < n; x++, k += 6)
                {
                    int i = y * (n + 1) + x;
                    // Wound so the front faces `normal`.
                    tri[k] = i; tri[k + 1] = i + 1; tri[k + 2] = i + n + 1;
                    tri[k + 3] = i + 1; tri[k + 4] = i + n + 2; tri[k + 5] = i + n + 1;
                }
            var mesh = new Mesh { vertices = v, normals = nm, triangles = tri };
            mesh.RecalculateBounds();
            var go = new GameObject(name);
            go.transform.position = at;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = mat;
        }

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
