using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace ARPortal
{
    /// <summary>
    /// Sci-fi gateway built at runtime around the portal opening:
    /// chamfered octagonal opening, layered gun-metal armour, side pylons, top cap and feet,
    /// cyan light strips with a travelling pulse, animated electric energy rim, inner glow haze,
    /// floor light brackets + floor glow, and an opening sequence (armour assembles, lights power on, iris opens).
    /// Lives in the Doorway's local space: opening centre = (0,0,0), floor at y = -1.1, outside = -Z.
    /// </summary>
    public class FuturisticPortalFrame : MonoBehaviour
    {
        // opening
        private const float HalfW = 0.62f;
        private const float HalfH = 1.1f;
        private const float ChamferTop = 0.32f;
        private const float ChamferBottom = 0.14f;

        private Color lightColor = new Color(0.25f, 0.88f, 1f);
        private Material metalMat, armorMat, silverMat, lightMat, energyMatA, energyMatB, hazeMat, floorGlowMat;
        private readonly List<Material> ownedMaterials = new List<Material>();
        private readonly List<Transform> armorPieces = new List<Transform>();
        private readonly List<Vector3> armorScales = new List<Vector3>();
        private readonly List<Renderer> lightStrips = new List<Renderer>();
        private readonly List<float> stripPhase = new List<float>();
        private MaterialPropertyBlock mpb;
        private Transform maskOutside, maskInside;
        private float lightsPower, energyPower, openTime;
        private bool built;

        private static readonly int ColorId = Shader.PropertyToID("_Color");

        public void Build(Transform doorway, GameObject oldFrame, GameObject maskOutsideGo, GameObject maskInsideGo)
        {
            if (built) return;
            built = true;
            mpb = new MaterialPropertyBlock();

            // Hide the old box pillars (keep their objects so prefab references stay valid)
            if (oldFrame != null)
            {
                foreach (var r in oldFrame.GetComponentsInChildren<Renderer>(true)) r.enabled = false;
            }

            CreateMaterials();
            Vector2[] poly = OpeningPolygon();

            // Octagonal stencil masks replace the rectangular quads
            if (maskOutsideGo != null) maskOutside = ReshapeMask(maskOutsideGo, poly, true);
            if (maskInsideGo != null) maskInside = ReshapeMask(maskInsideGo, poly, false);

            var root = new GameObject("FuturisticFrame").transform;
            root.SetParent(doorway, false);

            BuildRing(root, poly);
            BuildPylonsAndCap(root);
            BuildEnergyRim(root, poly);
            BuildHaze(root, poly);
            BuildFloor(root);

            StartCoroutine(OpenSequence());
        }

        public void SetLightColor(Color c)
        {
            lightColor = c;
            if (energyMatA != null) energyMatA.color = Boost(c, 1.6f);
            if (energyMatB != null) energyMatB.color = Boost(Color.Lerp(c, Color.white, 0.5f), 1.4f);
        }

        private static Color Boost(Color c, float k)
        {
            return new Color(c.r * k, c.g * k, c.b * k, 1f);
        }

        // ------------------------------------------------------------------ geometry helpers

        private static Vector2[] OpeningPolygon()
        {
            // counter-clockwise (x right, y up)
            return new[]
            {
                new Vector2(-HalfW + ChamferBottom, -HalfH), new Vector2(HalfW - ChamferBottom, -HalfH),
                new Vector2(HalfW, -HalfH + ChamferBottom), new Vector2(HalfW, HalfH - ChamferTop),
                new Vector2(HalfW - ChamferTop, HalfH), new Vector2(-HalfW + ChamferTop, HalfH),
                new Vector2(-HalfW, HalfH - ChamferTop), new Vector2(-HalfW, -HalfH + ChamferBottom)
            };
        }

        private Transform ReshapeMask(GameObject go, Vector2[] poly, bool facesOutside)
        {
            var mf = go.GetComponent<MeshFilter>();
            if (mf == null) return go.transform;
            var mesh = new Mesh { name = facesOutside ? "PortalMaskOct_Out" : "PortalMaskOct_In" };
            var verts = new Vector3[poly.Length + 1];
            verts[0] = Vector3.zero;
            for (int i = 0; i < poly.Length; i++) verts[i + 1] = new Vector3(poly[i].x, poly[i].y, 0f);
            var tris = new List<int>();
            for (int i = 0; i < poly.Length; i++)
            {
                int a = i + 1, b = (i + 1) % poly.Length + 1;
                // Unity front faces are clockwise as seen by the camera.
                if (facesOutside) { tris.Add(0); tris.Add(b); tris.Add(a); }   // seen from -Z
                else { tris.Add(0); tris.Add(a); tris.Add(b); }                 // seen from +Z
            }
            mesh.vertices = verts;
            mesh.triangles = tris.ToArray();
            mesh.RecalculateBounds();
            mf.sharedMesh = mesh;
            if (!facesOutside) SetupRealityWindow(go);
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = Vector3.one;
            return go.transform;
        }

        /// <summary>
        /// Inside view: instead of a stencil hole (which ignored depth and showed the door through walls),
        /// grab the real camera image before the world renders, then paint it into the doorway after the
        /// world with a normal depth test. Two materials on one submesh = the mesh is drawn once per material.
        /// </summary>
        private void SetupRealityWindow(GameObject go)
        {
            var mr = go.GetComponent<MeshRenderer>();
            if (mr == null) return;
            Shader grab = Shader.Find("ARPortal/PortalRealityGrab");
            Shader window = Shader.Find("ARPortal/PortalRealityWindow");
            if (grab == null || window == null)
            {
                Debug.LogWarning("[PortalFrame] Reality window shaders missing - keeping stencil mask");
                return;
            }
            var grabMat = new Material(grab) { name = "PortalRealityGrab (runtime)" };
            var windowMat = new Material(window) { name = "PortalRealityWindow (runtime)" };
            ownedMaterials.Add(grabMat);
            ownedMaterials.Add(windowMat);
            mr.sharedMaterials = new[] { grabMat, windowMat };
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            HasRealityWindow = true;
        }

        /// <summary>True when the depth-tested reality window replaced the inside stencil mask.</summary>
        public bool HasRealityWindow { get; private set; }

        private Transform Box(Transform parent, string n, Vector3 pos, Vector3 size, Quaternion rot, Material mat, bool isArmor, bool castShadow = true)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = n;
            var col = go.GetComponent<Collider>();
            if (col != null) Destroy(col);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = rot;
            go.transform.localScale = size;
            var mr = go.GetComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = castShadow ? ShadowCastingMode.On : ShadowCastingMode.Off;
            mr.receiveShadows = true;
            if (isArmor)
            {
                armorPieces.Add(go.transform);
                armorScales.Add(size);
                go.transform.localScale = new Vector3(size.x, 0.0001f, size.z);
            }
            return go.transform;
        }

        private void LightStrip(Transform parent, string n, Vector3 pos, Vector3 size, Quaternion rot, float phase)
        {
            var t = Box(parent, n, pos, size, rot, lightMat, false, false);
            var r = t.GetComponent<Renderer>();
            lightStrips.Add(r);
            stripPhase.Add(phase);
            mpb.SetColor(ColorId, Color.black);
            r.SetPropertyBlock(mpb);
        }

        // ------------------------------------------------------------------ parts

        private void BuildRing(Transform root, Vector2[] poly)
        {
            const float innerT = 0.09f, innerD = 0.34f;
            const float armorT = 0.15f, armorD = 0.26f;
            float perimeter = 0f;
            for (int i = 0; i < poly.Length; i++)
            {
                Vector2 a = poly[i], b = poly[(i + 1) % poly.Length];
                Vector2 d = b - a;
                float len = d.magnitude;
                Vector2 dir = d / len;
                Vector2 nrm = new Vector2(dir.y, -dir.x); // outward for CCW polygon
                Vector2 mid = (a + b) * 0.5f;
                Quaternion rot = Quaternion.Euler(0f, 0f, Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg);

                // inner frame band (silver edge), slightly longer so the corners close
                Vector2 p1 = mid + nrm * (innerT * 0.5f);
                Box(root, "InnerBand" + i, new Vector3(p1.x, p1.y, 0f), new Vector3(len + innerT * 0.85f, innerT, innerD), rot, silverMat, true);

                // armour plate
                Vector2 p2 = mid + nrm * (innerT + armorT * 0.5f);
                Box(root, "Armor" + i, new Vector3(p2.x, p2.y, 0f), new Vector3(len + armorT * 1.1f, armorT, armorD), rot, armorMat, true);

                // raised greeble plates on long edges
                if (len > 0.5f)
                {
                    for (int k = -1; k <= 1; k += 2)
                    {
                        Vector2 g = mid + dir * (len * 0.28f * k) + nrm * (innerT + armorT * 0.55f);
                        Box(root, "Plate" + i + "_" + k, new Vector3(g.x, g.y, 0f), new Vector3(len * 0.26f, armorT * 0.75f, armorD + 0.08f), rot, metalMat, true);
                    }
                }

                // inner glowing edge on both faces
                Vector2 lp = mid + nrm * 0.012f;
                for (int side = -1; side <= 1; side += 2)
                {
                    LightStrip(root, "EdgeLight" + i + (side < 0 ? "F" : "B"), new Vector3(lp.x, lp.y, side * (innerD * 0.5f + 0.004f)), new Vector3(len * 0.92f, 0.022f, 0.008f), rot, perimeter);
                }
                // light slit in the armour (front + back)
                Vector2 sp = mid + nrm * (innerT + armorT * 0.5f);
                if (len > 0.3f)
                {
                    for (int side = -1; side <= 1; side += 2)
                    {
                        LightStrip(root, "ArmorLight" + i + (side < 0 ? "F" : "B"), new Vector3(sp.x, sp.y, side * (armorD * 0.5f + 0.004f)), new Vector3(len * 0.45f, 0.03f, 0.008f), rot, perimeter + len * 0.5f);
                    }
                }
                perimeter += len;
            }
        }

        private void BuildPylonsAndCap(Transform root)
        {
            float px = HalfW + 0.09f + 0.15f + 0.13f;
            for (int s = -1; s <= 1; s += 2)
            {
                float x = s * px;
                Box(root, "Pylon" + s, new Vector3(x, -0.05f, 0f), new Vector3(0.26f, 2.3f, 0.44f), Quaternion.identity, armorMat, true);
                Box(root, "PylonCore" + s, new Vector3(x, -0.05f, 0f), new Vector3(0.18f, 2.0f, 0.5f), Quaternion.identity, metalMat, true);
                Box(root, "PylonTop" + s, new Vector3(x - s * 0.05f, 1.12f, 0f), new Vector3(0.34f, 0.18f, 0.5f), Quaternion.Euler(0, 0, s * 18f), silverMat, true);
                Box(root, "Foot" + s, new Vector3(x + s * 0.02f, -HalfH + 0.05f, 0f), new Vector3(0.4f, 0.1f, 0.6f), Quaternion.identity, silverMat, true);
                for (int side = -1; side <= 1; side += 2)
                {
                    float z = side * 0.254f;
                    LightStrip(root, "PylonLightA" + s + side, new Vector3(x, 0.35f, z), new Vector3(0.035f, 0.85f, 0.008f), Quaternion.identity, 2f + s);
                    LightStrip(root, "PylonLightB" + s + side, new Vector3(x, -0.6f, z), new Vector3(0.035f, 0.55f, 0.008f), Quaternion.identity, 3f + s);
                    LightStrip(root, "FootLight" + s + side, new Vector3(x + s * 0.02f, -HalfH + 0.05f, side * 0.304f), new Vector3(0.22f, 0.03f, 0.008f), Quaternion.identity, 4f);
                }
            }
            float capY = HalfH + 0.09f + 0.15f + 0.05f;
            Box(root, "Cap", new Vector3(0f, capY, 0f), new Vector3(1.55f, 0.16f, 0.46f), Quaternion.identity, armorMat, true);
            Box(root, "CapCore", new Vector3(0f, capY + 0.07f, 0f), new Vector3(0.9f, 0.12f, 0.52f), Quaternion.identity, silverMat, true);
            for (int side = -1; side <= 1; side += 2)
            {
                LightStrip(root, "CapLight" + side, new Vector3(0f, capY, side * 0.234f), new Vector3(0.75f, 0.04f, 0.008f), Quaternion.identity, 0f);
            }
        }

        private void BuildEnergyRim(Transform root, Vector2[] poly)
        {
            // dense perimeter samples
            var pts = new List<Vector2>();
            var nrms = new List<Vector2>();
            var dist = new List<float>();
            float acc = 0f;
            for (int i = 0; i < poly.Length; i++)
            {
                Vector2 a = poly[i], b = poly[(i + 1) % poly.Length];
                Vector2 d = b - a;
                float len = d.magnitude;
                Vector2 dir = d / len;
                Vector2 nrm = new Vector2(dir.y, -dir.x);
                int steps = Mathf.Max(2, Mathf.CeilToInt(len / 0.04f));
                for (int k = 0; k < steps; k++)
                {
                    float f = k / (float)steps;
                    pts.Add(a + d * f);
                    nrms.Add(nrm);
                    dist.Add(acc + len * f);
                }
                acc += len;
            }
            pts.Add(poly[0]); nrms.Add(nrms[0]); dist.Add(acc);

            Mesh MakeBand(float inner, float outer, float tile)
            {
                var mesh = new Mesh { name = "EnergyRim" };
                var v = new List<Vector3>();
                var uv = new List<Vector2>();
                var tri = new List<int>();
                for (int i = 0; i < pts.Count; i++)
                {
                    Vector2 p = pts[i], n = nrms[i];
                    Vector2 pIn = p - n * inner, pOut = p + n * outer;
                    v.Add(new Vector3(pIn.x, pIn.y, 0f));
                    v.Add(new Vector3(pOut.x, pOut.y, 0f));
                    uv.Add(new Vector2(dist[i] / tile, 0f));
                    uv.Add(new Vector2(dist[i] / tile, 1f));
                    if (i < pts.Count - 1)
                    {
                        int b0 = i * 2;
                        tri.Add(b0); tri.Add(b0 + 1); tri.Add(b0 + 2);
                        tri.Add(b0 + 1); tri.Add(b0 + 3); tri.Add(b0 + 2);
                    }
                }
                mesh.SetVertices(v);
                mesh.SetUVs(0, uv);
                mesh.SetTriangles(tri, 0);
                mesh.RecalculateNormals();
                mesh.RecalculateBounds();
                return mesh;
            }

            CreateMeshObject(root, "EnergyRimA", MakeBand(0.16f, 0.005f, 0.55f), energyMatA);
            CreateMeshObject(root, "EnergyRimB", MakeBand(0.10f, 0.005f, 0.33f), energyMatB);
        }

        private void CreateMeshObject(Transform root, string n, Mesh mesh, Material mat)
        {
            var go = new GameObject(n);
            go.transform.SetParent(root, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
        }

        private void BuildHaze(Transform root, Vector2[] poly)
        {
            if (hazeMat == null) return;
            var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
            go.name = "EnergyHaze";
            var col = go.GetComponent<Collider>();
            if (col != null) Destroy(col);
            go.transform.SetParent(root, false);
            go.transform.localPosition = Vector3.zero;
            go.transform.localScale = new Vector3(HalfW * 2f, HalfH * 2f, 1f);
            var mr = go.GetComponent<MeshRenderer>();
            mr.sharedMaterial = hazeMat;
            mr.shadowCastingMode = ShadowCastingMode.Off;

            // second quad facing the other way so the haze is visible from inside too
            var back = Instantiate(go, root);
            back.name = "EnergyHazeBack";
            back.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
        }

        private void BuildFloor(Transform root)
        {
            float y = -HalfH + 0.004f;
            Quaternion r0 = Quaternion.identity;
            // brackets in front of the door (outside = -Z) like a landing pad
            const float w = 1.15f, zFar = -1.05f, zNear = -0.32f, t = 0.028f, h = 0.006f;
            LightStrip(root, "FloorFL", new Vector3(-w + 0.22f, y, zFar), new Vector3(0.44f, h, t), r0, 6f);
            LightStrip(root, "FloorFR", new Vector3(w - 0.22f, y, zFar), new Vector3(0.44f, h, t), r0, 6f);
            LightStrip(root, "FloorSL", new Vector3(-w, y, (zFar + zNear) * 0.5f), new Vector3(t, h, zNear - zFar), r0, 5.5f);
            LightStrip(root, "FloorSR", new Vector3(w, y, (zFar + zNear) * 0.5f), new Vector3(t, h, zNear - zFar), r0, 5.5f);
            LightStrip(root, "FloorBase", new Vector3(0f, y, -0.25f), new Vector3(1.3f, h, t), r0, 5f);
            LightStrip(root, "FloorBaseIn", new Vector3(0f, y, 0.25f), new Vector3(1.3f, h, t), r0, 5f);

            if (floorGlowMat != null)
            {
                var g = GameObject.CreatePrimitive(PrimitiveType.Quad);
                g.name = "FloorGlow";
                var col = g.GetComponent<Collider>();
                if (col != null) Destroy(col);
                g.transform.SetParent(root, false);
                g.transform.localPosition = new Vector3(0f, -HalfH + 0.002f, -0.45f);
                g.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                g.transform.localScale = new Vector3(2.8f, 1.9f, 1f);
                var mr = g.GetComponent<MeshRenderer>();
                mr.sharedMaterial = floorGlowMat;
                mr.shadowCastingMode = ShadowCastingMode.Off;
            }
        }

        // ------------------------------------------------------------------ materials

        private Material Own(Material m)
        {
            ownedMaterials.Add(m);
            return m;
        }

        private void CreateMaterials()
        {
            Shader portal = Shader.Find("ARPortal/PortalStencilStandard");
            Shader unlitColor = Shader.Find("Unlit/Color");
            Shader sprite = Shader.Find("Sprites/Default");

            Material Metal(Color c, float smooth, float detail)
            {
                var m = Own(new Material(portal));
                m.SetColor("_Color", c);
                m.SetFloat("_Smoothness", smooth);
                m.SetFloat("_DetailStrength", detail);
                m.SetFloat("_DetailScale", 7f);
                m.SetFloat("_FogAmount", 0f);
                m.SetInt("_StencilComp", (int)CompareFunction.Always);
                m.SetInt("_Cull", (int)CullMode.Back);
                m.enableInstancing = true;
                return m;
            }

            metalMat = Metal(new Color(0.20f, 0.22f, 0.26f), 0.7f, 0.25f);
            armorMat = Metal(new Color(0.11f, 0.12f, 0.15f), 0.55f, 0.35f);
            silverMat = Metal(new Color(0.62f, 0.65f, 0.70f), 0.85f, 0.15f);

            lightMat = Own(new Material(unlitColor != null ? unlitColor : portal));
            lightMat.color = lightColor;

            Texture2D electric = CreateElectricTexture();
            Material Energy(float cutoff, Color c)
            {
                var m = Own(new Material(portal));
                m.mainTexture = electric;
                m.SetColor("_Color", c);
                m.SetFloat("_Unlit", 1f);
                m.SetFloat("_Cutoff", cutoff);
                m.SetFloat("_FogAmount", 0f);
                m.SetInt("_Cull", (int)CullMode.Off);
                m.SetInt("_StencilComp", (int)CompareFunction.Always);
                m.renderQueue = (int)RenderQueue.AlphaTest + 10;
                return m;
            }
            energyMatA = Energy(0.55f, Boost(lightColor, 1.6f));
            energyMatB = Energy(0.62f, Boost(Color.Lerp(lightColor, Color.white, 0.5f), 1.4f));
            energyMatB.mainTextureScale = new Vector2(1f, 1f);

            if (sprite != null)
            {
                hazeMat = Own(new Material(sprite));
                hazeMat.mainTexture = CreateHazeTexture();
                hazeMat.color = new Color(lightColor.r, lightColor.g, lightColor.b, 0f);
                hazeMat.renderQueue = 3050;

                floorGlowMat = Own(new Material(sprite));
                floorGlowMat.mainTexture = UIKit.Glow != null ? UIKit.Glow.texture : null;
                floorGlowMat.color = new Color(lightColor.r, lightColor.g, lightColor.b, 0f);
                floorGlowMat.renderQueue = 3040;
            }
        }

        private static Texture2D electricTex, hazeTex;

        /// <summary>Thin crackling lightning lines (alpha), strongest at the outer edge of the band (v = 1).</summary>
        private static Texture2D CreateElectricTexture()
        {
            if (electricTex != null) return electricTex;
            const int w = 256, h = 64;
            electricTex = new Texture2D(w, h, TextureFormat.RGBA32, true);
            electricTex.wrapMode = TextureWrapMode.Repeat;
            electricTex.filterMode = FilterMode.Bilinear;
            var px = new Color32[w * h];
            var rnd = new System.Random(7);
            float[] lattice = new float[64 * 16];
            for (int i = 0; i < lattice.Length; i++) lattice[i] = (float)rnd.NextDouble();
            float Noise(float x, float y, int px0, int py0)
            {
                int x0 = Mathf.FloorToInt(x), y0 = Mathf.FloorToInt(y);
                float fx = x - x0, fy = y - y0;
                fx = fx * fx * (3 - 2 * fx); fy = fy * fy * (3 - 2 * fy);
                float L(int xx, int yy) => lattice[(((yy % py0) + py0) % py0) * 64 + (((xx % px0) + px0) % px0)];
                return Mathf.Lerp(Mathf.Lerp(L(x0, y0), L(x0 + 1, y0), fx), Mathf.Lerp(L(x0, y0 + 1), L(x0 + 1, y0 + 1), fx), fy);
            }
            for (int y = 0; y < h; y++)
            {
                float v = y / (h - 1f);
                for (int x = 0; x < w; x++)
                {
                    float u = x / (float)w;
                    // wandering line position across the band
                    float wander = Noise(u * 16f, 0.5f, 16, 16) * 0.55f + Noise(u * 48f, 3.5f, 48, 16) * 0.25f + 0.2f;
                    float wander2 = Noise(u * 24f, 7.5f, 24, 16) * 0.6f + 0.25f;
                    float line1 = Mathf.Clamp01(1f - Mathf.Abs(v - wander) * 22f);
                    float line2 = Mathf.Clamp01(1f - Mathf.Abs(v - wander2) * 30f) * (Noise(u * 8f, 9.5f, 8, 16) > 0.45f ? 1f : 0f);
                    float edge = Mathf.Clamp01((v - 0.86f) * 7f);
                    float a = Mathf.Max(Mathf.Max(line1, line2), edge);
                    float core = Mathf.Clamp01(a * 1.4f - 0.4f);
                    byte c = (byte)(180 + 75 * core);
                    px[y * w + x] = new Color32(c, c, c, (byte)(a * 255f));
                }
            }
            electricTex.SetPixels32(px);
            electricTex.Apply(true, true);
            return electricTex;
        }

        /// <summary>Glow that hugs the inside of the octagonal opening, transparent in the middle.</summary>
        private static Texture2D CreateHazeTexture()
        {
            if (hazeTex != null) return hazeTex;
            const int w = 128, h = 228;
            hazeTex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            hazeTex.wrapMode = TextureWrapMode.Clamp;
            Vector2[] poly = OpeningPolygon();
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    Vector2 p = new Vector2(((x + 0.5f) / w - 0.5f) * HalfW * 2f, ((y + 0.5f) / h - 0.5f) * HalfH * 2f);
                    float d = DistanceInside(p, poly);
                    float a = d < 0f ? 0f : Mathf.Exp(-d / 0.07f) * 0.85f + Mathf.Exp(-d / 0.3f) * 0.12f;
                    px[y * w + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(a) * 255f));
                }
            }
            hazeTex.SetPixels32(px);
            hazeTex.Apply(false, true);
            return hazeTex;
        }

        /// <summary>Distance from p to the polygon border, positive inside, negative outside.</summary>
        private static float DistanceInside(Vector2 p, Vector2[] poly)
        {
            float best = float.MaxValue;
            bool inside = true;
            for (int i = 0; i < poly.Length; i++)
            {
                Vector2 a = poly[i], b = poly[(i + 1) % poly.Length];
                Vector2 ab = b - a;
                float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
                best = Mathf.Min(best, (a + ab * t - p).magnitude);
                float cross = ab.x * (p.y - a.y) - ab.y * (p.x - a.x);
                if (cross < 0f) inside = false;
            }
            return inside ? best : -best;
        }

        // ------------------------------------------------------------------ animation

        private IEnumerator OpenSequence()
        {
            if (maskOutside != null) maskOutside.localScale = new Vector3(0.001f, 0.001f, 1f);
            if (maskInside != null) maskInside.localScale = new Vector3(0.001f, 0.001f, 1f);
            openTime = 0f;
            const float duration = 1.6f;
            while (openTime < duration)
            {
                openTime += Time.deltaTime;
                // armour assembles (staggered)
                for (int i = 0; i < armorPieces.Count; i++)
                {
                    if (armorPieces[i] == null) continue;
                    float k = Mathf.Clamp01((openTime - i * 0.012f) / 0.45f);
                    float e = EaseOutBack(k);
                    Vector3 s = armorScales[i];
                    armorPieces[i].localScale = new Vector3(s.x * Mathf.Max(0.0001f, e), s.y * Mathf.Max(0.0001f, e), s.z);
                }
                lightsPower = Mathf.Clamp01((openTime - 0.45f) / 0.5f);
                energyPower = Mathf.Clamp01((openTime - 0.8f) / 0.6f);
                float iris = EaseOutCubic(Mathf.Clamp01((openTime - 0.75f) / 0.7f));
                Vector3 ms = new Vector3(Mathf.Max(0.001f, iris), Mathf.Max(0.001f, iris), 1f);
                if (maskOutside != null) maskOutside.localScale = ms;
                if (maskInside != null) maskInside.localScale = ms;
                yield return null;
            }
            for (int i = 0; i < armorPieces.Count; i++)
            {
                if (armorPieces[i] != null) armorPieces[i].localScale = armorScales[i];
            }
            if (maskOutside != null) maskOutside.localScale = Vector3.one;
            if (maskInside != null) maskInside.localScale = Vector3.one;
            lightsPower = 1f;
            energyPower = 1f;
        }

        private static float EaseOutBack(float t)
        {
            const float c1 = 1.70158f, c3 = c1 + 1f;
            return 1f + c3 * Mathf.Pow(t - 1f, 3f) + c1 * Mathf.Pow(t - 1f, 2f);
        }

        private static float EaseOutCubic(float t) { return 1f - Mathf.Pow(1f - t, 3f); }

        private void Update()
        {
            if (!built) return;
            float time = Time.time;

            // travelling light pulse along the strips
            for (int i = 0; i < lightStrips.Count; i++)
            {
                var r = lightStrips[i];
                if (r == null) continue;
                float wave = 0.72f + 0.28f * Mathf.Sin(time * 3.2f - stripPhase[i] * 2.2f);
                float flicker = lightsPower < 1f ? (Mathf.PerlinNoise(i * 1.7f, time * 25f) > 0.35f ? 1f : 0.15f) : 1f;
                Color c = lightColor * (wave * lightsPower * flicker);
                c.a = 1f;
                mpb.SetColor(ColorId, c);
                r.SetPropertyBlock(mpb);
            }

            if (energyMatA != null)
            {
                energyMatA.mainTextureOffset = new Vector2(time * 0.9f, 0f);
                energyMatA.SetFloat("_Cutoff", Mathf.Lerp(0.99f, 0.5f + 0.06f * Mathf.Sin(time * 11f), energyPower));
            }
            if (energyMatB != null)
            {
                energyMatB.mainTextureOffset = new Vector2(-time * 1.6f, 0f);
                energyMatB.SetFloat("_Cutoff", Mathf.Lerp(0.99f, 0.6f + 0.08f * Mathf.Sin(time * 17f + 1f), energyPower));
            }
            if (hazeMat != null)
            {
                float a = (0.55f + 0.2f * Mathf.Sin(time * 2.1f)) * energyPower;
                hazeMat.color = new Color(lightColor.r, lightColor.g, lightColor.b, a);
            }
            if (floorGlowMat != null)
            {
                float a = (0.28f + 0.08f * Mathf.Sin(time * 1.7f)) * lightsPower;
                floorGlowMat.color = new Color(lightColor.r, lightColor.g, lightColor.b, a);
            }
        }

        private void OnDestroy()
        {
            foreach (var m in ownedMaterials)
            {
                if (m != null) Destroy(m);
            }
        }
    }
}
