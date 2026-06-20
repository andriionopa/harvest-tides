using UnityEngine;

namespace FarmGame.Farm
{
    public static class SoilArt
    {
        public static Texture2D CreateSoilTexture(int width, int height)
        {
            var tex = new Texture2D(width, height, TextureFormat.RGB24, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
            };

            var dark = new Color(0.18f, 0.11f, 0.06f);
            var mid = new Color(0.34f, 0.21f, 0.11f);
            var light = new Color(0.50f, 0.34f, 0.19f);
            var pixels = new Color[width * height];
            var seed = Random.value * 100f;

            for (var y = 0; y < height; y++)
            {
                for (var x = 0; x < width; x++)
                {
                    var u = (float)x / width;
                    var v = (float)y / height;

                    var grain = Perlin(x, y, 0.05f, seed) * 0.55f
                                + Perlin(x, y, 0.16f, seed + 13f) * 0.30f
                                + Perlin(x, y, 0.5f, seed + 41f) * 0.15f;

                    var furrow = Mathf.Pow(Mathf.Abs(Mathf.Sin((v * 9f + Perlin(x, y, 0.02f, seed) * 0.6f) * Mathf.PI)), 0.6f);
                    var shade = Mathf.Clamp01(grain * 0.7f + furrow * 0.5f);

                    var c = shade < 0.5f
                        ? Color.Lerp(dark, mid, shade * 2f)
                        : Color.Lerp(mid, light, (shade - 0.5f) * 2f);

                    var clod = Perlin(x, y, 0.9f, seed + 7f);
                    if (clod > 0.78f) c = Color.Lerp(c, light, (clod - 0.78f) * 3f);
                    else if (clod < 0.16f) c = Color.Lerp(c, dark, (0.16f - clod) * 3f);

                    var vignette = 1f - 0.35f * Mathf.Pow(Mathf.Abs(u - 0.5f) * 2f, 3f)
                                        - 0.25f * Mathf.Pow(Mathf.Abs(v - 0.5f) * 2f, 3f);
                    c *= Mathf.Clamp01(vignette);

                    pixels[y * width + x] = c;
                }
            }

            tex.SetPixels(pixels);
            tex.Apply();
            return tex;
        }

        public static Sprite CreateBedSprite()
        {
            const int size = 192;
            var tex = NewTransparent(size);
            var pixels = tex.GetPixels();

            var soil = new Color(0.26f, 0.16f, 0.09f);
            var soilDark = new Color(0.15f, 0.09f, 0.05f);
            var rim = new Color(0.42f, 0.29f, 0.16f);
            var half = size * 0.5f;
            var radius = 0.42f;

            for (var y = 0; y < size; y++)
            {
                for (var x = 0; x < size; x++)
                {
                    var nx = (x - half) / size;
                    var ny = (y - half) / size;
                    var d = RoundedBox(nx, ny, 0.34f, radius);
                    if (d > 0.02f) continue;

                    var edge = Mathf.Clamp01((d + 0.02f) / 0.06f);
                    var furrow = Mathf.Abs(Mathf.Sin((ny + 0.5f) * 7f * Mathf.PI));
                    var c = Color.Lerp(soilDark, soil, 0.4f + furrow * 0.4f);
                    var topLight = Mathf.Clamp01(0.5f + ny);
                    c = Color.Lerp(c, rim, edge * 0.8f);
                    c *= 0.85f + topLight * 0.25f;
                    c.a = 1f;
                    pixels[y * size + x] = c;
                }
            }

            tex.SetPixels(pixels);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
        }

        private readonly struct Leaf
        {
            public readonly float BaseX;
            public readonly float BaseY;
            public readonly float DirX;
            public readonly float DirY;
            public readonly float Length;
            public readonly float Width;

            public Leaf(float baseX, float baseY, float angleDeg, float length, float width)
            {
                BaseX = baseX;
                BaseY = baseY;
                var rad = angleDeg * Mathf.Deg2Rad;
                DirX = Mathf.Cos(rad);
                DirY = Mathf.Sin(rad);
                Length = length;
                Width = width;
            }
        }

        public static Sprite CreateSeedlingSprite(bool treeCrop)
        {
            const int size = 192;
            var tex = NewTransparent(size);
            var pixels = tex.GetPixels();
            var stemDark = new Color(0.18f, 0.34f, 0.10f);
            var stemLight = new Color(0.40f, 0.68f, 0.22f);
            var leafDark = new Color(0.20f, 0.42f, 0.12f);
            var leafLight = new Color(0.50f, 0.78f, 0.25f);
            var stemTop = treeCrop ? 0.72f : 0.58f;
            var leaves = treeCrop
                ? new[]
                {
                    new Leaf(0.50f, 0.42f, 150f, 0.23f, 0.072f),
                    new Leaf(0.50f, 0.42f, 30f, 0.23f, 0.072f),
                    new Leaf(0.50f, 0.57f, 90f, 0.18f, 0.060f),
                }
                : new[]
                {
                    new Leaf(0.50f, 0.31f, 154f, 0.22f, 0.075f),
                    new Leaf(0.50f, 0.31f, 26f, 0.22f, 0.075f),
                };

            for (var y = 0; y < size; y++)
            {
                for (var x = 0; x < size; x++)
                {
                    var u = (float)x / size;
                    var v = (float)y / size;
                    var stemA = 0f;
                    var stemColor = Color.clear;
                    if (v >= 0.05f && v <= stemTop)
                    {
                        var halfWidth = Mathf.Lerp(0.024f, 0.010f, Mathf.InverseLerp(0.05f, stemTop, v));
                        var across = Mathf.Abs(u - 0.5f) / halfWidth;
                        if (across <= 1f)
                        {
                            stemA = Mathf.Clamp01((1f - across) / 0.24f);
                            stemColor = Color.Lerp(stemLight, stemDark, across);
                        }
                    }

                    var leafA = 0f;
                    var leafColor = Color.clear;
                    foreach (var leaf in leaves)
                    {
                        var dx = u - leaf.BaseX;
                        var dy = v - leaf.BaseY;
                        var t = dx * leaf.DirX + dy * leaf.DirY;
                        if (t < 0f || t > leaf.Length) continue;
                        var s = -dx * leaf.DirY + dy * leaf.DirX;
                        var tNormalized = t / leaf.Length;
                        var halfWidth = leaf.Width * Mathf.Sin(Mathf.PI * tNormalized);
                        if (halfWidth <= 0.0001f || Mathf.Abs(s) > halfWidth) continue;

                        var edge = Mathf.Clamp01((halfWidth - Mathf.Abs(s)) / (leaf.Width * 0.20f));
                        if (edge <= leafA) continue;
                        leafA = edge;
                        leafColor = Color.Lerp(leafDark, leafLight, 1f - Mathf.Abs(s) / halfWidth);
                    }

                    var alpha = Mathf.Max(stemA, leafA);
                    if (alpha <= 0f) continue;
                    var color = Color.Lerp(stemColor, leafColor, leafA);
                    color.a = alpha;
                    pixels[y * size + x] = color;
                }
            }

            tex.SetPixels(pixels);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.06f), size);
        }

        public static Sprite CreateBushSprite()
        {
            const int size = 256;
            var tex = NewTransparent(size);
            var pixels = tex.GetPixels();

            var leafDark = new Color(0.12f, 0.30f, 0.10f);
            var leafLight = new Color(0.47f, 0.71f, 0.29f);
            var vein = new Color(0.62f, 0.82f, 0.42f);
            var stemDark = new Color(0.22f, 0.36f, 0.14f);
            var stemLight = new Color(0.45f, 0.60f, 0.24f);

            const float stemX = 0.5f;
            const float stemBottom = 0.04f;
            const float stemTop = 0.72f;

            var leaves = new[]
            {
                new Leaf(0.50f, 0.24f, 152f, 0.30f, 0.090f),
                new Leaf(0.50f, 0.24f, 28f, 0.30f, 0.090f),
                new Leaf(0.50f, 0.42f, 158f, 0.26f, 0.078f),
                new Leaf(0.50f, 0.42f, 22f, 0.26f, 0.078f),
                new Leaf(0.50f, 0.57f, 163f, 0.21f, 0.064f),
                new Leaf(0.50f, 0.57f, 17f, 0.21f, 0.064f),
                new Leaf(0.50f, 0.68f, 90f, 0.18f, 0.058f),
            };

            for (var y = 0; y < size; y++)
            {
                for (var x = 0; x < size; x++)
                {
                    var u = (float)x / size;
                    var v = (float)y / size;

                    var stemA = 0f;
                    var stemCol = Color.clear;
                    if (v >= stemBottom && v <= stemTop)
                    {
                        var halfW = Mathf.Lerp(0.024f, 0.010f, Mathf.InverseLerp(stemBottom, stemTop, v));
                        var across = Mathf.Abs(u - stemX) / halfW;
                        if (across <= 1f)
                        {
                            stemA = Mathf.Clamp01((1f - across) / 0.25f);
                            stemCol = Color.Lerp(stemLight, stemDark, across);
                        }
                    }

                    var leafA = 0f;
                    var leafCol = Color.clear;
                    foreach (var leaf in leaves)
                    {
                        var dx = u - leaf.BaseX;
                        var dy = v - leaf.BaseY;
                        var t = dx * leaf.DirX + dy * leaf.DirY;
                        if (t < 0f || t > leaf.Length) continue;
                        var s = -dx * leaf.DirY + dy * leaf.DirX;
                        var tn = t / leaf.Length;
                        var halfW = leaf.Width * Mathf.Sin(Mathf.PI * tn);
                        if (halfW <= 0.0001f) continue;
                        var as_ = Mathf.Abs(s);
                        if (as_ > halfW) continue;

                        var edge = Mathf.Clamp01((halfW - as_) / (leaf.Width * 0.22f));
                        if (edge <= leafA) continue;
                        var across = as_ / halfW;
                        var noise = Perlin(x, y, 0.09f, 5f);
                        var shade = Mathf.Clamp01(0.35f + (1f - across) * 0.45f + tn * 0.20f + (noise - 0.5f) * 0.3f);
                        var c = Color.Lerp(leafDark, leafLight, shade);
                        if (across < 0.18f) c = Color.Lerp(c, vein, (0.18f - across) / 0.18f * 0.6f);
                        leafA = edge;
                        leafCol = c;
                    }

                    var a = Mathf.Max(stemA, leafA);
                    if (a <= 0f) continue;
                    var col = Color.Lerp(stemCol, leafCol, leafA);
                    col.a = a;
                    pixels[y * size + x] = col;
                }
            }

            tex.SetPixels(pixels);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.06f), size);
        }

        public static Sprite CreateTreeSprite()
        {
            const int size = 256;
            var tex = NewTransparent(size);
            var pixels = tex.GetPixels();

            var trunkDark = new Color(0.30f, 0.18f, 0.08f);
            var trunkLight = new Color(0.48f, 0.31f, 0.16f);
            var leafDark = new Color(0.13f, 0.34f, 0.13f);
            var leafLight = new Color(0.42f, 0.68f, 0.27f);

            var canopies = new[]
            {
                new Vector3(0.50f, 0.68f, 0.27f),
                new Vector3(0.34f, 0.58f, 0.20f),
                new Vector3(0.66f, 0.58f, 0.20f),
                new Vector3(0.50f, 0.50f, 0.22f),
            };

            for (var y = 0; y < size; y++)
            {
                for (var x = 0; x < size; x++)
                {
                    var u = (float)x / size;
                    var v = (float)y / size;

                    var a = 0f;
                    var col = Color.clear;

                    if (v <= 0.5f)
                    {
                        var halfW = Mathf.Lerp(0.055f, 0.030f, v / 0.5f);
                        var across = Mathf.Abs(u - 0.5f) / halfW;
                        if (across <= 1f)
                        {
                            a = Mathf.Clamp01((1f - across) / 0.3f);
                            col = Color.Lerp(trunkLight, trunkDark, across);
                        }
                    }

                    var leafA = 0f;
                    var leafCol = Color.clear;
                    foreach (var c in canopies)
                    {
                        var dx = u - c.x;
                        var dy = v - c.y;
                        var d = Mathf.Sqrt(dx * dx + dy * dy) / c.z;
                        if (d >= 1f) continue;
                        var edge = Mathf.Clamp01((1f - d) / 0.18f);
                        if (edge <= leafA) continue;
                        var noise = Perlin(x, y, 0.08f, 3f);
                        var shade = Mathf.Clamp01(0.45f + (1f - d) * 0.4f + (noise - 0.5f) * 0.35f);
                        leafA = edge;
                        leafCol = Color.Lerp(leafDark, leafLight, shade);
                    }

                    if (leafA > 0f)
                    {
                        col = leafCol;
                        a = Mathf.Max(a, leafA);
                    }

                    if (a <= 0f) continue;
                    col.a = a;
                    pixels[y * size + x] = col;
                }
            }

            tex.SetPixels(pixels);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.04f), size);
        }

        private static float Perlin(int x, int y, float freq, float seed) =>
            Mathf.PerlinNoise(x * freq + seed, y * freq + seed);

        private static float RoundedBox(float x, float y, float halfExtent, float radius)
        {
            var qx = Mathf.Abs(x) - (halfExtent - radius);
            var qy = Mathf.Abs(y) - (halfExtent - radius);
            var outside = new Vector2(Mathf.Max(qx, 0f), Mathf.Max(qy, 0f)).magnitude;
            var inside = Mathf.Min(Mathf.Max(qx, qy), 0f);
            return outside + inside - radius;
        }

        private static Texture2D NewTransparent(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
            };
            var clear = new Color[size * size];
            tex.SetPixels(clear);
            return tex;
        }
    }
}
