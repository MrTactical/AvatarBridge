#if CVR_CCK_EXISTS && AVATARBRIDGE_YAPS
using System;
using System.Collections.Generic;
using System.Linq;
using ABI.CCK.Components;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace AvatarBridge.Regression
{
    // The atlas helpers' 1000 m boxes raised ChilloutVR's nameplate to its cap. Measures the
    // top the way the client's CVRAvatar.MeasureTop does, on the copy the CCK uploads: the
    // helpers go out switched off when the shipped controller switches them back on, and
    // stay on when it does not.
    // Run: -executeMethod AvatarBridge.Regression.YapsAtlasSwitchTest.Run
    public static class YapsAtlasSwitchTest
    {
        const string Dir = "Assets/YapsAtlasSwitchTest";
        static int failures;

        public static void Run()
        {
            failures = 0;
            var made = new List<GameObject>();
            try
            {
                AssetDatabase.DeleteAsset(Dir);
                AssetDatabase.CreateFolder("Assets", "YapsAtlasSwitchTest");
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                var root = new GameObject("Body");
                made.Add(root);
                root.AddComponent<CVRAvatar>();
                var animator = root.AddComponent<Animator>();
                var controller = AnimatorController.CreateAnimatorControllerAtPath(Dir + "/Body.controller");
                animator.runtimeAnimatorController = controller;
                var head = GameObject.CreatePrimitive(PrimitiveType.Cube);
                head.transform.SetParent(root.transform, false);
                head.transform.localPosition = new Vector3(0f, 1.5f, 0f);
                head.transform.localScale = Vector3.one * 0.2f;
                var socket = new GameObject("Socket").transform;
                socket.SetParent(root.transform, false);
                socket.localPosition = new Vector3(0f, 1f, 0.1f);
                socket.localRotation = Quaternion.Euler(30f, 0f, 0f);
                YapsAtlas.AddWriter(socket, YapsAtlas.Ring);
                YapsAtlas.AddGrab(root.transform);
                YapsAtlas.AddClear(root.transform);
                Check(YapsAtlasSwitch.Helpers(root).Count == 3, "three helpers: a writer, the grab and the clear");

                float before = Top(root);
                Log($"top before: {before:0.##} m");
                Check(before > 100f, "the bug: the helpers' boxes make the avatar measure hundreds of metres tall");

                YapsOwner.Wire(root, controller);
                YapsOwner.Wire(root, controller);
                var layers = controller.layers.Where(l => l.name == "YAPS atlas on").ToList();
                Check(layers.Count == 1, "one switch layer, however often it is wired");
                var clip = layers.FirstOrDefault()?.stateMachine.defaultState?.motion as AnimationClip;
                Check(clip != null && AnimationUtility.GetCurveBindings(clip).Count(b => b.propertyName == "m_Enabled") == 3,
                    "which switches all three on");

                // The CCK's own upload event, on a copy as the CCK makes one.
                var copy = UnityEngine.Object.Instantiate(root);
                made.Add(copy);
#pragma warning disable CS0618
                ABI.CCK.Scripts.Editor.CCK_BuildUtility.PreAvatarBundleEvent.Invoke(copy);
#pragma warning restore CS0618
                Check(YapsAtlasSwitch.Helpers(copy).All(r => !r.enabled), "the upload's copy carries them switched off");
                float after = Top(copy);
                Log($"top after: {after:0.##} m");
                Check(after > 1.55f && after < 1.65f, "and measures to the top of the head");
                Check(YapsAtlasSwitch.Helpers(root).All(r => r.enabled), "the avatar in the scene keeps them on");

                // A controller without the layer: off would leave YAPS dead in game.
                for (int i = controller.layers.Length - 1; i >= 0; i--)
                    if (controller.layers[i].name == "YAPS atlas on") controller.RemoveLayer(i);
                var bare = UnityEngine.Object.Instantiate(root);
                made.Add(bare);
                var leftOn = new List<string>();
                int off = YapsAtlasSwitch.OnUpload(bare, leftOn);
                Check(off == 0 && leftOn.Count == 3 && YapsAtlasSwitch.Helpers(bare).All(r => r.enabled),
                    "with no switch layer in the shipped controller they stay on");

                var empty = new GameObject("Empty");
                made.Add(empty);
                YapsAtlasSwitch.Wire(empty, controller);
                Check(controller.layers.All(l => l.name != "YAPS atlas on"), "an avatar with no helpers gets no layer");
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                failures++;
            }
            finally
            {
                foreach (var go in made) if (go != null) UnityEngine.Object.DestroyImmediate(go);
                AssetDatabase.DeleteAsset(Dir);
            }
            Debug.Log($"[YapsAtlasSwitchTest] {(failures == 0 ? "PASS" : "FAIL")} ({failures} wrong)");
            if (Application.isBatchMode) EditorApplication.Exit(failures == 0 ? 0 : 1);
        }

        // CVRAvatar.MeasureTop, as decompiled: enabled renderers under active objects, a
        // MeshRenderer by its mesh's bounds, a SkinnedMeshRenderer by its baked vertices.
        static float Top(GameObject avatar)
        {
            float top = float.NegativeInfinity;
            var baked = new Mesh();
            foreach (var r in avatar.GetComponentsInChildren<Renderer>(true))
            {
                if (r == null || !r.enabled || !OnByDefault(r.transform, avatar.transform)) continue;
                var skin = r as SkinnedMeshRenderer;
                var mesh = skin != null ? skin.sharedMesh : r.GetComponent<MeshFilter>()?.sharedMesh;
                if (mesh == null || mesh.vertexCount == 0) continue;
                var bounds = mesh.bounds;
                if (skin != null)
                {
                    skin.BakeMesh(baked, true);
                    baked.RecalculateBounds();
                    bounds = baked.bounds;
                }
                var m = avatar.transform.worldToLocalMatrix * r.transform.localToWorldMatrix;
                Vector3 c = bounds.center, e = bounds.extents;
                top = Mathf.Max(top, m.m10 * c.x + m.m11 * c.y + m.m12 * c.z + m.m13
                                     + Mathf.Abs(m.m10) * e.x + Mathf.Abs(m.m11) * e.y + Mathf.Abs(m.m12) * e.z);
            }
            UnityEngine.Object.DestroyImmediate(baked);
            return top;
        }

        static bool OnByDefault(Transform part, Transform root)
        {
            for (; part != null && part != root; part = part.parent)
                if (!part.gameObject.activeSelf) return false;
            return true;
        }

        static void Log(string s) => Debug.Log("[YapsAtlasSwitchTest]   " + s);

        static void Check(bool ok, string label)
        {
            Debug.Log($"[YapsAtlasSwitchTest] {(ok ? "ok  " : "WRONG")} {label}");
            if (!ok) failures++;
        }
    }
}
#endif
