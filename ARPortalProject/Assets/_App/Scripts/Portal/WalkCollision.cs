using System.IO;
using UnityEngine;

namespace ARPortal
{
    /// <summary>
    /// Top-down walk map of a world (made by the EnvBuilder, file ServerData/walk/&lt;id&gt;.walk on the VPS).
    /// Cells: 0 = no floor, 1 = floor, 2 = wall / obstacle, 3 = door leaf (walkable).
    /// Coordinates are the world root's local space (the spawn / portal is at 0,0, inside is +Z).
    /// </summary>
    public class WalkGrid
    {
        public float cell, minX, minZ;
        public int width, height;
        public byte[] cells;

        public static WalkGrid Parse(byte[] data)
        {
            if (data == null || data.Length < 28) return null;
            try
            {
                using (var br = new BinaryReader(new MemoryStream(data)))
                {
                    if (br.ReadInt32() != 0x4B4C4157) return null;
                    int version = br.ReadInt32();
                    if (version != 1) return null;
                    var g = new WalkGrid
                    {
                        cell = br.ReadSingle(),
                        minX = br.ReadSingle(),
                        minZ = br.ReadSingle(),
                        width = br.ReadInt32(),
                        height = br.ReadInt32()
                    };
                    if (g.cell <= 0f || g.width <= 0 || g.height <= 0 || (long)g.width * g.height > 64L * 1024 * 1024) return null;
                    g.cells = new byte[g.width * g.height];
                    int i = 0;
                    while (i < g.cells.Length && br.BaseStream.Position + 3 <= br.BaseStream.Length)
                    {
                        byte v = br.ReadByte();
                        int run = br.ReadUInt16();
                        int end = Mathf.Min(g.cells.Length, i + run);
                        for (; i < end; i++) g.cells[i] = v;
                    }
                    return i == g.cells.Length ? g : null;
                }
            }
            catch
            {
                return null;
            }
        }

        public byte At(float x, float z)
        {
            int ix = Mathf.FloorToInt((x - minX) / cell), iz = Mathf.FloorToInt((z - minZ) / cell);
            if (ix < 0 || iz < 0 || ix >= width || iz >= height) return 0;
            return cells[iz * width + ix];
        }

        /// <summary>Free = floor under you and no wall within radius.</summary>
        public bool IsFree(float x, float z, float radius)
        {
            byte c = At(x, z);
            if (c != 1 && c != 3) return false;
            int r = Mathf.CeilToInt(radius / cell);
            float r2 = radius * radius;
            for (int dz = -r; dz <= r; dz++)
            {
                for (int dx = -r; dx <= r; dx++)
                {
                    float ox = dx * cell, oz = dz * cell;
                    if (ox * ox + oz * oz > r2) continue;
                    if (At(x + ox, z + oz) == 2) return false;
                }
            }
            return true;
        }
    }

    /// <summary>
    /// Keeps app-driven movement (step walking + HOLD glide) out of walls while you are inside a world.
    /// You can only go where there is floor, and between rooms only through doorways / door leaves.
    /// </summary>
    public static class WalkCollision
    {
        public const float BodyRadius = 0.22f;

        private static WalkGrid grid;
        private static Transform worldRoot;
        private static string gridEnvId;

        public static bool HasGrid => grid != null && worldRoot != null;

        public static void SetGrid(WalkGrid g, Transform root, string envId)
        {
            grid = g;
            worldRoot = root;
            gridEnvId = envId;
            Debug.Log(g != null
                ? $"[WalkCollision] {envId}: walk map {g.width}x{g.height} cells of {g.cell * 100f:F0} cm - walls are solid"
                : $"[WalkCollision] {envId}: no walk map - free movement");
        }

        /// <summary>Returns the part of <paramref name="worldDelta"/> that does not walk into a wall (slides along walls).</summary>
        public static Vector3 Filter(Vector3 cameraWorldPos, Vector3 worldDelta)
        {
            if (grid == null || worldRoot == null || !worldRoot.gameObject.activeInHierarchy) return worldDelta;
            var portal = PortalController.Instance;
            if (portal == null || !portal.IsPlayerInside) return worldDelta; // in the real room: no virtual walls

            Vector3 p = worldRoot.InverseTransformPoint(cameraWorldPos);
            Vector3 d = worldRoot.InverseTransformVector(worldDelta);

            // Already standing somewhere invalid (tracking jump etc.): never trap the player.
            if (!grid.IsFree(p.x, p.z, BodyRadius)) return worldDelta;

            if (grid.IsFree(p.x + d.x, p.z + d.z, BodyRadius)) return worldDelta;

            // slide along the wall: try each axis on its own
            Vector3 alt = Vector3.zero;
            if (Mathf.Abs(d.x) > 1e-5f && grid.IsFree(p.x + d.x, p.z, BodyRadius)) alt = new Vector3(d.x, 0f, 0f);
            else if (Mathf.Abs(d.z) > 1e-5f && grid.IsFree(p.x, p.z + d.z, BodyRadius)) alt = new Vector3(0f, 0f, d.z);
            if (alt == Vector3.zero)
            {
                Bumped?.Invoke();
                return Vector3.zero;
            }
            return worldRoot.TransformVector(alt);
        }

        /// <summary>Raised when a move was fully blocked by a wall.</summary>
        public static event System.Action Bumped;
    }
}
