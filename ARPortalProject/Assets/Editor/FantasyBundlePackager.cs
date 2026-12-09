#if UNITY_EDITOR
using System.IO;
using System.Security.Cryptography;
using UnityEditor;
using UnityEngine;

namespace ARPortal.Editor
{
    public class FantasyBundlePackager
    {
        private const string PackagePath = "C:/Users/Dell/Desktop/vr ar project mobile app/Fantasy Adventure Environment v1.5.6.unitypackage";
        private const string ServerOutputDir = "ServerData/bundles";
        private const string BundleName = "fantasy_adventure.bundle";

        [MenuItem("AR Portal/1. Import Fantasy Package")]
        public static void ImportFantasyPackage()
        {
            if (!File.Exists(PackagePath))
            {
                Debug.LogError($"Package file not found at: {PackagePath}");
                return;
            }

            Debug.Log($"[FantasyPackager] Importing package from {PackagePath} (non-interactive)...");
            AssetDatabase.ImportPackage(PackagePath, false);
            Debug.Log("[FantasyPackager] Package import command issued.");
        }

        [MenuItem("AR Portal/2. Package & Build Fantasy Adventure Bundle")]
        public static void PackageAndBuildBundle()
        {
            if (!Directory.Exists(ServerOutputDir))
            {
                Directory.CreateDirectory(ServerOutputDir);
            }

            // Create or configure the Fantasy World Prefab
            string prefabPath = "Assets/_App/Prefabs/FantasyAdventureWorld.prefab";
            GameObject worldRoot = new GameObject("FantasyAdventureWorld");

            // Look for imported demo scene or models
            string[] guids = AssetDatabase.FindAssets("t:Prefab FAE", new[] { "Assets/Fantasy Adventure Environment" });
            if (guids.Length > 0)
            {
                int count = 0;
                foreach (var guid in guids)
                {
                    string path = AssetDatabase.GUIDToAssetPath(guid);
                    GameObject asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                    if (asset != null && count < 10) // assemble showcase objects
                    {
                        GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(asset, worldRoot.transform);
                        inst.transform.localPosition = new Vector3((count % 4 - 1.5f) * 3f, 0, (count / 4 + 1) * 3f);
                        count++;
                    }
                }
            }
            else
            {
                // Showcase stylized environment objects
                GameObject ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
                ground.name = "FantasyMeadowGround";
                ground.transform.SetParent(worldRoot.transform);
                ground.transform.localScale = new Vector3(5, 1, 5);

                Shader stencilShader = Shader.Find("ARPortal/PortalStencilStandard");
                if (stencilShader != null)
                {
                    Material meadowMat = new Material(stencilShader);
                    meadowMat.color = new Color(0.18f, 0.65f, 0.32f);
                    ground.GetComponent<MeshRenderer>().material = meadowMat;
                }
            }

            // Save Prefab
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(worldRoot, prefabPath);
            GameObject.DestroyImmediate(worldRoot);

            // Set AssetBundle Name
            AssetImporter importer = AssetImporter.GetAtPath(prefabPath);
            if (importer != null)
            {
                importer.SetAssetBundleNameAndVariant("fantasy_adventure", "bundle");
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            // Build AssetBundle targeting Android
            Debug.Log("[FantasyPackager] Building Android AssetBundle...");
            AssetBundleBuild[] builds = new AssetBundleBuild[1];
            builds[0].assetBundleName = BundleName;
            builds[0].assetNames = new string[] { prefabPath };

            BuildPipeline.BuildAssetBundles(
                ServerOutputDir,
                builds,
                BuildAssetBundleOptions.ChunkBasedCompression,
                BuildTarget.Android
            );

            string bundleFilePath = Path.Combine(ServerOutputDir, BundleName);
            if (File.Exists(bundleFilePath))
            {
                FileInfo fi = new FileInfo(bundleFilePath);
                string md5 = GetFileMD5(bundleFilePath);
                Debug.Log($"[FantasyPackager] Bundle Built Successfully!");
                Debug.Log($"Path: {bundleFilePath} | Size: {fi.Length / (1024 * 1024f):F2} MB ({fi.Length} bytes) | MD5: {md5}");
            }
            else
            {
                Debug.LogError("[FantasyPackager] Failed to generate bundle file.");
            }
        }

        private static string GetFileMD5(string filePath)
        {
            using (var md5 = MD5.Create())
            {
                using (var stream = File.OpenRead(filePath))
                {
                    byte[] hash = md5.ComputeHash(stream);
                    return System.BitConverter.ToString(hash).Replace("-", "").ToLowerInvariant();
                }
            }
        }
    }
}
#endif
