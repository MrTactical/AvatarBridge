#if CVR_CCK_EXISTS && AVATARBRIDGE_YAPS
using System.Collections.Generic;
using System.Linq;
using ABI.CCK.Components;
using AvatarBridge.Yaps;
using UnityEditor;
using UnityEngine;

namespace AvatarBridge.Regression
{
    // A re-bake keeps a plug's material copy, so a map its original gained after the first
    // bake never reached it. Now it does, into a slot the copy left empty; a map set on the
    // copy by hand stays, and one taken off the copy stays off.
    //
    // Run: -executeMethod AvatarBridge.Regression.RebakeCarriesMapsTest.Run
    public static class RebakeCarriesMapsTest
    {
        static int failures;
        const string Folder = "Assets/__RebakeCarriesMapsTest";

        [MenuItem("Tools/Avatar Bridge/Dev/Tests/A re-bake carries maps the original gained")]
        public static void Run()
        {
            failures = 0;
            var generated = GeneratedFiles.Snapshot();
            GameObject avatar = null;
            try
            {
                avatar = new GameObject("Carry Maps Avatar");
                avatar.AddComponent<CVRAvatar>();
                var hips = Bone("Hips", avatar.transform, Vector3.zero);
                var shaft = Bone("Shaft", hips, new Vector3(0, 0, 0.05f));
                var tip = Bone("Tip", shaft, new Vector3(0, 0, 0.15f));
                var bones = new[] { hips, shaft, tip };
                var body = Skin("Body", avatar.transform, Strip(bones), bones);
                var original = body.sharedMaterials[0];
                var early = Texture("early");
                original.SetTexture("_EmissionMap", early);

                var plug = shaft.gameObject.AddComponent<YapsPlug>();
                plug.renderer = body; plug.rootBone = shaft;
                var o = YapsNativeBuilder.Bake(plug);
                Check(o.Ok, "the plug bakes: " + o.Message);
                var copy = body.sharedMaterials[0];
                Check(copy != original && copy.HasProperty("_YAPS_Bake"), $"its slot wears a copy (\"{copy.name}\")");
                Check(copy.GetTexture("_EmissionMap") == early, "which took the map the original had");

                // After the bake: the original gains a map, and the copy is edited by hand.
                var later = Texture("later");
                original.SetTexture("_MainTex", later);
                original.SetTextureScale("_MainTex", new Vector2(2, 3));
                var own = Texture("own");
                copy.SetTexture("_BumpMap", own);
                copy.SetTexture("_EmissionMap", null);

                o = YapsNativeBuilder.Bake(plug);
                Check(o.Ok, "it bakes again: " + o.Message);
                Check(body.sharedMaterials[0] == copy, "onto the same copy");
                Check(copy.GetTexture("_MainTex") == later && copy.GetTextureScale("_MainTex") == new Vector2(2, 3),
                    $"the map the original gained reached the copy, with its tiling ({copy.GetTexture("_MainTex")?.name})");
                Check(copy.GetTexture("_BumpMap") == own, "the map set on the copy by hand stays");
                Check(copy.GetTexture("_EmissionMap") == null, "the map taken off the copy stays off");
                Check(string.Join(" | ", o.Notes).Contains("now reach the baked copies"), "the notes say a map was carried: " + string.Join(" | ", o.Notes));

                o = YapsNativeBuilder.Bake(plug);
                Check(o.Ok && !string.Join(" | ", o.Notes).Contains("now reach the baked copies"), "a third bake has nothing new to carry");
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
                AssetDatabase.DeleteAsset(Folder);
            }
            Debug.Log(failures == 0 ? "[RebakeCarriesMapsTest] PASS" : $"[RebakeCarriesMapsTest] FAIL: {failures}");
            if (Application.isBatchMode) EditorApplication.Exit(failures == 0 ? 0 : 1);
        }

        // Saved, as a real map is: a material asset drops a reference to a texture that is not.
        static Texture2D Texture(string name)
        {
            var texture = new Texture2D(4, 4) { name = name };
            if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets", Folder.Substring("Assets/".Length));
            AssetDatabase.CreateAsset(texture, Folder + "/" + name + ".asset");
            return texture;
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
            // An asset, as a real original is, and outside the generated folder, which marks a copy.
            var material = new Material(Shader.Find(YapsNativeBuilder.SimpleLitName)) { name = "Carry Maps Original" };
            if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets", Folder.Substring("Assets/".Length));
            AssetDatabase.CreateAsset(material, Folder + "/Carry Maps Original.mat");
            smr.sharedMaterials = new[] { material };
            return smr;
        }

        // A strip along +Z over the shaft, all of it the plug.
        static Mesh Strip(Transform[] bones)
        {
            var v = new List<Vector3>();
            var w = new List<BoneWeight>();
            var origin = bones[1].position - bones[0].position;
            for (int i = 0; i < 6; i++)
            {
                float t = i / 5f;
                v.Add(origin + new Vector3(-0.02f, 0, t * 0.15f));
                v.Add(origin + new Vector3(0.02f, 0, t * 0.15f));
                var bw = new BoneWeight { boneIndex0 = 1, weight0 = 1f - t, boneIndex1 = 2, weight1 = t };
                w.Add(bw); w.Add(bw);
            }
            var mesh = new Mesh { name = "Carry Maps Strip" };
            mesh.SetVertices(v);
            mesh.boneWeights = w.ToArray();
            var tris = new List<int>();
            for (int i = 0; i < 5; i++) { int a = i * 2; tris.AddRange(new[] { a, a + 2, a + 1, a + 1, a + 2, a + 3 }); }
            mesh.SetTriangles(tris, 0);
            mesh.SetUVs(0, v.Select(p => new Vector2(p.x, p.z)).ToList());
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return mesh;
        }

        static void Check(bool ok, string what)
        {
            if (!ok) failures++;
            Debug.Log($"[RebakeCarriesMapsTest] {(ok ? "ok   " : "WRONG")} {what}");
        }
    }
}
#endif
