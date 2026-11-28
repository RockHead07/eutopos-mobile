using System;
using System.Collections.Generic;
using UnityEngine;

namespace Eutopos.Capture
{
    /// <summary>
    /// Procedural anti-aliased RGBA32 sprites for Eutopos Capture:
    /// lightweight iPhone-style frosted glassmorphism (vertical specular frost sheen + directional top-lit rim),
    /// concentric pills, circles, radial shutter progress ring, edge scrims, capture flash frame, and SDF vector icons.
    /// Zero real-time blur shader cost so ARCore tracking stays locked at full framerate.
    /// </summary>
    internal sealed class CaptureSprites : IDisposable
    {
        readonly List<Texture2D> textures = new List<Texture2D>();
        readonly List<Sprite> sprites = new List<Sprite>();

        // Standard solid rounded shapes (Settings / Home / Pages)
        public Sprite PillBg { get; }
        public Sprite PillBorder { get; }
        public Sprite CardBg { get; }
        public Sprite CardBorder { get; }

        // iOS-style Glassmorphism surfaces (vertical frosted sheen + directional specular rim)
        public Sprite GlassPillBg { get; }
        public Sprite GlassPillRim { get; }
        public Sprite GlassAccentPillBg { get; }
        public Sprite GlassModeOuterBg { get; }
        public Sprite GlassModeOuterRim { get; }
        public Sprite GlassModeThumbBg { get; }
        public Sprite GlassModeThumbRim { get; }
        public Sprite GlassCardBg { get; }
        public Sprite GlassCardRim { get; }
        public Sprite GlassCircleBg { get; }
        public Sprite GlassCircleRim { get; }

        // Circles, rings, scrims, flash
        public Sprite CircleFill { get; }
        public Sprite CircleBorder { get; }
        public Sprite ShutterRing { get; }
        public Sprite TopScrim { get; }
        public Sprite BottomScrim { get; }
        public Sprite FlashBorder { get; }

        // Crisp SDF vector icons
        public Sprite IconClose { get; }
        public Sprite IconUndo { get; }
        public Sprite IconPoints { get; }
        public Sprite IconPause { get; }
        public Sprite IconPlay { get; }
        public Sprite IconLock { get; }
        public Sprite IconAlert { get; }

        public CaptureSprites()
        {
            PillBg = CreateRoundedRect(96, 96, 46f, 0f, fillOnly: true);
            PillBorder = CreateRoundedRect(96, 96, 46f, 2.2f, fillOnly: false);
            CardBg = CreateRoundedRect(96, 96, 26f, 0f, fillOnly: true);
            CardBorder = CreateRoundedRect(96, 96, 26f, 2.2f, fillOnly: false);

            GlassPillBg = CreateGlassRoundedBody(128, 128, 62f, accentSheen: false, sliced: true);
            GlassPillRim = CreateGlassRoundedRim(128, 128, 62f, 2.2f, sliced: true);
            GlassAccentPillBg = CreateGlassRoundedBody(128, 128, 62f, accentSheen: true, sliced: true);

            // 2x retina exact-ratio capsules for Manual | Auto (zero 9-slice corner stretching!)
            // Outer: 268x64 -> 536x128 (radius 62, rim 1.5 px -> 3.0 px at 2x)
            // Thumb: 128x54 -> 256x108 (radius 52, concentric 5 px inset, rim 1.1 px -> 2.2 px at 2x)
            GlassModeOuterBg = CreateGlassRoundedBody(536, 128, 62f, accentSheen: false, sliced: false);
            GlassModeOuterRim = CreateGlassRoundedRim(536, 128, 62f, 3.0f, sliced: false);
            GlassModeThumbBg = CreateGlassRoundedBody(256, 108, 52f, accentSheen: true, sliced: false);
            GlassModeThumbRim = CreateGlassRoundedRim(256, 108, 52f, 2.2f, sliced: false);

            GlassCardBg = CreateGlassRoundedBody(96, 96, 26f, accentSheen: false, sliced: true);
            GlassCardRim = CreateGlassRoundedRim(96, 96, 26f, 1.8f, sliced: true);
            GlassCircleBg = CreateGlassCircleBody(128);
            GlassCircleRim = CreateGlassCircleRim(128, 2.2f);

            CircleFill = CreateCircle(128, 0f, ringOnly: false);
            CircleBorder = CreateCircle(128, 3.0f, ringOnly: true);
            ShutterRing = CreateCircle(160, 7.5f, ringOnly: true);
            TopScrim = CreateVerticalGradient(topDown: true, maxAlpha: 0.48f);
            BottomScrim = CreateVerticalGradient(topDown: false, maxAlpha: 0.58f);
            FlashBorder = CreateHollowFrame(96, 8);

            IconClose = CreateCloseIcon(64);
            IconUndo = CreateUndoIcon(64);
            IconPoints = CreatePointsIcon(64);
            IconPause = CreatePauseIcon(64);
            IconPlay = CreatePlayIcon(64);
            IconLock = CreateLockIcon(64);
            IconAlert = CreateAlertIcon(64);
        }

        public void Dispose()
        {
            foreach (var s in sprites) if (s != null) UnityEngine.Object.Destroy(s);
            foreach (var t in textures) if (t != null) UnityEngine.Object.Destroy(t);
            sprites.Clear();
            textures.Clear();
        }

        Sprite Register(Texture2D tex, Vector4 border = default)
        {
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            tex.Apply(false, true);
            textures.Add(tex);
            var sprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f),
                100f, 0, SpriteMeshType.FullRect, border);
            sprites.Add(sprite);
            return sprite;
        }

        static float RoundedBoxSdf(float pxx, float py, float hw, float hh, float r)
        {
            float dx = Mathf.Abs(pxx) - (hw - r);
            float dy = Mathf.Abs(py) - (hh - r);
            return Mathf.Sqrt(Mathf.Max(dx, 0f) * Mathf.Max(dx, 0f) + Mathf.Max(dy, 0f) * Mathf.Max(dy, 0f))
                   + Mathf.Min(Mathf.Max(dx, dy), 0f) - r;
        }

        Sprite CreateRoundedRect(int w, int h, float radius, float stroke, bool fillOnly)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            var px = new Color32[w * h];
            float hw = w * 0.5f - 1f;
            float hh = h * 0.5f - 1f;
            float r = Mathf.Min(radius, Mathf.Min(hw, hh));

            for (int y = 0; y < h; y++)
            {
                float py = y + 0.5f - h * 0.5f;
                for (int x = 0; x < w; x++)
                {
                    float pxx = x + 0.5f - w * 0.5f;
                    float d = RoundedBoxSdf(pxx, py, hw, hh, r);
                    float a = fillOnly
                        ? Mathf.Clamp01(0.5f - d)
                        : Mathf.Clamp01(0.5f - d) * Mathf.Clamp01(d + stroke + 0.5f);
                    px[y * w + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
                }
            }
            tex.SetPixels32(px);
            float b = Mathf.Min(r + 1f, w * 0.48f);
            return Register(tex, new Vector4(b, b, b, b));
        }

        /// <summary>
        /// Frosted glass body with top-down specular sheen and delicate bottom bounce.
        /// Keeps RGB in neutral-bright range so Image.color cleanly tints glass surfaces.
        /// </summary>
        Sprite CreateGlassRoundedBody(int w, int h, float radius, bool accentSheen, bool sliced)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            var px = new Color32[w * h];
            float hw = w * 0.5f - 1f;
            float hh = h * 0.5f - 1f;
            float r = Mathf.Min(radius, Mathf.Min(hw, hh));

            for (int y = 0; y < h; y++)
            {
                float py = y + 0.5f - h * 0.5f;
                float ny = y / (float)(h - 1); // 0 bottom, 1 top
                // Top specular band + soft bottom reflection (classic iOS Liquid Glass shading)
                float topGlow = Mathf.Pow(Mathf.Clamp01((ny - 0.48f) / 0.52f), 1.6f);
                float bottomBounce = Mathf.Pow(Mathf.Clamp01((0.22f - ny) / 0.22f), 2f);
                float lum = accentSheen
                    ? Mathf.Clamp01(0.92f + 0.08f * topGlow + 0.03f * bottomBounce)
                    : Mathf.Clamp01(0.76f + 0.24f * topGlow + 0.06f * bottomBounce);
                float alphaCurve = accentSheen
                    ? 1f
                    : Mathf.Clamp01(0.88f + 0.12f * topGlow);

                byte c = (byte)Mathf.RoundToInt(lum * 255f);
                for (int x = 0; x < w; x++)
                {
                    float pxx = x + 0.5f - w * 0.5f;
                    float d = RoundedBoxSdf(pxx, py, hw, hh, r);
                    float edge = Mathf.Clamp01(0.5f - d);
                    byte a = (byte)Mathf.RoundToInt(edge * alphaCurve * 255f);
                    px[y * w + x] = new Color32(c, c, c, a);
                }
            }
            tex.SetPixels32(px);
            if (!sliced) return Register(tex);
            float b = Mathf.Min(r + 1f, Mathf.Min(w, h) * 0.49f);
            return Register(tex, new Vector4(b, b, b, b));
        }

        /// <summary>
        /// Directional specular rim: luminous frost along top/top-left bevel, soft taper on sides, subtle bottom catchlight.
        /// </summary>
        Sprite CreateGlassRoundedRim(int w, int h, float radius, float stroke, bool sliced)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            var px = new Color32[w * h];
            float hw = w * 0.5f - 1f;
            float hh = h * 0.5f - 1f;
            float r = Mathf.Min(radius, Mathf.Min(hw, hh));

            for (int y = 0; y < h; y++)
            {
                float py = y + 0.5f - h * 0.5f;
                float ny = y / (float)(h - 1); // 0 bottom, 1 top
                for (int x = 0; x < w; x++)
                {
                    float pxx = x + 0.5f - w * 0.5f;
                    float nx = x / (float)(w - 1);
                    float d = RoundedBoxSdf(pxx, py, hw, hh, r);
                    float mask = Mathf.Clamp01(0.5f - d) * Mathf.Clamp01(d + stroke + 0.5f);
                    if (mask <= 0f)
                    {
                        px[y * w + x] = new Color32(255, 255, 255, 0);
                        continue;
                    }
                    // Directional light from top-left + subtle bottom edge reflection
                    float topLight = Mathf.Pow(ny, 1.35f) * (0.82f + 0.18f * (1f - nx));
                    float bottomLight = Mathf.Pow(1f - ny, 2.2f) * 0.42f;
                    float rimIntensity = Mathf.Clamp01(0.28f + 0.72f * topLight + bottomLight);
                    px[y * w + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(mask * rimIntensity * 255f));
                }
            }
            tex.SetPixels32(px);
            if (!sliced) return Register(tex);
            float b = Mathf.Min(r + 1f, Mathf.Min(w, h) * 0.49f);
            return Register(tex, new Vector4(b, b, b, b));
        }

        Sprite CreateGlassCircleBody(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var px = new Color32[size * size];
            float c = (size - 1) * 0.5f;
            float outer = size * 0.5f - 1.5f;

            for (int y = 0; y < size; y++)
            {
                float ny = y / (float)(size - 1);
                float topGlow = Mathf.Pow(Mathf.Clamp01((ny - 0.45f) / 0.55f), 1.6f);
                float bottomBounce = Mathf.Pow(Mathf.Clamp01((0.24f - ny) / 0.24f), 2f);
                float lum = Mathf.Clamp01(0.76f + 0.24f * topGlow + 0.06f * bottomBounce);
                byte col = (byte)Mathf.RoundToInt(lum * 255f);
                float alphaCurve = Mathf.Clamp01(0.88f + 0.12f * topGlow);

                for (int x = 0; x < size; x++)
                {
                    float dist = Mathf.Sqrt((x - c) * (x - c) + (y - c) * (y - c));
                    float edge = Mathf.Clamp01(outer - dist + 0.5f);
                    px[y * size + x] = new Color32(col, col, col, (byte)Mathf.RoundToInt(edge * alphaCurve * 255f));
                }
            }
            tex.SetPixels32(px);
            return Register(tex);
        }

        Sprite CreateGlassCircleRim(int size, float thickness)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var px = new Color32[size * size];
            float c = (size - 1) * 0.5f;
            float outer = size * 0.5f - 1.5f;
            float inner = outer - thickness;

            for (int y = 0; y < size; y++)
            {
                float ny = y / (float)(size - 1);
                for (int x = 0; x < size; x++)
                {
                    float nx = x / (float)(size - 1);
                    float dist = Mathf.Sqrt((x - c) * (x - c) + (y - c) * (y - c));
                    float mask = Mathf.Clamp01(outer - dist + 0.5f) * Mathf.Clamp01(dist - inner + 0.5f);
                    if (mask <= 0f)
                    {
                        px[y * size + x] = new Color32(255, 255, 255, 0);
                        continue;
                    }
                    float topLight = Mathf.Pow(ny, 1.35f) * (0.82f + 0.18f * (1f - nx));
                    float bottomLight = Mathf.Pow(1f - ny, 2.2f) * 0.42f;
                    float rimIntensity = Mathf.Clamp01(0.28f + 0.72f * topLight + bottomLight);
                    px[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(mask * rimIntensity * 255f));
                }
            }
            tex.SetPixels32(px);
            return Register(tex);
        }

        Sprite CreateCircle(int size, float thickness, bool ringOnly)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var px = new Color32[size * size];
            float c = (size - 1) * 0.5f;
            float outer = size * 0.5f - 1.5f;
            float inner = outer - thickness;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dist = Mathf.Sqrt((x - c) * (x - c) + (y - c) * (y - c));
                    float a = ringOnly
                        ? Mathf.Clamp01(outer - dist + 0.5f) * Mathf.Clamp01(dist - inner + 0.5f)
                        : Mathf.Clamp01(outer - dist + 0.5f);
                    px[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
                }
            }
            tex.SetPixels32(px);
            return Register(tex);
        }

        Sprite CreateVerticalGradient(bool topDown, float maxAlpha)
        {
            const int w = 4, h = 128;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
            {
                float t = y / (float)(h - 1);
                float ramp = topDown ? t : (1f - t);
                float eased = ramp * ramp * (3f - 2f * ramp);
                byte a = (byte)Mathf.RoundToInt(eased * maxAlpha * 255f);
                for (int x = 0; x < w; x++) px[y * w + x] = new Color32(0, 0, 0, a);
            }
            tex.SetPixels32(px);
            return Register(tex);
        }

        Sprite CreateHollowFrame(int size, int thickness)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    int edge = Mathf.Min(Mathf.Min(x, size - 1 - x), Mathf.Min(y, size - 1 - y));
                    float a = edge < thickness ? Mathf.Clamp01((thickness - edge) / (float)thickness) : 0f;
                    px[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
                }
            }
            tex.SetPixels32(px);
            float b = thickness + 2f;
            return Register(tex, new Vector4(b, b, b, b));
        }

        static float SegmentDist(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 pa = p - a, ba = b - a;
            float h = Mathf.Clamp01(Vector2.Dot(pa, ba) / Mathf.Max(1e-6f, Vector2.Dot(ba, ba)));
            return (pa - ba * h).magnitude;
        }

        Sprite DrawIcon(int size, Func<Vector2, float> sdfAlpha)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    Vector2 p = new Vector2((x + 0.5f) / size * 2f - 1f, (y + 0.5f) / size * 2f - 1f);
                    float a = Mathf.Clamp01(sdfAlpha(p));
                    px[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
                }
            }
            tex.SetPixels32(px);
            return Register(tex);
        }

        Sprite CreateCloseIcon(int size)
        {
            float pxScale = size * 0.5f;
            return DrawIcon(size, p =>
            {
                float d1 = SegmentDist(p, new Vector2(-0.46f, -0.46f), new Vector2(0.46f, 0.46f));
                float d2 = SegmentDist(p, new Vector2(-0.46f, 0.46f), new Vector2(0.46f, -0.46f));
                float d = Mathf.Min(d1, d2) - 0.11f;
                return 0.5f - d * pxScale;
            });
        }

        Sprite CreateUndoIcon(int size)
        {
            float pxScale = size * 0.5f;
            return DrawIcon(size, p =>
            {
                Vector2 c = new Vector2(0.06f, -0.10f);
                float r = 0.44f;
                Vector2 v = p - c;
                float ang = Mathf.Atan2(v.y, v.x) * Mathf.Rad2Deg;
                float dArc;
                if (ang >= -70f && ang <= 150f)
                {
                    dArc = Mathf.Abs(v.magnitude - r);
                }
                else
                {
                    Vector2 end1 = c + new Vector2(Mathf.Cos(-70f * Mathf.Deg2Rad), Mathf.Sin(-70f * Mathf.Deg2Rad)) * r;
                    Vector2 end2 = c + new Vector2(Mathf.Cos(150f * Mathf.Deg2Rad), Mathf.Sin(150f * Mathf.Deg2Rad)) * r;
                    dArc = Mathf.Min((p - end1).magnitude, (p - end2).magnitude);
                }
                Vector2 tip = c + new Vector2(Mathf.Cos(150f * Mathf.Deg2Rad), Mathf.Sin(150f * Mathf.Deg2Rad)) * r;
                float dH1 = SegmentDist(p, tip, tip + new Vector2(0.04f, 0.30f));
                float dH2 = SegmentDist(p, tip, tip + new Vector2(0.30f, -0.02f));
                float d = Mathf.Min(dArc, Mathf.Min(dH1, dH2)) - 0.095f;
                return 0.5f - d * pxScale;
            });
        }

        Sprite CreatePointsIcon(int size)
        {
            float pxScale = size * 0.5f;
            Vector2[] centers =
            {
                new Vector2(0f, 0f),
                new Vector2(-0.44f, 0.34f),
                new Vector2(0.46f, 0.28f),
                new Vector2(-0.36f, -0.40f),
                new Vector2(0.38f, -0.34f),
                new Vector2(0.02f, 0.54f),
            };
            float[] radii = { 0.16f, 0.12f, 0.13f, 0.12f, 0.11f, 0.10f };
            return DrawIcon(size, p =>
            {
                float d = 10f;
                for (int i = 0; i < centers.Length; i++)
                    d = Mathf.Min(d, (p - centers[i]).magnitude - radii[i]);
                return 0.5f - d * pxScale;
            });
        }

        Sprite CreatePauseIcon(int size)
        {
            float pxScale = size * 0.5f;
            return DrawIcon(size, p =>
            {
                float d1 = SegmentDist(p, new Vector2(-0.26f, -0.36f), new Vector2(-0.26f, 0.36f)) - 0.12f;
                float d2 = SegmentDist(p, new Vector2(0.26f, -0.36f), new Vector2(0.26f, 0.36f)) - 0.12f;
                return 0.5f - Mathf.Min(d1, d2) * pxScale;
            });
        }

        Sprite CreatePlayIcon(int size)
        {
            float pxScale = size * 0.5f;
            Vector2 a = new Vector2(-0.28f, -0.46f);
            Vector2 b = new Vector2(-0.28f, 0.46f);
            Vector2 c = new Vector2(0.50f, 0f);
            return DrawIcon(size, p =>
            {
                float e1 = (p.x - a.x) * (b.y - a.y) - (p.y - a.y) * (b.x - a.x);
                float e2 = (p.x - b.x) * (c.y - b.y) - (p.y - b.y) * (c.x - b.x);
                float e3 = (p.x - c.x) * (a.y - c.y) - (p.y - c.y) * (a.x - c.x);
                bool inside = (e1 >= 0 && e2 >= 0 && e3 >= 0) || (e1 <= 0 && e2 <= 0 && e3 <= 0);
                float edge = Mathf.Min(SegmentDist(p, a, b), Mathf.Min(SegmentDist(p, b, c), SegmentDist(p, c, a)));
                float d = (inside ? -edge : edge) - 0.04f;
                return 0.5f - d * pxScale;
            });
        }

        Sprite CreateLockIcon(int size)
        {
            float pxScale = size * 0.5f;
            return DrawIcon(size, p =>
            {
                Vector2 bp = p - new Vector2(0f, -0.26f);
                Vector2 bh = new Vector2(0.42f, 0.30f);
                float br = 0.10f;
                float dx = Mathf.Abs(bp.x) - (bh.x - br);
                float dy = Mathf.Abs(bp.y) - (bh.y - br);
                float dBody = Mathf.Sqrt(Mathf.Max(dx, 0f) * Mathf.Max(dx, 0f) + Mathf.Max(dy, 0f) * Mathf.Max(dy, 0f))
                              + Mathf.Min(Mathf.Max(dx, dy), 0f) - br;

                Vector2 sc = new Vector2(0f, 0.24f);
                float sr = 0.26f;
                float dShackle;
                if (p.y >= sc.y)
                    dShackle = Mathf.Abs((p - sc).magnitude - sr) - 0.08f;
                else
                    dShackle = Mathf.Min(
                        SegmentDist(p, new Vector2(-sr, 0.02f), new Vector2(-sr, sc.y)),
                        SegmentDist(p, new Vector2(sr, 0.02f), new Vector2(sr, sc.y))) - 0.08f;

                return 0.5f - Mathf.Min(dBody, dShackle) * pxScale;
            });
        }

        Sprite CreateAlertIcon(int size)
        {
            float pxScale = size * 0.5f;
            return DrawIcon(size, p =>
            {
                float ring = Mathf.Abs(p.magnitude - 0.72f) - 0.085f;
                float bar = SegmentDist(p, new Vector2(0f, 0.34f), new Vector2(0f, -0.08f)) - 0.095f;
                float dot = (p - new Vector2(0f, -0.34f)).magnitude - 0.105f;
                return 0.5f - Mathf.Min(ring, Mathf.Min(bar, dot)) * pxScale;
            });
        }
    }
}
