using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;
using UnityEngine.UI;

namespace ARPortal
{
    public enum TrackingMode
    {
        ARCore,
        GyroFallback
    }

    public enum TrackingPreference
    {
        Auto,
        ARCoreOnly,
        GyroOnly
    }

    public class ARModeManager : MonoBehaviour
    {
        [Header("Menu Background Camera")]
        [SerializeField] private GameObject startMenuBgCamera;

        [Header("AR Foundation Components")]
        [SerializeField] private ARSession arSession;
        [SerializeField] private ARPlaneManager planeManager;
        [SerializeField] private ARRaycastManager raycastManager;
        [SerializeField] private ARAnchorManager anchorManager;
        [SerializeField] private ARCameraManager arCameraManager;
        [SerializeField] private GameObject arCamera;
        [SerializeField] private Camera arCameraComponent;

        [Header("Fallback Components")]
        [SerializeField] private GameObject fallbackCameraRoot;
        [SerializeField] private Camera fallbackCamera;
        [SerializeField] private GameObject fallbackBgCanvas;
        [SerializeField] private RawImage cameraFeedImage;

        [Header("Portal & Floor Reticle Prefabs")]
        [SerializeField] private GameObject portalPrefab;
        [SerializeField] private GameObject floorReticleObject;

        [Header("Runtime State")]
        [SerializeField] private TrackingMode currentMode = TrackingMode.ARCore;
        [SerializeField] private TrackingPreference userPreference = TrackingPreference.Auto;

        public TrackingMode CurrentMode => currentMode;
        public TrackingPreference UserPreference => userPreference;
        public bool IsCameraSessionActive { get; private set; } = false;
        /// <summary>False once we know this phone can't run ARCore (e.g. many Xiaomi models).</summary>
        public bool ARCoreAvailable { get; private set; } = true;
        public bool IsPortalPlaced => spawnedPortalInstance != null;
        public bool HasRealFloorPlaneHit { get; private set; } = false;
        public string DiagnosticStatus { get; private set; } = "Ready in Start Menu (Camera Off)";
        public string PlacementHint { get; private set; } = "Aim ring on floor & tap LOCK DOOR ON FLOOR";

        public Camera ActiveCamera => currentMode == TrackingMode.GyroFallback && fallbackCamera != null
            ? fallbackCamera
            : (arCameraComponent != null ? arCameraComponent : Camera.main);

        public Transform FallbackRootTransform => fallbackCameraRoot != null ? fallbackCameraRoot.transform : null;

        private Transform spawnedPortalInstance;
        private ARAnchor currentAnchor;
        private GameObject anchorHolderObj;
        private WebCamTexture webCamTexture;
        private readonly List<ARRaycastHit> raycastHits = new List<ARRaycastHit>();
        private ARPlane lastHitPlane;
        private Vector3 reticlePos = new Vector3(0f, 0f, 3.0f);
        private Quaternion reticleRot = Quaternion.identity;

        private bool hasReceivedARCoreFrame = false;
        private int arCoreFrameCount = 0;
        private Coroutine sessionCoroutine;
        #if UNITY_ANDROID && !UNITY_EDITOR
        private Coroutine watchdogCoroutine;
        #endif

        // Cached webcam layout parameters
        private int lastCamW = -1, lastCamH = -1, lastCamRot = -1;
        private float lastScreenW = -1, lastScreenH = -1;
        private bool lastCamMirror = false;

        // Track floor baseline in Gyro mode so portal rests at fixed y=0 floor height
        private const float DefaultEyeHeight = 1.50f;
        private float gyroFloorY = 0f;
        private float gyroYawOffset = 0f;
        private bool gyroCalibrated = false;

        public static ARModeManager Instance { get; private set; }

        public System.Action<bool> OnPortalPlacedStatusChanged;
        public System.Action<TrackingMode> OnModeChanged;
        public System.Action<string> OnDiagnosticStatusChanged;
        public System.Action<string, bool> OnPlacementHintChanged;

        private void Awake()
        {
            Instance = this;
        }

        private void Start()
        {
            if (arCameraManager != null)
            {
                arCameraManager.frameReceived += OnARCameraFrameReceived;
            }
            // IMPORTANT: Do NOT open any camera on launch! Start cleanly in Start Menu.
            EnterIdleStartMenuState();
        }

        public void SetTrackingPreference(TrackingPreference pref)
        {
            userPreference = pref;
            SetStatus($"Mode selected: {GetPreferenceLabel()}");
        }

        public TrackingPreference CycleTrackingPreference()
        {
            int next = ((int)userPreference + 1) % 3;
            userPreference = (TrackingPreference)next;
            SetStatus($"Mode selected: {GetPreferenceLabel()}");
            return userPreference;
        }

        public string GetPreferenceLabel()
        {
            switch (userPreference)
            {
                case TrackingPreference.ARCoreOnly: return "ARCore 6DoF";
                case TrackingPreference.GyroOnly: return "Gyro Camera";
                default: return "Auto (ARCore -> Gyro)";
            }
        }

        public void EnterIdleStartMenuState()
        {
            IsCameraSessionActive = false;
            StopAllCameraCoroutines();
            CleanupPlacedPortal();
            HideFloorReticle();

            if (arSession != null) arSession.enabled = false;
            if (planeManager != null) planeManager.enabled = false;
            if (raycastManager != null) raycastManager.enabled = false;
            if (anchorManager != null) anchorManager.enabled = false;
            if (arCameraManager != null) arCameraManager.enabled = false;
            if (arCamera != null) arCamera.SetActive(false);

            if (fallbackCameraRoot != null) fallbackCameraRoot.SetActive(false);
            if (fallbackBgCanvas != null) fallbackBgCanvas.SetActive(false);
            if (cameraFeedImage != null) cameraFeedImage.gameObject.SetActive(false);
            StopWebCam();

            if (startMenuBgCamera != null) startMenuBgCamera.SetActive(true);
            SetStatus("Start Menu (Camera Off)");
        }

        public void BeginCameraSession()
        {
            StopAllCameraCoroutines();
            CleanupPlacedPortal();
            IsCameraSessionActive = true;
            gyroCalibrated = false;

            if (startMenuBgCamera != null) startMenuBgCamera.SetActive(false);
            sessionCoroutine = StartCoroutine(StartCameraSessionRoutine());
        }

        private void StopAllCameraCoroutines()
        {
            if (sessionCoroutine != null)
            {
                StopCoroutine(sessionCoroutine);
                sessionCoroutine = null;
            }
            #if UNITY_ANDROID && !UNITY_EDITOR
            if (watchdogCoroutine != null)
            {
                StopCoroutine(watchdogCoroutine);
                watchdogCoroutine = null;
            }
            #endif
        }

        private IEnumerator StartCameraSessionRoutine()
        {
            SetStatus("Checking Camera Permission...");

            #if UNITY_ANDROID && !UNITY_EDITOR
            if (!UnityEngine.Android.Permission.HasUserAuthorizedPermission(UnityEngine.Android.Permission.Camera))
            {
                UnityEngine.Android.Permission.RequestUserPermission(UnityEngine.Android.Permission.Camera);
                float timeout = 0f;
                while (!UnityEngine.Android.Permission.HasUserAuthorizedPermission(UnityEngine.Android.Permission.Camera) && timeout < 12.0f)
                {
                    yield return new WaitForSeconds(0.2f);
                    timeout += 0.2f;
                }
            }

            if (!UnityEngine.Android.Permission.HasUserAuthorizedPermission(UnityEngine.Android.Permission.Camera))
            {
                SetStatus("Camera permission denied. Enable in Settings.");
                yield break;
            }

            if (userPreference == TrackingPreference.GyroOnly)
            {
                SwitchToFallbackMode();
                yield break;
            }

            // Re-enable AR components cleanly now that permission is granted
            if (arCamera != null) arCamera.SetActive(true);
            if (arCameraManager != null)
            {
                arCameraManager.enabled = false;
                yield return null;
                arCameraManager.enabled = true;
            }
            if (arSession != null)
            {
                arSession.attemptUpdate = false;
                arSession.enabled = false;
                yield return null;
                arSession.enabled = true;
            }

            SetStatus("Checking ARCore Availability...");
            if (ARSession.state == ARSessionState.None || ARSession.state == ARSessionState.CheckingAvailability)
            {
                yield return ARSession.CheckAvailability();
            }

            ARCoreAvailable = !(ARSession.state == ARSessionState.Unsupported || ARSession.state == ARSessionState.NeedsInstall);
            if (!ARCoreAvailable && userPreference != TrackingPreference.ARCoreOnly)
            {
                SetStatus($"ARCore {ARSession.state} -> Gyro Fallback");
                SwitchToFallbackMode();
                yield break;
            }
            #else
            if (userPreference == TrackingPreference.GyroOnly)
            {
                SwitchToFallbackMode();
                yield break;
            }
            #endif

            SwitchToARCoreMode();
            yield return null;
        }

        public void SwitchToARCoreMode()
        {
            if (!IsCameraSessionActive) return;

            currentMode = TrackingMode.ARCore;
            hasReceivedARCoreFrame = false;
            arCoreFrameCount = 0;

            if (fallbackCameraRoot != null) fallbackCameraRoot.SetActive(false);
            if (fallbackBgCanvas != null) fallbackBgCanvas.SetActive(false);
            if (cameraFeedImage != null) cameraFeedImage.gameObject.SetActive(false);
            StopWebCam();

            if (arCamera != null) arCamera.SetActive(true);
            if (arCameraComponent != null) arCameraComponent.enabled = true;
            if (arCameraManager != null) arCameraManager.enabled = true;
            if (arSession != null) arSession.enabled = true;
            if (planeManager != null) planeManager.enabled = true;
            if (raycastManager != null) raycastManager.enabled = true;
            if (anchorManager != null) anchorManager.enabled = true;

            SetPlaneVisualsVisible(!IsPortalPlaced);
            SetStatus($"ARCore 6DoF Active ({ARSession.state})");
            OnModeChanged?.Invoke(currentMode);

            #if UNITY_ANDROID && !UNITY_EDITOR
            if (userPreference == TrackingPreference.Auto)
            {
                if (watchdogCoroutine != null) StopCoroutine(watchdogCoroutine);
                watchdogCoroutine = StartCoroutine(ARCoreFrameWatchdog());
            }
            #endif
        }

        #if UNITY_ANDROID && !UNITY_EDITOR
        private IEnumerator ARCoreFrameWatchdog()
        {
            yield return new WaitForSeconds(5.0f);
            if (IsCameraSessionActive && currentMode == TrackingMode.ARCore && !hasReceivedARCoreFrame)
            {
                ARCoreAvailable = false;
                SetStatus($"ARCore inactive ({ARSession.state}) -> Auto-switched to Gyro");
                SwitchToFallbackMode();
            }
        }
        #endif

        public void SwitchToFallbackMode()
        {
            if (!IsCameraSessionActive) return;

            currentMode = TrackingMode.GyroFallback;

            if (arSession != null) arSession.enabled = false;
            if (planeManager != null) planeManager.enabled = false;
            if (raycastManager != null) raycastManager.enabled = false;
            if (anchorManager != null) anchorManager.enabled = false;
            if (arCameraManager != null) arCameraManager.enabled = false;
            if (arCamera != null) arCamera.SetActive(false);

            if (fallbackCameraRoot != null)
            {
                fallbackCameraRoot.SetActive(true);
                if (!IsPortalPlaced)
                {
                    fallbackCameraRoot.transform.position = new Vector3(0f, DefaultEyeHeight, 0f);
                    gyroFloorY = 0f;
                }
            }
            if (fallbackBgCanvas != null) fallbackBgCanvas.SetActive(true);
            if (cameraFeedImage != null) cameraFeedImage.gameObject.SetActive(true);

            Input.gyro.enabled = true;
            Input.gyro.updateInterval = 1f / 60f;
            gyroCalibrated = false;
            StartWebCam();

            SetStatus("Gyro + Camera Active (3DoF)");
            OnModeChanged?.Invoke(currentMode);
        }

        /// <summary>Switches ARCore &lt;-&gt; Gyro. Returns false when the phone has no ARCore (stays in Gyro).</summary>
        public bool ToggleActiveMode()
        {
            if (!IsCameraSessionActive) return false;
            if (currentMode == TrackingMode.ARCore)
            {
                if (IsPortalPlaced) UnlockAndRepositionPortal();
                SwitchToFallbackMode();
                return true;
            }
            if (!ARCoreAvailable) return false;
            // Tracking spaces differ between ARCore and Gyro, so a placed door can't be carried across: re-place it.
            if (IsPortalPlaced) UnlockAndRepositionPortal();
            SwitchToARCoreMode();
            return true;
        }

        private void OnARCameraFrameReceived(ARCameraFrameEventArgs args)
        {
            hasReceivedARCoreFrame = true;
            arCoreFrameCount++;
            if (arCoreFrameCount == 1)
            {
                SetStatus($"ARCore Tracking ({ARSession.state})");
            }
        }

        private void SetStatus(string status)
        {
            DiagnosticStatus = status;
            OnDiagnosticStatusChanged?.Invoke(status);
            Debug.Log($"[ARModeManager] {status}");
        }

        private void StartWebCam()
        {
            lastCamW = -1;
            lastCamH = -1;
            lastCamRot = -1;

            if (webCamTexture == null)
            {
                WebCamDevice[] devices = WebCamTexture.devices;
                if (devices.Length > 0)
                {
                    string backCam = devices[0].name;
                    foreach (var d in devices)
                    {
                        if (!d.isFrontFacing)
                        {
                            backCam = d.name;
                            break;
                        }
                    }
                    webCamTexture = new WebCamTexture(backCam, 1920, 1080, 30);
                }
            }

            if (webCamTexture != null)
            {
                if (!webCamTexture.isPlaying)
                {
                    webCamTexture.Play();
                }
                if (cameraFeedImage != null)
                {
                    cameraFeedImage.texture = webCamTexture;
                    cameraFeedImage.color = Color.white;
                }
            }
        }

        private void StopWebCam()
        {
            if (webCamTexture != null && webCamTexture.isPlaying)
            {
                webCamTexture.Stop();
            }
        }

        /// <summary>
        /// True while the portal key (QR image target) has not been unlocked yet:
        /// no floor ring, no "+", no tap-to-place until the key is scanned and tapped.
        /// </summary>
        public bool PlacementLocked { get; set; }

        private void Update()
        {
            if (!IsCameraSessionActive) return;

            if (currentMode == TrackingMode.GyroFallback)
            {
                UpdateGyroCamera();
                UpdateWebCamOrientationAndAspect();
            }

            if (!IsPortalPlaced)
            {
                if (PlacementLocked)
                {
                    HideFloorReticle();
                }
                else
                {
                    UpdateFloorPlacementReticle();
                    HandleFloorTapToPlace();
                }
            }
        }

        private float dragYaw = 0f;
        private float dragPitch = 0f;

        private void UpdateGyroCamera()
        {
            // Phones with no gyroscope at all: drag with one finger to look around.
            if (!SystemInfo.supportsGyroscope && fallbackCamera != null)
            {
                if (Input.touchCount == 1 && Input.GetTouch(0).phase == TouchPhase.Moved)
                {
                    Vector2 d = Input.GetTouch(0).deltaPosition;
                    float k = 120f / Mathf.Max(1f, Screen.dpi > 0 ? Screen.dpi : 400f);
                    dragYaw += d.x * k * 0.5f;
                    dragPitch = Mathf.Clamp(dragPitch - d.y * k * 0.5f, -80f, 80f);
                }
                fallbackCamera.transform.localRotation = Quaternion.Euler(dragPitch, dragYaw, 0f);
                return;
            }

            if (Input.gyro.enabled && fallbackCamera != null)
            {
                Quaternion q = Input.gyro.attitude;
                if (q.x != 0f || q.y != 0f || q.z != 0f || q.w != 0f)
                {
                    Quaternion converted = new Quaternion(q.x, q.y, -q.z, -q.w);
                    Quaternion rawRot = Quaternion.Euler(90f, 0f, 0f) * converted;

                    if (!gyroCalibrated)
                    {
                        // Zero initial horizontal yaw so camera initially looks straight toward +Z
                        Vector3 euler = rawRot.eulerAngles;
                        gyroYawOffset = -euler.y;
                        gyroCalibrated = true;
                    }

                    Quaternion targetRot = Quaternion.Euler(0f, gyroYawOffset, 0f) * rawRot;
                    // Light smoothing removes sensor jitter; its ~40 ms lag roughly matches the camera video's own
                    // latency, so the door and the real floor move together while turning.
                    fallbackCamera.transform.localRotation = Quaternion.Slerp(
                        fallbackCamera.transform.localRotation,
                        targetRot,
                        1f - Mathf.Exp(-Time.deltaTime * 24f)
                    );
                }
            }
        }

        private void UpdateWebCamOrientationAndAspect()
        {
            if (cameraFeedImage == null || webCamTexture == null || !webCamTexture.isPlaying) return;

            int texW = webCamTexture.width;
            int texH = webCamTexture.height;
            if (texW <= 100 || texH <= 100) return;

            RectTransform parentRect = cameraFeedImage.transform.parent as RectTransform;
            if (parentRect == null) return;

            float parentW = parentRect.rect.width;
            float parentH = parentRect.rect.height;
            if (parentW <= 1f || parentH <= 1f) return;

            int rotAngle = webCamTexture.videoRotationAngle;
            bool mirrored = webCamTexture.videoVerticallyMirrored;

            if (texW == lastCamW && texH == lastCamH && rotAngle == lastCamRot &&
                mirrored == lastCamMirror && Mathf.Approximately(parentW, lastScreenW) && Mathf.Approximately(parentH, lastScreenH))
            {
                return;
            }

            lastCamW = texW;
            lastCamH = texH;
            lastCamRot = rotAngle;
            lastCamMirror = mirrored;
            lastScreenW = parentW;
            lastScreenH = parentH;

            RectTransform rt = cameraFeedImage.rectTransform;
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = Vector2.zero;
            rt.localEulerAngles = new Vector3(0f, 0f, -rotAngle);

            cameraFeedImage.uvRect = mirrored
                ? new Rect(0f, 1f, 1f, -1f)
                : new Rect(0f, 0f, 1f, 1f);

            bool isRotatedSideways = (rotAngle == 90 || rotAngle == 270);
            float visualTexW = isRotatedSideways ? texH : texW;
            float visualTexH = isRotatedSideways ? texW : texH;

            float scale = Mathf.Max(parentW / visualTexW, parentH / visualTexH);
            rt.sizeDelta = new Vector2(texW * scale, texH * scale);

            MatchVirtualCameraToPhoneCamera(isRotatedSideways, visualTexW, visualTexH, scale, parentW, parentH);

            SetStatus($"Gyro Camera: {texW}x{texH} (rot {rotAngle}°)");
        }

        // ------------------------------------------------------------ Gyro mode: lens matching
        // In Gyro mode the 3D world is drawn by a Unity camera on top of the phone's video. If the Unity
        // camera's field of view differs from the real lens, the door slides over the floor while you turn
        // (it moves faster or slower than the room). So we read the real lens from Android Camera2
        // (focal length + sensor size), account for how the video is cropped to fill the screen, and give
        // the Unity camera exactly the same vertical field of view.
        private float lensTanHalfLong = -1f;   // tan(half FOV) along the sensor's long side
        private float lensTanHalfShort = -1f;
        private bool lensQueried;

        private void QueryPhoneLens()
        {
            if (lensQueried) return;
            lensQueried = true;
            // Typical phone main camera (26 mm equivalent, 4:3 sensor): ~67 x 52 degrees.
            lensTanHalfLong = Mathf.Tan(67f * 0.5f * Mathf.Deg2Rad);
            lensTanHalfShort = Mathf.Tan(52f * 0.5f * Mathf.Deg2Rad);
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                string wantedId = null;
                if (webCamTexture != null)
                {
                    string digits = System.Text.RegularExpressions.Regex.Match(webCamTexture.deviceName ?? "", @"\d+").Value;
                    if (!string.IsNullOrEmpty(digits)) wantedId = digits;
                }
                using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
                using (var camMgr = activity.Call<AndroidJavaObject>("getSystemService", "camera"))
                using (var ccClass = new AndroidJavaClass("android.hardware.camera2.CameraCharacteristics"))
                {
                    string[] ids = camMgr.Call<string[]>("getCameraIdList");
                    var kFacing = ccClass.GetStatic<AndroidJavaObject>("LENS_FACING");
                    var kFocal = ccClass.GetStatic<AndroidJavaObject>("LENS_INFO_AVAILABLE_FOCAL_LENGTHS");
                    var kSize = ccClass.GetStatic<AndroidJavaObject>("SENSOR_INFO_PHYSICAL_SIZE");
                    foreach (string id in ids)
                    {
                        if (wantedId != null && id != wantedId) continue;
                        using (var ch = camMgr.Call<AndroidJavaObject>("getCameraCharacteristics", id))
                        {
                            using (var facingObj = ch.Call<AndroidJavaObject>("get", kFacing))
                            {
                                if (facingObj == null || facingObj.Call<int>("intValue") != 1) continue; // 1 = back
                            }
                            float[] focals;
                            using (var focalObj = ch.Call<AndroidJavaObject>("get", kFocal))
                                focals = AndroidJNIHelper.ConvertFromJNIArray<float[]>(focalObj.GetRawObject());
                            float sw, sh;
                            using (var sizeObj = ch.Call<AndroidJavaObject>("get", kSize))
                            {
                                sw = sizeObj.Call<float>("getWidth");
                                sh = sizeObj.Call<float>("getHeight");
                            }
                            if (focals != null && focals.Length > 0 && focals[0] > 0.1f && sw > 0.1f && sh > 0.1f)
                            {
                                float f = focals[0];
                                lensTanHalfLong = Mathf.Max(sw, sh) / (2f * f);
                                lensTanHalfShort = Mathf.Min(sw, sh) / (2f * f);
                                Debug.Log($"[ARModeManager] Lens camera {id}: f={f:F2}mm sensor={sw:F2}x{sh:F2}mm -> " +
                                          $"{2f * Mathf.Atan(lensTanHalfLong) * Mathf.Rad2Deg:F1} x {2f * Mathf.Atan(lensTanHalfShort) * Mathf.Rad2Deg:F1} deg");
                                break;
                            }
                        }
                        if (wantedId != null) break;
                    }
                }
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning($"[ARModeManager] Lens query failed, using typical FOV: {ex.Message}");
            }
#endif
        }

        private void MatchVirtualCameraToPhoneCamera(bool sideways, float visualTexW, float visualTexH, float scale, float parentW, float parentH)
        {
            if (fallbackCamera == null) return;
            QueryPhoneLens();
            float texAspect = Mathf.Max(visualTexW, visualTexH) / Mathf.Max(1f, Mathf.Min(visualTexW, visualTexH));
            // The video stream keeps the full sensor width; a 16:9 stream from a 4:3 sensor crops the short side.
            float tanLong = lensTanHalfLong;
            float tanShort = Mathf.Min(lensTanHalfShort, tanLong / texAspect);
            if (lensTanHalfShort <= 0f) tanShort = tanLong / texAspect;
            // Which lens axis is vertical on screen? Long side when the video is shown rotated (portrait app).
            bool longIsVertical = visualTexH >= visualTexW;
            float tanVFull = longIsVertical ? tanLong : tanShort;
            // Only the part of the scaled video that fits on screen is visible.
            float visibleFrac = Mathf.Clamp01(parentH / (visualTexH * scale));
            float vfov = 2f * Mathf.Atan(tanVFull * visibleFrac) * Mathf.Rad2Deg;
            if (vfov > 20f && vfov < 120f)
            {
                fallbackCamera.fieldOfView = vfov;
                Debug.Log($"[ARModeManager] Gyro camera FOV matched to lens: {vfov:F1} deg (visible {visibleFrac:F2})");
            }
        }

        private void UpdateFloorPlacementReticle()
        {
            Camera cam = ActiveCamera;
            if (cam == null) return;

            Vector2 screenCenter = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
            bool foundRealFloor = false;
            lastHitPlane = null;

            Vector3 camForwardFlat = cam.transform.forward;
            camForwardFlat.y = 0f;
            if (camForwardFlat.sqrMagnitude < 0.0001f) camForwardFlat = Vector3.forward;
            camForwardFlat.Normalize();

            if (currentMode == TrackingMode.ARCore && raycastManager != null && raycastManager.enabled)
            {
                if (raycastManager.Raycast(screenCenter, raycastHits, TrackableType.PlaneWithinPolygon | TrackableType.PlaneEstimated))
                {
                    foreach (var hit in raycastHits)
                    {
                        // Accept horizontal floor surfaces only
                        if (Vector3.Dot(hit.pose.up, Vector3.up) > 0.7f)
                        {
                            reticlePos = hit.pose.position;
                            Vector3 dirFromCam = reticlePos - cam.transform.position;
                            dirFromCam.y = 0f;
                            if (dirFromCam.sqrMagnitude > 0.01f)
                            {
                                reticleRot = Quaternion.LookRotation(dirFromCam.normalized, Vector3.up);
                            }
                            else
                            {
                                reticleRot = Quaternion.LookRotation(camForwardFlat, Vector3.up);
                            }
                            lastHitPlane = hit.trackable as ARPlane;
                            foundRealFloor = true;
                            break;
                        }
                    }
                }

                if (!foundRealFloor)
                {
                    // Aim smoothly onto estimated horizontal room floor ahead until ARCore locks floor mesh
                    reticlePos = ComputeFloorIntersection(cam, cam.transform.position.y - DefaultEyeHeight);
                    reticleRot = Quaternion.LookRotation(camForwardFlat, Vector3.up);
                }
            }
            else
            {
                // Gyro Fallback: Intersect camera center ray with fixed y = gyroFloorY world floor plane!
                reticlePos = ComputeFloorIntersection(cam, gyroFloorY);
                reticleRot = Quaternion.LookRotation(camForwardFlat, Vector3.up);
                foundRealFloor = true;
            }

            HasRealFloorPlaneHit = foundRealFloor;

            if (floorReticleObject != null)
            {
                if (!floorReticleObject.activeSelf) floorReticleObject.SetActive(true);
                floorReticleObject.transform.position = Vector3.Lerp(
                    floorReticleObject.transform.position,
                    reticlePos,
                    Mathf.Clamp01(Time.deltaTime * 18f)
                );
                floorReticleObject.transform.rotation = reticleRot;
                UpdateReticleColor(foundRealFloor);
            }

            string hint = currentMode == TrackingMode.ARCore
                ? (foundRealFloor ? "FLOOR DETECTED! Tap screen or LOCK DOOR ON FLOOR" : "Scanning floor... move phone slowly (or tap to place)")
                : "Aim ring on floor spot & tap LOCK DOOR ON FLOOR";

            if (hint != PlacementHint)
            {
                PlacementHint = hint;
                OnPlacementHintChanged?.Invoke(hint, foundRealFloor);
            }
        }

        private Vector3 ComputeFloorIntersection(Camera cam, float floorY)
        {
            Ray ray = cam.ViewportPointToRay(new Vector3(0.5f, 0.45f, 0f));
            Vector3 flatDir = ray.direction;
            flatDir.y = 0f;
            if (flatDir.sqrMagnitude < 0.0001f) flatDir = Vector3.forward;
            flatDir.Normalize();

            float dist = 3.2f;
            if (ray.direction.y < -0.06f && ray.origin.y > floorY)
            {
                dist = (floorY - ray.origin.y) / ray.direction.y;
                dist = Mathf.Clamp(dist, 1.8f, 6.0f);
            }

            return new Vector3(ray.origin.x + flatDir.x * dist, floorY, ray.origin.z + flatDir.z * dist);
        }

        private void UpdateReticleColor(bool ready)
        {
            if (floorReticleObject == null) return;
            Color targetColor = ready ? new Color(0.15f, 0.95f, 0.72f, 0.92f) : new Color(1.0f, 0.78f, 0.18f, 0.85f);
            foreach (var r in floorReticleObject.GetComponentsInChildren<Renderer>(true))
            {
                if (r != null && r.material != null && !r.name.Contains("GhostDoor"))
                {
                    r.material.color = targetColor;
                }
            }
        }

        private void HandleFloorTapToPlace()
        {
            #if UNITY_EDITOR
            if (Input.GetMouseButtonDown(0))
            {
                if (UnityEngine.EventSystems.EventSystem.current == null ||
                    !UnityEngine.EventSystems.EventSystem.current.IsPointerOverGameObject())
                {
                    TryRayOrReticlePlace(Input.mousePosition);
                }
            }
            #else
            if (Input.touchCount > 0 && Input.GetTouch(0).phase == TouchPhase.Began)
            {
                if (UnityEngine.EventSystems.EventSystem.current == null ||
                    !UnityEngine.EventSystems.EventSystem.current.IsPointerOverGameObject(Input.GetTouch(0).fingerId))
                {
                    TryRayOrReticlePlace(Input.GetTouch(0).position);
                }
            }
            #endif
        }

        private void TryRayOrReticlePlace(Vector2 screenPoint)
        {
            if (currentMode == TrackingMode.ARCore && raycastManager != null && raycastManager.enabled)
            {
                if (raycastManager.Raycast(screenPoint, raycastHits, TrackableType.PlaneWithinPolygon))
                {
                    foreach (var hit in raycastHits)
                    {
                        if (Vector3.Dot(hit.pose.up, Vector3.up) > 0.7f)
                        {
                            Camera cam = ActiveCamera;
                            Vector3 dirFromCam = hit.pose.position - (cam != null ? cam.transform.position : Vector3.zero);
                            dirFromCam.y = 0f;
                            Quaternion rot = dirFromCam.sqrMagnitude > 0.01f
                                ? Quaternion.LookRotation(dirFromCam.normalized, Vector3.up)
                                : reticleRot;

                            lastHitPlane = hit.trackable as ARPlane;
                            LockPortalAt(hit.pose.position, rot, lastHitPlane);
                            return;
                        }
                    }
                }
            }

            // Otherwise lock right at the current aimed floor reticle!
            LockPortalAtReticle();
        }

        public void LockPortalAtReticle()
        {
            if (PlacementLocked || portalPrefab == null || spawnedPortalInstance != null) return;
            LockPortalAt(reticlePos, reticleRot, lastHitPlane);
        }

        private void LockPortalAt(Vector3 floorPosition, Quaternion floorRotation, ARPlane hitPlane)
        {
            if (portalPrefab == null || spawnedPortalInstance != null) return;

            Transform parentTransform = null;

            // Attach rigid ARCore world Anchor when placed in ARCore mode
            if (currentMode == TrackingMode.ARCore && anchorManager != null && anchorManager.enabled)
            {
                Pose targetPose = new Pose(floorPosition, floorRotation);
                if (hitPlane != null)
                {
                    currentAnchor = anchorManager.AttachAnchor(hitPlane, targetPose);
                }
                if (currentAnchor != null)
                {
                    parentTransform = currentAnchor.transform;
                }
                else
                {
                    anchorHolderObj = new GameObject("ARPortalAnchor");
                    anchorHolderObj.transform.SetPositionAndRotation(floorPosition, floorRotation);
                    currentAnchor = anchorHolderObj.AddComponent<ARAnchor>();
                    parentTransform = anchorHolderObj.transform;
                }
            }

            GameObject portalObj;
            if (parentTransform != null)
            {
                portalObj = Instantiate(portalPrefab, parentTransform, false);
                portalObj.transform.localPosition = Vector3.zero;
                portalObj.transform.localRotation = Quaternion.identity;
            }
            else
            {
                portalObj = Instantiate(portalPrefab, floorPosition, floorRotation);
            }

            spawnedPortalInstance = portalObj.transform;
            HideFloorReticle();
            SetPlaneVisualsVisible(false);

            OnPortalPlacedStatusChanged?.Invoke(true);
            SetStatus(currentAnchor != null ? "Portal Anchored Fixed on Floor!" : "Portal Locked on Floor!");
        }

        public void UnlockAndRepositionPortal()
        {
            CleanupPlacedPortal();
            SetPlaneVisualsVisible(true);
            if (floorReticleObject != null) floorReticleObject.SetActive(true);
            OnPortalPlacedStatusChanged?.Invoke(false);
            SetStatus("Aim reticle at floor to reposition door");
        }

        private void CleanupPlacedPortal()
        {
            if (spawnedPortalInstance != null)
            {
                // Keep the loaded world alive (it lives under the portal) so "Move door" doesn't lose it
                var pc = spawnedPortalInstance.GetComponentInChildren<PortalController>(true);
                if (pc != null) pc.DetachWorld();
                Destroy(spawnedPortalInstance.gameObject);
                spawnedPortalInstance = null;
            }
            if (currentAnchor != null)
            {
                if (anchorManager != null) anchorManager.TryRemoveAnchor(currentAnchor);
                Destroy(currentAnchor.gameObject);
                currentAnchor = null;
                anchorHolderObj = null;
            }
            else if (anchorHolderObj != null)
            {
                Destroy(anchorHolderObj);
                anchorHolderObj = null;
            }
        }

        private void HideFloorReticle()
        {
            if (floorReticleObject != null)
            {
                floorReticleObject.SetActive(false);
            }
        }

        private void SetPlaneVisualsVisible(bool visible)
        {
            if (planeManager != null)
            {
                foreach (var plane in planeManager.trackables)
                {
                    plane.gameObject.SetActive(visible);
                }
            }
        }

        private void OnDestroy()
        {
            if (arCameraManager != null)
            {
                arCameraManager.frameReceived -= OnARCameraFrameReceived;
            }
            StopWebCam();
        }
    }
}
