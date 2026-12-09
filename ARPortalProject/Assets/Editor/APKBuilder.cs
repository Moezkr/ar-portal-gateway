#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.Rendering;

namespace ARPortal.Editor
{
    public class APKBuilder
    {
        private const string BuildOutputDir = "Builds";
        private const string ApkFileName = "AR_Portal_Dimension_Gateway_latest.apk";

        [MenuItem("AR Portal/Build Android APK")]
        public static void BuildAndroidAPK()
        {
            if (!Directory.Exists(BuildOutputDir))
            {
                Directory.CreateDirectory(BuildOutputDir);
            }

            string apkPath = Path.Combine(BuildOutputDir, ApkFileName);

            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android)
            {
                EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Android, BuildTarget.Android);
            }
            EditorUserBuildSettings.buildAppBundle = false;

            // Ensure XR & ARCore Loaders, Graphics API (OpenGLES3), and HTTP permissions are configured
            XRConfigurator.ConfigureXRLoaders();
            ConfigureImportedAppAssets();
            EnsureAlwaysIncludedShaders();

            // Player settings for a modern high-performance Android app
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, "com.arportal.gateway");
            PlayerSettings.productName = "Dimension Gateway";
            PlayerSettings.companyName = "DimensionGateway";
            PlayerSettings.bundleVersion = "1.8.0";
            PlayerSettings.Android.bundleVersionCode = 9;

            // IL2CPP 64-bit for Redmi Turbo high performance
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel26;

            // OpenGLES3 for rock-solid ARCore OES camera background + stencil portal masking
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, new[] { GraphicsDeviceType.OpenGLES3 });
            PlayerSettings.colorSpace = ColorSpace.Linear;

            // Full-height immersive app (UI handles notch / gesture bar with a safe-area)
            PlayerSettings.Android.startInFullscreen = true;
            PlayerSettings.Android.renderOutsideSafeArea = true;
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.Portrait;
            PlayerSettings.SplashScreen.backgroundColor = new Color(0.024f, 0.035f, 0.07f);
            PlayerSettings.SplashScreen.showUnityLogo = false;

            // App icon (generated logo)
            Texture2D icon = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/_App/Icon/app_icon.png");
            if (icon != null)
            {
                PlayerSettings.SetIcons(NamedBuildTarget.Unknown, new[] { icon }, IconKind.Any);
            }

            // Explicitly allow HTTP downloads from VPS (207.180.237.3)
            PlayerSettings.insecureHttpOption = InsecureHttpOption.AlwaysAllowed;

            // CRITICAL: Force classic Activity entry point (not GameActivity)
            PlayerSettings.Android.applicationEntry = AndroidApplicationEntry.Activity;

            string scenePath = "Assets/_App/Scenes/MainARPortal.unity";
            EditorBuildSettings.scenes = new EditorBuildSettingsScene[]
            {
                new EditorBuildSettingsScene(scenePath, true)
            };

            BuildPlayerOptions buildPlayerOptions = new BuildPlayerOptions
            {
                scenes = new[] { scenePath },
                locationPathName = apkPath,
                target = BuildTarget.Android,
                // Clean build: a stale incremental cache mismatched the scene scripts and crashed v1.1 on launch
                options = BuildOptions.CleanBuildCache
            };

            Debug.Log($"[APKBuilder] Starting build for: {apkPath}...");
            BuildReport report = BuildPipeline.BuildPlayer(buildPlayerOptions);
            BuildSummary summary = report.summary;

            if (summary.result == BuildResult.Succeeded)
            {
                Debug.Log($"[APKBuilder] Build Succeeded! Size: {summary.totalSize / (1024 * 1024f):F2} MB. Path: {Path.GetFullPath(apkPath)}");
            }
            else
            {
                Debug.LogError($"[APKBuilder] Build {summary.result} with {summary.totalErrors} errors.");
                if (Application.isBatchMode) EditorApplication.Exit(1);
            }
        }

        /// <summary>Import settings for the runtime UI fonts, icons, app icon and soundscapes.</summary>
        [MenuItem("AR Portal/Configure App Asset Import Settings")]
        public static void ConfigureImportedAppAssets()
        {

            foreach (string guid in AssetDatabase.FindAssets("t:Texture2D", new[] { "Assets/_App/Resources/Icons", "Assets/_App/Icon" }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var ti = AssetImporter.GetAtPath(path) as TextureImporter;
                if (ti == null) continue;
                bool isAppIcon = path.Contains("/Icon/");
                ti.textureType = TextureImporterType.Default;
                ti.alphaIsTransparency = true;
                ti.mipmapEnabled = isAppIcon;
                ti.npotScale = TextureImporterNPOTScale.None;
                ti.textureCompression = TextureImporterCompression.Uncompressed;
                ti.wrapMode = TextureWrapMode.Clamp;
                ti.filterMode = FilterMode.Bilinear;
                ti.sRGBTexture = true;
                ti.SaveAndReimport();
            }

            foreach (string guid in AssetDatabase.FindAssets("t:AudioClip", new[] { "Assets/_App/Resources/Audio" }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var ai = AssetImporter.GetAtPath(path) as AudioImporter;
                if (ai == null) continue;
                bool longClip = Path.GetFileName(path).StartsWith("amb_") || Path.GetFileName(path).StartsWith("music_");
                AudioImporterSampleSettings s = ai.defaultSampleSettings;
                s.loadType = longClip ? AudioClipLoadType.CompressedInMemory : AudioClipLoadType.DecompressOnLoad;
                s.compressionFormat = AudioCompressionFormat.Vorbis;
                s.quality = longClip ? 0.9f : 0.9f;
                s.sampleRateSetting = AudioSampleRateSetting.PreserveSampleRate;
                ai.defaultSampleSettings = s;
                ai.forceToMono = false;
                ai.loadInBackground = longClip;
                ai.SaveAndReimport();
            }
            AssetDatabase.SaveAssets();
        }

        private static void EnsureAlwaysIncludedShaders()
        {
            var graphicsSettings = AssetDatabase.LoadAssetAtPath<Object>("ProjectSettings/GraphicsSettings.asset");
            if (graphicsSettings == null) return;

            SerializedObject gSo = new SerializedObject(graphicsSettings);
            SerializedProperty prop = gSo.FindProperty("m_AlwaysIncludedShaders");
            if (prop == null || !prop.isArray) return;

            string[] requiredShaders = { "ARPortal/PortalMaskWriter", "ARPortal/PortalStencilStandard", "ARPortal/PortalRealityGrab", "ARPortal/PortalRealityWindow", "Sprites/Default", "Unlit/Color" };
            foreach (string shaderName in requiredShaders)
            {
                Shader sh = Shader.Find(shaderName);
                if (sh == null) continue;
                bool exists = false;
                for (int i = 0; i < prop.arraySize; i++)
                {
                    if (prop.GetArrayElementAtIndex(i).objectReferenceValue == sh) { exists = true; break; }
                }
                if (!exists)
                {
                    int idx = prop.arraySize;
                    prop.InsertArrayElementAtIndex(idx);
                    prop.GetArrayElementAtIndex(idx).objectReferenceValue = sh;
                }
            }
            gSo.ApplyModifiedProperties();
            AssetDatabase.SaveAssets();
        }
    }
}
#endif
