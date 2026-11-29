#if CVR_CCK_EXISTS && AVATARBRIDGE_YAPS
using System;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace AvatarBridge.Regression
{
    // A mesh weighting a bone past its renderer's list (Unity draws it without that bone) once
    // threw out of the squash's skinning, so the build failed on the whole avatar.
    //   -executeMethod AvatarBridge.Regression.SquashBadWeightsTest.Run
    public static class SquashBadWeightsTest
    {
        [MenuItem("Tools/Avatar Bridge/Dev/Tests/Squash reads a mesh weighting missing bones")]
        public static void Run()
        {
            var root = new GameObject("SquashBadWeightsTest");
            var mesh = new Mesh { vertices = new[] { Vector3.zero, Vector3.right, Vector3.up }, triangles = new[] { 0, 1, 2 } };
            bool ok = false;
            try
            {
                var bone = new GameObject("Bone").transform;
                bone.SetParent(root.transform);
                mesh.boneWeights = new[]
                {
                    new BoneWeight { boneIndex0 = 0, weight0 = 1f },
                    new BoneWeight { boneIndex0 = 0, weight0 = 0.5f, boneIndex1 = 5, weight1 = 0.5f },
                    new BoneWeight { boneIndex0 = 0, weight0 = 1f },
                };
                mesh.bindposes = new[] { Matrix4x4.identity };
                var smr = new GameObject("Body").AddComponent<SkinnedMeshRenderer>();
                smr.transform.SetParent(root.transform);
                smr.sharedMesh = mesh;
                smr.bones = new[] { bone };
                var skins = typeof(YapsSquash).GetMethod("Skins", BindingFlags.NonPublic | BindingFlags.Static);
                var list = (System.Collections.IList) skins.Invoke(null, new object[] { root.transform });
                ok = list.Count == 1;
                Debug.Log($"[SquashBadWeightsTest] {(ok ? "ok  " : "WRONG")} read the mesh ({list.Count} skin)");
            }
            catch (Exception e)
            {
                Debug.Log($"[SquashBadWeightsTest] WRONG threw {(e.InnerException ?? e).GetType().Name}");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
                UnityEngine.Object.DestroyImmediate(mesh);
                Debug.Log(ok ? "[SquashBadWeightsTest] PASS" : "[SquashBadWeightsTest] FAIL");
            }
        }
    }
}
#endif
