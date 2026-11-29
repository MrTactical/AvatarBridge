#if CVR_CCK_EXISTS && AVATARBRIDGE_YAPS
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace AvatarBridge.Regression
{
    // Stills of each squash pair at rest and squeezed, in edit mode, through the inspector
    // preview's hands. An avatar without a squash gets one built in memory with Live Tissue off:
    // Add only, so no animation clip is pointed at a copy. The scene is never saved; the files a
    // build writes are listed at the end for the caller to clear.
    //   -executeMethod AvatarBridge.Regression.SquashLookProbe.Run -slPrefab <Assets/...prefab> -slOut <dir>
    public static class SquashLookProbe
    {
        public static void Run()
        {
            int code = 1;
            try
            {
                string path = Arg("-slPrefab"), scene = Arg("-slScene"), outDir = Arg("-slOut");
                Directory.CreateDirectory(outDir);
                Transform root;
                if (scene != null)
                {
                    // A corpus scene: the first avatar in it whose bone names find a pair.
                    EditorSceneManager.OpenScene(scene, OpenSceneMode.Single);
                    root = UnityEngine.Object.FindObjectsOfType<Animator>().Select(x => x.transform)
                        .FirstOrDefault(t => t.parent == null && YapsSquash.NamedPairs(t, out _).Count > 0);
                    if (root == null) { Debug.Log("[SquashLook] no avatar with a pair by name in " + scene); return; }
                    if (PrefabUtility.IsPartOfPrefabInstance(root.gameObject))
                        PrefabUtility.UnpackPrefabInstance(root.gameObject, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                    foreach (var other in root.gameObject.scene.GetRootGameObjects())
                        if (other.transform != root && other.GetComponentInChildren<Renderer>(true) != null) other.SetActive(false);
                }
                else
                {
                    EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
                    var made = (GameObject) PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(path));
                    PrefabUtility.UnpackPrefabInstance(made, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                    root = made.transform;
                }
                root.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                foreach (var smr in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    var m = smr.sharedMesh;
                    if (m == null) continue;
                    var w = m.boneWeights;
                    int most = w.Length == 0 ? -1 : w.Max(x => Mathf.Max(Mathf.Max(x.boneIndex0, x.boneIndex1), Mathf.Max(x.boneIndex2, x.boneIndex3)));
                    Debug.Log($"[SquashLook] mesh {smr.name}: bones {smr.bones.Length}, bindposes {m.bindposes.Length}, highest index {most}, " +
                              $"verts {m.vertexCount}, shown {smr.enabled && smr.gameObject.activeInHierarchy}, bounds {smr.bounds.center} {smr.bounds.size}");
                }
                var s = YapsSquash.Ensure(root);
                // -slAlone a,b: the first pair the names find, and these bones each as a part alone.
                string alone = Arg("-slAlone");
                if (alone != null)
                {
                    s.partBones = YapsSquash.NamedPairs(root, out _).Take(1).SelectMany(x => x).ToList();
                    s.partAlone = alone.Split(',').Select(n => root.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == n)).ToList();
                    Debug.Log($"[SquashLook] picked {string.Join(", ", s.partBones.Concat(s.partAlone).Select(t => t != null ? t.name : "MISSING"))}");
                }
                if (!YapsSquash.Has(root))
                {
                    s.liveTissue = false;
                    YapsSquash.LiveForTest = false;
                    // -slBothSides: each side baked on its own instead of read mirrored from its twin.
                    YapsSquash.BakeBothSidesForTest = Environment.GetCommandLineArgs().Contains("-slBothSides");
                    string said = YapsSquash.Add(root, YapsNativeBuilder.OutputRoot + "/SquashLook", out bool built);
                    typeof(YapsSquash).GetMethod("BakeIfDented", BindingFlags.NonPublic | BindingFlags.Static)?.Invoke(null, new object[] { root });
                    Debug.Log($"[SquashLook] built {built}: {said}");
                    if (!built) return;
                }
                bool jellied = root.GetComponentsInChildren<Transform>(true).Any(t => t.name.StartsWith(YapsJelly.Worn + " "));
                Debug.Log($"[SquashLook] {root.name}: live tissue {(jellied ? "ON" : "off")}");
                var slots = YapsSquash.Slots(root);
                var animator = root.GetComponentInChildren<Animator>();
                var spine = animator != null && animator.isHuman ? animator.GetBoneTransform(HumanBodyBones.Spine) : null;

                var bounds = root.GetComponentsInChildren<Renderer>().Where(r => r.enabled && r.gameObject.activeInHierarchy)
                    .Select(r => r.bounds).Aggregate((x, y) => { x.Encapsulate(y); return x; });
                Debug.Log($"[SquashLook] root scale {root.lossyScale}, drawn bounds {bounds.center} size {bounds.size}, " +
                          $"spine {(spine != null ? spine.position.ToString() : "none")}, slots " +
                          string.Join(" ", (slots ?? new Transform[0]).Take(6).Select(t => t == null ? "-" : $"{t.name}@{t.position}")));
                // Only what the squash moves, so hair, a tail or a prop never blocks the view.
                var moved = new System.Collections.Generic.HashSet<Material>(YapsSquash.Materials(root));
                // The bare body: the largest skin it moves, so the shape is not hidden under cloth.
                var body = root.GetComponentsInChildren<SkinnedMeshRenderer>()
                    .Where(r => r.sharedMesh != null && r.sharedMaterials.Any(moved.Contains))
                    .OrderByDescending(r => r.sharedMesh.vertexCount).FirstOrDefault();
                foreach (var r in root.GetComponentsInChildren<Renderer>())
                    if (r != body) r.enabled = false;
                RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
                RenderSettings.ambientLight = new Color(0.45f, 0.45f, 0.45f);
                foreach (var l in UnityEngine.Object.FindObjectsOfType<Light>()) l.enabled = false;
                YapsSquashPreview.Start(s);
                var tick = typeof(YapsSquashPreview).GetMethod("Tick", BindingFlags.NonPublic | BindingFlags.Static);
                var cam = new GameObject("SquashLook camera").AddComponent<Camera>();
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = new Color(0.18f, 0.18f, 0.2f);
                cam.nearClipPlane = 0.01f;
                cam.fieldOfView = 30f;
                var rt = new RenderTexture(700, 700, 24);
                cam.targetTexture = rt;
                var lamp = cam.gameObject.AddComponent<Light>();
                lamp.type = LightType.Directional;
                lamp.intensity = 1.1f;

                for (int pair = 0; pair < 2; pair++)
                {
                    var a = slots != null && slots.Length > 2 * pair + 1 ? slots[2 * pair] : null;
                    var b = slots != null && slots.Length > 2 * pair + 1 ? slots[2 * pair + 1] : null;
                    if (a == null || b == null || a.lossyScale.sqrMagnitude <= 0f) continue;
                    // A part alone has an empty node, scaled to nothing, for a partner.
                    bool alone = b.lossyScale.sqrMagnitude <= 0f;
                    float reachA = YapsSquash.Materials(root)[0].GetVector("_YAPS_SquashReach")[2 * pair] * a.lossyScale.x;
                    var mid = alone ? a.position : (a.position + b.position) / 2f;
                    float gap = alone ? 2f * reachA : (a.position - b.position).magnitude;
                    // Out from the body: breasts from the front, a butt from behind.
                    var centre = spine != null ? spine.position : root.position + Vector3.up * mid.y;
                    var outward = Vector3.ProjectOnPlane(mid - centre, Vector3.up);
                    outward = outward.sqrMagnitude > 1e-6f ? outward.normalized : root.forward;
                    float dist = Mathf.Max(gap * 4.5f, bounds.size.y * 0.3f);
                    var side = Vector3.Cross(Vector3.up, outward);
                    var views = new[]
                    {
                        ("straight", mid + outward * dist),
                        ("three-quarter", mid + (outward * 0.6f + side * 0.6f + Vector3.up * 0.35f).normalized * dist),
                    };
                    void Shoot(string name, Vector3 at)
                    {
                        tick.Invoke(null, null);
                        cam.transform.position = at;
                        cam.transform.LookAt(mid);
                        cam.Render();
                        RenderTexture.active = rt;
                        var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
                        tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
                        RenderTexture.active = null;
                        File.WriteAllBytes(Path.Combine(outDir, name + ".jpg"), tex.EncodeToJPG(85));
                        UnityEngine.Object.DestroyImmediate(tex);
                    }
                    // One more player's open hand pressing the first part from outside the body: at
                    // its skin, half way and all the way to its middle.
                    YapsSquashPreview.Squeeze = 0f;
                    YapsSquashPreview.Hand = true;
                    foreach (float deep in new[] { 0f, 0.5f, 1f })
                    {
                        YapsSquashPreview.HandAt(a.position + outward * ((1f - deep) * reachA + 0.06f));
                        foreach (var (view, at) in views) Shoot($"pair{pair}_{view}_hand{deep:0.0}", at);
                    }
                    YapsSquashPreview.Hand = false;
                    if (alone)
                    {
                        Debug.Log($"[SquashLook] pair {pair} ({a.parent?.name}, alone): reach {100f * reachA:0.0} cm, shots from {dist:0.00} m");
                        continue;
                    }
                    // Other players' hands pressing from outside.
                    foreach (var (view, at) in views)
                        foreach (float squeeze in new[] { 0f, 0.5f, 1f })
                        {
                            YapsSquashPreview.Squeeze = squeeze;
                            Shoot($"pair{pair}_{view}_squeeze{squeeze:0.0}", at);
                        }
                    // The parts' own bones swung into each other, as cloth does in game: each part's
                    // chain root turned so its follow moves toward the partner by a share of the gap.
                    YapsSquashPreview.Squeeze = 0f;
                    var pivots = new[] { a.parent?.parent ?? a.parent, b.parent?.parent ?? b.parent };
                    var rest = pivots.Select(t => t.rotation).ToArray();
                    foreach (float into in new[] { 0f, 0.15f, 0.3f })
                    {
                        for (int k = 0; k < 2; k++)
                        {
                            var f = k == 0 ? a : b;
                            var partner = k == 0 ? b : a;
                            pivots[k].rotation = rest[k];
                            var arm = f.position - pivots[k].position;
                            var axis = Vector3.Cross(arm, partner.position - f.position);
                            if (axis.sqrMagnitude < 1e-12f || arm.magnitude < 1e-5f) continue;
                            // Unity turns left-handed: a positive angle about arm x toward moves the tip away.
                            pivots[k].Rotate(axis.normalized, -Mathf.Rad2Deg * into * gap / arm.magnitude, Space.World);
                        }
                        foreach (var (view, at) in views) Shoot($"pair{pair}_{view}_meet{into:0.00}", at);
                    }
                    for (int k = 0; k < 2; k++) pivots[k].rotation = rest[k];
                    Debug.Log($"[SquashLook] pair {pair} ({a.parent?.name}/{b.parent?.name}): gap {100f * gap:0.0} cm, shots from {dist:0.00} m");
                }
                YapsSquashPreview.Stop();
                code = 0;
            }
            catch (Exception e)
            {
                Debug.LogException(e);
            }
            finally
            {
                YapsSquash.LiveForTest = null;
                EditorApplication.Exit(code);
            }
        }

        static string Arg(string name)
        {
            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, name);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        }
    }
}
#endif
