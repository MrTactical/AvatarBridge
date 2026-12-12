#if CVR_CCK_EXISTS && AVATARBRIDGE_YAPS
// Where a bent plug actually ends up when only the screen atlas can answer, measured in the
// hole's own frame with two orthographic silhouette cameras, against the editor preview of
// the same scene.
//
//   -executeMethod AvatarBridge.Regression.YapsAtlasMatrixTest.Run
//
// One line per case: [YapsAtlasMatrix] PASS|FAIL|INVALID <case>: <numbers>. PASS means the plug
// entered the hole along its axis. The control must PASS and the socket turned after the build
// must FAIL, or nothing else counts. A case marked Known is a failure nobody has fixed yet;
// any other FAIL fails the run. The portal cases count the second copy's pixels in front of
// the exit. Everything it makes is deleted afterwards.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ABI.CCK.Components;
using ABI.CCK.Scripts;
using AvatarBridge.Yaps;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace AvatarBridge.Regression
{
    public static class YapsAtlasMatrixTest
    {
        const string Tag = "[YapsAtlasMatrix] ";
        const string Dir = "Assets/__YapsAtlasMatrix";
        const int W = 768;

        // Pass bars, fixed before the first run.
        const float MinDepth = 0.25f;     // plug lengths reached past the entrance
        const float MaxAxis = 0.02f;      // m off the hole's axis anywhere past the entrance
        const float MaxTipDelta = 0.02f;  // m between the atlas tip and the editor preview's tip
        const int MinBend = 200;          // px the plug moves when the sockets appear
        const int MinExit = 1000;         // px of the second copy in front of a portal's exit

        static readonly Color32 Back = new Color32(255, 0, 255, 255);
        static int HipsId => Shader.PropertyToID("_CVR_PlayerHipPositions");
        static int ParamsId => Shader.PropertyToID("CVRGlobalParams1");

        static void Log(string s) => Debug.Log(Tag + s);

        // --- scene ---------------------------------------------------------------
        static GameObject body, partner, prop, own;
        static Transform hips, partnerHips;
        static YapsSocket holeA, holeB, holeC, ring;
        static Renderer propR, partnerR, ownR;
        static Camera camA, camB, camC, mirror, mirror768;
        static RenderTexture rt, rtMirror, rtMirror768;
        static Texture2D read;
        static MaterialPropertyBlock block;
        static readonly List<(Transform t, Vector3 p, Quaternion r, Vector3 s)> poses = new List<(Transform, Vector3, Quaternion, Vector3)>();
        static readonly List<Renderer> hidden = new List<Renderer>();

        class Case
        {
            public string Name, Kind = "partner", Known;
            public float Theta, Psi, Gap = 0.6f;
            public bool Hips, Hook, LitB, AtlasOff, ExpectStraight, AroundPlug, Portal;
            public Camera Before;
            public bool PartnerActive => Kind == "partner" || PartnerAlways;
            public bool PartnerAlways;
            public Action Setup;                                   // before the frame is read
            public Action<Vector3, Vector3, Vector3, Vector3, Vector3> Place; // R, f, E, s, u
            public Action AfterPreview;
            public int[] Debugs = { 1, 2, 3 };
        }

        public static void Run()
        {
            int code = 2;
            var before = AssetFiles();
            var generated = GeneratedFiles.Snapshot();
            try { code = Matrix(); }
            catch (Exception e) { Debug.LogException(e); code = 2; }
            finally
            {
                Shader.SetGlobalVectorArray(HipsId, new Vector4[255]);
                Shader.SetGlobalVector(ParamsId, Vector4.zero);
                foreach (var t in new Object[] { rt, rtMirror, rtMirror768, read }) if (t != null) Object.DestroyImmediate(t);
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                GeneratedFiles.DeleteNew(generated);
                AssetDatabase.DeleteAsset(Dir);
                Cleanup(before);
            }
            Log("RESULT " + (code == 0 ? "harness trusted, all cases valid" : code == 1 ? "harness untrusted or a case invalid" : "exception"));
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        // --- the matrix ----------------------------------------------------------

        static int Matrix()
        {
            Build();
            float L = YapsNativeBuilder.WorldLength(propR, propR.sharedMaterial);
            Log($"plug length {L:0.000} m; GPU {SystemInfo.graphicsDeviceType}; bars: depth >= {MinDepth} L, axis <= {MaxAxis * 100} cm, " +
                $"tip vs preview <= {MaxTipDelta * 100} cm, bend > {MinBend} px");

            // Spots: nothing but plugs may show on the background.
            Reset(new Case { PartnerAlways = true });
            foreach (var s in new[] { holeA, holeB, holeC, ring }) s.gameObject.SetActive(true);
            Aim(holeA.transform.position, -holeA.transform.forward, holeA.transform.up, Vector3.Cross(holeA.transform.up, -holeA.transform.forward));
            int spots = Count(Frame(camA, null)) + Count(Frame(camB, null));
            Log($"{(spots == 0 ? "PASS" : "FAIL")} spots: {spots} px off the background with every plug hidden");

            var cases = new List<Case>
            {
                // Harness.
                new Case { Name = "control partner th0 psi0 hips-off" },
                new Case { Name = "wrong socket-turned-90 partner", AfterPreview = () => holeA.transform.Rotate(holeA.transform.up, 90f, Space.World) },
                // The system.
                new Case { Name = "partner th30 psi20 hips-off", Theta = 30, Psi = 20 },
                new Case { Name = "partner th30 psi20 hips-on", Theta = 30, Psi = 20, Hips = true },
                new Case { Name = "partner th30 body-scale-0.5", Theta = 30, Setup = () => body.transform.localScale = Vector3.one * 0.5f },
                new Case { Name = "partner th30 body-scale-2", Theta = 30, Setup = () => body.transform.localScale = Vector3.one * 2f },
                new Case { Name = "partner th30 body-rotated", Theta = 30, Setup = () => body.transform.rotation = Quaternion.Euler(15, 90, 0) },
                new Case { Name = "prop th0 psi0 hips-on", Kind = "prop", Hips = true },
                new Case { Name = "prop th30 psi20 hips-on", Kind = "prop", Theta = 30, Psi = 20, Hips = true },
                new Case { Name = "prop th30 psi20 hips-off", Kind = "prop", Theta = 30, Psi = 20 },
                // Worn on its own avatar with own sockets off (selfSockets 0, hole A is number 1): the bit list refuses it.
                new Case { Name = "own th30 hips-on", Kind = "own", Theta = 30, Hips = true, ExpectStraight = true },
                // H2: a second hole nearer the plug's base than the target.
                new Case { Name = "H2 prop neighbour-near-base th30", Kind = "prop", Theta = 30, Hips = true, Place = (R, f, E, s, u) => Beside(E, R, s, true) },
                new Case { Name = "H2 prop neighbour-far-side th30", Kind = "prop", Theta = 30, Hips = true, Place = (R, f, E, s, u) => Beside(E, R, s, false) },
                new Case { Name = "H2 partner neighbour-near-base th30", Theta = 30, Hips = true, Place = (R, f, E, s, u) => Beside(E, R, s, true) },
                // H1: the holder's hand ring at the prop's base.
                new Case { Name = "H1 prop hand-ring-3cm-beside-base th30", Kind = "prop", Theta = 30, Hips = true,
                    Place = (R, f, E, s, u) => Ring(R + s * 0.03f, f, u) },
                new Case { Name = "H1 prop hand-ring-round-shaft th30", Kind = "prop", Theta = 30, Hips = true,
                    Place = (R, f, E, s, u) => Ring(R + f * (0.3f * L), f, u) },
                new Case { Name = "H1 prop hand-ring held 1m from body", Kind = "prop", Gap = 1f / L, Hips = true, ExpectStraight = true, AroundPlug = true,
                    Known = "the holder's hand ring keeps a held prop bent away from any body",
                    Place = (R, f, E, s, u) => Ring(R + s * 0.03f, f, u) },
                // H4: the light tier, the atlas off, a lit neighbour on the far side.
                new Case { Name = "H4 prop atlas-on lit-neighbour th30", Kind = "prop", Theta = 30, Hips = true, LitB = true, Place = (R, f, E, s, u) => Beside(E, R, s, false) },
                new Case { Name = "H4 prop atlas-off lit-neighbour th30", Kind = "prop", Theta = 30, Hips = true, LitB = true, AtlasOff = true,
                    Known = "with the atlas off only the neighbour's lights can answer, as with DPS", Place = (R, f, E, s, u) => Beside(E, R, s, false) },
                // First person: AvatarClone hides the wearer's shadowless renderers in the head camera.
                new Case { Name = "FP prop own-atlas-hidden other-avatar-grabs unlit", Kind = "prop", Theta = 30, Hips = true, Hook = true, PartnerAlways = true, Debugs = new[] { 1, 2, 3, 6 } },
                new Case { Name = "FP prop own-atlas-hidden other-avatar-grabs lit-neighbour", Kind = "prop", Theta = 30, Hips = true, LitB = true, Hook = true, PartnerAlways = true,
                    Place = (R, f, E, s, u) => Beside(E, R, s, false), Debugs = new[] { 1, 2, 3, 6 } },
                new Case { Name = "FP prop own-atlas-hidden after-1024x576-mirror", Kind = "prop", Theta = 30, Hips = true, Hook = true, Before = mirror, Debugs = new[] { 1, 2, 3, 6 } },
                new Case { Name = "FP prop own-atlas-hidden after-768-mirror", Kind = "prop", Theta = 30, Hips = true, Hook = true, Before = mirror768, Debugs = new[] { 1, 2, 3, 6 } },
                // H5: the hole under a non-uniformly scaled bone, turned against it.
                new Case { Name = "H5 partner skewed-parent th0", Known = "a socket under a non-uniformly scaled bone reads its facing skewed", Setup = () => { hips.localScale = new Vector3(1f, 1.4f, 0.8f); holeA.transform.Rotate(Vector3.right, 35f, Space.Self); } },
            };

            var results = new Dictionary<string, string>();
            var unexpected = new List<string>();
            bool allValid = true;
            void One(Case c, string extra = null)
            {
                string v = RunCase(c, L, extra);
                results[c.Name] = v;
                if (v == "INVALID") allValid = false;
                if (v == "FAIL" && c.Known != null) Log($"KNOWN {c.Name}: {c.Known}");
                else if (v == "FAIL" && !c.Name.StartsWith("wrong ")) unexpected.Add(c.Name);
            }
            foreach (var c in cases) One(c);

            // H3 / P2: a plug baked on the avatar, then dragged out and made a prop.
            var made = MadeProp();
            foreach (bool hipsOn in new[] { true, false })
                One(new Case { Name = $"H3 prop-made-from-avatar-plug th30 hips-{(hipsOn ? "on" : "off")}", Kind = "own", Theta = 30, Hips = hipsOn, Debugs = new[] { 1, 2, 3, 5 } }, made);

            // Portals last, as they rebuild the sockets: the partner's plug drawn twice, A leading to
            // C, then C leading back to A as well, as a mouth and a hole paired both ways.
            var bo = SkinPartner();
            Log($"partner two at once: {(bo.Ok ? "ok" : "FAILED")} {bo.Message} {string.Join(" | ", bo.Notes)}; portal band {partnerR.sharedMaterial.GetFloat("_YAPS_PortalSpan"):0.000}");
            holeA.portalExit = holeC;
            YapsNativeBuilder.RebuildMarkers(holeA);
            Unlit();
            Log($"portal A: {YapsSocketBuilder.PortalNote(holeA)}; partner shader {partnerR.sharedMaterial.shader.name}, copy start {partnerR.sharedMaterial.GetFloat("_YAPS_CopyStart")}");
            One(new Case { Name = "portal one-way A to C partner th0", Gap = 0.3f, Portal = true });
            holeC.portalExit = holeA;
            YapsNativeBuilder.RebuildMarkers(holeC);
            Unlit();
            Log($"portal C: {YapsSocketBuilder.PortalNote(holeC)}");
            One(new Case { Name = "portal two-way A and C partner th0", Gap = 0.3f, Portal = true });

            bool trusted = results["control partner th0 psi0 hips-off"] == "PASS" && results["wrong socket-turned-90 partner"] == "FAIL" && spots == 0;
            Log(trusted ? "HARNESS trusted: control PASS, turned socket FAIL, no spots" : "HARNESS UNTRUSTED: control or wrong case or spots did not come out as required");
            Log(unexpected.Count == 0 ? "no unexpected failures" : $"UNEXPECTED FAIL ({unexpected.Count}): " + string.Join("; ", unexpected));
            return trusted && allValid && unexpected.Count == 0 ? 0 : 1;
        }

        static void Beside(Vector3 E, Vector3 R, Vector3 s, bool nearBase)
        {
            float side = Mathf.Sign(Vector3.Dot(R - E, s));
            if (side == 0f) side = 1f;
            holeB.gameObject.SetActive(true);
            holeB.transform.SetPositionAndRotation(E + s * (0.08f * (nearBase ? side : -side)), holeA.transform.rotation);
        }

        static void Ring(Vector3 at, Vector3 f, Vector3 u)
        {
            ring.gameObject.SetActive(true);
            ring.transform.SetPositionAndRotation(at, Quaternion.LookRotation(f, u));
        }

        // --- one case --------------------------------------------------------------

        static string RunCase(Case c, float L, string extra = null)
        {
            Reset(c);
            c.Setup?.Invoke();
            var plugR = c.Kind == "prop" ? propR : c.Kind == "own" ? ownR : partnerR;
            plugR.enabled = true;
            var plugMat = plugR.sharedMaterial;

            // The hole's frame, read once: the wrong case turns the socket after this.
            Vector3 E = holeA.transform.position, a = -holeA.transform.forward, u = holeA.transform.up;
            Vector3 s = Vector3.Cross(u, a).normalized;
            var R = E + Quaternion.AngleAxis(c.Theta, u) * holeA.transform.forward * (c.Gap * L);
            var f = Quaternion.AngleAxis(c.Psi, s) * (E - R).normalized;
            Put(c.Kind, R, Quaternion.LookRotation(f, Vector3.ProjectOnPlane(u, f)));
            c.Place?.Invoke(R, f, E, s, u);
            if (c.LitB) holeB.transform.Find(YapsSocketBuilder.LightsName).gameObject.SetActive(true);
            var hipAt = hips.position;
            Aim(c.AroundPlug ? R + f * (0.5f * L) : E + a * (0.2f * L), a, u, s);

            int lights = Object.FindObjectsOfType<Light>().Count(l => l.isActiveAndEnabled);
            int lightsWant = c.LitB ? 2 : 0;

            var sockets = new[] { holeA, holeB, holeC, ring };
            var active = sockets.Select(x => x.gameObject.activeSelf).ToArray();
            foreach (var x in sockets) x.gameObject.SetActive(false);
            var straight = Snap(c, false);
            for (int i = 0; i < sockets.Length; i++) sockets[i].gameObject.SetActive(active[i]);

            // The editor's answer: the preview block, with the atlas switched off so it cannot override.
            Override(plugR, "_YAPS_UseAtlas", 0f);
            holeA.preview = true;
            holeA.PreviewTick();
            var preview = Snap(c, false);
            holeA.preview = false;
            holeA.PreviewTick();
            Override(plugR, "_YAPS_UseAtlas", c.AtlasOff ? 0f : plugMat.GetFloat("_YAPS_UseAtlas"));
            c.AfterPreview?.Invoke();

            plugR.GetPropertyBlock(block);
            float flags = block.GetVector("_YAPS_SocketFlags").x;
            var atlasTex = Shader.GetGlobalTexture("_YAPS_Atlas");
            var atlas = Snap(c, true);

            var dbg = new List<string>();
            foreach (int mode in c.Debugs)
            {
                Override(plugR, "_YAPS_Debug", mode);
                var shot = Frame(camA, c, true);
                dbg.Add($"{DebugName(mode)}={Shown(shot, R, f, a, s, E, L):0.00}");
            }
            Override(plugR, "_YAPS_Debug", 0f);

            float exitOff = 0;
            int exitPx = c.Portal ? ExitPixels(c, out exitOff) : 0;
            // Through a portal the second copy leaves the far side of the body: A's half only.
            float maxA = c.Portal ? 0.5f * Vector3.Dot(holeC.transform.position - E, a) : float.PositiveInfinity;
            var mp = Metrics(preview, E, a, u, s, maxA);
            var ma = Metrics(atlas, E, a, u, s, maxA);
            int bend = 0;
            for (int i = 0; i < atlas.a.Length; i++) if (Hit(atlas.a[i]) != Hit(straight.a[i])) bend++;
            float tipDelta = mp.Any && ma.Any ? Vector3.Distance(mp.Tip, ma.Tip) : float.NaN;
            var hipLat = Vector3.ProjectOnPlane(hipAt - E, a).normalized;
            float towardHip = ma.Any ? Vector3.Dot(Vector3.ProjectOnPlane(ma.Tip - E, a), hipLat) : float.NaN;
            string toB = holeB.gameObject.activeInHierarchy && ma.Any
                ? $" tipToBAxis={Vector3.ProjectOnPlane(ma.Tip - holeB.transform.position, holeB.transform.forward).magnitude * 100:0.0}cm"
                : "";

            string why = null;
            if (lights != lightsWant) why = $"{lights} lights on, want {lightsWant}";
            else if (flags != 0f) why = $"preview block still set ({flags})";
            else if (atlasTex == null) why = "no _YAPS_Atlas bound";
            else if (!c.ExpectStraight && (!mp.Any || mp.D < MinDepth * L || !(mp.Emax <= MaxAxis)))
                why = $"the preview itself misses (D={mp.D * 100:0.0}cm Emax={mp.Emax * 100:0.0}cm)";

            // Through a portal the first copy stops a band past the entrance, so depth is not asked.
            bool pass = c.ExpectStraight ? bend < MinBend
                : c.Portal ? ma.Any && ma.Emax <= MaxAxis && bend > MinBend && exitPx >= MinExit && Mathf.Abs(exitOff) <= MaxAxis
                : ma.Any && ma.D >= MinDepth * L && ma.Emax <= MaxAxis && tipDelta <= MaxTipDelta && bend > MinBend;
            string verdict = why != null ? "INVALID" : pass ? "PASS" : "FAIL";

            Log($"{verdict} {c.Name}: expect {(c.ExpectStraight ? "straight" : "enters")}; atlas D={ma.D * 100:0.0}cm ({ma.D / L:0.00}L) " +
                $"Emax={ma.Emax * 100:0.0}cm e0={ma.E0 * 100:0.0}cm tip(s,u,a)=({Local(ma.Tip, E, s, u, a)}) tipDelta={tipDelta * 100:0.0}cm " +
                $"towardHip={towardHip * 100:+0.0;-0.0}cm bend={bend}px{toB}{(c.Portal ? $" exit={exitPx}px off C's axis {exitOff * 100:0.0}cm" : "")} | preview D={mp.D * 100:0.0}cm Emax={mp.Emax * 100:0.0}cm " +
                $"tip(s,u,a)=({Local(mp.Tip, E, s, u, a)}) | {string.Join(" ", dbg)} | selfTag={Read(plugR, "_YAPS_SelfTag")} " +
                $"useAtlas={Read(plugR, "_YAPS_UseAtlas")} owner={Read(plugR, "_YAPS_Owner")}{extra ?? ""}{(why != null ? " | INVALID: " + why : "")}");
            return verdict;
        }

        // Plug pixels in front of hole C's mouth, seen from its side, and their mean distance off
        // its axis in that view.
        static int ExitPixels(Case c, out float off)
        {
            var C = holeC.transform;
            camC.transform.SetPositionAndRotation(C.position + C.forward * 0.1f + C.right * 2f, Quaternion.LookRotation(-C.right, C.forward));
            var px = Frame(camC, c, true);
            int n = 0;
            float sum = 0;
            for (int y = 0; y < W; y++)
                for (int x = 0; x < W; x++)
                {
                    if (!Hit(px[y * W + x])) continue;
                    var d = camC.ScreenToWorldPoint(new Vector3(x + 0.5f, y + 0.5f, 2f)) - C.position;
                    if (Vector3.Dot(d, C.forward) <= 0.005f) continue;
                    n++;
                    sum += Vector3.Dot(d, C.up);
                }
            off = n > 0 ? sum / n : float.NaN;
            return n;
        }

        static string DebugName(int mode) =>
            mode == 1 ? "tier(.25none/.5preview/.75light/1atlas)" : mode == 2 ? "gapL" : mode == 3 ? "engaged" : mode == 5 ? "taps(.1nocell/.33notag/.66rejected/1hit)" : mode == 6 ? "target(.1small/.4other/.7nocell/1live)" : "debug" + mode;

        static string Local(Vector3 p, Vector3 E, Vector3 s, Vector3 u, Vector3 a) =>
            $"{Vector3.Dot(p - E, s) * 100:0.0},{Vector3.Dot(p - E, u) * 100:0.0},{Vector3.Dot(p - E, a) * 100:0.0}cm";

        static string Read(Renderer r, string name)
        {
            r.GetPropertyBlock(block);
            float b = block.GetFloat(name);
            float m = r.sharedMaterial.HasProperty(name) ? r.sharedMaterial.GetFloat(name) : float.NaN;
            return b != 0f && b != m ? $"{m}(block {b})" : m.ToString("0.###");
        }

        static void Override(Renderer r, string name, float value)
        {
            r.GetPropertyBlock(block);
            block.SetFloat(name, value);
            r.SetPropertyBlock(block);
        }

        // --- measuring -----------------------------------------------------------

        struct Shot { public Color32[] a, b; }
        struct M { public bool Any; public float D, Emax, E0; public Vector3 Tip; }

        static bool Hit(Color32 c) => Math.Abs(c.r - Back.r) > 6 || Math.Abs(c.g - Back.g) > 6 || Math.Abs(c.b - Back.b) > 6;
        static int Count(Color32[] px) => px.Count(Hit);

        static Shot Snap(Case c, bool atlasState) => new Shot { a = Frame(camA, c, atlasState), b = Frame(camB, c, atlasState) };

        // Three renders: the grab is the frame's own, the readers read the last one's.
        static Color32[] Frame(Camera cam, Case c, bool atlasState = false)
        {
            bool hook = c != null && atlasState && c.Hook;
            var hide = hook ? body.GetComponentsInChildren<Renderer>(true)
                .Where(r => r.shadowCastingMode == ShadowCastingMode.Off && !r.name.Contains("[FPR]")).ToList() : null;
            for (int i = 0; i < 3; i++)
            {
                Hips(c != null && c.Hips);
                YapsOwnerStandIn.Apply();
                if (c != null && c.Kind == "own" && own.GetComponentInParent<CVRAvatar>() == null) Override(ownR, "_YAPS_Owner", 0f);
                if (atlasState && c?.Before != null) c.Before.Render();
                if (hook) foreach (var r in hide) r.forceRenderingOff = true;
                cam.Render();
                if (hook) foreach (var r in hide) r.forceRenderingOff = false;
            }
            RenderTexture.active = cam.targetTexture;
            read.ReadPixels(new Rect(0, 0, W, W), 0, 0);
            RenderTexture.active = null;
            return read.GetPixels32();
        }

        // Row y is one depth a along the hole; column x one lateral offset, s in view A, u in view B.
        static float[] rowA, colA, colB;

        static void Aim(Vector3 centre, Vector3 a, Vector3 u, Vector3 s)
        {
            camA.transform.SetPositionAndRotation(centre + u * 2f, Quaternion.LookRotation(-u, a));
            camB.transform.SetPositionAndRotation(centre + s * 2f, Quaternion.LookRotation(-s, a));
            mirror.transform.SetPositionAndRotation(centre + u * 2f, Quaternion.LookRotation(-u, a));
            mirror768.transform.SetPositionAndRotation(centre + u * 2f, Quaternion.LookRotation(-u, a));
            var E = holeA.transform.position;
            rowA = new float[W]; colA = new float[W]; colB = new float[W];
            for (int i = 0; i < W; i++)
            {
                rowA[i] = Vector3.Dot(camA.ScreenToWorldPoint(new Vector3(W / 2f, i + 0.5f, 1f)) - E, a);
                colA[i] = Vector3.Dot(camA.ScreenToWorldPoint(new Vector3(i + 0.5f, W / 2f, 1f)) - E, s);
                colB[i] = Vector3.Dot(camB.ScreenToWorldPoint(new Vector3(i + 0.5f, W / 2f, 1f)) - E, u);
            }
        }

        static M Metrics(Shot shot, Vector3 E, Vector3 a, Vector3 u, Vector3 s, float maxA = float.PositiveInfinity)
        {
            var m = new M { D = float.NaN, Emax = float.NaN, E0 = float.NaN };
            float[] cA = new float[W], cB = new float[W];
            bool[] inA = new bool[W], inB = new bool[W];
            for (int y = 0; y < W; y++)
            {
                float sa = 0, sb = 0; int na = 0, nb = 0;
                for (int x = 0; x < W; x++)
                {
                    if (Hit(shot.a[y * W + x])) { sa += colA[x]; na++; }
                    if (Hit(shot.b[y * W + x])) { sb += colB[x]; nb++; }
                }
                inA[y] = na > 0 && rowA[y] <= maxA; inB[y] = nb > 0 && rowA[y] <= maxA;
                if (na > 0) cA[y] = sa / na;
                if (nb > 0) cB[y] = sb / nb;
            }
            int tipRow = -1;
            for (int y = 0; y < W; y++) if (inA[y] && inB[y] && (tipRow < 0 || rowA[y] > rowA[tipRow])) tipRow = y;
            if (tipRow < 0) return m;
            m.Any = true;
            m.D = rowA[tipRow];
            m.Tip = E + a * m.D + s * cA[tipRow] + u * cB[tipRow];
            float emax = 0, e0 = 0; int n0 = 0;
            for (int y = 0; y < W; y++)
            {
                if (!(inA[y] && inB[y]) || rowA[y] < 0 || rowA[y] > m.D) continue;
                float e = Mathf.Sqrt(cA[y] * cA[y] + cB[y] * cB[y]);
                emax = Mathf.Max(emax, e);
                if (rowA[y] <= 0.01f) { e0 += e; n0++; }
            }
            m.Emax = m.D >= 0 ? emax : float.NaN;
            m.E0 = n0 > 0 ? e0 / n0 : float.NaN;
            return m;
        }

        // A debug view draws the plug straight, its length scaled by the value: the farthest
        // pixel along the plug's own axis, in view A's plane, over the length.
        static float Shown(Color32[] px, Vector3 R, Vector3 f, Vector3 a, Vector3 s, Vector3 E, float L)
        {
            var f2 = new Vector2(Vector3.Dot(f, s), Vector3.Dot(f, a));
            var r2 = new Vector2(Vector3.Dot(R - E, s), Vector3.Dot(R - E, a));
            float best = float.NaN;
            for (int y = 0; y < W; y++)
                for (int x = 0; x < W; x++)
                {
                    if (!Hit(px[y * W + x])) continue;
                    float t = Vector2.Dot(new Vector2(colA[x], rowA[y]) - r2, f2) / f2.sqrMagnitude;
                    if (float.IsNaN(best) || t > best) best = t;
                }
            return best / L;
        }

        static void Hips(bool on)
        {
            var buf = new Vector4[255];
            int n = 0;
            if (on)
            {
                buf[n++] = (Vector4) hips.position + new Vector4(0, 0, 0, 1);
                if (partner.activeInHierarchy) buf[n++] = (Vector4) partnerHips.position + new Vector4(0, 0, 0, 1);
            }
            Shader.SetGlobalVectorArray(HipsId, buf);
            Shader.SetGlobalVector(ParamsId, new Vector4(0, n, 0, 0));
        }

        // --- building --------------------------------------------------------------

        static void Build()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            if (!AssetDatabase.IsValidFolder(Dir)) AssetDatabase.CreateFolder("Assets", "__YapsAtlasMatrix");
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.6f, 0.6f, 0.6f);
            block = new MaterialPropertyBlock();

            body = Avatar("TipBody", out hips);
            var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cube.name = "Body";
            cube.transform.SetParent(hips, false);
            cube.transform.localScale = new Vector3(0.34f, 0.5f, 0.22f);
            Object.DestroyImmediate(cube.GetComponent<Collider>());

            holeA = Socket("YAPS Hole A", YapsSocket.SocketKind.Hole, false, hips, new Vector3(0, -0.06f, -0.13f));
            holeB = Socket("YAPS Hole B", YapsSocket.SocketKind.Hole, true, hips, new Vector3(0.08f, -0.06f, -0.13f));
            // The front of the body, facing out of it: a portal's far end.
            holeC = Socket("YAPS Hole C", YapsSocket.SocketKind.Hole, false, hips, new Vector3(0, 0.1f, 0.13f));
            holeC.transform.rotation = Quaternion.LookRotation(body.transform.forward, Vector3.up);
            ring = Socket("YAPS Hand Ring", YapsSocket.SocketKind.Ring, false, body.transform, new Vector3(0.3f, 0.9f, 0.3f));
            own = YapsNativeBuilder.BuildTestPlug(hips, false, 0.25f, Dir + "/own mesh.asset", "__YapsAtlasMatrix Own");
            own.transform.localPosition = new Vector3(0, 0, 0.3f);
            Report("TipBody", YapsNativeBuilder.BuildAvatar(body, out var head), head);

            partner = Avatar("TipPartner", out partnerHips);
            partner.transform.position = new Vector3(5, 0, 0);
            var pp = YapsNativeBuilder.BuildTestPlug(partnerHips, false, 0.25f, Dir + "/partner mesh.asset", "__YapsAtlasMatrix Partner");
            Report("TipPartner", YapsNativeBuilder.BuildAvatar(partner, out head), head);

            prop = YapsNativeBuilder.BuildTestPlug(null, false, 0.25f, Dir + "/prop mesh.asset", "__YapsAtlasMatrix Prop");
            var po = YapsPropBuilder.MakeProp(prop);
            Log($"prop: {(po.Ok ? "ok" : "FAILED")} {po.Message}");

            propR = prop.GetComponent<MeshRenderer>();
            partnerR = pp.GetComponent<MeshRenderer>();
            ownR = own.GetComponent<MeshRenderer>();

            Unlit();

            var plugs = new[] { propR, partnerR, ownR };
            foreach (var r in Object.FindObjectsOfType<Renderer>(true))
            {
                bool atlas = r.sharedMaterials.Any(YapsMarks.IsAtlasMaterial) || r.sharedMaterials.Any(YapsAtlas.IsRelay);
                if (plugs.Contains(r)) { r.enabled = false; continue; }
                if (!atlas) { r.enabled = false; hidden.Add(r); }
            }

            rt = new RenderTexture(W, W, 24, RenderTextureFormat.ARGB32);
            rtMirror = new RenderTexture(1024, 576, 24, RenderTextureFormat.ARGB32);
            rtMirror768 = new RenderTexture(W, W, 24, RenderTextureFormat.ARGB32);
            read = new Texture2D(W, W, TextureFormat.RGBA32, false);
            camA = Cam("__CamA", rt, true);
            camB = Cam("__CamB", rt, true);
            camC = Cam("__CamC", rt, true);
            mirror = Cam("__Mirror", rtMirror, false);
            mirror768 = Cam("__Mirror768", rtMirror768, false);

            foreach (var t in new[] { body.transform, hips, holeA.transform, holeB.transform, holeC.transform, ring.transform, partner.transform, prop.transform, own.transform })
                poses.Add((t, t.localPosition, t.localRotation, t.localScale));
            Log($"selfTag: prop {propR.sharedMaterial.GetFloat("_YAPS_SelfTag")}, partner {partnerR.sharedMaterial.GetFloat("_YAPS_SelfTag")}, " +
                $"own {ownR.sharedMaterial.GetFloat("_YAPS_SelfTag")} (selfSockets {ownR.sharedMaterial.GetFloat("_YAPS_SelfSockets")}); " +
                $"socket numbers {string.Join(", ", YapsOwner.NumberWriters(body, true).Select(kv => kv.Key.name + "=" + kv.Value))}");
        }

        // Atlas only: no marker light anywhere but the neighbour's, switched per case. Again
        // after a rebuild, which puts them back.
        static void Unlit()
        {
            var keep = holeB.transform.Find(YapsSocketBuilder.LightsName);
            foreach (var l in Object.FindObjectsOfType<Light>(true))
                if (keep == null || !l.transform.IsChildOf(keep)) Object.DestroyImmediate(l);
            foreach (var s in Object.FindObjectsOfType<YapsSocket>(true)) { s.preview = false; s.PreviewTick(); }
        }

        static GameObject Avatar(string name, out Transform hip)
        {
            var root = new GameObject(name);
            var controller = AnimatorController.CreateAnimatorControllerAtPath(Dir + "/" + name + ".controller");
            root.AddComponent<Animator>().runtimeAnimatorController = controller;
            var cvr = root.AddComponent<CVRAvatar>();
            cvr.avatarUsesAdvancedSettings = true;
            cvr.avatarSettings = new CVRAdvancedAvatarSettings { baseController = controller, settings = new List<CVRAdvancedSettingsEntry>(), initialized = true };
            var arm = new GameObject("Armature").transform;
            arm.SetParent(root.transform, false);
            hip = new GameObject("Hips").transform;
            hip.SetParent(arm, false);
            hip.localPosition = new Vector3(0, 0.9f, 0);
            return root;
        }

        static YapsSocket Socket(string name, YapsSocket.SocketKind kind, bool lights, Transform parent, Vector3 local)
        {
            var go = YapsSocketBuilder.BuildPreviewSocket(name, kind, lights);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = local;
            // Faces out behind the body.
            go.transform.rotation = Quaternion.LookRotation(-parent.root.forward, Vector3.up);
            return go.GetComponent<YapsSocket>();
        }

        static Camera Cam(string name, RenderTexture target, bool ortho)
        {
            var cam = new GameObject(name).AddComponent<Camera>();
            cam.enabled = false;
            cam.orthographic = ortho;
            cam.orthographicSize = 0.9f * 0.25f;
            cam.fieldOfView = 60f;
            cam.nearClipPlane = 0.01f;
            cam.farClipPlane = 5f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Back;
            cam.renderingPath = RenderingPath.Forward;
            cam.allowMSAA = false;
            cam.allowHDR = false;
            cam.targetTexture = target;
            return cam;
        }

        static void Report(string who, List<string> lines, string head)
        {
            Log($"{who} build: {head}");
            foreach (var l in lines) Log($"  {who}: {l}");
            if (lines.Any(l => l.StartsWith("✗"))) throw new Exception(who + " failed to build");
        }

        static void Reset(Case c)
        {
            foreach (var p in poses) { p.t.localPosition = p.p; p.t.localRotation = p.r; p.t.localScale = p.s; }
            holeA.gameObject.SetActive(true);
            holeB.gameObject.SetActive(false);
            holeC.gameObject.SetActive(c.Portal);
            ring.gameObject.SetActive(false);
            var lit = holeB.transform.Find(YapsSocketBuilder.LightsName);
            if (lit != null) lit.gameObject.SetActive(false);
            partner.SetActive(c.PartnerActive);
            foreach (var r in new[] { propR, partnerR, ownR })
            {
                r.enabled = false;
                r.GetPropertyBlock(block);
                block.SetFloat("_YAPS_Debug", 0f);
                block.SetFloat("_YAPS_UseAtlas", r.sharedMaterial.GetFloat("_YAPS_UseAtlas"));
                r.SetPropertyBlock(block);
            }
        }

        // The plug's base at R facing rot. A partner's plug moves with its whole body.
        static void Put(string kind, Vector3 R, Quaternion rot)
        {
            if (kind == "partner")
            {
                var root = partner.transform;
                var plug = partnerR.transform;
                var relRot = Quaternion.Inverse(root.rotation) * plug.rotation;
                var relPos = root.InverseTransformPoint(plug.position);
                root.rotation = rot * Quaternion.Inverse(relRot);
                root.position = R - root.rotation * relPos;
            }
            else (kind == "prop" ? prop.transform : own.transform).SetPositionAndRotation(R, rot);
        }

        // A second copy needs a skinned mesh: the partner's capsule moved onto one bone, the plug's
        // own root, and baked again with Two At Once.
        static YapsNativeBuilder.Outcome SkinPartner()
        {
            var root = partnerR.transform;
            var plug = root.GetComponent<YapsPlug>();
            var mesh = Object.Instantiate(root.GetComponent<MeshFilter>().sharedMesh);
            mesh.boneWeights = Enumerable.Repeat(new BoneWeight { boneIndex0 = 0, weight0 = 1f }, mesh.vertexCount).ToArray();
            mesh.bindposes = new[] { Matrix4x4.identity };
            AssetDatabase.CreateAsset(mesh, Dir + "/partner skinned.asset");
            var go = new GameObject("Skinned");
            go.transform.SetParent(root, false);
            var skin = go.AddComponent<SkinnedMeshRenderer>();
            skin.sharedMesh = mesh;
            skin.bones = new[] { root };
            skin.rootBone = root;
            skin.sharedMaterial = plug.bakedFrom != null ? plug.bakedFrom : new Material(Shader.Find(YapsNativeBuilder.SimpleLitName));
            partnerR.enabled = false;
            plug.renderer = skin;
            plug.rootBone = root;
            plug.materialSlot = -1;
            plug.twoAtOnce = true;
            partnerR = skin;
            return YapsNativeBuilder.Bake(plug);
        }

        // The own plug, taken off the avatar and made a prop, as a user drags it out.
        static string MadeProp()
        {
            // Off the bone at rest, or a scale a case left on it rides along.
            Reset(new Case());
            own.transform.SetParent(null, true);
            var o = YapsPropBuilder.MakeProp(own);
            // The stand-in wrote the avatar's owner into the block; a prop has none in game.
            Override(ownR, "_YAPS_Owner", 0f);
            var m = ownR.sharedMaterial;
            string s = $" | made-prop: {(o.Ok ? "ok" : "FAILED " + o.Message)}, material selfTag {m.GetFloat("_YAPS_SelfTag")}, useAtlas {m.GetFloat("_YAPS_UseAtlas")}, " +
                       $"plugIndex {m.GetFloat("_YAPS_PlugIndex")}, selfSockets {m.GetFloat("_YAPS_SelfSockets")}, relay child {own.GetComponentsInChildren<SkinnedMeshRenderer>(true).Any(r => YapsAtlas.IsRelay(r.sharedMaterial))}";
            Log("made a prop from the avatar's plug" + s);
            poses.RemoveAll(p => p.t == own.transform);
            return s;
        }

        // --- cleanup ---------------------------------------------------------------

        static Dictionary<string, DateTime> AssetFiles() =>
            Directory.GetFiles("Assets", "*", SearchOption.AllDirectories)
                .Where(p => !p.EndsWith(".meta"))
                .ToDictionary(p => p.Replace('\\', '/'), File.GetLastWriteTimeUtc);

        static void Cleanup(Dictionary<string, DateTime> before)
        {
            AssetDatabase.Refresh();
            var after = AssetFiles();
            var added = after.Keys.Where(p => !before.ContainsKey(p)).ToList();
            var changed = after.Where(kv => before.TryGetValue(kv.Key, out var t) && t != kv.Value).Select(kv => kv.Key).ToList();
            var failed = new List<string>();
            if (added.Count > 0) AssetDatabase.DeleteAssets(added.ToArray(), failed);
            // Folders the deleted files leave empty.
            foreach (var d in added.Select(p => Path.GetDirectoryName(p).Replace('\\', '/')).Distinct().OrderByDescending(d => d.Length))
                if (AssetDatabase.IsValidFolder(d) && !Directory.EnumerateFileSystemEntries(d).Any(e => !e.EndsWith(".meta")) && !before.Keys.Any(k => k.StartsWith(d + "/")))
                    AssetDatabase.DeleteAsset(d);
            var left = AssetFiles().Keys.Where(p => !before.ContainsKey(p)).ToList();
            Log($"cleanup: {added.Count} new files deleted{(added.Count > 0 ? " (" + string.Join(", ", added.Take(12)) + (added.Count > 12 ? ", ..." : "") + ")" : "")}; " +
                $"{left.Count} left{(left.Count > 0 ? ": " + string.Join(", ", left) : "")}; {failed.Count} failed; " +
                $"{changed.Count} existing files rewritten{(changed.Count > 0 ? ": " + string.Join(", ", changed) : "")}");
        }
    }
}
#endif
