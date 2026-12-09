using System;
using System.Collections;
using System.Threading.Tasks;
using UnityEngine;

namespace ARPortal
{
    /// <summary>A key seen on screen (screen pixels, origin bottom-left like Input.mousePosition).</summary>
    public struct PortalKeySighting
    {
        public int index;
        public string worldId;
        public Vector2[] corners;  // TL, TR, BR, BL of the printed code on screen
        public Vector2 center;
        public float sizePx;       // average side length on screen
        public bool confirmed;     // seen in 2 frames in a row (or one very clean frame)
        public int errors;
    }

    /// <summary>
    /// Looks for the printed portal keys (QR image targets) in what the phone shows.
    /// Works the same in ARCore and Gyro mode because it reads the final screen image (camera feed),
    /// ~8 times per second, at ~720 px wide, with the recognition running on a worker thread.
    /// </summary>
    public class PortalKeyScanner : MonoBehaviour
    {
        public static PortalKeyScanner Instance { get; private set; }

        public event Action<PortalKeySighting> Sighted;

        public bool IsScanning { get; private set; }

        private Coroutine loop;
        private Task<QrKeyResult> task;
        private int taskW, taskH;
        private Texture2D readTex;
        private int lastIndex = -1;
        private int streak;
        private float lastLog;

        public static PortalKeyScanner Ensure()
        {
            if (Instance != null) return Instance;
            var go = new GameObject("PortalKeyScanner");
            DontDestroyOnLoad(go);
            Instance = go.AddComponent<PortalKeyScanner>();
            return Instance;
        }

        public void StartScanning()
        {
            if (IsScanning) return;
            IsScanning = true;
            lastIndex = -1;
            streak = 0;
            loop = StartCoroutine(ScanLoop());
            Debug.Log("[PortalKeyScanner] scanning for portal keys");
        }

        public void StopScanning()
        {
            IsScanning = false;
            if (loop != null) StopCoroutine(loop);
            loop = null;
        }

        private IEnumerator ScanLoop()
        {
            var endOfFrame = new WaitForEndOfFrame();
            float next = 0f;
            yield return new WaitForSecondsRealtime(0.4f); // let the camera feed start
            while (IsScanning)
            {
                yield return endOfFrame;

                if (task != null)
                {
                    if (!task.IsCompleted) continue;
                    QrKeyResult r = null;
                    try { r = task.Result; }
                    catch (Exception e) { Debug.LogWarning("[PortalKeyScanner] detector error: " + e.GetBaseException().Message); }
                    task = null;
                    Handle(r, taskW, taskH);
                }

                if (Time.unscaledTime < next) continue;
                next = Time.unscaledTime + 0.12f;

                Color32[] px = Capture(out int w, out int h);
                if (px == null) continue;
                taskW = w;
                taskH = h;
                bool[][] templates = PortalKeyCodes.Templates;
                task = Task.Run(() => QrKeyDetector.Detect(QrKeyDetector.ToGray(px), w, h, templates));
            }
        }

        /// <summary>Copies the current screen (camera feed + UI) into a small CPU image.</summary>
        private Color32[] Capture(out int w, out int h)
        {
            w = Mathf.Min(720, Screen.width);
            h = Mathf.RoundToInt(Screen.height * (w / (float)Screen.width));
            RenderTexture full = null, small = null;
            RenderTexture prev = RenderTexture.active;
            try
            {
                full = RenderTexture.GetTemporary(Screen.width, Screen.height, 0, RenderTextureFormat.ARGB32);
                ScreenCapture.CaptureScreenshotIntoRenderTexture(full);
                small = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32);
                Graphics.Blit(full, small);
                if (readTex == null || readTex.width != w || readTex.height != h)
                {
                    if (readTex != null) Destroy(readTex);
                    readTex = new Texture2D(w, h, TextureFormat.RGBA32, false);
                }
                RenderTexture.active = small;
                readTex.ReadPixels(new Rect(0, 0, w, h), 0, 0, false);
                return readTex.GetPixels32();
            }
            catch (Exception e)
            {
                if (Time.unscaledTime - lastLog > 5f)
                {
                    lastLog = Time.unscaledTime;
                    Debug.LogWarning("[PortalKeyScanner] capture failed: " + e.Message);
                }
                return null;
            }
            finally
            {
                RenderTexture.active = prev;
                if (full != null) RenderTexture.ReleaseTemporary(full);
                if (small != null) RenderTexture.ReleaseTemporary(small);
            }
        }

        private void Handle(QrKeyResult r, int w, int h)
        {
            if (r == null)
            {
                streak = Mathf.Max(0, streak - 1);
                return;
            }
            streak = r.index == lastIndex ? streak + 1 : 1;
            lastIndex = r.index;

            // The image rows may come bottom-up or top-down depending on the GPU: a mirrored match tells us which.
            float kx = Screen.width / (float)w, ky = Screen.height / (float)h;
            Vector2 ToScreen(float x, float y) => new Vector2(x * kx, (r.flipped ? y : h - y) * ky);

            var s = new PortalKeySighting
            {
                index = r.index,
                worldId = PortalKeyCodes.WorldIds[r.index],
                corners = new Vector2[4],
                errors = r.errors,
                confirmed = streak >= 2 || r.errors <= 25
            };
            for (int i = 0; i < 4; i++) s.corners[i] = ToScreen(r.cornerX[i], r.cornerY[i]);
            s.center = ToScreen(r.centerX, r.centerY);
            s.sizePx = (Vector2.Distance(s.corners[0], s.corners[1]) + Vector2.Distance(s.corners[1], s.corners[2]) +
                        Vector2.Distance(s.corners[2], s.corners[3]) + Vector2.Distance(s.corners[3], s.corners[0])) / 4f;
            if (s.confirmed) Debug.Log($"[PortalKeyScanner] key {s.worldId} ({PortalKeyCodes.KeyLabels[r.index]}) errors {r.errors}/{PortalKeyCodes.Size * PortalKeyCodes.Size} next {r.secondErrors} flipped {r.flipped}");
            Sighted?.Invoke(s);
        }

        private void OnDestroy()
        {
            if (readTex != null) Destroy(readTex);
            if (Instance == this) Instance = null;
        }
    }
}
