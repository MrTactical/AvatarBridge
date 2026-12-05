#if VRC_SDK_VRCSDK3 && CVR_CCK_EXISTS && AVATARBRIDGE_MAGICA
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using VRC.Dynamics;
using VRC.SDK3.Dynamics.PhysBone.Components;

namespace AvatarBridge.Regression
{
    // A PhysBone with Allow Collision on lists a capsule on each of the wearer's hands, sized as
    // ChilloutVR sizes its own; Off and Other-without-self do not; a chain hanging from a hand
    // does not list that hand. Runs on an unsaved copy of a converted avatar in an empty scene.
    //
    // Run: -executeMethod AvatarBridge.Regression.OwnHandsTest.Run [-handsPrefab <humanoid CVR prefab>]
    public static class OwnHandsTest
    {
        const string Dir = "Assets/OwnHandsTest";
        const string DefaultPrefab = "Assets/AvatarBridgeOutput/Ampwave/Ampwave (ChilloutVR).prefab";
        static int failures;

        public static void Run()
        {
            failures = 0;
            try
            {
                var args = Environment.GetCommandLineArgs();
                int a = Array.IndexOf(args, "-handsPrefab");
                string path = a >= 0 && a + 1 < args.Length ? args[a + 1] : DefaultPrefab;
                AssetDatabase.DeleteAsset(Dir);
                Directory.CreateDirectory(Dir);
                AssetDatabase.Refresh();
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                var avatar = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(path));
                PrefabUtility.UnpackPrefabInstance(avatar, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                var animator = avatar.GetComponent<Animator>();
                var head = animator.GetBoneTransform(HumanBodyBones.Head);
                var left = animator.GetBoneTransform(HumanBodyBones.LeftHand);
                var right = animator.GetBoneTransform(HumanBodyBones.RightHand);
                foreach (var old in avatar.GetComponentsInChildren<VRCPhysBone>(true)) UnityEngine.Object.DestroyImmediate(old);
                // The card refuses an avatar that already carries converted cloth.
                foreach (string holder in new[] { "MagicaCloth Phys", "DynamicBone Phys" })
                {
                    var home = avatar.transform.Find(holder);
                    if (home != null) UnityEngine.Object.DestroyImmediate(home.gameObject);
                }

                // Spread apart so grouping keeps them as separate cloths whatever it decides.
                var on = Chain(head, "OnChain", new Vector3(0.3f, 0.2f, 0f), VRCPhysBoneBase.AdvancedBool.True, true);
                var off = Chain(head, "OffChain", new Vector3(-0.3f, 0.2f, 0f), VRCPhysBoneBase.AdvancedBool.False, true);
                var otherSelf = Chain(head, "OtherSelfChain", new Vector3(0f, 0.3f, 0.3f), VRCPhysBoneBase.AdvancedBool.Other, true);
                var otherNoSelf = Chain(head, "OtherNoSelfChain", new Vector3(0f, 0.3f, -0.3f), VRCPhysBoneBase.AdvancedBool.Other, false);
                var onHand = Chain(left, "HandChain", new Vector3(0f, 0.3f, 0f), VRCPhysBoneBase.AdvancedBool.True, true);

                var settings = new BridgeSettings
                {
                    physicsTarget = PhysicsTarget.MagicaCloth2, deleteConvertedPhysBones = true,
                    fitCollidersToMesh = false, fitRadiusToMesh = false,
                };
                var report = PhysBonesInPlace.Run(avatar, settings, _ => Dir);
                foreach (var e in report.Entries) Debug.Log($"[OwnHandsTest]   {e.Status} {e.Subject}: {e.Detail}");
                Check(!report.Entries.Any(e => e.Status == ReportStatus.Error), "no error");

                var leftCap = left.GetComponent<MagicaCloth2.MagicaCapsuleCollider>();
                var rightCap = right.GetComponent<MagicaCloth2.MagicaCapsuleCollider>();
                Check(leftCap != null && rightCap != null, "a capsule sits on each hand");
                if (leftCap != null)
                {
                    float expect = new[] { HumanBodyBones.LeftThumbProximal, HumanBodyBones.LeftIndexProximal, HumanBodyBones.LeftMiddleProximal,
                            HumanBodyBones.LeftRingProximal, HumanBodyBones.LeftLittleProximal }
                        .Select(animator.GetBoneTransform).Where(t => t != null)
                        .Average(t => Vector3.Distance(t.position, left.position)) / left.lossyScale.x;
                    var size = leftCap.GetSize();
                    Debug.Log($"[OwnHandsTest]   left capsule size {size}, centre {leftCap.center}, expected {expect:0.####}");
                    Check(Mathf.Abs(size.x - expect / 2f) < 1e-4f && Mathf.Abs(size.z - expect * 2f) < 1e-4f
                          && Mathf.Abs(leftCap.center.y - expect / 2f) < 1e-4f
                          && leftCap.direction == MagicaCloth2.MagicaCapsuleCollider.Direction.Y, "sized as ChilloutVR sizes its own");
                    Check(left.GetComponentInChildren<MagicaCloth2.MagicaCapsuleCollider>() == leftCap,
                        "the client's search under the hand finds this one first");
                }

                var lists = avatar.GetComponentsInChildren<MagicaCloth2.MagicaCloth>(true)
                    .ToDictionary(c => c, c => c.SerializeData.colliderCollisionConstraint.colliderList);
                List<MagicaCloth2.ColliderComponent> Of(Transform root) =>
                    lists.FirstOrDefault(p => p.Key.SerializeData.rootBones.Contains(root)).Value;
                bool Both(Transform root) => Of(root) != null && Of(root).Contains(leftCap) && Of(root).Contains(rightCap);
                bool Neither(Transform root) => Of(root) != null && !Of(root).Contains(leftCap) && !Of(root).Contains(rightCap);
                Check(Both(on), "Allow Collision on: both hands listed");
                Check(Both(otherSelf), "Other with self ticked: both hands listed");
                Check(Neither(off), "Allow Collision off: no hand");
                Check(Neither(otherNoSelf), "Other without self: no hand");
                Check(Of(onHand) != null && !Of(onHand).Contains(leftCap) && Of(onHand).Contains(rightCap),
                    "a chain hanging from the left hand lists only the right");
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                failures++;
            }
            finally
            {
                AssetDatabase.DeleteAsset(Dir);
            }
            Debug.Log($"[OwnHandsTest] {(failures == 0 ? "PASS" : "FAIL")} ({failures} wrong)");
            if (Application.isBatchMode) EditorApplication.Exit(failures == 0 ? 0 : 1);
        }

        static Transform Chain(Transform parent, string name, Vector3 offset, VRCPhysBoneBase.AdvancedBool allow, bool self)
        {
            var root = new GameObject(name).transform;
            root.SetParent(parent, false);
            root.position = parent.position + offset;
            var link = root;
            for (int i = 1; i <= 3; i++)
            {
                var next = new GameObject(name + "_" + i).transform;
                next.SetParent(link, false);
                next.position = link.position + Vector3.down * 0.05f;
                link = next;
            }
            // A chain that skins nothing is skipped as a helper stage.
            var holder = new GameObject(name + "_Mesh");
            holder.transform.SetParent(parent, false);
            var skin = holder.AddComponent<SkinnedMeshRenderer>();
            skin.sharedMesh = new Mesh { name = name + "_Mesh" };
            skin.bones = root.GetComponentsInChildren<Transform>(true);
            skin.rootBone = root;
            var pb = root.gameObject.AddComponent<VRCPhysBone>();
            pb.rootTransform = root;
            pb.allowCollision = allow;
            pb.collisionFilter = new VRCPhysBoneBase.PermissionFilter(self, true);
            return root;
        }

        static void Check(bool ok, string label)
        {
            Debug.Log($"[OwnHandsTest] {(ok ? "ok  " : "WRONG")} {label}");
            if (!ok) failures++;
        }
    }
}
#endif
