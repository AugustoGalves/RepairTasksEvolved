#if CLIENT
using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using RepairTasksEvolved.Config;

namespace RepairTasksEvolved.Client.Minigames.Implementations.Turret
{
    /// <summary>
    /// Atlas procedural industrial de alta resolução para a caixa de redução da torreta:
    /// - 4 engrenagens cilíndricas 256×256 com perfil evolvente, anti-aliasing 3×3, chanfros 3D, bucha de bronze e graxa (1024×256).
    /// - Carcaça de aço fundido oleoso com flange aparafusada 576×320.
    /// - Bandeja compartimentada de peças 576×104.
    /// - Folha de peças mecânicas 256×64 (mancal rebaixado, eixo estriado 3D, porca de travamento e halo suave).
    /// </summary>
    public static class TurretGearAtlas
    {
        public const int AtlasW = 1024;
        public const int AtlasH = 256;
        public const int TileSize = 256;
        public const int GearSizeCount = 4;

        public const int GearboxTexW = 576;
        public const int GearboxTexH = 320;

        public const int TrayTexW = 576;
        public const int TrayTexH = 104;

        public const int PartsTexW = 256;
        public const int PartsTexH = 64;

        public static readonly int[] TeethCounts = { 8, 11, 14, 17 };
        public static readonly float[] PitchRadiiUnits = { 16f, 22f, 28f, 34f };
        public static readonly float[] TilePitchPx = { 48.94f, 67.30f, 85.64f, 104.0f };
        public static readonly Vector2 TileOrigin = new Vector2(128f, 128f);

        public static readonly Rectangle SrcBearingBoss = new(0, 0, 64, 64);
        public static readonly Rectangle SrcEmptyShaft = new(64, 0, 64, 64);
        public static readonly Rectangle SrcShaftLockNut = new(128, 0, 64, 64);
        public static readonly Rectangle SrcSoftHalo = new(192, 0, 64, 64);
        public static readonly Vector2 PartOrigin = new Vector2(32f, 32f);

        private static GraphicsDevice? _device;
        private static Texture2D? _atlasTex;
        private static Texture2D? _gearboxTex;
        private static Texture2D? _trayTex;
        private static Texture2D? _partsTex;

        public static Texture2D? AtlasTexture => _atlasTex;
        public static Texture2D? GearboxTexture => _gearboxTex;
        public static Texture2D? TrayTexture => _trayTex;
        public static Texture2D? PartsTexture => _partsTex;

        public static Rectangle GetSourceRect(int sizeIndex)
        {
            int idx = Math.Clamp(sizeIndex, 0, GearSizeCount - 1);
            return new Rectangle(idx * TileSize, 0, TileSize, TileSize);
        }

        public static void EnsureAtlas(GraphicsDevice? gd)
        {
            if (gd == null || gd.IsDisposed) return;
            if (_device == gd
                && _atlasTex != null && !_atlasTex.IsDisposed
                && _gearboxTex != null && !_gearboxTex.IsDisposed
                && _trayTex != null && !_trayTex.IsDisposed
                && _partsTex != null && !_partsTex.IsDisposed)
            {
                return;
            }

            DisposeStaticTextures();
            _device = gd;

            var tex = new Texture2D(gd, AtlasW, AtlasH, false, SurfaceFormat.Color);
            var data = new Color[AtlasW * AtlasH];
            for (int i = 0; i < GearSizeCount; i++)
            {
                BakeSpurGear(data, i * TileSize, TeethCounts[i], TilePitchPx[i], seed: 4100 + i * 733);
            }
            tex.SetData(data);
            _atlasTex = tex;

            var box = new Texture2D(gd, GearboxTexW, GearboxTexH, false, SurfaceFormat.Color);
            var bData = new Color[GearboxTexW * GearboxTexH];
            BakeGearboxHousing(bData);
            box.SetData(bData);
            _gearboxTex = box;

            var tray = new Texture2D(gd, TrayTexW, TrayTexH, false, SurfaceFormat.Color);
            var tData = new Color[TrayTexW * TrayTexH];
            BakeSparePartsTray(tData);
            tray.SetData(tData);
            _trayTex = tray;

            var parts = new Texture2D(gd, PartsTexW, PartsTexH, false, SurfaceFormat.Color);
            var pData = new Color[PartsTexW * PartsTexH];
            BakeBearingBoss(pData, 0);
            BakeEmptyShaft(pData, 64);
            BakeShaftLockNut(pData, 128);
            BakeSoftHalo(pData, 192);
            parts.SetData(pData);
            _partsTex = parts;
        }

        public static void DisposeStaticTextures()
        {
            if (_atlasTex != null && !_atlasTex.IsDisposed) _atlasTex.Dispose();
            if (_gearboxTex != null && !_gearboxTex.IsDisposed) _gearboxTex.Dispose();
            if (_trayTex != null && !_trayTex.IsDisposed) _trayTex.Dispose();
            if (_partsTex != null && !_partsTex.IsDisposed) _partsTex.Dispose();
            _atlasTex = null;
            _gearboxTex = null;
            _trayTex = null;
            _partsTex = null;
            _device = null;
        }

        private static void BakeGearboxHousing(Color[] data)
        {
            const int flange = 14;
            const int headerBot = 42;

            for (int y = 0; y < GearboxTexH; y++)
            {
                int row = y * GearboxTexW;
                float ny = (y / (float)GearboxTexH) - 0.5f;
                for (int x = 0; x < GearboxTexW; x++)
                {
                    float nx = (x / (float)GearboxTexW) - 0.5f;
                    float brush = (Hash2D(x / 6, y, 6101) - 0.5f) * 9f;
                    float fine = (Hash2D(x, y, 6311) - 0.5f) * 6f;
                    float coarse = (Hash2D(x / 3, y / 3, 6451) - 0.5f) * 5f;
                    int border = Math.Min(Math.Min(x, GearboxTexW - 1 - x), Math.Min(y, GearboxTexH - 1 - y));

                    float r, g, b;
                    if (border < flange)
                    {
                        // Flange externa usinada de aço fundido com chanfros nítidos.
                        float fLum = 44f + brush * 0.5f + fine * 0.6f;
                        if (border <= 1) fLum = 10f;
                        else if (border == 2 || border == 3) fLum = (x < GearboxTexW - y) ? 68f : 32f;
                        else if (border >= flange - 2) fLum = (y == GearboxTexH - flange || x == GearboxTexW - flange) ? 62f : 18f;

                        r = fLum * 0.93f;
                        g = fLum * 1.03f;
                        b = fLum * 1.00f;
                    }
                    else
                    {
                        // Cavidade interna rebaixada de ferro fundido escuro oleoso.
                        float oilPool = MathF.Sin(x * 0.022f + y * 0.015f) * MathF.Cos(y * 0.028f - x * 0.012f);
                        float sumpDark = Math.Clamp((y - (GearboxTexH * 0.62f)) / (GearboxTexH * 0.38f), 0f, 1f);
                        float vignette = 1f - Math.Clamp((nx * nx + ny * ny) * 0.72f, 0f, 0.32f);

                        float lum = (27f + brush * 0.55f + fine * 0.7f + coarse * 0.6f - Math.Max(0f, oilPool) * 4.5f - sumpDark * 5.5f) * vignette;

                        // Faixa superior de cabeçalho usinada para destacar MOTRIZ e CANHÃO.
                        if (y < headerBot)
                        {
                            lum *= 0.76f;
                            if (y == headerBot - 1) lum += 14f;
                            else if (y == headerBot - 2) lum -= 8f;
                        }

                        // Nervuras horizontais de reforço estrutural fundidas no fundo da carcaça.
                        if (Math.Abs(y - 74) <= 2 || Math.Abs(y - (GearboxTexH - 42)) <= 2)
                        {
                            bool isTopLip = (y == 72) || (y == GearboxTexH - 44);
                            bool isBotLip = (y == 76) || (y == GearboxTexH - 40);
                            lum += isTopLip ? 7f : (isBotLip ? -6f : 3.5f);
                        }

                        // Sombra projetada profunda vinda da parede superior e esquerda da flange.
                        int dTop = y - flange;
                        int dLeft = x - flange;
                        int dBot = (GearboxTexH - 1 - flange) - y;
                        int dRight = (GearboxTexW - 1 - flange) - x;
                        if (dTop < 14) lum *= MathHelper.Lerp(0.42f, 1f, dTop / 14f);
                        if (dLeft < 12) lum *= MathHelper.Lerp(0.48f, 1f, dLeft / 12f);
                        if (dBot < 6) lum += (6 - dBot) * 1.4f;
                        if (dRight < 5) lum += (5 - dRight) * 1.1f;

                        r = lum * 0.92f;
                        g = lum * 1.05f;
                        b = lum * 1.02f;
                    }

                    // 8 parafusos sextavados industriais na flange externa (4 cantos + 4 pontos médios).
                    DrawFlangeHexBolt(x, y, 7, 7, ref r, ref g, ref b, small: true);
                    DrawFlangeHexBolt(x, y, GearboxTexW - 8, 7, ref r, ref g, ref b, small: true);
                    DrawFlangeHexBolt(x, y, 7, GearboxTexH - 8, ref r, ref g, ref b, small: true);
                    DrawFlangeHexBolt(x, y, GearboxTexW - 8, GearboxTexH - 8, ref r, ref g, ref b, small: true);
                    DrawFlangeHexBolt(x, y, GearboxTexW / 2, 7, ref r, ref g, ref b, small: true);
                    DrawFlangeHexBolt(x, y, GearboxTexW / 2, GearboxTexH - 8, ref r, ref g, ref b, small: true);
                    DrawFlangeHexBolt(x, y, 7, GearboxTexH / 2, ref r, ref g, ref b, small: true);
                    DrawFlangeHexBolt(x, y, GearboxTexW - 8, GearboxTexH / 2, ref r, ref g, ref b, small: true);

                    data[row + x] = new Color(
                        (int)Math.Clamp(r, 0f, 255f),
                        (int)Math.Clamp(g, 0f, 255f),
                        (int)Math.Clamp(b, 0f, 255f),
                        255);
                }
            }
        }

        private static void DrawFlangeHexBolt(int x, int y, float bx, float by, ref float r, ref float g, ref float b, bool small = false)
        {
            float dx = x - bx;
            float dy = y - by;
            float maxR = small ? 5.2f : 8.2f;
            if (MathF.Abs(dx) > maxR + 1.5f || MathF.Abs(dy) > maxR + 1.5f) return;

            float d = MathF.Sqrt(dx * dx + dy * dy);
            if (d > maxR + 1.2f) return;

            float washerR = small ? 4.8f : 7.6f;
            float headR = small ? 3.5f : 5.6f;
            float socketR = small ? 1.5f : 2.5f;

            if (d <= washerR + 1.0f && d > headR)
            {
                // Arruela rebaixada escura.
                r *= 0.45f; g *= 0.45f; b *= 0.45f;
            }
            if (d <= headR)
            {
                float light = (-dx * 0.65f - dy * 0.75f) / Math.Max(1f, headR);
                float dome = MathF.Sqrt(Math.Max(0f, 1f - (d / headR) * (d / headR) * 0.55f));
                float lum = 54f + dome * 34f + light * 22f;
                if (d < socketR) lum *= 0.30f; // sextavado interno Allen
                else if (MathF.Abs(d - headR) < 0.9f) lum *= 0.55f;

                r = lum * 0.95f;
                g = lum * 1.02f;
                b = lum * 0.99f;
            }
        }

        private static void BakeSparePartsTray(Color[] data)
        {
            int slots = Math.Max(1, ModBalanceConfig.Minigames.TurretGears.LooseGearCount);
            float slotW = (TrayTexW - 12f) / slots;

            for (int y = 0; y < TrayTexH; y++)
            {
                int row = y * TrayTexW;
                for (int x = 0; x < TrayTexW; x++)
                {
                    int border = Math.Min(Math.Min(x, TrayTexW - 1 - x), Math.Min(y, TrayTexH - 1 - y));
                    float fine = (Hash2D(x, y, 7109) - 0.5f) * 6f;

                    float r, g, b;
                    if (border < 6)
                    {
                        float fLum = border <= 1 ? 10f : (border == 2 ? 62f : 42f + fine * 0.5f);
                        r = fLum * 0.93f;
                        g = fLum * 1.03f;
                        b = fLum * 1.00f;
                    }
                    else
                    {
                        float localX = x - 6f;
                        int slotIdx = Math.Clamp((int)(localX / slotW), 0, slots - 1);
                        float slotStart = slotIdx * slotW;
                        float inSlotX = localX - slotStart;
                        float distSep = Math.Min(inSlotX, slotW - inSlotX);

                        // Divisórias metálicas chanfradas entre os 6 compartimentos.
                        bool isDivider = (slotIdx > 0 && inSlotX < 3.5f) || (slotIdx < slots - 1 && (slotW - inSlotX) < 3.5f);
                        if (isDivider && y >= 8 && y <= TrayTexH - 9)
                        {
                            bool leftFace = (slotIdx > 0 && inSlotX < 1.8f);
                            float dLum = leftFace ? 22f : (distSep < 2.2f ? 52f : 38f);
                            r = dLum * 0.94f;
                            g = dLum * 1.03f;
                            b = dLum * 1.00f;
                        }
                        else
                        {
                            // Base emborrachada/oleosa antiderrapante no fundo de cada compartimento.
                            float knurl = (((x + y) & 3) == 0 || ((x - y + 1024) & 3) == 0) ? -2.2f : 1.0f;
                            float cx = slotStart + slotW * 0.5f;
                            float cy = TrayTexH * 0.5f;
                            float cd = MathF.Sqrt((localX - cx) * (localX - cx) + (y - cy) * (y - cy));
                            float pocketShade = Math.Clamp(1f - cd / (slotW * 0.85f), 0f, 1f);

                            float lum = 20f + fine * 0.55f + knurl - pocketShade * 3.5f;

                            // Sombra interna da borda superior e esquerda da bandeja.
                            int dTop = y - 6;
                            int dLeft = x - 6;
                            if (dTop < 10) lum *= MathHelper.Lerp(0.45f, 1f, dTop / 10f);
                            if (dLeft < 8) lum *= MathHelper.Lerp(0.55f, 1f, dLeft / 8f);
                            if (y > TrayTexH - 10) lum += (10 - (TrayTexH - y)) * 1.1f;

                            // Sombra projetada da divisória à esquerda do compartimento.
                            if (slotIdx > 0 && inSlotX >= 3.5f && inSlotX < 10f)
                            {
                                lum *= MathHelper.Lerp(0.58f, 1f, (inSlotX - 3.5f) / 6.5f);
                            }

                            r = lum * 0.92f;
                            g = lum * 1.04f;
                            b = lum * 1.02f;
                        }
                    }

                    data[row + x] = new Color(
                        (int)Math.Clamp(r, 0f, 255f),
                        (int)Math.Clamp(g, 0f, 255f),
                        (int)Math.Clamp(b, 0f, 255f),
                        255);
                }
            }
        }

        private static void BakeBearingBoss(Color[] data, int ox)
        {
            // Mancal circular rebaixado com anel aparafusado (64×64) desenhado no fundo da carcaça sob cada eixo.
            const float c = 31.5f;
            for (int y = 0; y < 64; y++)
            {
                int row = y * PartsTexW + ox;
                float dy = y - c;
                for (int x = 0; x < 64; x++)
                {
                    float dx = x - c;
                    float r = MathF.Sqrt(dx * dx + dy * dy);
                    float edge = Math.Clamp((28.5f - r) * 1.4f + 0.5f, 0f, 1f);
                    if (edge <= 0.01f)
                    {
                        data[row + x] = Color.Transparent;
                        continue;
                    }

                    float light = (-dx * 0.62f - dy * 0.78f) / 28.5f;
                    float grit = (Hash2D(x, y, 8111) - 0.5f) * 8f;
                    float lum;

                    if (r < 12.5f)
                    {
                        // Poço escuro lubrificado do rolamento.
                        lum = 12f + (r / 12.5f) * 6f;
                    }
                    else if (r < 18.0f)
                    {
                        // Anel interno usinado do rolamento.
                        lum = 36f + light * 18f + grit * 0.6f;
                        if (MathF.Abs(r - 12.5f) < 1.2f || MathF.Abs(r - 18.0f) < 1.1f) lum *= 0.55f;
                    }
                    else
                    {
                        // Colar externo do mancal fundido com 4 parafusos pequenos.
                        lum = 48f + light * 22f + grit * 0.7f;
                        if (r > 26.8f) lum *= 0.48f;
                        float ang = MathF.Atan2(dy, dx);
                        if (MathF.Abs(r - 22.8f) < 2.2f)
                        {
                            float p = ((ang + MathF.PI) * 4f) / MathHelper.TwoPi;
                            if (MathF.Abs((p - MathF.Floor(p)) - 0.5f) < 0.13f) lum += 20f;
                        }
                    }

                    data[row + x] = new Color(
                        (int)Math.Clamp(lum * 0.94f, 0f, 255f),
                        (int)Math.Clamp(lum * 1.04f, 0f, 255f),
                        (int)Math.Clamp(lum * 1.01f, 0f, 255f),
                        (int)Math.Clamp(edge * 255f, 0f, 255f));
                }
            }
        }

        private static void BakeEmptyShaft(Color[] data, int ox)
        {
            // Eixo de aço estriado 3D projetado p/ fora do mancal + bucha de bronze + rasgo de chaveta (64×64).
            const float c = 31.5f;
            for (int y = 0; y < 64; y++)
            {
                int row = y * PartsTexW + ox;
                float dy = y - c;
                for (int x = 0; x < 64; x++)
                {
                    float dx = x - c;
                    float r = MathF.Sqrt(dx * dx + dy * dy);
                    float edge = Math.Clamp((21.5f - r) * 1.4f + 0.5f, 0f, 1f);
                    if (edge <= 0.01f)
                    {
                        data[row + x] = Color.Transparent;
                        continue;
                    }

                    float light = (-dx * 0.64f - dy * 0.76f) / 21.5f;
                    float grit = (Hash2D(x, y, 8221) - 0.5f) * 8f;
                    float rf, gf, bf;

                    if (r > 15.8f)
                    {
                        // Bucha de bronze/latão ao redor da base do eixo.
                        float lum = 104f + light * 38f + grit;
                        if (r > 20.0f || r < 17.0f) lum *= 0.56f;
                        rf = lum * 1.16f;
                        gf = lum * 0.94f;
                        bf = lum * 0.54f;
                    }
                    else
                    {
                        // Ponta torneada de aço do eixo com chanfro superior e rasgo de chaveta no topo (12h).
                        float dome = MathF.Sqrt(Math.Max(0f, 1f - (r / 15.8f) * (r / 15.8f) * 0.35f));
                        float lum = 102f + dome * 34f + light * 40f + grit;

                        // Chanfro metálico brilhante perto da borda do pino.
                        if (r > 12.6f && r <= 15.2f) lum += 16f * Math.Max(-0.5f, light);
                        else if (r > 15.2f) lum *= 0.45f;

                        // Furo cônico central de usinagem (ponto de torno).
                        if (r < 3.6f) lum *= 0.34f;

                        // Chaveta metálica saliente/rasgo no topo (12h) para travar a engrenagem.
                        if (dy < -6.5f && MathF.Abs(dx) < 3.4f && r < 14.8f)
                        {
                            lum = 32f + Math.Max(0f, -dx) * 8f;
                        }

                        rf = lum * 0.96f;
                        gf = lum * 1.02f;
                        bf = lum * 1.00f;
                    }

                    data[row + x] = new Color(
                        (int)Math.Clamp(rf, 0f, 255f),
                        (int)Math.Clamp(gf, 0f, 255f),
                        (int)Math.Clamp(bf, 0f, 255f),
                        (int)Math.Clamp(edge * 255f, 0f, 255f));
                }
            }
        }

        private static void BakeShaftLockNut(Color[] data, int ox)
        {
            // Porca sextavada + ponta do eixo travado com cupilha (64×64) — gira junto com a engrenagem montada!
            const float c = 31.5f;
            for (int y = 0; y < 64; y++)
            {
                int row = y * PartsTexW + ox;
                float dy = y - c;
                for (int x = 0; x < 64; x++)
                {
                    float dx = x - c;
                    float r = MathF.Sqrt(dx * dx + dy * dy);
                    float ang = MathF.Atan2(dy, dx);

                    // Raio hexagonal regular (6 lados planos).
                    float sector = MathF.PI / 3f;
                    float localA = ((ang + MathF.PI) % sector) - sector * 0.5f;
                    float hexR = 14.5f / MathF.Cos(localA);
                    float edge = Math.Clamp((hexR - r) * 1.4f + 0.5f, 0f, 1f);
                    if (edge <= 0.01f)
                    {
                        data[row + x] = Color.Transparent;
                        continue;
                    }

                    float light = (-dx * 0.64f - dy * 0.76f) / 16f;
                    float grit = (Hash2D(x, y, 8331) - 0.5f) * 8f;
                    float lum = 104f + light * 38f + grit;

                    if (hexR - r < 1.6f) lum *= 0.52f;
                    if (r < 9.2f)
                    {
                        // Ponta cilíndrica central do eixo sobressaindo da porca + fenda de contrapino.
                        lum = 86f + light * 32f + grit;
                        if (MathF.Abs(r - 9.2f) < 1.1f) lum *= 0.45f;
                        if (MathF.Abs(dy) < 1.6f && MathF.Abs(dx) < 6.8f) lum *= 0.35f;
                    }

                    data[row + x] = new Color(
                        (int)Math.Clamp(lum * 0.96f, 0f, 255f),
                        (int)Math.Clamp(lum * 1.02f, 0f, 255f),
                        (int)Math.Clamp(lum * 1.00f, 0f, 255f),
                        (int)Math.Clamp(edge * 255f, 0f, 255f));
                }
            }
        }

        private static void BakeSoftHalo(Color[] data, int ox)
        {
            const float c = 31.5f;
            for (int y = 0; y < 64; y++)
            {
                int row = y * PartsTexW + ox;
                float dy = (y - c) / c;
                for (int x = 0; x < 64; x++)
                {
                    float dx = (x - c) / c;
                    float a = Math.Clamp(1f - (dx * dx + dy * dy), 0f, 1f);
                    data[row + x] = new Color(255, 255, 255, (int)(a * a * 255f));
                }
            }
        }

        private static void BakeSpurGear(Color[] data, int ox, int teeth, float pitchR, int seed)
        {
            // Engrenagem cilíndrica naval de alta resolução (256×256) com:
            // - Dentes evolventes suavemente afilados e arredondados na raiz (anti-aliasing 3×3 nas bordas!)
            // - Raios de espessura constante com janelas arredondadas (ou furos de alívio na pinhão 8T)
            // - Cubo central elevado com parafusos, bucha de bronze interna e rasgo de chaveta
            // - Brilho metálico radial anisotrópico + graxa escura acumulada nas raízes dos dentes!
            const float cx = 127.5f;
            const float cy = 127.5f;
            const float addendum = 10.2f;
            const float dedendum = 12.2f;
            float outerR = pitchR + addendum;
            float rootR = Math.Max(22f, pitchR - dedendum);
            float hubR = Math.Clamp(rootR * 0.42f, 18.5f, 33.0f);
            const float boreR = 11.2f;
            int spokeCount = teeth >= 17 ? 6 : (teeth >= 14 ? 5 : 4);
            bool hasSpokeWindows = rootR >= 48f;
            float webIn = hubR + 8.5f;
            float webOut = rootR - 11.5f;

            for (int y = 0; y < TileSize; y++)
            {
                int row = y * AtlasW + ox;
                float dy0 = y - cy;
                for (int x = 0; x < TileSize; x++)
                {
                    float dx0 = x - cx;
                    float r0 = MathF.Sqrt(dx0 * dx0 + dy0 * dy0);
                    if (r0 > outerR + 2.5f)
                    {
                        data[row + x] = Color.Transparent;
                        continue;
                    }

                    // Avalia cobertura por subpixel 3×3 (anti-aliasing nítido em dentes, raios, furos e chaveta).
                    int hits = 0;
                    for (int sy = -1; sy <= 1; sy++)
                    {
                        float sdy = dy0 + sy * 0.333f;
                        for (int sx = -1; sx <= 1; sx++)
                        {
                            float sdx = dx0 + sx * 0.333f;
                            if (IsPointInsideGear(sdx, sdy, teeth, rootR, outerR, boreR, hubR, webIn, webOut, spokeCount, hasSpokeWindows))
                            {
                                hits++;
                            }
                        }
                    }

                    if (hits == 0)
                    {
                        data[row + x] = Color.Transparent;
                        continue;
                    }

                    float alpha = hits / 9f;
                    float ang = MathF.Atan2(dy0, dx0);
                    if (ang < 0f) ang += MathHelper.TwoPi;

                    // Iluminação direcional industrial (topo-esquerda) + brilho metálico radial anisotrópico.
                    float light = (-dx0 * 0.62f - dy0 * 0.78f) / Math.Max(1f, outerR);
                    float aniso = MathF.Cos(ang * 2f + 0.85f) * 9.5f;
                    float lathe = MathF.Sin(r0 * 0.58f) * 3.8f;
                    float grit = (Hash2D(x, y, seed) - 0.5f) * 11f;
                    float smudge = (Hash2D(x / 5, y / 5, seed + 221) - 0.5f) * 12f;

                    float lum = 114f + light * 38f + aniso + lathe + grit + smudge * 0.55f;
                    float rust = 0f;
                    float grease = 0f;
                    bool isBronzeBushing = false;

                    if (r0 >= rootR - 1.5f)
                    {
                        // Região dos dentes usinados: pontas polidas, raízes com graxa escura acumulada!
                        float toothT = Math.Clamp((r0 - rootR) / (outerR - rootR), 0f, 1f);
                        lum += MathHelper.Lerp(-18f, 24f, toothT);
                        if (toothT < 0.32f)
                        {
                            grease = (1f - toothT / 0.32f) * 0.58f;
                        }
                        if (r0 > outerR - 2.4f)
                        {
                            // Chanfro brilhante na ponta do dente.
                            lum += 14f * Math.Max(-0.4f, light);
                        }
                    }
                    else if (r0 > webOut - 1.5f && hasSpokeWindows)
                    {
                        // Aro externo espesso com degrau chanfrado para a alma rebaixada.
                        lum += 14f;
                        if (r0 < webOut + 2.6f) lum += light * 22f - 14f;
                    }
                    else if (r0 <= hubR + 2.5f)
                    {
                        // Cubo central torneado elevado + bucha interna de bronze + parafusos do cubo.
                        if (r0 < boreR + 4.4f)
                        {
                            isBronzeBushing = true;
                            lum = 122f + light * 40f + grit * 0.8f;
                            if (r0 < boreR + 1.4f || r0 > boreR + 3.4f) lum *= 0.62f;
                        }
                        else
                        {
                            lum += 18f;
                            if (MathF.Abs(r0 - hubR) < 2.2f) lum += light * 24f - 22f;

                            // 4 ou 6 parafusos/pinos usinados no anel do cubo central (11T, 14T e 17T).
                            if (hubR >= 21f)
                            {
                                int hubBolts = teeth >= 14 ? 6 : 4;
                                float boltRingR = (boreR + 4.5f + hubR) * 0.50f;
                                float bStep = MathHelper.TwoPi / hubBolts;
                                float bIdx = MathF.Round(ang / bStep);
                                float bAng = bIdx * bStep;
                                float bx = MathF.Cos(bAng) * boltRingR;
                                float by = MathF.Sin(bAng) * boltRingR;
                                float bd = MathF.Sqrt((dx0 - bx) * (dx0 - bx) + (dy0 - by) * (dy0 - by));
                                if (bd < 3.4f)
                                {
                                    if (bd > 2.2f) lum *= 0.45f;
                                    else lum = 136f + ((-dx0 + bx) * 0.6f + (-dy0 + by) * 0.8f) * 12f;
                                }
                            }
                        }
                    }
                    else
                    {
                        // Alma interna rebaixada / raios estruturais (ligeiramente mais escura + marcas sutis de uso).
                        lum -= 14f;
                        float wear = Hash2D(x / 6, y / 6, seed + 519);
                        if (wear > 0.72f) rust = (wear - 0.72f) * 1.1f;

                        // Chanfro metálico nas bordas internas das janelas de alívio.
                        if (hasSpokeWindows)
                        {
                            float sector = MathHelper.TwoPi / spokeCount;
                            float relA = ang - MathF.Round(ang / sector) * sector;
                            float perp = MathF.Abs(r0 * MathF.Sin(relA));
                            if (perp > 5.0f && perp < 8.8f)
                            {
                                lum += 10f + light * 14f;
                            }
                        }
                    }

                    // Contorno chanfrado escuro bem fino nas bordas parcialmente cobertas para nitidez crisp.
                    if (hits < 8 && hits > 0)
                    {
                        lum *= 0.72f;
                    }

                    float rf, gf, bf;
                    if (isBronzeBushing)
                    {
                        rf = lum * 1.18f;
                        gf = lum * 0.94f;
                        bf = lum * 0.50f;
                    }
                    else
                    {
                        float oilMul = 1f - grease * 0.45f;
                        rf = (lum * 0.96f + rust * 34f) * oilMul;
                        gf = (lum * 1.02f + rust * 12f) * oilMul;
                        bf = (lum * 1.00f - rust * 14f) * oilMul;
                    }

                    data[row + x] = new Color(
                        (int)Math.Clamp(rf, 12f, 244f),
                        (int)Math.Clamp(gf, 14f, 244f),
                        (int)Math.Clamp(bf, 14f, 242f),
                        (int)Math.Clamp(alpha * 255f, 0f, 255f));
                }
            }
        }

        private static bool IsPointInsideGear(
            float dx,
            float dy,
            int teeth,
            float rootR,
            float outerR,
            float boreR,
            float hubR,
            float webIn,
            float webOut,
            int spokeCount,
            bool hasSpokeWindows)
        {
            float r = MathF.Sqrt(dx * dx + dy * dy);
            if (r > outerR) return false;

            // Furo central + rasgo de chaveta superior (12h).
            if (r < boreR) return false;
            if (dy < 0f && MathF.Abs(dx) < 3.8f && r < boreR + 5.0f) return false;

            float ang = MathF.Atan2(dy, dx);
            if (ang < 0f) ang += MathHelper.TwoPi;

            // Perfil evolvente afilado dos dentes com filete arredondado na raiz.
            if (r > rootR)
            {
                float rNorm = Math.Clamp((r - rootR) / (outerR - rootR), 0f, 1f);
                float toothPhase = (ang * teeth) / MathHelper.TwoPi;
                float frac = toothPhase - MathF.Floor(toothPhase);
                float distFromToothCenter = MathF.Abs(frac - 0.5f); // 0 no centro do dente, 0.5 no fundo do vale

                float halfWidth = MathHelper.Lerp(0.295f, 0.162f, rNorm);
                if (rNorm < 0.22f)
                {
                    float f = 1f - (rNorm / 0.22f);
                    halfWidth += f * f * 0.095f; // filete de resistência na raiz do dente
                }

                if (distFromToothCenter > halfWidth) return false;
            }

            // Janelas de alívio com raios de largura física constante e cantos arredondados (11T, 14T, 17T).
            if (hasSpokeWindows && r > webIn && r < webOut)
            {
                const float spokeHalfW = 6.8f;
                const float cornerR = 5.5f;
                float sector = MathHelper.TwoPi / spokeCount;
                float relA = ang - MathF.Round(ang / sector) * sector;
                float dSpoke = MathF.Abs(r * MathF.Sin(relA)) - spokeHalfW;
                float dIn = r - webIn;
                float dOut = webOut - r;
                float dRad = Math.Min(dIn, dOut);

                if (dSpoke > 0f && dRad > 0f)
                {
                    if (dSpoke >= cornerR || dRad >= cornerR) return false;
                    float cx = cornerR - dSpoke;
                    float cy = cornerR - dRad;
                    if (cx * cx + cy * cy < cornerR * cornerR) return false;
                }
            }
            else if (!hasSpokeWindows && r > hubR + 2f && r < rootR - 2f)
            {
                // Pinhão 8T: 4 furos circulares usinados de alívio ao redor do cubo.
                float holeRingR = (hubR + rootR) * 0.51f;
                float hStep = MathHelper.TwoPi * 0.25f;
                float hAng = MathF.Round(ang / hStep) * hStep;
                float hx = MathF.Cos(hAng) * holeRingR;
                float hy = MathF.Sin(hAng) * holeRingR;
                float hdSq = (dx - hx) * (dx - hx) + (dy - hy) * (dy - hy);
                if (hdSq < 4.5f * 4.5f) return false;
            }

            return true;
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
