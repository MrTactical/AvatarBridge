// The Touch spike's in-game half: a dense ball with the hand dent, held in front of an avatar's
// chest, so the wearer and a friend can poke it with every gesture. One child object under the
// chest bone of the prefab named; Remove takes it off again. The mesh, material and a copy of the
// test shader go in "<prefab folder>/Touch spike", outside any Editor folder so the CCK builds it.
//
//   -executeMethod AvatarBridge.Regression.TouchSpikeBall.Add -tsPrefab "Assets/.../X.prefab"
//   -executeMethod AvatarBridge.Regression.TouchSpikeBall.Remove -tsPrefab "Assets/.../X.prefab"
#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace AvatarBridge.Regression
{
    public static class TouchSpikeBall
    {
        const string Name = "Touch test ball";

        static void Log(string s) => Debug.Log("[TouchSpikeBall] " + s);

        static string Arg(string name)
        {
            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, name);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        }

        public static void Add()
        {
            int code = 1;
            try { code = AddTo(Arg("-tsPrefab")) ? 0 : 1; }
            catch (Exception e) { Debug.LogException(e); }
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        public static void Remove()
        {
            int code = 1;
            try
            {
                string path = Arg("-tsPrefab");
                var root = PrefabUtility.LoadPrefabContents(path);
                foreach (var t in root.GetComponentsInChildren<Transform>(true))
                {
                    if (t != null && t.name == Name) UnityEngine.Object.DestroyImmediate(t.gameObject);
                }
                PrefabUtility.SaveAsPrefabAsset(root, path);
                PrefabUtility.UnloadPrefabContents(root);
                Log("removed from " + path);
                code = 0;
            }
            catch (Exception e) { Debug.LogException(e); }
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        static bool AddTo(string path)
        {
            if (string.IsNullOrEmpty(path) || AssetDatabase.LoadAssetAtPath<GameObject>(path) == null)
            {
                Log("FAIL no prefab at " + path);
                return false;
            }
            string folder = Path.GetDirectoryName(path).Replace('\\', '/') + "/Touch spike";
            if (!AssetDatabase.IsValidFolder(folder))
                AssetDatabase.CreateFolder(Path.GetDirectoryName(path).Replace('\\', '/'), "Touch spike");

            // The shader beside the material: one in an Editor folder never reaches the bundle.
            string shaderPath = folder + "/TouchDentTest.shader";
            File.Copy(Path.Combine(Application.dataPath, "AvatarBridge/Editor/DevTools/TouchDentTest.shader"),
                Path.Combine(Application.dataPath, "..", shaderPath), true);
            AssetDatabase.ImportAsset(shaderPath, ImportAssetOptions.ForceUpdate);
            var shader = AssetDatabase.LoadAssetAtPath<Shader>(shaderPath);
            if (shader == null || ShaderUtil.ShaderHasError(shader))
            {
                Log("FAIL the test shader did not compile at " + shaderPath);
                return false;
            }

            string meshPath = folder + "/Touch test ball.asset";
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
            if (mesh == null)
            {
                mesh = TouchDentProbe.Icosphere(0.07f, 5);
                mesh.name = Name;
                AssetDatabase.CreateAsset(mesh, meshPath);
            }
            string matPath = folder + "/Touch test ball.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (mat == null)
            {
                mat = new Material(shader) { name = Name };
                AssetDatabase.CreateAsset(mat, matPath);
            }
            mat.shader = shader;

            var root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                var animator = root.GetComponent<Animator>();
                Transform chest = animator != null && animator.isHuman
                    ? animator.GetBoneTransform(HumanBodyBones.UpperChest) ?? animator.GetBoneTransform(HumanBodyBones.Chest)
                    : null;
                if (chest == null)
                {
                    Log("FAIL no humanoid chest bone on " + path);
                    return false;
                }
                foreach (var t in root.GetComponentsInChildren<Transform>(true))
                {
                    if (t != null && t.name == Name) UnityEngine.Object.DestroyImmediate(t.gameObject);
                }
                // 25 cm in front of the chest, scaled to the avatar: in reach of either hand.
                var head = animator.GetBoneTransform(HumanBodyBones.Head);
                float height = head != null ? Mathf.Max(head.position.y - root.transform.position.y, 0.3f) : 1.5f;
                float scale = height / 1.5f;
                var ball = new GameObject(Name);
                ball.transform.SetParent(chest, false);
                ball.transform.position = chest.position + root.transform.forward * (0.25f * scale);
                ball.transform.rotation = Quaternion.identity;
                ball.transform.localScale = Vector3.one;
                ball.transform.localScale = Vector3.one * scale / Mathf.Max(ball.transform.lossyScale.x, 1e-6f);
                ball.AddComponent<MeshFilter>().sharedMesh = mesh;
                ball.AddComponent<MeshRenderer>().sharedMaterial = mat;
                PrefabUtility.SaveAsPrefabAsset(root, path);
                Log($"added under {chest.name} of {path}, {mesh.vertexCount} vertices, scale {scale:0.00}");
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
            AssetDatabase.SaveAssets();
            return true;
        }
    }
}
#endif
