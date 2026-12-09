using UnityEngine;

namespace ARPortal
{
    public class LocomotionController : MonoBehaviour
    {
        [Header("Glide Settings")]
        [SerializeField] private float glideSpeed = 1.6f; // comfortable walking speed in m/s
        [SerializeField] private Transform arTrackingOrigin;
        [SerializeField] private Transform fallbackTrackingOrigin;

        [Header("State")]
        [SerializeField] private bool isGliding = false;

        public static LocomotionController Instance { get; private set; }

        private void Awake()
        {
            Instance = this;
        }

        private void Start()
        {
            if (arTrackingOrigin == null)
            {
                var origin = Object.FindAnyObjectByType<Unity.XR.CoreUtils.XROrigin>();
                if (origin != null)
                {
                    arTrackingOrigin = origin.transform;
                }
            }
        }

        [Header("Step Walking (Gyro mode, phones without ARCore)")]
        [SerializeField] private bool stepWalkingEnabled = true;
        [SerializeField] private float metersPerStep = 0.65f;
        [SerializeField] private float minStepThreshold = 0.035f; // g; floor of the adaptive threshold
        [SerializeField] private float minStepInterval = 0.28f;

        /// <summary>Raised on every detected real-world step (gyro mode).</summary>
        public static event System.Action StepDetected;
        public static int StepCount { get; private set; }

        private Vector3 gravityLP;
        private bool accInit;
        private float signal;
        private float envelope;
        private bool armed;          // saw the low half of a step cycle
        private float lastStepTime = -10f;
        private float pendingDistance;
        private float diagTimer, diagPeak;
        private int diagSteps;

        /// <summary>
        /// Gyro (3DoF) tracking can only see rotation, so physical walking is turned into movement with a
        /// pedometer. It uses the raw accelerometer (works on every phone), removes gravity with a slow
        /// low-pass filter, keeps the vertical bounce of the body and counts one step per bounce cycle
        /// with an adaptive threshold, so it works whether the phone is held steady or swings a lot.
        /// Each step moves you ~0.65 m where you look.
        /// </summary>
        private void UpdateStepWalking()
        {
            var mgr = ARModeManager.Instance;
            if (!stepWalkingEnabled || mgr == null || !mgr.IsCameraSessionActive || mgr.CurrentMode != TrackingMode.GyroFallback)
            {
                pendingDistance = 0f;
                armed = false;
                return;
            }

            float dt = Mathf.Max(Time.deltaTime, 0.001f);
            Vector3 a = Input.acceleration;               // in g, includes gravity
            if (a.sqrMagnitude < 0.01f) return;            // no accelerometer data yet
            if (!accInit) { gravityLP = a; accInit = true; }
            gravityLP = Vector3.Lerp(gravityLP, a, 1f - Mathf.Exp(-dt / 0.5f));
            Vector3 down = gravityLP.sqrMagnitude > 0.01f ? gravityLP.normalized : Vector3.down;
            float vertical = Vector3.Dot(a - gravityLP, down);

            signal = Mathf.Lerp(signal, vertical, 1f - Mathf.Exp(-dt * 16f));
            envelope = Mathf.Max(Mathf.Abs(signal), envelope * Mathf.Exp(-dt / 1.2f));
            float thr = Mathf.Max(minStepThreshold, envelope * 0.38f);

            // Turning the phone quickly also shakes the accelerometer: don't count steps while spinning.
            bool spinning = Input.gyro.enabled && Input.gyro.rotationRateUnbiased.magnitude > 2.6f;

            float now = Time.time;
            if (signal < -thr) armed = true;
            if (armed && signal > thr)
            {
                armed = false;
                float since = now - lastStepTime;
                if (!spinning && since > minStepInterval && mgr.IsPortalPlaced)
                {
                    lastStepTime = now;
                    StepCount++;
                    diagSteps++;
                    pendingDistance = Mathf.Min(pendingDistance + metersPerStep, metersPerStep * 2.5f);
                    StepDetected?.Invoke();
                }
            }

            diagPeak = Mathf.Max(diagPeak, Mathf.Abs(signal));
            diagTimer += dt;
            if (diagTimer >= 2f)
            {
                Debug.Log($"[Steps] peak={diagPeak:F3}g thr={thr:F3}g steps+={diagSteps} total={StepCount} placed={mgr.IsPortalPlaced}");
                diagTimer = 0f; diagPeak = 0f; diagSteps = 0;
            }

            if (pendingDistance > 0.0001f)
            {
                Camera cam = mgr.ActiveCamera;
                Transform origin = GetActiveOrigin();
                if (cam != null && origin != null)
                {
                    Vector3 fwd = cam.transform.forward;
                    fwd.y = 0f;
                    if (fwd.sqrMagnitude > 0.0001f)
                    {
                        fwd.Normalize();
                        float move = Mathf.Min(pendingDistance, 1.8f * dt);
                        Vector3 step = WalkCollision.Filter(cam.transform.position, fwd * move);
                        if (step.sqrMagnitude < 1e-8f) pendingDistance = 0f; // walked into a wall
                        origin.position += step;
                        pendingDistance -= move;
                    }
                }
            }
        }

        private void Update()
        {
            UpdateStepWalking();

            if (isGliding)
            {
                Camera activeCam = ARModeManager.Instance != null && ARModeManager.Instance.ActiveCamera != null
                    ? ARModeManager.Instance.ActiveCamera
                    : Camera.main;

                if (activeCam != null)
                {
                    Vector3 camForward = activeCam.transform.forward;
                    camForward.y = 0f;
                    if (camForward.sqrMagnitude > 0.0001f)
                    {
                        camForward.Normalize();
                    }

                    Vector3 displacement = camForward * (glideSpeed * Time.deltaTime);

                    Transform targetOrigin = GetActiveOrigin();
                    if (targetOrigin != null)
                    {
                        targetOrigin.position += WalkCollision.Filter(activeCam.transform.position, displacement);
                    }
                }
            }

            #if UNITY_EDITOR
            if (Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow))
            {
                isGliding = true;
            }
            else if (!isPointerDownOnButton)
            {
                isGliding = false;
            }
            #endif
        }

        private Transform GetActiveOrigin()
        {
            if (ARModeManager.Instance != null && ARModeManager.Instance.CurrentMode == TrackingMode.GyroFallback)
            {
                return fallbackTrackingOrigin != null ? fallbackTrackingOrigin : ARModeManager.Instance.FallbackRootTransform;
            }
            return arTrackingOrigin != null ? arTrackingOrigin : transform;
        }

        private bool isPointerDownOnButton = false;

        public void StartGliding()
        {
            isGliding = true;
            isPointerDownOnButton = true;
        }

        public void StopGliding()
        {
            isGliding = false;
            isPointerDownOnButton = false;
        }

        public void SetGlideSpeed(float speed)
        {
            glideSpeed = Mathf.Clamp(speed, 0.5f, 4.0f);
        }
    }
}
