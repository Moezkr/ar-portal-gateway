using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.Rendering;

namespace ARPortal
{
    /// <summary>
    /// Repairs worlds loaded from the VPS AssetBundles at runtime (no re-upload needed):
    ///  - The bundles contain every LOD level (LOD0 + LOD1 + LOD2 ...) without LODGroups, so all of them were
    ///    drawn on top of each other (z-fighting, 3-5x draw cost). Only the highest detail level is kept.
    ///  - Collision helper meshes, fog planes, sun-shaft cards and untextured tree billboards rendered as white boxes.
    ///  - Rocks / cliffs / mountains had no texture and a pure white colour -> they now get a biome tint,
    ///    procedural triplanar detail and moss / snow / sand on top faces.
    ///  - Opaque textures (walls, bark, metal) were marked alpha-cutout and lost pixels; foliage now keeps cutout
    ///    with proper culling, greyscale grass atlases are tinted, neon signs and screens glow.
    /// </summary>
    public static class EnvironmentVisualFixer
    {
        private static readonly Regex LodRegex = new Regex(@"^(.*?)(?:_LOD|_L)(\d+)(?:\s*\(Clone\))?(?:\.\d+)?$", RegexOptions.IgnoreCase);

        private static readonly string[] FoliageKeys =
        {
            "grass", "leaf", "leaves", "branch", "bush", "fern", "ivy", "vegetation", "plant", "flower",
            "daisy", "daisies", "cross_tree", "cross_bush", "foliage", "palm_leav", "weed", "reed", "hedge",
            "groundcover", "vine", "needle", "spruce", "pine_", "shrub", "clover"
        };

        private static readonly string[] CutoutMiscKeys =
        {
            "grid", "fence", "chain", "wire", "cable", "net", "decal", "alpha", "plex", "railing", "grate", "mesh_"
        };

        private static readonly string[] RockKeys =
        {
            "rock", "cliff", "stone", "mountain", "boulder", "cave", "canyon", "mesa", "pebble", "crag"
        };

        private static readonly string[] WoodKeys =
        {
            "wood", "plank", "log", "stump", "root", "debris", "bark", "trunk", "timber", "crate"
        };

        private static readonly string[] HideRendererKeys =
        {
            "collision", "fogplane", "fog_plane", "sunshaft", "sun_shaft", "waterfall_foam", "waterfallfoam"
        };

        private static readonly Color[] NeonPalette =
        {
            new Color(1.00f, 0.15f, 0.70f), new Color(0.10f, 0.90f, 1.00f), new Color(1.00f, 0.62f, 0.12f),
            new Color(0.55f, 0.25f, 1.00f), new Color(0.20f, 1.00f, 0.55f), new Color(1.00f, 0.25f, 0.25f)
        };

        private static Shader portalShader;

        public static Shader PortalShader
        {
            get
            {
                if (portalShader == null) portalShader = Shader.Find("ARPortal/PortalStencilStandard");
                return portalShader;
            }
        }

        public static void Apply(GameObject worldRoot, string envId)
        {
            if (worldRoot == null) return;
            EnvironmentProfile profile = EnvironmentProfiles.Get(envId);

            Renderer[] renderers = worldRoot.GetComponentsInChildren<Renderer>(true);
            int hiddenLods = 0, hiddenJunk = 0;
            var processed = new HashSet<Material>();

            foreach (Renderer r in renderers)
            {
                if (r == null) continue;
                string goName = r.gameObject.name;

                if (ShouldHideRenderer(goName))
                {
                    r.enabled = false;
                    hiddenJunk++;
                    continue;
                }

                if (IsRedundantLod(r.transform))
                {
                    r.enabled = false;
                    hiddenLods++;
                    continue;
                }

                Material[] mats = r.sharedMaterials;
                bool hideRenderer = false;
                bool isGrassy = false;
                bool isSky = goName.ToLowerInvariant().Contains("skydome");

                for (int i = 0; i < mats.Length; i++)
                {
                    Material m = mats[i];
                    if (m == null) continue;
                    string lname = m.name.ToLowerInvariant();

                    if (lname.Contains("billboard") && lname.Contains("tree") && GetMainTex(m) == null)
                    {
                        hideRenderer = true;
                    }
                    if (ContainsAny(lname, HideRendererKeys))
                    {
                        hideRenderer = true;
                    }
                    if (lname.Contains("grass")) isGrassy = true;
                    if (lname.Contains("skydome")) isSky = true;

                    if (processed.Add(m))
                    {
                        FixMaterial(m, lname, profile);
                    }
                }

                if (hideRenderer)
                {
                    r.enabled = false;
                    hiddenJunk++;
                    continue;
                }

                if (isSky)
                {
                    r.shadowCastingMode = ShadowCastingMode.Off;
                    r.receiveShadows = false;
                }
                else
                {
                    r.shadowCastingMode = isGrassy ? ShadowCastingMode.Off : ShadowCastingMode.On;
                    r.receiveShadows = true;
                }
                r.lightProbeUsage = LightProbeUsage.Off;
                r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            }

            // Physics colliders are not needed for a walk-through portal and cost CPU on huge worlds.
            foreach (var col in worldRoot.GetComponentsInChildren<MeshCollider>(true))
            {
                if (col != null) col.enabled = false;
            }

            Debug.Log($"[VisualFixer] {envId}: {renderers.Length} renderers, hid {hiddenLods} duplicate LODs + {hiddenJunk} helper meshes, fixed {processed.Count} materials");
        }

        private static bool ShouldHideRenderer(string goName)
        {
            string l = goName.ToLowerInvariant();
            if (l.Contains("collision")) return true;
            if (l.Contains("fogplane") || l.Contains("fog_plane") || l.Contains("sunshaft")) return true;
            return false;
        }

        /// <summary>True when this renderer is LOD1+ and a higher-detail sibling exists nearby.</summary>
        private static bool IsRedundantLod(Transform t)
        {
            Match m = LodRegex.Match(t.name);
            if (!m.Success) return false;
            int level;
            if (!int.TryParse(m.Groups[2].Value, out level) || level <= 0) return false;
            string baseName = m.Groups[1].Value;
            if (string.IsNullOrEmpty(baseName)) return false;

            Transform parent = t.parent;
            if (parent == null) return false;
            if (HasHigherDetailSibling(parent, t, baseName)) return true;
            if (StripClone(parent.name).Equals(baseName, System.StringComparison.OrdinalIgnoreCase)) return true;
            if (parent.parent != null && HasHigherDetailSibling(parent.parent, t, baseName)) return true;
            return false;
        }

        private static bool HasHigherDetailSibling(Transform parent, Transform self, string baseName)
        {
            int count = parent.childCount;
            for (int i = 0; i < count; i++)
            {
                Transform c = parent.GetChild(i);
                if (c == self) continue;
                string n = StripClone(c.name);
                if (n.Equals(baseName, System.StringComparison.OrdinalIgnoreCase)) return true;
                Match mm = LodRegex.Match(c.name);
                if (mm.Success && mm.Groups[2].Value == "0" &&
                    mm.Groups[1].Value.Equals(baseName, System.StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            return false;
        }

        private static string StripClone(string n)
        {
            int idx = n.IndexOf("(Clone)", System.StringComparison.Ordinal);
            if (idx >= 0) n = n.Substring(0, idx);
            return n.Trim();
        }

        private static Texture GetMainTex(Material m)
        {
            return m.HasProperty("_MainTex") ? m.GetTexture("_MainTex") : null;
        }

        private static bool ContainsAny(string s, string[] keys)
        {
            for (int i = 0; i < keys.Length; i++)
            {
                if (s.Contains(keys[i])) return true;
            }
            return false;
        }

        private static void FixMaterial(Material m, string lname, EnvironmentProfile p)
        {
            // Read what the converter stored before swapping to the app's (newer) shader build.
            Texture mainTex = GetMainTex(m);
            Color baseColor = m.HasProperty("_Color") ? m.GetColor("_Color") : Color.white;
            Color emission = m.HasProperty("_EmissionColor") ? m.GetColor("_EmissionColor") : Color.black;
            Texture emissionMap = m.HasProperty("_EmissionMap") ? m.GetTexture("_EmissionMap") : null;
            float unlit = m.HasProperty("_Unlit") ? m.GetFloat("_Unlit") : 0f;
            float oldCutoff = m.HasProperty("_Cutoff") ? m.GetFloat("_Cutoff") : 0f;
            int stencilComp = m.HasProperty("_StencilComp") ? m.GetInt("_StencilComp") : 3;

            if (PortalShader != null && m.shader != PortalShader)
            {
                m.shader = PortalShader;
            }

            m.SetInt("_StencilRef", 1);
            m.SetInt("_StencilComp", stencilComp);
            m.enableInstancing = true;
            m.SetFloat("_DetailStrength", 0f);
            m.SetFloat("_TopAmount", 0f);
            m.SetFloat("_Wind", 0f);
            m.SetFloat("_SkyMode", 0f);
            m.SetFloat("_FogAmount", 1f);
            m.SetFloat("_Metallic", 0f);

            // ---------- Sky dome ----------
            if (lname.Contains("skydome") || lname.Contains("sky_dome"))
            {
                m.SetFloat("_SkyMode", 1f);
                m.SetFloat("_Unlit", 1f);
                m.SetFloat("_Cutoff", 0f);
                m.SetInt("_Cull", (int)CullMode.Front);
                m.SetColor("_SkyZenith", p.skyZenith);
                m.SetColor("_SkyHorizon", p.skyHorizon);
                m.SetColor("_SkyGround", p.skyGround);
                m.SetFloat("_SkyStars", p.starfield ? 1f : 0f);
                m.renderQueue = (int)RenderQueue.Geometry + 400; // draw after the world (early-z saves fill-rate)
                return;
            }

            // Clamp corrupted HDR emission values coming from the converter.
            float emMax = Mathf.Max(emission.r, Mathf.Max(emission.g, emission.b));
            if (emMax > 4f) emission = emission * (4f / emMax);

            baseColor.a = 1f;
            bool hasTex = mainTex != null;
            bool foliage = ContainsAny(lname, FoliageKeys) && !lname.Contains("bark") && !lname.Contains("trunk");
            bool rock = ContainsAny(lname, RockKeys);
            bool wood = !rock && ContainsAny(lname, WoodKeys);
            bool terrain = lname.Contains("terrain");
            bool water = lname.Contains("water") || lname.Contains("river") || lname.Contains("lake");
            bool snowy = lname.Contains("snow");

            float smoothness = 0.3f;
            float cutoff = 0f;
            int cull = (int)CullMode.Back;

            if (hasTex && foliage)
            {
                cutoff = oldCutoff > 0.05f ? Mathf.Clamp(oldCutoff, 0.3f, 0.6f) : 0.45f;
                cull = (int)CullMode.Off;
                smoothness = 0.22f;
                bool trunkLike = lname.Contains("tree") && !lname.Contains("cross_tree");
                m.SetFloat("_Wind", trunkLike ? 0.35f : 1f);
                if (ContainsAny(lname, p.greyscaleGrassKeywords))
                {
                    baseColor = p.greyGrassTint;
                }
            }
            else if (hasTex && ContainsAny(lname, CutoutMiscKeys) && oldCutoff > 0.05f)
            {
                cutoff = Mathf.Clamp(oldCutoff, 0.2f, 0.6f);
                cull = (int)CullMode.Off;
                smoothness = 0.5f;
            }
            else if (hasTex && terrain)
            {
                smoothness = 0.08f;
                m.SetFloat("_DetailStrength", 0.32f);
                m.SetFloat("_DetailScale", 0.9f);
            }
            else if (hasTex)
            {
                smoothness = lname.Contains("metal") || lname.Contains("panel") || lname.Contains("plate") ? 0.55f
                           : lname.Contains("glass") || water ? 0.85f
                           : 0.25f;
            }
            else
            {
                // ---------- Untextured materials (the white rocks / mountains / props) ----------
                bool whiteish = baseColor.r > 0.85f && baseColor.g > 0.85f && baseColor.b > 0.85f;
                if (p.neonSigns && (lname.Contains("billboard") || lname.Contains("monitor") || lname.Contains("sign") || lname.Contains("screen")))
                {
                    Color neon = NeonPalette[(lname.GetHashCode() & 0x7fffffff) % NeonPalette.Length];
                    baseColor = neon * 0.15f;
                    baseColor.a = 1f;
                    emission = neon * 1.6f;
                    emissionMap = Texture2D.whiteTexture;
                    smoothness = 0.6f;
                }
                else if (rock)
                {
                    baseColor = p.rockTint;
                    smoothness = 0.12f;
                    m.SetFloat("_DetailStrength", 0.9f);
                    m.SetFloat("_DetailScale", lname.Contains("mountain") ? 0.06f : 0.32f);
                    float top = p.topCoverAmount;
                    if (snowy) top = Mathf.Max(top, 0.8f);
                    if (top > 0.01f)
                    {
                        m.SetColor("_TopColor", snowy ? new Color(0.94f, 0.96f, 0.99f) : p.topCoverColor);
                        m.SetFloat("_TopAmount", top);
                    }
                }
                else if (wood)
                {
                    baseColor = p.woodTint;
                    smoothness = 0.15f;
                    m.SetFloat("_DetailStrength", 0.6f);
                    m.SetFloat("_DetailScale", 1.4f);
                    if (p.topCoverAmount > 0.6f)
                    {
                        m.SetColor("_TopColor", p.topCoverColor);
                        m.SetFloat("_TopAmount", 0.45f);
                    }
                }
                else if (lname.Contains("tire") || lname.Contains("tyre") || lname.Contains("rubber"))
                {
                    baseColor = new Color(0.07f, 0.07f, 0.08f);
                    smoothness = 0.2f;
                }
                else if (lname.Contains("dark gray") || lname.Contains("dark grey") || lname.Contains("black"))
                {
                    baseColor = new Color(0.16f, 0.17f, 0.19f);
                    smoothness = 0.45f;
                }
                else if (water)
                {
                    baseColor = new Color(0.22f, 0.55f, 0.72f);
                    smoothness = 0.9f;
                }
                else if (whiteish && !lname.Contains("white"))
                {
                    baseColor = p.neutralTint;
                    smoothness = 0.2f;
                    m.SetFloat("_DetailStrength", 0.45f);
                    m.SetFloat("_DetailScale", 0.6f);
                }
            }

            // Screens / movie posters / lit windows: make their texture glow.
            if (hasTex && p.neonSigns && (lname.StartsWith("movie") || lname.Contains("emissive") || lname.Contains("screen")))
            {
                emissionMap = mainTex;
                emission = lname.Contains("window") ? new Color(1.0f, 0.82f, 0.58f) * 0.9f : Color.white * 1.2f;
                baseColor = new Color(0.35f, 0.35f, 0.35f, 1f);
            }

            if (Mathf.Max(emission.r, Mathf.Max(emission.g, emission.b)) > 0.02f && emissionMap == null)
            {
                emissionMap = hasTex ? mainTex : Texture2D.whiteTexture;
            }

            m.SetColor("_Color", baseColor);
            m.SetFloat("_Cutoff", cutoff);
            m.SetInt("_Cull", cull);
            m.SetFloat("_Smoothness", smoothness);
            m.SetFloat("_Unlit", unlit > 0.5f && !rock ? 1f : 0f);
            m.SetColor("_EmissionColor", emission);
            m.SetTexture("_EmissionMap", emissionMap);
            m.renderQueue = cutoff > 0.01f ? (int)RenderQueue.AlphaTest : (int)RenderQueue.Geometry;
        }
    }
}
