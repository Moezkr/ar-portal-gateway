using UnityEngine;

namespace ARPortal
{
    /// <summary>
    /// Tuned for flagship Android (Snapdragon 8-class, ~3.6M AnTuTu): 60 fps, 4x MSAA, 16x aniso,
    /// full-res textures, soft real-time shadows, longer LOD distances.
    /// </summary>
    public class QualityBooster : MonoBehaviour
    {
        private float nextCameraScan;

        public static void ApplyHighEnd()
        {
            Application.targetFrameRate = 60;
            QualitySettings.vSyncCount = 0;
            Screen.sleepTimeout = SleepTimeout.NeverSleep;

            QualitySettings.antiAliasing = 4;
            QualitySettings.anisotropicFiltering = AnisotropicFiltering.ForceEnable;
            QualitySettings.globalTextureMipmapLimit = 0;
            QualitySettings.lodBias = 2.0f;
            QualitySettings.maximumLODLevel = 0;
            QualitySettings.pixelLightCount = 4;
            QualitySettings.softParticles = false;
            QualitySettings.realtimeReflectionProbes = false;
            QualitySettings.billboardsFaceCameraPosition = true;

            QualitySettings.shadows = ShadowQuality.All;
            QualitySettings.shadowResolution = ShadowResolution.VeryHigh;
            QualitySettings.shadowProjection = ShadowProjection.StableFit;
            QualitySettings.shadowDistance = 38f;
            QualitySettings.shadowCascades = 1;
            QualitySettings.shadowmaskMode = ShadowmaskMode.Shadowmask;

            Texture.SetGlobalAnisotropicFilteringLimits(4, 16);
            ConfigureCameras();
        }

        private static void ConfigureCameras()
        {
            foreach (var cam in Object.FindObjectsByType<Camera>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (cam == null) continue;
                cam.allowMSAA = true;
                cam.allowHDR = false;
                if (cam.farClipPlane < 400f && cam.cullingMask != 0 && !cam.orthographic)
                {
                    cam.farClipPlane = 400f; // big worlds + sky dome
                }
            }
        }

        private void Update()
        {
            // Cameras get enabled later (AR / gyro), re-apply once in a while cheaply.
            if (Time.unscaledTime > nextCameraScan)
            {
                nextCameraScan = Time.unscaledTime + 3f;
                ConfigureCameras();
            }
        }
    }
}
