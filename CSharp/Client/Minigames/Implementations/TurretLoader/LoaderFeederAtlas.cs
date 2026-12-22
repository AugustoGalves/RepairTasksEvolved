#if CLIENT
using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace RepairTasksEvolved.Client.Minigames.Implementations.TurretLoader
{
    /// <summary>
    /// Atlas procedural industrial para o carregador de armamento (carcaça usinada de culatra 384×240,
    /// cartuchos de latão 3D íntegros e amassados, elos metálicos de cinta e alavanca recartilhada).
    /// </summary>
    public static class LoaderFeederAtlas
    {
        public const int ReceiverW = 384;
        public const int ReceiverH = 240;
        public const int SpritesW = 256;
        public const int SpritesH = 128;

        // Regiões no atlas de peças (256×128):
        public static readonly Rectangle SrcLiveShell = new(0, 0, 48, 128);      // Cartucho vertical íntegro apontando p/ cima
        public static readonly Rectangle SrcJammedShell = new(48, 0, 48, 128);   // Cartucho vertical amassado/queimado
        public static readonly Rectangle SrcBoltHandle = new(96, 0, 64, 64);     // Alavanca recartilhada do ferrolho
        public static readonly Rectangle SrcBeltLink = new(160, 0, 64, 64);      // Elo metálico escuro da cinta
        public static readonly Rectangle SrcPawlWheel = new(96, 64, 64, 64);     // Roda/catraca metálica serrilhada
        public static readonly Rectangle SrcSoftDisc = new(160, 64, 64, 64);     // Halo/sombra suave

        public static readonly Vector2 OrigShell = new(24f, 64f);
        public static readonly Vector2 Orig64 = new(32f, 32f);

        private static GraphicsDevice? _device;
        private static Texture2D? _receiverTex;
        private static Texture2D? _spritesTex;

        public static Texture2D? ReceiverTexture => _receiverTex;
        public static Texture2D? SpritesTexture => _spritesTex;

        public static void EnsureTextures(GraphicsDevice? gd)
        {
            if (gd == null || gd.IsDisposed) return;
            if (_device == gd && _receiverTex != null && !_receiverTex.IsDisposed && _spritesTex != null && !_spritesTex.IsDisposed) return;

            DisposeStaticTextures();
            _device = gd;

            var rec = new Texture2D(gd, ReceiverW, ReceiverH, false, SurfaceFormat.Color);
            var recData = new Color[ReceiverW * ReceiverH];
            BakeReceiverHousing(recData);
            rec.SetData(recData);
            _receiverTex = rec;

            var spr = new Texture2D(gd, SpritesW, SpritesH, false, SurfaceFormat.Color);
            var sprData = new Color[SpritesW * SpritesH];
            BakeVerticalCartridge(sprData, 0, isDamaged: false, seed: 3101);
            BakeVerticalCartridge(sprData, 48, isDamaged: true, seed: 3307);
            BakeBoltHandle(sprData, 96, 0);
            BakeBeltLink(sprData, 160, 0);
            BakePawlWheel(sprData, 96, 64);
            BakeSoftDisc(sprData, 160, 64);
            spr.SetData(sprData);
            _spritesTex = spr;
        }

        public static void DisposeStaticTextures()
        {
            if (_receiverTex != null && !_receiverTex.IsDisposed) _receiverTex.Dispose();
            if (_spritesTex != null && !_spritesTex.IsDisposed) _spritesTex.Dispose();
            _receiverTex = null;
            _spritesTex = null;
            _device = null;
        }

        private static void BakeReceiverHousing(Color[] data)
        {
            int chuteTop = (int)(ReceiverH * 0.28f);
            int chuteBot = (int)(ReceiverH * 0.77f);
            int chuteLeft = 14;
            int chuteRight = ReceiverW - 14;
            int breechStart = ReceiverW - 76;

            for (int y = 0; y < ReceiverH; y++)
            {
                int row = y * ReceiverW;
                for (int x = 0; x < ReceiverW; x++)
                {
                    float brush = (Hash2D(x / 5, y, 4111) - 0.5f) * 12f;
                    float grit = (Hash2D(x, y, 4219) - 0.5f) * 7f;
                    float lum = 50f + brush + grit;
                    float r = lum * 0.94f;
                    float g = lum * 1.03f;
                    float b = lum * 1.00f;

                    // Calha metálica rebaixada no centro da carcaça (onde correm os cartuchos da cinta).
                    if (x >= chuteLeft && x <= chuteRight && y >= chuteTop && y <= chuteBot)
                    {
                        float cy = (y - chuteTop) / (float)Math.Max(1, chuteBot - chuteTop);
                        float cavityLum = 18f + MathF.Sin(cy * MathF.PI) * 8f + grit * 0.4f;
                        r = cavityLum * 0.92f;
                        g = cavityLum * 1.04f;
                        b = cavityLum * 1.02f;

                        // Trilhos internos fresados superior e inferior dentro da calha (guias metálicas dos cartuchos).
                        if (Math.Abs(y - (chuteTop + 14)) <= 3 || Math.Abs(y - (chuteBot - 14)) <= 3)
                        {
                            r += 16f; g += 19f; b += 18f;
                        }

                        // Ranhuras verticais espaçadas do piso da bandeja de alimentação.
                        if ((x - chuteLeft) % 28 < 3 && y > chuteTop + 18 && y < chuteBot - 18)
                        {
                            r -= 6f; g -= 6f; b -= 6f;
                        }

                        // Bloco da culatra/câmara à direita com colar metálico chanfrado e marcas de pólvora.
                        if (x >= breechStart)
                        {
                            float bx = (x - breechStart) / (float)Math.Max(1, chuteRight - breechStart);
                            float breechLum = 30f + (1f - MathF.Abs(cy - 0.5f) * 2f) * 14f + grit * 0.6f;
                            if (Math.Abs(x - breechStart) <= 3) breechLum += 24f; // lábio de entrada da culatra
                            if (bx > 0.25f && bx < 0.85f && cy > 0.16f && cy < 0.84f)
                            {
                                // Canal escurecido da câmara de disparo.
                                breechLum *= 0.48f;
                            }
                            r = breechLum * 0.98f;
                            g = breechLum * 1.01f;
                            b = breechLum * 0.95f;
                        }

                        // Sombra interna profunda no topo e bordas da calha.
                        if (y < chuteTop + 5 || x < chuteLeft + 4) { r *= 0.45f; g *= 0.45f; b *= 0.45f; }
                        else if (y > chuteBot - 3) { r += 14f; g += 16f; b += 15f; }
                    }
                    else
                    {
                        // Faixa sutil de advertência desgastada acima da entrada da culatra.
                        if (y >= chuteTop - 9 && y <= chuteTop - 4 && x >= breechStart - 4 && x <= chuteRight - 8)
                        {
                            int stripe = ((x + y) / 7) & 1;
                            if (stripe == 0)
                            {
                                r = MathHelper.Lerp(r, 128f, 0.52f);
                                g = MathHelper.Lerp(g, 96f, 0.52f);
                                b = MathHelper.Lerp(b, 38f, 0.52f);
                            }
                        }

                        // Moldura chanfrada ao redor da calha central.
                        bool nearChute = x >= chuteLeft - 3 && x <= chuteRight + 3 && y >= chuteTop - 3 && y <= chuteBot + 3;
                        if (nearChute)
                        {
                            if (y < chuteTop) { r *= 0.60f; g *= 0.60f; b *= 0.60f; }
                            else if (y > chuteBot) { r += 16f; g += 18f; b += 17f; }
                        }
                    }

                    // 6 rebites sextavados na borda externa da carcaça.
                    for (int ri = 0; ri < 3; ri++)
                    {
                        float rx = ri == 0 ? 14f : (ri == 1 ? ReceiverW * 0.5f : ReceiverW - 15f);
                        for (int ryIdx = 0; ryIdx < 2; ryIdx++)
                        {
                            float ry = ryIdx == 0 ? 12f : ReceiverH - 13f;
                            float d = MathF.Sqrt((x - rx) * (x - rx) + (y - ry) * (y - ry));
                            if (d < 5.0f)
                            {
                                float dome = MathF.Sqrt(Math.Max(0f, 1f - (d / 5.0f) * (d / 5.0f)));
                                r = 34f + dome * 34f;
                                g = 39f + dome * 36f;
                                b = 38f + dome * 34f;
                            }
                        }
                    }

                    int border = Math.Min(Math.Min(x, ReceiverW - 1 - x), Math.Min(y, ReceiverH - 1 - y));
                    if (border <= 1) { r = 10f; g = 12f; b = 12f; }
                    else if (border == 2) { r += 18f; g += 20f; b += 19f; }

                    data[row + x] = new Color((int)Math.Clamp(r, 0f, 255f), (int)Math.Clamp(g, 0f, 255f), (int)Math.Clamp(b, 0f, 255f), 255);
                }
            }
        }

        private static void BakeVerticalCartridge(Color[] data, int ox, bool isDamaged, int seed)
        {
            // Cartucho naval vertical realista (48×128):
            // y=6..42 = ogiva cônica de aço/cobre; y=42..54 = gargalo chanfrado; y=54..116 = estojo de latão; y=116..124 = culote com ranhura.
            const float cx = 23.5f;
            for (int y = 0; y < 128; y++)
            {
                int row = y * SpritesW + ox;
                float halfW;
                int part; // 0 = ogiva, 1 = ombro/gargalo, 2 = estojo latão, 3 = ranhura extrator, 4 = culote

                if (y < 7 || y > 123)
                {
                    for (int x = 0; x < 48; x++) data[row + x] = Color.Transparent;
                    continue;
                }
                else if (y < 44)
                {
                    float t = (y - 7f) / 37f;
                    halfW = MathF.Pow(t, 0.56f) * 9.8f;
                    part = 0;
                }
                else if (y < 56)
                {
                    float t = (y - 44f) / 12f;
                    halfW = MathHelper.Lerp(9.8f, 13.8f, t);
                    part = 1;
                }
                else if (y < 114)
                {
                    halfW = 13.8f;
                    if (isDamaged && y > 68 && y < 96)
                    {
                        // Amassado lateral realista no estojo encravado!
                        float dent = MathF.Sin(((y - 68f) / 28f) * MathF.PI);
                        halfW -= dent * 2.2f;
                    }
                    part = 2;
                }
                else if (y < 119)
                {
                    halfW = 11.2f;
                    part = 3;
                }
                else
                {
                    halfW = 14.4f;
                    part = 4;
                }

                float centerShift = isDamaged && y < 48 ? ((48f - y) / 41f) * 2.2f : 0f;

                for (int x = 0; x < 48; x++)
                {
                    float dx = x - (cx + centerShift);
                    float adx = MathF.Abs(dx);
                    float edge = Math.Clamp((halfW - adx) * 1.4f + 0.5f, 0f, 1f);
                    if (edge <= 0.01f)
                    {
                        data[row + x] = Color.Transparent;
                        continue;
                    }

                    // Iluminação cilíndrica 3D (reflexo especular à esquerda-centro + sombra na lateral direita).
                    float nx = Math.Clamp(dx / Math.Max(1f, halfW), -1f, 1f);
                    float cyl = MathF.Sqrt(Math.Max(0f, 1f - nx * nx));
                    float spec = MathF.Pow(Math.Max(0f, 1f - MathF.Abs(nx + 0.34f) * 2.1f), 2.4f);
                    float shade = 0.44f + 0.46f * cyl + 0.42f * spec - Math.Max(0f, nx) * 0.22f;
                    float grit = (Hash2D(x, y, seed) - 0.5f) * 10f;

                    float r, g, b;
                    if (part == 0)
                    {
                        // Ogiva de aço-cobre industrial.
                        r = 166f * shade + grit;
                        g = 152f * shade + grit;
                        b = 132f * shade + grit;
                    }
                    else if (part == 3)
                    {
                        // Ranhura profunda do extrator.
                        r = 78f * shade;
                        g = 62f * shade;
                        b = 30f * shade;
                    }
                    else
                    {
                        // Estojo de latão militar polido (mais escuro e sujo se danificado).
                        float brassMul = isDamaged ? 0.78f : 1.0f;
                        r = 198f * shade * brassMul + grit;
                        g = 154f * shade * brassMul + grit;
                        b = 64f * shade * brassMul + grit;
                    }

                    if (isDamaged && y > 58 && y < 104)
                    {
                        // Mancha preta de pólvora/atrito no cartucho encravado.
                        float scorch = Math.Clamp(1f - MathF.Abs(y - 80f) / 24f, 0f, 1f) * Math.Clamp(0.4f + nx * 0.5f, 0f, 1f);
                        r *= (1f - scorch * 0.55f);
                        g *= (1f - scorch * 0.58f);
                        b *= (1f - scorch * 0.55f);
                    }

                    if (halfW - adx < 1.3f || y == 44 || y == 56 || y == 114)
                    {
                        r *= 0.55f; g *= 0.55f; b *= 0.55f;
                    }

                    data[row + x] = new Color(
                        (int)Math.Clamp(r, 0f, 255f),
                        (int)Math.Clamp(g, 0f, 255f),
                        (int)Math.Clamp(b, 0f, 255f),
                        (int)Math.Clamp(edge * 255f, 0f, 255f));
                }
            }
        }

        private static void BakeBoltHandle(Color[] data, int ox, int oy)
        {
            // Alavanca metálica T/cilíndrica recartilhada do ferrolho (64×64).
            for (int y = 0; y < 64; y++)
            {
                int row = (oy + y) * SpritesW + ox;
                for (int x = 0; x < 64; x++)
                {
                    bool inShaft = x >= 22 && x <= 42 && y >= 24 && y <= 40;
                    bool inKnob = x >= 12 && x <= 52 && y >= 10 && y <= 54;
                    if (!inShaft && !inKnob)
                    {
                        data[row + x] = Color.Transparent;
                        continue;
                    }

                    float ny = (y - 32f) / 22f;
                    float nx = (x - 32f) / 20f;
                    float cyl = MathF.Sqrt(Math.Max(0f, 1f - ny * ny * 0.72f));
                    // Recartilhado (knurling) industrial na empunhadura.
                    float knurl = (((x + y) % 5 == 0) || ((x - y + 128) % 5 == 0)) && MathF.Abs(nx) < 0.72f ? -14f : 6f;
                    float lum = (74f + cyl * 48f + knurl) * (1f - MathF.Abs(nx) * 0.20f);

                    int bEdge = Math.Min(Math.Min(x - 12, 52 - x), Math.Min(y - 10, 54 - y));
                    if (bEdge <= 1) lum *= 0.35f;
                    else if (bEdge == 2) lum += 16f;

                    data[row + x] = new Color(
                        (int)Math.Clamp(lum * 0.96f, 0f, 255f),
                        (int)Math.Clamp(lum * 1.03f, 0f, 255f),
                        (int)Math.Clamp(lum * 1.00f, 0f, 255f),
                        255);
                }
            }
        }

        private static void BakeBeltLink(Color[] data, int ox, int oy)
        {
            // Elo metálico fosfatizado escuro da cinta de munição (64×64).
            for (int y = 0; y < 64; y++)
            {
                int row = (oy + y) * SpritesW + ox;
                for (int x = 0; x < 64; x++)
                {
                    bool bandTop = y >= 14 && y <= 26 && x >= 4 && x <= 60;
                    bool bandBot = y >= 38 && y <= 50 && x >= 4 && x <= 60;
                    bool bridge = x >= 24 && x <= 40 && y >= 14 && y <= 50;
                    if (!bandTop && !bandBot && !bridge)
                    {
                        data[row + x] = Color.Transparent;
                        continue;
                    }

                    float shade = 52f + MathF.Sin((y / 64f) * MathF.PI) * 26f + (Hash2D(x, y, 5501) - 0.5f) * 10f;
                    if (y == 14 || y == 26 || y == 38 || y == 50) shade *= 0.55f;
                    data[row + x] = new Color((int)shade, (int)(shade * 1.04f), (int)(shade * 1.02f), 245);
                }
            }
        }

        private static void BakePawlWheel(Color[] data, int ox, int oy)
        {
            // Roda serrilhada de ajuste da catraca de avanço (64×64).
            const float c = 31.5f;
            for (int y = 0; y < 64; y++)
            {
                int row = (oy + y) * SpritesW + ox;
                float dy = y - c;
                for (int x = 0; x < 64; x++)
                {
                    float dx = x - c;
                    float r = MathF.Sqrt(dx * dx + dy * dy);
                    float ang = MathF.Atan2(dy, dx);
                    float notch = MathF.Sin(ang * 14f) * 2.2f;
                    float outerR = 25.5f + notch;
                    float edge = Math.Clamp((outerR - r) * 1.4f + 0.5f, 0f, 1f);
                    if (edge <= 0.01f)
                    {
                        data[row + x] = Color.Transparent;
                        continue;
                    }

                    float light = (-dx * 0.6f - dy * 0.8f) / 26f;
                    float lum = 88f + light * 32f + (Hash2D(x, y, 6619) - 0.5f) * 10f;
                    if (r < 7.5f) lum *= 0.45f;
                    else if (MathF.Abs(r - 17f) < 1.6f) lum -= 24f;
                    // Marca de índice no topo (12h) para ler claramente o alinhamento!
                    if (dy < -8f && MathF.Abs(dx) < 2.2f && r < 23f)
                    {
                        data[row + x] = new Color(224, 184, 84, (int)(edge * 255f));
                        continue;
                    }

                    data[row + x] = new Color(
                        (int)Math.Clamp(lum * 0.96f, 0f, 255f),
                        (int)Math.Clamp(lum * 1.02f, 0f, 255f),
                        (int)Math.Clamp(lum * 1.00f, 0f, 255f),
                        (int)Math.Clamp(edge * 255f, 0f, 255f));
                }
            }
        }

        private static void BakeSoftDisc(Color[] data, int ox, int oy)
        {
            const float c = 31.5f;
            for (int y = 0; y < 64; y++)
            {
                int row = (oy + y) * SpritesW + ox;
                for (int x = 0; x < 64; x++)
                {
                    float dx = (x - c) / c;
                    float dy = (y - c) / c;
                    float a = Math.Clamp(1f - (dx * dx + dy * dy), 0f, 1f);
                    data[row + x] = new Color(255, 255, 255, (int)(a * a * 255f));
                }
            }
        }

        private static float Hash2D(int x, int y, int seed)
        {
            unchecked
            {
                int h = x * 374761393 + y * 668265263 + seed * 1442695041;
                h = (h ^ (h >> 13)) * 1274126177;
                h ^= h >> 16;
                return (h & 0x00FFFFFF) / 16777215f;
            }
        }
    }
}
#endif
