using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace EnvBuilder
{
    /// <summary>Caps texture sizes and uses fast ASTC compression so 1-3 GB packs import quickly and bundles stay mobile sized.</summary>
    public class CapTextureImport : AssetPostprocessor
    {
        private void OnPreprocessTexture()
        {
            var ti = assetImporter as TextureImporter;
            if (ti == null) return;
            if (ti.maxTextureSize > 2048) ti.maxTextureSize = 2048;
            var a = ti.GetPlatformTextureSettings("Android");
            a.overridden = true;
            a.maxTextureSize = 2048;
            a.format = TextureImporterFormat.Automatic;
            a.compressionQuality = 0;
            ti.SetPlatformTextureSettings(a);
        }
    }

    /// <summary>
    /// Turns a demo scene of an Asset Store environment pack into one optimized AR-portal world AssetBundle:
    /// LOD0 only, meshes merged per material and per 24 m cell, materials converted (albedo, tiling, normal map,
    /// emission, alpha-cutout, smoothness) from Built-in / URP / HDRP to ARPortal/PortalStencilStandard,
    /// point + spot lights kept, sky dome added, spawn aligned to the portal, thumbnail rendered.
    /// Command line:
    ///   -executeMethod EnvBuilder.EnvBundleBuilder.ListScenes
    ///   -executeMethod EnvBuilder.EnvBundleBuilder.BuildFromCommandLine -envId scifi_space -scene "Assets/.../Demo.unity" [-spawn "x,y,z,yaw"]
    /// </summary>
    public static class EnvBundleBuilder
    {
        private const string GenRoot = "Assets/_Gen";
        private const string OutDir = "ServerData";
        private const float CellSize = 24f;

        private static readonly Dictionary<Material, Material> converted = new Dictionary<Material, Material>();
        private static readonly List<Material> createdMats = new List<Material>();
        private static bool hdrp;
        internal static Transform spawnRootToSkip;
        private static StringBuilder report;

        private static string Arg(string name)
        {
            string[] a = Environment.GetCommandLineArgs();
            for (int i = 0; i < a.Length - 1; i++)
            {
                if (a[i] == name) return a[i + 1];
            }
            return null;
        }

        // ------------------------------------------------------------------ manifest

        private static string Entry(string id, string name, string biome, string desc, long size, bool last)
        {
            string sizeDisplay = (size / (1024f * 1024f)).ToString("F1", System.Globalization.CultureInfo.InvariantCulture) + " MB";
            return "    {\n" +
                   "      \"id\": \"" + id + "\",\n" +
                   "      \"name\": \"" + name + "\",\n" +
                   "      \"biomeTag\": \"" + biome + "\",\n" +
                   "      \"description\": \"" + desc + "\",\n" +
                   "      \"bundleFile\": \"" + id + ".bundle\",\n" +
                   "      \"thumbnailFile\": \"" + ThumbFile(id) + "\",\n" +
                   "      \"sizeBytes\": " + size + ",\n" +
                   "      \"sizeDisplay\": \"" + sizeDisplay + "\",\n" +
                   "      \"version\": 3,\n" +
                   "      \"hash\": \"\"\n" +
                   "    }" + (last ? "" : ",") + "\n";
        }

        /// <summary>A re-rendered cover is saved as id_v2.png: a new file name makes phones that cached the old cover download the new one.</summary>
        private static string ThumbFile(string id)
        {
            return File.Exists(Path.Combine(OutDir, "thumbnails", id + "_v2.png")) ? id + "_v2.png" : id + ".png";
        }

        private static long BundleSize(string id)
        {
            string p = Path.Combine(OutDir, "bundles", id + ".bundle");
            return File.Exists(p) ? new FileInfo(p).Length : 0;
        }

        /// <summary>Writes ServerData/manifest.json: the 4 original worlds + the 4 new sci-fi worlds.</summary>
        public static void WriteManifest()
        {
            var sb = new StringBuilder();
            sb.Append("{\n  \"version\": 3,\n  \"baseUrl\": \"http://207.180.237.3/bundles/\",\n  \"thumbnailUrl\": \"http://207.180.237.3/thumbnails/\",\n  \"environments\": [\n");
            sb.Append(Entry("fantasy_adventure", "Fantasy Adventure", "ENCHANTED FOREST", "Stylized waterfalls, lush meadows, birch & spruce forest and glowing crystals", 7320142, false));
            sb.Append(Entry("dark_city", "Dark City 2: Cyberpunk", "NEON METROPOLIS", "Futuristic rainy cyber streets, soaring skyscrapers and glowing neon billboards", 118699253, false));
            sb.Append(Entry("winter_valley", "Winter Environment", "FROZEN ALPINE", "Snow-blanketed pine forest, frosted boulders and crisp alpine trails", 27865555, false));
            sb.Append(Entry("rocky_desert", "Rocky Desert Canyon", "SUNSET CANYON", "Sunlit terracotta dunes, towering sandstone cliffs and arid canyon mesas", 23464658, false));
            sb.Append(Entry("scifi_space", "Orbital Lab", "DEEP SPACE", "Bright white-and-orange space lab with sealed sector doors and observation halls", BundleSize("scifi_space"), false));
            // Heavy Station + Facility Sector 43 removed from the app (user request)
            sb.Append(Entry("scifi_base", "Modular Moon Base", "MOON BASE", "Industrial base with yellow catwalks, giant pipes, cargo bays and blast doors", BundleSize("scifi_base"), true));
            sb.Append("  ]\n}\n");
            File.WriteAllText(Path.Combine(OutDir, "manifest.json"), sb.ToString());
            Debug.Log("[EnvBuilder] manifest.json written");
            File.AppendAllText(Path.Combine(OutDir, "progress.log"), DateTime.Now.ToString("HH:mm:ss") + "  manifest.json written (6 worlds)" + Environment.NewLine);
        }

        // ------------------------------------------------------------------ discovery

        [MenuItem("Env Builder/List Scenes")]
        public static void ListScenes()
        {
            var sb = new StringBuilder();
            foreach (string d in AssetDatabase.GetSubFolders("Assets")) sb.AppendLine("ROOT|" + d);
            foreach (string g in AssetDatabase.FindAssets("t:Scene", new[] { "Assets" }))
            {
                string p = AssetDatabase.GUIDToAssetPath(g);
                long size = File.Exists(p) ? new FileInfo(p).Length : 0;
                sb.AppendLine("SCENE|" + p + "|" + size);
            }
            var shaderCount = new Dictionary<string, int>();
            foreach (string g in AssetDatabase.FindAssets("t:Material", new[] { "Assets" }))
            {
                string p = AssetDatabase.GUIDToAssetPath(g);
                string top = p.Split('/').Length > 1 ? p.Split('/')[1] : p;
                var mat = AssetDatabase.LoadAssetAtPath<Material>(p);
                string sh = mat != null && mat.shader != null ? mat.shader.name : "null";
                string key = top + " :: " + sh;
                shaderCount[key] = shaderCount.TryGetValue(key, out int c) ? c + 1 : 1;
            }
            foreach (var kv in shaderCount.OrderBy(k => k.Key)) sb.AppendLine("SHADER|" + kv.Key + "|" + kv.Value);
            File.WriteAllText("scene_list.txt", sb.ToString());
            Debug.Log("[EnvBuilder] scene_list.txt written");
        }

        // ------------------------------------------------------------------ scripts

        /// <summary>Moves the packs' gameplay scripts out of Assets (they don't compile here and block bundle builds).</summary>
        public static void DisablePackageScripts()
        {
            string dst = Path.GetFullPath("DisabledScripts");
            int moved = 0;
            foreach (string f in Directory.GetFiles("Assets", "*.*", SearchOption.AllDirectories))
            {
                string ext = Path.GetExtension(f).ToLowerInvariant();
                if (ext != ".cs" && ext != ".js" && ext != ".asmdef" && ext != ".asmref") continue;
                string norm = f.Replace('\\', '/');
                if (norm.StartsWith("Assets/Editor/")) continue;
                string target = Path.Combine(dst, norm);
                Directory.CreateDirectory(Path.GetDirectoryName(target));
                if (File.Exists(target)) File.Delete(target);
                File.Move(f, target);
                if (File.Exists(f + ".meta"))
                {
                    if (File.Exists(target + ".meta")) File.Delete(target + ".meta");
                    File.Move(f + ".meta", target + ".meta");
                }
                moved++;
            }
            Debug.Log("[EnvBuilder] Moved package scripts out of Assets: " + moved);
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
        }

        // ------------------------------------------------------------------ build

        public static void BuildFromCommandLine()
        {
            string envId = Arg("-envId");
            string scene = Arg("-scene");
            string spawn = Arg("-spawn");
            try
            {
                Build(envId, scene, spawn);
            }
            catch (Exception e)
            {
                Debug.LogError("[EnvBuilder] FAILED: " + e);
                Log("FAILED " + envId + ": " + e.Message);
                File.WriteAllText(Path.Combine(OutDir, envId + "_error.txt"), e.ToString());
                if (Application.isBatchMode) EditorApplication.Exit(1);
            }
        }

        public static void Build(string envId, string scenePath, string spawnOverride)
        {
            report = new StringBuilder();
            Log("===== START " + envId + " (builder v3 with previews) =====");
            converted.Clear();
            createdMats.Clear();
            string gen = GenRoot + "/" + envId;
            EnsureFolder(gen + "/Materials");
            EnsureFolder(gen + "/Meshes");
            Directory.CreateDirectory(OutDir + "/bundles");
            Directory.CreateDirectory(OutDir + "/thumbnails");

            Scene scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
            Log("Opened " + scenePath);

            // pipeline detection
            var allRenderers = UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            int hd = 0, total = 0;
            foreach (var r in allRenderers)
            {
                foreach (var m in r.sharedMaterials)
                {
                    if (m == null || m.shader == null) continue;
                    total++;
                    if (m.shader.name.StartsWith("HDRP")) hd++;
                }
            }
            hdrp = total > 0 && hd > total / 3;
            Log($"Renderers {allRenderers.Length}, materials refs {total}, HDRP {hdrp}");

            // ---------- spawn point ----------
            Vector3 spawnPos;
            float spawnYaw;
            if (!string.IsNullOrEmpty(spawnOverride))
            {
                var p = spawnOverride.Split(',').Select(x => float.Parse(x, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
                spawnPos = new Vector3(p[0], p[1], p[2]);
                spawnYaw = p.Length > 3 ? p[3] : 0f;
                Log("Spawn override " + spawnPos + " yaw " + spawnYaw);
            }
            else
            {
                FindSpawn(allRenderers, out spawnPos, out spawnYaw);
            }

            // ---------- skip LOD1+ ----------
            var skip = new HashSet<Renderer>();
            foreach (var lg in UnityEngine.Object.FindObjectsByType<LODGroup>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                LOD[] lods = lg.GetLODs();
                for (int i = 1; i < lods.Length; i++)
                {
                    foreach (var r in lods[i].renderers)
                    {
                        if (r != null) skip.Add(r);
                    }
                }
            }

            // ---------- collect + convert ----------
            var groups = new Dictionary<string, List<CombineInstance>>();
            var groupMat = new Dictionary<string, Material>();
            int used = 0;
            foreach (var r in allRenderers)
            {
                var mr = r as MeshRenderer;
                if (mr == null || !mr.enabled || skip.Contains(r)) continue;
                if (spawnRootToSkip != null && mr.transform.IsChildOf(spawnRootToSkip)) continue;
                var mf = mr.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null) continue;
                Mesh mesh = mf.sharedMesh;
                Material[] mats = mr.sharedMaterials;
                Vector3 c = mr.bounds.center;
                var cell = new Vector3Int(Mathf.FloorToInt(c.x / CellSize), Mathf.FloorToInt(c.y / (CellSize * 2f)), Mathf.FloorToInt(c.z / CellSize));
                for (int s = 0; s < mesh.subMeshCount && s < mats.Length; s++)
                {
                    Material cm = Convert(mats[s], gen);
                    if (cm == null) continue;
                    string key = RuntimeHelpers.GetHashCode(cm) + "_" + cell.x + "_" + cell.y + "_" + cell.z;
                    if (!groups.TryGetValue(key, out var list))
                    {
                        list = new List<CombineInstance>();
                        groups[key] = list;
                        groupMat[key] = cm;
                    }
                    list.Add(new CombineInstance { mesh = mesh, subMeshIndex = s, transform = mr.transform.localToWorldMatrix });
                }
                used++;
            }
            foreach (var t in Terrain.activeTerrains)
            {
                AddTerrain(t, gen, groups, groupMat);
            }
            Log($"Used renderers {used}, groups {groups.Count}, materials {createdMats.Count}");

            // ---------- build world root ----------
            var root = new GameObject("World_" + envId);
            var content = new GameObject("SceneContent");
            content.transform.SetParent(root.transform, false);
            Quaternion align = Quaternion.Euler(0f, -spawnYaw, 0f);
            content.transform.localRotation = align;
            content.transform.localPosition = -(align * spawnPos);

            int meshIndex = 0;
            long verts = 0;
            foreach (var kv in groups)
            {
                var list = kv.Value;
                int start = 0;
                while (start < list.Count)
                {
                    int vcount = 0, end = start;
                    while (end < list.Count && (vcount + list[end].mesh.vertexCount < 600000 || end == start))
                    {
                        vcount += list[end].mesh.vertexCount;
                        end++;
                    }
                    var combined = new Mesh { name = "Batch_" + meshIndex, indexFormat = IndexFormat.UInt32 };
                    combined.CombineMeshes(list.GetRange(start, end - start).ToArray(), true, true, false);
                    combined.RecalculateBounds();
                    if (combined.vertexCount > 0)
                    {
                        AssetDatabase.CreateAsset(combined, gen + "/Meshes/Batch_" + meshIndex + ".asset");
                        var go = new GameObject("Batch_" + meshIndex);
                        go.transform.SetParent(content.transform, false);
                        go.AddComponent<MeshFilter>().sharedMesh = combined;
                        var r = go.AddComponent<MeshRenderer>();
                        r.sharedMaterial = groupMat[kv.Key];
                        verts += combined.vertexCount;
                        meshIndex++;
                    }
                    start = end;
                }
            }
            Log($"Combined meshes {meshIndex}, vertices {verts}");

            // ---------- lights ----------
            var lights = UnityEngine.Object.FindObjectsByType<Light>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)
                .Where(l => l.enabled && (l.type == LightType.Point || l.type == LightType.Spot))
                .OrderByDescending(l => (hdrp ? 1f : l.intensity) * l.range)
                .Take(28).ToList();
            foreach (var l in lights)
            {
                var lg = new GameObject("Light_" + l.name);
                lg.transform.SetParent(content.transform, false);
                lg.transform.localPosition = l.transform.position; // content-space == original world space
                lg.transform.localRotation = l.transform.rotation;
                var nl = lg.AddComponent<Light>();
                nl.type = l.type;
                nl.color = l.color;
                nl.range = Mathf.Clamp(l.range, 2f, 14f);
                nl.spotAngle = l.spotAngle;
                nl.intensity = hdrp ? 1.6f : Mathf.Clamp(l.intensity, 0.4f, 3f);
                nl.shadows = LightShadows.None;
                nl.renderMode = LightRenderMode.Auto;
                nl.lightmapBakeType = LightmapBakeType.Realtime;
            }
            Log("Lights kept " + lights.Count);

            // ---------- sky dome ----------
            var skyGo = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            skyGo.name = "SkyDome_360VR";
            UnityEngine.Object.DestroyImmediate(skyGo.GetComponent<Collider>());
            var sphereMesh = UnityEngine.Object.Instantiate(skyGo.GetComponent<MeshFilter>().sharedMesh);
            AssetDatabase.CreateAsset(sphereMesh, gen + "/Meshes/SkySphere.asset");
            skyGo.GetComponent<MeshFilter>().sharedMesh = sphereMesh;
            skyGo.transform.SetParent(root.transform, false);
            skyGo.transform.localScale = Vector3.one * 340f;
            var skyMat = new Material(PortalShader()) { name = "SkyDomeMat" };
            skyMat.SetFloat("_SkyMode", 1f);
            skyMat.SetFloat("_Unlit", 1f);
            skyMat.SetInt("_Cull", (int)CullMode.Front);
            skyMat.SetColor("_Color", new Color(0.05f, 0.06f, 0.1f));
            AssetDatabase.CreateAsset(skyMat, gen + "/Materials/SkyDomeMat.mat");
            skyGo.GetComponent<MeshRenderer>().sharedMaterial = skyMat;
            createdMats.Add(skyMat);

            // ---------- previews (only the converted world is visible) ----------
            foreach (var g in SceneManager.GetActiveScene().GetRootGameObjects())
            {
                if (g != root && g.activeSelf) g.SetActive(false);
            }
            RenderThumbnail(root, OutDir + "/thumbnails/" + envId + ".png");
            RenderDebugViews(root, content, envId);

            // ---------- prefab + bundle ----------
            string prefabPath = gen + "/World_" + envId + ".prefab";
            PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
            AssetDatabase.SaveAssets();
            var build = new AssetBundleBuild { assetBundleName = envId + ".bundle", assetNames = new[] { prefabPath } };
            BuildPipeline.BuildAssetBundles(OutDir + "/bundles", new[] { build }, BuildAssetBundleOptions.ChunkBasedCompression, BuildTarget.Android);

            string bundlePath = OutDir + "/bundles/" + envId + ".bundle";
            long size = File.Exists(bundlePath) ? new FileInfo(bundlePath).Length : 0;
            Log($"BUNDLE|{envId}|{size}");
            File.WriteAllText(OutDir + "/" + envId + "_report.txt", report.ToString());
            Debug.Log("[EnvBuilder] DONE " + envId + " size " + size);
        }

        // ------------------------------------------------------------------ spawn

        internal static void FindSpawn(Renderer[] renderers, out Vector3 pos, out float yaw)
        {
            string[] keys = { "playerstart", "player_start", "spawnpoint", "spawn", "fpscontroller", "fps_controller", "firstperson", "first person", "player" };
            Transform best = null;
            int bestRank = int.MaxValue;
            foreach (var t in UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                string n = t.name.ToLowerInvariant();
                for (int k = 0; k < keys.Length; k++)
                {
                    if (n.Contains(keys[k]) && k < bestRank && t.GetComponent<Renderer>() == null)
                    {
                        best = t;
                        bestRank = k;
                    }
                }
            }
            Camera cam = Camera.main;
            if (cam == null)
            {
                var cams = UnityEngine.Object.FindObjectsByType<Camera>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
                if (cams.Length > 0) cam = cams[0];
            }
            Transform src = best != null ? best : (cam != null ? cam.transform : null);
            if (src != null)
            {
                pos = src.position;
                Vector3 f = src.forward;
                f.y = 0f;
                yaw = f.sqrMagnitude > 0.001f ? Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg : 0f;
                Log("Spawn from '" + src.name + "' at " + pos + " yaw " + yaw);
            }
            else
            {
                Bounds b = new Bounds();
                bool init = false;
                foreach (var r in renderers)
                {
                    if (!init) { b = r.bounds; init = true; } else b.Encapsulate(r.bounds);
                }
                pos = b.center;
                yaw = 0f;
                Log("Spawn from bounds center " + pos);
            }

            // drop to the floor: temporary colliders on meshes around the spawn column, skip characters
            bool isCamera = src != null && src.GetComponent<Camera>() != null;
            spawnRootToSkip = null;
            if (src != null && src.root.GetComponentsInChildren<Renderer>(true).Length < 50)
            {
                spawnRootToSkip = src.root; // player rig / held devices are not part of the world
            }
            Vector3 rayStart = isCamera ? pos + Vector3.up * 0.3f : pos + Vector3.up * 1.2f;
            var temp = new List<MeshCollider>();
            foreach (var r in renderers)
            {
                if (!(r is MeshRenderer)) continue;
                Bounds b = r.bounds;
                if (pos.x < b.min.x - 0.5f || pos.x > b.max.x + 0.5f || pos.z < b.min.z - 0.5f || pos.z > b.max.z + 0.5f) continue;
                var mf = r.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null || r.GetComponent<Collider>() != null) continue;
                var mc = r.gameObject.AddComponent<MeshCollider>();
                mc.sharedMesh = mf.sharedMesh;
                temp.Add(mc);
            }
            Physics.SyncTransforms();
            RaycastHit[] hits = Physics.RaycastAll(rayStart, Vector3.down, 60f);
            System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
            bool found = false;
            foreach (var hit in hits)
            {
                string hn = hit.collider.name.ToLowerInvariant();
                if (hn.Contains("character") || hn.Contains("player") || hn.Contains("npc") || hn.Contains("robot") || hn.Contains("enemy")) continue;
                if (hit.collider.transform.IsChildOf(src != null ? src.root : hit.collider.transform) && src != null && hit.collider.transform.root == src.root) continue;
                pos = hit.point;
                found = true;
                Log("Floor hit at " + pos + " on " + hit.collider.name);
                break;
            }
            foreach (var mc in temp) UnityEngine.Object.DestroyImmediate(mc);
            if (!found)
            {
                if (isCamera) pos.y -= 1.6f;
                Log("No floor below spawn, using " + (isCamera ? "camera height - 1.6" : "player feet") + " -> " + pos);
            }
        }

        // ------------------------------------------------------------------ materials

        private static Shader portalShader;

        private static Shader PortalShader()
        {
            if (portalShader == null) portalShader = Shader.Find("ARPortal/PortalStencilStandard");
            return portalShader;
        }

        private class Props
        {
            public Dictionary<string, Texture> tex = new Dictionary<string, Texture>();
            public Dictionary<string, Vector2> scale = new Dictionary<string, Vector2>();
            public Dictionary<string, Vector2> offset = new Dictionary<string, Vector2>();
            public Dictionary<string, float> floats = new Dictionary<string, float>();
            public Dictionary<string, Color> colors = new Dictionary<string, Color>();
        }

        private static Props ReadProps(Material m)
        {
            var p = new Props();
            var so = new SerializedObject(m);
            var texEnvs = so.FindProperty("m_SavedProperties.m_TexEnvs");
            if (texEnvs != null)
            {
                for (int i = 0; i < texEnvs.arraySize; i++)
                {
                    var e = texEnvs.GetArrayElementAtIndex(i);
                    string name = e.FindPropertyRelative("first").stringValue;
                    var second = e.FindPropertyRelative("second");
                    var t = second.FindPropertyRelative("m_Texture").objectReferenceValue as Texture;
                    if (t != null) p.tex[name] = t;
                    p.scale[name] = second.FindPropertyRelative("m_Scale").vector2Value;
                    p.offset[name] = second.FindPropertyRelative("m_Offset").vector2Value;
                }
            }
            var floats = so.FindProperty("m_SavedProperties.m_Floats");
            if (floats != null)
            {
                for (int i = 0; i < floats.arraySize; i++)
                {
                    var e = floats.GetArrayElementAtIndex(i);
                    p.floats[e.FindPropertyRelative("first").stringValue] = e.FindPropertyRelative("second").floatValue;
                }
            }
            var colors = so.FindProperty("m_SavedProperties.m_Colors");
            if (colors != null)
            {
                for (int i = 0; i < colors.arraySize; i++)
                {
                    var e = colors.GetArrayElementAtIndex(i);
                    p.colors[e.FindPropertyRelative("first").stringValue] = e.FindPropertyRelative("second").colorValue;
                }
            }
            return p;
        }

        private static T First<T>(Dictionary<string, T> d, params string[] keys)
        {
            foreach (string k in keys)
            {
                if (d.TryGetValue(k, out T v)) return v;
            }
            return default(T);
        }

        private static string FirstKey<T>(Dictionary<string, T> d, params string[] keys)
        {
            foreach (string k in keys)
            {
                if (d.ContainsKey(k)) return k;
            }
            return null;
        }

        private static Material Convert(Material src, string gen)
        {
            if (src == null) return null;
            if (converted.TryGetValue(src, out var done)) return done;

            Props p = ReadProps(src);
            string shaderName = src.shader != null ? src.shader.name : "";
            string sl = shaderName.ToLowerInvariant();
            bool realDecal = (sl.Contains("decal") && !sl.Contains("decaldirt_")) || sl.Contains("decaldirtopacity");
            if (realDecal || sl.StartsWith("gui/") || sl.Contains("particles") || sl.StartsWith("skybox") || sl.Contains("ui/") || sl.Contains("text"))
            {
                converted[src] = null;
                return null;
            }
            string lname = (src.name + " " + shaderName).ToLowerInvariant();

            // transparent surfaces (glass, holograms): keep only if fairly opaque
            bool transparent = First(p.floats, "_Surface", "_SurfaceType") > 0.5f
                || (shaderName == "Standard" && First(p.floats, "_Mode") >= 2f)
                || lname.Contains("transparent") || lname.Contains("glass");
            Color baseColor = p.colors.ContainsKey("_BaseColor") ? p.colors["_BaseColor"] : (p.colors.ContainsKey("_Color") ? p.colors["_Color"] : Color.white);
            if (transparent && baseColor.a < 0.6f)
            {
                converted[src] = null;
                return null;
            }

            var m = new Material(PortalShader()) { name = src.name };
            string albedoKey = FirstKey(p.tex, "_BaseColorMap", "_BaseMap", "_MainTex", "_Albedo", "_AlbedoMap", "_Diffuse", "_DiffuseMap", "_MainTexture", "_BaseTexture", "_Texture", "_ColorMap");
            if (albedoKey != null)
            {
                m.SetTexture("_MainTex", p.tex[albedoKey]);
                m.SetTextureScale("_MainTex", p.scale.ContainsKey(albedoKey) ? p.scale[albedoKey] : Vector2.one);
                m.SetTextureOffset("_MainTex", p.offset.ContainsKey(albedoKey) ? p.offset[albedoKey] : Vector2.zero);
            }
            baseColor.a = 1f;
            m.SetColor("_Color", baseColor);

            string normalKey = FirstKey(p.tex, "_BumpMap", "_NormalMap", "_Normal", "_NormalTex");
            if (normalKey != null)
            {
                m.SetTexture("_BumpMap", p.tex[normalKey]);
                m.SetFloat("_HasBump", 1f);
                float bs = First(p.floats, "_BumpScale", "_NormalScale");
                m.SetFloat("_BumpScale", bs > 0.01f ? Mathf.Min(bs, 2f) : 1f);
            }

            // emission
            Color em = p.colors.ContainsKey("_EmissionColor") ? p.colors["_EmissionColor"] : (p.colors.ContainsKey("_EmissiveColor") ? p.colors["_EmissiveColor"] : Color.black);
            string emKey = FirstKey(p.tex, "_EmissionMap", "_EmissiveColorMap", "_EmissiveMap", "_Emission", "_EmissionTex");
            bool emissionOn = src.IsKeywordEnabled("_EMISSION") || shaderName.StartsWith("HDRP") || emKey != null && em.maxColorComponent > 0.01f;
            if (shaderName.StartsWith("HDRP") && em.maxColorComponent > 4f)
            {
                em = em / em.maxColorComponent * 2.5f; // HDRP nits -> LDR
            }
            if (emissionOn && em.maxColorComponent > 0.01f)
            {
                float k = em.maxColorComponent > 4f ? 4f / em.maxColorComponent : 1f;
                m.SetColor("_EmissionColor", em * k);
                m.SetTexture("_EmissionMap", emKey != null ? p.tex[emKey] : Texture2D.whiteTexture);
                if (emKey != null)
                {
                    m.SetTextureScale("_EmissionMap", p.scale.ContainsKey(emKey) ? p.scale[emKey] : Vector2.one);
                    m.SetTextureOffset("_EmissionMap", p.offset.ContainsKey(emKey) ? p.offset[emKey] : Vector2.zero);
                }
            }
            else
            {
                m.SetColor("_EmissionColor", Color.black);
            }

            // alpha test
            bool clipOn = src.IsKeywordEnabled("_ALPHATEST_ON") || First(p.floats, "_AlphaClip", "_AlphaCutoffEnable") > 0.5f
                || (shaderName == "Standard" && Mathf.Approximately(First(p.floats, "_Mode"), 1f));
            float cutoff = First(p.floats, "_Cutoff", "_AlphaCutoff");
            m.SetFloat("_Cutoff", clipOn ? Mathf.Clamp(cutoff > 0.01f ? cutoff : 0.5f, 0.1f, 0.8f) : 0f);

            bool doubleSided = First(p.floats, "_DoubleSidedEnable") > 0.5f || (p.floats.ContainsKey("_Cull") && p.floats["_Cull"] < 0.5f) || clipOn;
            m.SetInt("_Cull", doubleSided ? (int)CullMode.Off : (int)CullMode.Back);

            float smooth = p.floats.ContainsKey("_Smoothness") ? p.floats["_Smoothness"] : First(p.floats, "_Glossiness");
            m.SetFloat("_Smoothness", Mathf.Clamp(smooth, 0.05f, 0.85f));
            m.SetFloat("_Metallic", Mathf.Clamp01(First(p.floats, "_Metallic")));
            m.SetInt("_StencilRef", 1);
            m.SetInt("_StencilComp", (int)CompareFunction.Equal);
            m.enableInstancing = true;
            m.renderQueue = clipOn ? (int)RenderQueue.AlphaTest : (int)RenderQueue.Geometry;

            string safe = string.Concat(src.name.Split(Path.GetInvalidFileNameChars()));
            string path = AssetDatabase.GenerateUniqueAssetPath(gen + "/Materials/" + safe + ".mat");
            AssetDatabase.CreateAsset(m, path);
            converted[src] = m;
            createdMats.Add(m);
            return m;
        }

        // ------------------------------------------------------------------ terrain

        private static void AddTerrain(Terrain t, string gen, Dictionary<string, List<CombineInstance>> groups, Dictionary<string, Material> groupMat)
        {
            TerrainData td = t.terrainData;
            if (td == null) return;
            const int res = 160;
            var verts = new Vector3[res * res];
            var uvs = new Vector2[res * res];
            for (int z = 0; z < res; z++)
            {
                for (int x = 0; x < res; x++)
                {
                    float u = x / (res - 1f), v = z / (res - 1f);
                    float h = td.GetInterpolatedHeight(u, v);
                    verts[z * res + x] = new Vector3(u * td.size.x, h, v * td.size.z);
                    uvs[z * res + x] = new Vector2(u, v);
                }
            }
            var tris = new int[(res - 1) * (res - 1) * 6];
            int k = 0;
            for (int z = 0; z < res - 1; z++)
            {
                for (int x = 0; x < res - 1; x++)
                {
                    int i = z * res + x;
                    tris[k++] = i; tris[k++] = i + res; tris[k++] = i + 1;
                    tris[k++] = i + 1; tris[k++] = i + res; tris[k++] = i + res + 1;
                }
            }
            var mesh = new Mesh { name = "Terrain_" + t.name, indexFormat = IndexFormat.UInt32, vertices = verts, uv = uvs, triangles = tris };
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            AssetDatabase.CreateAsset(mesh, gen + "/Meshes/Terrain_" + Math.Abs(RuntimeHelpers.GetHashCode(t)) + ".asset");

            var mat = new Material(PortalShader()) { name = "TerrainMat_" + t.name };
            if (td.terrainLayers != null && td.terrainLayers.Length > 0 && td.terrainLayers[0] != null)
            {
                var layer = td.terrainLayers[0];
                mat.SetTexture("_MainTex", layer.diffuseTexture);
                Vector2 tile = layer.tileSize.x > 0.01f ? new Vector2(td.size.x / layer.tileSize.x, td.size.z / layer.tileSize.y) : Vector2.one * 50f;
                mat.SetTextureScale("_MainTex", tile);
                if (layer.normalMapTexture != null)
                {
                    mat.SetTexture("_BumpMap", layer.normalMapTexture);
                    mat.SetFloat("_HasBump", 1f);
                }
            }
            mat.SetFloat("_Smoothness", 0.1f);
            mat.SetFloat("_DetailStrength", 0.3f);
            mat.SetInt("_StencilComp", (int)CompareFunction.Equal);
            AssetDatabase.CreateAsset(mat, gen + "/Materials/TerrainMat_" + Math.Abs(RuntimeHelpers.GetHashCode(t)) + ".mat");
            createdMats.Add(mat);
            string key = "terrain_" + RuntimeHelpers.GetHashCode(t);
            groups[key] = new List<CombineInstance> { new CombineInstance { mesh = mesh, subMeshIndex = 0, transform = t.transform.localToWorldMatrix } };
            groupMat[key] = mat;
        }

        // ------------------------------------------------------------------ thumbnail

        private static void RenderThumbnail(GameObject root, string path)
        {
            foreach (var m in createdMats) m.SetInt("_StencilComp", (int)CompareFunction.Always);
            Shader.SetGlobalFloat("_PortalExposure", 1.1f);
            Shader.SetGlobalColor("_PortalAmbientSky", new Color(0.45f, 0.5f, 0.6f));
            Shader.SetGlobalColor("_PortalAmbientGround", new Color(0.25f, 0.25f, 0.28f));
            Shader.SetGlobalVector("_PortalFogParams", Vector4.zero);
            Shader.SetGlobalVector("_PortalSunDir", new Vector4(0.3f, 0.8f, 0.4f, 0f));

            var sunGo = new GameObject("ThumbSun");
            var sun = sunGo.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.intensity = 0.8f;
            sunGo.transform.rotation = Quaternion.Euler(50f, -30f, 0f);

            var camGo = new GameObject("ThumbCam");
            var cam = camGo.AddComponent<Camera>();
            cam.transform.position = new Vector3(0f, 1.6f, -0.3f);
            cam.transform.rotation = Quaternion.Euler(6f, 0f, 0f);
            cam.fieldOfView = 70f;
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 400f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.02f, 0.03f, 0.06f);
            var rt = new RenderTexture(1280, 720, 24, RenderTextureFormat.ARGB32);
            rt.antiAliasing = 4;
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(1280, 720, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0);
            tex.Apply();
            RenderTexture.active = null;
            File.WriteAllBytes(path, tex.EncodeToPNG());
            cam.targetTexture = null;
            UnityEngine.Object.DestroyImmediate(rt);
            UnityEngine.Object.DestroyImmediate(camGo);
            UnityEngine.Object.DestroyImmediate(sunGo);
            UnityEngine.Object.DestroyImmediate(tex);

            foreach (var m in createdMats) m.SetInt("_StencilComp", (int)CompareFunction.Equal);
            AssetDatabase.SaveAssets();
            Log("Thumbnail " + path);
        }

        // ------------------------------------------------------------------ debug views

        private static void PrepareForRender(bool on)
        {
            foreach (var m in createdMats) m.SetInt("_StencilComp", on ? (int)CompareFunction.Always : (int)CompareFunction.Equal);
            Shader.SetGlobalFloat("_PortalExposure", 1.1f);
            Shader.SetGlobalColor("_PortalAmbientSky", new Color(0.45f, 0.5f, 0.6f));
            Shader.SetGlobalColor("_PortalAmbientGround", new Color(0.25f, 0.25f, 0.28f));
            Shader.SetGlobalVector("_PortalFogParams", Vector4.zero);
            Shader.SetGlobalVector("_PortalSunDir", new Vector4(0.3f, 0.8f, 0.4f, 0f));
        }

        private static Texture2D Shoot(Camera cam, int w, int h)
        {
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32) { antiAliasing = 2 };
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

        /// <summary>Top-down slice map (ceilings cut away) + 4 views from the spawn, to choose good spawn points.</summary>
        private static void RenderDebugViews(GameObject root, GameObject content, string envId)
        {
            PrepareForRender(true);
            var sky = root.transform.Find("SkyDome_360VR");
            if (sky != null) sky.gameObject.SetActive(false);

            var sunGo = new GameObject("DbgSun");
            var sun = sunGo.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.intensity = 0.9f;
            sunGo.transform.rotation = Quaternion.Euler(70f, -30f, 0f);

            Bounds b = new Bounds(Vector3.zero, Vector3.one);
            bool init = false;
            foreach (var r in content.GetComponentsInChildren<Renderer>())
            {
                if (!init) { b = r.bounds; init = true; } else b.Encapsulate(r.bounds);
            }

            var camGo = new GameObject("DbgCam");
            var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.05f, 0.05f, 0.08f);

            // marker at spawn
            var marker = GameObject.CreatePrimitive(PrimitiveType.Cube);
            UnityEngine.Object.DestroyImmediate(marker.GetComponent<Collider>());
            marker.transform.position = new Vector3(0f, 0.5f, 0f);
            marker.transform.localScale = new Vector3(0.8f, 1f, 0.8f);
            var arrow = GameObject.CreatePrimitive(PrimitiveType.Cube);
            UnityEngine.Object.DestroyImmediate(arrow.GetComponent<Collider>());
            arrow.transform.position = new Vector3(0f, 0.5f, 1.4f);
            arrow.transform.localScale = new Vector3(0.25f, 1f, 2f);
            var red = new Material(Shader.Find("Unlit/Color")) { color = Color.red };
            marker.GetComponent<MeshRenderer>().sharedMaterial = red;
            arrow.GetComponent<MeshRenderer>().sharedMaterial = red;

            // top-down slice at 2.4 m above the spawn floor
            float half = Mathf.Max(b.extents.x, b.extents.z) * 1.02f;
            cam.orthographic = true;
            cam.orthographicSize = half;
            cam.transform.position = new Vector3(b.center.x, 2.4f, b.center.z);
            cam.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            cam.nearClipPlane = 0.01f;
            cam.farClipPlane = 30f;
            var top = Shoot(cam, 1600, 1600);
            File.WriteAllBytes(OutDir + "/overview_" + envId + ".png", top.EncodeToPNG());
            Log($"OVERVIEW|center={b.center.x:F2},{b.center.z:F2}|half={half:F2}|bounds_min={b.min}|bounds_max={b.max}");

            // 4 views from spawn
            UnityEngine.Object.DestroyImmediate(marker);
            UnityEngine.Object.DestroyImmediate(arrow);
            cam.orthographic = false;
            cam.fieldOfView = 75f;
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 400f;
            var grid = new Texture2D(1280, 720, TextureFormat.RGB24, false);
            for (int i = 0; i < 4; i++)
            {
                cam.transform.position = new Vector3(0f, 1.6f, 0f);
                cam.transform.rotation = Quaternion.Euler(5f, i * 90f, 0f);
                var shot = Shoot(cam, 640, 360);
                grid.SetPixels((i % 2) * 640, (1 - i / 2) * 360, 640, 360, shot.GetPixels());
                UnityEngine.Object.DestroyImmediate(shot);
            }
            grid.Apply();
            File.WriteAllBytes(OutDir + "/views_" + envId + ".png", grid.EncodeToPNG());

            UnityEngine.Object.DestroyImmediate(camGo);
            UnityEngine.Object.DestroyImmediate(sunGo);
            UnityEngine.Object.DestroyImmediate(top);
            UnityEngine.Object.DestroyImmediate(grid);
            if (sky != null) sky.gameObject.SetActive(true);
            PrepareForRender(false);
        }

        // ------------------------------------------------------------------ utils

        private static void EnsureFolder(string path)
        {
            string[] parts = path.Split('/');
            string cur = parts[0];
            for (int i = 1; i < parts.Length; i++)
            {
                string next = cur + "/" + parts[i];
                if (!AssetDatabase.IsValidFolder(next)) AssetDatabase.CreateFolder(cur, parts[i]);
                cur = next;
            }
        }

        internal static void Log(string s)
        {
            report?.AppendLine(s);
            Debug.Log("[EnvBuilder] " + s);
            try
            {
                Directory.CreateDirectory(OutDir);
                File.AppendAllText(Path.Combine(OutDir, "progress.log"), DateTime.Now.ToString("HH:mm:ss") + "  " + s + Environment.NewLine);
            }
            catch { }
        }
    }
}
