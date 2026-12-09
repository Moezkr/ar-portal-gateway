using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace ARPortal
{
    /// <summary>
    /// The glowing 3D portal key that rises out of the printed QR key in AR.
    /// Built from code (gold metal + world-coloured energy gem, halo, light beam, sparkles, shock ring).
    /// Spawn -> rises and spins in; Activate() -> flies to you, spins up and bursts, then calls back.
    /// </summary>
    public class PortalKey3D : MonoBehaviour
    {
        public bool IsReady => age > 0.9f && !activating;

        private Camera cam;
        private Transform spin, halo, ring, beam;
        private Material haloMat, ringMat, beamMat, gemMat;
        private ParticleSystem sparkles;
        private readonly List<UnityEngine.Object> owned = new List<UnityEngine.Object>();
        private Vector3 basePos, riseDir;
        private float age, keyScale = 1f;
        private Color accent;
        private bool activating;
        private float actT;
        private Vector3 actFrom;
        private Action onDone;

        public static PortalKey3D Spawn(Camera camera, Vector2 screenCenter, float markerPx, Color accent)
        {
            // distance from the printed code's size on screen (code is ~17 cm on the A4 page)
            float focal = (Screen.height * 0.5f) / Mathf.Tan(camera.fieldOfView * 0.5f * Mathf.Deg2Rad);
            float dist = Mathf.Clamp(focal * 0.17f / Mathf.Max(40f, markerPx), 0.3f, 2.5f);
            Ray ray = camera.ScreenPointToRay(screenCenter);

            var go = new GameObject("PortalKey3D");
            var k = go.AddComponent<PortalKey3D>();
            k.cam = camera;
            k.accent = accent;
            k.basePos = ray.origin + ray.direction * dist;
            k.riseDir = -ray.direction;  // rises out of the paper towards you
            k.keyScale = dist * 0.9f;   // ~ same apparent size as the printed code
            k.Build();
            go.transform.position = k.basePos;
            return k;
        }

        public Vector2 ScreenPosition => cam != null ? (Vector2)cam.WorldToScreenPoint(spin.position) : Vector2.zero;

        public void Activate(Action done)
        {
            if (activating) return;
            activating = true;
            actT = 0f;
            actFrom = transform.position;
            onDone = done;
        }

        // ------------------------------------------------------------------ build

        private void Build()
        {
            Shader portal = Shader.Find("ARPortal/PortalStencilStandard");
            Shader unlit = Shader.Find("Unlit/Color");
            Shader sprite = Shader.Find("Sprites/Default");

            Material gold = Own(new Material(portal != null ? portal : unlit));
            Color goldCol = Color.Lerp(new Color(1f, 0.80f, 0.38f), accent, 0.25f);
            gold.SetColor("_Color", goldCol);
            gold.SetColor("_EmissionColor", goldCol * 0.35f + accent * 0.15f);
            gold.SetFloat("_Metallic", 0.9f);
            gold.SetFloat("_Smoothness", 0.82f);
            gold.SetFloat("_DetailStrength", 0f);
            gold.SetFloat("_TopAmount", 0f);
            gold.SetFloat("_FogAmount", 0f);
            gold.SetInt("_StencilComp", (int)CompareFunction.Always);
            gold.SetInt("_Cull", (int)CullMode.Back);

            gemMat = Own(new Material(unlit != null ? unlit : portal));
            gemMat.color = Color.Lerp(accent, Color.white, 0.25f);

            transform.rotation = Quaternion.LookRotation(cam.transform.forward, cam.transform.up);
            spin = new GameObject("Spin").transform;
            spin.SetParent(transform, false);
            var model = new GameObject("Model").transform;
            model.SetParent(spin, false);
            model.localScale = Vector3.one * keyScale;

            // bow (ring) + gem
            Part(model, TorusMesh(0.048f, 0.011f, 40, 14), gold, new Vector3(-0.09f, 0f, 0f), Quaternion.identity, Vector3.one);
            Part(model, TorusMesh(0.026f, 0.005f, 32, 10), gold, new Vector3(-0.09f, 0f, 0f), Quaternion.identity, Vector3.one);
            Prim(model, PrimitiveType.Sphere, gemMat, new Vector3(-0.09f, 0f, 0f), Quaternion.identity, Vector3.one * 0.03f);
            // collar + shaft + tip
            Part(model, TorusMesh(0.016f, 0.006f, 24, 10), gold, new Vector3(-0.036f, 0f, 0f), Quaternion.Euler(0f, 90f, 0f), Vector3.one);
            Prim(model, PrimitiveType.Cylinder, gold, new Vector3(0.035f, 0f, 0f), Quaternion.Euler(0f, 0f, 90f), new Vector3(0.017f, 0.075f, 0.017f));
            Prim(model, PrimitiveType.Sphere, gold, new Vector3(0.11f, 0f, 0f), Quaternion.identity, Vector3.one * 0.022f);
            // teeth
            Prim(model, PrimitiveType.Cube, gold, new Vector3(0.078f, -0.022f, 0f), Quaternion.identity, new Vector3(0.014f, 0.030f, 0.010f));
            Prim(model, PrimitiveType.Cube, gold, new Vector3(0.098f, -0.030f, 0f), Quaternion.identity, new Vector3(0.014f, 0.046f, 0.010f));
            Prim(model, PrimitiveType.Cube, gold, new Vector3(0.088f, -0.044f, 0f), Quaternion.identity, new Vector3(0.034f, 0.010f, 0.010f));
            // energy line along the shaft
            Prim(model, PrimitiveType.Cube, gemMat, new Vector3(0.035f, 0f, -0.009f), Quaternion.identity, new Vector3(0.13f, 0.004f, 0.002f));

            Texture2D soft = SoftDot();
            // halo behind the key (always faces the camera)
            haloMat = Own(new Material(sprite));
            haloMat.mainTexture = soft;
            haloMat.renderQueue = 3050;
            halo = Quad("Halo", haloMat, 0.55f * keyScale);
            // shock-wave ring
            ringMat = Own(new Material(sprite));
            ringMat.mainTexture = RingTex();
            ringMat.renderQueue = 3060;
            ring = Quad("ShockRing", ringMat, 0.01f);
            // light beam from the paper
            beamMat = Own(new Material(sprite));
            beamMat.mainTexture = BeamTex();
            beamMat.renderQueue = 3040;
            beam = Quad("Beam", beamMat, 1f);

            BuildSparkles(soft, sprite);
        }

        private Transform Quad(string name, Material m, float size)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
            go.name = name;
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(transform, false);
            go.transform.localScale = Vector3.one * size;
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = m;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            return go.transform;
        }

        private void Part(Transform parent, Mesh mesh, Material m, Vector3 pos, Quaternion rot, Vector3 scale)
        {
            owned.Add(mesh);
            var go = new GameObject("Part");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = rot;
            go.transform.localScale = scale;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = m;
            r.shadowCastingMode = ShadowCastingMode.Off;
        }

        private void Prim(Transform parent, PrimitiveType type, Material m, Vector3 pos, Quaternion rot, Vector3 scale)
        {
            var go = GameObject.CreatePrimitive(type);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = rot;
            go.transform.localScale = scale;
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = m;
            r.shadowCastingMode = ShadowCastingMode.Off;
        }

        private void BuildSparkles(Texture2D soft, Shader sprite)
        {
            var psGo = new GameObject("Sparkles");
            psGo.transform.SetParent(transform, false);
            sparkles = psGo.AddComponent<ParticleSystem>();
            sparkles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = sparkles.main;
            main.loop = true;
            main.duration = 2f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.8f, 1.8f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.02f * keyScale, 0.12f * keyScale);
            main.startSize = new ParticleSystem.MinMaxCurve(0.008f * keyScale, 0.03f * keyScale);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(accent.r, accent.g, accent.b, 0.9f), new Color(1f, 0.9f, 0.6f, 0.9f));
            main.maxParticles = 200;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var em = sparkles.emission;
            em.rateOverTime = 55f;
            em.SetBursts(new[] { new ParticleSystem.Burst(0f, 70) });
            var shape = sparkles.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.12f * keyScale;
            var col = sparkles.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                      new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.15f), new GradientAlphaKey(0f, 1f) });
            col.color = new ParticleSystem.MinMaxGradient(g);
            var noise = sparkles.noise;
            noise.enabled = true;
            noise.strength = 0.05f * keyScale;
            var psr = psGo.GetComponent<ParticleSystemRenderer>();
            var pm = Own(new Material(sprite));
            pm.mainTexture = soft;
            pm.renderQueue = 3100;
            psr.sharedMaterial = pm;
            psr.shadowCastingMode = ShadowCastingMode.Off;
            sparkles.Play();
        }

        // ------------------------------------------------------------------ animation

        private void Update()
        {
            if (cam == null) { Destroy(gameObject); return; }
            age += Time.deltaTime;
            float pulse = 0.5f + 0.5f * Mathf.Sin(age * 5f);

            // camera-facing frame for the effects
            Quaternion face = Quaternion.LookRotation(transform.position - cam.transform.position, cam.transform.up);
            halo.rotation = face;
            ring.rotation = face;

            if (!activating)
            {
                float t = Mathf.Clamp01(age / 0.9f);
                float s = BackOut(t);
                Vector3 pos = basePos + riseDir * (0.10f * keyScale * UIAnim.EaseOutCubic(t)) + cam.transform.up * Mathf.Sin(age * 2.2f) * 0.01f * keyScale;
                transform.position = pos;
                spin.localScale = Vector3.one * Mathf.Max(0.001f, s);
                float spinSpeed = Mathf.Lerp(900f, 110f, UIAnim.EaseOutCubic(t));
                spin.Rotate(Vector3.up, spinSpeed * Time.deltaTime, Space.Self);
                spin.localRotation = Quaternion.Euler(Mathf.Sin(age * 1.3f) * 12f, spin.localEulerAngles.y, 0f);

                haloMat.color = new Color(accent.r, accent.g, accent.b, Mathf.Lerp(0.25f, 0.55f, pulse) * t);
                halo.localScale = Vector3.one * keyScale * (0.5f + 0.06f * pulse);
                gemMat.color = Color.Lerp(accent, Color.white, 0.2f + 0.5f * pulse);

                // shock ring on arrival
                float rt = Mathf.Clamp01(age / 0.8f);
                ring.localScale = Vector3.one * keyScale * Mathf.Lerp(0.05f, 0.9f, UIAnim.EaseOutCubic(rt));
                ringMat.color = new Color(accent.r, accent.g, accent.b, (1f - rt) * 0.9f);

                // beam from the paper up through the key (fades after the intro)
                beam.position = Vector3.Lerp(basePos, transform.position, 0.5f);
                beam.rotation = Quaternion.LookRotation(cam.transform.forward, riseDir);
                beam.localScale = new Vector3(0.10f * keyScale, 0.45f * keyScale, 1f);
                beamMat.color = new Color(accent.r, accent.g, accent.b, 0.55f * (1f - Mathf.Clamp01((age - 0.6f) / 1.2f)));
            }
            else
            {
                actT += Time.deltaTime;
                float t = Mathf.Clamp01(actT / 0.95f);
                Vector3 target = cam.transform.position + cam.transform.forward * Mathf.Max(0.3f, 0.35f * keyScale + 0.2f);
                transform.position = Vector3.Lerp(actFrom, target, UIAnim.EaseInOut(t));
                spin.Rotate(Vector3.up, Mathf.Lerp(200f, 1500f, t) * Time.deltaTime, Space.Self);
                float sc = t < 0.7f ? Mathf.Lerp(1f, 1.35f, t / 0.7f) : Mathf.Lerp(1.35f, 0f, (t - 0.7f) / 0.3f);
                spin.localScale = Vector3.one * Mathf.Max(0.001f, sc);
                halo.localScale = Vector3.one * keyScale * Mathf.Lerp(0.55f, 2.2f, t);
                haloMat.color = new Color(accent.r, accent.g, accent.b, Mathf.Lerp(0.6f, 0f, t));
                ring.localScale = Vector3.one * keyScale * Mathf.Lerp(0.2f, 1.8f, t);
                ringMat.color = new Color(1f, 1f, 1f, (1f - t) * 0.8f);
                beamMat.color = Color.clear;
                if (t >= 1f)
                {
                    var cb = onDone;
                    onDone = null;
                    Destroy(gameObject);
                    cb?.Invoke();
                }
            }
        }

        private static float BackOut(float t)
        {
            const float c1 = 1.70158f, c3 = c1 + 1f;
            t = Mathf.Clamp01(t);
            return 1f + c3 * Mathf.Pow(t - 1f, 3f) + c1 * Mathf.Pow(t - 1f, 2f);
        }

        // ------------------------------------------------------------------ procedural assets

        private T Own<T>(T o) where T : UnityEngine.Object { owned.Add(o); return o; }

        private Mesh TorusMesh(float R, float r, int seg, int side)
        {
            var v = new List<Vector3>();
            var n = new List<Vector3>();
            var uv = new List<Vector2>();
            var tri = new List<int>();
            for (int i = 0; i <= seg; i++)
            {
                float a = i / (float)seg * Mathf.PI * 2f;
                Vector3 c = new Vector3(Mathf.Cos(a) * R, Mathf.Sin(a) * R, 0f);
                for (int j = 0; j <= side; j++)
                {
                    float b = j / (float)side * Mathf.PI * 2f;
                    Vector3 dir = new Vector3(Mathf.Cos(a) * Mathf.Cos(b), Mathf.Sin(a) * Mathf.Cos(b), Mathf.Sin(b));
                    v.Add(c + dir * r);
                    n.Add(dir);
                    uv.Add(new Vector2(i / (float)seg, j / (float)side));
                }
            }
            int row = side + 1;
            for (int i = 0; i < seg; i++)
            {
                for (int j = 0; j < side; j++)
                {
                    int a0 = i * row + j, a1 = (i + 1) * row + j;
                    tri.Add(a0); tri.Add(a1); tri.Add(a0 + 1);
                    tri.Add(a1); tri.Add(a1 + 1); tri.Add(a0 + 1);
                }
            }
            var m = new Mesh { name = "KeyTorus" };
            m.SetVertices(v);
            m.SetNormals(n);
            m.SetUVs(0, uv);
            m.SetTriangles(tri, 0);
            m.RecalculateBounds();
            return m;
        }

        private Texture2D SoftDot()
        {
            const int s = 64;
            var t = Own(new Texture2D(s, s, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp });
            for (int y = 0; y < s; y++)
            for (int x = 0; x < s; x++)
            {
                float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(s / 2f, s / 2f)) / (s / 2f);
                float a = Mathf.Clamp01(1f - d);
                t.SetPixel(x, y, new Color(1f, 1f, 1f, a * a));
            }
            t.Apply();
            return t;
        }

        private Texture2D RingTex()
        {
            const int s = 128;
            var t = Own(new Texture2D(s, s, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp });
            for (int y = 0; y < s; y++)
            for (int x = 0; x < s; x++)
            {
                float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(s / 2f, s / 2f)) / (s / 2f);
                float a = Mathf.Clamp01(1f - Mathf.Abs(d - 0.85f) / 0.1f);
                t.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }
            t.Apply();
            return t;
        }

        private Texture2D BeamTex()
        {
            const int w = 32, h = 64;
            var t = Own(new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp });
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float across = 1f - Mathf.Abs((x + 0.5f) / w * 2f - 1f);
                float along = Mathf.Sin((y + 0.5f) / h * Mathf.PI);
                t.SetPixel(x, y, new Color(1f, 1f, 1f, across * across * along));
            }
            t.Apply();
            return t;
        }

        private void OnDestroy()
        {
            foreach (var o in owned) if (o != null) Destroy(o);
        }
    }
}
