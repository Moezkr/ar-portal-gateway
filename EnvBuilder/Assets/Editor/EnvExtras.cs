using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace EnvBuilder
{
    /// <summary>
    /// Extras for already-built worlds (no bundle rebuild, no big upload):
    ///  1. WALK GRID  ServerData/walk/&lt;id&gt;.walk - a 15 cm top-down map of where you can walk at the spawn floor level:
    ///     walls, railings, machines, closed areas and holes block you; door leaves (objects named *door*/*gate*/*hatch*)
    ///     do NOT, so you can only leave a room through its doors. Debug picture: ServerData/walk_&lt;id&gt;.png
    ///  2. COVER (optional) ServerData/thumbnails/&lt;id&gt;_v2.png - picks the best-looking view automatically
    ///     (open view, contrast, colour, no empty sky) with the app's lighting. Candidates: ServerData/thumbcands_&lt;id&gt;.png
    /// Command line: -executeMethod EnvBuilder.EnvExtras.BuildAllFromCommandLine
    /// </summary>
    public static class EnvExtras
    {
        private const string OutDir = "ServerData";
        private const float Cell = 0.15f;
        private const float ObsLow = 0.35f, ObsHigh = 1.85f;     // anything in this height band blocks you
        private const float FloorLow = -0.6f, FloorHigh = 0.3f;  // a floor must exist in this band
        private const byte Void = 0, Floor = 1, Blocked = 2, DoorCell = 3;

        private static readonly Regex DoorRx = new Regex("door|gate|hatch|shutter", RegexOptions.IgnoreCase);
        private static readonly Regex NotDoorRx = new Regex("frame|wall|arch|outdoor|light|lamp|sign|button|console|switch|trim|rail", RegexOptions.IgnoreCase);
        private static readonly Regex CharacterRx = new Regex("character|player|npc|robot|enemy|fpc|firstperson|first person", RegexOptions.IgnoreCase);

        private class Job
        {
            public string id, scene, spawn;
            public bool cover;
            public Color ambSky, ambGround, fog;
        }

        private static readonly Job[] Jobs =
        {
            new Job { id = "scifi_space", scene = "Assets/SciFi_level_Pack1/SciFi_level_Pack1_demolevel.unity", spawn = "4.1,0,-1.3,-90", cover = false,
                ambSky = new Color(0.36f, 0.40f, 0.55f), ambGround = new Color(0.16f, 0.17f, 0.22f), fog = new Color(0.04f, 0.04f, 0.10f) },
            new Job { id = "scifi_base", scene = "Assets/SCI_FI_MODULAR/SCENES/Modular_Base_Demo1.unity", spawn = "14.24,0,3.05,-90", cover = false,
                ambSky = new Color(0.40f, 0.44f, 0.52f), ambGround = new Color(0.17f, 0.18f, 0.21f), fog = new Color(0.06f, 0.07f, 0.10f) },
        };

        // grid state
        private static float minX, minZ;
        private static int W, H;
        private static bool[] floorMap, blockMap, doorMap;

        public static void BuildAllFromCommandLine()
        {
            Directory.CreateDirectory(OutDir + "/walk");
            Directory.CreateDirectory(OutDir + "/thumbnails");
            int failed = 0;
            foreach (var job in Jobs)
            {
                try
                {
                    BuildOne(job);
                }
                catch (Exception e)
                {
                    failed++;
                    EnvBundleBuilder.Log("EXTRAS FAILED " + job.id + ": " + e);
                }
            }
            try
            {
                EnvBundleBuilder.WriteManifest();
            }
            catch (Exception e)
            {
                failed++;
                EnvBundleBuilder.Log("MANIFEST FAILED: " + e.Message);
            }
            EnvBundleBuilder.Log("EXTRAS DONE, failed " + failed);
            if (Application.isBatchMode) EditorApplication.Exit(failed == 0 ? 0 : 1);
        }

        private static void BuildOne(Job job)
        {
            EnvBundleBuilder.Log("===== EXTRAS " + job.id + " =====");
            EditorSceneManager.OpenScene(job.scene, OpenSceneMode.Single);
            var renderers = UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);

            // same spawn as the bundle build -> same coordinates as the world prefab
            Vector3 spawnPos;
            float spawnYaw;
            EnvBundleBuilder.spawnRootToSkip = null;
            if (!string.IsNullOrEmpty(job.spawn))
            {
                var p = job.spawn.Split(',').Select(x => float.Parse(x, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
                spawnPos = new Vector3(p[0], p[1], p[2]);
                spawnYaw = p.Length > 3 ? p[3] : 0f;
            }
            else
            {
                EnvBundleBuilder.FindSpawn(renderers, out spawnPos, out spawnYaw);
            }
            Quaternion align = Quaternion.Euler(0f, -spawnYaw, 0f);
            Matrix4x4 toAligned = Matrix4x4.TRS(-(align * spawnPos), align, Vector3.one);
            EnvBundleBuilder.Log($"spawn {spawnPos} yaw {spawnYaw}");

            BuildWalkGrid(job, renderers, toAligned);

            if (job.cover) RenderCover(job);
        }

        // ================================================================== WALK GRID

        private static void BuildWalkGrid(Job job, Renderer[] renderers, Matrix4x4 toAligned)
        {
            var skip = new HashSet<Renderer>();
            foreach (var lg in UnityEngine.Object.FindObjectsByType<LODGroup>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                LOD[] lods = lg.GetLODs();
                for (int i = 1; i < lods.Length; i++)
                {
                    foreach (var r in lods[i].renderers) if (r != null) skip.Add(r);
                }
            }

            var used = new List<MeshRenderer>();
            var doorNames = new SortedSet<string>();
            var isDoor = new HashSet<MeshRenderer>();
            bool boundsInit = false;
            float bx0 = 0, bx1 = 0, bz0 = 0, bz1 = 0;
            foreach (var r in renderers)
            {
                var mr = r as MeshRenderer;
                if (mr == null || !mr.enabled || skip.Contains(r)) continue;
                if (EnvBundleBuilder.spawnRootToSkip != null && mr.transform.IsChildOf(EnvBundleBuilder.spawnRootToSkip)) continue;
                if (CharacterRx.IsMatch(mr.transform.root.name) && mr.transform.root.GetComponentsInChildren<Renderer>(true).Length < 50) continue;
                var mf = mr.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null) continue;

                // aligned bounds (8 corners)
                Bounds wb = mr.bounds;
                float ymin = float.MaxValue, ymax = float.MinValue, xmin = float.MaxValue, xmax = float.MinValue, zmin = float.MaxValue, zmax = float.MinValue;
                for (int c = 0; c < 8; c++)
                {
                    Vector3 corner = new Vector3((c & 1) == 0 ? wb.min.x : wb.max.x, (c & 2) == 0 ? wb.min.y : wb.max.y, (c & 4) == 0 ? wb.min.z : wb.max.z);
                    Vector3 a = toAligned.MultiplyPoint3x4(corner);
                    ymin = Mathf.Min(ymin, a.y); ymax = Mathf.Max(ymax, a.y);
                    xmin = Mathf.Min(xmin, a.x); xmax = Mathf.Max(xmax, a.x);
                    zmin = Mathf.Min(zmin, a.z); zmax = Mathf.Max(zmax, a.z);
                }
                if (ymax < FloorLow || ymin > ObsHigh) continue; // nowhere near the walking level
                used.Add(mr);
                if (!boundsInit) { bx0 = xmin; bx1 = xmax; bz0 = zmin; bz1 = zmax; boundsInit = true; }
                else { bx0 = Mathf.Min(bx0, xmin); bx1 = Mathf.Max(bx1, xmax); bz0 = Mathf.Min(bz0, zmin); bz1 = Mathf.Max(bz1, zmax); }

                if (IsDoorRenderer(mr.transform))
                {
                    isDoor.Add(mr);
                    doorNames.Add(mr.name);
                }
            }
            bx0 = Mathf.Max(bx0, -300f); bz0 = Mathf.Max(bz0, -300f);
            bx1 = Mathf.Min(bx1, 300f); bz1 = Mathf.Min(bz1, 300f);
            minX = Mathf.Min(bx0, -3f) - 1f;
            minZ = Mathf.Min(bz0, -3f) - 1f;
            W = Mathf.CeilToInt((Mathf.Max(bx1, 3f) + 1f - minX) / Cell);
            H = Mathf.CeilToInt((Mathf.Max(bz1, 3f) + 1f - minZ) / Cell);
            floorMap = new bool[W * H];
            blockMap = new bool[W * H];
            doorMap = new bool[W * H];
            EnvBundleBuilder.Log($"walk grid {W}x{H} cells ({W * Cell:F0} x {H * Cell:F0} m), renderers near floor level {used.Count}, door pieces {isDoor.Count}");
            EnvBundleBuilder.Log("door pieces (walk-through): " + string.Join(", ", doorNames.Take(60)));

            var cache = new Dictionary<Mesh, (Vector3[] v, int[] t)>();
            long tris = 0;
            var poly = new List<Vector3>(8);
            var tmp = new List<Vector3>(8);
            foreach (var mr in used)
            {
                Mesh mesh = mr.GetComponent<MeshFilter>().sharedMesh;
                if (!cache.TryGetValue(mesh, out var data))
                {
                    data = (mesh.vertices, mesh.triangles);
                    cache[mesh] = data;
                }
                bool door = isDoor.Contains(mr);
                Matrix4x4 m = toAligned * mr.localToWorldMatrix;
                var v = data.v;
                var t = data.t;
                for (int i = 0; i + 2 < t.Length; i += 3)
                {
                    Vector3 a = m.MultiplyPoint3x4(v[t[i]]);
                    Vector3 b = m.MultiplyPoint3x4(v[t[i + 1]]);
                    Vector3 c = m.MultiplyPoint3x4(v[t[i + 2]]);
                    float ylo = Mathf.Min(a.y, Mathf.Min(b.y, c.y));
                    float yhi = Mathf.Max(a.y, Mathf.Max(b.y, c.y));
                    if (yhi < FloorLow || ylo > ObsHigh) continue;
                    tris++;
                    Vector3 n = Vector3.Cross(b - a, c - a);
                    float len = n.magnitude;
                    if (len < 1e-9f) continue;
                    float ny = Mathf.Abs(n.y / len);

                    // floor: upward-ish surface at the walking level
                    if (ny > 0.4f && yhi >= FloorLow && ylo <= FloorHigh)
                    {
                        ClipSlab(a, b, c, FloorLow, FloorHigh, poly, tmp);
                        if (poly.Count >= 3) Raster(poly, floorMap, true);
                    }
                    // obstacle: wall-ish surface crossing the body height band (door leaves never block)
                    if (!door && ny < 0.7f && yhi >= ObsLow && ylo <= ObsHigh)
                    {
                        ClipSlab(a, b, c, ObsLow, ObsHigh, poly, tmp);
                        if (poly.Count >= 2) Raster(poly, blockMap, ny > 0.2f);
                    }
                    else if (door && ny < 0.7f && yhi >= ObsLow && ylo <= ObsHigh)
                    {
                        ClipSlab(a, b, c, ObsLow, ObsHigh, poly, tmp);
                        if (poly.Count >= 2) Raster(poly, doorMap, false);
                    }
                }
            }

            // combine
            var grid = new byte[W * H];
            int walk = 0, blocked = 0;
            for (int i = 0; i < grid.Length; i++)
            {
                if (blockMap[i]) { grid[i] = Blocked; blocked++; }
                else if (doorMap[i]) { grid[i] = DoorCell; walk++; }
                else if (floorMap[i]) { grid[i] = Floor; walk++; }
            }
            // the portal stands at the spawn: always keep a free lane through it (both sides of the door)
            for (float x = -0.9f; x <= 0.9f; x += Cell * 0.5f)
            {
                for (float z = -2.5f; z <= 1.2f; z += Cell * 0.5f)
                {
                    int ix = Mathf.FloorToInt((x - minX) / Cell), iz = Mathf.FloorToInt((z - minZ) / Cell);
                    if (ix >= 0 && iz >= 0 && ix < W && iz < H) grid[iz * W + ix] = Floor;
                }
            }

            // write: header + RLE (value byte, run uint16)
            string path = OutDir + "/walk/" + job.id + ".walk";
            using (var fs = new FileStream(path, FileMode.Create))
            using (var bw = new BinaryWriter(fs))
            {
                bw.Write(0x4B4C4157); // "WALK"
                bw.Write(1);
                bw.Write(Cell);
                bw.Write(minX);
                bw.Write(minZ);
                bw.Write(W);
                bw.Write(H);
                int i = 0;
                while (i < grid.Length)
                {
                    byte val = grid[i];
                    int run = 1;
                    while (i + run < grid.Length && grid[i + run] == val && run < 65535) run++;
                    bw.Write(val);
                    bw.Write((ushort)run);
                    i += run;
                }
            }
            EnvBundleBuilder.Log($"WALK|{job.id}|{new FileInfo(path).Length} bytes|walkable {walk * Cell * Cell:F0} m2|blocked {blocked * Cell * Cell:F0} m2|triangles {tris}");
            lastGrid = grid;
            WriteWalkPicture(job.id, grid);
        }

        private static byte[] lastGrid;

        private static bool IsDoorRenderer(Transform t)
        {
            string own = t.name;
            if (DoorRx.IsMatch(own)) return !NotDoorRx.IsMatch(own);
            if (NotDoorRx.IsMatch(own)) return false;
            Transform p = t.parent;
            if (p != null && DoorRx.IsMatch(p.name) && !NotDoorRx.IsMatch(p.name)) return true;
            return false;
        }

        /// <summary>Clips triangle abc to lo &lt;= y &lt;= hi (Sutherland-Hodgman).</summary>
        private static void ClipSlab(Vector3 a, Vector3 b, Vector3 c, float lo, float hi, List<Vector3> outPoly, List<Vector3> tmp)
        {
            tmp.Clear();
            tmp.Add(a); tmp.Add(b); tmp.Add(c);
            ClipPlane(tmp, outPoly, lo, true);
            ClipPlane(outPoly, tmp, hi, false);
            outPoly.Clear();
            outPoly.AddRange(tmp);
        }

        private static void ClipPlane(List<Vector3> src, List<Vector3> dst, float h, bool keepAbove)
        {
            dst.Clear();
            int n = src.Count;
            for (int i = 0; i < n; i++)
            {
                Vector3 p = src[i], q = src[(i + 1) % n];
                bool pin = keepAbove ? p.y >= h : p.y <= h;
                bool qin = keepAbove ? q.y >= h : q.y <= h;
                if (pin) dst.Add(p);
                if (pin != qin)
                {
                    float k = (h - p.y) / (q.y - p.y);
                    dst.Add(Vector3.Lerp(p, q, k));
                }
            }
        }

        /// <summary>Marks the XZ projection of a convex polygon: its outline always, its area when fill is true.</summary>
        private static void Raster(List<Vector3> poly, bool[] map, bool fill)
        {
            int n = poly.Count;
            float x0 = float.MaxValue, x1 = float.MinValue, z0 = float.MaxValue, z1 = float.MinValue;
            for (int i = 0; i < n; i++)
            {
                Vector3 p = poly[i], q = poly[(i + 1) % n];
                x0 = Mathf.Min(x0, p.x); x1 = Mathf.Max(x1, p.x); z0 = Mathf.Min(z0, p.z); z1 = Mathf.Max(z1, p.z);
                float dist = Mathf.Sqrt((q.x - p.x) * (q.x - p.x) + (q.z - p.z) * (q.z - p.z));
                int steps = Mathf.Max(1, Mathf.CeilToInt(dist / (Cell * 0.5f)));
                for (int s = 0; s <= steps; s++)
                {
                    float k = s / (float)steps;
                    Mark(map, Mathf.Lerp(p.x, q.x, k), Mathf.Lerp(p.z, q.z, k));
                }
            }
            if (!fill) return;
            int ix0 = Mathf.Max(0, Mathf.FloorToInt((x0 - minX) / Cell)), ix1 = Mathf.Min(W - 1, Mathf.FloorToInt((x1 - minX) / Cell));
            int iz0 = Mathf.Max(0, Mathf.FloorToInt((z0 - minZ) / Cell)), iz1 = Mathf.Min(H - 1, Mathf.FloorToInt((z1 - minZ) / Cell));
            if ((long)(ix1 - ix0 + 1) * (iz1 - iz0 + 1) > 4000000) return;
            // orientation of the projected polygon
            float area = 0f;
            for (int i = 0; i < n; i++)
            {
                Vector3 p = poly[i], q = poly[(i + 1) % n];
                area += p.x * q.z - q.x * p.z;
            }
            if (Mathf.Abs(area) < 1e-6f) return;
            float sign = Mathf.Sign(area);
            for (int iz = iz0; iz <= iz1; iz++)
            {
                float cz = minZ + (iz + 0.5f) * Cell;
                for (int ix = ix0; ix <= ix1; ix++)
                {
                    float cx = minX + (ix + 0.5f) * Cell;
                    bool inside = true;
                    for (int i = 0; i < n && inside; i++)
                    {
                        Vector3 p = poly[i], q = poly[(i + 1) % n];
                        float cr = (q.x - p.x) * (cz - p.z) - (q.z - p.z) * (cx - p.x);
                        if (cr * sign < 0f) inside = false;
                    }
                    if (inside) map[iz * W + ix] = true;
                }
            }
        }

        private static void Mark(bool[] map, float x, float z)
        {
            int ix = Mathf.FloorToInt((x - minX) / Cell), iz = Mathf.FloorToInt((z - minZ) / Cell);
            if (ix >= 0 && iz >= 0 && ix < W && iz < H) map[iz * W + ix] = true;
        }

        private static void WriteWalkPicture(string id, byte[] grid)
        {
            int scale = Mathf.Max(1, Mathf.CeilToInt(Mathf.Max(W, H) / 2000f));
            int pw = Mathf.CeilToInt(W / (float)scale), ph = Mathf.CeilToInt(H / (float)scale);
            var px = new Color32[pw * ph];
            var colors = new[] { new Color32(14, 15, 20, 255), new Color32(70, 150, 95, 255), new Color32(205, 60, 50, 255), new Color32(70, 130, 230, 255) };
            int[] prio = { 0, 1, 3, 2 };
            for (int y = 0; y < ph; y++)
            {
                for (int x = 0; x < pw; x++)
                {
                    byte best = 0;
                    for (int sy = 0; sy < scale; sy++)
                    {
                        for (int sx = 0; sx < scale; sx++)
                        {
                            int gx = x * scale + sx, gy = y * scale + sy;
                            if (gx >= W || gy >= H) continue;
                            byte v = grid[gy * W + gx];
                            if (prio[v] > prio[best]) best = v;
                        }
                    }
                    px[y * pw + x] = colors[best];
                }
            }
            // spawn / portal marker
            int sxp = Mathf.FloorToInt((0f - minX) / Cell / scale), szp = Mathf.FloorToInt((0f - minZ) / Cell / scale);
            for (int d = -6; d <= 6; d++)
            {
                SetPx(px, pw, ph, sxp + d, szp, new Color32(255, 255, 255, 255));
                SetPx(px, pw, ph, sxp, szp + d, new Color32(255, 255, 255, 255));
                SetPx(px, pw, ph, sxp, szp + Mathf.Abs(d) + 6, new Color32(255, 230, 0, 255)); // facing +Z
            }
            var tex = new Texture2D(pw, ph, TextureFormat.RGBA32, false);
            tex.SetPixels32(px);
            tex.Apply();
            File.WriteAllBytes(OutDir + "/walk_" + id + ".png", tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
        }

        private static void SetPx(Color32[] px, int w, int h, int x, int y, Color32 c)
        {
            if (x >= 0 && y >= 0 && x < w && y < h) px[y * w + x] = c;
        }

        // ================================================================== COVER PICTURE

        private struct Cand
        {
            public Vector3 pos;
            public float yaw, pitch, geo, score;
        }

        private static void RenderCover(Job job)
        {
            string prefabPath = "Assets/_Gen/" + job.id + "/World_" + job.id + ".prefab";
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            if (prefab == null)
            {
                EnvBundleBuilder.Log("cover: prefab missing " + prefabPath);
                return;
            }
            foreach (var g in SceneManager.GetActiveScene().GetRootGameObjects()) g.SetActive(false);
            var world = (GameObject)UnityEngine.Object.Instantiate(prefab);
            world.transform.position = Vector3.zero;
            world.transform.rotation = Quaternion.identity;

            // app-like look: stencil off, profile ambient, soft fog, weak sun, kept point lights
            var mats = new HashSet<Material>();
            foreach (var r in world.GetComponentsInChildren<Renderer>(true))
            {
                foreach (var m in r.sharedMaterials) if (m != null && m.HasProperty("_StencilComp")) mats.Add(m);
            }
            var oldComp = mats.ToDictionary(mm => mm, mm => mm.GetInt("_StencilComp"));
            foreach (var m in mats) m.SetInt("_StencilComp", (int)CompareFunction.Always);
            Shader.SetGlobalFloat("_PortalExposure", 1.15f);
            Shader.SetGlobalColor("_PortalAmbientSky", job.ambSky);
            Shader.SetGlobalColor("_PortalAmbientGround", job.ambGround);
            Shader.SetGlobalColor("_PortalFogColor", job.fog);
            Shader.SetGlobalVector("_PortalFogParams", new Vector4(0.014f, 12f, 0.6f, 0f));
            Shader.SetGlobalVector("_PortalSunDir", new Vector4(0.3f, 0.8f, 0.4f, 0f));
            Shader.SetGlobalColor("_PortalSunColor", new Color(0.75f, 0.85f, 1f));
            var sunGo = new GameObject("CoverSun");
            var sun = sunGo.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = new Color(0.75f, 0.85f, 1f);
            sun.intensity = 0.45f;
            sun.shadows = LightShadows.Soft;
            sunGo.transform.rotation = Quaternion.Euler(60f, 35f, 0f);

            var camGo = new GameObject("CoverCam");
            var cam = camGo.AddComponent<Camera>();
            cam.fieldOfView = 68f;
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 400f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            var sky = world.transform.Find("SkyDome_360VR");

            List<Cand> cands = MakeCandidates(job.id);
            string posePath = OutDir + "/thumbpose_" + job.id + ".txt";
            if (File.Exists(posePath))
            {
                // manual override: x,z,yaw,pitch[,height]
                var p = File.ReadAllText(posePath).Trim().Split(',').Select(x => float.Parse(x, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
                cands = new List<Cand> { new Cand { pos = new Vector3(p[0], p.Length > 4 ? p[4] : 1.65f, p[1]), yaw = p[2], pitch = p[3], geo = 1f } };
                EnvBundleBuilder.Log("cover: manual pose " + string.Join(",", p));
            }

            // score every candidate on a small render (sky hidden -> magenta shows empty space)
            if (sky != null) sky.gameObject.SetActive(false);
            cam.backgroundColor = new Color(1f, 0f, 1f);
            for (int i = 0; i < cands.Count; i++)
            {
                var c = cands[i];
                cam.transform.position = c.pos;
                cam.transform.rotation = Quaternion.Euler(c.pitch, c.yaw, 0f);
                var shot = Shoot(cam, 320, 180, 1);
                c.score = ScoreImage(shot.GetPixels32()) + 0.25f * c.geo;
                cands[i] = c;
                UnityEngine.Object.DestroyImmediate(shot);
            }
            if (sky != null) sky.gameObject.SetActive(true);
            cam.backgroundColor = new Color(0.02f, 0.03f, 0.06f);
            cands = cands.OrderByDescending(x => x.score).ToList();

            // contact sheet of the 12 best (row-major, best first)
            int sheetN = Mathf.Min(12, cands.Count);
            var sheet = new Texture2D(4 * 320, 3 * 180, TextureFormat.RGB24, false);
            var sb = new StringBuilder();
            for (int i = 0; i < sheetN; i++)
            {
                var c = cands[i];
                cam.transform.position = c.pos;
                cam.transform.rotation = Quaternion.Euler(c.pitch, c.yaw, 0f);
                var shot = Shoot(cam, 320, 180, 2);
                sheet.SetPixels((i % 4) * 320, (2 - i / 4) * 180, 320, 180, shot.GetPixels());
                UnityEngine.Object.DestroyImmediate(shot);
                sb.Append($"#{i} pose={c.pos.x:F2},{c.pos.z:F2},{c.yaw:F0},{c.pitch:F0},{c.pos.y:F2} score={c.score:F3}; ");
            }
            sheet.Apply();
            File.WriteAllBytes(OutDir + "/thumbcands_" + job.id + ".png", sheet.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(sheet);
            EnvBundleBuilder.Log("cover candidates " + job.id + ": " + sb);

            if (cands.Count > 0)
            {
                var best = cands[0];
                cam.transform.position = best.pos;
                cam.transform.rotation = Quaternion.Euler(best.pitch, best.yaw, 0f);
                var final = Shoot(cam, 1280, 720, 8);
                string outPath = OutDir + "/thumbnails/" + job.id + "_v2.png";
                File.WriteAllBytes(outPath, final.EncodeToPNG());
                UnityEngine.Object.DestroyImmediate(final);
                EnvBundleBuilder.Log($"COVER|{job.id}|{outPath}|pose {best.pos.x:F2},{best.pos.z:F2},{best.yaw:F0},{best.pitch:F0}|score {best.score:F3}");
            }

            foreach (var kv in oldComp) kv.Key.SetInt("_StencilComp", kv.Value);
            UnityEngine.Object.DestroyImmediate(camGo);
            UnityEngine.Object.DestroyImmediate(sunGo);
            UnityEngine.Object.DestroyImmediate(world);
        }

        /// <summary>Eye-height spots with room around them, looking down long open lines of sight.</summary>
        private static List<Cand> MakeCandidates(string id)
        {
            var result = new List<Cand>();
            byte[] g = lastGrid;
            if (g == null) return result;

            // clearance (cells) to the nearest wall / hole: multi-source BFS
            var dist = new int[W * H];
            var q = new Queue<int>();
            for (int i = 0; i < g.Length; i++)
            {
                if (g[i] == Floor || g[i] == DoorCell) dist[i] = int.MaxValue;
                else { dist[i] = 0; q.Enqueue(i); }
            }
            while (q.Count > 0)
            {
                int i = q.Dequeue();
                int x = i % W, z = i / W, d = dist[i] + 1;
                if (d > 40) continue;
                if (x > 0 && dist[i - 1] > d) { dist[i - 1] = d; q.Enqueue(i - 1); }
                if (x < W - 1 && dist[i + 1] > d) { dist[i + 1] = d; q.Enqueue(i + 1); }
                if (z > 0 && dist[i - W] > d) { dist[i - W] = d; q.Enqueue(i - W); }
                if (z < H - 1 && dist[i + W] > d) { dist[i + W] = d; q.Enqueue(i + W); }
            }

            var all = new List<Cand>();
            int stride = 5;
            for (int z = 1; z < H - 1; z += stride)
            {
                for (int x = 1; x < W - 1; x += stride)
                {
                    int i = z * W + x;
                    if (g[i] != Floor || dist[i] < 7) continue; // >= ~1 m from walls
                    float px = minX + (x + 0.5f) * Cell, pz = minZ + (z + 0.5f) * Cell;
                    for (int k = 0; k < 8; k++)
                    {
                        float yaw = k * 45f;
                        float depth = RayDepth(g, px, pz, yaw, 40f);
                        if (depth < 7f) continue;
                        float geo = Mathf.Min(depth, 28f) / 28f + Mathf.Min(dist[i], 25) / 50f;
                        all.Add(new Cand { pos = new Vector3(px, 1.65f, pz), yaw = yaw, pitch = 4f, geo = geo });
                    }
                }
            }
            // best geometric candidates, spread out (>= 6 m apart)
            foreach (var c in all.OrderByDescending(x => x.geo))
            {
                bool near = result.Any(o => (o.pos - c.pos).sqrMagnitude < 36f);
                if (near) continue;
                result.Add(c);
                if (result.Count >= 36) break;
            }
            // the spawn view is always a candidate too
            result.Add(new Cand { pos = new Vector3(0f, 1.65f, 0.3f), yaw = 0f, pitch = 4f, geo = 0.3f });
            EnvBundleBuilder.Log($"cover: {all.Count} open views found, testing {result.Count}");
            return result;
        }

        private static float RayDepth(byte[] g, float x, float z, float yaw, float max)
        {
            float dx = Mathf.Sin(yaw * Mathf.Deg2Rad), dz = Mathf.Cos(yaw * Mathf.Deg2Rad);
            for (float d = 0f; d < max; d += Cell)
            {
                int ix = Mathf.FloorToInt((x + dx * d - minX) / Cell), iz = Mathf.FloorToInt((z + dz * d - minZ) / Cell);
                if (ix < 0 || iz < 0 || ix >= W || iz >= H) return d;
                byte v = g[iz * W + ix];
                if (v == Blocked || v == Void) return d;
            }
            return max;
        }

        /// <summary>Higher = nicer cover: contrast, colour, detail; penalties for empty space and blown-out / black areas.</summary>
        private static float ScoreImage(Color32[] px)
        {
            int n = px.Length, open = 0, over = 0, under = 0, edges = 0;
            double sum = 0, sum2 = 0, sat = 0;
            var lum = new float[n];
            for (int i = 0; i < n; i++)
            {
                Color32 c = px[i];
                if (c.r > 235 && c.g < 30 && c.b > 235) { open++; lum[i] = -1f; continue; }
                float r = c.r / 255f, g = c.g / 255f, b = c.b / 255f;
                float l = 0.2126f * r + 0.7152f * g + 0.0722f * b;
                lum[i] = l;
                sum += l; sum2 += l * l;
                float mx = Mathf.Max(r, Mathf.Max(g, b)), mn = Mathf.Min(r, Mathf.Min(g, b));
                sat += mx > 0.001f ? (mx - mn) / mx : 0f;
                if (l > 0.88f) over++;
                if (l < 0.05f) under++;
            }
            int solid = Mathf.Max(1, n - open);
            double mean = sum / solid;
            double std = Math.Sqrt(Math.Max(0, sum2 / solid - mean * mean));
            const int w = 320;
            for (int i = w; i < n - 1; i++)
            {
                if (lum[i] < 0 || lum[i + 1] < 0 || lum[i - w] < 0) continue;
                if (Mathf.Abs(lum[i] - lum[i + 1]) + Mathf.Abs(lum[i] - lum[i - w]) > 0.12f) edges++;
            }
            float fOpen = open / (float)n;
            float midTone = 1f - Mathf.Abs((float)mean - 0.42f) * 1.6f;
            return (float)(1.6 * std + 0.9 * (sat / solid) + 0.8 * edges / (float)n + 0.4 * midTone
                           - 2.2 * fOpen - 1.2 * over / (float)n - 0.7 * under / (float)n);
        }

        private static Texture2D Shoot(Camera cam, int w, int h, int aa)
        {
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32) { antiAliasing = aa };
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            tex.Apply();
            RenderTexture.active = null;
            cam.targetTexture = null;
            UnityEngine.Object.DestroyImmediate(rt);
            return tex;
        }
    }
}
