using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

namespace UMA.HairCards
{
    /// <summary>Draws strand strips into atlas textures on the CPU. Same settings always give the same pixels.</summary>
    /// <remarks>
    /// Pure managed code: no GPU, no Unity random, no editor API. Each strip is drawn into its own
    /// rectangle (strips run in parallel, but never share a pixel), so the result is deterministic.
    /// Strip rectangles have the roots at the TOP (higher V). Regions made from them need
    /// flipV = true, because card v runs 0 at the root to 1 at the tip.
    /// </remarks>
    public static class HairStrandTextureBaker
    {
        /// <summary>Strips with a lengthFraction at or below this share a column with other short strips.</summary>
        public const float ShortStripLimit = 0.75f;
        /// <summary>How many pixels colour, normal, root/ID and flow are grown into empty texels.</summary>
        public const int DilationPixels = 4;

        private struct PixelRect { public int x, y, w, h; }

        /// <summary>UV rectangle of each strip for these settings, in strip order.</summary>
        public static Rect[] Layout(HairStrandAtlasSettings settings)
        {
            if (settings == null) return Array.Empty<Rect>();
            settings.EnsureIntegrity();
            PixelRect[] pixels = LayoutPixels(settings);
            var rects = new Rect[pixels.Length];
            for (int i = 0; i < pixels.Length; i++)
                rects[i] = new Rect(pixels[i].x / (float)settings.width, pixels[i].y / (float)settings.height,
                    pixels[i].w / (float)settings.width, pixels[i].h / (float)settings.height);
            return rects;
        }

        public static HairStrandAtlasBake Bake(HairStrandAtlasSettings settings)
        {
            if (settings == null) return new HairStrandAtlasBake { stripRects = Array.Empty<Rect>() };
            settings.EnsureIntegrity();
            int width = settings.width, height = settings.height, count = width * height;
            PixelRect[] pixels = LayoutPixels(settings);
            var bake = new HairStrandAtlasBake
            {
                width = width,
                height = height,
                albedo = new Color32[count],
                normal = new Color32[count],
                occlusion = new Color32[count],
                strandId = new Color32[count],
                flow = new Color32[count],
                stripRects = new Rect[pixels.Length],
            };
            for (int i = 0; i < pixels.Length; i++)
                bake.stripRects[i] = new Rect(pixels[i].x / (float)width, pixels[i].y / (float)height,
                    pixels[i].w / (float)width, pixels[i].h / (float)height);
            Fill(bake.albedo, new Color32(184, 184, 184, 0));
            Fill(bake.normal, new Color32(128, 128, 255, 255));
            Fill(bake.occlusion, new Color32(255, 0, 0, 255));
            Fill(bake.strandId, new Color32(0, 128, 0, 255));
            Fill(bake.flow, new Color32(128, 255, 0, 255));
            var covered = new byte[count];
            int supersample = settings.supersample;
            // Strip rectangles never overlap, so each strip owns its pixels and the order of the
            // parallel work cannot change the result.
            Parallel.For(0, pixels.Length, i =>
                new StripRenderer(settings.strips[i], pixels[i], width, supersample).Render(bake, covered));
            Dilate(bake, covered, DilationPixels);
            return bake;
        }

        private static PixelRect[] LayoutPixels(HairStrandAtlasSettings settings)
        {
            List<HairStrandStrip> strips = settings.strips;
            int n = strips.Count;
            var result = new PixelRect[n];
            if (n == 0) return result;
            int width = settings.width, height = settings.height, pad = settings.padding;
            int availH = Math.Max(1, height - 2 * pad);
            var columns = new List<List<int>>();
            var weights = new List<float>();
            List<int> shortColumn = null;
            int shortColumnIndex = -1;
            float shortUsed = 0f;
            for (int i = 0; i < n; i++)
            {
                HairStrandStrip strip = strips[i];
                if (strip.lengthFraction > ShortStripLimit)
                {
                    columns.Add(new List<int> { i });
                    weights.Add(strip.widthWeight);
                    continue;
                }
                float need = strip.lengthFraction * availH;
                if (shortColumn != null && shortUsed + pad + need > availH + 0.5f) shortColumn = null;
                if (shortColumn == null)
                {
                    shortColumn = new List<int>();
                    columns.Add(shortColumn);
                    weights.Add(0f);
                    shortColumnIndex = columns.Count - 1;
                    shortUsed = need;
                }
                else shortUsed += pad + need;
                shortColumn.Add(i);
                weights[shortColumnIndex] = Math.Max(weights[shortColumnIndex], strip.widthWeight);
            }
            int columnCount = columns.Count;
            int availW = Math.Max(columnCount, width - pad * (columnCount + 1));
            float total = 0f;
            for (int c = 0; c < columnCount; c++) total += weights[c];
            float cumulative = 0f;
            for (int c = 0; c < columnCount; c++)
            {
                int left = pad * (c + 1) + (int)Math.Floor(availW * cumulative / total);
                cumulative += weights[c];
                int right = pad * (c + 1) + (int)Math.Floor(availW * cumulative / total);
                if (c == columnCount - 1) right = pad * (c + 1) + availW;
                int w = Math.Max(1, right - left);
                List<int> members = columns[c];
                var heights = new int[members.Count];
                int sum = 0;
                for (int m = 0; m < members.Count; m++)
                {
                    heights[m] = Math.Max(1, (int)Math.Round(strips[members[m]].lengthFraction * availH));
                    sum += heights[m];
                }
                int gaps = pad * (members.Count - 1);
                if (sum + gaps > availH)
                {
                    float shrink = Math.Max(0f, availH - gaps) / (float)sum;
                    for (int m = 0; m < members.Count; m++) heights[m] = Math.Max(1, (int)Math.Floor(heights[m] * shrink));
                }
                int top = height - pad;
                for (int m = 0; m < members.Count; m++)
                {
                    int bottom = top - heights[m];
                    result[members[m]] = new PixelRect { x = left, y = bottom, w = w, h = heights[m] };
                    top = bottom - pad;
                }
            }
            return result;
        }

        private static void Fill(Color32[] target, Color32 value)
        {
            for (int i = 0; i < target.Length; i++) target[i] = value;
        }

        // Grows colour, normal, root/ID, flow and occlusion into empty texels so mip levels do not
        // pull in black or flat halos. Alpha stays 0 in the grown texels.
        private static void Dilate(HairStrandAtlasBake bake, byte[] mask, int passes)
        {
            int w = bake.width, h = bake.height;
            var grow = new List<int>();
            for (int pass = 1; pass <= passes; pass++)
            {
                grow.Clear();
                for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int i = y * w + x;
                    if (mask[i] != 0) continue;
                    bool near = false;
                    for (int oy = -1; oy <= 1 && !near; oy++)
                    {
                        int yy = y + oy;
                        if (yy < 0 || yy >= h) continue;
                        for (int ox = -1; ox <= 1; ox++)
                        {
                            int xx = x + ox;
                            if (xx < 0 || xx >= w) continue;
                            byte m = mask[yy * w + xx];
                            if (m != 0 && m <= pass) { near = true; break; }
                        }
                    }
                    if (near) grow.Add(i);
                }
                foreach (int i in grow)
                {
                    int x = i % w, y = i / w;
                    int n = 0;
                    int ar = 0, ag = 0, ab = 0, sr = 0, sg = 0, orr = 0, og = 0;
                    float nx = 0, ny = 0, nz = 0, fx = 0, fy = 0;
                    for (int oy = -1; oy <= 1; oy++)
                    {
                        int yy = y + oy;
                        if (yy < 0 || yy >= h) continue;
                        for (int ox = -1; ox <= 1; ox++)
                        {
                            int xx = x + ox;
                            if (xx < 0 || xx >= w) continue;
                            int j = yy * w + xx;
                            byte m = mask[j];
                            if (m == 0 || m > pass) continue;
                            n++;
                            Color32 a = bake.albedo[j]; ar += a.r; ag += a.g; ab += a.b;
                            Color32 s = bake.strandId[j]; sr += s.r; sg += s.g;
                            Color32 o = bake.occlusion[j]; orr += o.r; og += o.g;
                            Color32 nm = bake.normal[j];
                            nx += nm.r / 127.5f - 1f; ny += nm.g / 127.5f - 1f; nz += nm.b / 127.5f - 1f;
                            Color32 f = bake.flow[j];
                            fx += f.r / 127.5f - 1f; fy += f.g / 127.5f - 1f;
                        }
                    }
                    if (n == 0) continue;
                    nz += 1f; // lean grown normals toward flat, so edge tilt does not spread into the halo
                    bake.albedo[i] = new Color32((byte)(ar / n), (byte)(ag / n), (byte)(ab / n), 0);
                    bake.strandId[i] = new Color32((byte)(sr / n), (byte)(sg / n), 0, 255);
                    bake.occlusion[i] = new Color32((byte)(orr / n), (byte)(og / n), 0, 255);
                    bake.normal[i] = EncodeNormal(nx, ny, nz);
                    bake.flow[i] = EncodeFlow(fx, fy);
                    mask[i] = (byte)(pass + 1);
                }
            }
        }

        internal static byte Byte(float v)
        {
            int b = (int)(v * 255f + 0.5f);
            return (byte)(b < 0 ? 0 : b > 255 ? 255 : b);
        }

        internal static Color32 EncodeNormal(float x, float y, float z)
        {
            float length = MathF.Sqrt(x * x + y * y + z * z);
            if (length < 1e-6f) return new Color32(128, 128, 255, 255);
            x /= length; y /= length; z /= length;
            return new Color32(Byte(x * 0.5f + 0.5f), Byte(y * 0.5f + 0.5f), Byte(z * 0.5f + 0.5f), 255);
        }

        internal static Color32 EncodeFlow(float x, float y)
        {
            float length = MathF.Sqrt(x * x + y * y);
            if (length < 1e-6f) return new Color32(128, 255, 0, 255);
            return new Color32(Byte(x / length * 0.5f + 0.5f), Byte(y / length * 0.5f + 0.5f), 0, 255);
        }

        private static float Clamp01(float v) => v < 0f ? 0f : v > 1f ? 1f : v;
        private static float Clamp(float v, float lo, float hi) => v < lo ? lo : v > hi ? hi : v;
        private static float Lerp(float a, float b, float t) => a + (b - a) * t;
        private static float Smoothstep(float a, float b, float x)
        {
            float t = Clamp01((x - a) / (b - a));
            return t * t * (3f - 2f * t);
        }

        // Keeps x inside [lo, hi] with a smooth exponential knee, so strands bend away from the
        // strip edge instead of piling up on a hard line.
        private static float SoftLimit(float x, float lo, float hi, float knee)
        {
            if (hi <= lo) return (lo + hi) * 0.5f;
            if (hi - lo < 2f * knee) knee = Math.Max(1e-3f, (hi - lo) * 0.5f);
            if (x < lo + knee) return lo + knee * MathF.Exp((x - lo - knee) / knee);
            if (x > hi - knee) return hi - knee * MathF.Exp((hi - knee - x) / knee);
            return x;
        }

        private static float SoftUpper(float y, float hi, float knee)
        {
            return y > hi - knee ? hi - knee * MathF.Exp((hi - knee - y) / knee) : y;
        }

        /// <summary>Small xorshift generator seeded through an integer hash. Not UnityEngine.Random.</summary>
        private struct Rng
        {
            private uint state;

            public Rng(int seed, uint stream)
            {
                state = Hash(unchecked((uint)seed * 0x9E3779B9u) ^ Hash(stream + 0x632BE5ABu));
                if (state == 0) state = 0x6C8E9CF5u;
            }

            public static uint Hash(uint x)
            {
                unchecked
                {
                    x ^= x >> 16; x *= 0x7FEB352Du;
                    x ^= x >> 15; x *= 0x846CA68Bu;
                    x ^= x >> 16;
                    return x;
                }
            }

            public float Next()
            {
                state ^= state << 13; state ^= state >> 17; state ^= state << 5;
                return (state >> 8) * (1f / 16777216f);
            }

            public float Signed() => Next() * 2f - 1f;
        }

        private struct StrandParams
        {
            public int clump;
            public float rootX, gather, length, thickness, opacity, depth, id, shade;
            public float frizzScale, f1, p1, f2, p2, drift, phase;
            public int order;
        }

        private sealed class StripRenderer
        {
            private readonly HairStrandStrip strip;
            private readonly PixelRect rect;
            private readonly int w, h, ss;
            private readonly float scale;

            // Per-strand scratch (max coverage of the strand being drawn, plus its attributes there).
            private int[] stamp;
            private float[] tCov, tS, tD, tA, tQ, tTx, tTy, tTilt;
            // Accumulated, premultiplied by coverage ("over" compositing, back to front).
            private float[] accA, accShade, accNx, accNy, accNz, accD, accRoot, accId, accFx, accFy, accStack;

            private float[] px, py, ps, pd, pr, pa;

            public StripRenderer(HairStrandStrip strip, PixelRect rect, int atlasWidth, int supersample)
            {
                this.strip = strip; this.rect = rect;
                w = rect.w; h = rect.h; ss = Math.Max(1, supersample);
                scale = atlasWidth / 1024f;
            }

            public void Render(HairStrandAtlasBake bake, byte[] covered)
            {
                if (w < 3 || h < 3) return;
                int n = w * h;
                stamp = new int[n];
                for (int i = 0; i < n; i++) stamp[i] = -1;
                tCov = new float[n]; tS = new float[n]; tD = new float[n]; tA = new float[n];
                tQ = new float[n]; tTx = new float[n]; tTy = new float[n]; tTilt = new float[n];
                accA = new float[n]; accShade = new float[n]; accNx = new float[n]; accNy = new float[n];
                accNz = new float[n]; accD = new float[n]; accRoot = new float[n]; accId = new float[n];
                accFx = new float[n]; accFy = new float[n]; accStack = new float[n];
                DrawStrands();
                Resolve(bake, covered);
            }

            private void DrawStrands()
            {
                float baseThickness = strip.thickness * scale;
                float rMax = 0.5f * baseThickness * 1.3f;
                float margin = rMax + 1.5f;
                float innerW = Math.Max(1f, w - 2f * margin);
                float cx = w * 0.5f;
                const float rootY = -2f; // a little above the strip, so the top row is fully covered
                float bottom = h - margin;
                float usableH = Math.Max(1f, bottom - rootY);
                float waveAmpPx = strip.waveAmplitude * innerW;
                float frizzPx = strip.frizz * (1.5f * scale + 0.035f * innerW);
                float spread = Math.Max(innerW * 0.25f, innerW - 2f * waveAmpPx - 1.5f * frizzPx);
                float rootHalf = Math.Max(0.5f, 0.5f * spread * strip.rootCoverage);
                float tipHalf = 0.5f * spread * strip.tipCoverage;
                float taper = tipHalf / rootHalf;
                float lengthVariation = Math.Max(strip.lengthVariation, 0.08f);
                // Large waves turn into curls: the strand also bobs up and down and swaps depth,
                // so a projected helix reads as a coil rather than a flat sine.
                float curl = Clamp01((strip.waveAmplitude - 0.05f) / 0.12f);
                float depthWave = 0.1f * Clamp01(strip.waveAmplitude / 0.05f) + 0.3f * curl;
                float knee = Math.Max(1f, Math.Min(6f * scale + 1f, innerW * 0.08f));
                float lo = margin, hi = w - margin;

                var rng = new Rng(strip.seed, 0x51u);
                int clumps = Math.Max(1, Math.Min(strip.clumpCount, strip.strandCount));
                var clumpRoot = new float[clumps];
                var clumpTip = new float[clumps];
                var clumpPhase = new float[clumps];
                var clumpAmp = new float[clumps];
                var clumpFreq = new float[clumps];
                var clumpDepth = new float[clumps];
                var clumpLength = new float[clumps];
                float spacing = 2f * rootHalf / clumps;
                float basePhase = rng.Next() * MathF.PI * 2f;
                for (int k = 0; k < clumps; k++)
                {
                    float f = (k + 0.5f) / clumps;
                    clumpRoot[k] = cx + (f * 2f - 1f) * rootHalf + rng.Signed() * 0.3f * spacing;
                    clumpTip[k] = cx + (clumpRoot[k] - cx) * taper + rng.Signed() * 0.25f * spacing;
                    clumpPhase[k] = basePhase + rng.Signed() * MathF.PI * strip.waveVariation;
                    clumpAmp[k] = waveAmpPx * (1f + rng.Signed() * 0.5f * strip.waveVariation);
                    clumpFreq[k] = strip.waveCount * (1f + rng.Signed() * 0.2f * strip.waveVariation);
                    clumpDepth[k] = rng.Next();
                    clumpLength[k] = rng.Next();
                }

                int count = strip.strandCount;
                var strands = new StrandParams[count];
                for (int i = 0; i < count; i++)
                {
                    var r = new Rng(strip.seed, 0x1000u + (uint)i);
                    StrandParams s = default;
                    s.order = i;
                    // Stratified roots: even coverage across the root line, no accidental gaps.
                    s.rootX = cx + ((i + r.Next()) / count * 2f - 1f) * rootHalf;
                    int best = 0; float bestD = float.MaxValue;
                    for (int k = 0; k < clumps; k++)
                    {
                        float d = Math.Abs(clumpRoot[k] - s.rootX);
                        if (d < bestD) { bestD = d; best = k; }
                    }
                    s.clump = best;
                    bool flyaway = r.Next() < strip.flyaways;
                    s.gather = flyaway ? 0f : Math.Min(0.97f, strip.clumping * (0.7f + 0.45f * r.Next()));
                    float lengthCut = lengthVariation * (0.6f * r.Next() + 0.4f * clumpLength[best]);
                    if (flyaway) lengthCut = Math.Min(0.95f, lengthCut + 0.25f * r.Next());
                    s.length = Clamp(1f - lengthCut, 0.05f, 1f);
                    s.thickness = baseThickness * (0.7f + 0.6f * r.Next()) * (flyaway ? 0.75f : 1f);
                    s.opacity = 0.82f + 0.18f * r.Next();
                    s.depth = flyaway ? 0.5f + 0.5f * r.Next() : Clamp01(0.6f * r.Next() + 0.4f * clumpDepth[best]);
                    s.id = r.Next();
                    s.shade = 1f + (r.Next() - 0.5f) * 0.14f;
                    s.frizzScale = flyaway ? 2.4f : 0.6f + 0.8f * r.Next();
                    s.f1 = 1.5f + 3.5f * r.Next(); s.p1 = r.Next() * 6.2831853f;
                    s.f2 = 7f + 12f * r.Next(); s.p2 = r.Next() * 6.2831853f;
                    s.drift = flyaway ? r.Signed() * 0.3f * innerW : 0f;
                    // Loose clumps let strands drift out of phase, so a dense wavy sheet has no
                    // holes; tight clumps keep their strands together as one ringlet.
                    s.phase = r.Signed() * MathF.PI * (0.1f + 0.45f * (1f - strip.clumping)) * Math.Max(0.3f, strip.waveVariation);
                    strands[i] = s;
                }
                // Back to front.
                Array.Sort(strands, (a, b) => a.depth != b.depth ? a.depth.CompareTo(b.depth) : a.order.CompareTo(b.order));

                // Long segments where the strand is straight (far fewer overlapping pixel boxes),
                // enough points per wave and frizz cycle where it bends.
                var offsets = new int[count + 1];
                for (int si = 0; si < count; si++)
                {
                    StrandParams s = strands[si];
                    float pointCount = Math.Max(s.length * usableH / 5f, s.length * (clumpFreq[s.clump] * 40f + 160f));
                    offsets[si + 1] = offsets[si] + (int)Clamp(pointCount, 8f, 2048f) + 1;
                }
                int total = offsets[count];
                px = new float[total]; py = new float[total]; ps = new float[total];
                pd = new float[total]; pr = new float[total]; pa = new float[total];
                for (int si = 0; si < count; si++)
                {
                    StrandParams s = strands[si];
                    int c = s.clump;
                    float freq = clumpFreq[c];
                    int start = offsets[si], points = offsets[si + 1] - start;
                    float tipBase = cx + (s.rootX - cx) * taper;
                    for (int k = 0; k < points; k++)
                    {
                        int j = start + k;
                        float t = k / (points - 1f);
                        float u = t * s.length;
                        float baseX = Lerp(s.rootX, tipBase, u);
                        float clumpX = Lerp(clumpRoot[c], clumpTip[c], u);
                        float g = s.gather * MathF.Pow(u, 0.75f);
                        float x = baseX + (clumpX - baseX) * g;
                        float env = 0.35f + 0.65f * Smoothstep(0f, 0.2f, u);
                        float theta = 6.2831853f * freq * u + clumpPhase[c] + s.phase;
                        float sin = MathF.Sin(theta), cos = MathF.Cos(theta);
                        x += clumpAmp[c] * env * sin;
                        float y = rootY + u * usableH + curl * clumpAmp[c] * 0.45f * env * Smoothstep(0f, 0.08f, u) * cos;
                        float fz = MathF.Pow(u, 0.6f) * (MathF.Sin(6.2831853f * s.f1 * u + s.p1) + 0.5f * MathF.Sin(6.2831853f * s.f2 * u + s.p2));
                        x += frizzPx * s.frizzScale * fz;
                        x += s.drift * MathF.Pow(u, 1.6f);
                        px[j] = SoftLimit(x, lo, hi, knee);
                        py[j] = SoftUpper(y, bottom, knee);
                        ps[j] = t;
                        pd[j] = Clamp01(s.depth + depthWave * env * cos);
                        pr[j] = Math.Max(0.2f, 0.5f * s.thickness * (1f - strip.tipThinning * MathF.Pow(t, 1.3f)));
                        pa[j] = s.opacity * (1f - Smoothstep(0.6f, 1f, t));
                    }
                }

                // Horizontal bands own disjoint rows, so they can draw in parallel and still
                // composite every pixel in the same back-to-front order.
                int bands = Math.Max(1, Math.Min(16, h / 64));
                Parallel.For(0, bands, b =>
                {
                    int rowMin = h * b / bands, rowMax = h * (b + 1) / bands - 1;
                    var touched = new List<int>(4096);
                    for (int si = 0; si < count; si++)
                    {
                        touched.Clear();
                        float lastTx = 0f, lastTy = 1f;
                        for (int j = offsets[si]; j < offsets[si + 1] - 1; j++)
                            DrawSegment(si, j, rowMin, rowMax, touched, ref lastTx, ref lastTy);
                        Composite(strands[si], touched);
                    }
                });
            }

            private void DrawSegment(int strandIndex, int j, int rowMin, int rowMax, List<int> touched, ref float lastTx, ref float lastTy)
            {
                float x0 = px[j], y0 = py[j], x1 = px[j + 1], y1 = py[j + 1];
                float r0 = pr[j], r1 = pr[j + 1];
                float dx = x1 - x0, dy = y1 - y0, len2 = dx * dx + dy * dy;
                float len = MathF.Sqrt(len2);
                float tx = lastTx, ty = lastTy;
                if (len > 1e-5f) { tx = dx / len; ty = dy / len; lastTx = tx; lastTy = ty; }
                float rm = Math.Max(r0, r1);
                int iy0 = Math.Max(rowMin, (int)MathF.Floor(Math.Min(y0, y1) - rm - 1.5f));
                int iy1 = Math.Min(rowMax, (int)MathF.Floor(Math.Max(y0, y1) + rm + 1.5f));
                if (iy0 > iy1) return;
                int ix0 = Math.Max(0, (int)MathF.Floor(Math.Min(x0, x1) - rm - 1.5f));
                int ix1 = Math.Min(w - 1, (int)MathF.Floor(Math.Max(x0, x1) + rm + 1.5f));
                if (ix0 > ix1) return;
                float invLen2 = len2 > 1e-10f ? 1f / len2 : 0f;
                float slope = (pd[j + 1] - pd[j]) / Math.Max(len, 1e-3f);
                float tilt = -Clamp(slope * 40f, -0.6f, 0.6f);
                float invSs = 1f / ss;
                float invSamples = 1f / (ss * ss);
                for (int iy = iy0; iy <= iy1; iy++)
                {
                    float pyc = iy + 0.5f;
                    for (int ix = ix0; ix <= ix1; ix++)
                    {
                        float pxc = ix + 0.5f;
                        float t = Clamp01(((pxc - x0) * dx + (pyc - y0) * dy) * invLen2);
                        float ex = pxc - (x0 + dx * t), ey = pyc - (y0 + dy * t);
                        float dist = MathF.Sqrt(ex * ex + ey * ey);
                        float r = r0 + (r1 - r0) * t;
                        if (dist > r + 1.25f) continue;
                        float cov;
                        if (ss == 1) cov = Clamp(r + 0.5f - dist, 0f, Math.Min(1f, 2f * r));
                        else if (dist < r - 1.25f) cov = 1f;
                        else
                        {
                            float sum = 0f;
                            for (int sy = 0; sy < ss; sy++)
                            {
                                float qy = iy + (sy + 0.5f) * invSs;
                                for (int sx = 0; sx < ss; sx++)
                                {
                                    float qx = ix + (sx + 0.5f) * invSs;
                                    float st = Clamp01(((qx - x0) * dx + (qy - y0) * dy) * invLen2);
                                    float sex = qx - (x0 + dx * st), sey = qy - (y0 + dy * st);
                                    float sd = MathF.Sqrt(sex * sex + sey * sey);
                                    float sr = r0 + (r1 - r0) * st;
                                    sum += Clamp((sr - sd) * ss + 0.5f, 0f, Math.Min(1f, 2f * sr * ss));
                                }
                            }
                            cov = sum * invSamples;
                        }
                        if (cov <= 0.002f) continue;
                        int li = iy * w + ix;
                        if (stamp[li] != strandIndex) { stamp[li] = strandIndex; touched.Add(li); tCov[li] = 0f; }
                        if (cov <= tCov[li]) continue;
                        tCov[li] = cov;
                        tS[li] = ps[j] + (ps[j + 1] - ps[j]) * t;
                        tD[li] = pd[j] + (pd[j + 1] - pd[j]) * t;
                        tA[li] = pa[j] + (pa[j + 1] - pa[j]) * t;
                        tQ[li] = Clamp((ex * ty - ey * tx) / Math.Max(r, 0.3f), -1f, 1f);
                        tTx[li] = tx; tTy[li] = ty; tTilt[li] = tilt;
                    }
                }
            }

            private void Composite(StrandParams s, List<int> touched)
            {
                for (int k = 0; k < touched.Count; k++)
                {
                    int li = touched[k];
                    float c = tCov[li] * tA[li];
                    if (c <= 0f) continue;
                    float along = tS[li], depth = tD[li];
                    float shade = Lerp(0.45f, 1f, MathF.Pow(depth, 0.85f)) * s.shade * (1f - 0.1f * MathF.Pow(1f - along, 3f));
                    shade = Clamp(shade, 0.4f, 1f);
                    // Round cross-section: x across the strand; tilt along it from depth change.
                    // Local y runs down the image, the normal map's +Y runs up.
                    float q = tQ[li] * 0.85f, tx = tTx[li], ty = tTy[li], tilt = tTilt[li];
                    float nz = MathF.Sqrt(Math.Max(0f, 1f - q * q));
                    float nx = ty * q + tx * tilt, ny = tx * q - ty * tilt;
                    float nl = MathF.Sqrt(nx * nx + ny * ny + nz * nz);
                    nx /= nl; ny /= nl; nz /= nl;
                    float keep = 1f - c;
                    accA[li] = c + accA[li] * keep;
                    accShade[li] = shade * c + accShade[li] * keep;
                    accNx[li] = nx * c + accNx[li] * keep;
                    accNy[li] = ny * c + accNy[li] * keep;
                    accNz[li] = nz * c + accNz[li] * keep;
                    accD[li] = depth * c + accD[li] * keep;
                    accRoot[li] = (1f - along) * c + accRoot[li] * keep;
                    accId[li] = s.id * c + accId[li] * keep;
                    // Card UV direction root-to-tip: x toward +U, y down the strip toward the tip.
                    accFx[li] = tx * c + accFx[li] * keep;
                    accFy[li] = ty * c + accFy[li] * keep;
                    accStack[li] += c;
                }
            }

            private void Resolve(HairStrandAtlasBake bake, byte[] covered)
            {
                float[] blurred = BoxBlur(accStack, Math.Max(1, (int)MathF.Round(3f * scale)));
                int atlasW = bake.width;
                for (int ly = 0; ly < h; ly++)
                {
                    int row = rect.y + h - 1 - ly; // local y runs down from the strip top
                    for (int lx = 0; lx < w; lx++)
                    {
                        int li = ly * w + lx;
                        float a = accA[li];
                        if (a < 0.5f / 255f) continue; // rounds to alpha 0: left empty, filled by dilation
                        int gi = row * atlasW + rect.x + lx;
                        float inv = 1f / a;
                        float shade = accShade[li] * inv;
                        byte g = Byte(shade);
                        bake.albedo[gi] = new Color32(g, g, g, Byte(a));
                        bake.normal[gi] = EncodeNormal(accNx[li], accNy[li], accNz[li]);
                        float depth = Clamp01(accD[li] * inv);
                        float density = Clamp01(blurred[li] / 3f);
                        float ao = 1f - 0.6f * (1f - depth) * density - 0.12f * density;
                        ao = Lerp(1f, Clamp(ao, 0.2f, 1f), Math.Min(1f, a * 1.5f));
                        bake.occlusion[gi] = new Color32(Byte(ao), Byte(depth), 0, 255);
                        bake.strandId[gi] = new Color32(Byte(accRoot[li] * inv), Byte(accId[li] * inv), 0, 255);
                        bake.flow[gi] = EncodeFlow(accFx[li], accFy[li]);
                        covered[gi] = 1;
                    }
                }
            }

            private float[] BoxBlur(float[] source, int radius)
            {
                var temp = new float[source.Length];
                var result = new float[source.Length];
                float norm = 1f / (2 * radius + 1);
                for (int y = 0; y < h; y++)
                {
                    int rowStart = y * w;
                    float sum = 0f;
                    for (int x = -radius; x <= radius; x++) sum += source[rowStart + Math.Clamp(x, 0, w - 1)];
                    for (int x = 0; x < w; x++)
                    {
                        temp[rowStart + x] = sum * norm;
                        sum += source[rowStart + Math.Min(w - 1, x + radius + 1)] - source[rowStart + Math.Max(0, x - radius)];
                    }
                }
                for (int x = 0; x < w; x++)
                {
                    float sum = 0f;
                    for (int y = -radius; y <= radius; y++) sum += temp[Math.Clamp(y, 0, h - 1) * w + x];
                    for (int y = 0; y < h; y++)
                    {
                        result[y * w + x] = sum * norm;
                        sum += temp[Math.Min(h - 1, y + radius + 1) * w + x] - temp[Math.Max(0, y - radius) * w + x];
                    }
                }
                return result;
            }
        }
    }
}
