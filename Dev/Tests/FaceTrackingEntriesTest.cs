#if CVR_CCK_EXISTS
using System.Collections;
using System.Linq;
using ABI.CCK.Components;
using UnityEditor;
using UnityEngine;

namespace AvatarBridge.Regression
{
    // From CCK 4.0.3 a new face tracking component keeps an expression list, which the game reads
    // and the CCK rewrites the slots from. Shapes the converter adds after the CCK's matcher (a
    // shape with no side filling both slots) must reach that list, or they are dropped. On an
    // older CCK there is no list and the test only checks the slots.
    //   -executeMethod AvatarBridge.Regression.FaceTrackingEntriesTest.Run
    public static class FaceTrackingEntriesTest
    {
        [MenuItem("Tools/Avatar Bridge/Dev/Tests/Face tracking shapes reach the expression list")]
        public static void Run()
        {
            int fail = 0;
            int Check(string label, bool ok)
            {
                Debug.Log($"[FaceTrackingEntriesTest] {(ok ? "ok  " : "WRONG")} {label}");
                return ok ? 0 : 1;
            }

            // The CCK's own name lists, not the short fallbacks (4.0.3 moved them).
            var read = typeof(FaceTrackingConverter).GetMethod("ReadShapeList",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            foreach (var list in new[] { "LegacyShapeNames", "UnifiedShapeNames" })
            {
                int length = ((string[]) read.Invoke(null, new object[] { list, new string[0] })).Length;
                fail += Check($"{list} read from the CCK ({length})", length > 18);
            }

            // Names only Legacy mode has, so no shapes get built, plus a smile with no side for the
            // converter to fill.
            string[] names =
            {
                "Mouth_Ape_Shape", "Mouth_Upper_Overturn", "Mouth_Lower_Overturn", "Mouth_Upper_Inside",
                "Mouth_Lower_Inside", "Mouth_Lower_Overlay", "Tongue_LongStep1", "Tongue_LongStep2",
                "Tongue_UpLeft_Morph", "Tongue_UpRight_Morph", "Tongue_DownLeft_Morph", "Tongue_DownRight_Morph",
                "Mouth_Sad_Left", "Mouth_Sad_Right", "Mouth_Pout", "Mouth_Smile"
            };
            var mesh = new Mesh { vertices = new[] { Vector3.zero, Vector3.right, Vector3.up }, triangles = new[] { 0, 1, 2 } };
            var delta = new Vector3[3];
            foreach (var n in names) mesh.AddBlendShapeFrame(n, 100f, delta, null, null);

            var root = new GameObject("FaceTrackingEntriesTest");
            try
            {
                var smr = new GameObject("Body").AddComponent<SkinnedMeshRenderer>();
                smr.transform.SetParent(root.transform);
                smr.sharedMesh = mesh;
                var settings = new BridgeSettings { faceTrackingMode = FaceTrackingMode.Native };
                var ctx = new BridgeContext { Target = root, Report = new BridgeReport(), Settings = settings };
                FaceTrackingConverter.Run(ctx);

                var ft = root.GetComponent<CVRFaceTracking>();
                fail += Check("a face tracking component was added", ft != null);
                if (ft == null) return;
                int smiles = ft.FaceBlendShapes.Count(s => s == "Mouth_Smile");
                fail += Check($"the sideless smile fills both slots ({smiles})", smiles == 2);

                var entries = typeof(CVRFaceTracking).GetField("ExpressionEntries")?.GetValue(ft) as IList;
                if (entries == null)
                {
                    Debug.Log("[FaceTrackingEntriesTest] this CCK has no expression list");
                }
                else
                {
                    var listed = entries.Cast<object>()
                        .Select(e => e.GetType().GetField("blendshapeName").GetValue(e) as string).ToList();
                    int set = ft.FaceBlendShapes.Count(s => !string.IsNullOrEmpty(s) && s != "-none-");
                    fail += Check($"every filled slot is in the list ({listed.Count} of {set})", listed.Count == set);
                    fail += Check($"the smile is in the list twice ({listed.Count(s => s == "Mouth_Smile")})",
                        listed.Count(s => s == "Mouth_Smile") == 2);
                }
            }
            finally
            {
                Object.DestroyImmediate(root);
                Object.DestroyImmediate(mesh);
                Debug.Log(fail == 0 ? "[FaceTrackingEntriesTest] PASS" : $"[FaceTrackingEntriesTest] FAIL ({fail})");
            }
        }
    }
}
#endif
