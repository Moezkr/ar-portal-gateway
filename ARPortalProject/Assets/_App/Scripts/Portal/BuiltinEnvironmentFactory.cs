using UnityEngine;

namespace ARPortal
{
    public static class BuiltinEnvironmentFactory
    {
        public static GameObject CreateBuiltinWorld(string envId)
        {
            Shader stencilShader = Shader.Find("ARPortal/PortalStencilStandard");
            if (stencilShader == null)
            {
                Debug.LogWarning("[BuiltinWorld] ARPortal/PortalStencilStandard shader not found.");
                stencilShader = Shader.Find("Standard");
            }

            switch (envId)
            {
                case "dark_city":
                    return BuildDarkCityWorld(stencilShader);
                case "winter_valley":
                    return BuildWinterValleyWorld(stencilShader);
                case "rocky_desert":
                    return BuildRockyDesertWorld(stencilShader);
                case "fantasy_adventure":
                default:
                    return BuildFantasyAdventureWorld(stencilShader);
            }
        }

        private static GameObject BuildFantasyAdventureWorld(Shader sh)
        {
            GameObject root = new GameObject("FantasyAdventure_Builtin");
            CreateSkyDome(root.transform, sh, new Color(0.28f, 0.72f, 0.98f));

            Material meadowMat = CreateMat(sh, new Color(0.18f, 0.62f, 0.26f));
            Material pathMat = CreateMat(sh, new Color(0.62f, 0.50f, 0.34f));
            Material waterMat = CreateMat(sh, new Color(0.10f, 0.72f, 0.88f), unlit: true);
            Material trunkMat = CreateMat(sh, new Color(0.42f, 0.25f, 0.14f));
            Material leafMat = CreateMat(sh, new Color(0.12f, 0.50f, 0.20f));
            Material stoneMat = CreateMat(sh, new Color(0.50f, 0.54f, 0.58f));
            Material crystalMat = CreateMat(sh, new Color(0.32f, 0.96f, 0.86f), unlit: true);

            CreatePrimitive(PrimitiveType.Plane, root.transform, "MeadowGround", new Vector3(0f, -0.02f, 12f), new Vector3(10f, 1f, 10f), meadowMat);
            CreatePrimitive(PrimitiveType.Cube, root.transform, "StoneTrail", new Vector3(0f, 0.0f, 6.5f), new Vector3(1.5f, 0.04f, 12f), pathMat);
            CreatePrimitive(PrimitiveType.Cylinder, root.transform, "WaterfallPond", new Vector3(0f, 0.01f, 11.5f), new Vector3(5.5f, 0.03f, 4.2f), waterMat);
            CreatePrimitive(PrimitiveType.Cube, root.transform, "CliffBackdrop", new Vector3(0f, 3.5f, 17f), new Vector3(10f, 7.5f, 2.5f), stoneMat);
            CreatePrimitive(PrimitiveType.Cube, root.transform, "WaterfallStream", new Vector3(0f, 3.5f, 15.6f), new Vector3(2.0f, 7.0f, 0.2f), waterMat);

            Vector3[] trees = {
                new Vector3(-3.0f, 0f, 3.2f), new Vector3(3.0f, 0f, 3.5f),
                new Vector3(-4.2f, 0f, 7.2f), new Vector3(4.2f, 0f, 7.8f),
                new Vector3(-2.5f, 0f, 12.0f), new Vector3(2.8f, 0f, 12.5f),
                new Vector3(-5.5f, 0f, 14.5f), new Vector3(5.5f, 0f, 14.0f)
            };
            foreach (var p in trees)
                CreateTree(root.transform, p, trunkMat, leafMat);

            // Floating mystic crystal shrine ahead
            GameObject crystal = CreatePrimitive(PrimitiveType.Cube, root.transform, "MysticCrystal", new Vector3(0f, 2.0f, 6.2f), new Vector3(0.42f, 0.75f, 0.42f), crystalMat);
            crystal.transform.localRotation = Quaternion.Euler(45f, 45f, 0f);

            return root;
        }

        private static GameObject BuildDarkCityWorld(Shader sh)
        {
            GameObject root = new GameObject("DarkCity_Cyberpunk_Builtin");
            CreateSkyDome(root.transform, sh, new Color(0.06f, 0.05f, 0.16f));

            Material asphaltMat = CreateMat(sh, new Color(0.10f, 0.12f, 0.16f));
            Material stripeMat = CreateMat(sh, new Color(0.0f, 0.90f, 1.0f), unlit: true);
            Material magentaNeon = CreateMat(sh, new Color(1.0f, 0.15f, 0.72f), unlit: true);
            Material amberNeon = CreateMat(sh, new Color(1.0f, 0.65f, 0.12f), unlit: true);
            Material towerDark = CreateMat(sh, new Color(0.12f, 0.14f, 0.20f));
            Material towerMid = CreateMat(sh, new Color(0.17f, 0.20f, 0.28f));

            // Neon cyber street + wet road markings
            CreatePrimitive(PrimitiveType.Plane, root.transform, "CyberStreetFloor", new Vector3(0f, -0.02f, 16f), new Vector3(12f, 1f, 12f), asphaltMat);
            CreatePrimitive(PrimitiveType.Cube, root.transform, "SidewalkL", new Vector3(-3.8f, 0.06f, 15f), new Vector3(3.0f, 0.14f, 32f), towerMid);
            CreatePrimitive(PrimitiveType.Cube, root.transform, "SidewalkR", new Vector3(3.8f, 0.06f, 15f), new Vector3(3.0f, 0.14f, 32f), towerMid);

            for (float z = 2.0f; z <= 28.0f; z += 3.5f)
            {
                CreatePrimitive(PrimitiveType.Cube, root.transform, $"CenterStrip_{z}", new Vector3(0f, 0.0f, z), new Vector3(0.14f, 0.02f, 1.8f), stripeMat);
            }

            // Skyscrapers lining both sides + Neon signs
            for (int i = 0; i < 6; i++)
            {
                float z = 4.0f + i * 5.0f;
                float hL = 10f + (i % 3) * 4f;
                float hR = 12f + ((i + 1) % 3) * 4f;

                CreatePrimitive(PrimitiveType.Cube, root.transform, $"TowerL_{i}", new Vector3(-5.8f, hL * 0.5f, z), new Vector3(4.2f, hL, 4.2f), (i % 2 == 0) ? towerDark : towerMid);
                CreatePrimitive(PrimitiveType.Cube, root.transform, $"TowerR_{i}", new Vector3(5.8f, hR * 0.5f, z), new Vector3(4.2f, hR, 4.2f), (i % 2 == 1) ? towerDark : towerMid);

                // Vertical neon billboard bars
                Material neonMat = (i % 3 == 0) ? magentaNeon : (i % 3 == 1 ? stripeMat : amberNeon);
                CreatePrimitive(PrimitiveType.Cube, root.transform, $"NeonSignL_{i}", new Vector3(-3.65f, 3.8f + (i % 2) * 1.5f, z), new Vector3(0.12f, 2.6f, 1.4f), neonMat);
                CreatePrimitive(PrimitiveType.Cube, root.transform, $"NeonSignR_{i}", new Vector3(3.65f, 4.4f + ((i + 1) % 2) * 1.5f, z), new Vector3(0.12f, 2.2f, 1.6f), (i % 2 == 0) ? stripeMat : magentaNeon);
            }

            // Overhead neon skybridge at end of street
            CreatePrimitive(PrimitiveType.Cube, root.transform, "Skybridge", new Vector3(0f, 6.5f, 18f), new Vector3(8.5f, 0.9f, 1.8f), towerMid);
            CreatePrimitive(PrimitiveType.Cube, root.transform, "SkybridgeNeon", new Vector3(0f, 6.0f, 17.0f), new Vector3(7.6f, 0.25f, 0.15f), magentaNeon);

            return root;
        }

        private static GameObject BuildWinterValleyWorld(Shader sh)
        {
            GameObject root = new GameObject("WinterValley_Builtin");
            CreateSkyDome(root.transform, sh, new Color(0.55f, 0.78f, 0.95f));

            Material snowMat = CreateMat(sh, new Color(0.92f, 0.96f, 1.0f));
            Material iceMat = CreateMat(sh, new Color(0.45f, 0.84f, 0.98f), unlit: true);
            Material rockMat = CreateMat(sh, new Color(0.36f, 0.42f, 0.50f));
            Material trunkMat = CreateMat(sh, new Color(0.30f, 0.20f, 0.14f));
            Material snowPineMat = CreateMat(sh, new Color(0.84f, 0.93f, 0.98f));
            Material pineDarkMat = CreateMat(sh, new Color(0.10f, 0.30f, 0.24f));

            CreatePrimitive(PrimitiveType.Plane, root.transform, "SnowGround", new Vector3(0f, -0.02f, 14f), new Vector3(12f, 1f, 12f), snowMat);
            CreatePrimitive(PrimitiveType.Cylinder, root.transform, "FrozenLake", new Vector3(0f, 0.0f, 9.5f), new Vector3(6.2f, 0.02f, 4.8f), iceMat);

            // Alpine peaks around perimeter
            Vector3[] peaks = {
                new Vector3(-8f, 3.5f, 20f), new Vector3(0f, 5.2f, 23f), new Vector3(9f, 4.0f, 19f),
                new Vector3(-11f, 2.8f, 10f), new Vector3(11f, 3.2f, 11f)
            };
            foreach (var p in peaks)
            {
                GameObject peak = CreatePrimitive(PrimitiveType.Cube, root.transform, "AlpinePeak", p, new Vector3(8f, 9f, 8f), rockMat);
                peak.transform.localRotation = Quaternion.Euler(0f, 45f, 15f);
                GameObject cap = CreatePrimitive(PrimitiveType.Cube, root.transform, "SnowCap", p + new Vector3(0f, 3.2f, 0f), new Vector3(5.6f, 3.0f, 5.6f), snowMat);
                cap.transform.localRotation = Quaternion.Euler(0f, 45f, 15f);
            }

            Vector3[] pines = {
                new Vector3(-3.2f, 0f, 3.5f), new Vector3(3.1f, 0f, 4.2f),
                new Vector3(-4.5f, 0f, 7.0f), new Vector3(4.6f, 0f, 7.6f),
                new Vector3(-3.6f, 0f, 13.5f), new Vector3(3.4f, 0f, 14.0f)
            };
            foreach (var p in pines)
            {
                CreatePrimitive(PrimitiveType.Cylinder, root.transform, "PineTrunk", p + new Vector3(0f, 0.9f, 0f), new Vector3(0.28f, 0.9f, 0.28f), trunkMat);
                CreatePrimitive(PrimitiveType.Sphere, root.transform, "PineLower", p + new Vector3(0f, 2.1f, 0f), new Vector3(1.8f, 1.2f, 1.8f), pineDarkMat);
                CreatePrimitive(PrimitiveType.Sphere, root.transform, "PineSnowTop", p + new Vector3(0f, 2.9f, 0f), new Vector3(1.4f, 0.9f, 1.4f), snowPineMat);
            }

            return root;
        }

        private static GameObject BuildRockyDesertWorld(Shader sh)
        {
            GameObject root = new GameObject("RockyDesert_Builtin");
            CreateSkyDome(root.transform, sh, new Color(0.95f, 0.62f, 0.36f));

            Material sandMat = CreateMat(sh, new Color(0.84f, 0.50f, 0.28f));
            Material mesaMat = CreateMat(sh, new Color(0.64f, 0.29f, 0.16f));
            Material boulderMat = CreateMat(sh, new Color(0.52f, 0.25f, 0.15f));
            Material cactusMat = CreateMat(sh, new Color(0.22f, 0.52f, 0.24f));

            CreatePrimitive(PrimitiveType.Plane, root.transform, "DesertSand", new Vector3(0f, -0.02f, 14f), new Vector3(12f, 1f, 12f), sandMat);

            // Natural Sandstone Arch straight ahead!
            CreatePrimitive(PrimitiveType.Cube, root.transform, "ArchPillarL", new Vector3(-2.6f, 2.5f, 11f), new Vector3(1.6f, 5.2f, 1.8f), mesaMat);
            CreatePrimitive(PrimitiveType.Cube, root.transform, "ArchPillarR", new Vector3(2.6f, 2.5f, 11f), new Vector3(1.6f, 5.2f, 1.8f), mesaMat);
            CreatePrimitive(PrimitiveType.Cube, root.transform, "ArchBridge", new Vector3(0f, 5.0f, 11f), new Vector3(6.8f, 1.3f, 1.9f), mesaMat);

            // Canyon Mesas & Buttes
            CreatePrimitive(PrimitiveType.Cube, root.transform, "MesaL", new Vector3(-7.5f, 3.2f, 8f), new Vector3(5.0f, 6.5f, 6.0f), mesaMat);
            CreatePrimitive(PrimitiveType.Cube, root.transform, "MesaR", new Vector3(7.5f, 4.0f, 9f), new Vector3(5.5f, 8.0f, 6.5f), mesaMat);
            CreatePrimitive(PrimitiveType.Cube, root.transform, "DistantButte", new Vector3(0f, 4.5f, 22f), new Vector3(14.0f, 9.0f, 5.0f), boulderMat);

            // Boulders & Cacti
            Vector3[] cacti = {
                new Vector3(-2.2f, 0f, 4.0f), new Vector3(2.5f, 0f, 5.2f),
                new Vector3(-3.8f, 0f, 8.5f), new Vector3(3.4f, 0f, 14.5f)
            };
            foreach (var p in cacti)
            {
                CreatePrimitive(PrimitiveType.Cylinder, root.transform, "CactusStem", p + new Vector3(0f, 0.9f, 0f), new Vector3(0.28f, 0.9f, 0.28f), cactusMat);
                CreatePrimitive(PrimitiveType.Cube, root.transform, "CactusArm", p + new Vector3(0.32f, 1.15f, 0f), new Vector3(0.45f, 0.18f, 0.18f), cactusMat);
            }

            return root;
        }

        private static void CreateSkyDome(Transform parent, Shader sh, Color skyColor)
        {
            GameObject sky = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            sky.name = "SkyDome_360VR";
            Object.Destroy(sky.GetComponent<Collider>());
            sky.transform.SetParent(parent, false);
            sky.transform.localPosition = new Vector3(0f, 1.0f, 0f);
            sky.transform.localScale = new Vector3(90f, 90f, 90f);

            Material skyMat = new Material(sh);
            skyMat.SetColor("_Color", skyColor);
            skyMat.SetFloat("_Unlit", 1f);
            skyMat.SetInt("_Cull", 1); // Render inside of sphere
            skyMat.SetInt("_StencilRef", 1);
            skyMat.SetInt("_StencilComp", 3);
            sky.GetComponent<MeshRenderer>().material = skyMat;
        }

        private static Material CreateMat(Shader sh, Color col, bool unlit = false)
        {
            Material m = new Material(sh);
            m.SetColor("_Color", col);
            if (m.HasProperty("_Unlit")) m.SetFloat("_Unlit", unlit ? 1f : 0f);
            if (m.HasProperty("_Cull")) m.SetInt("_Cull", 2);
            if (m.HasProperty("_StencilRef")) m.SetInt("_StencilRef", 1);
            if (m.HasProperty("_StencilComp")) m.SetInt("_StencilComp", 3);
            return m;
        }

        private static GameObject CreatePrimitive(PrimitiveType type, Transform parent, string name, Vector3 localPos, Vector3 scale, Material mat)
        {
            GameObject obj = GameObject.CreatePrimitive(type);
            obj.name = name;
            Object.Destroy(obj.GetComponent<Collider>());
            obj.transform.SetParent(parent, false);
            obj.transform.localPosition = localPos;
            obj.transform.localScale = scale;
            obj.GetComponent<MeshRenderer>().material = mat;
            return obj;
        }

        private static void CreateTree(Transform parent, Vector3 pos, Material trunkMat, Material leafMat)
        {
            CreatePrimitive(PrimitiveType.Cylinder, parent, "Trunk", pos + new Vector3(0f, 1.0f, 0f), new Vector3(0.32f, 1.0f, 0.32f), trunkMat);
            CreatePrimitive(PrimitiveType.Sphere, parent, "Canopy", pos + new Vector3(0f, 2.4f, 0f), new Vector3(1.8f, 1.6f, 1.8f), leafMat);
        }
    }
}
