using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace ARPortal
{
    /// <summary>
    /// Look &amp; feel of each world: sun, ambient, fog, sky gradient, rock / ground cover tints and ambience track.
    /// Applied when a world is attached to the portal, so every environment gets balanced, non washed-out lighting.
    /// </summary>
    public class EnvironmentProfile
    {
        public string id;
        public string displayMood;

        public Color sunColor = Color.white;
        public float sunIntensity = 1f;
        public Vector3 sunEuler = new Vector3(45f, -30f, 0f);
        public float shadowStrength = 0.75f;

        public Color ambientSky = new Color(0.5f, 0.6f, 0.75f);
        public Color ambientGround = new Color(0.3f, 0.28f, 0.24f);

        public Color fogColor = new Color(0.75f, 0.82f, 0.9f);
        public float fogDensity = 0.012f;
        public float fogStart = 10f;
        public float fogMax = 0.8f;

        public Color skyZenith = new Color(0.2f, 0.45f, 0.85f);
        public Color skyHorizon = new Color(0.75f, 0.85f, 0.95f);
        public Color skyGround = new Color(0.35f, 0.33f, 0.3f);
        public Color sunGlow = new Color(1f, 0.9f, 0.7f);

        public Color rockTint = new Color(0.6f, 0.58f, 0.55f);
        public Color topCoverColor = new Color(0.4f, 0.55f, 0.25f);
        public float topCoverAmount = 0.5f;
        public Color woodTint = new Color(0.42f, 0.30f, 0.20f);
        public Color neutralTint = new Color(0.62f, 0.6f, 0.58f);
        public Color greyGrassTint = new Color(0.5f, 0.78f, 0.3f);
        public string[] greyscaleGrassKeywords = new string[0];
        public bool neonSigns = false;
        public bool starfield = false;

        public float exposure = 1f;
        public string ambienceClip = "amb_fantasy_adventure";
        public Color accent = new Color(0.25f, 0.85f, 1f);
    }

    public static class EnvironmentProfiles
    {
        private static readonly Dictionary<string, EnvironmentProfile> profiles = new Dictionary<string, EnvironmentProfile>();
        private static Texture2D noiseTex;
        private static Light cachedSun;

        public static EnvironmentProfile Current { get; private set; }

        static EnvironmentProfiles()
        {
            profiles["fantasy_adventure"] = new EnvironmentProfile
            {
                id = "fantasy_adventure",
                displayMood = "Birdsong • Waterfall • Breeze",
                sunColor = new Color(1.0f, 0.95f, 0.86f),
                sunIntensity = 1.05f,
                sunEuler = new Vector3(40f, -35f, 0f),
                ambientSky = new Color(0.52f, 0.64f, 0.80f),
                ambientGround = new Color(0.30f, 0.30f, 0.20f),
                fogColor = new Color(0.70f, 0.83f, 0.95f),
                fogDensity = 0.011f,
                fogStart = 14f,
                fogMax = 0.72f,
                skyZenith = new Color(0.20f, 0.48f, 0.90f),
                skyHorizon = new Color(0.72f, 0.86f, 0.98f),
                skyGround = new Color(0.40f, 0.47f, 0.32f),
                sunGlow = new Color(1.0f, 0.92f, 0.70f),
                rockTint = new Color(0.60f, 0.58f, 0.53f),
                topCoverColor = new Color(0.33f, 0.52f, 0.19f),
                topCoverAmount = 0.55f,
                neutralTint = new Color(0.62f, 0.60f, 0.55f),
                greyGrassTint = new Color(0.46f, 0.74f, 0.27f),
                greyscaleGrassKeywords = new[] { "grassatlas", "daisies", "groundcover" },
                exposure = 1.0f,
                ambienceClip = "amb_fantasy_adventure",
                accent = new Color(0.36f, 0.92f, 0.55f)
            };

            profiles["dark_city"] = new EnvironmentProfile
            {
                id = "dark_city",
                displayMood = "Rain • Neon hum • Distant traffic",
                sunColor = new Color(0.62f, 0.68f, 1.0f),
                sunIntensity = 0.55f,
                sunEuler = new Vector3(55f, 120f, 0f),
                shadowStrength = 0.6f,
                ambientSky = new Color(0.26f, 0.22f, 0.42f),
                ambientGround = new Color(0.14f, 0.10f, 0.18f),
                fogColor = new Color(0.12f, 0.09f, 0.22f),
                fogDensity = 0.018f,
                fogStart = 8f,
                fogMax = 0.85f,
                skyZenith = new Color(0.03f, 0.02f, 0.09f),
                skyHorizon = new Color(0.30f, 0.11f, 0.38f),
                skyGround = new Color(0.05f, 0.04f, 0.08f),
                sunGlow = new Color(0.55f, 0.60f, 1.0f),
                rockTint = new Color(0.40f, 0.40f, 0.44f),
                topCoverAmount = 0f,
                neutralTint = new Color(0.45f, 0.46f, 0.50f),
                neonSigns = true,
                exposure = 1.15f,
                ambienceClip = "amb_dark_city",
                accent = new Color(1.0f, 0.30f, 0.80f)
            };

            profiles["winter_valley"] = new EnvironmentProfile
            {
                id = "winter_valley",
                displayMood = "Alpine wind • Snow hush • Creaking pines",
                sunColor = new Color(1.0f, 0.95f, 0.90f),
                sunIntensity = 0.95f,
                sunEuler = new Vector3(26f, -60f, 0f),
                ambientSky = new Color(0.58f, 0.68f, 0.84f),
                ambientGround = new Color(0.50f, 0.54f, 0.60f),
                fogColor = new Color(0.80f, 0.86f, 0.93f),
                fogDensity = 0.015f,
                fogStart = 10f,
                fogMax = 0.8f,
                skyZenith = new Color(0.32f, 0.52f, 0.82f),
                skyHorizon = new Color(0.83f, 0.89f, 0.96f),
                skyGround = new Color(0.86f, 0.89f, 0.93f),
                sunGlow = new Color(1.0f, 0.95f, 0.85f),
                rockTint = new Color(0.44f, 0.46f, 0.50f),
                topCoverColor = new Color(0.94f, 0.96f, 0.99f),
                topCoverAmount = 0.72f,
                woodTint = new Color(0.36f, 0.27f, 0.20f),
                neutralTint = new Color(0.55f, 0.57f, 0.60f),
                exposure = 0.9f,
                ambienceClip = "amb_winter_valley",
                accent = new Color(0.55f, 0.85f, 1.0f)
            };

            profiles["rocky_desert"] = new EnvironmentProfile
            {
                id = "rocky_desert",
                displayMood = "Desert wind • Shifting sand • Hawk calls",
                sunColor = new Color(1.0f, 0.80f, 0.58f),
                sunIntensity = 1.15f,
                sunEuler = new Vector3(24f, 60f, 0f),
                ambientSky = new Color(0.60f, 0.54f, 0.52f),
                ambientGround = new Color(0.46f, 0.31f, 0.21f),
                fogColor = new Color(0.93f, 0.74f, 0.56f),
                fogDensity = 0.0095f,
                fogStart = 16f,
                fogMax = 0.7f,
                skyZenith = new Color(0.36f, 0.48f, 0.76f),
                skyHorizon = new Color(0.98f, 0.72f, 0.46f),
                skyGround = new Color(0.58f, 0.40f, 0.27f),
                sunGlow = new Color(1.0f, 0.75f, 0.45f),
                rockTint = new Color(0.72f, 0.46f, 0.31f),
                topCoverColor = new Color(0.86f, 0.70f, 0.52f),
                topCoverAmount = 0.42f,
                neutralTint = new Color(0.74f, 0.55f, 0.40f),
                exposure = 0.95f,
                ambienceClip = "amb_rocky_desert",
                accent = new Color(1.0f, 0.62f, 0.30f)
            };

            profiles["scifi_space"] = SciFi("scifi_space", "Deep space hum • Cosmic pads • Sonar",
                new Color(0.55f, 0.6f, 1.0f), new Color(0.04f, 0.04f, 0.10f), new Color(0.36f, 0.40f, 0.55f), new Color(0.16f, 0.17f, 0.22f), "amb_scifi_space", true, 1.15f);
            profiles["scifi_station"] = SciFi("scifi_station", "Reactor drone • Industrial pulse",
                new Color(1.0f, 0.55f, 0.2f), new Color(0.08f, 0.07f, 0.06f), new Color(0.38f, 0.36f, 0.34f), new Color(0.18f, 0.16f, 0.15f), "amb_scifi_station", true, 1.15f);
            profiles["scifi_facility"] = SciFi("scifi_facility", "Lab machinery • Tense synths",
                new Color(0.3f, 1.0f, 0.65f), new Color(0.05f, 0.08f, 0.08f), new Color(0.34f, 0.42f, 0.42f), new Color(0.15f, 0.18f, 0.18f), "amb_scifi_facility", false, 1.15f);
            profiles["scifi_base"] = SciFi("scifi_base", "Base systems • Hopeful synth arps",
                new Color(0.3f, 0.8f, 1.0f), new Color(0.06f, 0.07f, 0.10f), new Color(0.40f, 0.44f, 0.52f), new Color(0.17f, 0.18f, 0.21f), "amb_scifi_base", true, 1.15f);
        }

        private static EnvironmentProfile SciFi(string id, string mood, Color accent, Color fog, Color ambSky, Color ambGround, string clip, bool stars, float exposure)
        {
            return new EnvironmentProfile
            {
                id = id,
                displayMood = mood,
                sunColor = new Color(0.75f, 0.85f, 1.0f),
                sunIntensity = 0.45f,
                sunEuler = new Vector3(60f, 35f, 0f),
                shadowStrength = 0.55f,
                ambientSky = ambSky,
                ambientGround = ambGround,
                fogColor = fog,
                fogDensity = 0.014f,
                fogStart = 12f,
                fogMax = 0.7f,
                skyZenith = stars ? new Color(0.01f, 0.01f, 0.03f) : new Color(0.04f, 0.05f, 0.09f),
                skyHorizon = stars ? new Color(0.05f, 0.04f, 0.12f) : new Color(0.10f, 0.12f, 0.18f),
                skyGround = new Color(0.03f, 0.03f, 0.05f),
                sunGlow = new Color(0.9f, 0.95f, 1.0f),
                rockTint = new Color(0.42f, 0.43f, 0.46f),
                topCoverAmount = 0f,
                neutralTint = new Color(0.5f, 0.52f, 0.56f),
                starfield = stars,
                exposure = exposure,
                ambienceClip = clip,
                accent = accent
            };
        }

        public static EnvironmentProfile Get(string envId)
        {
            if (!string.IsNullOrEmpty(envId) && profiles.TryGetValue(envId, out var p)) return p;
            if (!string.IsNullOrEmpty(envId) && envId.StartsWith("scifi")) return profiles["scifi_base"];
            return profiles["fantasy_adventure"];
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void InitGlobals()
        {
            Shader.SetGlobalFloat("_PortalExposure", 1f);
            Shader.SetGlobalColor("_PortalAmbientSky", new Color(0.5f, 0.6f, 0.75f));
            Shader.SetGlobalColor("_PortalAmbientGround", new Color(0.3f, 0.28f, 0.24f));
            Shader.SetGlobalVector("_PortalFogParams", Vector4.zero);
            Shader.SetGlobalTexture("_PortalNoiseTex", GetNoiseTexture());
        }

        public static Texture2D GetNoiseTexture()
        {
            if (noiseTex != null) return noiseTex;

            const int size = 256;
            noiseTex = new Texture2D(size, size, TextureFormat.RGBA32, true, true);
            noiseTex.name = "PortalProceduralNoise";
            noiseTex.wrapMode = TextureWrapMode.Repeat;
            noiseTex.filterMode = FilterMode.Trilinear;
            noiseTex.anisoLevel = 4;

            Color32[] px = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float u = (float)x / size;
                    float v = (float)y / size;
                    float fine = Fbm(u, v, 8, 5, 11);
                    float coarse = Fbm(u, v, 3, 4, 37);
                    float mid = Fbm(u, v, 5, 4, 71);
                    px[y * size + x] = new Color32(
                        (byte)(Mathf.Clamp01(fine) * 255f),
                        (byte)(Mathf.Clamp01(coarse) * 255f),
                        (byte)(Mathf.Clamp01(mid) * 255f),
                        255);
                }
            }
            noiseTex.SetPixels32(px);
            noiseTex.Apply(true, true);
            return noiseTex;
        }

        // Tileable fractal value noise (period = baseFreq * 2^octave lattice cells).
        private static float Fbm(float u, float v, int baseFreq, int octaves, int seed)
        {
            float sum = 0f, amp = 0.5f, norm = 0f;
            int freq = baseFreq;
            for (int o = 0; o < octaves; o++)
            {
                sum += ValueNoise(u * freq, v * freq, freq, seed + o * 131) * amp;
                norm += amp;
                amp *= 0.5f;
                freq *= 2;
            }
            float n = sum / norm;
            return Mathf.Clamp01((n - 0.5f) * 1.6f + 0.5f);
        }

        private static float ValueNoise(float x, float y, int period, int seed)
        {
            int x0 = Mathf.FloorToInt(x), y0 = Mathf.FloorToInt(y);
            float fx = x - x0, fy = y - y0;
            float sx = fx * fx * (3f - 2f * fx);
            float sy = fy * fy * (3f - 2f * fy);
            float a = Hash(x0, y0, period, seed);
            float b = Hash(x0 + 1, y0, period, seed);
            float c = Hash(x0, y0 + 1, period, seed);
            float d = Hash(x0 + 1, y0 + 1, period, seed);
            return Mathf.Lerp(Mathf.Lerp(a, b, sx), Mathf.Lerp(c, d, sx), sy);
        }

        private static float Hash(int x, int y, int period, int seed)
        {
            x = ((x % period) + period) % period;
            y = ((y % period) + period) % period;
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263 + seed * 982451653);
                h = (h ^ (h >> 13)) * 1274126177u;
                h ^= h >> 16;
                return (h & 0xFFFFFF) / 16777215f;
            }
        }

        private static Light FindSun()
        {
            if (cachedSun != null) return cachedSun;
            if (RenderSettings.sun != null && RenderSettings.sun.type == LightType.Directional)
            {
                cachedSun = RenderSettings.sun;
                return cachedSun;
            }
            foreach (var l in Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
            {
                if (l != null && l.type == LightType.Directional)
                {
                    cachedSun = l;
                    return cachedSun;
                }
            }
            var go = new GameObject("World Sun");
            cachedSun = go.AddComponent<Light>();
            cachedSun.type = LightType.Directional;
            return cachedSun;
        }

        /// <summary>Applies lighting, shadows, fog and sky globals for the given world.</summary>
        public static EnvironmentProfile Apply(string envId)
        {
            EnvironmentProfile p = Get(envId);
            Current = p;

            Light sun = FindSun();
            if (sun != null)
            {
                sun.color = p.sunColor;
                sun.intensity = p.sunIntensity;
                sun.transform.rotation = Quaternion.Euler(p.sunEuler);
                sun.shadows = LightShadows.Soft;
                sun.shadowStrength = p.shadowStrength;
                sun.shadowBias = 0.04f;
                sun.shadowNormalBias = 0.35f;
                sun.shadowResolution = LightShadowResolution.VeryHigh;
                sun.renderMode = LightRenderMode.ForcePixel;
                RenderSettings.sun = sun;
            }

            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = p.ambientSky;
            RenderSettings.ambientEquatorColor = Color.Lerp(p.ambientSky, p.ambientGround, 0.5f);
            RenderSettings.ambientGroundColor = p.ambientGround;
            RenderSettings.fog = false; // world fog is handled per-pixel by the portal shader only

            Shader.SetGlobalFloat("_PortalExposure", p.exposure);
            Shader.SetGlobalColor("_PortalAmbientSky", p.ambientSky);
            Shader.SetGlobalColor("_PortalAmbientGround", p.ambientGround);
            Shader.SetGlobalColor("_PortalFogColor", p.fogColor);
            Shader.SetGlobalVector("_PortalFogParams", new Vector4(p.fogDensity, p.fogStart, p.fogMax, 0f));
            Vector3 toSun = -(Quaternion.Euler(p.sunEuler) * Vector3.forward);
            Shader.SetGlobalVector("_PortalSunDir", new Vector4(toSun.x, toSun.y, toSun.z, 0f));
            Shader.SetGlobalColor("_PortalSunColor", p.sunGlow);
            Shader.SetGlobalTexture("_PortalNoiseTex", GetNoiseTexture());
            return p;
        }
    }
}
