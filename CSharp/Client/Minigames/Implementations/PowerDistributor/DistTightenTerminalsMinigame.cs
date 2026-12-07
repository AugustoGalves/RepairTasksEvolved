#if CLIENT
using System;
using System.IO;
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
    /// na placa traseira dentro do painel elétrico usando sequência diagonal 1 -> 2 -> 3 -> 4.
    /// </summary>
    public sealed class DistTightenTerminalsMinigame : RepairMinigameBase, IDisposable
    {
        private const float MaxGaugeTorque = 40f;

        // Sequência diagonal alternando cantos opostos (1: Sup-Esq, 2: Inf-Dir, 3: Sup-Dir, 4: Inf-Esq)
        private static readonly int[] DiagonalOrder = { 0, 3, 1, 2 };

        private static bool _spritesCached;
        private static Texture2D? _cachedPanelTexture;
        private static Texture2D? _cachedHeatsinkTexture;

        private readonly float[] _targetMinNm = new float[4];
        private readonly float[] _targetMaxNm = new float[4];
        private readonly float[] _boltTorqueNm = new float[4];
        private readonly bool[] _boltCompleted = new bool[4];
        private readonly float[] _boltSeatAnim = new float[4];
        private readonly Vector2[] _boltCenters = new Vector2[4];

        private int _sequenceStep; // 0..3 apontando para DiagonalOrder[_sequenceStep]
        private int _activeBolt = -1;
        private bool _wasSpaceHolding;
        private bool _clickSoundPlayedForCurrentHold;
        private float _wrenchAnimAngle;
        private float _seatingVisualProgress; // 0.0 (solto) -> 1.0 (assentado na placa)
        private float _seatingPulseTimer;

        protected override void OnInitialize()
        {
            EnsureReferenceTexturesLoaded();

            float[] baseNominals = { 22f, 25f, 24f, 27f };
            float halfBand = MathHelper.Lerp(2.0f, 3.2f, Context.EffectiveSkillFactor);

            for (int i = 0; i < 4; i++)
            {
                float nom = baseNominals[(i + Rng.Next(0, 4)) % 4];
                _targetMinNm[i] = nom - halfBand;
                _targetMaxNm[i] = nom + halfBand;
                _boltTorqueNm[i] = Rng.Next(2, 5);
                _boltCompleted[i] = false;
                _boltSeatAnim[i] = 0f;
            }

            _sequenceStep = 0;
            _activeBolt = -1;
            _wasSpaceHolding = false;
            _clickSoundPlayedForCurrentHold = false;
            _wrenchAnimAngle = 0f;
            _seatingVisualProgress = 0f;
            _seatingPulseTimer = 0f;

            UpdateStatusReadout();
        }

        private static void EnsureReferenceTexturesLoaded()
        {
            if (_spritesCached)
            {
                return;
            }

            string modRoot = PluginEntry.GetModRootDirectory();
            string panelPath = Path.Combine(modRoot, "Sprites", "PowerDistributor", "ElectricPanelOpened.png");
            string heatsinkPath = Path.Combine(modRoot, "Sprites", "PowerDistributor", "SsrHeatsinkAssembly.png");

            if (File.Exists(panelPath))
            {
                _cachedPanelTexture = TextureLoader.FromFile(panelPath, compress: false);
            }

            if (File.Exists(heatsinkPath))
            {
                _cachedHeatsinkTexture = TextureLoader.FromFile(heatsinkPath, compress: false);
            }

            _spritesCached = true;
        }

        private int ExpectedBoltIndex => _sequenceStep < 4 ? DiagonalOrder[_sequenceStep] : -1;

        public override void Update(float deltaTime, Rectangle canvasRect, Vector2 mousePos)
        {
            if (_seatingPulseTimer > 0f)
            {
                _seatingPulseTimer = Math.Max(0f, _seatingPulseTimer - deltaTime);
            }

            // Atualiza animação de assentamento do dissipador conforme os parafusos são concluídos (0.25 por parafuso)
            float targetSeating = Math.Clamp(_sequenceStep / 4f, 0f, 1f);
            _seatingVisualProgress = MathHelper.Lerp(_seatingVisualProgress, targetSeating, Math.Clamp(deltaTime * 9f, 0f, 1f));

            for (int i = 0; i < 4; i++)
            {
                float targetBoltAnim = _boltCompleted[i] ? 1f : 0f;
                _boltSeatAnim[i] = MathHelper.Lerp(_boltSeatAnim[i], targetBoltAnim, Math.Clamp(deltaTime * 11f, 0f, 1f));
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

                if (!mouseHeld && spaceHeld && !_wasSpaceHolding)
                {
                    _clickSoundPlayedForCurrentHold = false;
                }

                float instabilityFactor = Context.SubmarineInstability * (1f - 0.5f * Context.EffectiveSkillFactor);
                float rate = 15.5f + instabilityFactor * 4.5f;

                _boltTorqueNm[holdingBolt] += rate * deltaTime;
                _wrenchAnimAngle += deltaTime * 6.5f;

                if (_boltTorqueNm[holdingBolt] >= _targetMinNm[holdingBolt] &&
                    _boltTorqueNm[holdingBolt] <= _targetMaxNm[holdingBolt] &&
                    !_clickSoundPlayedForCurrentHold)
                {
                    _clickSoundPlayedForCurrentHold = true;
                    Context.Audio.PlayTorqueClick();
                }

                // Falha apenas se ultrapassar o torque máximo recomendado
                if (_boltTorqueNm[holdingBolt] > _targetMaxNm[holdingBolt])
                {
                    CompleteFailure();
                    return;
                }

                UpdateStatusReadout();
            }
            else
            {
                if (_activeBolt >= 0 && !primaryDown)
                {
                    EvaluateBoltRelease(_activeBolt);
                    _activeBolt = -1;
                    _clickSoundPlayedForCurrentHold = false;
                }
                else if (_wasSpaceHolding && !spaceHeld && expected >= 0)
                {
                    EvaluateBoltRelease(expected);
                    _clickSoundPlayedForCurrentHold = false;
                }
            }

            _wasSpaceHolding = spaceHeld && !mouseHeld;
        }

        private void EvaluateBoltRelease(int boltIndex)
        {
            if (boltIndex < 0 || boltIndex >= 4 || _boltCompleted[boltIndex]) return;

            int expected = ExpectedBoltIndex;
            if (boltIndex != expected)
            {
                CompleteFailure();
                return;
            }

            float torque = _boltTorqueNm[boltIndex];
            if (torque > _targetMaxNm[boltIndex])
            {
                CompleteFailure();
                return;
            }

            if (torque >= _targetMinNm[boltIndex])
            {
                _boltCompleted[boltIndex] = true;
                _sequenceStep++;
                _seatingPulseTimer = 0.35f;
                Context.Audio.PlayBeepSuccess();

                if (_sequenceStep >= 4)
                {
                    _seatingVisualProgress = 1f;
                    CompleteSuccess();
                    return;
                }
            }

            UpdateStatusReadout();
        }

        public override void OnMouseDown(MinigameMouseButton button, Vector2 mousePos, Rectangle canvasRect)
        {
            if (button != MinigameMouseButton.Left) return;

            UpdateLayout(canvasRect, out Rectangle assemblyRect, out float boltRadius, out _);

            for (int i = 0; i < 4; i++)
            {
                if (Vector2.Distance(mousePos, _boltCenters[i]) <= boltRadius + S(5f))
                {
                    if (_boltCompleted[i] || i != ExpectedBoltIndex)
                    {
                        CompleteFailure();
                        return;
                    }

                    _activeBolt = i;
                    _clickSoundPlayedForCurrentHold = false;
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
                EvaluateBoltRelease(_activeBolt);
                _activeBolt = -1;
                _clickSoundPlayedForCurrentHold = false;
            }
        }

        protected override void OnConfirmShortcut()
        {
            int expected = ExpectedBoltIndex;
            if (expected >= 0)
            {
                EvaluateBoltRelease(expected);
            }
        }

        private void UpdateStatusReadout()
        {
            int nextBolt = ExpectedBoltIndex;
            if (nextBolt < 0)
            {
                StatusReadout = Tf("rte.ui.dist_term.status", "SOFTSTARTER MOUNT: 4/4", 4);
                return;
            }

            int seqNumber = _sequenceStep + 1;
            StatusReadout = Tf(
                "rte.ui.dist_term.status",
                "SOFTSTARTER {0}/4 (B{1}): {2:0.0}-{3:0.0}N·m",
                seqNumber,
                nextBolt + 1,
                _targetMinNm[nextBolt],
                _targetMaxNm[nextBolt]);
        }

        public override void Draw(SpriteBatch sb, Rectangle canvasRect, Vector2 mousePos)
        {
            UpdateLayout(canvasRect, out Rectangle assemblyRect, out float boltRadius, out Vector2 dialCenter);

            // 1. Painel elétrico aberto como enclosure principal
            var enclosureRect = new Rectangle(
                canvasRect.X + Si(4),
                canvasRect.Y + Si(15),
                canvasRect.Width - Si(8),
                canvasRect.Height - Si(19));

            if (_cachedPanelTexture != null)
            {
                sb.Draw(_cachedPanelTexture, enclosureRect, Color.White);
            }
            else
            {
                MinigameRenderHelpers.DrawPanelBox(sb, enclosureRect, new Color(42, 44, 48, 245), MinigameRenderHelpers.BorderSteel, 2);
            }

            // 2. Conjunto SSR + dissipador com animação de assentamento progressivo na placa traseira
            float unseatedAmount = 1f - _seatingVisualProgress;
            int liftOffsetY = (int)MathF.Round(unseatedAmount * S(5f)) - (_seatingPulseTimer > 0f ? Si(1.5f) : 0);
            float scaleDelta = (1f - unseatedAmount) * 0.03f;
            int padW = (int)MathF.Round(assemblyRect.Width * scaleDelta);
            int padH = (int)MathF.Round(assemblyRect.Height * scaleDelta);

            var animatedAssemblyRect = new Rectangle(
                assemblyRect.X - padW / 2,
                assemblyRect.Y + liftOffsetY - padH / 2,
                assemblyRect.Width + padW,
                assemblyRect.Height + padH);

            // Indicador visual de folga enquanto ainda não totalmente fixado (4 args int para evitar CS0121)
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

            if (_cachedHeatsinkTexture != null)
            {
                sb.Draw(_cachedHeatsinkTexture, animatedAssemblyRect, Color.White);
            }
            else
            {
                MinigameRenderHelpers.DrawCircleOutline(sb, animatedAssemblyRect.Center.ToVector2(), animatedAssemblyRect.Width * 0.45f, MinigameRenderHelpers.BorderHighlight, 16, 2);
            }

            // Sincroniza os centros dos 4 parafusos com a posição animada do conjunto
            UpdateBoltCentersForRect(animatedAssemblyRect);

            int refIdx = _activeBolt >= 0 ? _activeBolt : Math.Max(0, ExpectedBoltIndex);
            MinigameRenderHelpers.DrawCenteredText(
                sb,
                Tf("rte.ui.dist_term.target_lug", "SOFTSTARTER {0}/4 · BOLT {1}: {2:0.0}-{3:0.0} N·m",
                    Math.Min(4, _sequenceStep + 1), refIdx + 1, _targetMinNm[refIdx], _targetMaxNm[refIdx]),
                new Vector2(canvasRect.Center.X, canvasRect.Y + S(8)),
                MinigameRenderHelpers.AmberAlert,
                0.62f * Scale);

            // 3. Quatro parafusos de montagem vetoriais aprimorados nos cantos do dissipador
            for (int i = 0; i < 4; i++)
            {
                Vector2 c = _boltCenters[i];
                bool done = _boltCompleted[i];
                bool active = _activeBolt == i || (_wasSpaceHolding && i == ExpectedBoltIndex);
                bool nextInSeq = !done && i == ExpectedBoltIndex;
                bool hovered = Vector2.Distance(mousePos, c) <= boltRadius + S(5f);

                Color boltCol = done
                    ? MinigameRenderHelpers.NominalGreen
                    : (active
                        ? MinigameRenderHelpers.CyanTelemetry
                        : (nextInSeq
                            ? MinigameRenderHelpers.AmberAlert
                            : (hovered ? MinigameRenderHelpers.CyanTelemetry : MinigameRenderHelpers.BorderHighlight)));

                DrawDetailedBoltVector(sb, c, boltRadius, _boltTorqueNm[i], _boltSeatAnim[i], active, nextInSeq, boltCol);

                int seqOrderNumber = Array.IndexOf(DiagonalOrder, i) + 1;
                string tag = done
                    ? $"#{seqOrderNumber} OK"
                    : $"#{seqOrderNumber} {_boltTorqueNm[i]:0.0}Nm";

                float labelY = (i < 2) ? (c.Y - boltRadius - S(7f)) : (c.Y + boltRadius + S(7f));
                MinigameRenderHelpers.DrawCenteredText(sb, tag, new Vector2(c.X, labelY), boltCol, 0.52f * Scale);
            }

            // 4. Torquímetro preservado ao lado da montagem
            float currentTorque = _boltTorqueNm[refIdx];
            bool inZone = currentTorque >= _targetMinNm[refIdx] && currentTorque <= _targetMaxNm[refIdx];
            bool overZone = currentTorque > _targetMaxNm[refIdx];
            Color needleCol = overZone
                ? MinigameRenderHelpers.CriticalRed
                : (inZone ? MinigameRenderHelpers.NominalGreen : MinigameRenderHelpers.CyanTelemetry);

            float dialR = S(21f);
            MinigameRenderHelpers.DrawRotaryDial(
                sb,
                dialCenter,
                dialR,
                MathHelper.Clamp(currentTorque / MaxGaugeTorque, 0f, 1f),
                inZone ? T("rte.ui.dist_term.click", "CLICK!") : "N·m",
                $"{currentTorque:0.0} N·m",
                needleCol,
                _activeBolt >= 0 || _wasSpaceHolding);

            MinigameRenderHelpers.DrawStatusLed(
                sb,
                dialCenter + new Vector2(0f, -dialR - S(15f)),
                S(3.5f),
                MinigameRenderHelpers.NominalGreen,
                inZone);
        }

        private void DrawDetailedBoltVector(
            SpriteBatch sb,
            Vector2 center,
            float radius,
            float torqueNm,
            float seatProgress,
            bool isActive,
            bool isNextInSeq,
            Color accentColor)
        {
            int capPad = (int)MathF.Round(radius + S(2f));
            GUI.DrawRectangle(
                sb,
                new Rectangle((int)MathF.Round(center.X) - capPad, (int)MathF.Round(center.Y) - capPad, capPad * 2, capPad * 2),
                new Color(14, 16, 20, 190),
                isFilled: true);

            int ringThickness = seatProgress > 0.5f ? 3 : 2;
            MinigameRenderHelpers.DrawCircleOutline(sb, center, radius + S(1.5f), accentColor, 12, ringThickness);

            int coreHalf = Math.Max(3, (int)MathF.Round(radius * (0.72f - 0.12f * seatProgress)));
            Color coreFill = Color.Lerp(new Color(54, 58, 64, 240), new Color(34, 48, 40, 250), seatProgress);
            GUI.DrawRectangle(
                sb,
                new Rectangle((int)MathF.Round(center.X) - coreHalf, (int)MathF.Round(center.Y) - coreHalf, coreHalf * 2, coreHalf * 2),
                coreFill,
                isFilled: true);

            float angle = (torqueNm / MaxGaugeTorque) * MathHelper.Pi * 2.5f;
            float slotLen = radius * 0.62f;
            Vector2 dir = new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * slotLen;
            Vector2 perp = new Vector2(-dir.Y, dir.X) * 0.35f;

            GUI.DrawLine(sb, center - dir, center + dir, accentColor, 2.2f);
            GUI.DrawLine(sb, center - perp, center + perp, Color.Lerp(accentColor, MinigameRenderHelpers.TextPrimary, 0.35f), 1.5f);

            if (isActive)
            {
                Vector2 arm = new Vector2(MathF.Cos(_wrenchAnimAngle), MathF.Sin(_wrenchAnimAngle)) * (radius + S(8.5f));
                GUI.DrawLine(sb, center, center + arm, MinigameRenderHelpers.CyanTelemetry, 2.5f);
                MinigameRenderHelpers.DrawCircleOutline(sb, center + arm, S(2.8f), MinigameRenderHelpers.CyanTelemetry, 8, 2);
            }
            else if (isNextInSeq)
            {
                float pulse = 1f + 0.14f * MathF.Sin((float)Timing.TotalTime * 6f);
                MinigameRenderHelpers.DrawCircleOutline(sb, center, (radius + S(4.5f)) * pulse, MinigameRenderHelpers.AmberAlert, 16, 1);
            }
        }

        private void UpdateBoltCentersForRect(Rectangle rect)
        {
            int insetX = Si(8.5f);
            int insetY = Si(8.5f);

            int leftX = rect.X + insetX;
            int rightX = rect.Right - insetX;
            int topY = rect.Y + insetY;
            int botY = rect.Bottom - insetY;

            _boltCenters[0] = new Vector2(leftX, topY);
            _boltCenters[1] = new Vector2(rightX, topY);
            _boltCenters[2] = new Vector2(leftX, botY);
            _boltCenters[3] = new Vector2(rightX, botY);
        }

        private void UpdateLayout(Rectangle canvas, out Rectangle assemblyRect, out float boltRadius, out Vector2 dialCenter)
        {
            int enclosureX = canvas.X + Si(4);
            int enclosureY = canvas.Y + Si(15);
            int enclosureW = canvas.Width - Si(8);
            int enclosureH = canvas.Height - Si(19);

            int leftZoneX = enclosureX + Si(7);
            int leftZoneW = Math.Max(Si(92), (int)(enclosureW * 0.50f));

            int asmW = Math.Min(leftZoneW - Si(16), Si(86));
            int asmH = Math.Min(enclosureH - Si(38), Si(82));
            int asmX = leftZoneX + Si(4);
            int asmY = enclosureY + Si(16) + (enclosureH - Si(38) - asmH) / 2;

            assemblyRect = new Rectangle(asmX, asmY, asmW, asmH);
            boltRadius = S(7.5f);
            UpdateBoltCentersForRect(assemblyRect);

            int rightAreaCenterX = leftZoneX + leftZoneW + Math.Max(Si(24f), (enclosureX + enclosureW - (leftZoneX + leftZoneW)) / 2);
            dialCenter = new Vector2(
                Math.Min(canvas.Right - Si(28f), rightAreaCenterX),
                enclosureY + enclosureH * 0.52f);
        }

        public void Dispose()
        {
        }
    }
}
#endif