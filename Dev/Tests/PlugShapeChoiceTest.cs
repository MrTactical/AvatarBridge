#if CVR_CCK_EXISTS && AVATARBRIDGE_YAPS
using System.Collections.Generic;
using System.Linq;
using ABI.CCK.Components;
using AvatarBridge.Yaps;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using UnityEngine.UIElements;

namespace AvatarBridge.Regression
{
    // Which shapes a plug's bake holds. Naming none, it holds the shapes an animation drives,
    // since nothing else can feed the material their weight; the rest that move it are named
    // in the notes. Its Shapes list overrides that, in its own order, minus a name that moves
    // none of the plug. A shape that changes slot takes its mirrored curve along, and a curve
    // somebody wrote on a slot by hand stays.
    //
    // Run: -executeMethod AvatarBridge.Regression.PlugShapeChoiceTest.Run
    public static class PlugShapeChoiceTest
    {
        static int failures;

        [MenuItem("Tools/Avatar Bridge/Dev/Tests/A plug bakes the shapes it can follow")]
        public static void Run()
        {
            failures = 0;
            var generated = GeneratedFiles.Snapshot();
            GameObject avatar = null;
            try
            {
                avatar = Avatar(out var plug, out var body);
                var clips = avatar.GetComponent<Animator>().runtimeAnimatorController.animationClips;
                var slider = clips.First(c => c.name == "Bulge slider");
                var own = clips.First(c => c.name == "Own weight");

                var o = YapsNativeBuilder.Bake(plug);
                Check(o.Ok, "the plug bakes: " + o.Message);
                var mat = body.sharedMaterials[1];
                Check(plug.bakedShapes.SequenceEqual(new[] { "Bulge" }),
                    $"naming none, it holds the animated shape alone ({string.Join(", ", plug.bakedShapes)})");
                Check(Mathf.RoundToInt(mat.GetFloat("_YAPS_ShapeCount")) == 1, "and the material reads one shape");
                string notes = string.Join(" | ", o.Notes);
                Check(notes.Contains("none of the avatar's own clips animates them") && notes.Contains("Grow") && notes.Contains("Held") && !notes.Contains("Elsewhere"),
                    "the notes name the shapes left out that move the plug, and not one that does not: " + notes);
                Check(Has(slider, "_YAPS_ShapeWeights.x"), "the slider's curve is mirrored onto slot 0");

                plug.followShapes = new List<string> { "Grow", "Elsewhere", "", "Bulge" };
                o = YapsNativeBuilder.Bake(plug);
                Check(o.Ok, "with a list it bakes again: " + o.Message);
                Check(plug.bakedShapes.SequenceEqual(new[] { "Grow", "Bulge" }),
                    $"the list's order, less the shape that moves none of the plug ({string.Join(", ", plug.bakedShapes)})");
                notes = string.Join(" | ", o.Notes);
                Check(notes.Contains("Elsewhere on the plug's Shapes list moves none of the plug"), "and the notes say so: " + notes);
                Check(Has(slider, "_YAPS_ShapeWeights.y") && !Has(slider, "_YAPS_ShapeWeights.x"),
                    "the slider's curve moved with its shape from slot 0 to slot 1");
                Check(Has(own, "_YAPS_ShapeWeights.z"), "the hand-written curve on a slot stays");

                // An extra mesh with a slider of its own keeps it: the list names the main mesh's shapes.
                var chain = new[] { plug.transform.parent, plug.transform, plug.transform.Find("Tip") };
                var sheath = Skin("Sheath", avatar.transform, Mesh(chain, "Sheath"), chain);
                slider.SetCurve("Sheath", typeof(SkinnedMeshRenderer), "blendShape.SheathGrow", AnimationCurve.Linear(0, 0, 1, 100));
                plug.extraRenderers = new List<SkinnedMeshRenderer> { sheath };
                plug.followShapes = new List<string> { "Grow" };
                o = YapsNativeBuilder.Bake(plug);
                Check(o.Ok && plug.bakedShapes.SequenceEqual(new[] { "Grow" }), "listing only an unanimated shape bakes it alone");
                var sheathMat = sheath.sharedMaterials.FirstOrDefault(m => m != null && m.HasProperty("_YAPS_Bake"));
                var sheathRecord = plug.extraShapes.FirstOrDefault(x => x.renderer == sheath);
                Check(sheathMat != null && Mathf.RoundToInt(sheathMat.GetFloat("_YAPS_ShapeCount")) == 1
                      && sheathRecord != null && sheathRecord.shapes.SequenceEqual(new[] { "SheathGrow" }),
                    $"the extra mesh keeps its own animated shape and records it ({(sheathRecord != null ? string.Join(", ", sheathRecord.shapes) : "no record")})");
                var loose = new GameObject("Marker");
                Check(YapsBaker.MovingShapes(body, loose.transform).Count == 0,
                    "a root no bone sits under, with nothing above, moves nothing");
                Object.DestroyImmediate(loose);
                var marker = new GameObject("Marker under the shaft").transform;
                marker.SetParent(plug.transform, false);
                Check(YapsBaker.MovingShapes(body, marker).Contains("Grow"),
                    "an empty under the shaft finds the plug's shapes by the bake's own climb");
                Check(!Has(slider, "_YAPS_ShapeWeights.y"), "and the slider's curve leaves the slot its shape left");
                Check(string.Join(" | ", o.Notes).Contains("Bulge") && string.Join(" | ", o.Notes).Contains("not on the plug's Shapes list"),
                    "the animated shape left off the list is named: " + string.Join(" | ", o.Notes));
            }
            catch (System.Exception e)
            {
                failures++;
                Debug.LogException(e);
            }
            finally
            {
                if (avatar != null) Object.DestroyImmediate(avatar);
                GeneratedFiles.DeleteNew(generated);
            }
            Debug.Log(failures == 0 ? "[PlugShapeChoiceTest] PASS" : $"[PlugShapeChoiceTest] FAIL: {failures}");
            if (Application.isBatchMode) EditorApplication.Exit(failures == 0 ? 0 : 1);
        }

        // The plug inspector's Shapes card, pressed: what the empty list follows, its add
        // button adds a row and the inspector settles, and each row says what its shape can do.
        //
        // Run: -executeMethod AvatarBridge.Regression.PlugShapeChoiceTest.RunUi
        [MenuItem("Tools/Avatar Bridge/Dev/Tests/Shapes card in the plug inspector")]
        public static void RunUi()
        {
            failures = 0;
            GameObject avatar = null;
            UiOffscreenProbe.Mounted mounted = null;
            try
            {
                avatar = Avatar(out var plug, out var body);
                UiOffscreenProbe.Inspector.Target = plug;
                mounted = UiOffscreenProbe.Mount(typeof(UiOffscreenProbe.Inspector), 520, 2600, false);
                mounted.Pump(6);
                Check(Labels(mounted).Contains("Shapes"), "the Mesh card has a Shapes section");
                Check(Labels(mounted).Any(t => t.StartsWith("Follows every shape an animation drives that moves the plug: Bulge")),
                    "the empty list says it follows the animated shape");
                var add = mounted.Content.Query<Button>().ToList().FirstOrDefault(b => b.text == "+ Follow a shape");
                Check(add != null, "with a button to follow a shape");
                if (add != null)
                {
                    var clicked = typeof(Clickable).GetField("clicked", UiOffscreenProbe.Any)?.GetValue(add.clickable) as System.Action;
                    clicked?.Invoke();
                    mounted.Pump(6);
                    Check(plug.followShapes.Count == 1, $"pressing it adds a row (has {plug.followShapes.Count})");
                    mounted.Pump(20);
                    Check(mounted.Content.Query<PopupField<string>>().ToList().Any(p => p.label == "Shape 1"), "the inspector settles with the row");
                }

                plug.followShapes = new List<string> { "Grow", "Bulge", "Elsewhere", "Missing" };
                var cvr = avatar.GetComponent<CVRAvatar>();
                cvr.bodyMesh = body;
                cvr.useVisemeLipsync = true;
                cvr.visemeBlendshapes = new string[15];
                cvr.visemeBlendshapes[1] = "Grow";
                mounted.Dispose();
                mounted = UiOffscreenProbe.Mount(typeof(UiOffscreenProbe.Inspector), 520, 2600, false);
                mounted.Pump(6);
                var labels = Labels(mounted);
                Check(labels.Any(t => t.StartsWith("The game moves it itself (lip sync)")), "a viseme shape says the game moves it");
                Check(labels.Contains("An animation drives it, so the bend follows it."), "the animated one says it is followed");
                Check(labels.Contains("Moves none of the plug, so the bake leaves it out."), "the one off the plug says so");
                Check(labels.Any(t => t.Contains("\"Missing\" is not on this mesh")), "a name not on the mesh is flagged");
                Check(labels.Any(t => t.StartsWith("4 of 16 shapes")), "the count shows");
                Check(mounted.Content.Query<Toggle>().ToList().Count(t => t.label == "Follow lip sync" || t.label == "Follow Lip Sync") == 1,
                    "Follow lip sync shows once, on the mesh that carries the visemes");
                UiOffscreenProbe.ShotIfAsked(mounted, 520, 2600, "plug-shapes");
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
            Debug.Log(failures == 0 ? "[PlugShapeChoiceTest] PASS" : $"[PlugShapeChoiceTest] FAIL: {failures}");
            if (Application.isBatchMode) EditorApplication.Exit(failures == 0 ? 0 : 1);
        }

        // Lip sync onto a plug: a viseme shape that moves it joins the bake once the plug asks,
        // and a layer in the avatar's controller turns ChilloutVR's loudest viseme into its
        // weight. A parameter of the wrong type stops it with a note; Remove takes it out.
        //
        // Run: -executeMethod AvatarBridge.Regression.PlugShapeChoiceTest.RunLipSync
        [MenuItem("Tools/Avatar Bridge/Dev/Tests/Lip sync moves a plug's viseme shapes")]
        public static void RunLipSync()
        {
            failures = 0;
            var generated = GeneratedFiles.Snapshot();
            GameObject avatar = null;
            try
            {
                avatar = Avatar(out var plug, out var body);
                var cvr = avatar.GetComponent<CVRAvatar>();
                cvr.bodyMesh = body;
                cvr.useVisemeLipsync = true;
                cvr.visemeBlendshapes = new string[15];
                cvr.visemeBlendshapes[11] = "Grow";
                var controller = (AnimatorController) avatar.GetComponent<Animator>().runtimeAnimatorController;
                string layer = YapsLipSync.LayerOf(cvr, plug);

                var o = YapsNativeBuilder.Bake(plug);
                YapsNativeChannel.Build(cvr);
                Check(o.Ok && !plug.bakedShapes.Contains("Grow") && controller.layers.All(l => l.name != layer),
                    $"off by default: the viseme shape stays out and no layer is added ({string.Join(", ", plug.bakedShapes)})");

                plug.followLipSync = true;
                o = YapsNativeBuilder.Bake(plug);
                var lines = YapsNativeChannel.Build(cvr);
                Check(o.Ok && plug.bakedShapes.SequenceEqual(new[] { "Grow", "Bulge" }),
                    $"asked, the viseme shape joins the bake beside the animated one ({string.Join(", ", plug.bakedShapes)})");
                var found = controller.layers.FirstOrDefault(l => l.name == layer);
                Check(found != null, "a lip sync layer is added: " + string.Join(" | ", lines));
                Check(controller.parameters.Any(p => p.name == "VisemeIdx" && p.type == AnimatorControllerParameterType.Int)
                      && controller.parameters.Any(p => p.name == "VisemeLoudness" && p.type == AnimatorControllerParameterType.Float),
                    "with ChilloutVR's viseme parameters, typed as the client writes them");
                if (found != null)
                {
                    var states = found.stateMachine.states.Select(c => c.state).ToList();
                    var quiet = states.FirstOrDefault(st => st.name == "Quiet");
                    var viseme = states.FirstOrDefault(st => st.name == "Viseme 11");
                    Check(states.Count == 2 && quiet != null && viseme != null && found.stateMachine.defaultState == quiet,
                        $"a quiet state and one for the viseme ({string.Join(", ", states.Select(st => st.name))})");
                    var tree = viseme?.motion as BlendTree;
                    var loud = tree != null && tree.children.Length == 2 ? tree.children[1].motion as AnimationClip : null;
                    // Grow sits first in the bake, so slot 0 on a lone plug.
                    float Value(AnimationClip c, string property) =>
                        AnimationUtility.GetEditorCurve(c, EditorCurveBinding.FloatCurve("Body", typeof(SkinnedMeshRenderer), property))?.Evaluate(0f) ?? -1f;
                    Check(tree != null && tree.blendParameter == "VisemeLoudness" && loud != null
                          && Value(loud, "material._YAPS_ShapeWeights.x") == 1f && Value((AnimationClip) quiet.motion, "material._YAPS_ShapeWeights.x") == 0f,
                        "loudness blends the shape's slot from 0 to 1");
                    Check(Value((AnimationClip) quiet.motion, "material._YAPS_ShapeWeights.y") < 0f,
                        "and leaves the animated shape's slot to its own curve");
                    var any = found.stateMachine.anyStateTransitions.FirstOrDefault(t => t.destinationState == viseme);
                    Check(any != null && any.conditions.Any(c => c.parameter == "VisemeIdx" && c.mode == AnimatorConditionMode.Equals && c.threshold == 11),
                        "entered when the loudest viseme is that one");
                }

                YapsNativeChannel.Build(cvr);
                Check(controller.layers.Count(l => l.name == layer) == 1, "building again keeps one layer");

                controller.RemoveParameter(controller.parameters.First(p => p.name == "VisemeIdx"));
                controller.AddParameter("VisemeIdx", AnimatorControllerParameterType.Float);
                lines = YapsNativeChannel.Build(cvr);
                Check(controller.layers.All(l => l.name != layer) && lines.Any(l => l.Contains("lip sync not wired")),
                    "a VisemeIdx of the wrong type stops it, with a note: " + string.Join(" | ", lines));
                controller.RemoveParameter(controller.parameters.First(p => p.name == "VisemeIdx"));
                YapsNativeChannel.Build(cvr);

                YapsRemover.RemovePlug(plug);
                Check(controller.layers.All(l => l.name != layer), "Remove takes the layer out");
            }
            catch (System.Exception e)
            {
                failures++;
                Debug.LogException(e);
            }
            finally
            {
                if (avatar != null) Object.DestroyImmediate(avatar);
                GeneratedFiles.DeleteNew(generated);
            }
            Debug.Log(failures == 0 ? "[PlugShapeChoiceTest] PASS" : $"[PlugShapeChoiceTest] FAIL: {failures}");
            if (Application.isBatchMode) EditorApplication.Exit(failures == 0 ? 0 : 1);
        }

        static List<string> Labels(UiOffscreenProbe.Mounted mounted) =>
            mounted.Content.Query<Label>().ToList().Select(l => l.text).ToList();

        static bool Has(AnimationClip clip, string property) =>
            AnimationUtility.GetCurveBindings(clip).Any(b => b.path == "Body" && YapsToggles.Bare(b.propertyName) == "material." + property);

        // A plug on a two-slot body, with a slider animating one shape and a clip of somebody's
        // own writing straight onto a weight slot.
        static GameObject Avatar(out YapsPlug plug, out SkinnedMeshRenderer body)
        {
            var avatar = new GameObject("Shape Choice Avatar");
            avatar.AddComponent<CVRAvatar>();
            var hips = Bone("Hips", avatar.transform, Vector3.zero);
            var shaft = Bone("Shaft", hips, new Vector3(0, 0, 0.05f));
            var tip = Bone("Tip", shaft, new Vector3(0, 0, 0.15f));
            var bones = new[] { hips, shaft, tip };
            body = Skin("Body", avatar.transform, Mesh(bones), bones);
            body.SetBlendShapeWeight(body.sharedMesh.GetBlendShapeIndex("Held"), 50f);

            var slider = new AnimationClip { name = "Bulge slider" };
            slider.SetCurve("Body", typeof(SkinnedMeshRenderer), "blendShape.Bulge", AnimationCurve.Linear(0, 0, 1, 100));
            var own = new AnimationClip { name = "Own weight" };
            own.SetCurve("Body", typeof(SkinnedMeshRenderer), "material._YAPS_ShapeWeights.z", AnimationCurve.Constant(0, 1, 0.3f));
            var controller = new AnimatorController { name = "Shape Choice" };
            controller.AddLayer("Base");
            var sm = controller.layers[0].stateMachine;
            sm.AddState("Slider").motion = slider;
            sm.AddState("Own").motion = own;
            avatar.AddComponent<Animator>().runtimeAnimatorController = controller;

            plug = shaft.gameObject.AddComponent<YapsPlug>();
            plug.renderer = body; plug.rootBone = shaft; plug.materialSlot = 1;
            return avatar;
        }

        static Transform Bone(string name, Transform parent, Vector3 at)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            t.localPosition = at;
            return t;
        }

        static SkinnedMeshRenderer Skin(string name, Transform parent, Mesh mesh, Transform[] bones)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var smr = go.AddComponent<SkinnedMeshRenderer>();
            mesh.bindposes = bones.Select(b => b.worldToLocalMatrix).ToArray();
            smr.sharedMesh = mesh;
            smr.bones = bones;
            smr.rootBone = bones[0];
            smr.sharedMaterials = Enumerable.Range(0, 2)
                .Select(_ => new Material(Shader.Find(YapsNativeBuilder.SimpleLitName))).ToArray();
            return smr;
        }

        // A quad on the hips in slot 0, a strip along the shaft in slot 1. Grow, Bulge and Held
        // move the strip; Elsewhere moves only the quad. A sheath's mesh has SheathGrow instead.
        static Mesh Mesh(Transform[] bones, string sheath = null)
        {
            var v = new List<Vector3>();
            var w = new List<BoneWeight>();
            foreach (var p in new[] { new Vector3(-0.1f, -0.1f, 0), new Vector3(0.1f, -0.1f, 0), new Vector3(0.1f, 0.1f, 0), new Vector3(-0.1f, 0.1f, 0) })
            { v.Add(p); w.Add(new BoneWeight { boneIndex0 = 0, weight0 = 1f }); }
            var origin = bones[1].position - bones[0].position;
            for (int i = 0; i < 6; i++)
            {
                float t = i / 5f;
                v.Add(origin + new Vector3(-0.02f, 0, t * 0.15f));
                v.Add(origin + new Vector3(0.02f, 0, t * 0.15f));
                var bw = new BoneWeight { boneIndex0 = 1, weight0 = 1f - t, boneIndex1 = 2, weight1 = t };
                w.Add(bw); w.Add(bw);
            }
            var mesh = new Mesh { name = "Shape Choice Body" };
            mesh.SetVertices(v);
            mesh.boneWeights = w.ToArray();
            mesh.subMeshCount = 2;
            mesh.SetTriangles(new[] { 0, 1, 2, 0, 2, 3 }, 0);
            var tris = new List<int>();
            for (int i = 0; i < 5; i++) { int a = 4 + i * 2; tris.AddRange(new[] { a, a + 2, a + 1, a + 1, a + 2, a + 3 }); }
            mesh.SetTriangles(tris, 1);
            mesh.SetUVs(0, v.Select(p => new Vector2(p.x, p.z + p.y)).ToList());
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            void Shape(string name, System.Func<int, Vector3> delta)
            {
                var d = new Vector3[v.Count];
                for (int i = 0; i < v.Count; i++) d[i] = delta(i);
                mesh.AddBlendShapeFrame(name, 100f, d, null, null);
            }
            if (sheath != null)
            {
                Shape("SheathGrow", i => i >= 4 ? new Vector3(0, 0, 0.01f) : Vector3.zero);
                return mesh;
            }
            Shape("Grow", i => i >= 4 ? new Vector3(0, 0, 0.01f) : Vector3.zero);
            Shape("Bulge", i => i >= 4 ? new Vector3(i % 2 == 0 ? -0.005f : 0.005f, 0, 0) : Vector3.zero);
            Shape("Held", i => i >= 4 ? new Vector3(0, 0.003f, 0) : Vector3.zero);
            Shape("Elsewhere", i => i < 4 ? new Vector3(0, 0, 0.02f) : Vector3.zero);
            return mesh;
        }

        static void Check(bool ok, string what)
        {
            if (!ok) failures++;
            Debug.Log($"[PlugShapeChoiceTest] {(ok ? "ok   " : "WRONG")} {what}");
        }
    }
}
#endif
