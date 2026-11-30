using System.IO;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;

namespace MatronsRise.DrowCave.EditorTools
{
    /// <summary>
    /// Bakes all cave textures from noise, so the package needs no outside art.
    /// Everything tiles seamlessly.
    /// </summary>
    public static class CaveTextureBaker
    {
        public struct Result
        {
            public Texture2D rockAlbedo, rockNormal, rockMask;
            public Texture2D floorAlbedo, floorNormal, floorMask;
            public Texture2D fungusDetail, sporeDot, mistPuff;
        }

        public static Result BakeAll(string folder, int size, int seed)
        {
            var r = new Result();
            EditorUtility.DisplayProgressBar("Drow Cave", "Baking rock textures...", 0.1f);
            BakeRock(folder, "Rock", size, seed, false, out r.rockAlbedo, out r.rockNormal, out r.rockMask);
            EditorUtility.DisplayProgressBar("Drow Cave", "Baking floor textures...", 0.35f);
            BakeRock(folder, "Floor", size, seed + 71, true, out r.floorAlbedo, out r.floorNormal, out r.floorMask);
            EditorUtility.DisplayProgressBar("Drow Cave", "Baking fungus textures...", 0.55f);
            r.fungusDetail = Save(folder, "FungusDetail", BakeFungusDetail(512, seed), false, TextureWrapMode.Repeat);
            r.sporeDot = Save(folder, "SporeDot", BakeSoftDot(64), false, TextureWrapMode.Clamp, alphaIsTransparency: true);
            r.mistPuff = Save(folder, "MistPuff", BakeMist(256, seed), false, TextureWrapMode.Clamp, alphaIsTransparency: true);
            EditorUtility.ClearProgressBar();
            return r;
        }

        // ---------- rock and floor ----------

        static void BakeRock(string folder, string name, int size, int seed, bool floor,
                             out Texture2D albedo, out Texture2D normal, out Texture2D mask)
        {
            int n = size * size;
            var height = new float[n];
            var cracks = new float[n];
            var colA = new Color[n];
            var maskC = new Color[n];
            float z = seed * 0.137f;

            Parallel.For(0, size, y =>
            {
                for (int x = 0; x < size; x++)
                {
                    float u = (x + 0.5f) / size, v = (y + 0.5f) / size;
                    float big = CaveNoise.TileFbm(u, v, 4, 5, z);
                    float mid = CaveNoise.TileFbm(u, v, 12, 4, z + 3.3f);
                    float grain = CaveNoise.TileFbm(u, v, 64, 2, z + 9.1f);

                    // Fracture network from cellular noise.
                    Vector2 wor = CaveNoise.TileWorley(u + mid * 0.02f, v + big * 0.02f, floor ? 7 : 6, seed);
                    float edge = wor.y - wor.x;
                    float crack = 1f - CaveNoise.Smooth(0f, floor ? 0.05f : 0.09f, edge);
                    Vector2 wor2 = CaveNoise.TileWorley(u, v, 19, seed + 5);
                    float crack2 = 1f - CaveNoise.Smooth(0f, 0.06f, wor2.y - wor2.x);
                    float cr = Mathf.Max(crack, crack2 * 0.45f);

                    // Chunky faceted plates inside each cell (gives a broken, chiselled surface).
                    float plate = Mathf.Clamp01(wor.x * 0.9f);
                    float h = (floor ? 0.25f : 0.45f) * big + 0.25f * mid + 0.07f * grain
                              - cr * (floor ? 0.25f : 0.45f) - plate * (floor ? 0.05f : 0.18f);
                    if (floor)
                    {
                        // Worn, compacted floor: flatten the tops.
                        h = Mathf.Lerp(h, Mathf.Min(h, 0.12f), 0.6f);
                    }
                    int i = y * size + x;
                    height[i] = h;
                    cracks[i] = cr;

                    // Colour: cool basalt grey with violet and brown drift, tiny mineral glints.
                    float t = Mathf.Clamp01(0.5f + big * 1.2f);
                    Color a = floor ? new Color(0.27f, 0.245f, 0.25f) : new Color(0.25f, 0.245f, 0.27f);
                    Color b = floor ? new Color(0.20f, 0.17f, 0.16f) : new Color(0.19f, 0.17f, 0.22f);
                    Color c = Color.Lerp(a, b, t);
                    float m = Mathf.Clamp01(0.5f + mid * 1.5f);
                    c = Color.Lerp(c, floor ? new Color(0.30f, 0.27f, 0.24f) : new Color(0.29f, 0.27f, 0.30f), m * 0.5f);
                    c *= 0.8f + grain * 0.6f + h * 0.35f;
                    c *= 1f - cr * 0.65f;
                    float speck = CaveNoise.Hash01(x, y, seed + 99);
                    if (speck > 0.996f) c = Color.Lerp(c, new Color(0.62f, 0.58f, 0.70f), 0.6f);
                    else if (speck < 0.01f) c *= 0.6f;

                    // Wetness collects in cracks and low spots.
                    float wet = Mathf.Clamp01(cr * 0.9f + (0.1f - h) * 1.6f + 0.25f);
                    c.a = wet;
                    colA[i] = c;

                    // Mask: R lichen blotches with filaments, G broad variation, B height.
                    float lich = CaveNoise.TileFbm(u, v, 5, 4, z + 21f);
                    float fil = 1f - Mathf.Abs(CaveNoise.TileFbm(u, v, 24, 3, z + 31f)) * 4f;
                    float lr = Mathf.Clamp01(0.5f + lich * 1.6f) * Mathf.Clamp01(0.35f + fil + cr);
                    maskC[i] = new Color(lr, Mathf.Clamp01(0.5f + big * 1.4f), Mathf.Clamp01(0.5f + h), 1f);
                }
            });

            // Normal map from height with a Sobel filter (wraps for tiling).
            var nrm = new Color[n];
            float strength = floor ? 5f : 9f;
            Parallel.For(0, size, y =>
            {
                for (int x = 0; x < size; x++)
                {
                    float H(int xx, int yy) => height[((yy + size) % size) * size + ((xx + size) % size)];
                    float dx = (H(x + 1, y - 1) + 2 * H(x + 1, y) + H(x + 1, y + 1)) - (H(x - 1, y - 1) + 2 * H(x - 1, y) + H(x - 1, y + 1));
                    float dy = (H(x - 1, y + 1) + 2 * H(x, y + 1) + H(x + 1, y + 1)) - (H(x - 1, y - 1) + 2 * H(x, y - 1) + H(x + 1, y - 1));
                    Vector3 nn = new Vector3(-dx * strength, -dy * strength, 1f).normalized;
                    nrm[y * size + x] = new Color(nn.x * 0.5f + 0.5f, nn.y * 0.5f + 0.5f, nn.z * 0.5f + 0.5f, 1f);
                }
            });

            albedo = Save(folder, name + "_Albedo", Make(size, colA), true, TextureWrapMode.Repeat);
            normal = Save(folder, name + "_Normal", Make(size, nrm), false, TextureWrapMode.Repeat, normalMap: true);
            mask = Save(folder, name + "_Mask", Make(size, maskC), false, TextureWrapMode.Repeat);
        }

        // ---------- fungus ----------

        static Texture2D BakeFungusDetail(int size, int seed)
        {
            var px = new Color[size * size];
            Parallel.For(0, size, y =>
            {
                for (int x = 0; x < size; x++)
                {
                    float u = (x + 0.5f) / size, v = (y + 0.5f) / size;
                    // Streaks run along v (up the stem / out across the cap).
                    float streak = CaveNoise.TileFbm(u * 1f, v * 0.125f, 32, 3, seed * 0.3f);
                    float mott = CaveNoise.TileFbm(u, v, 6, 4, seed * 0.3f + 5f);
                    Vector2 w = CaveNoise.TileWorley(u, v, 14, seed + 3);
                    float spot = 1f - CaveNoise.Smooth(0.08f, 0.32f, w.x);
                    float g = 0.75f + streak * 0.35f + mott * 0.25f;
                    px[y * size + x] = new Color(g, Mathf.Clamp01(0.5f + mott), g * 0.95f, Mathf.Clamp01(spot));
                }
            });
            return Make(size, px);
        }

        static Texture2D BakeSoftDot(int size)
        {
            var px = new Color[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = (x + 0.5f) / size * 2f - 1f, dy = (y + 0.5f) / size * 2f - 1f;
                float d = Mathf.Sqrt(dx * dx + dy * dy);
                float core = Mathf.Exp(-d * d * 18f);
                float halo = Mathf.Exp(-d * d * 3.5f) * 0.35f;
                float a = Mathf.Clamp01(core + halo) * Mathf.Clamp01(1f - d);
                px[y * size + x] = new Color(1, 1, 1, a) * new Color(a, a, a, 1);
            }
            return Make(size, px);
        }

        static Texture2D BakeMist(int size, int seed)
        {
            var px = new Color[size * size];
            Parallel.For(0, size, y =>
            {
                for (int x = 0; x < size; x++)
                {
                    float u = (x + 0.5f) / size, v = (y + 0.5f) / size;
                    float dx = u * 2f - 1f, dy = v * 2f - 1f;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    float n = CaveNoise.TileFbm(u, v, 3, 5, seed * 0.11f);
                    float a = Mathf.Clamp01(1f - d) ;
                    a = a * a * Mathf.Clamp01(0.55f + n * 1.4f);
                    px[y * size + x] = new Color(1, 1, 1, a);
                }
            });
            return Make(size, px);
        }

        // ---------- helpers ----------

        static Texture2D Make(int size, Color[] px)
        {
            var t = new Texture2D(size, size, TextureFormat.RGBA32, false, true);
            t.SetPixels(px);
            t.Apply();
            return t;
        }

        static Texture2D Save(string folder, string name, Texture2D tex, bool srgb, TextureWrapMode wrap,
                              bool normalMap = false, bool alphaIsTransparency = false)
        {
            string path = folder + "/" + name + ".png";
            File.WriteAllBytes(Path.GetFullPath(path), tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var imp = (TextureImporter)AssetImporter.GetAtPath(path);
            imp.textureType = normalMap ? TextureImporterType.NormalMap : TextureImporterType.Default;
            imp.sRGBTexture = srgb;
            imp.wrapMode = wrap;
            imp.mipmapEnabled = true;
            imp.anisoLevel = 8;
            imp.filterMode = FilterMode.Trilinear;
            imp.alphaIsTransparency = alphaIsTransparency;
            imp.textureCompression = TextureImporterCompression.CompressedHQ;
            imp.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }
    }
}
