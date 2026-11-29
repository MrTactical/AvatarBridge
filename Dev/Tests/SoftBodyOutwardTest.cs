#if CVR_CCK_EXISTS && AVATARBRIDGE_YAPS
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace AvatarBridge.Regression
{
    // The soft bake counts only the skin's outward pieces as skin. Unity's own sphere faces out,
    // so every face of it must be kept, and every face of it turned inside out dropped.
    //   -executeMethod AvatarBridge.Regression.SoftBodyOutwardTest.Run
    public static class SoftBodyOutwardTest
    {
        [MenuItem("Tools/Avatar Bridge/Dev/Tests/Soft bake keeps a skin that faces out")]
        public static void Run()
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            var mesh = go.GetComponent<MeshFilter>().sharedMesh;
            var at = mesh.vertices.Select(v => v + new Vector3(0.3f, 1.2f, 0.1f)).ToArray();
            var tris = mesh.triangles;
            var flipped = tris.Select((v, i) => i % 3 == 1 ? tris[i + 1] : i % 3 == 2 ? tris[i - 1] : v).ToArray();
            var outward = typeof(YapsSquash).Assembly.GetType("AvatarBridge.YapsSoftBody")
                .GetMethod("Outward", BindingFlags.NonPublic | BindingFlags.Static);
            int kept = ((int[]) outward.Invoke(null, new object[] { at, tris, new Vector3(0.3f, 1.2f, 0.1f) })).Length / 3;
            int keptFlipped = ((int[]) outward.Invoke(null, new object[] { at, flipped, new Vector3(0.3f, 1.2f, 0.1f) })).Length / 3;
            Object.DestroyImmediate(go);
            int faces = tris.Length / 3;
            bool ok = kept == faces && keptFlipped == 0;
            Debug.Log($"[SoftBodyOutwardTest] {(ok ? "ok  " : "WRONG")} sphere kept {kept} of {faces}, inside out kept {keptFlipped}");
            Debug.Log(ok ? "[SoftBodyOutwardTest] PASS" : "[SoftBodyOutwardTest] FAIL");
        }
    }
}
#endif
