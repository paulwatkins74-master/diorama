using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace MatronsRise.DrowCave.EditorTools
{
    /// <summary>Builds the cave walls, the ground, and rock formations as meshes.</summary>
    public static class CaveMeshBuilder
    {
        public class Chunk
        {
            public Mesh mesh;
            public Vector3 center;
            public string name;
        }

        // ------------------------------------------------------------ walls and roof

        /// <summary>Builds the dome as one big welded grid, then cuts it into pieces so lights and culling work well.</summary>
        public static List<Chunk> BuildShell(CaveShape shape, int segs, int rings, int sectors, int bands)
        {
            int vertCount = segs * rings + 1; // +1 for the pole
            var pos = new Vector3[vertCount];
            var col = new Color[vertCount];
            var phiOf = new float[rings];
            for (int j = 0; j < rings; j++)
            {
                float t = j / (float)rings;              // pole excluded
                phiOf[j] = Mathf.Lerp(CaveShape.MinElevation, Mathf.PI * 0.5f, Mathf.Pow(t, 0.92f));
            }

            System.Threading.Tasks.Parallel.For(0, rings, j =>
            {
                for (int i = 0; i < segs; i++)
                {
                    float theta = i / (float)segs * Mathf.PI * 2f;
                    Vector3 p = shape.ShellPoint(theta, phiOf[j], out float cav, out float streak);
                    pos[j * segs + i] = p;
                    float elev = phiOf[j];
                    float lowWall = 1f - CaveNoise.Smooth(0.15f, 0.65f, elev);
                    float lichen = Mathf.Clamp01(lowWall * (1.2f - cav) * 1.6f + (1f - cav) * 0.3f);
                    float wet = Mathf.Clamp01(streak * 0.8f + (elev > 0.9f ? 0.25f : 0f));
                    col[j * segs + i] = new Color(cav, lichen, wet, 1f);
                }
            });
            int pole = segs * rings;
            pos[pole] = shape.ShellPoint(0f, Mathf.PI * 0.5f);
            col[pole] = new Color(0.7f, 0f, 0.3f, 1f);

            // Triangles (wound so faces point into the cave).
            var tris = new List<int>(segs * rings * 6);
            var triSector = new List<int>(segs * rings * 2);
            for (int j = 0; j < rings; j++)
            {
                int band = Mathf.Min(bands - 1, j * bands / rings);
                for (int i = 0; i < segs; i++)
                {
                    int i1 = (i + 1) % segs;
                    int a = j * segs + i, b = j * segs + i1;
                    int sector = i * sectors / segs + band * sectors;
                    if (j < rings - 1)
                    {
                        int c = (j + 1) * segs + i, d = (j + 1) * segs + i1;
                        tris.Add(a); tris.Add(b); tris.Add(c); triSector.Add(sector);
                        tris.Add(b); tris.Add(d); tris.Add(c); triSector.Add(sector);
                    }
                    else
                    {
                        tris.Add(a); tris.Add(b); tris.Add(pole); triSector.Add(sector);
                    }
                }
            }

            var normals = ComputeNormals(pos, tris);
            return Split(pos, normals, col, null, tris, triSector, sectors * bands, "CaveWall");
        }

        // ------------------------------------------------------------ ground

        public static List<Chunk> BuildGround(CaveShape shape, int segs, int sectors, out float outerRadius)
        {
            var s = shape.s;
            float maxR = 0f;
            for (int i = 0; i < 64; i++) maxR = Mathf.Max(maxR, shape.BaseRadius(i / 64f * Mathf.PI * 2f));
            outerRadius = maxR * 1.2f + 8f;

            // Ring radii: sparse on the flat floor, dense on the rubble slope.
            var radii = new List<float>();
            int innerRings = 18;
            for (int k = 1; k <= innerRings; k++) radii.Add(s.buildRadius * k / innerRings);
            float rr = s.buildRadius;
            while (rr < outerRadius)
            {
                float stepLen = Mathf.Lerp(0.55f, 1.4f, Mathf.Clamp01((rr - s.buildRadius) / (outerRadius - s.buildRadius)));
                rr += stepLen;
                radii.Add(rr);
            }
            int rings = radii.Count;
            int vertCount = 1 + rings * segs;
            var pos = new Vector3[vertCount];
            var col = new Color[vertCount];
            pos[0] = Vector3.zero;
            col[0] = new Color(1f, 0f, 0.3f, 1f);

            Vector3 wetOff = new Vector3(shape.s.seed * 0.71f, 0f, shape.s.seed * 0.37f);
            System.Threading.Tasks.Parallel.For(0, rings, k =>
            {
                float r = radii[k];
                for (int i = 0; i < segs; i++)
                {
                    float th = i / (float)segs * Mathf.PI * 2f;
                    float x = Mathf.Cos(th) * r, z = Mathf.Sin(th) * r;
                    float h = shape.GroundHeight(x, z, out float cav);
                    int idx = 1 + k * segs + i;
                    pos[idx] = new Vector3(x, h, z);
                    float slope = Mathf.Clamp01((r - s.buildRadius) / 25f);
                    // Damp patches on the flat floor reflect the fungus glow.
                    float pud = CaveNoise.Fbm(new Vector3(x, 0, z) / 11f + wetOff, 3);
                    float wet = Mathf.Clamp01(0.45f + pud * 1.6f) * (1f - slope * 0.5f);
                    float lichen = slope * Mathf.Clamp01((1f - cav) * 2.5f + 0.15f);
                    col[idx] = new Color(cav, lichen, wet, 1f);
                }
            });

            var tris = new List<int>();
            var triSector = new List<int>();
            for (int i = 0; i < segs; i++)
            {
                int i1 = (i + 1) % segs;
                int sector = i * sectors / segs;
                tris.Add(0); tris.Add(1 + i1); tris.Add(1 + i); triSector.Add(sector);
            }
            for (int k = 0; k < rings - 1; k++)
            {
                bool outer = radii[k] >= s.buildRadius - 0.01f;
                for (int i = 0; i < segs; i++)
                {
                    int i1 = (i + 1) % segs;
                    int a = 1 + k * segs + i, b = 1 + k * segs + i1;
                    int c = 1 + (k + 1) * segs + i, d = 1 + (k + 1) * segs + i1;
                    int sector = i * sectors / segs + (outer ? sectors : 0);
                    tris.Add(a); tris.Add(b); tris.Add(c); triSector.Add(sector);
                    tris.Add(b); tris.Add(d); tris.Add(c); triSector.Add(sector);
                }
            }
            var normals = ComputeNormals(pos, tris);
            // The building floor is perfectly flat: force straight-up normals there.
            for (int v = 0; v < vertCount; v++)
                if (new Vector2(pos[v].x, pos[v].z).magnitude <= s.buildRadius + 0.01f && Mathf.Abs(pos[v].y) < 1e-4f)
                    normals[v] = Vector3.up;
            return Split(pos, normals, col, null, tris, triSector, sectors * 2, "CaveGround");
        }

        // ------------------------------------------------------------ rocks

        /// <summary>A chiselled boulder: noisy sphere with a few flat fracture faces and a flat base.</summary>
        public static Mesh BuildBoulder(int seed)
        {
            var rng = new Rng(seed);
            MeshData md = Icosphere(3);
            Vector3 off = rng.OnUnitSphere() * 100f;
            var planes = new List<Vector4>();
            int cuts = rng.Range(3, 7);
            for (int c = 0; c < cuts; c++)
            {
                Vector3 n = rng.OnUnitSphere();
                n.y = Mathf.Abs(n.y) * 0.6f + 0.1f * Mathf.Sign(n.y);
                planes.Add(new Vector4(n.normalized.x, n.normalized.y, n.normalized.z, rng.Range(0.68f, 0.9f)));
            }
            Vector3 stretch = new Vector3(rng.Range(0.8f, 1.35f), rng.Range(0.55f, 0.95f), rng.Range(0.8f, 1.35f));
            var col = new Color[md.v.Count];
            for (int i = 0; i < md.v.Count; i++)
            {
                Vector3 d = md.v[i];
                float n1 = CaveNoise.Fbm(d * 1.3f + off, 4);
                float rg = CaveNoise.Ridged(d * 2.6f + off, 3);
                float r = 1f + 0.28f * n1 + 0.12f * (rg - 0.4f);
                Vector3 p = d * r;
                foreach (var pl in planes)
                {
                    Vector3 pn = new Vector3(pl.x, pl.y, pl.z);
                    float dist = Vector3.Dot(p, pn);
                    if (dist > pl.w) p -= pn * (dist - pl.w);
                }
                p = Vector3.Scale(p, stretch);
                if (p.y < -0.25f) p.y = -0.25f - (p.y + 0.25f) * 0.15f;
                md.v[i] = p;
                col[i] = new Color(Mathf.Clamp01(0.55f + (n1 + (rg - 0.4f) * 0.5f) * 0.9f), Mathf.Clamp01(0.4f - p.y), 0.3f, 1f);
            }
            var m = md.ToMesh("Boulder_" + seed, col);
            return m;
        }

        /// <summary>Hanging stalactite (points down from y = 0), with growth rings and drips.</summary>
        public static Mesh BuildStalactite(int seed, float length, float radius)
        {
            var rng = new Rng(seed);
            int rings = 26, segs = 14;
            Vector3 off = rng.OnUnitSphere() * 50f;
            Vector2 bend = rng.InsideUnitCircle() * length * 0.08f;
            var md = new MeshData();
            var cols = new List<Color>();
            float rootUp = length * 0.25f;
            for (int j = 0; j <= rings; j++)
            {
                float t = j / (float)rings;                     // 0 top -> 1 tip
                float y = Mathf.Lerp(rootUp, -length, t);
                float tt = Mathf.Clamp01(-y / length);
                float baseR = radius * Mathf.Pow(1f - tt, 1.45f) + radius * 0.03f;
                if (y > 0f) baseR = radius * (1f + y / rootUp * 0.9f);
                float ringBump = 1f + 0.07f * Mathf.Sin(tt * 38f + CaveNoise.Perlin(off.x, tt * 3f, 0f) * 4f);
                Vector2 c = bend * tt * tt;
                for (int i = 0; i <= segs; i++)
                {
                    float a = i / (float)segs * Mathf.PI * 2f;
                    Vector3 d = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                    float n = CaveNoise.Fbm(new Vector3(d.x * 1.2f, tt * 4f, d.z * 1.2f) + off, 3);
                    float r = baseR * ringBump * (1f + 0.22f * n);
                    md.v.Add(new Vector3(c.x + d.x * r, y, c.y + d.z * r));
                    md.uv.Add(new Vector2(i / (float)segs, t));
                    cols.Add(new Color(Mathf.Clamp01(0.7f + n * 0.6f), 0f, 0.9f, 1f));
                }
            }
            md.v.Add(new Vector3(bend.x, -length - radius * 0.05f, bend.y));
            md.uv.Add(new Vector2(0.5f, 1f));
            cols.Add(new Color(1f, 0f, 1f, 1f));
            LatheTriangles(md, rings, segs, false);
            int tip = md.v.Count - 1, last = rings * (segs + 1);
            for (int i = 0; i < segs; i++) { md.t.Add(last + i); md.t.Add(last + i + 1); md.t.Add(tip); }
            return md.ToMesh("Stalactite_" + seed, cols.ToArray());
        }

        /// <summary>Stalagmite rising from y = 0, rounded and lumpy with flowstone skirts.</summary>
        public static Mesh BuildStalagmite(int seed, float height, float radius)
        {
            var rng = new Rng(seed);
            int rings = 24, segs = 16;
            Vector3 off = rng.OnUnitSphere() * 50f;
            Vector2 bend = rng.InsideUnitCircle() * height * 0.06f;
            var md = new MeshData();
            var cols = new List<Color>();
            for (int j = 0; j <= rings; j++)
            {
                float t = j / (float)rings;
                float y = Mathf.Lerp(-height * 0.15f, height, t);
                float tt = Mathf.Clamp01(y / height);
                float baseR = radius * (Mathf.Pow(1f - tt, 0.75f) * 0.85f + 0.08f) + radius * 0.9f * Mathf.Exp(-tt * 9f);
                float tipRound = Mathf.Sqrt(Mathf.Clamp01((1f - tt) * 6f));
                baseR *= tipRound;
                Vector2 c = bend * tt * tt;
                for (int i = 0; i <= segs; i++)
                {
                    float a = i / (float)segs * Mathf.PI * 2f;
                    Vector3 d = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                    float n = CaveNoise.Fbm(new Vector3(d.x * 1.5f, tt * 3.5f, d.z * 1.5f) + off, 4);
                    float skirt = 1f + 0.35f * Mathf.Exp(-tt * 6f) * Mathf.Abs(Mathf.Sin(a * 3f + n * 3f));
                    float r = baseR * skirt * (1f + 0.25f * n) * (1f + 0.05f * Mathf.Sin(tt * 30f));
                    md.v.Add(new Vector3(c.x + d.x * r, y, c.y + d.z * r));
                    md.uv.Add(new Vector2(i / (float)segs, t));
                    cols.Add(new Color(Mathf.Clamp01(0.65f + n * 0.7f), Mathf.Clamp01(0.5f - tt), 0.7f, 1f));
                }
            }
            md.v.Add(new Vector3(bend.x, height + radius * 0.02f, bend.y));
            md.uv.Add(new Vector2(0.5f, 1f));
            cols.Add(new Color(1f, 0f, 0.8f, 1f));
            LatheTriangles(md, rings, segs, true);
            int tip = md.v.Count - 1, last = rings * (segs + 1);
            for (int i = 0; i < segs; i++) { md.t.Add(last + i); md.t.Add(tip); md.t.Add(last + i + 1); }
            return md.ToMesh("Stalagmite_" + seed, cols.ToArray());
        }

        /// <summary>A floor-to-roof column where a stalactite and stalagmite have fused.</summary>
        public static Mesh BuildColumn(int seed, float height, float radius)
        {
            var rng = new Rng(seed);
            int rings = 48, segs = 22;
            Vector3 off = rng.OnUnitSphere() * 50f;
            float waist = rng.Range(0.25f, 0.45f);
            float waistAt = rng.Range(0.45f, 0.65f);
            var md = new MeshData();
            var cols = new List<Color>();
            for (int j = 0; j <= rings; j++)
            {
                float t = j / (float)rings;
                float y = Mathf.Lerp(-2f, height + 3f, t);
                float tt = Mathf.Clamp01(y / height);
                float dist = Mathf.Abs(tt - waistAt) / Mathf.Max(waistAt, 1f - waistAt);
                float baseR = radius * (waist + (1f - waist) * Mathf.Pow(dist, 1.6f));
                baseR += radius * 0.8f * (Mathf.Exp(-tt * 10f) + Mathf.Exp(-(1f - tt) * 8f));
                for (int i = 0; i <= segs; i++)
                {
                    float a = i / (float)segs * Mathf.PI * 2f;
                    Vector3 d = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                    float n = CaveNoise.Fbm(new Vector3(d.x * 1.4f, tt * 6f, d.z * 1.4f) + off, 4);
                    // Vertical flowstone curtains.
                    float drape = Mathf.Pow(Mathf.Abs(Mathf.Sin(a * 4f + CaveNoise.Perlin(d.x * 2f, tt * 5f, off.y) * 2.5f)), 3f);
                    float r = baseR * (1f + 0.22f * n + 0.18f * drape);
                    md.v.Add(new Vector3(d.x * r, y, d.z * r));
                    md.uv.Add(new Vector2(i / (float)segs, t));
                    cols.Add(new Color(Mathf.Clamp01(0.6f + n * 0.7f + drape * 0.2f), Mathf.Clamp01(0.4f - tt) * 1.2f, 0.75f, 1f));
                }
            }
            LatheTriangles(md, rings, segs, true);
            return md.ToMesh("Column_" + seed, cols.ToArray());
        }

        // ------------------------------------------------------------ helpers

        public static void LatheTriangles(MeshData md, int rings, int segs, bool outwardUp)
        {
            for (int j = 0; j < rings; j++)
            for (int i = 0; i < segs; i++)
            {
                int a = j * (segs + 1) + i, b = a + 1, c = a + segs + 1, d = c + 1;
                if (outwardUp) { md.t.Add(a); md.t.Add(c); md.t.Add(b); md.t.Add(b); md.t.Add(c); md.t.Add(d); }
                else { md.t.Add(a); md.t.Add(b); md.t.Add(c); md.t.Add(b); md.t.Add(d); md.t.Add(c); }
            }
        }

        public static Vector3[] ComputeNormals(Vector3[] pos, List<int> tris)
        {
            var n = new Vector3[pos.Length];
            for (int k = 0; k < tris.Count; k += 3)
            {
                int a = tris[k], b = tris[k + 1], c = tris[k + 2];
                Vector3 fn = Vector3.Cross(pos[b] - pos[a], pos[c] - pos[a]); // area weighted
                n[a] += fn; n[b] += fn; n[c] += fn;
            }
            for (int i = 0; i < n.Length; i++) n[i] = n[i].sqrMagnitude > 0 ? n[i].normalized : Vector3.up;
            return n;
        }

        static List<Chunk> Split(Vector3[] pos, Vector3[] nrm, Color[] col, Vector2[] uv,
                                 List<int> tris, List<int> triSector, int sectorCount, string prefix)
        {
            var chunks = new List<Chunk>();
            for (int s = 0; s < sectorCount; s++)
            {
                var map = new Dictionary<int, int>();
                var v = new List<Vector3>(); var n = new List<Vector3>(); var c = new List<Color>();
                var t = new List<int>();
                for (int k = 0; k < triSector.Count; k++)
                {
                    if (triSector[k] != s) continue;
                    for (int q = 0; q < 3; q++)
                    {
                        int src = tris[k * 3 + q];
                        if (!map.TryGetValue(src, out int dst))
                        {
                            dst = v.Count; map[src] = dst;
                            v.Add(pos[src]); n.Add(nrm[src]); c.Add(col[src]);
                        }
                        t.Add(dst);
                    }
                }
                if (t.Count == 0) continue;
                Vector3 center = Vector3.zero;
                foreach (var p in v) center += p;
                center /= v.Count;
                var m = new Mesh { name = prefix + "_" + s };
                m.indexFormat = v.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16;
                m.SetVertices(v); m.SetNormals(n); m.SetColors(c);
                m.SetTriangles(t, 0);
                m.RecalculateBounds();
                m.RecalculateTangents();
                chunks.Add(new Chunk { mesh = m, center = center, name = m.name });
            }
            return chunks;
        }

        public static MeshData Icosphere(int subdiv)
        {
            float tt = (1f + Mathf.Sqrt(5f)) / 2f;
            var md = new MeshData();
            Vector3[] baseV =
            {
                new Vector3(-1, tt, 0), new Vector3(1, tt, 0), new Vector3(-1, -tt, 0), new Vector3(1, -tt, 0),
                new Vector3(0, -1, tt), new Vector3(0, 1, tt), new Vector3(0, -1, -tt), new Vector3(0, 1, -tt),
                new Vector3(tt, 0, -1), new Vector3(tt, 0, 1), new Vector3(-tt, 0, -1), new Vector3(-tt, 0, 1)
            };
            foreach (var b in baseV) md.v.Add(b.normalized);
            int[] f =
            {
                0,11,5, 0,5,1, 0,1,7, 0,7,10, 0,10,11, 1,5,9, 5,11,4, 11,10,2, 10,7,6, 7,1,8,
                3,9,4, 3,4,2, 3,2,6, 3,6,8, 3,8,9, 4,9,5, 2,4,11, 6,2,10, 8,6,7, 9,8,1
            };
            md.t.AddRange(f);
            for (int s = 0; s < subdiv; s++)
            {
                var cache = new Dictionary<long, int>();
                var nt = new List<int>();
                int Mid(int a, int b)
                {
                    long key = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
                    if (cache.TryGetValue(key, out int idx)) return idx;
                    idx = md.v.Count;
                    md.v.Add(((md.v[a] + md.v[b]) * 0.5f).normalized);
                    cache[key] = idx;
                    return idx;
                }
                for (int k = 0; k < md.t.Count; k += 3)
                {
                    int a = md.t[k], b = md.t[k + 1], c = md.t[k + 2];
                    int ab = Mid(a, b), bc = Mid(b, c), ca = Mid(c, a);
                    nt.AddRange(new[] { a, ab, ca, b, bc, ab, c, ca, bc, ab, bc, ca });
                }
                md.t = nt;
            }
            for (int i = 0; i < md.v.Count; i++) md.uv.Add(new Vector2(Mathf.Atan2(md.v[i].z, md.v[i].x) / (2 * Mathf.PI) + 0.5f, md.v[i].y * 0.5f + 0.5f));
            return md;
        }
    }

    public class MeshData
    {
        public List<Vector3> v = new List<Vector3>();
        public List<Vector2> uv = new List<Vector2>();
        public List<int> t = new List<int>();

        public Mesh ToMesh(string name, Color[] colors)
        {
            var m = new Mesh { name = name };
            m.indexFormat = v.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            m.SetVertices(v);
            if (uv.Count == v.Count) m.SetUVs(0, uv);
            if (colors != null && colors.Length == v.Count) m.colors = colors;
            m.SetTriangles(t, 0);
            m.RecalculateNormals();
            m.RecalculateBounds();
            if (uv.Count == v.Count) m.RecalculateTangents();
            return m;
        }
    }
}
