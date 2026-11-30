// The Touch spike's in-game half: a ChilloutVR prop, one dense ball with the hand dent, for anyone
// in the instance to poke with every gesture and pick up. Everything goes in
// "Assets/AvatarBridgeOutput/Touch spike", outside any Editor folder so the CCK builds it.
//
//   -executeMethod AvatarBridge.Regression.TouchSpikeBall.Build
#if UNITY_EDITOR && CVR_CCK_EXISTS
using System;
using System.IO;
using ABI.CCK.Components;
using UnityEditor;
using UnityEngine;

namespace AvatarBridge.Regression
{
    public static class TouchSpikeBall
    {
        const string Folder = "Assets/AvatarBridgeOutput/Touch spike";
        const string Name = "Touch test ball";
        const float Radius = 0.1f;

        static void Log(string s) => Debug.Log("[TouchSpikeBall] " + s);

        public static void Build()
        {
            int code = 1;
            try { code = BuildProp() ? 0 : 1; }
            catch (Exception e) { Debug.LogException(e); }
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        static bool BuildProp()
        {
            if (!AssetDatabase.IsValidFolder("Assets/AvatarBridgeOutput")) AssetDatabase.CreateFolder("Assets", "AvatarBridgeOutput");
            if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets/AvatarBridgeOutput", "Touch spike");

            // The shader beside the material: one in an Editor folder never reaches the bundle.
            string shaderPath = Folder + "/TouchDentTest.shader";
            File.Copy(Path.Combine(Application.dataPath, "AvatarBridge/Editor/DevTools/TouchDentTest.shader"),
                Path.Combine(Application.dataPath, "..", shaderPath), true);
            AssetDatabase.ImportAsset(shaderPath, ImportAssetOptions.ForceUpdate);
            var shader = AssetDatabase.LoadAssetAtPath<Shader>(shaderPath);
            if (shader == null || ShaderUtil.ShaderHasError(shader))
            {
                Log("FAIL the test shader did not compile at " + shaderPath);
                return false;
            }

            // Rebuilt in place, never deleted and remade: a scene holding the prop keeps its references.
            string meshPath = Folder + "/" + Name + ".asset";
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
            var fresh = TouchDentProbe.Icosphere(Radius, 5);
            if (mesh == null)
            {
                mesh = fresh;
                mesh.name = Name;
                AssetDatabase.CreateAsset(mesh, meshPath);
            }
            else
            {
                EditorUtility.CopySerialized(fresh, mesh);
                mesh.name = Name;
            }
            string matPath = Folder + "/" + Name + ".mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (mat == null)
            {
                mat = new Material(shader) { name = Name };
                AssetDatabase.CreateAsset(mat, matPath);
            }
            mat.shader = shader;

            var root = new GameObject(Name);
            try
            {
                root.AddComponent<MeshFilter>().sharedMesh = mesh;
                root.AddComponent<MeshRenderer>().sharedMaterial = mat;

                var spawnable = root.AddComponent<CVRSpawnable>();
                spawnable.spawnHeight = 1.2f;

                // A trigger: grabbable by ray, and it never shoves a player or another prop.
                var grab = root.AddComponent<SphereCollider>();
                grab.radius = Radius;
                grab.isTrigger = true;

                // No rigidbody and Transform move mode: CVRPickupObject.Awake adds a kinematic one,
                // and a simulated ball would drift away from the hands poking it.
                var pickup = root.AddComponent<CVRPickupObject>();
                pickup.moveMode = CVRPickupObject.MoveMode.Transform;
                pickup.maximumGrabDistance = 8f;

                PrefabUtility.SaveAsPrefabAsset(root, Folder + "/" + Name + ".prefab");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
            AssetDatabase.SaveAssets();
            Log($"built {Folder}/{Name}.prefab: {mesh.vertexCount} vertices, {Radius * 200:0} cm across");
            return true;
        }
    }
}
#endif
