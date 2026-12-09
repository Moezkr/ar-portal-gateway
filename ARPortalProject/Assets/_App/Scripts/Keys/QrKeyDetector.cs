using System;
using System.Collections.Generic;

namespace ARPortal
{
    /// <summary>One recognised portal key in a camera frame (image pixel coordinates, row 0 = first array row).</summary>
    public sealed class QrKeyResult
    {
        public int index;          // which key (PortalKeyCodes.WorldIds)
        public bool flipped;       // image rows were stored bottom-up
        public int errors;         // modules that differ from the printed key (0..841)
        public int secondErrors;   // errors of the next best key (bigger = more certain)
        public float[] cornerX = new float[4], cornerY = new float[4]; // TL, TR, BR, BL of the code
        public float centerX, centerY;
        public float moduleSize;
    }

    /// <summary>
    /// Small, dependency-free QR "key" recogniser (thread safe, no Unity API).
    /// 1) adaptive threshold  2) finder patterns (1:1:3:1:1)  3) the 3 finders + alignment pattern give the perspective
    /// 4) read the 29x29 modules  5) compare with the 6 printed keys (and their mirror, for bottom-up images).
    /// Tested offline on rotated / tilted / blurred / noisy / unevenly lit photos of the printed A4 pages.
    /// </summary>
    public static class QrKeyDetector
    {
        private const int N = PortalKeyCodes.Size;
        public const int MaxErrors = 80;   // of 841 modules (~9.5 %); different keys differ by >= 120
        public const int MinMargin = 40;

        public static byte[] ToGray(UnityEngine.Color32[] px)
        {
            var g = new byte[px.Length];
            for (int i = 0; i < px.Length; i++)
            {
                var c = px[i];
                g[i] = (byte)((c.r * 54 + c.g * 183 + c.b * 19) >> 8);
            }
            return g;
        }

        public static QrKeyResult Detect(byte[] gray, int w, int h, bool[][] templates)
        {
            if (gray == null || w < 64 || h < 64) return null;
            bool[] dark = Binarize(gray, w, h);
            List<float[]> finders = FindFinders(dark, w, h);
            if (finders.Count < 3) return null;
            if (!PickTriple(finders, out float[] tl, out float[] tr, out float[] bl, out float module)) return null;

            var src = new[] { new[] { 3.5, 3.5 }, new[] { N - 3.5, 3.5 }, new[] { 3.5, N - 3.5 }, new[] { N - 3.5, N - 3.5 } };
            var dst = new[] { new double[] { tl[0], tl[1] }, new double[] { tr[0], tr[1] }, new double[] { bl[0], bl[1] },
                              new double[] { tr[0] + bl[0] - tl[0], tr[1] + bl[1] - tl[1] } };
            double[] hAff = Homography(src, dst);
            if (hAff == null) return null;

            // alignment pattern (module 22,22 -> centre 22.5) refines the perspective
            double ax = N - 6.5, ay = N - 6.5;
            int bestScore = -1;
            double bdu = 0, bdv = 0;
            for (double du = -3; du <= 3.001; du += 0.25)
            {
                for (double dv = -3; dv <= 3.001; dv += 0.25)
                {
                    int sc = 0;
                    for (int i = -2; i <= 2; i++)
                    {
                        for (int j = -2; j <= 2; j++)
                        {
                            Apply(hAff, ax + du + i, ay + dv + j, out double x, out double y);
                            int xi = (int)Math.Round(x), yi = (int)Math.Round(y);
                            if (xi < 0 || yi < 0 || xi >= w || yi >= h) { sc--; continue; }
                            bool want = Math.Max(Math.Abs(i), Math.Abs(j)) != 1;
                            if (dark[yi * w + xi] == want) sc++;
                        }
                    }
                    if (sc > bestScore) { bestScore = sc; bdu = du; bdv = dv; }
                }
            }
            double[] hm = hAff;
            if (bestScore >= 22)
            {
                Apply(hAff, ax + bdu, ay + bdv, out double apx, out double apy);
                src[3] = new[] { ax, ay };
                dst[3] = new[] { apx, apy };
                double[] hRef = Homography(src, dst);
                if (hRef != null) hm = hRef;
            }

            // read modules
            var bits = new bool[N * N];
            for (int r = 0; r < N; r++)
            {
                for (int c = 0; c < N; c++)
                {
                    Apply(hm, c + 0.5, r + 0.5, out double x, out double y);
                    int xi = (int)Math.Round(x), yi = (int)Math.Round(y);
                    bits[r * N + c] = xi >= 0 && yi >= 0 && xi < w && yi < h && dark[yi * w + xi];
                }
            }

            // compare with every key, normal and mirrored
            int best = int.MaxValue, second = int.MaxValue, bestIdx = -1;
            bool bestFlip = false;
            for (int k = 0; k < templates.Length; k++)
            {
                bool[] t = templates[k];
                int e0 = 0, e1 = 0;
                for (int r = 0; r < N; r++)
                {
                    for (int c = 0; c < N; c++)
                    {
                        bool b = bits[r * N + c];
                        if (b != t[r * N + c]) e0++;
                        if (b != t[c * N + r]) e1++;
                    }
                }
                Consider(e0, k, false, ref best, ref second, ref bestIdx, ref bestFlip);
                Consider(e1, k, true, ref best, ref second, ref bestIdx, ref bestFlip);
            }
            if (bestIdx < 0 || best > MaxErrors || second < best + MinMargin) return null;

            var res = new QrKeyResult { index = bestIdx, flipped = bestFlip, errors = best, secondErrors = second, moduleSize = module };
            double[][] corners = { new double[] { 0, 0 }, new double[] { N, 0 }, new double[] { N, N }, new double[] { 0, N } };
            for (int i = 0; i < 4; i++)
            {
                Apply(hm, corners[i][0], corners[i][1], out double x, out double y);
                res.cornerX[i] = (float)x;
                res.cornerY[i] = (float)y;
            }
            Apply(hm, N * 0.5, N * 0.5, out double cx, out double cy);
            res.centerX = (float)cx;
            res.centerY = (float)cy;
            return res;
        }

        private static void Consider(int e, int k, bool flip, ref int best, ref int second, ref int bestIdx, ref bool bestFlip)
        {
            if (e < best)
            {
                if (bestIdx != k) second = best;   // same key mirrored is not a competitor
                best = e; bestIdx = k; bestFlip = flip;
            }
            else if (e < second && k != bestIdx)
            {
                second = e;
            }
        }

        // ------------------------------------------------------------------ threshold

        private static bool[] Binarize(byte[] g, int w, int h)
        {
            int W1 = w + 1;
            var ii = new int[W1 * (h + 1)];
            for (int y = 0; y < h; y++)
            {
                int rowSum = 0;
                int o = y * w;
                for (int x = 0; x < w; x++)
                {
                    rowSum += g[o + x];
                    ii[(y + 1) * W1 + x + 1] = ii[y * W1 + x + 1] + rowSum;
                }
            }
            int rad = Math.Max(7, Math.Min(w, h) / 16);
            var dark = new bool[w * h];
            for (int y = 0; y < h; y++)
            {
                int y0 = Math.Max(0, y - rad), y1 = Math.Min(h, y + rad + 1);
                for (int x = 0; x < w; x++)
                {
                    int x0 = Math.Max(0, x - rad), x1 = Math.Min(w, x + rad + 1);
                    long s = (long)ii[y1 * W1 + x1] - ii[y0 * W1 + x1] - ii[y1 * W1 + x0] + ii[y0 * W1 + x0];
                    long area = (long)(y1 - y0) * (x1 - x0);
                    int v = g[y * w + x];
                    dark[y * w + x] = v < 200 && (long)v * 100 * area < s * 88;
                }
            }
            return dark;
        }

        // ------------------------------------------------------------------ finder patterns

        private static bool RatioOk(int c0, int c1, int c2, int c3, int c4, float tol)
        {
            int tot = c0 + c1 + c2 + c3 + c4;
            if (tot < 7) return false;
            float m = tot / 7f, v = m * tol;
            return Math.Abs(c0 - m) < v && Math.Abs(c1 - m) < v && Math.Abs(c2 - 3 * m) < 3 * v && Math.Abs(c3 - m) < v && Math.Abs(c4 - m) < v;
        }

        /// <summary>Counts the 5 runs through (cx,cy) along a column or row. Returns false or (centre, total).</summary>
        private static bool Cross(bool[] d, int w, int h, int cx, int cy, bool vertical, out float center, out int total)
        {
            center = 0; total = 0;
            int lim = vertical ? h : w;
            int p = vertical ? cy : cx;
            if (p < 0 || p >= lim) return false;
            Func<int, bool> get = vertical ? (Func<int, bool>)(t => d[t * w + cx]) : (t => d[cy * w + t]);
            if (!get(p)) return false;
            int c0 = 0, c1 = 0, c2 = 0, c3 = 0, c4 = 0;
            int t2 = p;
            while (t2 >= 0 && get(t2)) { c2++; t2--; }
            while (t2 >= 0 && !get(t2)) { c1++; t2--; }
            while (t2 >= 0 && get(t2)) { c0++; t2--; }
            t2 = p + 1;
            while (t2 < lim && get(t2)) { c2++; t2++; }
            while (t2 < lim && !get(t2)) { c3++; t2++; }
            while (t2 < lim && get(t2)) { c4++; t2++; }
            if (c0 == 0 || c1 == 0 || c3 == 0 || c4 == 0) return false;
            if (!RatioOk(c0, c1, c2, c3, c4, 0.6f)) return false;
            int start = p;
            while (start - 1 >= 0 && get(start - 1)) start--;
            center = start + c2 / 2f;
            total = c0 + c1 + c2 + c3 + c4;
            return true;
        }

        private static List<float[]> FindFinders(bool[] d, int w, int h)
        {
            var clusters = new List<float[]>(); // sumX, sumY, sumMod, count
            var rs = new int[w + 1];
            var rl = new int[w + 1];
            var rd = new bool[w + 1];
            for (int y = 0; y < h; y += 2)
            {
                int n = 0, s = 0, o = y * w;
                for (int x = 1; x <= w; x++)
                {
                    if (x == w || d[o + x] != d[o + s])
                    {
                        rs[n] = s; rl[n] = x - s; rd[n] = d[o + s]; n++;
                        s = x;
                    }
                }
                for (int i = 0; i + 4 < n; i++)
                {
                    if (!rd[i]) continue;
                    if (!RatioOk(rl[i], rl[i + 1], rl[i + 2], rl[i + 3], rl[i + 4], 0.5f)) continue;
                    int cx = rs[i + 2] + rl[i + 2] / 2;
                    if (!Cross(d, w, h, cx, y, true, out float vc, out _)) continue;
                    int cy = (int)vc;
                    if (!Cross(d, w, h, cx, cy, false, out float hc, out int htot)) continue;
                    if (!Cross(d, w, h, (int)hc, cy, true, out float vc2, out int vtot)) continue;
                    if (Math.Abs(htot - vtot) > 0.5f * Math.Max(htot, vtot)) continue;
                    float mod = (htot + vtot) / 14f;
                    bool merged = false;
                    foreach (var k in clusters)
                    {
                        float kx = k[0] / k[3], ky = k[1] / k[3], km = k[2] / k[3];
                        if (Math.Abs(kx - hc) < km * 2.5f && Math.Abs(ky - vc2) < km * 2.5f)
                        {
                            k[0] += hc; k[1] += vc2; k[2] += mod; k[3] += 1;
                            merged = true;
                            break;
                        }
                    }
                    if (!merged) clusters.Add(new[] { hc, vc2, mod, 1f });
                }
            }
            var res = new List<float[]>();
            foreach (var k in clusters)
            {
                if (k[3] >= 2) res.Add(new[] { k[0] / k[3], k[1] / k[3], k[2] / k[3], k[3] });
            }
            res.Sort((a, b) => b[3].CompareTo(a[3]));
            if (res.Count > 12) res.RemoveRange(12, res.Count - 12);
            return res;
        }

        private static bool PickTriple(List<float[]> f, out float[] tl, out float[] tr, out float[] bl, out float module)
        {
            tl = tr = bl = null;
            module = 0f;
            double bestScore = double.MaxValue;
            int n = f.Count;
            var P = new float[3][];
            for (int a = 0; a < n; a++)
            for (int b = a + 1; b < n; b++)
            for (int c = b + 1; c < n; c++)
            {
                P[0] = f[a]; P[1] = f[b]; P[2] = f[c];
                float mn = Math.Min(P[0][2], Math.Min(P[1][2], P[2][2]));
                float mx = Math.Max(P[0][2], Math.Max(P[1][2], P[2][2]));
                if (mx / mn > 1.6f) continue;
                // side opposite vertex i
                double d0 = Dist(P[1], P[2]), d1 = Dist(P[0], P[2]), d2 = Dist(P[0], P[1]);
                int corner; double hyp, s1, s2;
                if (d0 >= d1 && d0 >= d2) { corner = 0; hyp = d0; s1 = d1; s2 = d2; }
                else if (d1 >= d0 && d1 >= d2) { corner = 1; hyp = d1; s1 = d0; s2 = d2; }
                else { corner = 2; hyp = d2; s1 = d0; s2 = d1; }
                double big = Math.Max(s1, s2);
                if (big <= 0) continue;
                if (Math.Abs(s1 - s2) / big > 0.3) continue;
                double diag = Math.Sqrt(s1 * s1 + s2 * s2);
                if (Math.Abs(hyp - diag) / hyp > 0.15) continue;
                double mod = (P[0][2] + P[1][2] + P[2][2]) / 3.0;
                double dim = (s1 + s2) / 2.0 / mod + 7.0;
                if (dim < 17 || dim > 45) continue;
                double score = Math.Abs(s1 - s2) / big + Math.Abs(hyp - diag) / hyp + Math.Abs(dim - N) / N;
                if (score >= bestScore) continue;
                bestScore = score;
                float[] t = P[corner];
                float[] o1 = P[(corner + 1) % 3], o2 = P[(corner + 2) % 3];
                double cr = (o1[0] - t[0]) * (o2[1] - t[1]) - (o1[1] - t[1]) * (o2[0] - t[0]);
                tl = t;
                if (cr > 0) { tr = o1; bl = o2; } else { tr = o2; bl = o1; }
                module = (float)mod;
            }
            return tl != null;
        }

        private static double Dist(float[] a, float[] b)
        {
            double dx = a[0] - b[0], dy = a[1] - b[1];
            return Math.Sqrt(dx * dx + dy * dy);
        }

        // ------------------------------------------------------------------ perspective

        /// <summary>3x3 homography (h33 = 1) mapping 4 source points to 4 destination points.</summary>
        private static double[] Homography(double[][] src, double[][] dst)
        {
            var A = new double[8, 9];
            for (int i = 0; i < 4; i++)
            {
                double x = src[i][0], y = src[i][1], u = dst[i][0], v = dst[i][1];
                int r = 2 * i;
                A[r, 0] = x; A[r, 1] = y; A[r, 2] = 1; A[r, 6] = -u * x; A[r, 7] = -u * y; A[r, 8] = u;
                A[r + 1, 3] = x; A[r + 1, 4] = y; A[r + 1, 5] = 1; A[r + 1, 6] = -v * x; A[r + 1, 7] = -v * y; A[r + 1, 8] = v;
            }
            for (int col = 0; col < 8; col++)
            {
                int piv = col;
                for (int r = col + 1; r < 8; r++) if (Math.Abs(A[r, col]) > Math.Abs(A[piv, col])) piv = r;
                if (Math.Abs(A[piv, col]) < 1e-12) return null;
                if (piv != col)
                {
                    for (int k = 0; k < 9; k++) { double tmp = A[col, k]; A[col, k] = A[piv, k]; A[piv, k] = tmp; }
                }
                for (int r = 0; r < 8; r++)
                {
                    if (r == col) continue;
                    double fct = A[r, col] / A[col, col];
                    if (fct == 0) continue;
                    for (int k = col; k < 9; k++) A[r, k] -= fct * A[col, k];
                }
            }
            var hm = new double[9];
            for (int i = 0; i < 8; i++) hm[i] = A[i, 8] / A[i, i];
            hm[8] = 1;
            return hm;
        }

        private static void Apply(double[] hm, double x, double y, out double u, out double v)
        {
            double wz = hm[6] * x + hm[7] * y + hm[8];
            if (Math.Abs(wz) < 1e-12) wz = 1e-12;
            u = (hm[0] * x + hm[1] * y + hm[2]) / wz;
            v = (hm[3] * x + hm[4] * y + hm[5]) / wz;
        }
    }
}
