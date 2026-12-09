#if UNITY_EDITOR
using System.IO;
using System.Security.Cryptography;
using UnityEditor;
using UnityEngine;

namespace ARPortal.Editor
{
    public class AssetBundleBuilder
    {
        private const string OutputDirectory = "ServerData/bundles";

        [MenuItem("AR Portal/Build Android AssetBundles")]
        public static void BuildAndroidBundles()
        {
            if (!Directory.Exists(OutputDirectory))
            {
                Directory.CreateDirectory(OutputDirectory);
            }

            BuildPipeline.BuildAssetBundles(
                OutputDirectory,
                BuildAssetBundleOptions.ChunkBasedCompression,
                BuildTarget.Android
            );

            Debug.Log($"[AssetBundleBuilder] Successfully built Android bundles to {OutputDirectory}!");
            PrintBundleDetails();
        }

        [MenuItem("AR Portal/Print Bundle MD5 and Sizes")]
        public static void PrintBundleDetails()
        {
            if (!Directory.Exists(OutputDirectory)) return;

            string[] bundleFiles = Directory.GetFiles(OutputDirectory, "*.bundle");
            foreach (var file in bundleFiles)
            {
                FileInfo info = new FileInfo(file);
                string hash = GetFileMD5(file);
                Debug.Log($"Bundle: {info.Name} | Size: {info.Length / (1024 * 1024f):F2} MB ({info.Length} bytes) | MD5: {hash}");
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
