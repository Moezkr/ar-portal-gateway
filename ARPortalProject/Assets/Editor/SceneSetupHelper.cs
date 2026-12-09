#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SpatialTracking;
using UnityEngine.UI;
using UnityEngine.XR.ARFoundation;

namespace ARPortal.Editor
{
    public class SceneSetupHelper
    {
        private const string ScenePath = "Assets/_App/Scenes/MainARPortal.unity";
        private const int BackgroundUILayer = 31;

        [MenuItem("AR Portal/Setup & Generate Complete Scene")]
        public static void GenerateCompleteScene()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            EnsureAlwaysIncludedShaders();
            XRConfigurator.ConfigureXRLoaders();

            // 1. Directional Light
            GameObject lightObj = new GameObject("Directional Light");
            Light light = lightObj.AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.25f;
            light.color = new Color(1.0f, 0.97f, 0.90f);
            lightObj.transform.rotation = Quaternion.Euler(50f, -30f, 0f);

            // 2. Start Menu Background Camera (renders sleek midnight backdrop with ZERO webcam/AR overhead!)
            GameObject menuCamObj = new GameObject("StartMenuBgCamera");
            Camera menuCam = menuCamObj.AddComponent<Camera>();
            menuCam.clearFlags = CameraClearFlags.SolidColor;
            menuCam.backgroundColor = new Color(0.03f, 0.045f, 0.085f);
            menuCam.cullingMask = 0;
            menuCam.depth = -20;

            // 3. XR Origin -> Camera Offset -> AR Camera + ARAnchorManager
            GameObject xrOriginObj = new GameObject("XR Origin");
            var xrOrigin = xrOriginObj.AddComponent<Unity.XR.CoreUtils.XROrigin>();
            var planeManager = xrOriginObj.AddComponent<ARPlaneManager>();
            var raycastManager = xrOriginObj.AddComponent<ARRaycastManager>();
            var anchorManager = xrOriginObj.AddComponent<ARAnchorManager>();

            GameObject cameraOffsetObj = new GameObject("Camera Offset");
            cameraOffsetObj.transform.SetParent(xrOriginObj.transform, false);
            xrOrigin.CameraFloorOffsetObject = cameraOffsetObj;
            xrOrigin.RequestedTrackingOriginMode = Unity.XR.CoreUtils.XROrigin.TrackingOriginMode.Device;

            GameObject cameraObj = new GameObject("AR Camera");
            cameraObj.transform.SetParent(cameraOffsetObj.transform, false);
            Camera arCam = cameraObj.AddComponent<Camera>();
            arCam.tag = "MainCamera";
            arCam.clearFlags = CameraClearFlags.SolidColor;
            arCam.backgroundColor = Color.black;
            arCam.nearClipPlane = 0.05f;
            arCam.farClipPlane = 200f;
            arCam.cullingMask = ~(1 << BackgroundUILayer);

            cameraObj.AddComponent<AudioListener>();
            var arCamMgr = cameraObj.AddComponent<ARCameraManager>();
            cameraObj.AddComponent<ARCameraBackground>();

            var poseDriver = cameraObj.AddComponent<TrackedPoseDriver>();
            poseDriver.SetPoseSource(TrackedPoseDriver.DeviceType.GenericXRDevice, TrackedPoseDriver.TrackedPose.ColorCamera);
            poseDriver.trackingType = TrackedPoseDriver.TrackingType.RotationAndPosition;
            poseDriver.updateType = TrackedPoseDriver.UpdateType.UpdateAndBeforeRender;

            xrOrigin.Camera = arCam;
            planeManager.planePrefab = CreateARPlanePrefab();

            // Disabled at startup so camera stays OFF during Start Menu
            cameraObj.SetActive(false);
            planeManager.enabled = false;
            raycastManager.enabled = false;
            anchorManager.enabled = false;

            // 4. AR Session (disabled until user enters camera mode)
            GameObject sessionObj = new GameObject("AR Session");
            var arSession = sessionObj.AddComponent<ARSession>();
            arSession.attemptUpdate = false;
            arSession.enabled = false;
            sessionObj.AddComponent<ARInputManager>();

            // 5. Fallback Camera System (Gyro + Dedicated Layer 31 Background Camera)
            GameObject fallbackRoot = new GameObject("Fallback Camera Root");
            fallbackRoot.transform.position = new Vector3(0f, 1.50f, 0f);

            GameObject fallbackCamObj = new GameObject("Fallback Camera");
            fallbackCamObj.transform.SetParent(fallbackRoot.transform, false);
            Camera fallbackCam = fallbackCamObj.AddComponent<Camera>();
            fallbackCam.tag = "MainCamera";
            fallbackCam.clearFlags = CameraClearFlags.Depth;
            fallbackCam.depth = 0;
            fallbackCam.fieldOfView = 60f;
            fallbackCam.nearClipPlane = 0.05f;
            fallbackCam.farClipPlane = 200f;
            fallbackCam.cullingMask = ~(1 << BackgroundUILayer);

            GameObject bgCamObj = new GameObject("FallbackBgCamera");
            bgCamObj.transform.SetParent(fallbackRoot.transform, false);
            Camera fallbackBgCam = bgCamObj.AddComponent<Camera>();
            fallbackBgCam.clearFlags = CameraClearFlags.SolidColor;
            fallbackBgCam.backgroundColor = Color.black;
            fallbackBgCam.depth = -10;
            fallbackBgCam.orthographic = true;
            fallbackBgCam.cullingMask = 1 << BackgroundUILayer;

            GameObject bgCanvasObj = new GameObject("FallbackBgCanvas");
            bgCanvasObj.transform.SetParent(fallbackRoot.transform, false);
            bgCanvasObj.layer = BackgroundUILayer;
            Canvas bgCanvas = bgCanvasObj.AddComponent<Canvas>();
            bgCanvas.renderMode = RenderMode.ScreenSpaceCamera;
            bgCanvas.worldCamera = fallbackBgCam;
            bgCanvas.planeDistance = 5f;
            bgCanvas.sortingOrder = -100;
            bgCanvasObj.AddComponent<CanvasScaler>();

            GameObject camBgObj = new GameObject("WebCamBackground", typeof(RectTransform));
            camBgObj.transform.SetParent(bgCanvasObj.transform, false);
            camBgObj.layer = BackgroundUILayer;
            RawImage webcamBg = camBgObj.AddComponent<RawImage>();
            webcamBg.color = Color.white;
            RectTransform camBgRect = camBgObj.GetComponent<RectTransform>();
            camBgRect.anchorMin = new Vector2(0.5f, 0.5f);
            camBgRect.anchorMax = new Vector2(0.5f, 0.5f);
            camBgRect.pivot = new Vector2(0.5f, 0.5f);
            camBgRect.anchoredPosition = Vector2.zero;
            camBgRect.sizeDelta = new Vector2(1080f, 1920f);

            fallbackRoot.SetActive(false);

            // 6. Floor Placement Reticle (3D Ring + Ghost Arch resting flat on floor)
            GameObject floorReticle = CreateFloorReticleObject();
            floorReticle.SetActive(false);

            // 7. Locomotion Controller
            GameObject locomotionObj = new GameObject("Locomotion Controller");
            var locomotion = locomotionObj.AddComponent<LocomotionController>();
            SerializedObject locSo = new SerializedObject(locomotion);
            locSo.FindProperty("arTrackingOrigin").objectReferenceValue = xrOriginObj.transform;
            locSo.FindProperty("fallbackTrackingOrigin").objectReferenceValue = fallbackRoot.transform;
            locSo.ApplyModifiedProperties();

            // 8. Download Manager
            GameObject downloadMgrObj = new GameObject("Environment Download Manager");
            downloadMgrObj.AddComponent<EnvironmentDownloadManager>();

            // 9. Portal Prefab
            GameObject portalPrefab = CreatePortalHierarchy();

            // 10. Start Menu + Placement HUD + Experience HUD
            CreateUIHierarchy();

            // 11. ARModeManager
            GameObject modeMgrObj = new GameObject("AR Mode Manager");
            var modeManager = modeMgrObj.AddComponent<ARModeManager>();

            SerializedObject so = new SerializedObject(modeManager);
            so.FindProperty("startMenuBgCamera").objectReferenceValue = menuCamObj;
            so.FindProperty("arSession").objectReferenceValue = arSession;
            so.FindProperty("planeManager").objectReferenceValue = planeManager;
            so.FindProperty("raycastManager").objectReferenceValue = raycastManager;
            so.FindProperty("anchorManager").objectReferenceValue = anchorManager;
            so.FindProperty("arCameraManager").objectReferenceValue = arCamMgr;
            so.FindProperty("arCamera").objectReferenceValue = cameraObj;
            so.FindProperty("arCameraComponent").objectReferenceValue = arCam;
            so.FindProperty("fallbackCameraRoot").objectReferenceValue = fallbackRoot;
            so.FindProperty("fallbackCamera").objectReferenceValue = fallbackCam;
            so.FindProperty("fallbackBgCanvas").objectReferenceValue = bgCanvasObj;
            so.FindProperty("cameraFeedImage").objectReferenceValue = webcamBg;
            so.FindProperty("portalPrefab").objectReferenceValue = portalPrefab;
            so.FindProperty("floorReticleObject").objectReferenceValue = floorReticle;
            so.ApplyModifiedProperties();

            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorBuildSettings.scenes = new EditorBuildSettingsScene[]
            {
                new EditorBuildSettingsScene(ScenePath, true)
            };

            AssetDatabase.SaveAssets();
            Debug.Log($"[SceneSetupHelper] Scene successfully generated at {ScenePath}!");
        }

        private static void EnsureAlwaysIncludedShaders()
        {
            var graphicsSettings = AssetDatabase.LoadAssetAtPath<GraphicsSettings>("ProjectSettings/GraphicsSettings.asset");
            if (graphicsSettings == null) return;

            SerializedObject gSo = new SerializedObject(graphicsSettings);
            SerializedProperty prop = gSo.FindProperty("m_AlwaysIncludedShaders");
            if (prop == null || !prop.isArray) return;

            string[] requiredShaders = { "ARPortal/PortalMaskWriter", "ARPortal/PortalStencilStandard" };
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

        private static GameObject CreateARPlanePrefab()
        {
            if (!System.IO.Directory.Exists("Assets/_App/Materials")) System.IO.Directory.CreateDirectory("Assets/_App/Materials");
            if (!System.IO.Directory.Exists("Assets/_App/Prefabs")) System.IO.Directory.CreateDirectory("Assets/_App/Prefabs");

            GameObject planeObj = new GameObject("ARFloorPlane");
            planeObj.AddComponent<ARPlane>();
            planeObj.AddComponent<ARPlaneMeshVisualizer>();
            planeObj.AddComponent<MeshFilter>();
            var mr = planeObj.AddComponent<MeshRenderer>();
            planeObj.AddComponent<MeshCollider>();

            Material mat = new Material(Shader.Find("Unlit/Color") ?? Shader.Find("Standard"));
            mat.color = new Color(0.15f, 0.80f, 1.0f, 0.30f);
            AssetDatabase.CreateAsset(mat, "Assets/_App/Materials/ARFloorPlaneMat.mat");
            mr.sharedMaterial = mat;

            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(planeObj, "Assets/_App/Prefabs/ARFloorPlane.prefab");
            GameObject.DestroyImmediate(planeObj);
            return prefab;
        }

        private static GameObject CreateFloorReticleObject()
        {
            GameObject reticle = new GameObject("PlacementReticle_Floor");

            Material ringMat = new Material(Shader.Find("Unlit/Color") ?? Shader.Find("Standard"));
            ringMat.color = new Color(0.15f, 0.95f, 0.72f);
            AssetDatabase.CreateAsset(ringMat, "Assets/_App/Materials/FloorReticleMat.mat");

            Material ghostMat = new Material(Shader.Find("Unlit/Color") ?? Shader.Find("Standard"));
            ghostMat.color = new Color(0.20f, 0.85f, 1.0f, 0.55f);
            AssetDatabase.CreateAsset(ghostMat, "Assets/_App/Materials/FloorReticleGhostMat.mat");

            // Rectangular floor footprint pad bars so it sits visibly flat on y=0.015
            CreateReticleBar(reticle.transform, "FootFront", new Vector3(0f, 0.015f, -0.45f), new Vector3(1.50f, 0.02f, 0.07f), ringMat);
            CreateReticleBar(reticle.transform, "FootBack", new Vector3(0f, 0.015f, 0.45f), new Vector3(1.50f, 0.02f, 0.07f), ringMat);
            CreateReticleBar(reticle.transform, "FootLeft", new Vector3(-0.72f, 0.015f, 0f), new Vector3(0.07f, 0.02f, 0.90f), ringMat);
            CreateReticleBar(reticle.transform, "FootRight", new Vector3(0.72f, 0.015f, 0f), new Vector3(0.07f, 0.02f, 0.90f), ringMat);
            CreateReticleBar(reticle.transform, "CenterCrossH", new Vector3(0f, 0.015f, 0f), new Vector3(0.50f, 0.02f, 0.04f), ringMat);
            CreateReticleBar(reticle.transform, "CenterCrossV", new Vector3(0f, 0.015f, 0f), new Vector3(0.04f, 0.02f, 0.50f), ringMat);

            // Upright Ghost Door Outline anchored at feet on y=0
            CreateReticleBar(reticle.transform, "GhostDoorL", new Vector3(-0.67f, 1.15f, 0f), new Vector3(0.06f, 2.30f, 0.06f), ghostMat);
            CreateReticleBar(reticle.transform, "GhostDoorR", new Vector3(0.67f, 1.15f, 0f), new Vector3(0.06f, 2.30f, 0.06f), ghostMat);
            CreateReticleBar(reticle.transform, "GhostDoorTop", new Vector3(0f, 2.30f, 0f), new Vector3(1.40f, 0.06f, 0.06f), ghostMat);

            return reticle;
        }

        private static void CreateReticleBar(Transform parent, string name, Vector3 pos, Vector3 scale, Material mat)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = scale;
            go.GetComponent<MeshRenderer>().sharedMaterial = mat;
        }

        private static GameObject CreatePortalHierarchy()
        {
            GameObject portal = new GameObject("Portal_Gateway");
            var portalCtrl = portal.AddComponent<PortalController>();
            portal.AddComponent<AudioSource>();

            // Doorway feet rest directly on y=0 (center at y=1.1m above floor)
            GameObject doorway = new GameObject("Doorway");
            doorway.transform.SetParent(portal.transform, false);
            doorway.transform.localPosition = new Vector3(0f, 1.1f, 0f);

            GameObject frame = new GameObject("FrameMesh");
            frame.transform.SetParent(doorway.transform, false);
            CreateFramePillars(frame);

            Shader maskShader = Shader.Find("ARPortal/PortalMaskWriter");
            Material maskMat = new Material(maskShader);
            maskMat.SetInt("_StencilRef", 1);
            AssetDatabase.CreateAsset(maskMat, "Assets/_App/Materials/PortalMaskWriterMat.mat");

            GameObject maskQuad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            maskQuad.name = "StencilMask_Outside";
            GameObject.DestroyImmediate(maskQuad.GetComponent<Collider>());
            maskQuad.transform.SetParent(doorway.transform, false);
            maskQuad.transform.localPosition = Vector3.zero;
            maskQuad.transform.localRotation = Quaternion.identity;
            maskQuad.transform.localScale = new Vector3(1.22f, 2.22f, 1.0f);
            maskQuad.GetComponent<MeshRenderer>().sharedMaterial = maskMat;

            GameObject windowQuad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            windowQuad.name = "RealityWindow_Inside";
            GameObject.DestroyImmediate(windowQuad.GetComponent<Collider>());
            windowQuad.transform.SetParent(doorway.transform, false);
            windowQuad.transform.localPosition = Vector3.zero;
            windowQuad.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            windowQuad.transform.localScale = new Vector3(1.22f, 2.22f, 1.0f);
            windowQuad.GetComponent<MeshRenderer>().sharedMaterial = maskMat;
            windowQuad.SetActive(false);

            // VirtualWorld_Root (populated dynamically by BuiltinEnvironmentFactory or HD downloaded AssetBundle)
            GameObject worldRoot = new GameObject("VirtualWorld_Root");
            worldRoot.transform.SetParent(portal.transform, false);
            worldRoot.transform.localPosition = Vector3.zero;

            SerializedObject so = new SerializedObject(portalCtrl);
            so.FindProperty("portalDoorway").objectReferenceValue = doorway.transform;
            so.FindProperty("portalFrameMesh").objectReferenceValue = frame;
            so.FindProperty("maskQuadOutside").objectReferenceValue = maskQuad;
            so.FindProperty("windowQuadInside").objectReferenceValue = windowQuad;
            so.FindProperty("virtualWorldRoot").objectReferenceValue = worldRoot.transform;
            so.ApplyModifiedProperties();

            string prefabPath = "Assets/_App/Prefabs/Portal_Gateway.prefab";
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(portal, prefabPath);
            GameObject.DestroyImmediate(portal);

            return prefab;
        }

        private static void CreateFramePillars(GameObject parent)
        {
            Material frameMat = new Material(Shader.Find("Standard") ?? Shader.Find("Diffuse"));
            frameMat.color = new Color(0.14f, 0.18f, 0.28f);
            AssetDatabase.CreateAsset(frameMat, "Assets/_App/Materials/PortalFrameMat.mat");

            Material trimMat = new Material(Shader.Find("Unlit/Color") ?? Shader.Find("Standard"));
            trimMat.color = new Color(0.18f, 0.85f, 1.0f);
            AssetDatabase.CreateAsset(trimMat, "Assets/_App/Materials/PortalTrimMat.mat");

            CreateReticleBar(parent.transform, "LeftPillar", new Vector3(-0.68f, 0f, 0f), new Vector3(0.14f, 2.36f, 0.18f), frameMat);
            CreateReticleBar(parent.transform, "RightPillar", new Vector3(0.68f, 0f, 0f), new Vector3(0.14f, 2.36f, 0.18f), frameMat);
            CreateReticleBar(parent.transform, "TopLintel", new Vector3(0f, 1.15f, 0f), new Vector3(1.52f, 0.18f, 0.22f), frameMat);
            // Threshold base bar resting squarely on floor (localY = -1.07 -> world y = 0.03m)
            CreateReticleBar(parent.transform, "ThresholdBase", new Vector3(0f, -1.07f, 0f), new Vector3(1.52f, 0.06f, 0.26f), trimMat);
            CreateReticleBar(parent.transform, "TopTrimGlow", new Vector3(0f, 1.05f, 0f), new Vector3(1.26f, 0.04f, 0.23f), trimMat);
        }

        private static GameObject CreateUIHierarchy()
        {
            GameObject canvasObj = new GameObject("Canvas");
            Canvas canvas = canvasObj.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 10;

            CanvasScaler scaler = canvasObj.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1080f, 1920f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;
            canvasObj.AddComponent<GraphicRaycaster>();

            if (Object.FindAnyObjectByType<UnityEngine.EventSystems.EventSystem>() == null)
            {
                GameObject es = new GameObject("EventSystem");
                es.AddComponent<UnityEngine.EventSystems.EventSystem>();
                es.AddComponent<UnityEngine.EventSystems.StandaloneInputModule>();
            }

            GameObject menuRoot = new GameObject("CarouselMenuUI", typeof(RectTransform));
            menuRoot.transform.SetParent(canvasObj.transform, false);
            StretchFull(menuRoot.GetComponent<RectTransform>());
            CarouselMenuUI menuUI = menuRoot.AddComponent<CarouselMenuUI>();

            // ==================== 1. START MENU PANEL (Camera Off!) ====================
            GameObject startPanel = new GameObject("StartMenuPanel", typeof(RectTransform));
            startPanel.transform.SetParent(menuRoot.transform, false);
            StretchFull(startPanel.GetComponent<RectTransform>());
            Image startBg = startPanel.AddComponent<Image>();
            startBg.color = new Color(0.035f, 0.05f, 0.095f, 1f);

            // Top Header Block
            CreateAnchoredText(startPanel.transform, "BrandTitle", "DIMENSION GATEWAY", 48, FontStyle.Bold, new Color(0.25f, 0.85f, 1f), new Vector2(0.05f, 0.92f), new Vector2(0.95f, 0.975f));
            CreateAnchoredText(startPanel.transform, "BrandSub", "Select a World Map to Open in Your Room", 24, FontStyle.Normal, new Color(0.72f, 0.78f, 0.90f), new Vector2(0.05f, 0.885f), new Vector2(0.95f, 0.92f));

            Button prefBtn = CreateAnchoredButton(startPanel.transform, "TrackingPrefBtn", "Camera Tracking: Auto (ARCore -> Gyro)  (Tap to switch)", 22, new Color(0.11f, 0.16f, 0.27f, 1f), new Vector2(0.06f, 0.835f), new Vector2(0.94f, 0.880f), out Text prefTxt);

            // Scrollable World Cards List (y: 0.165 - 0.825)
            GameObject scrollObj = new GameObject("MapsScrollView", typeof(RectTransform));
            scrollObj.transform.SetParent(startPanel.transform, false);
            RectTransform scrollRt = scrollObj.GetComponent<RectTransform>();
            scrollRt.anchorMin = new Vector2(0.04f, 0.165f);
            scrollRt.anchorMax = new Vector2(0.96f, 0.825f);
            scrollRt.offsetMin = Vector2.zero;
            scrollRt.offsetMax = Vector2.zero;
            ScrollRect scrollRect = scrollObj.AddComponent<ScrollRect>();
            scrollRect.horizontal = false;
            scrollRect.vertical = true;
            scrollRect.scrollSensitivity = 25f;

            GameObject viewportObj = new GameObject("Viewport", typeof(RectTransform));
            viewportObj.transform.SetParent(scrollObj.transform, false);
            StretchFull(viewportObj.GetComponent<RectTransform>());
            viewportObj.AddComponent<RectMask2D>();
            scrollRect.viewport = viewportObj.GetComponent<RectTransform>();

            GameObject contentObj = new GameObject("Content", typeof(RectTransform));
            contentObj.transform.SetParent(viewportObj.transform, false);
            RectTransform contentRt = contentObj.GetComponent<RectTransform>();
            contentRt.anchorMin = new Vector2(0f, 1f);
            contentRt.anchorMax = new Vector2(1f, 1f);
            contentRt.pivot = new Vector2(0.5f, 1f);
            contentRt.anchoredPosition = Vector2.zero;
            contentRt.sizeDelta = new Vector2(0f, 0f);
            var vlg = contentObj.AddComponent<VerticalLayoutGroup>();
            vlg.spacing = 24f;
            vlg.padding = new RectOffset(8, 8, 12, 24);
            vlg.childControlWidth = true;
            vlg.childControlHeight = false;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;
            var csf = contentObj.AddComponent<ContentSizeFitter>();
            csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            scrollRect.content = contentRt;

            // Environment Card Template inside Content
            EnvironmentCardUI cardTemplate = CreateCardTemplate(contentObj.transform);

            // Bottom Launch Bar (y: 0.055 - 0.155)
            GameObject launchBar = new GameObject("BottomLaunchBar", typeof(RectTransform));
            launchBar.transform.SetParent(startPanel.transform, false);
            Image lbBg = launchBar.AddComponent<Image>();
            lbBg.color = new Color(0.06f, 0.09f, 0.16f, 0.98f);
            RectTransform lbRt = launchBar.GetComponent<RectTransform>();
            lbRt.anchorMin = new Vector2(0.04f, 0.052f);
            lbRt.anchorMax = new Vector2(0.96f, 0.155f);
            lbRt.offsetMin = Vector2.zero;
            lbRt.offsetMax = Vector2.zero;

            Text selSummaryTxt = CreateAnchoredText(launchBar.transform, "SelectedSummary", "Selected: Fantasy Adventure", 22, FontStyle.Bold, new Color(0.75f, 0.90f, 1f), new Vector2(0.04f, 0.62f), new Vector2(0.96f, 0.95f));
            Button launchBtn = CreateAnchoredButton(launchBar.transform, "LaunchSelectedBtn", "OPEN CAMERA & PLACE PORTAL", 28, new Color(0.10f, 0.62f, 0.96f), new Vector2(0.04f, 0.08f), new Vector2(0.96f, 0.58f), out Text launchBtnTxt);

            // ==================== 2. PLACEMENT HUD (Camera ON, Before Lock) ====================
            GameObject placeHud = new GameObject("PlacementHUD", typeof(RectTransform));
            placeHud.transform.SetParent(menuRoot.transform, false);
            StretchFull(placeHud.GetComponent<RectTransform>());
            placeHud.SetActive(false);

            GameObject placeTopBar = new GameObject("PlaceTopPanel", typeof(RectTransform));
            placeTopBar.transform.SetParent(placeHud.transform, false);
            Image ptBg = placeTopBar.AddComponent<Image>();
            ptBg.color = new Color(0.04f, 0.06f, 0.11f, 0.86f);
            RectTransform ptRt = placeTopBar.GetComponent<RectTransform>();
            ptRt.anchorMin = new Vector2(0.04f, 0.80f);
            ptRt.anchorMax = new Vector2(0.96f, 0.965f);
            ptRt.offsetMin = Vector2.zero;
            ptRt.offsetMax = Vector2.zero;

            // Status Dot + Step Title
            GameObject dotObj = new GameObject("FloorReadyDot", typeof(RectTransform));
            dotObj.transform.SetParent(placeTopBar.transform, false);
            Image statusDot = dotObj.AddComponent<Image>();
            statusDot.color = new Color(1.0f, 0.78f, 0.20f);
            RectTransform dotRt = dotObj.GetComponent<RectTransform>();
            dotRt.anchorMin = new Vector2(0.04f, 0.72f);
            dotRt.anchorMax = new Vector2(0.075f, 0.88f);
            dotRt.offsetMin = Vector2.zero;
            dotRt.offsetMax = Vector2.zero;

            CreateAnchoredText(placeTopBar.transform, "PlaceStepTitle", "STEP 1: PICK A SPOT ON YOUR FLOOR", 24, FontStyle.Bold, Color.white, new Vector2(0.09f, 0.66f), new Vector2(0.96f, 0.95f));
            Text placeHintTxt = CreateAnchoredText(placeTopBar.transform, "PlacementHint", "Aim floor ring & tap screen or button below", 22, FontStyle.Normal, new Color(0.4f, 0.92f, 1f), new Vector2(0.04f, 0.42f), new Vector2(0.96f, 0.66f));

            Button pBackBtn = CreateAnchoredButton(placeTopBar.transform, "PlaceBackBtn", "MENU", 20, new Color(0.22f, 0.25f, 0.34f), new Vector2(0.04f, 0.08f), new Vector2(0.24f, 0.38f), out _);
            Button pModeBtn = CreateAnchoredButton(placeTopBar.transform, "PlaceModeBtn", "Mode: ARCore", 20, new Color(0.18f, 0.28f, 0.44f), new Vector2(0.27f, 0.08f), new Vector2(0.51f, 0.38f), out Text pModeTxt);
            Button lockDoorBtn = CreateAnchoredButton(placeTopBar.transform, "LockDoorBtn", "LOCK DOOR ON FLOOR", 22, new Color(0.12f, 0.75f, 0.42f), new Vector2(0.54f, 0.08f), new Vector2(0.96f, 0.38f), out _);

            // ==================== 3. IN-EXPERIENCE HUD (Door Fixed on Floor) ====================
            GameObject expHud = new GameObject("InExperienceHUD", typeof(RectTransform));
            expHud.transform.SetParent(menuRoot.transform, false);
            StretchFull(expHud.GetComponent<RectTransform>());
            expHud.SetActive(false);

            Button expBackBtn = CreateAnchoredButton(expHud.transform, "ExpBackBtn", "START MENU", 20, new Color(0.12f, 0.16f, 0.24f, 0.9f), new Vector2(0.04f, 0.905f), new Vector2(0.33f, 0.96f), out _);
            Button moveDoorBtn = CreateAnchoredButton(expHud.transform, "MoveDoorBtn", "MOVE DOOR", 20, new Color(0.24f, 0.32f, 0.45f, 0.9f), new Vector2(0.36f, 0.905f), new Vector2(0.65f, 0.96f), out _);
            Button expModeBtn = CreateAnchoredButton(expHud.transform, "ExpModeBtn", "Mode: ARCore", 20, new Color(0.16f, 0.24f, 0.38f, 0.9f), new Vector2(0.68f, 0.905f), new Vector2(0.96f, 0.96f), out Text expModeTxt);

            Text insideHintTxt = CreateAnchoredText(expHud.transform, "InsideHintText", "Door fixed on floor! Walk forward or Hold to Glide", 21, FontStyle.Bold, new Color(0.9f, 0.95f, 1f), new Vector2(0.06f, 0.155f), new Vector2(0.94f, 0.195f));

            GameObject glideBtnObj = new GameObject("HoldToGlideBtn", typeof(RectTransform));
            glideBtnObj.transform.SetParent(expHud.transform, false);
            Image glideImg = glideBtnObj.AddComponent<Image>();
            glideImg.color = new Color(0.14f, 0.76f, 0.38f, 0.94f);
            glideBtnObj.AddComponent<GlideButtonHandler>();
            RectTransform gRt = glideBtnObj.GetComponent<RectTransform>();
            gRt.anchorMin = new Vector2(0.14f, 0.055f);
            gRt.anchorMax = new Vector2(0.86f, 0.145f);
            gRt.offsetMin = Vector2.zero;
            gRt.offsetMax = Vector2.zero;
            CreateAnchoredText(glideBtnObj.transform, "GlideTxt", "HOLD TO GLIDE FORWARD", 26, FontStyle.Bold, Color.white, Vector2.zero, Vector2.one);

            // ==================== 4. GLOBAL DIAGNOSTIC BAR ====================
            GameObject diagObj = new GameObject("DiagnosticStatusBadge", typeof(RectTransform));
            diagObj.transform.SetParent(menuRoot.transform, false);
            Image diagBg = diagObj.AddComponent<Image>();
            diagBg.color = new Color(0f, 0f, 0f, 0.72f);
            diagBg.raycastTarget = false;
            RectTransform dRt = diagObj.GetComponent<RectTransform>();
            dRt.anchorMin = new Vector2(0.04f, 0.008f);
            dRt.anchorMax = new Vector2(0.96f, 0.042f);
            dRt.offsetMin = Vector2.zero;
            dRt.offsetMax = Vector2.zero;
            Text diagTxt = CreateAnchoredText(diagObj.transform, "DiagText", "Start Menu (Camera Off)", 18, FontStyle.Normal, new Color(0.75f, 0.88f, 1f), Vector2.zero, Vector2.one);
            diagTxt.raycastTarget = false;

            // Wire CarouselMenuUI
            SerializedObject so = new SerializedObject(menuUI);
            so.FindProperty("startMenuPanel").objectReferenceValue = startPanel;
            so.FindProperty("placementHUD").objectReferenceValue = placeHud;
            so.FindProperty("inExperienceHUD").objectReferenceValue = expHud;
            so.FindProperty("trackingPreferenceBtn").objectReferenceValue = prefBtn;
            so.FindProperty("trackingPreferenceText").objectReferenceValue = prefTxt;
            so.FindProperty("cardsContainer").objectReferenceValue = contentObj.transform;
            so.FindProperty("cardTemplatePrefab").objectReferenceValue = cardTemplate;
            so.FindProperty("selectedWorldSummaryText").objectReferenceValue = selSummaryTxt;
            so.FindProperty("launchSelectedPortalBtn").objectReferenceValue = launchBtn;
            so.FindProperty("launchSelectedPortalBtnText").objectReferenceValue = launchBtnTxt;
            so.FindProperty("placementHintText").objectReferenceValue = placeHintTxt;
            so.FindProperty("placementStatusDot").objectReferenceValue = statusDot;
            so.FindProperty("lockDoorOnFloorBtn").objectReferenceValue = lockDoorBtn;
            so.FindProperty("placementBackToMenuBtn").objectReferenceValue = pBackBtn;
            so.FindProperty("placementToggleModeBtn").objectReferenceValue = pModeBtn;
            so.FindProperty("placementToggleModeText").objectReferenceValue = pModeTxt;
            so.FindProperty("backToMenuBtn").objectReferenceValue = expBackBtn;
            so.FindProperty("moveDoorBtn").objectReferenceValue = moveDoorBtn;
            so.FindProperty("expToggleModeBtn").objectReferenceValue = expModeBtn;
            so.FindProperty("expToggleModeText").objectReferenceValue = expModeTxt;
            so.FindProperty("insideHintText").objectReferenceValue = insideHintTxt;
            so.FindProperty("diagnosticStatusText").objectReferenceValue = diagTxt;
            so.ApplyModifiedProperties();

            return canvasObj;
        }

        private static EnvironmentCardUI CreateCardTemplate(Transform parent)
        {
            GameObject cardOuter = new GameObject("EnvironmentCardTemplate", typeof(RectTransform));
            cardOuter.transform.SetParent(parent, false);
            Image outerBg = cardOuter.AddComponent<Image>();
            outerBg.color = new Color(0.18f, 0.80f, 1.0f, 1f);
            Button cardSelectBtn = cardOuter.AddComponent<Button>();

            var layoutElem = cardOuter.AddComponent<LayoutElement>();
            layoutElem.preferredHeight = 400f;
            layoutElem.minHeight = 400f;

            EnvironmentCardUI cardUI = cardOuter.AddComponent<EnvironmentCardUI>();
            cardUI.cardBorderBg = outerBg;
            cardUI.selectCardButton = cardSelectBtn;

            // Inner Card Surface (4px border inset)
            GameObject inner = new GameObject("CardInner", typeof(RectTransform));
            inner.transform.SetParent(cardOuter.transform, false);
            Image innerBg = inner.AddComponent<Image>();
            innerBg.color = new Color(0.08f, 0.11f, 0.18f, 1f);
            RectTransform inRt = inner.GetComponent<RectTransform>();
            inRt.anchorMin = Vector2.zero;
            inRt.anchorMax = Vector2.one;
            inRt.offsetMin = new Vector2(4f, 4f);
            inRt.offsetMax = new Vector2(-4f, -4f);
            cardUI.cardInnerBg = innerBg;

            // Left Preview Image (x: 0.03 - 0.42, y: 0.25 - 0.94)
            GameObject thumbObj = new GameObject("CardThumb", typeof(RectTransform));
            thumbObj.transform.SetParent(inner.transform, false);
            RawImage thumbImg = thumbObj.AddComponent<RawImage>();
            thumbImg.color = new Color(0.16f, 0.24f, 0.36f);
            RectTransform thumbRt = thumbObj.GetComponent<RectTransform>();
            thumbRt.anchorMin = new Vector2(0.03f, 0.28f);
            thumbRt.anchorMax = new Vector2(0.42f, 0.94f);
            thumbRt.offsetMin = Vector2.zero;
            thumbRt.offsetMax = Vector2.zero;
            cardUI.thumbnailImage = thumbImg;

            // Right Info Area (x: 0.45 - 0.97)
            cardUI.biomeBadgeText = CreateAnchoredText(inner.transform, "BiomeTag", "ENCHANTED FOREST", 18, FontStyle.Bold, new Color(0.32f, 0.92f, 0.78f), new Vector2(0.45f, 0.82f), new Vector2(0.97f, 0.94f), TextAnchor.MiddleLeft);
            cardUI.titleText = CreateAnchoredText(inner.transform, "CardTitle", "World Name", 30, FontStyle.Bold, Color.white, new Vector2(0.45f, 0.66f), new Vector2(0.97f, 0.82f), TextAnchor.MiddleLeft);
            cardUI.descriptionText = CreateAnchoredText(inner.transform, "CardDesc", "Environment description", 20, FontStyle.Normal, new Color(0.80f, 0.85f, 0.93f), new Vector2(0.45f, 0.38f), new Vector2(0.97f, 0.66f), TextAnchor.UpperLeft);
            cardUI.statusBadgeText = CreateAnchoredText(inner.transform, "CardStatus", "VPS HD: ~35 MB", 18, FontStyle.Italic, new Color(0.55f, 0.85f, 1f), new Vector2(0.45f, 0.27f), new Vector2(0.97f, 0.38f), TextAnchor.MiddleLeft);

            // Download Progress Bar inside card
            GameObject slObj = new GameObject("CardProgressBar", typeof(RectTransform));
            slObj.transform.SetParent(inner.transform, false);
            Slider slider = slObj.AddComponent<Slider>();
            slider.minValue = 0f;
            slider.maxValue = 1f;
            slider.interactable = false;
            RectTransform slRt = slObj.GetComponent<RectTransform>();
            slRt.anchorMin = new Vector2(0.03f, 0.19f);
            slRt.anchorMax = new Vector2(0.50f, 0.24f);
            slRt.offsetMin = Vector2.zero;
            slRt.offsetMax = Vector2.zero;

            GameObject slBg = new GameObject("Bg", typeof(RectTransform));
            slBg.transform.SetParent(slObj.transform, false);
            slBg.AddComponent<Image>().color = new Color(0.18f, 0.24f, 0.34f);
            StretchFull(slBg.GetComponent<RectTransform>());

            GameObject slFill = new GameObject("Fill", typeof(RectTransform));
            slFill.transform.SetParent(slObj.transform, false);
            slFill.AddComponent<Image>().color = new Color(0.20f, 0.90f, 0.56f);
            StretchFull(slFill.GetComponent<RectTransform>());
            slider.fillRect = slFill.GetComponent<RectTransform>();
            slObj.SetActive(false);
            cardUI.progressBar = slider;

            cardUI.progressText = CreateAnchoredText(inner.transform, "CardProgressText", "Downloading 0%", 18, FontStyle.Bold, new Color(0.4f, 0.9f, 1f), new Vector2(0.52f, 0.175f), new Vector2(0.97f, 0.255f), TextAnchor.MiddleRight);
            cardUI.progressText.gameObject.SetActive(false);

            // Bottom Action Row inside card
            cardUI.downloadButton = CreateAnchoredButton(inner.transform, "CardDownloadBtn", "GET HD (~35 MB)", 20, new Color(0.16f, 0.45f, 0.88f), new Vector2(0.03f, 0.04f), new Vector2(0.48f, 0.17f), out cardUI.downloadButtonText);
            cardUI.enterButton = CreateAnchoredButton(inner.transform, "CardEnterBtn", "OPEN PORTAL", 22, new Color(0.12f, 0.72f, 0.45f), new Vector2(0.52f, 0.04f), new Vector2(0.97f, 0.17f), out cardUI.enterButtonText);

            return cardUI;
        }

        private static Text CreateAnchoredText(Transform parent, string name, string content, int fontSize, FontStyle style, Color color, Vector2 anchorMin, Vector2 anchorMax, TextAnchor align = TextAnchor.MiddleCenter)
        {
            GameObject obj = new GameObject(name, typeof(RectTransform));
            obj.transform.SetParent(parent, false);
            Text txt = obj.AddComponent<Text>();
            txt.text = content;
            txt.fontSize = fontSize;
            txt.fontStyle = style;
            txt.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            txt.alignment = align;
            txt.horizontalOverflow = HorizontalWrapMode.Wrap;
            txt.verticalOverflow = VerticalWrapMode.Truncate;
            txt.color = color;
            RectTransform rt = obj.GetComponent<RectTransform>();
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            return txt;
        }

        private static Button CreateAnchoredButton(Transform parent, string name, string label, int fontSize, Color bgColor, Vector2 anchorMin, Vector2 anchorMax, out Text labelText)
        {
            GameObject btnObj = new GameObject(name, typeof(RectTransform));
            btnObj.transform.SetParent(parent, false);
            Image img = btnObj.AddComponent<Image>();
            img.color = bgColor;
            Button btn = btnObj.AddComponent<Button>();
            RectTransform rt = btnObj.GetComponent<RectTransform>();
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;

            labelText = CreateAnchoredText(btnObj.transform, "Label", label, fontSize, FontStyle.Bold, Color.white, Vector2.zero, Vector2.one);
            return btn;
        }

        private static void StretchFull(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
        }
    }
}
#endif
