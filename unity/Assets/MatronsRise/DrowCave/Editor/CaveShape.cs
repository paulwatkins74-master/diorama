using UnityEngine;

namespace MatronsRise.DrowCave.EditorTools
{
    [System.Serializable]
    public class CaveSettings
    {
        [Tooltip("Changes the whole layout. Same seed = same cave.")]
        public int seed = 666;
        [Tooltip("Radius of the flat, clear building floor in metres.")]
        public float buildRadius = 45f;
        [Tooltip("Average distance from the centre to the cave walls, in metres.")]
        public float caveRadius = 82f;
        [Tooltip("Height of the cave roof at the centre, in metres.")]
        public float caveHeight = 42f;
        [Tooltip("How high the rocky slope between the flat floor and the walls rises, in metres.")]
        public float rubbleHeight = 7f;
        [Tooltip("How rough and broken the cave walls are (0 = smooth dome, 2 = very craggy).")]
        [Range(0f, 2f)] public float roughness = 1f;

        [Header("Formations")]
        [Range(0, 200)] public int stalactites = 90;
        [Range(0, 80)] public int stalagmites = 34;
        [Range(0, 12)] public int columns = 6;
        [Range(0, 400)] public int boulders = 170;

        [Header("Fungus")]
        [Range(0, 16)] public int fungusGroves = 9;
        [Range(0, 8)] public int giantsPerGrove = 4;
        [Range(0, 40)] public int smallClustersPerGrove = 14;
        [Range(0, 60)] public int shelfFungusGroups = 26;
        [Range(0, 60)] public int glowThreadClusters = 22;
        [Tooltip("Let a few small glowing clusters creep onto the very edge of the flat floor.")]
        public bool fungusAtFloorEdge = true;

        [Header("Mood")]
        public Color glowA = new Color(0.25f, 0.85f, 1.0f);      // cyan
        public Color glowB = new Color(0.72f, 0.32f, 1.0f);      // drow violet
        public Color glowC = new Color(1.0f, 0.36f, 0.78f);      // magenta
        public Color fogColor = new Color(0.035f, 0.025f, 0.06f);
        [Range(0f, 0.05f)] public float fogDensity = 0.011f;
        [Range(0f, 2f)] public float ambientBrightness = 1f;
        [Tooltip("Faint cold light from above so the building floor stays readable.")]
        [Range(0f, 2f)] public float fillLight = 1f;

        [Header("Quality")]
        [Range(128, 640)] public int wallSegments = 448;
        [Range(64, 256)] public int wallRings = 176;
        [Range(256, 2048)] public int textureSize = 1024;
    }

    /// <summary>
    /// The maths of the cave shape: a noisy, lumpy dome with a perfectly flat floor in the middle
    /// and a rubble slope rising into the walls. Shared by mesh building and object placement.
    /// </summary>
    public class CaveShape
    {
        public readonly CaveSettings s;
        readonly Vector3 o1, o2, o3, o4, o5;
        public const float MinElevation = -0.32f; // radians below the horizon (walls go under the rubble)

        public CaveShape(CaveSettings settings)
        {
            s = settings;
            var r = new System.Random(s.seed);
            Vector3 R() => new Vector3((float)r.NextDouble() * 500f, (float)r.NextDouble() * 500f, (float)r.NextDouble() * 500f);
            o1 = R(); o2 = R(); o3 = R(); o4 = R(); o5 = R();
        }

        /// <summary>Horizontal radius of the cave at a given angle before small-scale detail (alcoves and bays).</summary>
        public float BaseRadius(float theta)
        {
            Vector3 p = new Vector3(Mathf.Cos(theta), Mathf.Sin(theta), 0f) * 1.6f + o1;
            float n = CaveNoise.Fbm(p, 3);
            return s.caveRadius * (1f + 0.22f * n);
        }

        /// <summary>A point on the inside surface of the cave walls/roof. phi = elevation in radians.</summary>
        public Vector3 ShellPoint(float theta, float phi, out float cavity, out float streak)
        {
            float rh = BaseRadius(theta);
            float cp = Mathf.Cos(phi), sp = Mathf.Sin(phi);
            // Slightly flattened, lumpy dome: the roof sags in places.
            float ry = s.caveHeight;
            Vector3 dir = new Vector3(Mathf.Cos(theta) * cp, sp, Mathf.Sin(theta) * cp);
            Vector3 p0 = new Vector3(dir.x * rh, dir.y * ry, dir.z * rh);

            float rough = s.roughness;
            float wall = Mathf.Clamp01(cp * 1.2f);           // 1 on walls, 0 at the very top

            float big = CaveNoise.Fbm(p0 / 28f + o2, 4) * 9f;
            float frac = (CaveNoise.Ridged(p0 / 11f + o3, 4) - 0.35f) * 4.5f;
            // Vertical drapery / flowstone streaks on the walls.
            Vector3 ps = new Vector3(p0.x / 3.5f, p0.y / 22f, p0.z / 3.5f) + o4;
            float drape = CaveNoise.Fbm(ps, 3) * 2.2f * wall;
            // Sedimentary ledges.
            float strataY = (p0.y + CaveNoise.Fbm(p0 / 14f + o5, 2) * 4f) / 3.2f;
            float step = strataY - Mathf.Floor(strataY);
            float ledge = CaveNoise.Smooth(0.75f, 0.95f, step) * 0.9f * wall;
            float fine = CaveNoise.Fbm(p0 / 3.2f + o5, 3) * 0.55f;

            float disp = (big + frac + drape + ledge + fine) * rough;
            // Roof sags: push the ceiling down in lumps (negative = into the cave).
            float sag = Mathf.Max(0f, CaveNoise.Fbm(p0 / 20f + o1, 3)) * 10f * (1f - wall) * rough;
            disp -= sag;

            cavity = Mathf.Clamp01(0.62f + (fine + frac * 0.4f - ledge * 0.6f) * 0.35f);
            streak = Mathf.Clamp01(0.5f + drape * 0.4f);

            Vector3 radial = new Vector3(dir.x / rh, dir.y / ry, dir.z / rh).normalized; // ellipsoid normal (outward)
            return p0 + radial * disp;
        }

        public Vector3 ShellPoint(float theta, float phi) => ShellPoint(theta, phi, out _, out _);

        /// <summary>Approximate inward-facing normal of the wall at (theta, phi).</summary>
        public Vector3 ShellNormal(float theta, float phi)
        {
            const float e = 0.004f;
            Vector3 a = ShellPoint(theta - e, phi), b = ShellPoint(theta + e, phi);
            Vector3 c = ShellPoint(theta, phi - e), d = ShellPoint(theta, phi + e);
            Vector3 n = Vector3.Cross(d - c, b - a).normalized;
            Vector3 p = ShellPoint(theta, phi);
            if (Vector3.Dot(n, -new Vector3(p.x, p.y - s.caveHeight * 0.2f, p.z)) < 0f) n = -n;
            return n;
        }

        /// <summary>Horizontal distance to the wall at floor level for a given angle.</summary>
        public float WallRadius(float theta)
        {
            // Find where the wall meets the rubble: approximate with a few samples near phi = 0.
            Vector3 p = ShellPoint(theta, 0.06f);
            return new Vector2(p.x, p.z).magnitude;
        }

        /// <summary>Height of the ground. Exactly 0 inside the build radius.</summary>
        public float GroundHeight(float x, float z, out float cavity)
        {
            float r = Mathf.Sqrt(x * x + z * z);
            cavity = 1f;
            if (r <= s.buildRadius) return 0f;
            float theta = Mathf.Atan2(z, x);
            float wallR = BaseRadius(theta) * 0.97f;
            float t = Mathf.Clamp01((r - s.buildRadius) / Mathf.Max(4f, wallR - s.buildRadius));
            Vector3 p = new Vector3(x, 0f, z);
            float lump = CaveNoise.Fbm(p / 9f + o2, 4);
            float ridge = CaveNoise.Ridged(p / 5f + o3, 3);
            float ramp = Mathf.Pow(t, 1.7f) * s.rubbleHeight * (0.75f + 0.6f * lump);
            float bumps = (lump * 1.6f + ridge * 0.9f) * CaveNoise.Smooth(0f, 0.35f, t);
            // Keep rising past the wall so the dome sinks into the rubble without gaps.
            float beyond = Mathf.Max(0f, r - wallR) * 0.6f;
            cavity = Mathf.Clamp01(0.75f + (ridge - 0.4f) * 0.6f);
            return ramp + bumps + beyond;
        }

        public float GroundHeight(float x, float z) => GroundHeight(x, z, out _);

        /// <summary>Height of the roof above a floor point (searches the dome).</summary>
        public float CeilingHeight(float x, float z)
        {
            float theta = Mathf.Atan2(z, x);
            float r = Mathf.Sqrt(x * x + z * z);
            float lo = 0f, hi = Mathf.PI * 0.5f;
            for (int i = 0; i < 24; i++)
            {
                float mid = (lo + hi) * 0.5f;
                Vector3 p = ShellPoint(theta, mid);
                float hr = new Vector2(p.x, p.z).magnitude;
                if (hr > r) lo = mid; else hi = mid;
            }
            return ShellPoint(theta, (lo + hi) * 0.5f).y;
        }
    }

    /// <summary>Small seeded random helper.</summary>
    public class Rng
    {
        readonly System.Random r;
        public Rng(int seed) { r = new System.Random(seed); }
        public float Value => (float)r.NextDouble();
        public float Range(float a, float b) => a + (b - a) * Value;
        public int Range(int a, int bExclusive) => r.Next(a, bExclusive);
        public bool Chance(float p) => Value < p;
        public Vector2 InsideUnitCircle()
        {
            float a = Range(0f, Mathf.PI * 2f), d = Mathf.Sqrt(Value);
            return new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * d;
        }
        public Vector3 OnUnitSphere()
        {
            float z = Range(-1f, 1f), a = Range(0f, Mathf.PI * 2f), q = Mathf.Sqrt(1f - z * z);
            return new Vector3(q * Mathf.Cos(a), q * Mathf.Sin(a), z);
        }
        public T Pick<T>(T[] arr) => arr[r.Next(arr.Length)];
    }
}
