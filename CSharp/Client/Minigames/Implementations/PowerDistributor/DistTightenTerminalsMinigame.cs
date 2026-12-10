#if CLIENT
using System;
using System.IO;
using System.Linq;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using RepairTasksEvolved.Client.UI;
using RepairTasksEvolved.Core;

namespace RepairTasksEvolved.Client.Minigames.Implementations.PowerDistributor
{
    /// <summary>
    /// Minigame SoftStarter Heatsink Installation: fixa o conjunto SSR + dissipador
    /// na placa traseira dentro do painel elétrico usando sequência cruzada 1 -> 3 -> 2 -> 4.
    /// </summary>
    public sealed class DistTightenTerminalsMinigame : RepairMinigameBase, IDisposable
    {
        // Numeração dos cantos no sentido horário:
        // 0 = Parafuso 1 (Sup-Esq)
        // 1 = Parafuso 2 (Sup-Dir)
        // 2 = Parafuso 3 (Inf-Dir)
        // 3 = Parafuso 4 (Inf-Esq)
        // Ordem cruzada em X: 1 -> 3 -> 2 -> 4
        private static readonly int[] CrossOrder = { 0, 2, 1, 3 };

        // Frações relativas ao retângulo do corpo do SsrHeatsinkAssembly.png (1136x848 em 1536x1024),
        // ajustadas horizontalmente para o centro exato dos 4 furos das orelhas
        private static readonly Vector2[] NormalizedBoltOffsets =
        {
            new Vector2(0.0693f, 0.0943f), // #1 Sup-Esq
            new Vector2(0.9307f, 0.0943f), // #2 Sup-Dir
            new Vector2(0.9307f, 0.9340f), // #3 Inf-Dir
            new Vector2(0.0693f, 0.9340f), // #4 Inf-Esq
        };

        private static bool _assetsCached;
        private static Texture2D? _cachedPanelTexture;
        private static Texture2D? _cachedHeatsinkTexture;
        private static Texture2D? _cachedScrewdriverTexture;
        private static Sprite? _cachedStyleScrewSprite;
        private static bool _fallbackScrewCreated;

        private readonly float[] _decorativeMaxTorqueNm = new float[4];
        private readonly float[] _boltProgress = new float[4];     // 0.0 (solto) -> 1.0 (apertado até o final)
        private readonly bool[] _boltCompleted = new bool[4];
        private readonly float[] _boltSeatAnim = new float[4];
        private readonly Vector2[] _boltCenters = new Vector2[4];

        private int _sequenceStep; // 0..3 apontando para CrossOrder[_sequenceStep]
        private int _activeBolt = -1;
        private bool _wasSpaceHolding;
        private float _screwdriverTwistTime;
        private float _ratchetTickAccumulator;
        private float _seatingVisualProgress; // 0.0 (solto) -> 1.0 (assentado na placa)
        private float _seatingPulseTimer;

        protected override void OnInitialize()
        {
            EnsureAssetsLoaded();

            float[] nominalTorques = { 22.0f, 24.5f, 23.5f, 25.0f };
            int offset = Rng.Next(0, 4);

            for (int i = 0; i < 4; i++)
            {
                _decorativeMaxTorqueNm[i] = nominalTorques[(i + offset) % 4];
                _boltProgress[i] = 0f;
                _boltCompleted[i] = false;
                _boltSeatAnim[i] = 0f;
            }

            _sequenceStep = 0;
            _activeBolt = -1;
            _wasSpaceHolding = false;
            _screwdriverTwistTime = 0f;
            _ratchetTickAccumulator = 0f;
            _seatingVisualProgress = 0f;
            _seatingPulseTimer = 0f;

            UpdateStatusReadout();
        }

        private static void EnsureAssetsLoaded()
        {
            if (!_assetsCached)
            {
                string modRoot = PluginEntry.GetModRootDirectory();

                string panelPath = Path.Combine(modRoot, "Sprites", "PowerDistributor", "ElectricPanelOpenedCropped.png");
                if (!File.Exists(panelPath))
                {
                    panelPath = Path.Combine(modRoot, "Sprites", "PowerDistributor", "ElectricPanelOpenedCropped.jpg");
                }
                if (!File.Exists(panelPath))
                {
                    panelPath = Path.Combine(modRoot, "Sprites", "PowerDistributor", "ElectricPanelOpened.png");
                }
                if (File.Exists(panelPath))
                {
                    _cachedPanelTexture = TextureLoader.FromFile(panelPath, compress: false);
                }

                string heatsinkPath = Path.Combine(modRoot, "Sprites", "PowerDistributor", "SsrHeatsinkAssembly.png");
                if (File.Exists(heatsinkPath))
                {
                    _cachedHeatsinkTexture = TextureLoader.FromFile(heatsinkPath, compress: false);
                }

                string? screwdriverPath = FindTextureFile(
                    modRoot,
                    "screwdriver.png",
                    Path.Combine("Sprites", "Cursors", "screwdriver.png"),
                    Path.Combine("Sprites", "Tools", "screwdriver.png"),
                    Path.Combine("Sprites", "UI", "screwdriver.png"),
                    Path.Combine("Sprites", "Common", "screwdriver.png"),
                    Path.Combine("Sprites", "PowerDistributor", "screwdriver.png"),
                    Path.Combine("Sprites", "screwdriver.png"));

                if (!string.IsNullOrEmpty(screwdriverPath) && File.Exists(screwdriverPath))
                {
                    _cachedScrewdriverTexture = TextureLoader.FromFile(screwdriverPath, compress: false);
                }

                _assetsCached = true;
            }

            if (_cachedStyleScrewSprite == null)
            {
                _cachedStyleScrewSprite = ResolveScrewSpriteFromStyleXml();
            }
        }

        private static Sprite? ResolveScrewSpriteFromStyleXml()
        {
            GUIComponentStyle? style = GUIStyle.GetComponentStyle("ConnectionPanelScrew".ToIdentifier());
            if (style != null)
            {
                Sprite? defaultSprite = style.GetDefaultSprite();
                if (defaultSprite != null)
                {
                    return defaultSprite;
                }

                if (style.Sprites != null)
                {
                    foreach (var pair in style.Sprites)
                    {
                        UISprite? candidate = pair.Value?.FirstOrDefault(s => s?.Sprite != null);
                        if (candidate?.Sprite != null)
                        {
                            return candidate.Sprite;
                        }
                    }
                }
            }

            if (!_fallbackScrewCreated)
            {
                _fallbackScrewCreated = true;
                try
                {
                    return new Sprite("Content/UI/UIAtlasDevices.png", new Rectangle(88, 92, 45, 45), new Vector2(0.5f, 0.5f));
                }
                catch
                {
                }
            }

            return null;
        }

        private static string? FindTextureFile(string modRoot, string fileName, params string[] preferredRelativePaths)
        {
            foreach (string relPath in preferredRelativePaths)
            {
                string fullPath = Path.Combine(modRoot, relPath);
                if (File.Exists(fullPath))
                {
                    return fullPath;
                }
            }

            string spritesDir = Path.Combine(modRoot, "Sprites");
            if (Directory.Exists(spritesDir))
            {
                try
                {
                    return Directory.EnumerateFiles(spritesDir, fileName, SearchOption.AllDirectories).FirstOrDefault();
                }
                catch
                {
                }
            }

            return null;
        }

        private int ExpectedBoltIndex => _sequenceStep < 4 ? CrossOrder[_sequenceStep] : -1;

        private bool IsBoltVisible(int boltIndex)
        {
            return _boltCompleted[boltIndex] || boltIndex == ExpectedBoltIndex;
        }

        public override void Update(float deltaTime, Rectangle canvasRect, Vector2 mousePos)
        {
            if (_seatingPulseTimer > 0f)
            {
                _seatingPulseTimer = Math.Max(0f, _seatingPulseTimer - deltaTime);
            }

            float targetSeating = Math.Clamp(_sequenceStep / 4f, 0f, 1f);
            _seatingVisualProgress = MathHelper.Lerp(_seatingVisualProgress, targetSeating, Math.Clamp(deltaTime * 9f, 0f, 1f));

            for (int i = 0; i < 4; i++)
            {
                float targetSeat = _boltCompleted[i] ? 1f : _boltProgress[i] * 0.75f;
                _boltSeatAnim[i] = MathHelper.Lerp(_boltSeatAnim[i], targetSeat, Math.Clamp(deltaTime * 14f, 0f, 1f));
            }

            bool primaryDown = IsPrimaryMouseDown();
            bool mouseHeld = _activeBolt >= 0 && primaryDown;
            int expected = ExpectedBoltIndex;
            bool spaceHeld = expected >= 0 && !_boltCompleted[expected] && PlayerInput.KeyDown(Keys.Space);

            int holdingBolt = mouseHeld ? _activeBolt : (spaceHeld ? expected : -1);

            if (holdingBolt >= 0)
            {
                if (holdingBolt != expected)
                {
                    CompleteFailure();
                    return;
                }

                float tightenDuration = MathHelper.Lerp(0.95f, 0.62f, Context.EffectiveSkillFactor);
                float rate = 1f / Math.Max(0.25f, tightenDuration);

                _boltProgress[holdingBolt] = Math.Min(1f, _boltProgress[holdingBolt] + rate * deltaTime);
                _screwdriverTwistTime += deltaTime;
                _ratchetTickAccumulator += deltaTime;

                if (_ratchetTickAccumulator >= 0.16f)
                {
                    _ratchetTickAccumulator = 0f;
                    Context.Audio.PlayDialTick();
                }

                if (_boltProgress[holdingBolt] >= 1f)
                {
                    FinishBolt(holdingBolt);
                    return;
                }

                UpdateStatusReadout();
            }
            else
            {
                if (_activeBolt >= 0 && !primaryDown)
                {
                    _activeBolt = -1;
                }
                _ratchetTickAccumulator = 0f;
            }

            _wasSpaceHolding = spaceHeld && !mouseHeld;
        }

        private void FinishBolt(int boltIndex)
        {
            if (boltIndex < 0 || boltIndex >= 4 || _boltCompleted[boltIndex])
            {
                return;
            }

            _boltProgress[boltIndex] = 1f;
            _boltCompleted[boltIndex] = true;
            _activeBolt = -1;
            _ratchetTickAccumulator = 0f;
            _sequenceStep++;
            _seatingPulseTimer = 0.32f;

            Context.Audio.PlayTorqueClick();
            Context.Audio.PlayBeepSuccess();

            if (_sequenceStep >= 4)
            {
                _seatingVisualProgress = 1f;
                UpdateStatusReadout();
                CompleteSuccess();
                return;
            }

            UpdateStatusReadout();
        }

        public override void OnMouseDown(MinigameMouseButton button, Vector2 mousePos, Rectangle canvasRect)
        {
            if (button != MinigameMouseButton.Left)
            {
                return;
            }

            UpdateLayout(canvasRect, out Rectangle assemblyRect, out float boltRadius);
            UpdateBoltCentersForRect(assemblyRect);

            for (int i = 0; i < 4; i++)
            {
                if (!IsBoltVisible(i))
                {
                    continue;
                }

                if (Vector2.Distance(mousePos, _boltCenters[i]) <= boltRadius + S(6f))
                {
                    if (_boltCompleted[i])
                    {
                        Context.Audio.PlayDialTick();
                        return;
                    }

                    if (i != ExpectedBoltIndex)
                    {
                        CompleteFailure();
                        return;
                    }

                    _activeBolt = i;
                    _ratchetTickAccumulator = 0f;
                    UpdateStatusReadout();
                    return;
                }
            }

            if (assemblyRect.Contains(mousePos))
            {
                Context.Audio.PlayDialTick();
            }
        }

        public override void OnMouseUp(MinigameMouseButton button, Vector2 mousePos, Rectangle canvasRect)
        {
            if (button == MinigameMouseButton.Left && _activeBolt >= 0)
            {
                _activeBolt = -1;
                _ratchetTickAccumulator = 0f;
            }
        }

        protected override void OnConfirmShortcut()
        {
            int expected = ExpectedBoltIndex;
            if (expected >= 0 && !_boltCompleted[expected])
            {
                FinishBolt(expected);
            }
        }

        private void UpdateStatusReadout()
        {
            int nextBolt = ExpectedBoltIndex;
            if (nextBolt < 0)
            {
                StatusReadout = Tf("rte.ui.dist_term.status", "CROSS TIGHTEN 1>3>2>4: 4/4", 4);
                return;
            }

            StatusReadout = Tf(
                "rte.ui.dist_term.status",
                "CROSS 1>3>2>4 · BOLT #{0} ({1}/4)",
                nextBolt + 1,
                _sequenceStep + 1);
        }

        public override void Draw(SpriteBatch sb, Rectangle canvasRect, Vector2 mousePos)
        {
            EnsureAssetsLoaded();
            UpdateLayout(canvasRect, out Rectangle assemblyRect, out float boltRadius);

            // 1. Painel elétrico aberto recortado (ElectricPanelOpenedCropped.jpg)
            var enclosureRect = new Rectangle(
                canvasRect.X + Si(4),
                canvasRect.Y + Si(15),
                canvasRect.Width - Si(8),
                canvasRect.Height - Si(19));

            if (_cachedPanelTexture != null && !_cachedPanelTexture.IsDisposed)
            {
                sb.Draw(_cachedPanelTexture, enclosureRect, Color.White);
            }
            else
            {
                MinigameRenderHelpers.DrawPanelBox(sb, enclosureRect, MinigameRenderHelpers.ChassisHeader, MinigameRenderHelpers.BorderSteel, 2);
            }

            // 2. Conjunto SSR + dissipador centralizado na cavidade do painel
            float unseatedAmount = 1f - _seatingVisualProgress;
            int liftOffsetY = (int)MathF.Round(unseatedAmount * S(4.5f)) - (_seatingPulseTimer > 0f ? Si(1.5f) : 0);
            float scaleDelta = (1f - unseatedAmount) * 0.025f;
            int padW = (int)MathF.Round(assemblyRect.Width * scaleDelta);
            int padH = (int)MathF.Round(assemblyRect.Height * scaleDelta);

            var animatedAssemblyRect = new Rectangle(
                assemblyRect.X - padW / 2,
                assemblyRect.Y + liftOffsetY - padH / 2,
                assemblyRect.Width + padW,
                assemblyRect.Height + padH);

            if (unseatedAmount > 0.05f)
            {
                var ghostRect = new Rectangle(
                    assemblyRect.X + Si(2),
                    assemblyRect.Y + Si(3),
                    assemblyRect.Width,
                    assemblyRect.Height);
                int ghostAlpha = Math.Clamp((int)MathF.Round(95f * unseatedAmount), 0, 255);
                GUI.DrawRectangle(sb, ghostRect, new Color(0, 0, 0, ghostAlpha), isFilled: true);
            }

            if (_cachedHeatsinkTexture != null && !_cachedHeatsinkTexture.IsDisposed)
            {
                const float bodyNormX0 = 0.1302f;
                const float bodyNormW = 0.7396f;
                const float bodyNormY0 = 0.0918f;
                const float bodyNormH = 0.8281f;

                float fullW = animatedAssemblyRect.Width / bodyNormW;
                float fullH = animatedAssemblyRect.Height / bodyNormH;
                float fullX = animatedAssemblyRect.X - bodyNormX0 * fullW;
                float fullY = animatedAssemblyRect.Y - bodyNormY0 * fullH;

                var fullTextureRect = new Rectangle(
                    (int)MathF.Round(fullX),
                    (int)MathF.Round(fullY),
                    (int)MathF.Round(fullW),
                    (int)MathF.Round(fullH));

                sb.Draw(_cachedHeatsinkTexture, fullTextureRect, Color.White);
            }
            else
            {
                MinigameRenderHelpers.DrawPanelBox(sb, animatedAssemblyRect, MinigameRenderHelpers.RecessBg, MinigameRenderHelpers.BorderHighlight, 2);
            }

            UpdateBoltCentersForRect(animatedAssemblyRect);

            // Cabeçalho com a ordem cruzada 1 > 3 > 2 > 4
            int expectedBolt = ExpectedBoltIndex;
            string headerText = expectedBolt >= 0
                ? Tf("rte.ui.dist_term.target_lug", "CROSS ORDER: 1 > 3 > 2 > 4  (NEXT: #{0})", expectedBolt + 1)
                : T("rte.ui.dist_term.complete", "CROSS ORDER: 1 > 3 > 2 > 4  (COMPLETE)");

            MinigameRenderHelpers.DrawCenteredText(
                sb,
                headerText,
                new Vector2(canvasRect.Center.X, canvasRect.Y + S(8)),
                expectedBolt >= 0 ? MinigameRenderHelpers.AmberAlert : MinigameRenderHelpers.NominalGreen,
                0.60f * Scale);

            // 3. Apenas os parafusos já concluídos e o parafuso atual da sequência ficam visíveis
            for (int i = 0; i < 4; i++)
            {
                if (!IsBoltVisible(i))
                {
                    continue;
                }

                Vector2 c = _boltCenters[i];
                bool done = _boltCompleted[i];
                bool active = _activeBolt == i || (_wasSpaceHolding && i == expectedBolt);
                bool nextInSeq = !done && i == expectedBolt;
                bool hovered = Vector2.Distance(mousePos, c) <= boltRadius + S(6f);

                Color accentCol = done
                    ? MinigameRenderHelpers.NominalGreen
                    : (active
                        ? MinigameRenderHelpers.CyanTelemetry
                        : (nextInSeq
                            ? MinigameRenderHelpers.AmberAlert
                            : (hovered ? MinigameRenderHelpers.CyanTelemetry : MinigameRenderHelpers.TextPrimary)));

                DrawStyleXmlScrew(sb, c, boltRadius, _boltProgress[i], _boltSeatAnim[i], done, active, nextInSeq);

                float decorativeTorque = done
                    ? _decorativeMaxTorqueNm[i]
                    : MathHelper.Lerp(0f, _decorativeMaxTorqueNm[i], _boltProgress[i]);

                string topLabel = $"#{i + 1} · {decorativeTorque:0.0} N·m";
                float labelY = c.Y - boltRadius - S(8f);

                MinigameRenderHelpers.DrawCenteredText(
                    sb,
                    topLabel,
                    new Vector2(c.X, labelY),
                    accentCol,
                    0.50f * Scale);
            }

            // 4. Oculta o cursor padrão do jogo e desenha apenas a chave Phillips (screwdriver.png)
            DrawScrewdriverCursor(sb, canvasRect, mousePos, expectedBolt);
        }

        private void DrawStyleXmlScrew(
            SpriteBatch sb,
            Vector2 center,
            float radius,
            float progress,
            float seatProgress,
            bool isCompleted,
            bool isActive,
            bool isNextInSeq)
        {
            if (_cachedStyleScrewSprite == null)
            {
                return;
            }

            float rotation = progress * MathHelper.TwoPi * 3f;
            float depthScaleFactor = MathHelper.Lerp(1.12f, 0.92f, seatProgress);
            float maxDim = Math.Max(1f, Math.Max(_cachedStyleScrewSprite.size.X, _cachedStyleScrewSprite.size.Y));
            float spriteScale = ((radius * 2.2f) / maxDim) * depthScaleFactor;

            float unseated = 1f - seatProgress;
            if (unseated > 0.04f)
            {
                Vector2 shadowOffset = new Vector2(S(1.8f), S(2.4f)) * unseated;
                _cachedStyleScrewSprite.Draw(
                    sb,
                    center + shadowOffset,
                    new Color(0, 0, 0, (int)(150f * unseated)),
                    _cachedStyleScrewSprite.size * 0.5f,
                    rotation,
                    new Vector2(spriteScale));
            }

            if (isNextInSeq || isActive)
            {
                float pulse = isActive ? 1.15f : (1.12f + 0.06f * MathF.Sin((float)Timing.TotalTime * 6f));
                Color glowColor = isActive
                    ? new Color(MinigameRenderHelpers.CyanTelemetry, 110)
                    : new Color(MinigameRenderHelpers.AmberAlert, 115);

                _cachedStyleScrewSprite.Draw(
                    sb,
                    center,
                    glowColor,
                    _cachedStyleScrewSprite.size * 0.5f,
                    rotation,
                    new Vector2(spriteScale * pulse));
            }

            Color tint = isCompleted
                ? Color.Lerp(Color.White, MinigameRenderHelpers.NominalGreen, 0.22f)
                : (isActive ? Color.Lerp(Color.White, MinigameRenderHelpers.CyanTelemetry, 0.18f) : Color.White);

            _cachedStyleScrewSprite.Draw(
                sb,
                center,
                tint,
                _cachedStyleScrewSprite.size * 0.5f,
                rotation,
                new Vector2(spriteScale));
        }

        private void DrawScrewdriverCursor(SpriteBatch sb, Rectangle canvasRect, Vector2 mousePos, int expectedBolt)
        {
            if (_cachedScrewdriverTexture == null || _cachedScrewdriverTexture.IsDisposed)
            {
                return;
            }

            bool isHolding = _activeBolt >= 0 || (_wasSpaceHolding && expectedBolt >= 0);
            bool insideCanvas = canvasRect.Contains(mousePos);

            if (!insideCanvas && !isHolding)
            {
                return;
            }

            if (insideCanvas)
            {
                GUI.HideCursor = true;
            }

            Vector2 drawPos = (_wasSpaceHolding && _activeBolt < 0 && expectedBolt >= 0)
                ? _boltCenters[expectedBolt]
                : mousePos;

            float twistAngle = 0f;
            if (isHolding)
            {
                twistAngle = MathF.Sin(_screwdriverTwistTime * 22f) * 0.18f;
                drawPos += new Vector2(0f, S(1.5f));
            }

            float targetSize = S(36f);
            float maxDim = Math.Max(1f, Math.Max(_cachedScrewdriverTexture.Width, _cachedScrewdriverTexture.Height));
            float scale = targetSize / maxDim;

            Vector2 origin = new Vector2(_cachedScrewdriverTexture.Width * 0.08f, _cachedScrewdriverTexture.Height * 0.08f);

            sb.Draw(
                _cachedScrewdriverTexture,
                drawPos,
                null,
                Color.White,
                twistAngle,
                origin,
                scale,
                SpriteEffects.None,
                0f);
        }

        private void UpdateBoltCentersForRect(Rectangle rect)
        {
            for (int i = 0; i < 4; i++)
            {
                Vector2 norm = NormalizedBoltOffsets[i];
                _boltCenters[i] = new Vector2(
                    rect.X + rect.Width * norm.X,
                    rect.Y + rect.Height * norm.Y);
            }
        }

        private void UpdateLayout(Rectangle canvas, out Rectangle assemblyRect, out float boltRadius)
        {
            int enclosureX = canvas.X + Si(4);
            int enclosureY = canvas.Y + Si(15);
            int enclosureW = canvas.Width - Si(8);
            int enclosureH = canvas.Height - Si(19);

            int cavityX = enclosureX + (int)MathF.Round(enclosureW * 0.0332f);
            int cavityY = enclosureY + (int)MathF.Round(enclosureH * 0.0410f);
            int cavityW = (int)MathF.Round(enclosureW * 0.8097f);
            int cavityH = (int)MathF.Round(enclosureH * 0.7768f);

            int cavityCenterX = cavityX + cavityW / 2;
            int cavityCenterY = cavityY + cavityH / 2;

            const float bodyAspect = 1136f / 848f;
            int asmW = Math.Min((int)MathF.Round(cavityW * 0.54f), Si(126));
            int asmH = (int)MathF.Round(asmW / bodyAspect);

            int maxAsmH = (int)MathF.Round(cavityH * 0.68f);
            if (asmH > maxAsmH)
            {
                asmH = maxAsmH;
                asmW = (int)MathF.Round(asmH * bodyAspect);
            }

            int asmX = cavityCenterX - asmW / 2;
            int asmY = cavityCenterY - asmH / 2;

            assemblyRect = new Rectangle(asmX, asmY, asmW, asmH);
            boltRadius = S(5.6f);
        }

        public void Dispose()
        {
            GUI.HideCursor = false;
        }
    }
}
#endif