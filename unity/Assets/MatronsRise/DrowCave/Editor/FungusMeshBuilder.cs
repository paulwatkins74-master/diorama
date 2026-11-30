using System.Collections.Generic;
using UnityEngine;

namespace MatronsRise.DrowCave.EditorTools
{
    /// <summary>
    /// Builds bioluminescent fungus meshes. Vertex colours carry the animation masks used by the GlowFungus shader:
    /// r = glow, g = sway weight (0 at the root), b = per-part random, a = cap (1) or stem (0).
    /// </summary>
    public static class FungusMeshBuilder
    {
        class Builder
        {
            public readonly List<Vector3> v = new List<Vector3>();
            public readonly List<Vector2> uv = new List<Vector2>();
            public readonly List<Color> c = new List<Color>();
            public readonly List<int> t = new List<int>();

            public Mesh ToMesh(string name)
            {
                var m = new Mesh { name = name };
                m.indexFormat = v.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
                m.SetVertices(v); m.SetUVs(0, uv); m.SetColors(c); m.SetTriangles(t, 0);
                m.RecalculateNormals(); m.RecalculateBounds(); m.RecalculateTangents();
                return m;
            }

            /// <summary>Connect a grid of (rings+1) x (segs+1) vertices starting at 'start'.</summary>
            public void Grid(int start, int rings, int segs, bool flip)
            {
                for (int j = 0; j < rings; j++)
                for (int i = 0; i < segs; i++)
                {
                    int a = start + j * (segs + 1) + i, b = a + 1, cc = a + segs + 1, d = cc + 1;
                    if (!flip) { t.Add(a); t.Add(cc); t.Add(b); t.Add(b); t.Add(cc); t.Add(d); }
                    else { t.Add(a); t.Add(b); t.Add(cc); t.Add(b); t.Add(d); t.Add(cc); }
                }
            }
        }

        public enum CapStyle { Parasol, Bell, Funnel }

        public struct MushroomParams
        {
            public float stemHeight, stemRadius, capRadius, capHeight;
            public CapStyle style;
            public float lean;          // metres of tip offset
            public float leanAngle;     // direction of lean
            public float rand;          // 0..1, goes to vertex colour b
            public float spotGlow;      // glow on cap top spots
            public float gillGlow;      // glow under the cap
            public float stemGlow;      // glowing veins on the stem
            public int detail;          // 0 small, 1 medium, 2 hero
            public int seed;
            public float swayBase;      // sway weight at the stem root (for clusters on a shared root)
        }

        // ---------------------------------------------------------------- public builders

        public static Mesh GiantMushroom(int seed)
        {
            var rng = new Rng(seed);
            var b = new Builder();
            var p = new MushroomParams
            {
                stemHeight = rng.Range(4.5f, 9.5f),
                stemRadius = rng.Range(0.32f, 0.6f),
                style = rng.Chance(0.75f) ? CapStyle.Parasol : CapStyle.Funnel,
                lean = rng.Range(0.3f, 1.6f),
                leanAngle = rng.Range(0f, Mathf.PI * 2f),
                rand = rng.Value,
                spotGlow = rng.Range(0.35f, 0.9f),
                gillGlow = 1f,
                stemGlow = rng.Range(0.15f, 0.45f),
                detail = 2,
                seed = seed,
            };
            p.capRadius = p.stemHeight * rng.Range(0.32f, 0.48f);
            p.capHeight = p.capRadius * rng.Range(0.28f, 0.5f);
            AddMushroom(b, Vector3.zero, p, 1f);
            // A few root-hugging babies around the base.
            int babies = rng.Range(2, 6);
            for (int k = 0; k < babies; k++)
            {
                float a = rng.Range(0f, Mathf.PI * 2f);
                float d = p.stemRadius * rng.Range(1.6f, 3.2f);
                var q = SmallParams(rng, seed * 31 + k, rng.Range(0.25f, 0.7f));
                AddMushroom(b, new Vector3(Mathf.Cos(a) * d, -0.03f, Mathf.Sin(a) * d), q, q.stemHeight / p.stemHeight);
            }
            return b.ToMesh("GiantMushroom_" + seed);
        }

        public static Mesh SmallCluster(int seed, float scale)
        {
            var rng = new Rng(seed);
            var b = new Builder();
            int count = rng.Range(5, 15);
            float spread = 0.55f * scale;
            for (int k = 0; k < count; k++)
            {
                Vector2 o = rng.InsideUnitCircle() * spread;
                float h = rng.Range(0.12f, 0.75f) * scale * (1f - o.magnitude / spread * 0.5f);
                var q = SmallParams(rng, seed * 17 + k, h);
                AddMushroom(b, new Vector3(o.x, -0.02f, o.y), q, Mathf.Clamp01(h / (0.75f * scale)));
            }
            return b.ToMesh("FungusCluster_" + seed);
        }

        /// <summary>Bracket / shelf fungus that grows out of a wall. Local +Z points away from the wall.</summary>
        public static Mesh ShelfFungus(int seed)
        {
            var rng = new Rng(seed);
            var b = new Builder();
            int count = rng.Range(3, 8);
            float y = 0f;
            for (int k = 0; k < count; k++)
            {
                float r = rng.Range(0.18f, 0.6f);
                float x = rng.Range(-0.5f, 0.5f);
                AddShelf(b, new Vector3(x, y, -0.05f), r, rng.Range(0.6f, 1f) * r * 0.22f, rng.Value, seed * 13 + k);
                y += rng.Range(0.12f, 0.45f);
            }
            return b.ToMesh("ShelfFungus_" + seed);
        }

        /// <summary>Hanging glow-worm threads: fine sticky lines beaded with light. Hangs down from y = 0.</summary>
        public static Mesh GlowThreads(int seed)
        {
            var rng = new Rng(seed);
            var b = new Builder();
            int count = rng.Range(30, 80);
            for (int k = 0; k < count; k++)
            {
                Vector2 o = rng.InsideUnitCircle() * rng.Range(0.8f, 2.6f);
                float len = rng.Range(0.3f, 2.8f) * (rng.Chance(0.15f) ? 1.6f : 1f);
                float rnd = rng.Value;
                Vector3 top = new Vector3(o.x, 0.2f, o.y);
                // Thread: a thin 3-sided tube.
                int rings = Mathf.Max(3, Mathf.CeilToInt(len * 4f));
                int start = b.v.Count;
                const int segs = 3;
                float rad = 0.0035f;
                for (int j = 0; j <= rings; j++)
                {
                    float t = j / (float)rings;
                    Vector3 cpos = top + Vector3.down * len * t;
                    for (int i = 0; i <= segs; i++)
                    {
                        float a = i / (float)segs * Mathf.PI * 2f;
                        b.v.Add(cpos + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * rad);
                        b.uv.Add(new Vector2(i / (float)segs, t));
                        b.c.Add(new Color(0.25f, t, rnd, 0f));
                    }
                }
                b.Grid(start, rings, segs, true);
                // Glowing beads along the thread, larger near the bottom.
                int beads = Mathf.Max(2, Mathf.RoundToInt(len * rng.Range(5f, 9f)));
                for (int q = 0; q < beads; q++)
                {
                    float t = Mathf.Pow(rng.Value, 0.6f);
                    float br = Mathf.Lerp(0.006f, 0.016f, t) * rng.Range(0.7f, 1.3f);
                    AddBead(b, top + Vector3.down * len * t, br, new Color(1f, t, rnd, 1f));
                }
            }
            return b.ToMesh("GlowThreads_" + seed);
        }

        // ---------------------------------------------------------------- internals

        static MushroomParams SmallParams(Rng rng, int seed, float height)
        {
            var style = rng.Value < 0.55f ? CapStyle.Bell : (rng.Value < 0.75f ? CapStyle.Parasol : CapStyle.Funnel);
            var p = new MushroomParams
            {
                stemHeight = height,
                stemRadius = height * rng.Range(0.04f, 0.09f),
                style = style,
                lean = height * rng.Range(0.05f, 0.35f),
                leanAngle = rng.Range(0f, Mathf.PI * 2f),
                rand = rng.Value,
                spotGlow = style == CapStyle.Bell ? rng.Range(0.6f, 1f) : rng.Range(0.2f, 0.7f),
                gillGlow = 1f,
                stemGlow = rng.Range(0.1f, 0.5f),
                detail = height > 0.4f ? 1 : 0,
                seed = seed,
            };
            p.capRadius = style == CapStyle.Bell ? height * rng.Range(0.16f, 0.26f) : height * rng.Range(0.25f, 0.45f);
            p.capHeight = style == CapStyle.Bell ? p.capRadius * rng.Range(1.0f, 1.6f) : p.capRadius * rng.Range(0.3f, 0.55f);
            return p;
        }

        static Vector3 StemCurve(MushroomParams p, float t)
        {
            // Rises straight, then leans; a little S-curve for character.
            Vector3 dir = new Vector3(Mathf.Cos(p.leanAngle), 0, Mathf.Sin(p.leanAngle));
            Vector3 side = new Vector3(-dir.z, 0, dir.x);
            float lean = p.lean * t * t;
            float wiggle = Mathf.Sin(t * Mathf.PI * 1.5f + p.rand * 6f) * p.lean * 0.15f;
            return dir * lean + side * wiggle + Vector3.up * p.stemHeight * t;
        }

        static void AddMushroom(Builder b, Vector3 origin, MushroomParams p, float swayTop)
        {
            int rings = p.detail == 2 ? 30 : (p.detail == 1 ? 10 : 6);
            int segs = p.detail == 2 ? 20 : (p.detail == 1 ? 10 : 7);
            Vector3 noff = new Vector3(p.seed * 0.37f % 100f, p.seed * 0.11f % 100f, 3.3f);

            // ---- stem
            int start = b.v.Count;
            for (int j = 0; j <= rings; j++)
            {
                float t = j / (float)rings;
                Vector3 c = StemCurve(p, t);
                Vector3 tan = (StemCurve(p, Mathf.Min(1f, t + 0.01f)) - StemCurve(p, Mathf.Max(0f, t - 0.01f))).normalized;
                Quaternion rot = Quaternion.FromToRotation(Vector3.up, tan);
                float flare = 1f + 1.4f * Mathf.Pow(1f - t, 6f);           // root flare
                float taper = Mathf.Lerp(1f, 0.72f, t);
                float ringZone = p.style == CapStyle.Parasol && p.detail > 0 ? Mathf.Exp(-Mathf.Pow((t - 0.82f) * 18f, 2f)) * 0.35f : 0f; // annulus
                for (int i = 0; i <= segs; i++)
                {
                    float a = i / (float)segs * Mathf.PI * 2f;
                    Vector3 d = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                    float n = CaveNoise.Fbm(new Vector3(d.x * 1.5f, t * 3f, d.z * 1.5f) + noff, 3);
                    float r = p.stemRadius * flare * taper * (1f + 0.18f * n + ringZone);
                    b.v.Add(origin + c + rot * (d * r));
                    b.uv.Add(new Vector2(i / (float)segs, t * p.stemHeight * 0.5f));
                    // Glowing veins running up the stem.
                    float vein = Mathf.Pow(Mathf.Abs(Mathf.Sin(a * 3f + n * 2.5f + t * 2f)), 14f);
                    float glow = vein * p.stemGlow * Mathf.SmoothStep(0f, 1f, t) + ringZone * 1.2f;
                    b.c.Add(new Color(glow, Mathf.Lerp(p.swayBase, swayTop, t * t), p.rand, 0f));
                }
            }
            b.Grid(start, rings, segs, false);

            // ---- cap
            Vector3 top = origin + StemCurve(p, 1f);
            Vector3 topTan = (StemCurve(p, 1f) - StemCurve(p, 0.97f)).normalized;
            Quaternion capRot = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(Vector3.up, topTan), 0.6f);
            AddCap(b, top, capRot, p, swayTop, noff);
        }

        static void AddCap(Builder b, Vector3 top, Quaternion rot, MushroomParams p, float sway, Vector3 noff)
        {
            int segs = p.detail == 2 ? 96 : (p.detail == 1 ? 28 : 14);
            int radial = p.detail == 2 ? 18 : (p.detail == 1 ? 8 : 5);
            int under = p.detail == 2 ? 10 : (p.detail == 1 ? 4 : 3);
            int gills = p.detail == 2 ? 44 : 14;
            float R = p.capRadius, H = p.capHeight;

            // Profile of the cap: s = 0 at the centre top, 1 at the rim, then back under to the stem.
            Vector2 Profile(float s) // returns (radius, height)
            {
                switch (p.style)
                {
                    case CapStyle.Bell:
                        // Conical-bell like a glowing bonnet mushroom.
                        return new Vector2(R * Mathf.Sin(s * Mathf.PI * 0.5f) * (0.6f + 0.4f * s), H * (1f - Mathf.Pow(s, 1.6f)) - H * 0.15f * s);
                    case CapStyle.Funnel:
                        // Upturned rim with a dip in the centre.
                        return new Vector2(R * s, H * (0.35f * Mathf.Pow(s, 1.8f) + 0.15f * (1f - s) - 0.05f) );
                    default:
                        // Wide parasol with a softly drooping rim.
                        float dome = H * (1f - Mathf.Pow(s, 2.2f));
                        float droop = -H * 0.35f * CaveNoise.Smooth(0.8f, 1f, s);
                        return new Vector2(R * s, dome + droop);
                }
            }

            // Top surface
            int start = b.v.Count;
            for (int j = 0; j <= radial; j++)
            {
                float s = Mathf.Max(0.0001f, j / (float)radial);
                Vector2 pr = Profile(s);
                for (int i = 0; i <= segs; i++)
                {
                    float a = i / (float)segs * Mathf.PI * 2f;
                    Vector3 d = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                    float wob = 1f + 0.07f * CaveNoise.Perlin(d.x * 2f + noff.x, d.z * 2f, noff.y) * s;
                    float lumpy = CaveNoise.Fbm(new Vector3(d.x * s * 3f, d.z * s * 3f, 0) + noff, 3) * H * 0.08f;
                    Vector3 lp = new Vector3(d.x * pr.x * wob, pr.y + lumpy, d.z * pr.x * wob);
                    b.v.Add(top + rot * lp);
                    b.uv.Add(new Vector2(i / (float)segs * 4f, s));
                    // Glowing spots on top, a glowing rim band.
                    Vector3 sp = new Vector3(d.x * s, d.z * s, 0) * (p.detail == 2 ? 7f : 4f) + noff;
                    float spotN = CaveNoise.Perlin(sp.x, sp.y, sp.z + 1.7f);
                    float spot = CaveNoise.Smooth(0.28f, 0.42f, spotN) * p.spotGlow;
                    float rim = CaveNoise.Smooth(0.86f, 1f, s) * 0.55f;
                    float glow = Mathf.Clamp01(spot + rim);
                    if (p.style == CapStyle.Bell) glow = Mathf.Max(glow, p.spotGlow * (0.45f + 0.55f * s));
                    b.c.Add(new Color(glow, sway, p.rand, 1f));
                }
            }
            b.Grid(start, radial, segs, true);

            // Underside with gills, from the rim back in to the stem.
            int ustart = b.v.Count;
            float stemTopR = p.stemRadius * 0.75f;
            for (int j = 0; j <= under; j++)
            {
                float u = j / (float)under;                  // 0 rim, 1 at stem
                Vector2 rimP = Profile(1f);
                float r = Mathf.Lerp(rimP.x, stemTopR, u);
                float y = Mathf.Lerp(rimP.y, p.style == CapStyle.Bell ? H * 0.25f : -H * 0.05f, Mathf.Pow(u, 0.7f));
                for (int i = 0; i <= segs; i++)
                {
                    float a = i / (float)segs * Mathf.PI * 2f;
                    Vector3 d = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                    float wob = 1f + 0.07f * CaveNoise.Perlin(d.x * 2f + noff.x, d.z * 2f, noff.y) * (1f - u);
                    float gill = Mathf.Pow(Mathf.Abs(Mathf.Sin(a * gills * 0.5f)), 0.5f);
                    float depth = H * 0.12f * Mathf.Sin(u * Mathf.PI) * (gill - 0.5f);
                    Vector3 lp = new Vector3(d.x * r * wob, y + depth, d.z * r * wob);
                    b.v.Add(top + rot * lp);
                    b.uv.Add(new Vector2(i / (float)segs * 4f, 1f + u));
                    float glow = p.gillGlow * (0.55f + 0.45f * gill) * (1f - 0.3f * u);
                    b.c.Add(new Color(glow, sway, p.rand, 0.85f));
                }
            }
            b.Grid(ustart, under, segs, true);
            // Stitch rim: last ring of top equals first ring of underside position-wise (both at Profile(1)),
            // they are separate vertices so the normals stay crisp at the edge.
        }

        static void AddShelf(Builder b, Vector3 origin, float r, float thick, float rnd, int seed)
        {
            int segs = 22, radial = 7;
            Vector3 noff = new Vector3(seed * 0.71f % 50f, 2.1f, seed * 0.13f % 50f);
            // Top surface: half disc from -100 to +100 degrees around +Z.
            int start = b.v.Count;
            for (int j = 0; j <= radial; j++)
            {
                float s = Mathf.Max(0.02f, j / (float)radial);
                for (int i = 0; i <= segs; i++)
                {
                    float a = Mathf.Lerp(-1.75f, 1.75f, i / (float)segs);
                    float wav = 1f + 0.1f * CaveNoise.Perlin(a * 2f + noff.x, noff.y, noff.z);
                    float rr = r * s * wav * (0.75f + 0.25f * Mathf.Cos(a));
                    float y = thick * (1f - s * s) * 0.9f + Mathf.Sin(s * 30f) * thick * 0.06f;
                    Vector3 pnt = origin + new Vector3(Mathf.Sin(a) * rr, y, Mathf.Cos(a) * rr);
                    b.v.Add(pnt);
                    b.uv.Add(new Vector2(i / (float)segs * 2f, s));
                    // Concentric growth bands glow faintly; the rim glows strongly.
                    float band = Mathf.Pow(Mathf.Abs(Mathf.Sin(s * 14f + rnd * 6f)), 8f) * 0.35f;
                    float rim = CaveNoise.Smooth(0.85f, 1f, s);
                    b.c.Add(new Color(Mathf.Clamp01(band + rim * 0.9f), 0.15f * s, rnd, 1f));
                }
            }
            b.Grid(start, radial, segs, false);
            // Underside: flat, porous, glowing.
            int u0 = b.v.Count;
            for (int j = 0; j <= radial; j++)
            {
                float s = Mathf.Max(0.02f, j / (float)radial);
                for (int i = 0; i <= segs; i++)
                {
                    float a = Mathf.Lerp(-1.75f, 1.75f, i / (float)segs);
                    float wav = 1f + 0.1f * CaveNoise.Perlin(a * 2f + noff.x, noff.y, noff.z);
                    float rr = r * s * wav * (0.75f + 0.25f * Mathf.Cos(a));
                    Vector3 pnt = origin + new Vector3(Mathf.Sin(a) * rr, -thick * 0.15f * (1f - s), Mathf.Cos(a) * rr);
                    b.v.Add(pnt);
                    b.uv.Add(new Vector2(i / (float)segs * 2f, 1f + s));
                    b.c.Add(new Color(0.9f, 0.15f * s, rnd, 0.85f));
                }
            }
            b.Grid(u0, radial, segs, true);
        }

        static void AddBead(Builder b, Vector3 center, float radius, Color col)
        {
            // Octahedron-ish bead (tiny, bloom does the rest).
            int start = b.v.Count;
            Vector3[] dirs = { Vector3.up, Vector3.right, Vector3.forward, Vector3.left, Vector3.back, Vector3.down };
            foreach (var d in dirs)
            {
                b.v.Add(center + d * radius * (d.y != 0 ? 1.4f : 1f));
                b.uv.Add(Vector2.zero);
                b.c.Add(col);
            }
            int[] f = { 0, 2, 1, 0, 3, 2, 0, 4, 3, 0, 1, 4, 5, 1, 2, 5, 2, 3, 5, 3, 4, 5, 4, 1 };
            foreach (int i in f) b.t.Add(start + i);
        }
    }
}
