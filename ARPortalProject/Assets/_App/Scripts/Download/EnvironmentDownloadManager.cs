using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Networking;

namespace ARPortal
{
    [Serializable]
    public class ManifestData
    {
        public int version;
        public string baseUrl;
        public string thumbnailUrl;
        public EnvironmentInfo[] environments;
    }

    [Serializable]
    public class EnvironmentInfo
    {
        public string id;
        public string name;
        public string description;
        public string biomeTag;
        public string bundleFile;
        public string thumbnailFile;
        public long sizeBytes;
        public string sizeDisplay;
        public int version;
        public string hash;
    }

    public class EnvironmentDownloadManager : MonoBehaviour
    {
        [Header("Server Configuration")]
        [SerializeField] private string serverBaseUrl = "http://207.180.237.3/";
        [SerializeField] private string manifestUrl = "http://207.180.237.3/manifest.json";

        public static EnvironmentDownloadManager Instance { get; private set; }
        public GameObject LastLoadedWorld { get; private set; }
        public string LastLoadedEnvId { get; private set; }

        private string BundlesDirectory => Path.Combine(Application.persistentDataPath, "bundles");
        private string ThumbnailsDirectory => Path.Combine(Application.persistentDataPath, "thumbnails");
        private readonly Dictionary<string, AssetBundle> loadedBundles = new Dictionary<string, AssetBundle>();

        private void Awake()
        {
            if (Instance == null)
            {
                Instance = this;
                DontDestroyOnLoad(gameObject);
                EnsureDirectories();
            }
            else
            {
                Destroy(gameObject);
            }
        }

        private void EnsureDirectories()
        {
            if (!Directory.Exists(BundlesDirectory)) Directory.CreateDirectory(BundlesDirectory);
            if (!Directory.Exists(ThumbnailsDirectory)) Directory.CreateDirectory(ThumbnailsDirectory);
        }

        public List<EnvironmentInfo> GetBuiltinEnvironmentsList()
        {
            ManifestData data = JsonUtility.FromJson<ManifestData>(GetLocalFallbackManifest());
            return data != null && data.environments != null
                ? new List<EnvironmentInfo>(data.environments)
                : new List<EnvironmentInfo>();
        }

        public void FetchManifest(Action<ManifestData> onLoaded, Action<string> onError)
        {
            StartCoroutine(FetchManifestRoutine(onLoaded, onError));
        }

        private IEnumerator FetchManifestRoutine(Action<ManifestData> onLoaded, Action<string> onError)
        {
            string url = manifestUrl + "?t=" + DateTime.UtcNow.Ticks;
            using (UnityWebRequest req = UnityWebRequest.Get(url))
            {
                req.timeout = 8;
                yield return req.SendWebRequest();

                if (req.result == UnityWebRequest.Result.Success)
                {
                    try
                    {
                        string json = req.downloadHandler.text;
                        ManifestData data = JsonUtility.FromJson<ManifestData>(json);
                        if (data != null && data.environments != null && data.environments.Length > 0)
                        {
                            onLoaded?.Invoke(data);
                            yield break;
                        }
                    }
                    catch (Exception ex)
                    {
                        Debug.LogWarning($"[DownloadManager] Manifest parse failed: {ex.Message}");
                    }
                }

                ManifestData fallbackData = JsonUtility.FromJson<ManifestData>(GetLocalFallbackManifest());
                onLoaded?.Invoke(fallbackData);
                if (req.result != UnityWebRequest.Result.Success)
                {
                    onError?.Invoke($"VPS offline ({req.error}) - Using built-in catalog");
                }
            }
        }

        public void FetchThumbnail(string envId, string thumbnailFile, Action<Texture2D> onLoaded)
        {
            if (!string.IsNullOrEmpty(envId))
            {
                Texture2D builtinTex = Resources.Load<Texture2D>($"Thumbnails/{envId}");
                if (builtinTex != null)
                {
                    onLoaded?.Invoke(builtinTex);
                }
            }

            if (!string.IsNullOrEmpty(thumbnailFile))
            {
                StartCoroutine(FetchThumbnailRoutine(thumbnailFile, onLoaded));
            }
        }

        private IEnumerator FetchThumbnailRoutine(string thumbnailFile, Action<Texture2D> onLoaded)
        {
            string localThumb = Path.Combine(ThumbnailsDirectory, thumbnailFile);
            if (File.Exists(localThumb))
            {
                byte[] bytes = File.ReadAllBytes(localThumb);
                Texture2D cachedTex = new Texture2D(2, 2);
                if (cachedTex.LoadImage(bytes))
                {
                    onLoaded?.Invoke(cachedTex);
                    yield break;
                }
            }

            string url = serverBaseUrl.TrimEnd('/') + "/thumbnails/" + thumbnailFile;
            using (UnityWebRequest req = UnityWebRequestTexture.GetTexture(url))
            {
                req.timeout = 12;
                yield return req.SendWebRequest();

                if (req.result == UnityWebRequest.Result.Success)
                {
                    Texture2D tex = DownloadHandlerTexture.GetContent(req);
                    if (tex != null)
                    {
                        try
                        {
                            File.WriteAllBytes(localThumb, req.downloadHandler.data);
                        }
                        catch { }
                        onLoaded?.Invoke(tex);
                    }
                }
            }
        }

        public bool IsEnvironmentDownloadedFromVPS(string bundleFile)
        {
            if (string.IsNullOrEmpty(bundleFile)) return false;
            string localPath = Path.Combine(BundlesDirectory, bundleFile);
            return File.Exists(localPath) && new FileInfo(localPath).Length > 1024;
        }

        private static readonly HashSet<string> ApkBundledFiles = new HashSet<string>
        {
            "fantasy_adventure.bundle", "dark_city.bundle", "winter_valley.bundle", "rocky_desert.bundle"
        };

        public bool IsEnvironmentAvailableOffline(string bundleFile)
        {
            if (IsEnvironmentDownloadedFromVPS(bundleFile)) return true;
            #if UNITY_ANDROID && !UNITY_EDITOR
            return ApkBundledFiles.Contains(bundleFile); // only these are packed inside the APK StreamingAssets/bundles
            #else
            return File.Exists(Path.Combine(Application.streamingAssetsPath, "bundles", bundleFile));
            #endif
        }

        public string GetLocalBundlePath(string bundleFile)
        {
            return Path.Combine(BundlesDirectory, bundleFile);
        }

        // ------------------------------------------------------------------ CLOUD DOWNLOADS
        // Big worlds (60-160 MB) over mobile data used to fail: the request had a hard 10-minute total
        // timeout and any network hiccup threw the whole file away. Now:
        //  * no total timeout - only a stall watchdog (no bytes for StallSeconds -> reconnect)
        //  * automatic retries that RESUME from the partial file with an HTTP Range request
        //  * one shared job per world, so the card button and the Open button never write the same file twice
        //  * every step is logged to logcat ("[DownloadManager]") and to download_log.txt

        private const int MaxAttempts = 10;
        private const float StallSeconds = 25f;
        private const int MaxParallelDownloads = 2;   // 4 worlds at once split the bandwidth and all of them timed out
        private int runningDownloads;

        private class DownloadJob
        {
            public float progress;
            public long bytes;
            public long total;
            public float speed;        // bytes per second (smoothed)
            public bool done;
            public string path;
            public string error;
            public string status = "Connecting to cloud...";
        }

        private readonly Dictionary<string, DownloadJob> jobs = new Dictionary<string, DownloadJob>();

        public bool IsDownloading(string bundleFile)
        {
            return !string.IsNullOrEmpty(bundleFile) && jobs.TryGetValue(bundleFile, out var j) && !j.done;
        }

        /// <summary>Short live text for the UI, e.g. "1.4 MB/s  •  1 min left" or "Reconnecting (2/10)...".</summary>
        public string DescribeDownload(string bundleFile)
        {
            if (string.IsNullOrEmpty(bundleFile) || !jobs.TryGetValue(bundleFile, out var j)) return "";
            if (!string.IsNullOrEmpty(j.status)) return j.status;
            if (j.speed < 1f) return "";
            string sp = j.speed >= 1024f * 1024f ? (j.speed / (1024f * 1024f)).ToString("F1") + " MB/s" : Mathf.RoundToInt(j.speed / 1024f) + " KB/s";
            if (j.total > 0 && j.bytes < j.total)
            {
                float secs = (j.total - j.bytes) / Mathf.Max(1f, j.speed);
                string eta = secs >= 90f ? Mathf.CeilToInt(secs / 60f) + " min left" : Mathf.CeilToInt(Mathf.Max(1f, secs)) + " s left";
                return sp + "  •  " + eta;
            }
            return sp;
        }

        /// <summary>0..1 of an interrupted download that can be resumed, or -1 when there is none.</summary>
        public float GetPartialProgress(EnvironmentInfo env)
        {
            if (env == null || string.IsNullOrEmpty(env.bundleFile) || env.sizeBytes <= 0) return -1f;
            string tmp = Path.Combine(BundlesDirectory, env.bundleFile) + ".download";
            if (!File.Exists(tmp)) return -1f;
            long have = new FileInfo(tmp).Length;
            if (have <= 0) return -1f;
            return Mathf.Clamp01(have / (float)env.sizeBytes);
        }

        public void DownloadEnvironment(EnvironmentInfo env, Action<float, ulong> onProgress, Action<string> onCompleted, Action<string> onError)
        {
            StartCoroutine(FollowDownload(env, onProgress, onCompleted, onError));
        }

        private IEnumerator FollowDownload(EnvironmentInfo env, Action<float, ulong> onProgress, Action<string> onCompleted, Action<string> onError)
        {
            if (env == null || string.IsNullOrEmpty(env.bundleFile))
            {
                onError?.Invoke("no bundle file");
                yield break;
            }

            if (!jobs.TryGetValue(env.bundleFile, out var job) || job.done)
            {
                job = new DownloadJob { total = env.sizeBytes };
                jobs[env.bundleFile] = job;
                StartCoroutine(RunDownloadJob(env, job));
            }

            while (!job.done)
            {
                onProgress?.Invoke(job.progress, (ulong)Math.Max(0L, job.bytes));
                yield return null;
            }

            if (!string.IsNullOrEmpty(job.path)) onCompleted?.Invoke(job.path);
            else onError?.Invoke(string.IsNullOrEmpty(job.error) ? "download failed" : job.error);
        }

        private IEnumerator RunDownloadJob(EnvironmentInfo env, DownloadJob job)
        {
            string url = serverBaseUrl.TrimEnd('/') + "/bundles/" + env.bundleFile;
            string dest = Path.Combine(BundlesDirectory, env.bundleFile);
            string tmp = dest + ".download";
            long expected = env.sizeBytes;
            bool rangeAllowed = true;
            int attempt = 0;

            while (runningDownloads >= MaxParallelDownloads)
            {
                job.status = "Queued - starts after the current download";
                yield return null;
            }
            runningDownloads++;

            EnsureDirectories();
            DLog($"START {env.id} url={url} expected={expected} partial={(File.Exists(tmp) ? new FileInfo(tmp).Length : 0)}");

            while (true)
            {
                attempt++;
                long have = File.Exists(tmp) ? new FileInfo(tmp).Length : 0L;
                if (!rangeAllowed || (expected > 0 && have > expected))
                {
                    if (have > 0) DLog($"discarding partial file ({have} bytes)");
                    SafeDelete(tmp);
                    have = 0;
                }

                job.status = attempt == 1 ? (have > 0 ? "Resuming download..." : "Connecting to cloud...") : $"Reconnecting ({attempt}/{MaxAttempts})...";
                bool resume = have > 0;
                bool rangeIgnored = false;
                bool stalled = false;
                long code;
                UnityWebRequest.Result result;
                string error;

                using (var req = new UnityWebRequest(url, UnityWebRequest.kHttpVerbGET))
                {
                    var handler = new DownloadHandlerFile(tmp, resume);
                    handler.removeFileOnAbort = false;
                    req.downloadHandler = handler;
                    req.timeout = 0; // no total limit - the stall watchdog below handles dead connections
                    if (resume) req.SetRequestHeader("Range", "bytes=" + have + "-");
                    DLog($"attempt {attempt}: GET {(resume ? "Range bytes=" + have + "-" : "full file")}");

                    var op = req.SendWebRequest();
                    ulong lastBytes = 0;
                    float lastChange = Time.realtimeSinceStartup;
                    float speedT = Time.realtimeSinceStartup;
                    ulong speedBytes = 0;
                    float lastLog = Time.realtimeSinceStartup;

                    while (!op.isDone)
                    {
                        float now = Time.realtimeSinceStartup;
                        ulong b = req.downloadedBytes;

                        if (resume && req.responseCode == 200)
                        {
                            // Server ignored the Range header: appending would corrupt the file -> start over.
                            rangeIgnored = true;
                            req.Abort();
                            break;
                        }

                        if (b != lastBytes)
                        {
                            lastBytes = b;
                            lastChange = now;
                            if (job.status != null && b > 0) job.status = null;
                        }
                        else if (now - lastChange > StallSeconds)
                        {
                            stalled = true;
                            DLog($"stalled: no data for {StallSeconds}s at {have + (long)b} bytes - reconnecting");
                            req.Abort();
                            break;
                        }

                        if (now - speedT >= 1f)
                        {
                            float inst = (b - speedBytes) / (now - speedT);
                            job.speed = job.speed <= 0f ? inst : Mathf.Lerp(job.speed, inst, 0.35f);
                            speedBytes = b;
                            speedT = now;
                        }

                        job.bytes = have + (long)b;
                        job.progress = expected > 0 ? Mathf.Clamp01(job.bytes / (float)expected) : req.downloadProgress;

                        if (now - lastLog > 10f)
                        {
                            lastLog = now;
                            DLog($"progress {job.bytes}/{expected} ({job.progress * 100f:F0}%) {job.speed / 1024f:F0} KB/s http={req.responseCode}");
                        }
                        yield return null;
                    }

                    code = req.responseCode;
                    result = req.result;
                    error = req.error;
                }

                long len = File.Exists(tmp) ? new FileInfo(tmp).Length : 0L;
                DLog($"attempt {attempt} ended: result={result} http={code} error='{error}' fileBytes={len} stalled={stalled} rangeIgnored={rangeIgnored}");

                if (rangeIgnored)
                {
                    rangeAllowed = false;
                    attempt--; // not a network failure
                    continue;
                }

                bool complete = false;
                if (!stalled && result == UnityWebRequest.Result.Success && (code == 200 || code == 206))
                {
                    complete = expected <= 0 || len >= expected || code == 200;
                    if (!complete) DLog($"server closed early ({len}/{expected}) - resuming");
                }
                else if (code == 416)
                {
                    // Range not satisfiable: the partial file is already complete (or bigger than the server copy)
                    if (expected <= 0 || len == expected) complete = true;
                    else { SafeDelete(tmp); DLog("416 with wrong size - restarting from 0"); }
                }
                else if (code == 404 || code == 403)
                {
                    SafeDelete(tmp);
                    Finish(job, null, $"world file not on the server (HTTP {code})");
                    yield break;
                }

                if (complete)
                {
                    try
                    {
                        if (loadedBundles.TryGetValue(env.bundleFile, out var existing) && existing != null)
                        {
                            existing.Unload(false);
                            loadedBundles.Remove(env.bundleFile);
                        }
                        if (File.Exists(dest)) File.Delete(dest);
                        File.Move(tmp, dest);
                    }
                    catch (Exception ex)
                    {
                        Finish(job, null, "could not save the world (" + ex.Message + ")");
                        yield break;
                    }
                    job.bytes = len;
                    job.progress = 1f;
                    DLog($"DONE {env.id}: {len} bytes -> {dest}");
                    Finish(job, dest, null);
                    yield break;
                }

                if (attempt >= MaxAttempts)
                {
                    string why = stalled ? "connection too slow / lost" : (string.IsNullOrEmpty(error) ? "network error" : error);
                    Finish(job, null, $"{why} - stopped at {Mathf.RoundToInt(job.progress * 100f)}%, tap again to resume");
                    yield break;
                }

                float wait = Mathf.Min(1.5f * attempt, 8f);
                job.status = $"Connection lost - retrying in {Mathf.CeilToInt(wait)} s ({attempt}/{MaxAttempts})";
                yield return new WaitForSecondsRealtime(wait);
            }
        }

        /// <summary>
        /// Walk map (walls/doors) for the world: always asks the VPS for the newest small .walk file,
        /// falls back to the cached copy when offline. No map = free movement (old behaviour).
        /// </summary>
        private IEnumerator LoadWalkGrid(EnvironmentInfo env, Transform worldRoot)
        {
            string dir = Path.Combine(Application.persistentDataPath, "walk");
            string cachePath = Path.Combine(dir, env.id + ".walk");
            byte[] data = null;
            string url = serverBaseUrl.TrimEnd('/') + "/walk/" + env.id + ".walk?t=" + DateTime.UtcNow.Ticks;
            using (UnityWebRequest req = UnityWebRequest.Get(url))
            {
                req.timeout = 8;
                yield return req.SendWebRequest();
                if (req.result == UnityWebRequest.Result.Success && req.downloadHandler.data != null && req.downloadHandler.data.Length > 28)
                {
                    data = req.downloadHandler.data;
                    try
                    {
                        Directory.CreateDirectory(dir);
                        File.WriteAllBytes(cachePath, data);
                    }
                    catch { }
                }
                else
                {
                    DLog($"walk map {env.id}: {(req.responseCode == 404 ? "none on server" : req.error)}");
                }
            }
            if (data == null && File.Exists(cachePath))
            {
                try { data = File.ReadAllBytes(cachePath); } catch { }
            }
            WalkCollision.SetGrid(data != null ? WalkGrid.Parse(data) : null, worldRoot, env.id);
        }

        private void LogWorldStats(string envId, GameObject world)
        {
            int total = 0, on = 0;
            long verts = 0;
            foreach (var r in world.GetComponentsInChildren<Renderer>(true))
            {
                total++;
                if (!r.enabled) continue;
                on++;
                var mf = r.GetComponent<MeshFilter>();
                if (mf != null && mf.sharedMesh != null) verts += mf.sharedMesh.vertexCount;
            }
            DLog($"world {envId}: renderers {on}/{total} visible, vertices {verts}");
        }

        private void Finish(DownloadJob job, string path, string error)
        {
            runningDownloads = Mathf.Max(0, runningDownloads - 1);
            job.path = path;
            job.error = error;
            job.status = null;
            job.done = true;
            if (!string.IsNullOrEmpty(error)) DLog("FAILED: " + error);
        }

        private static void SafeDelete(string path)
        {
            try { if (File.Exists(path)) File.Delete(path); } catch { }
        }

        private string downloadLogPath;

        private void DLog(string msg)
        {
            Debug.Log("[DownloadManager] " + msg);
            try
            {
                if (downloadLogPath == null) downloadLogPath = Path.Combine(Application.persistentDataPath, "download_log.txt");
                if (File.Exists(downloadLogPath) && new FileInfo(downloadLogPath).Length > 512 * 1024) File.Delete(downloadLogPath);
                File.AppendAllText(downloadLogPath, DateTime.Now.ToString("HH:mm:ss") + "  " + msg + "\n");
            }
            catch { }
        }

        public void PrepareEnvironmentWorld(EnvironmentInfo env, bool preferDownloadedBundle, Action<GameObject> onReady)
        {
            PrepareEnvironmentWorld(env, preferDownloadedBundle, onReady, null);
        }

        /// <summary>Loads + instantiates + visually repairs a world. onProgress(0..1, stage text) drives the loading screen.</summary>
        public void PrepareEnvironmentWorld(EnvironmentInfo env, bool preferDownloadedBundle, Action<GameObject> onReady, Action<float, string> onProgress)
        {
            StartCoroutine(PrepareEnvironmentRoutine(env, preferDownloadedBundle, onReady, onProgress, null));
        }

        /// <summary>Same as above; onFailed(reason) is called (instead of a placeholder world) when a cloud-only world could not be downloaded.</summary>
        public void PrepareEnvironmentWorld(EnvironmentInfo env, bool preferDownloadedBundle, Action<GameObject> onReady, Action<float, string> onProgress, Action<string> onFailed)
        {
            StartCoroutine(PrepareEnvironmentRoutine(env, preferDownloadedBundle, onReady, onProgress, onFailed));
        }

        private bool IsInsideApk(string bundleFile)
        {
            #if UNITY_ANDROID && !UNITY_EDITOR
            return ApkBundledFiles.Contains(bundleFile);
            #else
            return File.Exists(Path.Combine(Application.streamingAssetsPath, "bundles", bundleFile));
            #endif
        }

        private IEnumerator PrepareEnvironmentRoutine(EnvironmentInfo env, bool preferDownloadedBundle, Action<GameObject> onReady, Action<float, string> onProgress, Action<string> onFailed)
        {
            onProgress?.Invoke(0.03f, "Opening the dimension...");
            yield return null;

            if (LastLoadedWorld != null)
            {
                Destroy(LastLoadedWorld);
                LastLoadedWorld = null;
            }

            // Free GPU memory of worlds we are leaving (keeps the selected one cached)
            var toUnload = new List<string>();
            foreach (var kv in loadedBundles)
            {
                if (kv.Key != env.bundleFile) toUnload.Add(kv.Key);
            }
            foreach (var key in toUnload)
            {
                if (loadedBundles[key] != null) loadedBundles[key].Unload(true);
                loadedBundles.Remove(key);
            }
            if (toUnload.Count > 0)
            {
                yield return Resources.UnloadUnusedAssets();
            }

            LastLoadedEnvId = env.id;
            WalkCollision.SetGrid(null, null, env.id);
            AssetBundle bundle = null;

            if (loadedBundles.TryGetValue(env.bundleFile, out var cachedBundle) && cachedBundle != null)
            {
                bundle = cachedBundle;
            }
            else if (preferDownloadedBundle && IsEnvironmentDownloadedFromVPS(env.bundleFile))
            {
                AssetBundleCreateRequest bundleReq = AssetBundle.LoadFromFileAsync(GetLocalBundlePath(env.bundleFile));
                while (!bundleReq.isDone)
                {
                    onProgress?.Invoke(Mathf.Lerp(0.08f, 0.5f, bundleReq.progress), "Unpacking world from cloud cache...");
                    yield return null;
                }
                bundle = bundleReq.assetBundle;
                if (bundle == null)
                {
                    // Broken / truncated file from an older app version -> delete it so it is downloaded again
                    DLog($"cached {env.bundleFile} could not be opened - deleting it and downloading again");
                    SafeDelete(GetLocalBundlePath(env.bundleFile));
                }
            }

            // Priority 2: Load full HD AssetBundle bundled directly inside APK StreamingAssets/bundles/
            if (bundle == null && !string.IsNullOrEmpty(env.bundleFile) && IsInsideApk(env.bundleFile))
            {
                string streamingPath = Application.streamingAssetsPath.TrimEnd('/') + "/bundles/" + env.bundleFile;
                AssetBundleCreateRequest directReq = AssetBundle.LoadFromFileAsync(streamingPath);
                while (!directReq.isDone)
                {
                    onProgress?.Invoke(Mathf.Lerp(0.08f, 0.5f, directReq.progress), "Unpacking world data...");
                    yield return null;
                }
                bundle = directReq.assetBundle;

                // Android fallback if APK zip compressed StreamingAssets entry: extract cleanly once via UnityWebRequest
                if (bundle == null)
                {
                    string cacheDest = GetLocalBundlePath(env.bundleFile);
                    using (UnityWebRequest uwr = new UnityWebRequest(streamingPath, UnityWebRequest.kHttpVerbGET))
                    {
                        uwr.downloadHandler = new DownloadHandlerFile(cacheDest);
                        var op = uwr.SendWebRequest();
                        while (!op.isDone)
                        {
                            onProgress?.Invoke(Mathf.Lerp(0.1f, 0.4f, uwr.downloadProgress), "Extracting world data...");
                            yield return null;
                        }
                        if (uwr.result == UnityWebRequest.Result.Success && File.Exists(cacheDest))
                        {
                            AssetBundleCreateRequest extractedReq = AssetBundle.LoadFromFileAsync(cacheDest);
                            yield return extractedReq;
                            bundle = extractedReq.assetBundle;
                        }
                        if (bundle == null) SafeDelete(cacheDest);
                    }
                }
            }

            // Priority 3: not in the APK and not cached -> stream it from the VPS now
            if (bundle == null && !string.IsNullOrEmpty(env.bundleFile))
            {
                bool done = false;
                string savedPath = null;
                string dlError = null;
                string sizeText = !string.IsNullOrEmpty(env.sizeDisplay) ? env.sizeDisplay : "";
                DownloadEnvironment(env,
                    (p, bytes) =>
                    {
                        string extra = DescribeDownload(env.bundleFile);
                        onProgress?.Invoke(Mathf.Lerp(0.05f, 0.5f, p),
                            $"Downloading from cloud  {bytes / (1024f * 1024f):F1} / {sizeText}" + (string.IsNullOrEmpty(extra) ? "" : "\n" + extra));
                    },
                    (path) => { savedPath = path; done = true; },
                    (err) => { dlError = err; done = true; });
                while (!done) yield return null;
                if (!string.IsNullOrEmpty(savedPath))
                {
                    onProgress?.Invoke(0.5f, "Unpacking world...");
                    AssetBundleCreateRequest dl = AssetBundle.LoadFromFileAsync(savedPath);
                    yield return dl;
                    bundle = dl.assetBundle;
                    if (bundle == null)
                    {
                        DLog($"downloaded {env.bundleFile} is not a valid bundle - deleted");
                        SafeDelete(savedPath);
                        dlError = "the downloaded file was damaged, please try again";
                    }
                }

                if (bundle == null && onFailed != null)
                {
                    LastLoadedEnvId = null;
                    onFailed(string.IsNullOrEmpty(dlError) ? "download failed" : dlError);
                    yield break;
                }
            }

            if (bundle != null)
            {
                loadedBundles[env.bundleFile] = bundle;

                string[] assetNames = bundle.GetAllAssetNames();
                string prefabName = "";
                foreach (var name in assetNames)
                {
                    if (name.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase))
                    {
                        prefabName = name;
                        break;
                    }
                }

                if (!string.IsNullOrEmpty(prefabName))
                {
                    AssetBundleRequest assetReq = bundle.LoadAssetAsync<GameObject>(prefabName);
                    while (!assetReq.isDone)
                    {
                        onProgress?.Invoke(Mathf.Lerp(0.5f, 0.78f, assetReq.progress), "Loading HD textures & meshes...");
                        yield return null;
                    }

                    GameObject prefab = assetReq.asset as GameObject;
                    if (prefab != null)
                    {
                        onProgress?.Invoke(0.8f, "Building the world...");
                        yield return null;

                        var instOp = UnityEngine.Object.InstantiateAsync(prefab);
                        while (!instOp.isDone)
                        {
                            onProgress?.Invoke(Mathf.Lerp(0.8f, 0.9f, instOp.progress), "Building the world...");
                            yield return null;
                        }
                        GameObject world = (instOp.Result != null && instOp.Result.Length > 0) ? instOp.Result[0] : null;
                        if (world == null) world = Instantiate(prefab);

                        world.SetActive(false);
                        DontDestroyOnLoad(world);

                        onProgress?.Invoke(0.9f, "Mapping walls & doors...");
                        yield return LoadWalkGrid(env, world.transform);

                        onProgress?.Invoke(0.92f, "Tuning light, sky & materials...");
                        yield return null;
                        EnvironmentVisualFixer.Apply(world, env.id);
                        EnvironmentProfiles.Apply(env.id);
                        LogWorldStats(env.id, world);

                        LastLoadedWorld = world;
                        onProgress?.Invoke(1f, "Portal ready");
                        yield return null;
                        onReady?.Invoke(LastLoadedWorld);
                        yield break;
                    }
                }
            }

            // Priority 4: Built-in stylized fallback
            onProgress?.Invoke(0.9f, "Generating offline world...");
            yield return null;
            LastLoadedWorld = BuiltinEnvironmentFactory.CreateBuiltinWorld(env.id);
            LastLoadedWorld.SetActive(false);
            DontDestroyOnLoad(LastLoadedWorld);
            EnvironmentProfiles.Apply(env.id);
            onProgress?.Invoke(1f, "Portal ready");
            onReady?.Invoke(LastLoadedWorld);
        }

        private string GetLocalFallbackManifest()
        {
            return @"{
              ""version"": 2,
              ""baseUrl"": ""http://207.180.237.3/bundles/"",
              ""thumbnailUrl"": ""http://207.180.237.3/thumbnails/"",
              ""environments"": [
                {
                  ""id"": ""fantasy_adventure"",
                  ""name"": ""Fantasy Adventure"",
                  ""biomeTag"": ""ENCHANTED FOREST"",
                  ""description"": ""Stylized waterfalls, lush meadows, birch & spruce forest and glowing crystals"",
                  ""bundleFile"": ""fantasy_adventure.bundle"",
                  ""thumbnailFile"": ""fantasy_adventure.png"",
                  ""sizeBytes"": 7320142,
                  ""sizeDisplay"": ""7.0 MB"",
                  ""version"": 2,
                  ""hash"": """"
                },
                {
                  ""id"": ""dark_city"",
                  ""name"": ""Dark City 2: Cyberpunk"",
                  ""biomeTag"": ""NEON METROPOLIS"",
                  ""description"": ""Futuristic rainy cyber streets, soaring skyscrapers and glowing neon billboards"",
                  ""bundleFile"": ""dark_city.bundle"",
                  ""thumbnailFile"": ""dark_city.png"",
                  ""sizeBytes"": 118699253,
                  ""sizeDisplay"": ""113.2 MB"",
                  ""version"": 2,
                  ""hash"": """"
                },
                {
                  ""id"": ""winter_valley"",
                  ""name"": ""Winter Environment"",
                  ""biomeTag"": ""FROZEN ALPINE"",
                  ""description"": ""Snow-blanketed pine forest, frosted boulders and crisp alpine trails"",
                  ""bundleFile"": ""winter_valley.bundle"",
                  ""thumbnailFile"": ""winter_valley.png"",
                  ""sizeBytes"": 27865555,
                  ""sizeDisplay"": ""26.6 MB"",
                  ""version"": 2,
                  ""hash"": """"
                },
                {
                  ""id"": ""rocky_desert"",
                  ""name"": ""Rocky Desert Canyon"",
                  ""biomeTag"": ""SUNSET CANYON"",
                  ""description"": ""Sunlit terracotta dunes, towering sandstone cliffs and arid canyon mesas"",
                  ""bundleFile"": ""rocky_desert.bundle"",
                  ""thumbnailFile"": ""rocky_desert.png"",
                  ""sizeBytes"": 23464658,
                  ""sizeDisplay"": ""22.4 MB"",
                  ""version"": 2,
                  ""hash"": """"
                }
              ]
            }";
        }
    }
}
