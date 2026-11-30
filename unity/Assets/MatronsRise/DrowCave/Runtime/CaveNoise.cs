using UnityEngine;

namespace MatronsRise.DrowCave
{
    /// <summary>
    /// Deterministic 3D gradient noise (improved Perlin) plus fractal helpers.
    /// Used by the cave generator to shape rock, and by the texture baker.
    /// </summary>
    public static class CaveNoise
    {
        static readonly int[] P = BuildPerm(1337);

        static int[] BuildPerm(int seed)
        {
            var rng = new System.Random(seed);
            var p = new int[256];
            for (int i = 0; i < 256; i++) p[i] = i;
            for (int i = 255; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                (p[i], p[j]) = (p[j], p[i]);
            }
            var perm = new int[512];
            for (int i = 0; i < 512; i++) perm[i] = p[i & 255];
            return perm;
        }

        static float Fade(float t) => t * t * t * (t * (t * 6f - 15f) + 10f);

        static float Grad(int hash, float x, float y, float z)
        {
            int h = hash & 15;
            float u = h < 8 ? x : y;
            float v = h < 4 ? y : (h == 12 || h == 14 ? x : z);
            return ((h & 1) == 0 ? u : -u) + ((h & 2) == 0 ? v : -v);
        }

        /// <summary>Gradient noise in roughly [-1, 1]. Optional period makes it tile.</summary>
        public static float Perlin(float x, float y, float z, int period = 0)
        {
            int xi = Mathf.FloorToInt(x), yi = Mathf.FloorToInt(y), zi = Mathf.FloorToInt(z);
            float xf = x - xi, yf = y - yi, zf = z - zi;
            int x0 = xi, x1 = xi + 1, y0 = yi, y1 = yi + 1;
            if (period > 0)
            {
                x0 = Mod(x0, period); x1 = Mod(x1, period);
                y0 = Mod(y0, period); y1 = Mod(y1, period);
            }
            x0 &= 255; x1 &= 255; y0 &= 255; y1 &= 255;
            int z0 = zi & 255, z1 = (zi + 1) & 255;
            float u = Fade(xf), v = Fade(yf), w = Fade(zf);

            int aa = P[P[P[x0] + y0] + z0], ab = P[P[P[x0] + y1] + z0];
            int ba = P[P[P[x1] + y0] + z0], bb = P[P[P[x1] + y1] + z0];
            int aa1 = P[P[P[x0] + y0] + z1], ab1 = P[P[P[x0] + y1] + z1];
            int ba1 = P[P[P[x1] + y0] + z1], bb1 = P[P[P[x1] + y1] + z1];

            float x1a = Mathf.Lerp(Grad(aa, xf, yf, zf), Grad(ba, xf - 1, yf, zf), u);
            float x2a = Mathf.Lerp(Grad(ab, xf, yf - 1, zf), Grad(bb, xf - 1, yf - 1, zf), u);
            float y1a = Mathf.Lerp(x1a, x2a, v);
            float x1b = Mathf.Lerp(Grad(aa1, xf, yf, zf - 1), Grad(ba1, xf - 1, yf, zf - 1), u);
            float x2b = Mathf.Lerp(Grad(ab1, xf, yf - 1, zf - 1), Grad(bb1, xf - 1, yf - 1, zf - 1), u);
            float y2a = Mathf.Lerp(x1b, x2b, v);
            return Mathf.Lerp(y1a, y2a, w);
        }

        static int Mod(int a, int m) { int r = a % m; return r < 0 ? r + m : r; }

        public static float Fbm(Vector3 p, int octaves, float lacunarity = 2.03f, float gain = 0.5f)
        {
            float sum = 0f, amp = 1f, norm = 0f;
            for (int i = 0; i < octaves; i++)
            {
                sum += Perlin(p.x, p.y, p.z) * amp;
                norm += amp;
                amp *= gain;
                p = p * lacunarity + new Vector3(17.13f, 3.71f, 9.27f);
            }
            return sum / norm;
        }

        /// <summary>Ridged noise: sharp creases, good for broken rock and fractures. Range ~[0,1].</summary>
        public static float Ridged(Vector3 p, int octaves, float lacunarity = 2.1f, float gain = 0.5f)
        {
            float sum = 0f, amp = 1f, norm = 0f, prev = 1f;
            for (int i = 0; i < octaves; i++)
            {
                float n = 1f - Mathf.Abs(Perlin(p.x, p.y, p.z));
                n *= n;
                sum += n * amp * prev;
                prev = n;
                norm += amp;
                amp *= gain;
                p = p * lacunarity + new Vector3(5.1f, 11.7f, 2.3f);
            }
            return sum / norm;
        }

        /// <summary>Tileable 2D fbm over [0,1) for texture baking.</summary>
        public static float TileFbm(float u, float v, int basePeriod, int octaves, float z = 0f, float gain = 0.5f)
        {
            float sum = 0f, amp = 1f, norm = 0f;
            int period = basePeriod;
            for (int i = 0; i < octaves; i++)
            {
                sum += Perlin(u * period, v * period, z + i * 7.31f, period) * amp;
                norm += amp;
                amp *= gain;
                period *= 2;
            }
            return sum / norm;
        }

        /// <summary>Tileable Worley / cellular noise. Returns (F1, F2) distances in cell units.</summary>
        public static Vector2 TileWorley(float u, float v, int cells, int seed)
        {
            float x = u * cells, y = v * cells;
            int xi = Mathf.FloorToInt(x), yi = Mathf.FloorToInt(y);
            float f1 = 9f, f2 = 9f;
            for (int dy = -1; dy <= 1; dy++)
            for (int dx = -1; dx <= 1; dx++)
            {
                int cx = xi + dx, cy = yi + dy;
                int wx = Mod(cx, cells), wy = Mod(cy, cells);
                float px = cx + Hash01(wx, wy, seed);
                float py = cy + Hash01(wy + 101, wx + 37, seed + 7);
                float d = Mathf.Sqrt((px - x) * (px - x) + (py - y) * (py - y));
                if (d < f1) { f2 = f1; f1 = d; }
                else if (d < f2) f2 = d;
            }
            return new Vector2(f1, f2);
        }

        public static float Hash01(int x, int y, int seed)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263 + seed * 1442695041);
                h = (h ^ (h >> 13)) * 1274126177u;
                h ^= h >> 16;
                return (h & 0xFFFFFF) / 16777216f;
            }
        }

        /// <summary>Shader-style smoothstep(edge0, edge1, x).</summary>
        public static float Smooth(float e0, float e1, float x)
        {
            float t = Mathf.Clamp01((x - e0) / (e1 - e0));
            return t * t * (3f - 2f * t);
        }

        /// <summary>Pulse phase used by both the fungus shader and the light script, so they stay in sync.</summary>
        public static float PhaseFromPosition(Vector3 worldPos)
        {
            float f = worldPos.x * 0.1731f + worldPos.z * 0.2937f;
            return (f - Mathf.Floor(f)) * 6.2831853f;
        }
    }
}
