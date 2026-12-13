#if CVR_CCK_EXISTS && AVATARBRIDGE_YAPS
using System.Collections.Generic;
using System.Linq;
using ABI.CCK.Components;
using AvatarBridge.Yaps;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace AvatarBridge.Regression
{
    // A plug's Extra Renderers bake with it and share its frame and length. A mesh the
    // automatic sweep leaves out joins once listed; a listed mesh it cannot bake is named
    // in the bake's notes and left as it is.
    //
    // Run: -executeMethod AvatarBridge.Regression.PlugExtraRenderersTest.Run
    public static class PlugExtraRenderersTest
    {
        static int failures;

        [MenuItem("Tools/Avatar Bridge/Dev/Tests/Extra Renderers bake with their plug")]
        public static void Run()
        {
            failures = 0;
            var generated = GeneratedFiles.Snapshot();
            GameObject avatar = null, stranger = null;
            try
            {
                avatar = new GameObject("Extra Renderers Avatar");
                avatar.AddComponent<CVRAvatar>();
                var hips = Bone("Hips", avatar.transform, Vector3.zero);
                var shaft = Bone("Shaft", hips, new Vector3(0, 0, 0.05f));
                var tip = Bone("Tip", shaft, new Vector3(0, 0, 0.15f));
                var shaft2 = Bone("Shaft 2", hips, new Vector3(0.3f, 0, 0.05f));
                var tip2 = Bone("Tip 2", shaft2, new Vector3(0, 0, 0.15f));
                var bones = new[] { hips, shaft, tip };

                var body = Skin("Body", avatar.transform, Strip(bones, body: true, weights: Ramp), bones, 2);
                // Mostly on the hips and touching only the plug's root bone: the sweep takes it for the body.
                var sheath = Skin("Sheath", avatar.transform, Strip(bones, body: false, weights: t => (1, 1f, 2, 0f), hipsVertices: 20), bones, 1);
                var underwear = Skin("Underwear", avatar.transform, Strip(bones, body: false, weights: t => (0, 1f, 1, 0f)), bones, 1);
                var boneless = Skin("Boneless", avatar.transform, Strip(null, body: false, weights: null), new Transform[0], 1);
                stranger = new GameObject("Elsewhere");
                var outside = Skin("Outside", stranger.transform, Strip(bones, body: false, weights: Ramp), bones, 1);

                var plug = shaft.gameObject.AddComponent<YapsPlug>();
                plug.renderer = body; plug.rootBone = shaft;

                var o = YapsNativeBuilder.Bake(plug);
                Check(o.Ok, "the plug bakes: " + o.Message);
                Check(Baked(body, 1) && !Baked(body, 0), "the body's shaft slot bakes, its body slot does not");
                Check(!Baked(sheath, 0), "with an empty list the sheath stays out, as before");
                var along = Skin("Hairs", avatar.transform, Strip(bones, body: false, weights: Ramp), bones, 1);
                Check(YapsNativeBuilder.Bake(plug).Ok && Baked(along, 0), "a mesh along the shaft still joins by itself");
                Object.DestroyImmediate(along.gameObject);

                plug.extraRenderers = new List<SkinnedMeshRenderer> { sheath, sheath, body, null };
                o = YapsNativeBuilder.Bake(plug);
                Check(o.Ok, "it bakes again with the sheath listed: " + o.Message);
                Check(Baked(sheath, 0), "the listed sheath bakes");
                Check(Mathf.Approximately(Length(sheath, 0), Length(body, 1)),
                    $"and shares the plug's length ({Length(sheath, 0):0.####} against {Length(body, 1):0.####})");
                Check(plug.bakedSlots.Any(b => b != null && b.renderer == sheath), "the plug records it, for Remove and the toggle");
                Check(YapsNativeBuilder.OwnerPlugOf(avatar.transform, sheath) == plug, "the sheath counts as this plug's");
                Check(plug.Extras.Count() == 1, "the main mesh, the repeat and the gap are not extras");

                plug.materialSlot = 1;
                o = YapsNativeBuilder.Bake(plug);
                Check(o.Ok && Baked(sheath, 0), "with a slot named, the listed sheath still bakes");
                plug.materialSlot = -1;

                plug.extraRenderers.AddRange(new[] { underwear, boneless, outside });
                o = YapsNativeBuilder.Bake(plug);
                string notes = string.Join(" | ", o.Notes);
                Check(!Baked(underwear, 0) && notes.Contains("\"Underwear\" (Extra Renderers) has no weight on the plug's bones"),
                    "a listed mesh with no weight on the plug's bones is named and left out");
                Check(!Baked(boneless, 0) && notes.Contains("\"Boneless\" (Extra Renderers) has no weight"),
                    "a listed mesh with no bones is named and left out");
                Check(!Baked(outside, 0) && notes.Contains("\"Outside\" (Extra Renderers) is not on this avatar"),
                    "a listed mesh from outside the avatar is named and left out");
                Check(Baked(sheath, 0), "the sheath stays baked");

                // A second plug listing the same sheath must not bake over the first.
                var body2 = Skin("Body 2", avatar.transform, Strip(new[] { hips, shaft2, tip2 }, body: true, weights: Ramp), new[] { hips, shaft2, tip2 }, 2);
                var plug2 = shaft2.gameObject.AddComponent<YapsPlug>();
                plug2.renderer = body2; plug2.rootBone = shaft2;
                plug2.extraRenderers = new List<SkinnedMeshRenderer> { sheath };
                var before = sheath.sharedMaterials[0];
                float length = Length(sheath, 0);
                o = YapsNativeBuilder.Bake(plug2);
                Check(o.Ok, "the second plug bakes: " + o.Message);
                Check(string.Join(" | ", o.Notes).Contains("\"Sheath\" is in Extra Renderers but belongs to \"Shaft\""),
                    "and says the sheath belongs to the first");
                Check(sheath.sharedMaterials[0] == before && Mathf.Approximately(Length(sheath, 0), length),
                    "the sheath keeps the first plug's bake");
                Check(!plug2.bakedSlots.Any(b => b != null && b.renderer == sheath), "the second plug records nothing for it");

                YapsRemover.RemovePlug(plug);
                Check(!Baked(sheath, 0), "Remove takes the sheath's bake off too");
            }
            catch (System.Exception e)
            {
                failures++;
                Debug.LogException(e);
            }
            finally
            {
                if (avatar != null) Object.DestroyImmediate(avatar);
                if (stranger != null) Object.DestroyImmediate(stranger);
                GeneratedFiles.DeleteNew(generated);
            }
            Debug.Log(failures == 0 ? "[PlugExtraRenderersTest] PASS" : $"[PlugExtraRenderersTest] FAIL: {failures}");
            if (Application.isBatchMode) EditorApplication.Exit(failures == 0 ? 0 : 1);
        }

        // The plug inspector's list, pressed: it shows in the Mesh card, its add button adds a
        // row, and the inspector settles.
        //
        // Run: -executeMethod AvatarBridge.Regression.PlugExtraRenderersTest.RunUi
        [MenuItem("Tools/Avatar Bridge/Dev/Tests/Extra Renderers list in the plug inspector")]
        public static void RunUi()
        {
            failures = 0;
            GameObject avatar = null;
            UiOffscreenProbe.Mounted mounted = null;
            try
            {
                avatar = new GameObject("Extra Renderers UI Avatar");
                avatar.AddComponent<CVRAvatar>();
                var hips = Bone("Hips", avatar.transform, Vector3.zero);
                var shaft = Bone("Shaft", hips, new Vector3(0, 0, 0.05f));
                var tip = Bone("Tip", shaft, new Vector3(0, 0, 0.15f));
                var bones = new[] { hips, shaft, tip };
                var body = Skin("Body", avatar.transform, Strip(bones, body: true, weights: Ramp), bones, 2);
                var plug = shaft.gameObject.AddComponent<YapsPlug>();
                plug.renderer = body; plug.rootBone = shaft;

                UiOffscreenProbe.Inspector.Target = plug;
                mounted = UiOffscreenProbe.Mount(typeof(UiOffscreenProbe.Inspector), 420, 2600, false);
                mounted.Pump(6);
                var list = mounted.Content.Query<UnityEngine.UIElements.ListView>().ToList()
                    .FirstOrDefault(l => l.bindingPath == nameof(YapsPlug.extraRenderers));
                Check(list != null, "the Extra Renderers list shows");
                Check(mounted.Content.Query<UnityEngine.UIElements.Label>().ToList().Any(l => l.text == "Extra Renderers"),
                    "under the label \"Extra Renderers\"");
                var add = list?.Q<UnityEngine.UIElements.Button>("unity-list-view__add-button");
                Check(add != null, "with an add button");
                if (add != null)
                {
                    var clicked = typeof(UnityEngine.UIElements.Clickable).GetField("clicked", UiOffscreenProbe.Any)
                        ?.GetValue(add.clickable) as System.Action;
                    clicked?.Invoke();
                    mounted.Pump(6);
                    Check(plug.extraRenderers.Count == 1, $"pressing it adds a row (has {plug.extraRenderers.Count})");
                    mounted.Pump(20);
                    Check(list.panel != null, "the inspector settles after the press");
                    // A fresh inspector reads the list as saved, opened.
                    plug.extraRenderers[0] = body;
                    mounted.Dispose();
                    mounted = UiOffscreenProbe.Mount(typeof(UiOffscreenProbe.Inspector), 420, 2600, false);
                    mounted.Pump(6);
                    var reread = mounted.Content.Query<ListView>().ToList()
                        .FirstOrDefault(l => l.bindingPath == nameof(YapsPlug.extraRenderers));
                    var fold = reread?.Q<Foldout>();
                    if (fold != null) fold.value = true;
                    mounted.Pump(6);
                    Check(reread != null && reread.Query<UnityEditor.UIElements.ObjectField>().ToList().Any(o => o.value == body),
                        "a fresh inspector shows the row");
                    UiOffscreenProbe.ShotIfAsked(mounted, 420, 2600, "plug-extra-renderers");
                }
            }
            catch (System.Exception e)
            {
                failures++;
                Debug.LogException(e);
            }
            finally
            {
                mounted?.Dispose();
                if (avatar != null) Object.DestroyImmediate(avatar);
            }
            Debug.Log(failures == 0 ? "[PlugExtraRenderersTest] PASS" : $"[PlugExtraRenderersTest] FAIL: {failures}");
            if (Application.isBatchMode) EditorApplication.Exit(failures == 0 ? 0 : 1);
        }

        static (int, float, int, float) Ramp(float t) => (1, 1f - t, 2, t);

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
            if (bones.Length > 0) mesh.bindposes = bones.Select(b => b.worldToLocalMatrix).ToArray();
            smr.sharedMesh = mesh;
            smr.bones = bones;
            smr.rootBone = bones.Length > 0 ? bones[0] : null;
            smr.sharedMaterials = Enumerable.Range(0, slots)
                .Select(_ => new Material(Shader.Find(YapsNativeBuilder.SimpleLitName))).ToArray();
            return smr;
        }

        // A strip along +Z over the shaft, and with body a quad on the hips as slot 0 before it.
        static Mesh Strip(Transform[] bones, bool body, System.Func<float, (int, float, int, float)> weights, int hipsVertices = 0)
        {
            var mesh = new Mesh { name = "Extra Renderers Strip" };
            var v = new List<Vector3>(); var w = new List<BoneWeight>();
            if (body)
                foreach (var p in new[] { new Vector3(-0.1f, -0.1f, 0), new Vector3(0.1f, -0.1f, 0), new Vector3(0.1f, 0.1f, 0), new Vector3(-0.1f, 0.1f, 0) })
                { v.Add(p); w.Add(new BoneWeight { boneIndex0 = 0, weight0 = 1f }); }
            int start = v.Count;
            Vector3 origin = bones != null ? bones[1].position - bones[0].position : new Vector3(0, 0, 0.05f);
            for (int i = 0; i < 6; i++)
            {
                float t = i / 5f;
                v.Add(origin + new Vector3(-0.02f, 0, t * 0.15f)); v.Add(origin + new Vector3(0.02f, 0, t * 0.15f));
                if (weights != null)
                {
                    var (a, wa, b, wb) = weights(t);
                    var bw = new BoneWeight { boneIndex0 = a, weight0 = wa, boneIndex1 = b, weight1 = wb };
                    w.Add(bw); w.Add(bw);
                }
            }
            // Loose vertices on the hips, in no triangle: they only weigh the mesh toward the body.
            for (int i = 0; i < hipsVertices; i++)
            {
                v.Add(new Vector3(0.001f * i, -0.05f, 0));
                w.Add(new BoneWeight { boneIndex0 = 0, weight0 = 1f });
            }
            mesh.SetVertices(v);
            if (weights != null) mesh.boneWeights = w.ToArray();
            mesh.subMeshCount = body ? 2 : 1;
            if (body) mesh.SetTriangles(new[] { 0, 1, 2, 0, 2, 3 }, 0);
            var tris = new List<int>();
            for (int i = 0; i < 5; i++) { int a = start + i * 2; tris.AddRange(new[] { a, a + 2, a + 1, a + 1, a + 2, a + 3 }); }
            mesh.SetTriangles(tris, body ? 1 : 0);
            mesh.RecalculateNormals(); mesh.RecalculateTangents(); mesh.RecalculateBounds();
            return mesh;
        }

        static bool Baked(SkinnedMeshRenderer r, int slot)
        {
            var m = r.sharedMaterials[slot];
            return m != null && m.HasProperty("_YAPS_Bake") && m.GetTexture("_YAPS_Bake") != null;
        }

        static float Length(SkinnedMeshRenderer r, int slot) => r.sharedMaterials[slot].GetFloat("_YAPS_Length");

        static void Check(bool ok, string what)
        {
            if (!ok) failures++;
            Debug.Log($"[PlugExtraRenderersTest] {(ok ? "ok   " : "WRONG")} {what}");
        }
    }
}
#endif
