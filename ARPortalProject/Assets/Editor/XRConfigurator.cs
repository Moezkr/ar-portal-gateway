#if UNITY_EDITOR
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.XR.ARCore;
using UnityEditor.XR.Management;
using UnityEditor.XR.Management.Metadata;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.XR.ARCore;
using UnityEngine.XR.Management;

namespace ARPortal.Editor
{
    public class XRConfigurator
    {
        private const string PerBuildTargetAssetPath = "Assets/XR/XRGeneralSettingsPerBuildTarget.asset";
        private const string ARCoreSettingsAssetPath = "Assets/XR/Settings/ARCoreSettings.asset";

        [MenuItem("AR Portal/Configure XR Loaders")]
        public static void ConfigureXRLoaders()
        {
            if (!Directory.Exists("Assets/XR/Settings"))
            {
                Directory.CreateDirectory("Assets/XR/Settings");
            }

            // 1. Load or create XRGeneralSettingsPerBuildTarget asset
            XRGeneralSettingsPerBuildTarget perBuildTarget = null;
            if (!EditorBuildSettings.TryGetConfigObject(XRGeneralSettings.settingsKey, out perBuildTarget) || perBuildTarget == null)
            {
                perBuildTarget = AssetDatabase.LoadAssetAtPath<XRGeneralSettingsPerBuildTarget>(PerBuildTargetAssetPath);
                if (perBuildTarget == null)
                {
                    perBuildTarget = ScriptableObject.CreateInstance<XRGeneralSettingsPerBuildTarget>();
                    AssetDatabase.CreateAsset(perBuildTarget, PerBuildTargetAssetPath);
                    AssetDatabase.SaveAssets();
                }
                EditorBuildSettings.AddConfigObject(XRGeneralSettings.settingsKey, perBuildTarget, true);
            }

            // 2. Ensure Android Settings & Manager exist
            if (!perBuildTarget.HasSettingsForBuildTarget(BuildTargetGroup.Android))
            {
                perBuildTarget.CreateDefaultSettingsForBuildTarget(BuildTargetGroup.Android);
            }
            if (!perBuildTarget.HasManagerSettingsForBuildTarget(BuildTargetGroup.Android))
            {
                perBuildTarget.CreateDefaultManagerSettingsForBuildTarget(BuildTargetGroup.Android);
            }

            var generalSettings = perBuildTarget.SettingsForBuildTarget(BuildTargetGroup.Android);
            generalSettings.InitManagerOnStart = true;
            EditorUtility.SetDirty(generalSettings);

            // 3. Assign ARCoreLoader if not already assigned
            bool hasARCore = generalSettings.Manager.activeLoaders != null &&
                             generalSettings.Manager.activeLoaders.OfType<ARCoreLoader>().Any();
            if (!hasARCore)
            {
                bool assigned = XRPackageMetadataStore.AssignLoader(
                    generalSettings.Manager,
                    "UnityEngine.XR.ARCore.ARCoreLoader",
                    BuildTargetGroup.Android
                );
                Debug.Log($"[XRConfigurator] Assigned ARCoreLoader for Android: {assigned}");
            }
            else
            {
                Debug.Log("[XRConfigurator] ARCoreLoader already assigned for Android.");
            }

            // 4. Configure persistent ARCoreSettings (Requirement = Optional so sideloaded ARCore & Gyro Fallback work cleanly)
            ARCoreSettings arcoreSettings = ARCoreSettings.currentSettings;
            if (arcoreSettings == null)
            {
                arcoreSettings = AssetDatabase.LoadAssetAtPath<ARCoreSettings>(ARCoreSettingsAssetPath);
                if (arcoreSettings == null)
                {
                    arcoreSettings = ScriptableObject.CreateInstance<ARCoreSettings>();
                    AssetDatabase.CreateAsset(arcoreSettings, ARCoreSettingsAssetPath);
                }
                ARCoreSettings.currentSettings = arcoreSettings;
            }
            arcoreSettings.requirement = ARCoreSettings.Requirement.Optional;
            arcoreSettings.depth = ARCoreSettings.Requirement.Optional;
            arcoreSettings.ignoreGradleVersion = true;
            EditorUtility.SetDirty(arcoreSettings);

            // 5. Ensure OpenGLES3 is used on Android for reliable ARCore camera feed + Stencil shaders
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, new[] { GraphicsDeviceType.OpenGLES3 });

            // 6. Ensure HTTP (non-HTTPS) VPS connections are explicitly permitted by UnityWebRequest
            PlayerSettings.insecureHttpOption = InsecureHttpOption.AlwaysAllowed;

            EditorUtility.SetDirty(perBuildTarget);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[XRConfigurator] XR + ARCore + OpenGLES3 + HTTP settings saved successfully!");
        }
    }
}
#endif
