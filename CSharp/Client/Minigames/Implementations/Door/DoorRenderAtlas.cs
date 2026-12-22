#if CLIENT
using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace RepairTasksEvolved.Client.Minigames.Implementations.Door
{
    /// <summary>
    /// Recursos procedurais industriais no estilo gráfico do Barotrauma (aço chumbo desgastado, fuligem,
    /// manchas de óleo/ferrugem, rebites 1:1 perfeitamente redondos, fissura fractal assada por pixel em
    /// formato widescreen 448×256 e alicate porta-eletrodo industrial).
    /// </summary>
    public static class DoorRenderAtlas
    {
        public const int UtilityAtlasW = 512;
        public const int UtilityAtlasH = 256;

        // Chapa alta de porta/escotilha (512×342 -> proporção 1.50:1) para o padrão Retrato, com espaço inferior para o mostrador térmico acoplado.
        public const int PlateTexW = 512;
        public const int PlateTexH = 342;
        public const float CrackCenterYNorm = 0.40f;

        public static readonly Rectangle SrcSoftDisc = new(0, 0, 128, 128);
        public static readonly Rectangle SrcWeldScale = new(128, 0, 128, 128);
        public static readonly Rectangle SrcGaugeBezel = new(256, 0, 256, 128);
        public static readonly Rectangle SrcElectrodeClamp = new(0, 128, 320, 128);
        public static readonly Rectangle SrcWeldPixel = new(400, 192, 1, 1);

        public static readonly Vector2 Orig128 = new(64f, 64f);
        public static readonly Vector2 OrigLine = new(0f, 0.5f);
        public static readonly Vector2 OrigRodTip = new(12f, 64f);

        private static GraphicsDevice? _utilDevice;
        private static Texture2D? _utilAtlas;

        private static GraphicsDevice? _plateDevice;
        private static Texture2D? _plateTex;
        private static Color[]? _plateBuf;

        public static Texture2D? UtilityAtlas => _utilAtlas;
        public static Texture2D? PlateTexture => _plateTex;

        public static void EnsureUtilityAtlas(GraphicsDevice? gd)
        {
            if (gd == null || gd.IsDisposed) return;
            if (_utilDevice == gd && _utilAtlas != null && !_utilAtlas.IsDisposed) return;

            if (_utilAtlas != null && !_utilAtlas.IsDisposed) _utilAtlas.Dispose();
            _utilDevice = gd;

            var tex = new Texture2D(gd, UtilityAtlasW, UtilityAtlasH, false, SurfaceFormat.Color);
            var data = new Color[UtilityAtlasW * UtilityAtlasH];

            BakeSoftDisc(data, 0, 0, 128);
            BakeWeldPuddleScale(data, 128, 0, 128);
            BakeIndustrialGaugeBezel(data, 256, 0, 256, 128);
            BakeElectrodeClampHolder(data, 0, 128, 320, 128);

            for (int y = 184; y < 200; y++)
            {
                int row = y * UtilityAtlasW;
                for (int x = 392; x < 408; x++) data[row + x] = Color.White;
            }

            tex.SetData(data);
            _utilAtlas = tex;
        }

        /// <summary>
        /// Assa a chapa de aço desgastada estilo Barotrauma (448×256) + fissura fractal irregular com chanfro
        /// esmerilhado diretamente em pixel-space (1× por sessão -> zero custo por frame).
        /// </summary>
        public static void BakeSessionPlateWithCrack(
            GraphicsDevice? gd,
            float crackSlope,
            float crackWaveAmp,
            float crackWavePhase,
            int seed)
        {
            if (gd == null || gd.IsDisposed) return;

            if (_plateDevice != gd || _plateTex == null || _plateTex.IsDisposed)
            {
                if (_plateTex != null && !_plateTex.IsDisposed) _plateTex.Dispose();
                _plateDevice = gd;
                _plateTex = new Texture2D(gd, PlateTexW, PlateTexH, false, SurfaceFormat.Color);
            }

            _plateBuf ??= new Color[PlateTexW * PlateTexH];
            Color[] data = _plateBuf;

            float x0 = PlateTexW * 0.06f;
            float x1 = PlateTexW * 0.94f;
            float spanX = x1 - x0;
            float cy = PlateTexH * CrackCenterYNorm;

            float branch1X = x0 + spanX * (0.26f + Hash2D(seed, 11, 9001) * 0.14f);
            float branch2X = x0 + spanX * (0.64f + Hash2D(seed, 23, 9001) * 0.14f);
            float branch1Dir = (seed & 1) == 0 ? -1f : 1f;
            float branch2Dir = -branch1Dir;

            for (int y = 0; y < PlateTexH; y++)
            {
                float ny = (y / (float)PlateTexH) - 0.5f;
                int row = y * PlateTexW;

                for (int x = 0; x < PlateTexW; x++)
                {
                    float nx = (x / (float)PlateTexW) - 0.5f;

                    float nLow = Fbm2D(x * 0.022f, y * 0.022f, seed + 101);
                    float nMid = Fbm2D(x * 0.075f, y * 0.075f, seed + 307);
                    float scratch = (Fbm2D(x * 0.032f, y * 0.36f, seed + 509) - 0.5f) * 18f;
                    float microScratch = (Fbm2D(x * 0.32f, y * 0.05f, seed + 701) - 0.5f) * 8f;
                    float grit = (Hash2D(x, y, seed + 911) - 0.5f) * 9f;

                    float light = (-nx * 14f) + (-ny * 16f);
                    float vig = 1f - Math.Clamp((nx * nx * 0.55f + ny * ny * 0.65f), 0f, 0.40f);

                    float r = (54f + light + (nLow - 0.5f) * 26f + scratch * 0.55f + microScratch * 0.35f + grit) * vig;
                    float g = (60f + light + (nLow - 0.5f) * 26f + scratch * 0.60f + microScratch * 0.35f + grit) * vig;
                    float b = (57f + light + (nLow - 0.5f) * 24f + scratch * 0.55f + microScratch * 0.35f + grit) * vig;

                    float edgeGrime = Math.Clamp((MathF.Abs(ny) - 0.22f) * 3.0f, 0f, 1f);
                    float grimeNoise = Math.Clamp((nMid - 0.44f) * 2.2f, 0f, 1f);
                    float soot = grimeNoise * (0.28f + 0.72f * edgeGrime);
                    r *= (1f - soot * 0.42f);
                    g *= (1f - soot * 0.44f);
                    b *= (1f - soot * 0.43f);

                    float rustMask = Math.Clamp((nLow * 0.6f + nMid * 0.4f - 0.57f) * 3.4f, 0f, 1f) * (0.30f + 0.70f * edgeGrime);
                    r = MathHelper.Lerp(r, 98f + nMid * 26f, rustMask * 0.52f);
                    g = MathHelper.Lerp(g, 58f + nMid * 14f, rustMask * 0.52f);
                    b = MathHelper.Lerp(b, 34f + nMid * 10f, rustMask * 0.52f);

                    // Nervuras horizontais pesadas da porta/escotilha no topo e na base.
                    if (y < 36 || y > PlateTexH - 36)
                    {
                        float dEdge = y < 36 ? (y - 27f) : ((PlateTexH - 1 - y) - 27f);
                        if (MathF.Abs(dEdge) < 7.5f)
                        {
                            float slope = -MathF.Sin((dEdge / 7.5f) * MathHelper.PiOver2) * (y < 36 ? 1f : -1f);
                            r += slope * 18f; g += slope * 19f; b += slope * 18f;
                        }
                        if (MathF.Abs(dEdge + 5.5f) < 1.2f)
                        {
                            r *= 0.48f; g *= 0.48f; b *= 0.48f;
                        }
                    }

                    // Costuras verticais de fábrica nas laterais.
                    if (x == 16 || x == PlateTexW - 17) { r *= 0.52f; g *= 0.52f; b *= 0.52f; }
                    else if (x == 17 || x == PlateTexW - 16) { r += 12f; g += 13f; b += 12f; }

                    // Faixa diagonal industrial de advertência bem desgastada no canto superior esquerdo.
                    if (y >= 40 && y <= 51 && x >= 24 && x <= 132)
                    {
                        float stripe = (((x + y) % 16) < 8) ? 1f : 0f;
                        float chip = Math.Clamp((nMid - 0.28f) * 1.9f, 0f, 0.72f) * stripe;
                        r = MathHelper.Lerp(r, 162f, chip * 0.50f);
                        g = MathHelper.Lerp(g, 128f, chip * 0.50f);
                        b = MathHelper.Lerp(b, 56f, chip * 0.50f);
                    }

                    ApplyRivetsAndStreaks(x, y, nMid, ref r, ref g, ref b);

                    // --- FISSURA FRACTAL LONGA + CHANFRO ESMERILHADO ASSADOS POR PIXEL ---
                    float u = (x - x0) / spanX;
                    if (u >= -0.04f && u <= 1.04f)
                    {
                        float uClamped = Math.Clamp(u, 0f, 1f);
                        float seamCenterY = cy + (uClamped - 0.5f) * crackSlope * PlateTexH
                                          + MathF.Sin(uClamped * MathF.PI * 2.15f + crackWavePhase) * crackWaveAmp * PlateTexH;

                        float jagY = (Fbm2D(x * 0.085f, y * 0.085f, seed + 1409) - 0.5f) * 9.0f
                                   + (Fbm2D(x * 0.26f, y * 0.26f, seed + 1601) - 0.5f) * 3.6f;

                        float endFade = u < 0f ? Math.Clamp(1f + u * 24f, 0f, 1f)
                                      : (u > 1f ? Math.Clamp(1f - (u - 1f) * 24f, 0f, 1f) : 1f);
                        float taper = MathF.Pow(Math.Max(0f, MathF.Sin(uClamped * MathF.PI)), 0.46f) * endFade;
                        float dyCrack = MathF.Abs((y - seamCenterY) + jagY * 0.62f);

                        float branchD = 999f;
                        for (int br = 0; br < 2; br++)
                        {
                            float bx0 = br == 0 ? branch1X : branch2X;
                            float bDir = br == 0 ? branch1Dir : branch2Dir;
                            float bu = (bx0 - x0) / spanX;
                            float by0 = cy + (bu - 0.5f) * crackSlope * PlateTexH
                                      + MathF.Sin(bu * MathF.PI * 2.15f + crackWavePhase) * crackWaveAmp * PlateTexH;
                            float dxB = x - bx0;
                            float dyB = y - by0;
                            float proj = dxB * 0.55f + dyB * (0.83f * bDir);
                            if (proj >= 0f && proj <= 26f)
                            {
                                float perp = MathF.Abs(dxB * (-0.83f * bDir) + dyB * 0.55f + jagY * 0.26f);
                                float bW = (1f - proj / 26f) * 2.1f;
                                if (perp < bW + 3f) branchD = MathF.Min(branchD, perp - bW);
                            }
                        }

                        float crackHalfW = Math.Max(0.4f, (1.3f + 4.8f * taper) * (0.72f + 0.50f * Fbm2D(x * 0.06f, 3.1f, seed + 1777)));
                        float grindHalfW = crackHalfW + 8.0f + (nMid - 0.5f) * 6.0f;
                        float chipHalfW = grindHalfW + 5.2f + (nLow - 0.5f) * 5.6f;

                        if (dyCrack < chipHalfW && endFade > 0.01f)
                        {
                            if (dyCrack < crackHalfW)
                            {
                                float depthT = Math.Clamp(dyCrack / Math.Max(0.5f, crackHalfW), 0f, 1f);
                                r = 6f + depthT * depthT * 18f;
                                g = 8f + depthT * depthT * 20f;
                                b = 8f + depthT * depthT * 19f;
                            }
                            else if (dyCrack < crackHalfW + 2.4f)
                            {
                                float signedSide = (y - seamCenterY) >= 0f ? 1f : -0.75f;
                                float lip = 1f - (dyCrack - crackHalfW) / 2.4f;
                                float metalLip = 78f + lip * (42f * signedSide + 18f) + grit;
                                r = metalLip * 0.96f;
                                g = metalLip * 1.01f;
                                b = metalLip * 0.99f;
                            }
                            else if (dyCrack < grindHalfW)
                            {
                                float tGrind = 1f - (dyCrack - (crackHalfW + 2.4f)) / Math.Max(1f, grindHalfW - crackHalfW - 2.4f);
                                float rawSteel = 82f + scratch * 1.35f + microScratch * 0.8f + grit;
                                float blend = Math.Clamp(tGrind * 1.35f, 0f, 0.82f) * endFade;
                                r = MathHelper.Lerp(r, rawSteel * 0.98f, blend);
                                g = MathHelper.Lerp(g, rawSteel * 1.02f, blend);
                                b = MathHelper.Lerp(b, rawSteel * 1.00f, blend);
                            }
                            else
                            {
                                float tChip = 1f - (dyCrack - grindHalfW) / Math.Max(1f, chipHalfW - grindHalfW);
                                float rustEdge = Math.Clamp(tChip * (0.45f + nMid * 0.85f), 0f, 0.72f) * endFade;
                                r = MathHelper.Lerp(r, 94f + nMid * 22f, rustEdge * 0.65f);
                                g = MathHelper.Lerp(g, 54f + nMid * 12f, rustEdge * 0.65f);
                                b = MathHelper.Lerp(b, 32f + nMid * 8f, rustEdge * 0.65f);
                            }
                        }

                        if (branchD < 1.2f)
                        {
                            float bm = Math.Clamp((1.2f - branchD) / 1.4f, 0f, 1f);
                            r = MathHelper.Lerp(r, 12f, bm * 0.85f);
                            g = MathHelper.Lerp(g, 14f, bm * 0.85f);
                            b = MathHelper.Lerp(b, 14f, bm * 0.85f);
                        }
                    }

                    int border = Math.Min(Math.Min(x, PlateTexW - 1 - x), Math.Min(y, PlateTexH - 1 - y));
                    if (border == 0) { r = 8f; g = 10f; b = 10f; }
                    else if (border == 1) { r = 18f; g = 22f; b = 21f; }
                    else if (border == 2) { r += 16f; g += 18f; b += 17f; }

                    data[row + x] = new Color(
                        (byte)Math.Clamp(r, 0f, 255f),
                        (byte)Math.Clamp(g, 0f, 255f),
                        (byte)Math.Clamp(b, 0f, 255f),
                        (byte)255);
                }
            }

            _plateTex.SetData(data);
        }

        public static void DisposeStaticTextures()
        {
            if (_utilAtlas != null && !_utilAtlas.IsDisposed) _utilAtlas.Dispose();
            if (_plateTex != null && !_plateTex.IsDisposed) _plateTex.Dispose();
            _utilAtlas = null;
            _utilDevice = null;
            _plateTex = null;
            _plateDevice = null;
            _plateBuf = null;
        }

        public static void DrawLine(SpriteBatch sb, Vector2 a, Vector2 b, float thickness, Color color)
        {
            if (_utilAtlas == null || _utilAtlas.IsDisposed) return;
            Vector2 delta = b - a;
            float len = delta.Length();
            if (len <= 0.25f) return;
            float rot = MathF.Atan2(delta.Y, delta.X);
            sb.Draw(_utilAtlas, a, SrcWeldPixel, color, rot, OrigLine, new Vector2(len, Math.Max(1f, thickness)), SpriteEffects.None, 0f);
        }

        private static void ApplyRivetsAndStreaks(int x, int y, float nMid, ref float r, ref float g, ref float b)
        {
            // 8 rebites 1:1 perfeitamente redondos e simétricos no topo (y=14) e na base (y=PlateTexH-15).
            float nearestX = MathF.Round((x - 32f) / 64f) * 64f + 32f;
            if (nearestX < 24f || nearestX > PlateTexW - 24f) return;
            float dx = x - nearestX;

            if (y > 20 && y < 56 && MathF.Abs(dx) < 5.0f)
            {
                float streakFade = (1f - (y - 20f) / 36f) * (1f - MathF.Abs(dx) / 5.0f);
                float streak = streakFade * (0.28f + 0.35f * nMid);
                r *= (1f - streak * 0.42f);
                g *= (1f - streak * 0.48f);
                b *= (1f - streak * 0.50f);
            }

            for (int rowIdx = 0; rowIdx < 2; rowIdx++)
            {
                float ry = rowIdx == 0 ? 14f : (PlateTexH - 15f);
                float dy = y - ry;
                float dist = MathF.Sqrt(dx * dx + dy * dy);
                if (dist < 6.0f)
                {
                    float dome = MathF.Sqrt(Math.Max(0f, 1f - (dist / 6.0f) * (dist / 6.0f)));
                    float spec = (-dx - dy) * 2.5f;
                    r = 46f + dome * 32f + spec;
                    g = 51f + dome * 34f + spec;
                    b = 49f + dome * 32f + spec;
                    return;
                }
                if (dist < 7.8f)
                {
                    float ao = 1f - (dist - 6.0f) / 1.8f;
                    r *= (1f - ao * 0.45f);
                    g *= (1f - ao * 0.45f);
                    b *= (1f - ao * 0.45f);
                    return;
                }
            }
        }

        private static void BakeIndustrialGaugeBezel(Color[] data, int ox, int oy, int w, int h)
        {
            for (int y = 0; y < h; y++)
            {
                int row = (oy + y) * UtilityAtlasW + ox;
                for (int x = 0; x < w; x++)
                {
                    int bx = Math.Min(x, w - 1 - x);
                    int by = Math.Min(y, h - 1 - y);
                    int bMin = Math.Min(bx, by);
                    float n = Fbm2D(x * 0.08f, y * 0.08f, 9203);
                    float grit = (Hash2D(x, y, 9311) - 0.5f) * 8f;

                    float r, g, b;
                    if (bMin < 7)
                    {
                        float topLeft = (x < w / 2 || y < h / 2) ? 1f : -0.7f;
                        float bevel = bMin <= 2 ? (16f * topLeft) : (bMin >= 5 ? (-18f * topLeft) : 0f);
                        float rust = Math.Clamp((n - 0.56f) * 3.0f, 0f, 1f);
                        r = 48f + bevel + (n - 0.5f) * 18f + grit;
                        g = 54f + bevel + (n - 0.5f) * 18f + grit;
                        b = 52f + bevel + (n - 0.5f) * 16f + grit;
                        r = MathHelper.Lerp(r, 88f, rust * 0.45f);
                        g = MathHelper.Lerp(g, 52f, rust * 0.45f);
                        b = MathHelper.Lerp(b, 32f, rust * 0.45f);

                        if (bMin == 0) { r *= 0.35f; g *= 0.35f; b *= 0.35f; }
                    }
                    else
                    {
                        float nx = (x - w * 0.5f) / (w * 0.5f);
                        float ny = (y - h * 0.5f) / (h * 0.5f);
                        float cornerDirt = Math.Clamp((nx * nx + ny * ny - 0.35f) * 0.85f, 0f, 1f);
                        r = 9f + (1f - cornerDirt) * 7f + n * 4f;
                        g = 13f + (1f - cornerDirt) * 9f + n * 5f;
                        b = 13f + (1f - cornerDirt) * 8f + n * 4f;
                        if (bMin < 13)
                        {
                            float ao = (13f - bMin) / 6f;
                            r *= (1f - ao * 0.55f);
                            g *= (1f - ao * 0.55f);
                            b *= (1f - ao * 0.55f);
                        }
                    }

                    data[row + x] = new Color(
                        (byte)Math.Clamp(r, 0f, 255f),
                        (byte)Math.Clamp(g, 0f, 255f),
                        (byte)Math.Clamp(b, 0f, 255f),
                        (byte)255);
                }
            }
        }

        private static void BakeSoftDisc(Color[] data, int ox, int oy, int size)
        {
            float half = size * 0.5f;
            for (int y = 0; y < size; y++)
            {
                float dy = y + 0.5f - half;
                int row = (oy + y) * UtilityAtlasW + ox;
                for (int x = 0; x < size; x++)
                {
                    float dx = x + 0.5f - half;
                    float dist = MathF.Sqrt(dx * dx + dy * dy) / (half - 2f);
                    float a = Math.Clamp(1f - dist, 0f, 1f);
                    a = a * a * (3f - 2f * a);
                    byte ab = (byte)(a * 255f);
                    data[row + x] = new Color(ab, ab, ab, ab);
                }
            }
        }

        private static void BakeWeldPuddleScale(Color[] data, int ox, int oy, int size)
        {
            float half = size * 0.5f;
            float maxR = half - 4f;
            for (int y = 0; y < size; y++)
            {
                float dy = y + 0.5f - half;
                int row = (oy + y) * UtilityAtlasW + ox;
                for (int x = 0; x < size; x++)
                {
                    float dx = x + 0.5f - half;
                    float ex = dx * 1.15f;
                    float ey = dy * 0.90f;
                    float dist = MathF.Sqrt(ex * ex + ey * ey) / maxR;
                    if (dist > 1f) { data[row + x] = Color.Transparent; continue; }

                    float alpha = Math.Clamp((1f - dist) / 0.22f, 0f, 1f);
                    float dome = MathF.Sqrt(Math.Max(0f, 1f - dist * dist));
                    float rim = Math.Clamp(1f - MathF.Abs(dist - 0.70f) / 0.26f, 0f, 1f);
                    float crescent = dx > 0f ? (rim * 40f) : (-rim * 18f);
                    float grit = (Hash2D(x, y, 8731) - 0.5f) * 14f;
                    float lum = 98f + dome * 84f + crescent + (-dy * 0.35f) + grit;

                    byte v = (byte)Math.Clamp(lum, 42f, 245f);
                    byte a = (byte)Math.Clamp(alpha * 255f, 0f, 255f);
                    data[row + x] = new Color((byte)(v * a / 255), (byte)(v * a / 255), (byte)(v * a / 255), a);
                }
            }
        }

        private static void BakeElectrodeClampHolder(Color[] data, int ox, int oy, int w, int h)
        {
            float cy = h * 0.5f;
            for (int y = 0; y < h; y++)
            {
                float dy = y + 0.5f - cy;
                int row = (oy + y) * UtilityAtlasW + ox;
                for (int x = 0; x < w; x++)
                {
                    float r = 0f, g = 0f, b = 0f, a = 0f;

                    if (x >= 10 && x < 24)
                    {
                        float halfT = 2.4f;
                        if (MathF.Abs(dy) <= halfT + 1f)
                        {
                            a = Math.Clamp((halfT + 1f - MathF.Abs(dy)) / 1.2f, 0f, 1f);
                            float cyl = MathF.Cos(Math.Clamp(dy / halfT, -1f, 1f) * MathHelper.PiOver2);
                            float lum = 132f + cyl * 110f;
                            r = lum * 1.04f; g = lum * 0.98f; b = lum * 0.90f;
                        }
                    }

                    if (x >= 22 && x < 178)
                    {
                        float halfT = 4.2f;
                        if (MathF.Abs(dy) <= halfT + 1f)
                        {
                            a = Math.Clamp((halfT + 1f - MathF.Abs(dy)) / 1.2f, 0f, 1f);
                            float cyl = MathF.Cos(Math.Clamp(dy / halfT, -1f, 1f) * MathHelper.PiOver2);
                            float grit = (Hash2D(x, y, 8111) - 0.5f) * 16f;
                            float lum = 74f + cyl * 62f + grit;
                            r = lum * 0.95f; g = lum * 0.99f; b = lum * 1.03f;
                        }
                    }

                    if (x >= 172 && x < 232)
                    {
                        float t = (x - 172f) / 60f;
                        float topEdge = -10f - MathF.Sin(t * MathF.PI) * 14f;
                        float botEdge = 11f + t * 5f;
                        if (dy >= topEdge - 1f && dy <= botEdge + 1f)
                        {
                            float dIn = Math.Min(dy - topEdge, botEdge - dy);
                            a = Math.Clamp((dIn + 1f) / 1.5f, 0f, 1f);
                            float shade = 1f - MathF.Abs(dy - (topEdge + botEdge) * 0.5f) / Math.Max(4f, (botEdge - topEdge) * 0.6f);
                            float grit = (Hash2D(x, y, 8221) - 0.5f) * 10f;
                            if (x < 204)
                            {
                                r = 104f + shade * 68f + grit;
                                g = 74f + shade * 46f + grit;
                                b = 46f + shade * 28f + grit;
                            }
                            else
                            {
                                r = 42f + shade * 38f + grit;
                                g = 46f + shade * 40f + grit;
                                b = 45f + shade * 38f + grit;
                            }
                        }
                    }

                    if (x >= 204 && x < 274)
                    {
                        float t = (x - 204f) / 70f;
                        float levCenterY = -16f - t * 12f;
                        if (MathF.Abs(dy - levCenterY) <= 5.5f)
                        {
                            float dIn = 5.5f - MathF.Abs(dy - levCenterY);
                            float la = Math.Clamp(dIn / 1.4f, 0f, 1f);
                            if (la > a)
                            {
                                a = la;
                                float cyl = MathF.Cos(Math.Clamp((dy - levCenterY) / 5.5f, -1f, 1f) * MathHelper.PiOver2);
                                r = 82f + cyl * 54f;
                                g = 34f + cyl * 22f;
                                b = 28f + cyl * 18f;
                            }
                        }
                    }

                    if (x >= 226 && x < 316)
                    {
                        float halfT = x < 292 ? 15.5f : (10.5f - ((x - 292f) / 24f) * 2.5f);
                        float centerY = x < 292 ? 3f : (3f + ((x - 292f) / 24f) * 6f);
                        float ddy = dy - centerY;
                        if (MathF.Abs(ddy) <= halfT + 1f)
                        {
                            float ha = Math.Clamp((halfT + 1f - MathF.Abs(ddy)) / 1.4f, 0f, 1f);
                            if (ha >= a)
                            {
                                a = ha;
                                float cyl = MathF.Cos(Math.Clamp(ddy / halfT, -1f, 1f) * MathHelper.PiOver2);
                                float grip = (x < 288 && (x % 9) < 3) ? -8f : 0f;
                                r = 24f + cyl * 30f + grip;
                                g = 28f + cyl * 34f + grip;
                                b = 28f + cyl * 32f + grip;
                            }
                        }
                    }

                    byte ab = (byte)Math.Clamp(a * 255f, 0f, 255f);
                    data[row + x] = new Color(
                        (byte)(Math.Clamp(r, 0f, 255f) * ab / 255f),
                        (byte)(Math.Clamp(g, 0f, 255f) * ab / 255f),
                        (byte)(Math.Clamp(b, 0f, 255f) * ab / 255f),
                        ab);
                }
            }
        }

        private static float Hash2D(int x, int y, int seed)
        {
            uint n = (uint)(x * 374761393 + y * 668265263 + seed * 1442695041);
            n = (n ^ (n >> 13)) * 1274126177u;
            return ((n ^ (n >> 16)) & 0xFFFFu) / 65535f;
        }

        private static float ValueNoise2D(float x, float y, int seed)
        {
            int ix = (int)MathF.Floor(x);
            int iy = (int)MathF.Floor(y);
            float fx = x - ix;
            float fy = y - iy;
            float ux = fx * fx * (3f - 2f * fx);
            float uy = fy * fy * (3f - 2f * fy);

            float a = Hash2D(ix, iy, seed);
            float b = Hash2D(ix + 1, iy, seed);
            float c = Hash2D(ix, iy + 1, seed);
            float d = Hash2D(ix + 1, iy + 1, seed);
            return MathHelper.Lerp(MathHelper.Lerp(a, b, ux), MathHelper.Lerp(c, d, ux), uy);
        }

        private static float Fbm2D(float x, float y, int seed)
        {
            return 0.54f * ValueNoise2D(x, y, seed)
                 + 0.30f * ValueNoise2D(x * 2.05f + 13.7f, y * 2.05f - 7.3f, seed + 19)
                 + 0.16f * ValueNoise2D(x * 4.2f - 5.1f, y * 4.2f + 11.4f, seed + 47);
        }
    }
}
#endif
