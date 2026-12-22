#if CLIENT
using System;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using RepairTasksEvolved.Client.UI;

namespace RepairTasksEvolved.Client.Minigames.Implementations.OxygenGenerator
{
    public sealed partial class O2SealLeaksMinigame
    {
        private static void EnsureProceduralAtlas(GraphicsDevice gd)
        {
            if (gd == null || gd.IsDisposed) return;
            if (_texDevice == gd && _atlasTex != null && !_atlasTex.IsDisposed && _grimeRingTex != null && !_grimeRingTex.IsDisposed) return;

            if (_atlasTex != null && !_atlasTex.IsDisposed) _atlasTex.Dispose();
            if (_grimeRingTex != null && !_grimeRingTex.IsDisposed) _grimeRingTex.Dispose();
            _texDevice = gd;

            var tex = new Texture2D(gd, AtlasSize, AtlasSize, false, SurfaceFormat.Color);
            var data = new Color[AtlasSize * AtlasSize];

            // 1. Disco suave em (0, 0, 256, 256), raio efetivo 122px.
            for (int y = 0; y < 256; y++)
            {
                float dy = y + 0.5f - 128f;
                int row = y * AtlasSize;
                for (int x = 0; x < 256; x++)
                {
                    float dx = x + 0.5f - 128f;
                    float dist = MathF.Sqrt(dx * dx + dy * dy);
                    byte ab = (byte)(Math.Clamp((123.0f - dist) / 2.0f, 0f, 1f) * 255f);
                    data[row + x] = new Color(ab, ab, ab, ab);
                }
            }

            // 2. Flange metálico usinado/desgastado nítido em (256, 0, 256, 256).
            BakeWeatheredFlange(data, 256, 0, 256);

            // 3. Mostrador Bourdon de ferro fundido escuro estilo Barotrauma em (512, 0, 256, 256).
            BakeWeatheredGaugeFace(data, 512, 0, 256);

            // 4. Anel gaxeta PTFE espiralado 3D em (768, 0, 256, 256).
            BakePtfeGasket(data, 768, 0, 256);

            // 5. Anel fino (0, 256) e anel grosso (256, 256).
            BakeRingRegion(data, 0, 256, 256, 0.455f, 0.018f);
            BakeRingRegion(data, 256, 256, 256, 0.406f, 0.056f);

            // 6. Sextavado 3D sólido (512, 256, 128, 128) e arruela de pressão (640, 256, 128, 128).
            BakeHexBolt(data, 512, 256, 128);
            BakeWasher(data, 640, 256, 128);

            // 7. Manopla metálica vermelha 3D da válvula de esfera em (768, 256, 256, 128).
            BakeValveLever(data, 768, 256, 256, 128);

            // 8. Bloco sólido branco 16×16 em (512..527, 384..399) -> SrcPixel no centro (520, 392).
            for (int y = 384; y < 400; y++)
            {
                int row = y * AtlasSize;
                for (int x = 512; x < 528; x++)
                {
                    data[row + x] = Color.White;
                }
            }

            // 9. Lascas irregulares pequenas para partículas ao raspar em (0..384, 512, 128, 128).
            for (int v = 0; v < 4; v++)
            {
                BakeFlakeParticle(data, v * 128, 512, 128, seed: 1301 + v * 317);
            }

            tex.SetData(data);
            _atlasTex = tex;

            // 10. Texturas contínuas de anel inteiro (192×192) para junta velha e filme de óleo (zero repetição!).
            BakeContinuousGrimeRings();
            _grimeRingTex = new Texture2D(gd, GrimeTexSize, GrimeTexSize, false, SurfaceFormat.Color);
            _grimeWorkBuf = new Color[GrimeTexSize * GrimeTexSize];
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

        private static void BakeContinuousGrimeRings()
        {
            int total = GrimeTexSize * GrimeTexSize;
            _baseCrustRing = new Color[total];
            _baseOilRing = new Color[total];
            _grimeErodeNoise = new byte[total];
            _grimeSectorIdx = new byte[total];
            _grimeSectorBlend = new byte[total];

            float half = GrimeTexSize * 0.5f;
            float maxR = half - 2f; // corresponde a _flangeRadius na tela
            int activeCount = 0;

            // Passo 1: assa anel contínuo de junta velha plana/seca (grafite + oxidação fina nas bordas)
            // e anel contínuo de película viscosa translúcida de óleo industrial.
            for (int y = 0; y < GrimeTexSize; y++)
            {
                float dy = y + 0.5f - half;
                int row = y * GrimeTexSize;
                for (int x = 0; x < GrimeTexSize; x++)
                {
                    float dx = x + 0.5f - half;
                    float dist = MathF.Sqrt(dx * dx + dy * dy);
                    float rn = dist / maxR;
                    int idx = row + x;

                    if (rn < 0.36f || rn > 0.585f)
                    {
                        _baseCrustRing[idx] = Color.Transparent;
                        _baseOilRing[idx] = Color.Transparent;
                        continue;
                    }

                    // Mapeamento angular contínuo para os 12 setores (mesmo ângulo de ChunkCos/ChunkSin).
                    float ang = MathF.Atan2(dy, dx) + MathHelper.PiOver2;
                    if (ang < 0f) ang += MathHelper.TwoPi;
                    float sectorF = (ang / MathHelper.TwoPi) * ChunkCount;
                    int s0 = ((int)MathF.Floor(sectorF)) % ChunkCount;
                    float frac = sectorF - MathF.Floor(sectorF);
                    _grimeSectorIdx[idx] = (byte)s0;
                    _grimeSectorBlend[idx] = (byte)Math.Clamp(frac * 255f, 0f, 255f);

                    float nLow = Fbm2D(x * 0.085f, y * 0.085f, 1741);
                    float nHigh = Fbm2D(x * 0.24f, y * 0.24f, 1877);
                    float grit = (Hash2D(x, y, 1933) - 0.5f);

                    // Limiar orgânico de erosão (0..255): garante descascamento irregular sem linhas de corte retas.
                    float erodeVal = Math.Clamp(nLow * 0.65f + nHigh * 0.28f + grit * 0.14f + 0.04f, 0.02f, 0.98f);
                    _grimeErodeNoise[idx] = (byte)(erodeVal * 255f);

                    bool anyActive = false;

                    // --- A. JUNTA VELHA PLANA / FIBRA GRAFITADA RESSECADA (estritamente dentro do canal 0.392..0.512) ---
                    float edgeWarp = (nLow - 0.5f) * 0.020f + (nHigh - 0.5f) * 0.010f;
                    float rIn = 0.392f + edgeWarp;
                    float rOut = 0.512f + edgeWarp * 0.9f;
                    if (rn >= rIn - 0.010f && rn <= rOut + 0.010f)
                    {
                        float aIn = Math.Clamp((rn - (rIn - 0.008f)) / 0.012f, 0f, 1f);
                        float aOut = Math.Clamp(((rOut + 0.008f) - rn) / 0.012f, 0f, 1f);
                        float mask = aIn * aOut;

                        // Micro-fissuras radiais secas cortando a fibra da junta velha.
                        float crackSignal = MathF.Abs(MathF.Sin((ang * 11f + nLow * 3.8f) * 1.0f));
                        float crack = crackSignal < 0.055f && nHigh > 0.42f ? (1f - crackSignal / 0.055f) : 0f;

                        // Cor industrial realista: fibra/grafite seco cinza-escuro + resíduos finos de oxidação nas bordas.
                        var fiberDark = new Vector3(44f, 44f, 41f);
                        var fiberDry = new Vector3(76f, 70f, 60f);
                        var rustRim = new Vector3(116f, 72f, 44f);

                        float uRad = Math.Clamp((rn - rIn) / Math.Max(0.01f, rOut - rIn), 0f, 1f);
                        float nearWall = 1f - MathF.Sin(uRad * MathF.PI); // maior junto às paredes metálicas do canal
                        Vector3 c = Vector3.Lerp(fiberDark, fiberDry, Math.Clamp(nHigh * 1.15f + grit * 0.2f, 0f, 1f));
                        float rustFactor = Math.Clamp((nLow - 0.48f) * 2.0f, 0f, 0.72f) * (0.35f + 0.65f * nearWall);
                        c = Vector3.Lerp(c, rustRim, rustFactor);

                        // Textura seca fibrosa + sombra nas fissuras (sem volume inchado).
                        c *= (0.86f + grit * 0.28f) * (1f - crack * 0.72f);
                        float finalA = mask * (1f - crack * 0.45f) * 0.94f;
                        if (finalA > 0.02f)
                        {
                            byte ab = (byte)(finalA * 255f);
                            _baseCrustRing[idx] = new Color(
                                (byte)Math.Clamp(c.X * finalA, 0f, 255f),
                                (byte)Math.Clamp(c.Y * finalA, 0f, 255f),
                                (byte)Math.Clamp(c.Z * finalA, 0f, 255f),
                                ab);
                            anyActive = true;
                        }
                    }

                    // --- B. PELÍCULA CONTÍNUA DE ÓLEO/GRAXA INDUSTRIAL COM ALTO CONTRASTE (escorrido orgânico 0.382..0.558) ---
                    float oilWarp = (Fbm2D(x * 0.065f + 9.4f, y * 0.065f - 3.1f, 2411) - 0.5f) * 0.068f;
                    float oilIn = 0.384f + oilWarp * 0.35f;
                    float oilOut = 0.538f + oilWarp;
                    if (rn >= oilIn - 0.012f && rn <= oilOut + 0.016f)
                    {
                        float oIn = Math.Clamp((rn - (oilIn - 0.010f)) / 0.014f, 0f, 1f);
                        float oOut = Math.Clamp(((oilOut + 0.012f) - rn) / 0.022f, 0f, 1f);
                        float pool = oIn * oOut;
                        float thickness = Math.Clamp(pool * (0.72f + 0.48f * nLow), 0f, 1f);

                        if (thickness > 0.04f)
                        {
                            // Óleo hidráulico/compressor âmbar-dourado oxidado: contraste nítido sobre o canal escuro e aço escovado.
                            var oilDeep = new Vector3(84f, 64f, 26f);
                            var oilAmber = new Vector3(154f, 118f, 46f);
                            var oilRimLit = new Vector3(198f, 168f, 88f);
                            Vector3 oc = Vector3.Lerp(oilAmber, oilDeep, thickness * 0.58f);

                            // Menisco luminoso suave na borda da poça onde o óleo molha o metal.
                            float meniscus = MathF.Sin(Math.Clamp(pool, 0f, 1f) * MathF.PI) * (1f - thickness * 0.45f);
                            oc = Vector3.Lerp(oc, oilRimLit, meniscus * 0.42f);

                            // Brilho especular molhado + iridescência fina (ciano/violeta) sob luz fria do submarino.
                            float dirLight = (-dx - dy) / (maxR * 1.414f);
                            float glossWave = MathF.Sin(dist * 0.48f + nLow * 5.2f + ang * 2.0f);
                            float wetSpec = MathF.Pow(Math.Clamp(0.5f + 0.5f * glossWave, 0f, 1f), 3.4f) * Math.Clamp(0.55f + dirLight * 0.65f, 0.22f, 1.0f);
                            Vector3 iridTint = nHigh > 0.50f ? new Vector3(132f, 198f, 192f) : new Vector3(178f, 134f, 166f);
                            oc = Vector3.Lerp(oc, iridTint, wetSpec * 0.48f);
                            oc += new Vector3(155f, 168f, 152f) * MathF.Pow(wetSpec, 2.0f) * 0.62f;

                            float oa = Math.Clamp(0.54f + thickness * 0.40f + wetSpec * 0.16f, 0f, 0.94f) * Math.Clamp(pool * 2.4f, 0f, 1f);
                            byte ab = (byte)(oa * 255f);
                            _baseOilRing[idx] = new Color(
                                (byte)Math.Clamp(oc.X * oa, 0f, 255f),
                                (byte)Math.Clamp(oc.Y * oa, 0f, 255f),
                                (byte)Math.Clamp(oc.Z * oa, 0f, 255f),
                                ab);
                            anyActive = true;
                        }
                    }

                    if (anyActive) activeCount++;
                }
            }

            // Índice compacto só dos pixels do anel (~18% da textura), acelerando em 5× o RebuildGrimeRingTexture.
            _grimeActivePixels = new int[activeCount];
            int write = 0;
            for (int i = 0; i < total; i++)
            {
                if (_baseCrustRing[i].A > 0 || _baseOilRing[i].A > 0)
                {
                    _grimeActivePixels[write++] = i;
                }
            }
        }

        private void RebuildGrimeRingTextureIfNeeded()
        {
            if (_stage > 1 || _grimeRingTex == null || _grimeRingTex.IsDisposed || _grimeWorkBuf == null || _grimeActivePixels == null)
            {
                return;
            }

            if (!_grimeRingDirty && _grimeRingBuiltStage == _stage) return;
            _grimeRingDirty = false;
            _grimeRingBuiltStage = _stage;

            Array.Clear(_grimeWorkBuf, 0, _grimeWorkBuf.Length);

            bool isCrust = _stage == 0;
            Color[] srcRing = isCrust ? _baseCrustRing : _baseOilRing;
            float[] amounts = isCrust ? _crustAmount : _oilAmount;
            int[] active = _grimeActivePixels;

            for (int k = 0; k < active.Length; k++)
            {
                int idx = active[k];
                Color src = srcRing[idx];
                if (src.A == 0) continue;

                int s0 = _grimeSectorIdx[idx];
                int s1 = (s0 + 1) % ChunkCount;
                float blend = _grimeSectorBlend[idx] * (1f / 255f);
                float rem = amounts[s0] + (amounts[s1] - amounts[s0]) * blend;
                if (rem <= 0.005f) continue;

                float threshold = _grimeErodeNoise[idx] * (1f / 255f);
                if (isCrust)
                {
                    // Erosão por lascamento nítido: quando rem cai abaixo do ruído do pixel, a crosta destaca.
                    float edge = (rem * 1.18f - threshold) * 5.2f;
                    if (edge <= 0f) continue;
                    float vis = Math.Clamp(edge, 0f, 1f);
                    if (vis >= 0.99f)
                    {
                        _grimeWorkBuf[idx] = src;
                    }
                    else
                    {
                        _grimeWorkBuf[idx] = new Color(
                            (byte)(src.R * vis),
                            (byte)(src.G * vis),
                            (byte)(src.B * vis),
                            (byte)(src.A * vis));
                    }
                }
                else
                {
                    // Dissolução orgânica do filme de óleo mantendo contraste claro até limpar totalmente.
                    float dissolve = Math.Clamp((rem * 1.24f - threshold * 0.68f) * 2.8f, 0f, 1f);
                    if (dissolve <= 0.01f) continue;
                    float vis = dissolve * Math.Clamp(0.58f + rem * 0.42f, 0f, 1f);
                    _grimeWorkBuf[idx] = new Color(
                        (byte)(src.R * vis),
                        (byte)(src.G * vis),
                        (byte)(src.B * vis),
                        (byte)(src.A * vis));
                }
            }

            _grimeRingTex.SetData(_grimeWorkBuf);
        }

        private static void BakeWeatheredFlange(Color[] data, int ox, int oy, int size)
        {
            const float maxR = 122f;
            float half = size * 0.5f;

            for (int y = 0; y < size; y++)
            {
                float dy = y + 0.5f - half;
                int row = (oy + y) * AtlasSize + ox;
                for (int x = 0; x < size; x++)
                {
                    float dx = x + 0.5f - half;
                    float dist = MathF.Sqrt(dx * dx + dy * dy);
                    float alpha = Math.Clamp((maxR + 1.0f - dist) / 1.8f, 0f, 1f);
                    if (alpha <= 0.001f)
                    {
                        data[row + x] = Color.Transparent;
                        continue;
                    }

                    float rn = dist / maxR;
                    float dirLight = (-dx - dy) / (maxR * 1.414f);
                    // Grão metálico fino de alta frequência (sem manchas nuvens borradas).
                    float lathe = MathF.Sin(dist * 2.4f) * 0.028f + MathF.Sin(dist * 5.8f) * 0.015f;
                    float microWear = Fbm2D(x * 0.14f, y * 0.14f, 701);
                    float fineGrit = (Hash2D(x, y, 733) - 0.5f) * 0.085f;

                    Vector3 col;
                    if (rn < 0.355f)
                    {
                        // Câmara interna profunda com parede sombreada.
                        float depth = Math.Clamp(rn / 0.355f, 0f, 1f);
                        float cavityLight = Math.Clamp(0.55f - dirLight * 0.35f, 0.20f, 1f);
                        col = Vector3.Lerp(new Vector3(8f, 11f, 12f), new Vector3(22f, 27f, 28f), depth * 0.65f * cavityLight);
                        if (rn > 0.32f) col *= 0.68f;
                    }
                    else if (rn < 0.390f)
                    {
                        // Colar interno metálico nítido.
                        float u = (rn - 0.355f) / 0.035f;
                        float ridge = MathF.Sin(u * MathF.PI);
                        col = new Vector3(74f, 82f, 80f) * (0.58f + dirLight * 0.30f + ridge * 0.24f + fineGrit);
                    }
                    else if (rn < 0.515f)
                    {
                        // Canal usinado de vedação (aço escuro escovado com paredes chanfradas nítidas).
                        float u = (rn - 0.390f) / 0.125f;
                        float wallShadow = Math.Min(Math.Clamp(u / 0.14f, 0f, 1f), Math.Clamp((1f - u) / 0.14f, 0f, 1f));
                        float grooveMarks = MathF.Sin(dist * 3.8f) * 4.0f + fineGrit * 36f;
                        col = new Vector3(26f, 30f, 31f) * (0.52f + 0.48f * wallShadow) + new Vector3(grooveMarks);
                        if (u < 0.08f && dirLight < 0f) col += new Vector3(18f, 20f, 19f) * (-dirLight);
                        if (u > 0.92f && dirLight > 0f) col += new Vector3(20f, 22f, 21f) * dirLight;
                    }
                    else
                    {
                        // Face principal de aço submarino industrial escuro (paleta Barotrauma vanilla).
                        var steelDark = new Vector3(48f, 55f, 54f);
                        var steelMid = new Vector3(68f, 76f, 74f);
                        var rustSpec = new Vector3(96f, 58f, 38f);

                        col = Vector3.Lerp(steelDark, steelMid, Math.Clamp(0.45f + microWear * 0.55f, 0f, 1f));
                        // Pontos finos de ferrugem concentrados perto das bordas/degrau.
                        float rustMask = Math.Clamp((microWear - 0.64f) * 2.8f, 0f, 0.52f) * Math.Clamp((rn - 0.72f) * 3.5f, 0.18f, 1f);
                        col = Vector3.Lerp(col, rustSpec, rustMask);

                        float bevel = 0.96f + dirLight * 0.20f + lathe + fineGrit;

                        // Degrau mecânico usinado em torno do canal.
                        float stepDist = MathF.Abs(rn - 0.585f);
                        if (stepDist < 0.015f)
                        {
                            bevel += (rn < 0.585f ? -0.18f : 0.14f) * (1f - stepDist / 0.015f);
                        }

                        // Rebaixos circulares sutis onde os 4 parafusos assentam (a 45° em r=0.74).
                        for (int b = 0; b < 4; b++)
                        {
                            float bx = BoltDirs[b].X * maxR * 0.74f;
                            float by = BoltDirs[b].Y * maxR * 0.74f;
                            float bd = MathF.Sqrt((dx - bx) * (dx - bx) + (dy - by) * (dy - by));
                            float pocketR = maxR * 0.20f;
                            if (bd < pocketR)
                            {
                                float pRim = MathF.Abs(bd - pocketR * 0.92f);
                                bevel *= pRim < 2.2f ? 0.72f : 0.86f;
                            }
                        }

                        // Chanfro externo metálico nítido + contorno escuro industrial.
                        if (rn > 0.92f)
                        {
                            float rimU = (rn - 0.92f) / 0.08f;
                            float rimPeak = MathF.Sin(rimU * MathF.PI);
                            bevel += rimPeak * (0.30f + dirLight * 0.26f);
                            if (rimU > 0.76f) bevel *= 0.42f;
                        }

                        col *= bevel;
                    }

                    byte a = (byte)(alpha * 255f);
                    data[row + x] = new Color(
                        (byte)Math.Clamp(col.X * alpha, 0f, 255f),
                        (byte)Math.Clamp(col.Y * alpha, 0f, 255f),
                        (byte)Math.Clamp(col.Z * alpha, 0f, 255f),
                        a);
                }
            }
        }

        private static void BakeWeatheredGaugeFace(Color[] data, int ox, int oy, int size)
        {
            const float maxR = 123f;
            float half = size * 0.5f;

            for (int y = 0; y < size; y++)
            {
                float dy = y + 0.5f - half;
                int row = (oy + y) * AtlasSize + ox;
                for (int x = 0; x < size; x++)
                {
                    float dx = x + 0.5f - half;
                    float dist = MathF.Sqrt(dx * dx + dy * dy);
                    float alpha = Math.Clamp((maxR + 1.0f - dist) / 1.8f, 0f, 1f);
                    if (alpha <= 0.001f)
                    {
                        data[row + x] = Color.Transparent;
                        continue;
                    }

                    float rn = dist / maxR;
                    float ang = MathF.Atan2(dy, dx);
                    float dirLight = (-dx - dy) / (maxR * 1.414f);
                    float wear = Fbm2D(x * 0.13f, y * 0.13f, 829);
                    float grain = (Hash2D(x, y, 853) - 0.5f) * 12f;

                    Vector3 col;
                    if (rn >= 0.86f)
                    {
                        // Aro de ferro fundido escuro desgastado (mesma linguagem visual dos medidores do Reator vanilla).
                        float bezelU = (rn - 0.86f) / 0.14f;
                        float arch = MathF.Sin(bezelU * MathF.PI);
                        float knurl = bezelU > 0.62f ? MathF.Sin(ang * 40f) * 0.08f : 0f;
                        var ironBase = new Vector3(68f, 74f, 72f);
                        var ironRust = new Vector3(88f, 52f, 36f);
                        col = Vector3.Lerp(ironBase, ironRust, Math.Clamp((wear - 0.52f) * 1.9f, 0f, 0.65f));
                        col *= 0.52f + arch * 0.52f + dirLight * 0.26f + knurl;
                        col += new Vector3(grain * 0.6f);
                        if (bezelU < 0.14f || bezelU > 0.88f) col *= 0.38f;
                    }
                    else if (rn >= 0.82f)
                    {
                        // Sombreamento profundo sob o aro.
                        col = new Vector3(10f, 12f, 13f);
                    }
                    else
                    {
                        // Mostrador escuro de alto contraste com leve patina nas bordas e vidro curvo.
                        float faceR = rn / 0.82f;
                        var dialCenter = new Vector3(24f, 29f, 30f);
                        var dialRim = new Vector3(13f, 15f, 15f);
                        var rustEdge = new Vector3(64f, 38f, 26f);

                        float vignette = MathF.Pow(faceR, 2.0f);
                        col = Vector3.Lerp(dialCenter, dialRim, vignette * 0.78f);
                        float rustRim = Math.Clamp((wear - 0.58f) * 2.2f, 0f, 0.55f) * Math.Clamp((faceR - 0.64f) / 0.36f, 0f, 1f);
                        col = Vector3.Lerp(col, rustEdge, rustRim);
                        col += new Vector3(grain * 0.45f);

                        // Reflexo sutil de vidro no quadrante superior esquerdo.
                        float gx = dx + maxR * 0.25f;
                        float gy = dy + maxR * 0.28f;
                        float gDist = MathF.Sqrt(gx * gx + gy * gy) / (maxR * 0.48f);
                        if (gDist < 1f)
                        {
                            float sheen = MathF.Pow(1f - gDist, 2.2f) * 15f;
                            col += new Vector3(sheen, sheen * 1.05f, sheen * 1.08f);
                        }
                    }

                    byte a = (byte)(alpha * 255f);
                    data[row + x] = new Color(
                        (byte)Math.Clamp(col.X * alpha, 0f, 255f),
                        (byte)Math.Clamp(col.Y * alpha, 0f, 255f),
                        (byte)Math.Clamp(col.Z * alpha, 0f, 255f),
                        a);
                }
            }
        }

        private static void BakePtfeGasket(Color[] data, int ox, int oy, int size)
        {
            float half = size * 0.5f;
            float midR = size * 0.406f;
            float halfW = size * 0.064f;

            for (int y = 0; y < size; y++)
            {
                float dy = y + 0.5f - half;
                int row = (oy + y) * AtlasSize + ox;
                for (int x = 0; x < size; x++)
                {
                    float dx = x + 0.5f - half;
                    float dist = MathF.Sqrt(dx * dx + dy * dy);
                    float signedU = (dist - midR) / halfW;
                    float absU = MathF.Abs(signedU);
                    float alpha = Math.Clamp((1.0f + 0.07f - absU) / 0.14f, 0f, 1f);
                    if (alpha <= 0.001f)
                    {
                        data[row + x] = Color.Transparent;
                        continue;
                    }

                    float ang = MathF.Atan2(dy, dx);
                    float dirLight = (-dx - dy) / (midR * 1.414f);
                    float profile = MathF.Cos(Math.Clamp(absU, 0f, 1f) * MathHelper.PiOver2);
                    float microNoise = (Hash2D(x, y, 911) - 0.5f) * 6f;

                    Vector3 col;
                    if (absU > 0.76f)
                    {
                        // Anéis finos de aço inox de centralização (gaxeta espiralada industrial O2).
                        float rimLit = 0.56f + dirLight * 0.34f + (1f - (absU - 0.76f) / 0.24f) * 0.28f;
                        col = new Vector3(114f, 128f, 126f) * rimLit;
                        if (absU > 0.92f) col *= 0.55f;
                    }
                    else
                    {
                        // Corpo PTFE (Teflon criogênico O2) marfim-azulado acetinado com estrias espiraladas e volume 3D marcado.
                        float uNorm = signedU / 0.76f;
                        float spiralGroove = MathF.Sin(uNorm * 16.0f + MathF.Sin(ang * 2f) * 0.5f) * 0.055f;
                        float wrapSeam = MathF.Exp(-MathF.Pow(ang - 0.42f, 2f) * 90f) * -0.10f;
                        float torusLit = 0.58f + profile * 0.32f + dirLight * 0.22f + spiralGroove + wrapSeam;
                        float edgeAO = Math.Clamp((0.76f - absU) / 0.12f, 0.70f, 1.0f);
                        col = new Vector3(220f, 232f, 228f) * (torusLit * edgeAO) + new Vector3(microNoise);
                    }

                    byte a = (byte)(alpha * 255f);
                    data[row + x] = new Color(
                        (byte)Math.Clamp(col.X * alpha, 0f, 255f),
                        (byte)Math.Clamp(col.Y * alpha, 0f, 255f),
                        (byte)Math.Clamp(col.Z * alpha, 0f, 255f),
                        a);
                }
            }
        }

        private static void BakeHexBolt(Color[] data, int ox, int oy, int size)
        {
            float half = size * 0.5f;
            float hexR = size * 0.41f;
            const float kx = -0.866025404f, ky = 0.5f, kz = 0.577350269f;

            for (int y = 0; y < size; y++)
            {
                float py = y + 0.5f - half;
                int row = (oy + y) * AtlasSize + ox;
                for (int x = 0; x < size; x++)
                {
                    float px = x + 0.5f - half;
                    float ax = MathF.Abs(px), ay = MathF.Abs(py);
                    float d = MathF.Min(kx * ax + ky * ay, 0f);
                    ax -= 2f * d * kx;
                    ay -= 2f * d * ky;
                    ax -= Math.Clamp(ax, -kz * hexR, kz * hexR);
                    ay -= hexR;
                    float len = MathF.Sqrt(ax * ax + ay * ay);
                    float sdf = ay < 0f ? -len : len;
                    float a = Math.Clamp((1.2f - sdf) / 2.2f, 0f, 1f);
                    if (a <= 0.001f)
                    {
                        data[row + x] = Color.Transparent;
                        continue;
                    }

                    float dist = MathF.Sqrt(px * px + py * py);
                    float dir = (-px - py) / (hexR * 2.0f);
                    float grain = (Hash2D(x, y, 541) - 0.5f) * 0.08f;
                    float shade = Math.Clamp(0.64f + dir * 0.30f + grain, 0.28f, 1.0f);

                    // Chanfro metálico nas 6 arestas + contorno escuro.
                    if (sdf > -7.0f)
                    {
                        float rim = 1f - MathF.Abs(sdf + 3.5f) / 3.5f;
                        shade = Math.Clamp(shade + rim * (0.20f + dir * 0.18f), 0.24f, 1.0f);
                        if (sdf > -1.8f) shade *= 0.45f;
                    }

                    // Anel rebaixado e centro estampado sutil (cabeça sólida, sem buraco preto vazado).
                    float capRing = MathF.Abs(dist - hexR * 0.64f);
                    if (capRing < 2.2f)
                    {
                        shade *= 0.74f + (capRing / 2.2f) * 0.26f;
                    }
                    else if (dist < hexR * 0.22f)
                    {
                        shade *= 0.78f + (dist / (hexR * 0.22f)) * 0.22f;
                    }

                    byte v = (byte)(shade * a * 255f);
                    byte ab = (byte)(a * 255f);
                    data[row + x] = new Color(v, v, v, ab);
                }
            }
        }

        private static void BakeWasher(Color[] data, int ox, int oy, int size)
        {
            float half = size * 0.5f;
            float outerR = size * 0.46f;
            float innerR = size * 0.28f;

            for (int y = 0; y < size; y++)
            {
                float dy = y + 0.5f - half;
                int row = (oy + y) * AtlasSize + ox;
                for (int x = 0; x < size; x++)
                {
                    float dx = x + 0.5f - half;
                    float dist = MathF.Sqrt(dx * dx + dy * dy);
                    float aOut = Math.Clamp((outerR + 0.8f - dist) / 1.8f, 0f, 1f);
                    float aIn = Math.Clamp((dist - innerR + 0.8f) / 1.8f, 0f, 1f);
                    float a = aOut * aIn;
                    if (a <= 0.001f)
                    {
                        data[row + x] = Color.Transparent;
                        continue;
                    }

                    float u = (dist - innerR) / Math.Max(1f, outerR - innerR);
                    float arch = MathF.Sin(Math.Clamp(u, 0f, 1f) * MathF.PI);
                    float dir = (-dx - dy) / (outerR * 1.414f);
                    float grain = (Hash2D(x, y, 619) - 0.5f) * 0.07f;
                    float shade = Math.Clamp(0.52f + arch * 0.28f + dir * 0.24f + grain, 0.24f, 1.0f);

                    if (dx > 0f && MathF.Abs(dy) < 2.2f)
                    {
                        shade *= 0.30f;
                    }

                    byte v = (byte)(shade * a * 255f);
                    byte ab = (byte)(a * 255f);
                    data[row + x] = new Color(v, v, v, ab);
                }
            }
        }

        private static void BakeValveLever(Color[] data, int ox, int oy, int w, int h)
        {
            // Origem no pivô (96, 64): manopla vermelha 3D compacta que cabe inteira dentro do bloco da válvula.
            const float pivX = 96f;
            const float pivY = 64f;

            for (int y = 0; y < h; y++)
            {
                float dy = y + 0.5f - pivY;
                int row = (oy + y) * AtlasSize + ox;
                for (int x = 0; x < w; x++)
                {
                    float dx = x + 0.5f - pivX;
                    float distHub = MathF.Sqrt(dx * dx + dy * dy);

                    float halfThick = dx < 0f
                        ? MathHelper.Lerp(18f, 12f, Math.Clamp(-dx / 42f, 0f, 1f))
                        : (dx < 46f
                            ? MathHelper.Lerp(18f, 15f, dx / 46f)
                            : MathHelper.Lerp(17.5f, 16.0f, Math.Clamp((dx - 46f) / 98f, 0f, 1f)));

                    bool inLength = dx >= -42f && dx <= 144f;
                    float capDistX = dx < -42f ? (-42f - dx) : (dx > 144f ? (dx - 144f) : 0f);
                    float sdfBar = MathF.Sqrt(capDistX * capDistX + MathF.Max(0f, MathF.Abs(dy) - halfThick) * MathF.Max(0f, MathF.Abs(dy) - halfThick));
                    if (inLength && MathF.Abs(dy) <= halfThick) sdfBar = MathF.Abs(dy) - halfThick;
                    float sdfHub = distHub - 25f;
                    float sdf = MathF.Min(sdfBar, sdfHub);

                    float a = Math.Clamp((1.2f - sdf) / 2.2f, 0f, 1f);
                    if (a <= 0.001f)
                    {
                        data[row + x] = Color.Transparent;
                        continue;
                    }

                    float grain = (Hash2D(x, y, 479) - 0.5f) * 9f;
                    float cylLit = Math.Clamp(1.0f - MathF.Pow((dy + 3.8f) / Math.Max(8f, halfThick * 1.1f), 2f), 0.22f, 1.0f);
                    bool isGrip = dx >= 42f;
                    bool isHub = distHub <= 24.5f;

                    Vector3 col;
                    if (isHub)
                    {
                        float hubLit = 0.54f + (-dx - dy) / 48f * 0.28f + MathF.Sin((distHub / 25f) * MathF.PI) * 0.18f;
                        col = new Vector3(102f, 108f, 106f) * hubLit + new Vector3(grain);
                    }
                    else if (isGrip)
                    {
                        float rib = (dx > 54f && dx < 130f) ? (MathF.Sin(dx * 0.62f) * 0.09f) : 0f;
                        var gripRed = new Vector3(182f, 52f, 44f);
                        var gripDark = new Vector3(90f, 22f, 20f);
                        col = Vector3.Lerp(gripDark, gripRed, cylLit) * (0.92f + rib) + new Vector3(grain * 0.65f);
                        if (dy < -halfThick * 0.42f && dy > -halfThick * 0.72f)
                        {
                            col += new Vector3(38f, 22f, 20f);
                        }
                    }
                    else
                    {
                        var stemRed = new Vector3(138f, 48f, 42f);
                        var stemDark = new Vector3(64f, 24f, 22f);
                        col = Vector3.Lerp(stemDark, stemRed, cylLit) + new Vector3(grain);
                    }

                    if (sdf > -2.6f) col *= 0.40f;

                    byte ab = (byte)(a * 255f);
                    data[row + x] = new Color(
                        (byte)Math.Clamp(col.X * a, 0f, 255f),
                        (byte)Math.Clamp(col.Y * a, 0f, 255f),
                        (byte)Math.Clamp(col.Z * a, 0f, 255f),
                        ab);
                }
            }
        }

        private static void BakeFlakeParticle(Color[] data, int ox, int oy, int size, int seed)
        {
            float half = size * 0.5f;
            for (int y = 0; y < size; y++)
            {
                float ny = (y + 0.5f - half) / half;
                int row = (oy + y) * AtlasSize + ox;
                for (int x = 0; x < size; x++)
                {
                    float nx = (x + 0.5f - half) / half;
                    float n = Fbm2D(nx * 3.0f + 2.1f, ny * 3.0f - 1.4f, seed);
                    float dist = MathF.Sqrt(nx * nx * 0.85f + ny * ny * 1.45f);
                    float a = Math.Clamp((0.62f + (n - 0.5f) * 0.42f - dist) / 0.14f, 0f, 1f);
                    if (a <= 0.001f)
                    {
                        data[row + x] = Color.Transparent;
                        continue;
                    }
                    Vector3 col = Vector3.Lerp(new Vector3(48f, 46f, 42f), new Vector3(110f, 74f, 48f), n);
                    byte ab = (byte)(a * 255f);
                    data[row + x] = new Color((byte)(col.X * a), (byte)(col.Y * a), (byte)(col.Z * a), ab);
                }
            }
        }

        private static void BakeRingRegion(Color[] data, int ox, int oy, int size, float midNorm, float halfWidthNorm)
        {
            float c = size * 0.5f;
            float midR = size * midNorm;
            float halfW = size * halfWidthNorm;

            for (int y = 0; y < size; y++)
            {
                float dy = y + 0.5f - c;
                int row = (oy + y) * AtlasSize + ox;
                for (int x = 0; x < size; x++)
                {
                    float dx = x + 0.5f - c;
                    float d = MathF.Abs(MathF.Sqrt(dx * dx + dy * dy) - midR);
                    byte ab = (byte)(Math.Clamp((halfW + 0.7f - d) / 1.4f, 0f, 1f) * 255f);
                    data[row + x] = new Color(ab, ab, ab, ab);
                }
            }
        }

        private static Texture2D? GetDevicesAtlasTexture()
        {
            Sprite? s = MinigameRenderHelpers.GetStyleSprite("PowerButton")
                     ?? MinigameRenderHelpers.GetStyleSprite("IndicatorLightGreen");
            Texture2D? tex = s?.Texture;
            return (tex != null && !tex.IsDisposed && tex.Width >= 970 && tex.Height >= 1015) ? tex : null;
        }

        private static void EnsureVanillaAssets()
        {
            if (!_vanillaStylesResolved)
            {
                _vanillaStylesResolved = true;
                _stepCellSprite = TryGetVanillaStyle("InnerFrameDark", "InnerFrame", "GUIButton", "GUIFrame");
            }

            if (!_itemSpritesResolved)
            {
                _itemSpritesResolved = true;
                for (int i = 0; i < StepIconIds.Length; i++)
                {
                    if (StepIconIds[i] != null)
                    {
                        TryGetItemSprite(StepIconIds[i], preferInventoryIcon: true, out _stepIcons[i], out _stepIconColors[i]);
                    }
                }

                TryGetItemSprite("divingknife", preferInventoryIcon: false, out _scraperWorldSprite, out _scraperWorldColor);
                TryGetItemSprite("sprayer", preferInventoryIcon: false, out _sprayerWorldSprite, out _sprayerWorldColor);
                TryGetItemSprite("wrench", preferInventoryIcon: false, out _wrenchWorldSprite, out _wrenchWorldColor);
            }
        }

        private static Sprite TryGetVanillaStyle(params string[] names)
        {
            for (int i = 0; i < names.Length; i++)
            {
                GUIComponentStyle style = GUIStyle.GetComponentStyle(names[i]);
                Sprite sprite = style?.GetDefaultSprite();
                if (IsSpriteValid(sprite)) return sprite;
            }
            return null;
        }

        private static bool TryGetItemSprite(string id, bool preferInventoryIcon, out Sprite sprite, out Color color)
        {
            sprite = null;
            color = Color.White;
            if (!ItemPrefab.Prefabs.TryGet(id, out ItemPrefab prefab) || prefab == null) return false;

            Sprite chosen = preferInventoryIcon ? (prefab.InventoryIcon ?? prefab.Sprite) : (prefab.Sprite ?? prefab.InventoryIcon);
            if (chosen?.Texture == null || chosen.Texture.IsDisposed) return false;

            sprite = chosen;
            color = preferInventoryIcon ? prefab.InventoryIconColor : Color.White;
            return true;
        }

        private static bool IsSpriteValid(Sprite s)
            => s?.Texture != null && !s.Texture.IsDisposed && s.SourceRect.Width > 0 && s.SourceRect.Height > 0;

        public override void Draw(SpriteBatch sb, Rectangle canvasRect, Vector2 mousePos)
        {
            UpdateLayout(canvasRect);
            EnsureProceduralAtlas(sb.GraphicsDevice);
            EnsureVanillaAssets();

            if (_atlasTex == null) return;

            if (_stage <= 1)
            {
                RebuildGrimeRingTextureIfNeeded();
            }

            Vector2 sh = Vector2.Zero;
            if (_shakeTimer > 0f)
            {
                float k = _shakeTimer / 0.26f;
                sh = new Vector2(
                    (int)MathF.Round(MathF.Sin(_elapsed * 82f) * S(2.5f) * k),
                    (int)MathF.Round(MathF.Cos(_elapsed * 68f) * S(1.2f) * k));
            }
            int sxOff = (int)sh.X;
            int syOff = (int)sh.Y;

            if (_faultFlashTimer > 0f)
            {
                FillRect(sb, canvasRect, VanillaRed * ((_faultFlashTimer / 0.50f) * 0.14f));
            }

            DrawAttemptPips(sb, canvasRect);
            DrawPipeAndCapillary(sb, sh);
            DrawReliefValve(sb, sh);
            DrawFlangeShapes(sb, sh);
            DrawGaugeShapes(sb, sh);
            DrawValveShapes(sb, sh, sxOff, syOff);
            DrawParticles(sb, sh);

            DrawHudTexts(sb, canvasRect, sh);

            if (_stage == 2 && !_ptfeSnapped)
            {
                DrawFloatingPtfe(sb, sh);
            }

            DrawVanillaStepStrip(sb, sxOff, syOff);

            if (!_isEnding)
            {
                if (_stage == 0)
                {
                    DrawCursorToolSprite(sb, _scraperWorldSprite, _scraperWorldColor, isScraper: true, sxOff, syOff);
                }
                else if (_stage == 1)
                {
                    DrawCursorToolSprite(sb, _sprayerWorldSprite, _sprayerWorldColor, isScraper: false, sxOff, syOff);
                }
                else if (_stage == 3)
                {
                    DrawWrenchOverlay(sb, sxOff, syOff);
                }
            }
        }

        private void DrawAttemptPips(SpriteBatch sb, Rectangle canvasRect)
        {
            int ledSize = Math.Max(13, Si(15));
            int ledGap = Math.Max(3, Si(4));
            int py = canvasRect.Y + Si(4);
            string styleName = _faultFlashTimer > 0f ? "IndicatorLightRed" : "IndicatorLightGreen";

            for (int i = 0; i < _maxAttempts; i++)
            {
                int px = canvasRect.Right - Si(8) - (i + 1) * ledSize - i * ledGap;
                var ledRect = new Rectangle(px, py, ledSize, ledSize);
                bool lit = i < _attemptsLeft;
                GUIComponent.ComponentState st = lit ? GUIComponent.ComponentState.Selected : GUIComponent.ComponentState.None;
                if (!MinigameRenderHelpers.DrawStyleSpriteFit(sb, styleName, ledRect, st, Color.White))
                {
                    MinigameRenderHelpers.DrawStatusLed(sb, ledRect.Center.ToVector2(), ledSize * 0.34f, lit ? VanillaGreen : PipEmptyCol, lit);
                }
            }
        }

        private void DrawShadedPipeSegment(SpriteBatch sb, Vector2 a, Vector2 b, float outerT, float bodyT)
        {
            Vector2 delta = b - a;
            float len = delta.Length();
            if (len < 0.5f) return;
            Vector2 perp = new Vector2(-delta.Y / len, delta.X / len);

            DrawPixelLine(sb, a + new Vector2(S(1.2f), S(2.0f)), b + new Vector2(S(1.2f), S(2.0f)), ShadowCol * 0.85f, outerT);
            DrawPixelLine(sb, a, b, PipeOuterCol, outerT);
            DrawPixelLine(sb, a, b, PipeBodyCol, bodyT);
            DrawPixelLine(sb, a - perp * (bodyT * 0.24f), b - perp * (bodyT * 0.24f), new Color(152, 162, 160, 175), MathF.Max(1.0f, bodyT * 0.22f));
            DrawPixelLine(sb, a + perp * (bodyT * 0.28f), b + perp * (bodyT * 0.28f), new Color(24, 28, 30, 185), MathF.Max(1.0f, bodyT * 0.22f));
        }

        private void DrawPipeAndCapillary(SpriteBatch sb, Vector2 sh)
        {
            Vector2 pV = _pipeValveEnd + sh;
            Vector2 pF = _pipeFlangeEnd + sh;
            Vector2 c1 = _pipeC1 + sh;
            Vector2 c2 = _pipeC2 + sh;

            DrawShadedPipeSegment(sb, pV, c1, _pipeOuterThick, _pipeThickness);
            DrawShadedPipeSegment(sb, c1, c2, _pipeOuterThick, _pipeThickness);
            DrawShadedPipeSegment(sb, c2, pF, _pipeOuterThick, _pipeThickness);

            DrawDisc(sb, c1, _pipeOuterThick * 0.5f, PipeOuterCol);
            DrawDisc(sb, c2, _pipeOuterThick * 0.5f, PipeOuterCol);
            DrawDisc(sb, c1, _pipeThickness * 0.5f, PipeBodyCol);
            DrawDisc(sb, c2, _pipeThickness * 0.5f, PipeBodyCol);

            DrawPixelLine(sb, pV, c1, BoreBg, _pipeInnerThick);
            DrawPixelLine(sb, c1, c2, BoreBg, _pipeInnerThick);
            DrawPixelLine(sb, c2, pF, BoreBg, _pipeInnerThick);

            if (_pressureBar > 0.2f || _valveOpenVisual > 0.05f)
            {
                Color flowCol = _leakScanActive
                    ? VanillaGreen
                    : (_pressureBar > TargetMaxBar ? VanillaRed : VanillaSteelBlue);
                float baseAlpha = _leakScanActive ? 0.68f : Math.Clamp(_pressureBar / 20f, 0.24f, 0.76f);
                Color tinted = flowCol * baseAlpha;
                DrawPixelLine(sb, pV, c1, tinted, _pipeInnerThick);
                DrawPixelLine(sb, c1, c2, tinted, _pipeInnerThick);
                DrawPixelLine(sb, c2, pF, tinted, _pipeInnerThick);

                if (_valveHeld || _pressureBar > 0.5f)
                {
                    float dotR = _pipeInnerThick * 0.78f;
                    DrawDisc(sb, SamplePipePoint(_flowPhase, sh), dotR, flowCol);
                    DrawDisc(sb, SamplePipePoint((_flowPhase + 0.5f) % 1f, sh), dotR, flowCol);
                }
            }

            int sx = (int)sh.X, sy = (int)sh.Y;
            DrawBrassFittingNut(sb, UiGeometry.OffsetRect(_pipeNutFlange, sx, sy));
            DrawBrassFittingNut(sb, UiGeometry.OffsetRect(_pipeNutValve, sx, sy));

            if (_capB.Y > _capA.Y + 1f)
            {
                Vector2 ca = _capA + sh;
                Vector2 cb = _capB + sh;
                DrawShadedPipeSegment(sb, ca, cb, S(5.2f), S(3.2f));
                if (_pressureBar > 0.2f)
                {
                    Color capCol = _leakScanActive ? VanillaGreen : (_pressureBar > TargetMaxBar ? VanillaRed : VanillaSteelBlue);
                    DrawPixelLine(sb, ca, cb, capCol * Math.Clamp(_pressureBar / 20f, 0.30f, 0.85f), S(1.4f));
                }
                // Porca de latão na entrada superior da válvula.
                int cnW = Math.Max(7, Si(9));
                int cnH = Math.Max(4, Si(5));
                DrawBrassFittingNut(sb, new Rectangle((int)cb.X - cnW / 2, (int)cb.Y - cnH + 1, cnW, cnH));
            }
        }

        private void DrawBrassFittingNut(SpriteBatch sb, Rectangle nut)
        {
            FillRect(sb, new Rectangle(nut.X + 1, nut.Y + 1, nut.Width, nut.Height), ShadowCol);
            FillRect(sb, nut, BrassDarkCol);
            FillRect(sb, new Rectangle(nut.X, nut.Y + 1, nut.Width, Math.Max(1, nut.Height - 2)), BrassCol);
            FillRect(sb, new Rectangle(nut.X, nut.Y + Math.Max(1, nut.Height / 4), nut.Width, Math.Max(1, nut.Height / 4)), new Color(196, 170, 114, 210));
            StrokeRect(sb, nut, new Color(36, 30, 20, 220), 1);
        }

        private Vector2 SamplePipePoint(float t, Vector2 sh)
        {
            float d = Math.Clamp(t, 0f, 1f) * _pipeTotalLen;
            if (d <= _pipeLen1 && _pipeLen1 > 0.01f)
            {
                return Vector2.Lerp(_pipeValveEnd, _pipeC1, d / _pipeLen1) + sh;
            }
            d -= _pipeLen1;
            if (d <= _pipeLen2 && _pipeLen2 > 0.01f)
            {
                return Vector2.Lerp(_pipeC1, _pipeC2, d / _pipeLen2) + sh;
            }
            d -= _pipeLen2;
            return (_pipeLen3 > 0.01f ? Vector2.Lerp(_pipeC2, _pipeFlangeEnd, Math.Clamp(d / _pipeLen3, 0f, 1f)) : _pipeFlangeEnd) + sh;
        }

        private void DrawReliefValve(SpriteBatch sb, Vector2 sh)
        {
            Vector2 basePt = _reliefBasePos + sh;
            float liftPx = _reliefLift * S(3.8f);
            float stemTop = basePt.Y - S(6.5f) - liftPx;
            bool bursting = _reliefBurstTimer > 0f;

            int bw = Math.Max(8, Si(10));
            int bh = Math.Max(4, Si(5));
            DrawBrassFittingNut(sb, new Rectangle((int)basePt.X - bw / 2, (int)basePt.Y - bh + 2, bw, bh));

            Color stemCol = bursting ? VanillaRed : FlangeRim;
            DrawPixelLine(sb, new Vector2(basePt.X, basePt.Y - bh + 2), new Vector2(basePt.X, stemTop), stemCol, S(2.8f));
            Color coilCol = VanillaCream * 0.72f;
            float halfCoil = S(3.4f);
            for (int c = 0; c < 2; c++)
            {
                float cy = MathHelper.Lerp(basePt.Y - bh, stemTop + S(1.5f), (c + 0.5f) / 2f);
                DrawPixelLine(sb, new Vector2(basePt.X - halfCoil, cy), new Vector2(basePt.X + halfCoil, cy), coilCol, 1.4f);
            }

            int cw = Math.Max(11, Si(13));
            int ch = Math.Max(4, Si(4));
            var capRect = new Rectangle((int)basePt.X - cw / 2, (int)stemTop - ch / 2, cw, ch);
            FillRect(sb, capRect, bursting ? VanillaRed : PipeBodyCol);
            FillRect(sb, new Rectangle(capRect.X + 1, capRect.Y, Math.Max(2, capRect.Width - 2), 1), VanillaCream * 0.45f);
            StrokeRect(sb, capRect, PipeOuterCol, 1);
        }

        private void DrawFlangeShapes(SpriteBatch sb, Vector2 sh)
        {
            Vector2 fc = _flangeCenter + sh;
            float pulseFast = 0.55f + 0.45f * MathF.Sin(_elapsed * 10f);

            // Sombra projetada + flange usinado de aço submarino em 1 draw call.
            DrawDisc(sb, fc + new Vector2(S(2.5f), S(3.5f)), _flangeRadius + S(1.8f), ShadowCol);
            sb.Draw(_atlasTex, fc, SrcFlange, Color.White, 0f, OrigDisc, _flangeRadius / 122f, SpriteEffects.None, 0f);

            if (_leakScanActive || (_isEnding && _endIsSuccess))
            {
                DrawThinRing(sb, fc, _flangeRadius, VanillaGreen * 0.85f);
            }

            // Camada contínua real do canal: junta velha (etapa 0) ou película de óleo (etapa 1) em 1 draw call!
            if (_stage <= 1 && _grimeRingTex != null && !_grimeRingTex.IsDisposed)
            {
                float grimeScale = _flangeRadius / (GrimeTexSize * 0.5f - 2f);
                sb.Draw(_grimeRingTex, fc, null, Color.White, 0f, new Vector2(GrimeTexSize * 0.5f), grimeScale, SpriteEffects.None, 0f);
            }
            else if (_stage == 2)
            {
                Color dashCol = (_ptfeSnappedPreview ? VanillaGreen : (_ptfeNudgeTimer > 0f ? VanillaAmber : VanillaSteelBlue))
                    * (0.55f + 0.35f * MathF.Sin(_elapsed * 7.5f));
                float spin = _elapsed * 0.55f;
                float cs = MathF.Cos(spin);
                float sn = MathF.Sin(spin);
                for (int i = 0; i < 12; i++)
                {
                    float x0 = (PtfeDashCos0[i] * cs - PtfeDashSin0[i] * sn) * _midGasketRadius;
                    float y0 = (PtfeDashCos0[i] * sn + PtfeDashSin0[i] * cs) * _midGasketRadius;
                    float x1 = (PtfeDashCos1[i] * cs - PtfeDashSin1[i] * sn) * _midGasketRadius;
                    float y1 = (PtfeDashCos1[i] * sn + PtfeDashSin1[i] * cs) * _midGasketRadius;
                    DrawPixelLine(sb, new Vector2(fc.X + x0, fc.Y + y0), new Vector2(fc.X + x1, fc.Y + y1), dashCol, _ptfeDashThick);
                }
            }
            else if (_ptfeSnapped)
            {
                float avgComp = 0.25f * (_boltCompressAnim[0] + _boltCompressAnim[1] + _boltCompressAnim[2] + _boltCompressAnim[3]);
                float spring = _ptfeSeatAnim < 1f ? MathHelper.Lerp(1.14f, 1f, 1f - MathF.Pow(1f - _ptfeSeatAnim, 3f)) : 1f;
                Color pCol = _leakScanActive
                    ? Color.Lerp(Color.White, VanillaGreen, 0.24f)
                    : Color.Lerp(Color.White, new Color(216, 226, 220, 255), avgComp * 0.65f);
                DrawRing(sb, fc + new Vector2(S(1f), S(1.2f)), _gasketScale * spring, ShadowCol * (0.55f + 0.25f * avgComp));
                sb.Draw(_atlasTex, fc, SrcPtfeGasket, pCol, 0f, OrigDisc, _gasketScale * spring, SpriteEffects.None, 0f);
                if (_leakScanActive)
                {
                    DrawThinRing(sb, fc, _gasketOuterRadius, VanillaGreen * 0.85f);
                }
            }

            if (_stage == 4 && _pressureBar > 0.3f)
            {
                Color gasTint = _leakScanActive ? GasTintOk : (_pressureBar > TargetMaxBar ? GasTintOver : GasTintNorm);
                DrawDisc(sb, fc, _boreRadius * 0.96f, gasTint * Math.Clamp(_pressureBar / 20f, 0f, 0.80f));
                DrawThinRing(sb, fc, _boreRadius, _leakScanActive ? VanillaGreen : VanillaSteelBlue * 0.85f);
            }

            if (_leakScanActive)
            {
                float waveT = ((_leakScanTimer / HoldDurationSec) * 2.0f) % 1f;
                float waveR = MathHelper.Lerp(_gasketInnerRadius * 0.9f, _boltCircleRadius + _boltRadius * 1.1f, waveT);
                DrawThinRing(sb, fc, waveR, VanillaCream * ((1f - waveT) * 0.45f));
            }

            int expected = ExpectedOppositeBolt;
            if (expected >= 0 && _lastBolt >= 0)
            {
                Vector2 a = _boltCenters[_lastBolt] + sh;
                Vector2 b = _boltCenters[expected] + sh;
                Color guideCol = VanillaAmber * pulseFast;
                float phase = (_elapsed * 0.25f) % (1f / 9f);
                float thick = S(2.2f);
                for (int s = 0; s < 9; s++)
                {
                    float t0 = ((s / 9f) + phase) % 1f;
                    float t1 = MathF.Min(1f, t0 + 0.055f);
                    if (t1 > t0 + 0.01f)
                    {
                        DrawPixelLine(sb, Vector2.Lerp(a, b, t0), Vector2.Lerp(a, b, t1), guideCol, thick);
                    }
                }
            }

            // 4 parafusos sextavados 3D sólidos + arruelas de pressão texturizadas.
            float progressR = _washerRadius + S(2.2f);
            float progressThick = S(2.2f);
            float washerScale = (_washerRadius * 2.15f) / 128f;
            for (int i = 0; i < 4; i++)
            {
                Vector2 bc = _boltCenters[i] + sh;
                bool done = _boltTorqued[i];
                bool wrongFlash = _boltErrorTimer[i] > 0f && !done;

                DrawDisc(sb, bc + new Vector2(S(1.2f), S(1.6f)), _washerRadius + S(0.6f), ShadowCol * 0.85f);
                Color washerTint = done ? new Color(118, 150, 124, 255) : new Color(118, 126, 126, 255);
                sb.Draw(_atlasTex, bc, SrcWasher, washerTint, i * 1.15f, OrigHex, washerScale, SpriteEffects.None, 0f);

                if (i == expected && !wrongFlash)
                {
                    DrawThinRing(sb, bc, _washerRadius + S(2.5f), VanillaAmber * pulseFast);
                }

                if (!done && _boltTorque[i] > 0.02f)
                {
                    DrawArc(sb, bc, progressR, 0f, _boltTorque[i] * MathHelper.TwoPi, 8, VanillaGreen, progressThick);
                }

                Color headCol = done
                    ? new Color(138, 178, 144, 255)
                    : (_stage < 3
                        ? new Color(122, 130, 132, 255)
                        : (_hoveredBolt == i ? new Color(192, 200, 196, 255) : new Color(154, 162, 164, 255)));
                sb.Draw(_atlasTex, bc, SrcHex, headCol, _boltTorque[i] * MathHelper.PiOver2, OrigHex, _hexScale, SpriteEffects.None, 0f);

                if (done)
                {
                    DrawPixelLine(sb,
                        bc + new Vector2(-_boltRadius * 0.42f, -_boltRadius * 0.50f),
                        bc + new Vector2(_boltRadius * 0.72f, _boltRadius * 0.78f),
                        VanillaGreen, S(2.2f));
                }

                if (wrongFlash)
                {
                    float xr = _boltRadius * 0.56f;
                    DrawPixelLine(sb, bc + new Vector2(-xr, -xr), bc + new Vector2(xr, xr), VanillaRed, S(2.6f));
                    DrawPixelLine(sb, bc + new Vector2(-xr, xr), bc + new Vector2(xr, -xr), VanillaRed, S(2.6f));
                }
            }
        }

        private void DrawGaugeShapes(SpriteBatch sb, Vector2 sh)
        {
            Vector2 gc = _gaugeCenter + sh;
            float gR = _gaugeRadius;

            DrawDisc(sb, gc + new Vector2(S(2f), S(3f)), gR + S(2.2f), ShadowCol);
            sb.Draw(_atlasTex, gc, SrcGaugeFace, Color.White, 0f, OrigDisc, (gR + S(2f)) / 123f, SpriteEffects.None, 0f);

            if (_leakScanActive || (_stage == 4 && _pressureBar > TargetMaxBar))
            {
                DrawThinRing(sb, gc, gR + S(1.0f), _leakScanActive ? VanillaGreen * 0.85f : VanillaRed * 0.85f);
            }

            DrawPolyline(sb, _gaugeArcNeutral, sh, VanillaBorder * 0.85f, S(1.4f));
            DrawPolyline(sb, _gaugeArcGreen, sh, VanillaGreen, S(3.2f));
            DrawPolyline(sb, _gaugeArcRed, sh, VanillaRed, S(3.2f));

            float majorT = S(1.8f);
            float minorT = S(1.0f);
            for (int ti = 0; ti <= 25; ti++)
            {
                bool major = ti % 5 == 0;
                Color tkCol = ti == 20 ? VanillaGreen : (major ? VanillaCream : VanillaBorder);
                DrawPixelLine(sb, _gaugeTickStart[ti] + sh, _gaugeTickEnd[ti] + sh, tkCol, major ? majorT : minorT);
            }

            // Visor digital inferior escuro (DigitalFrameDark tingido escuro para alto contraste com DigitalFont).
            Rectangle winRect = UiGeometry.OffsetRect(_gaugeWinRect, (int)sh.X, (int)sh.Y);
            GUIComponentStyle? digitalStyle = MinigameRenderHelpers.GetStyle("DigitalFrameDark");
            if (digitalStyle == null || !MinigameRenderHelpers.DrawStyleNode(sb, digitalStyle, winRect, GUIComponent.ComponentState.None, new Color(54, 66, 64, 255)))
            {
                FillRect(sb, winRect, BoreBg);
                StrokeRect(sb, winRect, VanillaBorder * 0.75f, 1);
            }

            float pressNorm = Math.Clamp(_pressureBar / GaugeMaxBar, 0f, 1f);
            float jitter = (_valveHeld && _pressureBar > 0.5f) ? MathF.Sin(_elapsed * 42f) * 0.012f : 0f;
            float needleAng = GaugeMinAng + Math.Clamp(pressNorm + jitter, 0f, 1f) * GaugeSpanAng;

            Texture2D? devicesTex = GetDevicesAtlasTexture();
            if (devicesTex != null)
            {
                float ptrScale = (gR * 0.80f) / 138f;
                sb.Draw(devicesTex, gc + new Vector2(S(1.6f), S(2.4f)), VanillaMeterPointerSrc, ShadowCol, needleAng, VanillaMeterPointerOrigin, ptrScale, SpriteEffects.None, 0f);
                Color ptrTint = _pressureBar > TargetMaxBar ? Color.Lerp(Color.White, VanillaRed, 0.35f) : Color.White;
                sb.Draw(devicesTex, gc, VanillaMeterPointerSrc, ptrTint, needleAng, VanillaMeterPointerOrigin, ptrScale, SpriteEffects.None, 0f);
            }
            else
            {
                Vector2 needleDir = new Vector2(MathF.Sin(needleAng), -MathF.Cos(needleAng));
                Color needleCol = _pressureBar > TargetMaxBar ? VanillaRed : (_pressureBar >= TargetMinBar ? VanillaGreen : ValveLeverRed);
                DrawPixelLine(sb, gc - needleDir * (gR * 0.16f), gc + needleDir * (gR * 0.74f), needleCol, S(2.1f));
            }

            Sprite? screwSprite = MinigameRenderHelpers.GetStyleSprite("ConnectionPanelScrew");
            if (screwSprite != null)
            {
                MinigameRenderHelpers.DrawNativeSprite(sb, screwSprite, gc, Math.Max(9f, gR * 0.24f), new Color(215, 218, 220, 245), needleAng);
            }
            else
            {
                DrawDisc(sb, gc, S(4.2f), BrassCol);
            }

            if (_leakScanActive)
            {
                float scanNorm = Math.Clamp(_leakScanTimer / HoldDurationSec, 0f, 1f);
                DrawArc(sb, gc, gR + S(4.2f), 0f, scanNorm * MathHelper.TwoPi, 20, VanillaGreen, S(2.4f));
            }
        }

        private void DrawValveShapes(SpriteBatch sb, Vector2 sh, int sxOff, int syOff)
        {
            Vector2 vc = _valveCenter + sh;
            Rectangle box = UiGeometry.OffsetRect(_valveBoxRect, sxOff, syOff);

            // Alojamento da válvula em InnerFrameDark nativo (sem LED).
            var frameDraw = new Rectangle(box.X - 5, box.Y - 6, box.Width + 10, box.Height + 9);
            GUIComponentStyle? innerStyle = MinigameRenderHelpers.GetStyle("InnerFrameDark");
            Color housingTint = _leakScanActive
                ? Color.Lerp(Color.White, VanillaGreen, 0.25f)
                : (_stage == 4 && (_hoverValve || _valveHeld) ? new Color(235, 245, 248, 255) : Color.White);
            if (innerStyle == null || !MinigameRenderHelpers.DrawStyleNode(sb, innerStyle, frameDraw, GUIComponent.ComponentState.None, housingTint))
            {
                FillRect(sb, box, ValveBodyCol);
                StrokeRect(sb, box, VanillaBorder, 1);
            }

            if (_stage == 4 && !_leakScanActive)
            {
                Color accentBorder = _hoverValve || _valveHeld
                    ? VanillaSteelBlue
                    : VanillaAmber * (0.55f + 0.35f * MathF.Sin(_elapsed * 5.6f));
                StrokeRect(sb, box, accentBorder, 1);
            }

            // Corpo cilíndrico metálico interno da válvula de esfera.
            int bodyH = Math.Max(8, (int)(box.Height * 0.38f));
            var bodyRect = new Rectangle(box.X + 4, (int)vc.Y - bodyH / 2, Math.Max(8, box.Width - 8), bodyH);
            FillRect(sb, bodyRect, new Color(46, 52, 54, 230));
            FillRect(sb, new Rectangle(bodyRect.X, bodyRect.Y + 1, bodyRect.Width, Math.Max(1, bodyH / 3)), new Color(88, 96, 94, 150));
            FillRect(sb, new Rectangle(bodyRect.X, bodyRect.Bottom - 2, bodyRect.Width, 2), new Color(16, 18, 20, 210));

            // Manopla metálica vermelha 3D contida DENTRO do bloco (sem colidir com o tubo capilar superior), girando 90°.
            float leverAng = MathHelper.Lerp(-MathHelper.PiOver2, 0f, _valveOpenVisual);
            float maxReach = MathF.Min(box.Height * 0.43f, box.Width * 0.42f);
            float leverScale = maxReach / 144f;
            Color leverTint = _stage < 4
                ? new Color(165, 165, 165, 235)
                : (_leakScanActive ? Color.Lerp(Color.White, VanillaGreen, 0.25f) : (_hoverValve || _valveHeld ? Color.White : new Color(236, 236, 236, 255)));

            sb.Draw(_atlasTex, vc + new Vector2(S(1.5f), S(2.2f)), SrcValveLever, ShadowCol, leverAng, OrigValveLever, leverScale, SpriteEffects.None, 0f);
            sb.Draw(_atlasTex, vc, SrcValveLever, leverTint, leverAng, OrigValveLever, leverScale, SpriteEffects.None, 0f);

            Sprite? screwSprite = MinigameRenderHelpers.GetStyleSprite("ConnectionPanelScrew");
            if (screwSprite != null)
            {
                MinigameRenderHelpers.DrawNativeSprite(sb, screwSprite, vc, Math.Max(9f, S(10f)), new Color(220, 216, 205, 255), leverAng);
            }
            else
            {
                DrawDisc(sb, vc, S(3.5f), BrassCol);
            }
        }

        private void DrawHudTexts(SpriteBatch sb, Rectangle canvasRect, Vector2 sh)
        {
            Color hintCol = _transientTimer > 0f
                ? VanillaRed
                : (_isEnding
                    ? (_endIsSuccess ? VanillaGreen : VanillaRed)
                    : (_leakScanActive
                        || (_stage == 2 && _ptfeSnappedPreview)
                        || (_stage == 4 && _pressureBar >= TargetMinBar && _pressureBar <= TargetMaxBar)
                        ? VanillaGreen
                        : (_stage == 3 && ExpectedOppositeBolt >= 0 ? VanillaAmber : VanillaCream)));

            float maxHdrW = Math.Max(60f, canvasRect.Width - Si(56));
            VanillaUiTheme.DrawLeftText(
                sb, _headerText,
                new Vector2(canvasRect.X + Si(8), canvasRect.Y + Si(4)),
                hintCol, UiFontRole.Body, Scale, maxHdrW, shadow: true);

            Color boreTextCol = _leakScanActive || (_isEnding && _endIsSuccess)
                ? VanillaGreen
                : (_stage == 4 && _pressureBar > TargetMaxBar
                    ? VanillaRed
                    : (_stage < 2 ? VanillaAmber : VanillaCream));
            VanillaUiTheme.DrawCenteredText(sb, _boreText, _flangeCenter + sh, boreTextCol, UiFontRole.Body, Scale, _boreRadius * 1.7f, shadow: true);

            if (_gaugeRadius >= S(24f))
            {
                Color normLblCol = VanillaCream * 0.94f;
                for (int i = 0; i < GaugeMajorVals.Length; i++)
                {
                    VanillaUiTheme.DrawCenteredText(sb, GaugeMajorStrs[i], _gaugeLabelPos[i] + sh,
                        GaugeMajorVals[i] == 20 ? VanillaGreen : normLblCol, UiFontRole.Caption, Scale * 0.85f, shadow: true);
                }
            }

            Color gCol = _pressureBar >= TargetMinBar && _pressureBar <= TargetMaxBar
                ? VanillaGreen
                : (_pressureBar > TargetMaxBar ? VanillaRed : VanillaCream);
            VanillaUiTheme.DrawCenteredText(
                sb, _gaugeText,
                new Vector2(_gaugeCenter.X + sh.X, _gaugeWinRect.Center.Y + sh.Y),
                gCol, UiFontRole.Digital, Scale * 0.80f, Math.Max(20f, _gaugeWinRect.Width - 6f), shadow: false);

            string valveLabel = _leakScanActive
                ? _valveLabelLocked
                : (_valveHeld ? _valveLabelOpen : _valveLabelShut);
            Color vCol = _leakScanActive
                ? VanillaGreen
                : (_valveHeld ? VanillaSteelBlue : (_stage == 4 ? VanillaAmber : VanillaTextDim));
            VanillaUiTheme.DrawCenteredText(
                sb, valveLabel,
                new Vector2(_valveCenter.X + sh.X, _valveBoxRect.Bottom + sh.Y + Math.Max(7, Si(9))),
                vCol, UiFontRole.Caption, Scale, _valveBoxRect.Width + Si(12), shadow: true);
        }

        private void DrawFloatingPtfe(SpriteBatch sb, Vector2 sh)
        {
            Vector2 pPos = _ptfePos + sh;
            float ease = 1f - MathF.Pow(1f - _ptfePopAnim, 3f);
            float sc = (_ptfeSnappedPreview ? 1.03f : 1.16f) * MathHelper.Lerp(0.75f, 1f, ease);
            float ringScale = _gasketScale * sc;
            float shOff = _ptfeSnappedPreview ? S(2.0f) : S(4.5f);

            DrawRing(sb, pPos + new Vector2(shOff * 0.7f, shOff), ringScale, ShadowCol);
            sb.Draw(_atlasTex, pPos, SrcPtfeGasket, Color.White, 0f, OrigDisc, ringScale, SpriteEffects.None, 0f);
            if (_ptfeSnappedPreview)
            {
                DrawThinRing(sb, pPos, _gasketOuterRadius * sc, VanillaGreen * 0.85f);
            }
        }

        private void DrawParticles(SpriteBatch sb, Vector2 sh)
        {
            if (_activeParticleCount <= 0) return;

            Vector2 origin = _layoutOrigin + sh;
            for (int i = 0; i < MaxParticles; i++)
            {
                ref Particle p = ref _particles[i];
                if (!p.Active) continue;

                float fade = 1f - p.Age / p.Life;
                Vector2 pos = origin + p.Pos;
                if (p.Kind == 1 || p.Kind == 4)
                {
                    float r = p.Size * (1f + p.Age * 2.2f);
                    Color c = (p.Kind == 4 ? SteamCol : MistCol) * (fade * (p.Kind == 4 ? 0.48f : 0.38f));
                    DrawDisc(sb, pos, r, c);
                }
                else if (p.Kind == 0)
                {
                    float sz = MathF.Max(2.2f, p.Size * 1.15f);
                    sb.Draw(_atlasTex, pos, SrcCrustVars[i & 3], Color.White * fade, p.Age * 7.5f + i, OrigChunk, sz / 64f, SpriteEffects.None, 0f);
                }
                else
                {
                    Color c = (p.Kind == 3 ? VanillaRed : VanillaGreen) * fade;
                    DrawDisc(sb, pos, p.Size * 0.65f, c);
                }
            }
        }

        private void DrawVanillaStepStrip(SpriteBatch sb, int sxOff, int syOff)
        {
            bool successEnd = _isEnding && _endIsSuccess;
            int barH = Math.Max(2, Si(2));
            int maxIcon = Math.Max(10, Si(18));

            MinigameRenderHelpers.DrawVanillaDivider(
                sb,
                new Rectangle(_stripRect.X + sxOff, _stripRect.Y + syOff - Si(4), _stripRect.Width, 2),
                vertical: false);

            GUIComponentStyle? slotStyle = MinigameRenderHelpers.GetStyle("InnerFrameDark");

            for (int i = 0; i < 5; i++)
            {
                Rectangle cell = UiGeometry.OffsetRect(_stripCells[i], sxOff, syOff);
                bool done = _stage > i || successEnd;
                bool active = _stage == i && !_isEnding;

                if (slotStyle != null)
                {
                    var expanded = new Rectangle(cell.X - 4, cell.Y - 4, cell.Width + 8, cell.Height + 7);
                    Color tint = done ? new Color(180, 224, 186, 255) : (active ? Color.White : new Color(155, 162, 162, 220));
                    MinigameRenderHelpers.DrawStyleNode(sb, slotStyle, expanded, GUIComponent.ComponentState.None, tint);
                }
                else
                {
                    Color fill = done ? SlotDone : (active ? SlotActive : SlotFill);
                    FillRect(sb, cell, fill);
                    StrokeRect(sb, cell, active ? (i == 4 ? VanillaSteelBlue : VanillaAmber) : VanillaBorder * 0.6f, 1);
                }

                if (active || done)
                {
                    Color barCol = done ? VanillaGreen : (i == 4 ? VanillaSteelBlue : VanillaAmber);
                    FillRect(sb, new Rectangle(cell.X + 2, cell.Bottom - barH - 1, Math.Max(1, cell.Width - 4), barH), barCol);
                }

                int iconSize = Math.Clamp(cell.Height - Si(6), 10, maxIcon);
                int iconCenterX = _stripShowText
                    ? cell.X + (int)MathF.Round(MathF.Min(cell.Height * 0.58f, Si(15)))
                    : cell.Center.X;
                Vector2 iconCenter = new Vector2(iconCenterX, cell.Center.Y - (active ? 1f : 0f));

                if (i == 2)
                {
                    Color ptfeIconCol = done ? Color.Lerp(Color.White, VanillaGreen, 0.35f) : (active ? Color.White : new Color(155, 164, 162, 210));
                    sb.Draw(_atlasTex, iconCenter, SrcPtfeGasket, ptfeIconCol, 0f, OrigDisc, (iconSize * 0.50f) / (256f * 0.406f), SpriteEffects.None, 0f);
                }
                else if (IsSpriteValid(_stepIcons[i]))
                {
                    Rectangle src = _stepIcons[i].SourceRect;
                    float fit = (iconSize * 0.96f) / MathF.Max(src.Width, src.Height);
                    Color baseCol = _stepIconColors[i];
                    Color tint = done
                        ? new Color((byte)(baseCol.R * 0.55f), (byte)Math.Min(255f, baseCol.G * 0.85f), (byte)(baseCol.B * 0.55f), (byte)205)
                        : (active ? baseCol : new Color((byte)(baseCol.R * 0.55f), (byte)(baseCol.G * 0.55f), (byte)(baseCol.B * 0.55f), (byte)155));
                    sb.Draw(_stepIcons[i].Texture, iconCenter, src, tint, 0f,
                        new Vector2(src.Width * 0.5f, src.Height * 0.5f), fit, SpriteEffects.None, 0f);
                }
                else
                {
                    Color fallbackCol = done ? VanillaGreen : (active ? VanillaAmber : VanillaTextDim);
                    int r = Math.Max(2, iconSize / 4);
                    StrokeRect(sb, new Rectangle((int)iconCenter.X - r, (int)iconCenter.Y - r, r * 2, r * 2), fallbackCol, 1);
                }

                if (_stripShowText)
                {
                    Color lCol = done ? VanillaGreen * 0.85f : (active ? VanillaCream : VanillaTextDim);
                    float leftPad = Math.Min(cell.Height * 0.98f, Si(22));
                    float textCenterX = cell.X + leftPad + (cell.Width - leftPad) * 0.5f;
                    DrawCrispCenteredText(sb, _stepLabels[i], new Vector2(textCenterX, cell.Center.Y), lCol, _stripScale);
                }
            }
        }

        private void DrawCursorToolSprite(SpriteBatch sb, Sprite sprite, Color spriteBaseCol, bool isScraper, int sxOff, int syOff)
        {
            Vector2 sh = new Vector2(sxOff, syOff);
            Vector2 tipPos = _cursorScreen + sh;
            Vector2 outDir = tipPos - (_flangeCenter + sh);
            if (outDir.LengthSquared() < 1f) outDir = new Vector2(InvSqrt2, -InvSqrt2);
            else outDir.Normalize();

            if (isScraper && _toolContactActive)
            {
                Vector2 tan = new Vector2(-outDir.Y, outDir.X);
                tipPos += outDir * S(1.4f) + tan * _toolJitter;
            }

            if (!isScraper && _pointerDown)
            {
                float baseAng = MathF.Atan2(-outDir.Y, -outDir.X);
                float coneLen = S(22f);
                float thick = S(2.2f);
                for (int ray = -2; ray <= 2; ray++)
                {
                    float a = baseAng + ray * 0.14f + MathF.Sin(_elapsed * 34f + ray) * 0.03f;
                    Vector2 end = tipPos + new Vector2(MathF.Cos(a), MathF.Sin(a)) * coneLen;
                    float alpha = ray == 0 ? 0.28f : (Math.Abs(ray) == 1 ? 0.18f : 0.10f);
                    DrawPixelLine(sb, tipPos, end, MistCol * alpha, thick);
                }
            }

            float drawRot = MathF.Atan2(outDir.Y, outDir.X) + MathF.PI;
            SpriteEffects fx = outDir.X >= 0f ? SpriteEffects.FlipVertically : SpriteEffects.None;

            if (IsSpriteValid(sprite))
            {
                Rectangle src = sprite.SourceRect;
                float targetLen = isScraper ? S(44f) : S(46f);
                float scale = targetLen / MathF.Max(src.Width, src.Height);
                Vector2 origin = new Vector2(src.Width * 0.88f, src.Height * 0.50f);
                Color tint = new Color(
                    (byte)Math.Clamp(spriteBaseCol.R * 0.90f, 0f, 255f),
                    (byte)Math.Clamp(spriteBaseCol.G * 0.90f, 0f, 255f),
                    (byte)Math.Clamp(spriteBaseCol.B * 0.88f, 0f, 255f),
                    (byte)255);

                sb.Draw(sprite.Texture, tipPos + new Vector2(S(2f), S(3f)), src, ShadowCol, drawRot, origin, scale, fx, 0f);
                sb.Draw(sprite.Texture, tipPos, src, tint, drawRot, origin, scale, fx, 0f);
            }
            else
            {
                Vector2 handleEnd = tipPos + outDir * S(24f);
                Vector2 mid = tipPos + outDir * S(11f);
                DrawPixelLine(sb, tipPos, mid, new Color(172, 178, 180), S(isScraper ? 5.5f : 6.0f));
                DrawPixelLine(sb, mid, handleEnd, isScraper ? new Color(108, 72, 46) : new Color(72, 92, 102), S(6.5f));
            }
        }

        private void DrawWrenchOverlay(SpriteBatch sb, int sxOff, int syOff)
        {
            int boltIdx;
            bool recoilRed = false;
            float angle;

            if (_wrenchRecoilTimer > 0f && _recoilBolt >= 0)
            {
                boltIdx = _recoilBolt;
                recoilRed = true;
                angle = WrenchBaseAngles[boltIdx] - 0.30f * (_wrenchRecoilTimer / 0.34f);
            }
            else if (_activeBolt >= 0)
            {
                boltIdx = _activeBolt;
                angle = WrenchBaseAngles[boltIdx] + _boltTorque[boltIdx] * MathHelper.PiOver2;
            }
            else if (_hoveredBolt >= 0)
            {
                boltIdx = _hoveredBolt;
                angle = WrenchBaseAngles[boltIdx] + _boltTorque[boltIdx] * MathHelper.PiOver2;
            }
            else
            {
                return;
            }

            Vector2 pivot = _boltCenters[boltIdx] + new Vector2(sxOff, syOff);
            float wrenchLen = _boltCircleRadius * 1.48f;

            if (IsSpriteValid(_wrenchWorldSprite))
            {
                Rectangle src = _wrenchWorldSprite.SourceRect;
                float scale = wrenchLen / MathF.Max(src.Width, src.Height);
                Vector2 origin = new Vector2(src.Width * 0.84f, src.Height * 0.50f);
                float drawRot = angle + MathF.PI;
                Color tint = recoilRed
                    ? VanillaRed
                    : new Color(
                        (byte)Math.Clamp(_wrenchWorldColor.R * 0.90f, 0f, 255f),
                        (byte)Math.Clamp(_wrenchWorldColor.G * 0.90f, 0f, 255f),
                        (byte)Math.Clamp(_wrenchWorldColor.B * 0.88f, 0f, 255f),
                        (byte)255);

                sb.Draw(_wrenchWorldSprite.Texture, pivot + new Vector2(S(2f), S(3f)), src, ShadowCol, drawRot, origin, scale, SpriteEffects.None, 0f);
                sb.Draw(_wrenchWorldSprite.Texture, pivot, src, tint, drawRot, origin, scale, SpriteEffects.None, 0f);
            }
            else
            {
                Vector2 dir = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
                Vector2 end = pivot + dir * wrenchLen * 0.82f;
                DrawPixelLine(sb, pivot + new Vector2(S(2f), S(3f)), end + new Vector2(S(2f), S(3f)), ShadowCol, S(7f));
                DrawPixelLine(sb, pivot, end, recoilRed ? VanillaRed : new Color(152, 158, 160), S(5.5f));
                DrawPixelLine(sb, pivot + dir * (wrenchLen * 0.52f), end, recoilRed ? VanillaRed : new Color(84, 88, 90), S(6.8f));
            }
        }

        private void FillRect(SpriteBatch sb, Rectangle rect, Color color)
            => sb.Draw(_atlasTex, rect, SrcPixel, color);

        private void StrokeRect(SpriteBatch sb, Rectangle rect, Color color, int thickness)
        {
            int t = Math.Max(1, thickness);
            sb.Draw(_atlasTex, new Rectangle(rect.X, rect.Y, rect.Width, t), SrcPixel, color);
            sb.Draw(_atlasTex, new Rectangle(rect.X, rect.Bottom - t, rect.Width, t), SrcPixel, color);
            sb.Draw(_atlasTex, new Rectangle(rect.X, rect.Y + t, t, Math.Max(0, rect.Height - t * 2)), SrcPixel, color);
            sb.Draw(_atlasTex, new Rectangle(rect.Right - t, rect.Y + t, t, Math.Max(0, rect.Height - t * 2)), SrcPixel, color);
        }

        private void DrawDisc(SpriteBatch sb, Vector2 center, float radius, Color color)
        {
            if (radius <= 0.1f) return;
            sb.Draw(_atlasTex, center, SrcDisc, color, 0f, OrigDisc, radius / 122f, SpriteEffects.None, 0f);
        }

        private void DrawRing(SpriteBatch sb, Vector2 center, float scale, Color color)
        {
            if (scale <= 0.01f) return;
            sb.Draw(_atlasTex, center, SrcRing, color, 0f, OrigDisc, scale, SpriteEffects.None, 0f);
        }

        private void DrawThinRing(SpriteBatch sb, Vector2 center, float radius, Color color)
        {
            if (radius <= 0.5f) return;
            sb.Draw(_atlasTex, center, SrcThinRing, color, 0f, OrigDisc, radius / (256f * 0.455f), SpriteEffects.None, 0f);
        }

        private void DrawPolyline(SpriteBatch sb, Vector2[] pts, Vector2 sh, Color color, float thickness)
        {
            if (pts == null || pts.Length < 2) return;
            Vector2 prev = pts[0] + sh;
            for (int i = 1; i < pts.Length; i++)
            {
                Vector2 cur = pts[i] + sh;
                DrawPixelLine(sb, prev, cur, color, thickness);
                prev = cur;
            }
        }

        private void DrawArc(SpriteBatch sb, Vector2 center, float radius, float startAng, float endAng, int segments, Color color, float thickness)
        {
            if (segments < 1 || endAng <= startAng + 0.001f) return;
            float step = (endAng - startAng) / segments;
            float cs = MathF.Cos(step);
            float sn = MathF.Sin(step);
            float dx = MathF.Sin(startAng) * radius;
            float dy = -MathF.Cos(startAng) * radius;
            Vector2 prev = new Vector2(center.X + dx, center.Y + dy);
            for (int i = 1; i <= segments; i++)
            {
                float ndx = dx * cs - dy * sn;
                float ndy = dx * sn + dy * cs;
                dx = ndx;
                dy = ndy;
                Vector2 cur = new Vector2(center.X + dx, center.Y + dy);
                DrawPixelLine(sb, prev, cur, color, thickness);
                prev = cur;
            }
        }

        private void DrawPixelLine(SpriteBatch sb, Vector2 a, Vector2 b, Color color, float thickness)
        {
            Vector2 delta = b - a;
            float len = delta.Length();
            if (len < 0.4f) return;
            sb.Draw(_atlasTex, a, SrcPixel, color, MathF.Atan2(delta.Y, delta.X), OrigLine, new Vector2(len, thickness), SpriteEffects.None, 0f);
        }

        private static void BuildArcPoints(Vector2[] dst, Vector2 center, float radius, float startAng, float endAng)
        {
            int segs = dst.Length - 1;
            float step = (endAng - startAng) / segs;
            float cs = MathF.Cos(step);
            float sn = MathF.Sin(step);
            float dx = MathF.Sin(startAng) * radius;
            float dy = -MathF.Cos(startAng) * radius;
            dst[0] = new Vector2(center.X + dx, center.Y + dy);
            for (int i = 1; i <= segs; i++)
            {
                float ndx = dx * cs - dy * sn;
                float ndy = dx * sn + dy * cs;
                dx = ndx;
                dy = ndy;
                dst[i] = new Vector2(center.X + dx, center.Y + dy);
            }
        }

        private static float DistToSegmentSq(float px, float py, float ax, float ay, float bx, float by)
        {
            float vx = bx - ax, vy = by - ay;
            float wx = px - ax, wy = py - ay;
            float lenSq = vx * vx + vy * vy;
            if (lenSq < 1e-6f) return wx * wx + wy * wy;
            float t = Math.Clamp((wx * vx + wy * vy) / lenSq, 0f, 1f);
            float dx = px - (ax + t * vx);
            float dy = py - (ay + t * vy);
            return dx * dx + dy * dy;
        }

        private void UpdateLayout(Rectangle canvas)
        {
            if (canvas == Rectangle.Empty ||
                (canvas == _lastCanvasRect && MathF.Abs(Scale - _lastLayoutScale) < 0.001f))
            {
                return;
            }
            _lastCanvasRect = canvas;
            _lastLayoutScale = Scale;

            _layoutOrigin = new Vector2(canvas.X, canvas.Y);

            int pad = Math.Max(6, Si(8));
            int headerH = Math.Max(18, Si(20));

            int stripH = Math.Clamp((int)(canvas.Height * 0.115f), Si(20), Si(30));
            _stripRect = new Rectangle(
                canvas.X + pad,
                canvas.Bottom - pad - stripH,
                Math.Max(Si(80), canvas.Width - pad * 2),
                stripH);

            int cellGap = Math.Max(3, Si(3));
            int cellW = (_stripRect.Width - cellGap * 4) / 5;
            for (int i = 0; i < 5; i++)
            {
                int cx = _stripRect.X + i * (cellW + cellGap);
                int cw = i == 4 ? (_stripRect.Right - cx) : cellW;
                _stripCells[i] = new Rectangle(cx, _stripRect.Y, Math.Max(6, cw), _stripRect.Height);
            }
            _stripScale = Math.Clamp(_stripRect.Height / 42f, 0.42f, 0.54f);
            _stripShowText = _stripCells[0].Width >= Si(58);
            _headerScale = Math.Clamp(0.64f * Scale, 0.55f * Scale, 0.72f * Scale) * 0.92f;

            int workTop = canvas.Y + headerH + Si(4);
            int workBot = _stripRect.Top - Math.Max(8, Si(10));
            float workH = MathF.Max(S(72f), workBot - workTop);
            float workW = MathF.Max(S(140f), canvas.Width - pad * 2);

            int rightW = Math.Clamp((int)(workW * 0.35f), Si(94), Si(190));
            int rightLeft = canvas.Right - pad - rightW;
            float rightCX = rightLeft + rightW * 0.5f;

            _gaugeRadius = Math.Clamp(MathF.Min((rightW - Si(10)) * 0.46f, (workH - Si(16)) * 0.33f), S(24f), S(70f));
            _gaugeCenter = new Vector2(rightCX, workTop + S(6f) + _gaugeRadius);
            _gaugeTickTextScale = Math.Clamp(_gaugeRadius / 78f, 0.46f, 0.62f);
            _gaugeReadoutScale = Math.Clamp(_gaugeRadius / 62f, 0.48f, 0.70f);
            _valveLblScale = Math.Clamp(_gaugeRadius / 78f, 0.48f, 0.60f);

            int winW = Math.Max(32, (int)(_gaugeRadius * 0.80f));
            int winH = Math.Max(15, (int)(_gaugeRadius * 0.34f));
            _gaugeWinRect = new Rectangle((int)_gaugeCenter.X - winW / 2, (int)(_gaugeCenter.Y + _gaugeRadius * 0.48f) - winH / 2, winW, winH);

            float arcR = _gaugeRadius * 0.80f;
            BuildArcPoints(_gaugeArcNeutral, _gaugeCenter, arcR, GaugeMinAng, GaugeTargetMinAng);
            BuildArcPoints(_gaugeArcGreen, _gaugeCenter, arcR, GaugeTargetMinAng, GaugeTargetMaxAng);
            BuildArcPoints(_gaugeArcRed, _gaugeCenter, arcR, GaugeReliefAng, GaugeMaxAng);

            float outerTickR = _gaugeRadius * 0.77f;
            for (int ti = 0; ti <= 25; ti++)
            {
                bool major = ti % 5 == 0;
                float innerR = _gaugeRadius * (major ? 0.63f : 0.71f);
                Vector2 dir = new Vector2(TickSin[ti], TickCos[ti]);
                _gaugeTickStart[ti] = _gaugeCenter + dir * innerR;
                _gaugeTickEnd[ti] = _gaugeCenter + dir * outerTickR;
            }

            float lblR = _gaugeRadius * 0.51f;
            for (int i = 0; i < GaugeMajorVals.Length; i++)
            {
                int ti = GaugeMajorVals[i];
                _gaugeLabelPos[i] = _gaugeCenter + new Vector2(TickSin[ti] * lblR, TickCos[ti] * lblR);
            }

            _valveHalfH = Math.Clamp(workH * 0.135f, S(16f), S(24f));
            _valveHalfW = Math.Clamp(rightW * 0.36f, S(24f), S(40f));
            _valveLeverLen = MathF.Min(_valveHalfW, _valveHalfH) * 0.90f;
            float valveMinY = _gaugeCenter.Y + _gaugeRadius + _valveHalfH + S(12f);
            float valveMaxLimit = MathF.Max(valveMinY, workBot - _valveHalfH - S(16f));
            float valveTargetY = workBot - S(20f) - _valveHalfH;
            _valveCenter = new Vector2(rightCX, Math.Clamp(valveTargetY, valveMinY, valveMaxLimit));

            int vBoxW = Math.Max(30, (int)(_valveHalfW * 1.88f));
            int vBoxH = Math.Max(24, (int)(_valveHalfH * 1.72f));
            _valveBoxRect = new Rectangle((int)_valveCenter.X - vBoxW / 2, (int)_valveCenter.Y - vBoxH / 2, vBoxW, vBoxH);
            int padF = Si(5);
            _valveFramePadRect = new Rectangle(_valveBoxRect.X - padF, _valveBoxRect.Y - padF, _valveBoxRect.Width + padF * 2, _valveBoxRect.Height + padF * 2);
            _valveHitRect = new Rectangle(
                (int)(_valveCenter.X - _valveHalfW - S(7f)),
                (int)(_valveCenter.Y - _valveHalfH - S(9f)),
                (int)((_valveHalfW + S(7f)) * 2f),
                (int)((_valveHalfH + S(9f)) * 2f));

            float pipeGap = Math.Clamp(workW * 0.06f, S(16f), S(36f));
            float bayLeft = canvas.X + pad;
            float bayRight = rightLeft - pipeGap;
            float bayW = MathF.Max(S(64f), bayRight - bayLeft);

            float maxRByH = (workH - S(24f)) * 0.5f;
            float maxRByW = (bayW - S(20f)) * 0.5f;
            _flangeRadius = Math.Clamp(MathF.Min(maxRByH, maxRByW), S(26f), S(82f));

            float reliefReserve = S(8f);
            float flangeY = workTop + reliefReserve + (workH - reliefReserve) * 0.5f;
            _flangeCenter = new Vector2(0.5f * (bayLeft + bayRight), flangeY);

            _boltCircleRadius = _flangeRadius * 0.74f;
            _boltRadius = Math.Clamp(_flangeRadius * 0.145f, S(6.5f), S(14.5f));
            float hitR = _boltRadius + S(8f);
            _boltHitRadiusSq = hitR * hitR;
            _washerRadius = _boltRadius * 1.24f;
            _hexScale = (_boltRadius * 1.92f) / 128f;

            _gasketOuterRadius = _flangeRadius * 0.51f;
            _gasketInnerRadius = _flangeRadius * 0.39f;
            _midGasketRadius = 0.5f * (_gasketInnerRadius + _gasketOuterRadius);
            _gasketScale = _midGasketRadius / (256f * 0.406f);
            _stepRingRadius = (_gasketOuterRadius + _boltCircleRadius - _boltRadius * 1.2f) * 0.5f;
            _boreRadius = _flangeRadius * 0.355f;
            _boreScale = Math.Clamp(_boreRadius / 28f, 0.56f, 0.80f);

            float gasketSpan = _gasketOuterRadius - _gasketInnerRadius;
            _ptfeDashThick = MathF.Max(2.0f, gasketSpan * 0.32f);
            float scrapeR = gasketSpan * 1.45f + S(10f);
            float degreaseR = gasketSpan * 1.65f + S(12f);
            _scrapeHitRadiusSq = scrapeR * scrapeR;
            _degreaseHitRadiusSq = degreaseR * degreaseR;
            float snapR = _flangeRadius * 0.78f;
            float clickR = _flangeRadius * 1.05f;
            _ptfeSnapRadiusSq = snapR * snapR;
            _ptfeClickRadiusSq = clickR * clickR;

            for (int i = 0; i < 4; i++)
            {
                _boltCenters[i] = _flangeCenter + BoltDirs[i] * _boltCircleRadius;
            }
            for (int i = 0; i < ChunkCount; i++)
            {
                _chunkPositions[i] = _flangeCenter + new Vector2(ChunkCos[i], ChunkSin[i]) * _midGasketRadius;
            }

            _reliefBasePos = new Vector2(_flangeCenter.X, _flangeCenter.Y - _flangeRadius);
            _reliefVentPos = new Vector2(_flangeCenter.X, _flangeCenter.Y - _flangeRadius - S(8f));

            _pipeValveEnd = new Vector2(_valveBoxRect.Left, _valveCenter.Y);
            _pipeFlangeEnd = new Vector2(_flangeCenter.X + _flangeRadius - S(1.5f), _flangeCenter.Y);
            float elbowX = 0.5f * (_pipeFlangeEnd.X + rightLeft);
            _pipeC1 = new Vector2(elbowX, _pipeValveEnd.Y);
            _pipeC2 = new Vector2(elbowX, _pipeFlangeEnd.Y);
            _capA = new Vector2(_gaugeCenter.X, _gaugeCenter.Y + _gaugeRadius);
            _capB = new Vector2(_gaugeCenter.X, _valveBoxRect.Top);

            _pipeThickness = Math.Clamp(_flangeRadius * 0.11f, 4.5f, 9.5f);
            _pipeOuterThick = _pipeThickness + S(2.0f);
            _pipeInnerThick = MathF.Max(2.0f, _pipeThickness * 0.34f);

            int nutW = Math.Max(5, Si(6));
            int nutH = Math.Max(7, (int)(_pipeOuterThick + S(3.5f)));
            _pipeNutFlange = new Rectangle((int)_pipeFlangeEnd.X - 1, (int)_pipeFlangeEnd.Y - nutH / 2, nutW, nutH);
            _pipeNutValve = new Rectangle((int)_pipeValveEnd.X - nutW + 1, (int)_pipeValveEnd.Y - nutH / 2, nutW, nutH);

            _pipeLen1 = MathF.Abs(_pipeValveEnd.X - elbowX);
            _pipeLen2 = MathF.Abs(_pipeValveEnd.Y - _pipeFlangeEnd.Y);
            _pipeLen3 = MathF.Abs(elbowX - _pipeFlangeEnd.X);
            _pipeTotalLen = MathF.Max(1f, _pipeLen1 + _pipeLen2 + _pipeLen3);
        }

        public void Dispose()
        {
        }

        internal static void DisposeStaticTextures()
        {
            if (_atlasTex != null && !_atlasTex.IsDisposed) _atlasTex.Dispose();
            if (_grimeRingTex != null && !_grimeRingTex.IsDisposed) _grimeRingTex.Dispose();
            _atlasTex = null!;
            _grimeRingTex = null!;
            _baseCrustRing = null!;
            _baseOilRing = null!;
            _grimeWorkBuf = null!;
            _grimeErodeNoise = null!;
            _grimeSectorIdx = null!;
            _grimeSectorBlend = null!;
            _grimeActivePixels = null!;
            _texDevice = null!;
            _stepCellSprite = null!;
            _vanillaStylesResolved = false;
            Array.Clear(_stepIcons, 0, _stepIcons.Length);
            _scraperWorldSprite = null!;
            _sprayerWorldSprite = null!;
            _wrenchWorldSprite = null!;
            _itemSpritesResolved = false;
        }
    }
}
#endif
