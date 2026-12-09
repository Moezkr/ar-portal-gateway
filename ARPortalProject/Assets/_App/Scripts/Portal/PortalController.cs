using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace ARPortal
{
    public class PortalController : MonoBehaviour
    {
        [Header("Portal Components")]
        [SerializeField] private Transform portalDoorway;
        [SerializeField] private GameObject portalFrameMesh;
        [SerializeField] private GameObject maskQuadOutside;
        [SerializeField] private GameObject windowQuadInside;
        [SerializeField] private Transform virtualWorldRoot;

        [Header("Audio & Effects")]
        [SerializeField] private AudioSource audioSource;
        [SerializeField] private AudioClip portalCrossSound;
        [SerializeField] private ParticleSystem portalParticles;

        [Header("State")]
        [SerializeField] private bool isPlayerInside = false;
        public bool IsPlayerInside => isPlayerInside;
        public Transform Doorway => portalDoorway != null ? portalDoorway : transform;

        /// <summary>Raised with true when the player crosses into the virtual world, false when back in the room.</summary>
        public static event System.Action<bool> InsideChanged;
        /// <summary>Raised when a new portal instance is placed and finished its opening animation start.</summary>
        public static event System.Action<PortalController> PortalSpawned;

        private readonly List<Material> virtualWorldMaterials = new List<Material>();
        private bool wasOutside = true;
        private Vector3 lastCamPos;
        private bool hasLastCamPos;
        private FuturisticPortalFrame futuristicFrame;
        private bool initialized = false;
        private Shader stencilStandardShader;
        private GameObject attachedWorld;
        private readonly List<Material> glowMaterials = new List<Material>();
        private Color accentColor = new Color(0.25f, 0.85f, 1f);

        public static PortalController Instance { get; private set; }

        private void Awake()
        {
            Instance = this;
            stencilStandardShader = Shader.Find("ARPortal/PortalStencilStandard");
        }

        private void Start()
        {
            if (EnvironmentDownloadManager.Instance != null && EnvironmentDownloadManager.Instance.LastLoadedWorld != null)
            {
                AttachWorldToPortal(EnvironmentDownloadManager.Instance.LastLoadedWorld);
            }
            else
            {
                InitializeMaterials();
            }

            Camera cam = GetActiveCamera();
            if (cam != null && portalDoorway != null)
            {
                Vector3 camToPortal = cam.transform.position - portalDoorway.position;
                wasOutside = Vector3.Dot(camToPortal, portalDoorway.forward) < 0f;
            }

            SetOutsideState();
            BuildPortalFx();
            initialized = true;
            PortalSpawned?.Invoke(this);
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
            foreach (var m in glowMaterials)
            {
                if (m != null) Destroy(m);
            }
        }

        private Camera GetActiveCamera()
        {
            if (ARModeManager.Instance != null && ARModeManager.Instance.ActiveCamera != null)
                return ARModeManager.Instance.ActiveCamera;
            return Camera.main;
        }

        public void InitializeMaterials()
        {
            virtualWorldMaterials.Clear();
            if (virtualWorldRoot == null) return;

            if (stencilStandardShader == null)
                stencilStandardShader = Shader.Find("ARPortal/PortalStencilStandard");

            var unique = new HashSet<Material>();
            Renderer[] renderers = virtualWorldRoot.GetComponentsInChildren<Renderer>(true);
            foreach (var r in renderers)
            {
                if (r == null || r is ParticleSystemRenderer) continue;
                Material[] mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    Material mat = mats[i];
                    if (mat == null || !unique.Add(mat)) continue;

                    if (!mat.HasProperty("_StencilComp") && stencilStandardShader != null)
                    {
                        // Foreign shader: switch in place (keeps _MainTex/_Color) instead of cloning per renderer.
                        mat.shader = stencilStandardShader;
                        mat.SetInt("_StencilRef", 1);
                        mat.SetInt("_Cull", 2);
                    }

                    if (mat.HasProperty("_StencilComp"))
                    {
                        virtualWorldMaterials.Add(mat);
                    }
                }
            }
        }

        private void Update()
        {
            Camera cam = GetActiveCamera();
            if (initialized && cam != null && portalDoorway != null)
            {
                Vector3 camToPortal = cam.transform.position - portalDoorway.position;
                float dot = Vector3.Dot(camToPortal, portalDoorway.forward);

                // Camera jumped (mode switch / tracking reset): never stay "inside" while standing outside.
                Vector3 camPos = cam.transform.position;
                bool jumped = hasLastCamPos && (camPos - lastCamPos).sqrMagnitude > 1.0f;
                lastCamPos = camPos;
                hasLastCamPos = true;
                if (jumped)
                {
                    bool outsideNow = dot < 0f;
                    if (isPlayerInside && outsideNow) ExitToRealWorld();
                    wasOutside = outsideNow;
                    AnimateGlow();
                    return;
                }

                Vector3 flatCamPos = new Vector3(cam.transform.position.x, portalDoorway.position.y, cam.transform.position.z);
                float flatDistance = Vector3.Distance(flatCamPos, portalDoorway.position);

                if (flatDistance < 1.8f)
                {
                    bool isOutside = dot < 0f;

                    if (wasOutside && !isOutside)
                    {
                        EnterVirtualWorld();
                    }
                    else if (!wasOutside && isOutside)
                    {
                        ExitToRealWorld();
                    }

                    wasOutside = isOutside;
                }
                else
                {
                    wasOutside = dot < 0f;
                }
            }

            AnimateGlow();
        }

        public void EnterVirtualWorld()
        {
            if (isPlayerInside) return;
            isPlayerInside = true;

            SetVirtualWorldStencilComp(InsideComp); // full 360 world; the doorway shows the room (depth tested)
            if (windowQuadInside != null) windowQuadInside.SetActive(true);
            if (maskQuadOutside != null) maskQuadOutside.SetActive(false);

            PlayTransitionFeedback();
            InsideChanged?.Invoke(true);
        }

        public void ExitToRealWorld()
        {
            if (!isPlayerInside) return;
            isPlayerInside = false;

            SetVirtualWorldStencilComp(3); // Equal -> render only through doorway
            if (windowQuadInside != null) windowQuadInside.SetActive(false);
            if (maskQuadOutside != null) maskQuadOutside.SetActive(true);

            PlayTransitionFeedback();
            InsideChanged?.Invoke(false);
        }

        private void SetOutsideState()
        {
            isPlayerInside = false;
            SetVirtualWorldStencilComp(3);
            if (windowQuadInside != null) windowQuadInside.SetActive(false);
            if (maskQuadOutside != null) maskQuadOutside.SetActive(true);
        }

        /// <summary>
        /// Inside the world: Always (8) when the depth-tested reality window is used, so walls between you and
        /// the door hide it. NotEqual (6) only for the old stencil hole fallback.
        /// </summary>
        private int InsideComp => (futuristicFrame != null && futuristicFrame.HasRealityWindow) ? 8 : 6;

        private void SetVirtualWorldStencilComp(int compValue)
        {
            foreach (var mat in virtualWorldMaterials)
            {
                if (mat != null)
                {
                    mat.SetInt("_StencilComp", compValue);
                }
            }
        }

        private void PlayTransitionFeedback()
        {
            if (portalCrossSound != null && audioSource != null)
            {
                audioSource.PlayOneShot(portalCrossSound);
            }
            if (portalParticles != null)
            {
                portalParticles.Play();
            }

            #if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                Handheld.Vibrate();
            }
            catch { }
            #endif
        }

        public void AttachWorldToPortal(GameObject worldInstance)
        {
            if (worldInstance == null || virtualWorldRoot == null) return;

            Transform placeholder = virtualWorldRoot.Find("FantasyPlaceholderGroup");
            if (placeholder != null)
            {
                placeholder.gameObject.SetActive(false);
            }

            // If custom world already includes its own SkyDome_360VR, hide default SkyDome
            Transform defaultSky = virtualWorldRoot.Find("SkyDome_360VR");
            Transform customSky = worldInstance.transform.Find("SkyDome_360VR");
            if (defaultSky != null && customSky != null)
            {
                defaultSky.gameObject.SetActive(false);
            }

            // Only one world at a time under this portal
            if (attachedWorld != null && attachedWorld != worldInstance)
            {
                attachedWorld.SetActive(false);
            }

            worldInstance.transform.SetParent(virtualWorldRoot, false);
            worldInstance.transform.localPosition = Vector3.zero;
            worldInstance.transform.localRotation = Quaternion.identity;
            worldInstance.transform.localScale = Vector3.one;
            worldInstance.SetActive(true);
            attachedWorld = worldInstance;

            string envId = EnvironmentDownloadManager.Instance != null ? EnvironmentDownloadManager.Instance.LastLoadedEnvId : "";
            EnvironmentProfile profile = EnvironmentProfiles.Apply(envId);
            SetAccent(profile.accent);

            InitializeMaterials();
            SetVirtualWorldStencilComp(isPlayerInside ? InsideComp : 3);
        }

        /// <summary>
        /// Moves the loaded world out of this portal before the portal gets destroyed (e.g. "Move door"),
        /// so the downloaded world survives and can be re-attached to the next portal instantly.
        /// </summary>
        public void DetachWorld()
        {
            if (attachedWorld == null) return;
            if (isPlayerInside)
            {
                SetVirtualWorldStencilComp(3);
                isPlayerInside = false;
                InsideChanged?.Invoke(false);
            }
            attachedWorld.transform.SetParent(null, false);
            attachedWorld.SetActive(false);
            DontDestroyOnLoad(attachedWorld);
            attachedWorld = null;
        }

        // ---------------------------------------------------------------- FX

        private IEnumerator OpenAnimation()
        {
            if (portalDoorway == null) yield break;
            Vector3 target = portalDoorway.localScale;
            float t = 0f;
            const float duration = 0.75f;
            while (t < duration)
            {
                t += Time.deltaTime;
                float k = Mathf.Clamp01(t / duration);
                // ease-out-back
                float c1 = 1.70158f, c3 = c1 + 1f;
                float e = 1f + c3 * Mathf.Pow(k - 1f, 3f) + c1 * Mathf.Pow(k - 1f, 2f);
                portalDoorway.localScale = new Vector3(target.x * Mathf.Max(0.02f, e), target.y * Mathf.Lerp(0.6f, 1f, Mathf.Clamp01(k * 1.6f)), target.z);
                yield return null;
            }
            portalDoorway.localScale = target;
        }

        private void SetAccent(Color accent)
        {
            accentColor = accent;
            foreach (var m in glowMaterials)
            {
                if (m != null) m.color = accent;
            }
            if (sparkles != null)
            {
                var main = sparkles.main;
                main.startColor = new ParticleSystem.MinMaxGradient(new Color(accent.r, accent.g, accent.b, 0.9f), new Color(1f, 1f, 1f, 0.8f));
            }
        }

        private ParticleSystem sparkles;

        private void BuildPortalFx()
        {
            if (portalDoorway == null) return;

            // Futuristic animated gateway replaces the plain box frame
            futuristicFrame = portalDoorway.gameObject.AddComponent<FuturisticPortalFrame>();
            futuristicFrame.Build(portalDoorway, portalFrameMesh, maskQuadOutside, windowQuadInside);

            // Floating magic dust inside the doorway
            var psObj = new GameObject("PortalSparkles");
            psObj.transform.SetParent(portalDoorway, false);
            psObj.transform.localPosition = Vector3.zero;
            sparkles = psObj.AddComponent<ParticleSystem>();
            sparkles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = sparkles.main;
            main.loop = true;
            main.duration = 4f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.6f, 3.2f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.02f, 0.12f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.012f, 0.04f);
            main.maxParticles = 160;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.gravityModifier = -0.015f;

            var emission = sparkles.emission;
            emission.rateOverTime = 38f;

            var shape = sparkles.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(1.1f, 2.1f, 0.3f);

            var col = sparkles.colorOverLifetime;
            col.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.2f), new GradientAlphaKey(0.8f, 0.7f), new GradientAlphaKey(0f, 1f) });
            col.color = new ParticleSystem.MinMaxGradient(grad);

            var noise = sparkles.noise;
            noise.enabled = true;
            noise.strength = 0.08f;
            noise.frequency = 0.6f;

            var psr = psObj.GetComponent<ParticleSystemRenderer>();
            Shader spriteShader = Shader.Find("Sprites/Default");
            if (spriteShader != null)
            {
                var pm = new Material(spriteShader);
                pm.mainTexture = CreateSoftDot();
                pm.renderQueue = 3100;
                psr.sharedMaterial = pm;
                glowMaterialsToDestroy.Add(pm);
            }
            psr.renderMode = ParticleSystemRenderMode.Billboard;
            psr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            psr.receiveShadows = false;

            SetAccent(accentColor);
            sparkles.Play();
        }

        private readonly List<Material> glowMaterialsToDestroy = new List<Material>();

        private void CreateGlowStrip(string stripName, Vector3 localPos, Vector3 scale, Material source)
        {
            GameObject strip = GameObject.CreatePrimitive(PrimitiveType.Cube);
            strip.name = stripName;
            var c = strip.GetComponent<Collider>();
            if (c != null) Destroy(c);
            strip.transform.SetParent(portalFrameMesh.transform, false);
            strip.transform.localPosition = localPos;
            strip.transform.localScale = scale;
            var mr = strip.GetComponent<MeshRenderer>();
            var m = new Material(source);
            mr.sharedMaterial = m;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            glowMaterials.Add(m);
        }

        private static Texture2D softDot;

        private static Texture2D CreateSoftDot()
        {
            if (softDot != null) return softDot;
            const int s = 64;
            softDot = new Texture2D(s, s, TextureFormat.RGBA32, false);
            softDot.wrapMode = TextureWrapMode.Clamp;
            var px = new Color32[s * s];
            for (int y = 0; y < s; y++)
            {
                for (int x = 0; x < s; x++)
                {
                    float dx = (x + 0.5f) / s * 2f - 1f;
                    float dy = (y + 0.5f) / s * 2f - 1f;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Clamp01(1f - d);
                    a = a * a * (3f - 2f * a);
                    float core = Mathf.Clamp01(1f - d * 3f);
                    byte v = (byte)(255f * Mathf.Clamp01(0.75f + core));
                    px[y * s + x] = new Color32(v, v, v, (byte)(a * 255f));
                }
            }
            softDot.SetPixels32(px);
            softDot.Apply(false, true);
            return softDot;
        }

        private void AnimateGlow()
        {
            if (glowMaterials.Count == 0) return;
            float pulse = 0.82f + 0.18f * Mathf.Sin(Time.time * 2.4f);
            Color c = accentColor * pulse;
            c.a = 1f;
            for (int i = 0; i < glowMaterials.Count; i++)
            {
                if (glowMaterials[i] != null) glowMaterials[i].color = c;
            }
        }

        private void OnDisable()
        {
            foreach (var m in glowMaterialsToDestroy)
            {
                if (m != null) Destroy(m);
            }
            glowMaterialsToDestroy.Clear();
        }
    }
}
