#if CLIENT
using System;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using RepairTasksEvolved.Client.UI;

namespace RepairTasksEvolved.Client.Minigames.Implementations.NavigationTerminal
{
    public sealed class NavReconnectComponentsMinigame : RepairMinigameBase
    {
        private sealed class ChipUnit
        {
            public string Label = "";
            public int TargetOrientation;
            public int CurrentOrientation;
            public Vector2 CurrentPos;
            public bool Seated;
            public bool Soldered;
            public float TemperatureC = 25f;
        }

        private readonly ChipUnit[] _chips = new ChipUnit[2];
        private readonly Rectangle[] _trayRects = new Rectangle[2];
        private readonly Rectangle[] _socketRects = new Rectangle[2];

        private int _draggingChip = -1;
        private int _solderingChip = -1;
        private Rectangle _lastCanvasRect = Rectangle.Empty;

        protected override void OnInitialize()
        {
            for (int i = 0; i < 2; i++)
            {
                int targetRot = Rng.Next(0, 4);
                int startRot = (targetRot + Rng.Next(1, 4)) % 4;
                _chips[i] = new ChipUnit
                {
                    Label = $"DSP-U{i + 1}",
                    TargetOrientation = targetRot,
                    CurrentOrientation = startRot,
                    Seated = false,
                    Soldered = false,
                    TemperatureC = 25f
                };
            }

            _draggingChip = -1;
            _solderingChip = -1;
            StatusReadout = T("rte.ui.nav_comp.status", "EUTECTIC: 185-225°C");
        }

        public override void Update(float deltaTime, Rectangle canvasRect, Vector2 mousePos)
        {
            _lastCanvasRect = canvasRect;
            UpdateLayout(canvasRect);

            bool primaryDown = IsPrimaryMouseDown();

            for (int i = 0; i < 2; i++)
            {
                if (!_chips[i].Seated && _draggingChip != i)
                {
                    _chips[i].CurrentPos = _trayRects[i].Center.ToVector2();
                }
                else if (_chips[i].Seated)
                {
                    _chips[i].CurrentPos = _socketRects[i].Center.ToVector2();
                }
            }

            if (_draggingChip >= 0)
            {
                if (primaryDown)
                {
                    _chips[_draggingChip].CurrentPos = mousePos;
                }
                else
                {
                    TrySnapChipToSocket(_draggingChip, mousePos);
                    _draggingChip = -1;
                }
            }

            if (_solderingChip >= 0)
            {
                ChipUnit chip = _chips[_solderingChip];
                if (!primaryDown)
                {
                    EvaluateSolderRelease(chip);
                    _solderingChip = -1;
                    return;
                }

                Vector2 tipPos = mousePos + Context.MotionTracker.MechanicalJitterPixels * (1f - 0.5f * Context.EffectiveSkillFactor);
                if (_socketRects[_solderingChip].Contains(tipPos))
                {
                    float heatRate = MathHelper.Lerp(115f, 75f, Context.EffectiveSkillFactor);
                    chip.TemperatureC += heatRate * deltaTime;
                    Context.Audio.PlayWeldPulse();

                    if (chip.TemperatureC > 265f)
                    {
                        CompleteFailure();
                    }
                }
                else
                {
                    chip.TemperatureC = Math.Max(25f, chip.TemperatureC - 80f * deltaTime);
                }
            }
            else
            {
                for (int i = 0; i < 2; i++)
                {
                    if (!_chips[i].Soldered && _chips[i].TemperatureC > 25f)
                    {
                        _chips[i].TemperatureC = Math.Max(25f, _chips[i].TemperatureC - 60f * deltaTime);
                    }
                }
            }
        }

        private void TrySnapChipToSocket(int chipIndex, Vector2 dropPos)
        {
            float snapDist = MathHelper.Lerp(S(16f), S(24f), Context.EffectiveSkillFactor);
            if (Vector2.Distance(dropPos, _socketRects[chipIndex].Center.ToVector2()) <= snapDist)
            {
                _chips[chipIndex].Seated = true;
                Context.Audio.PlayWireSnap();
            }
        }

        private void EvaluateSolderRelease(ChipUnit chip)
        {
            if (chip.CurrentOrientation != chip.TargetOrientation)
            {
                CompleteFailure();
                return;
            }

            if (chip.TemperatureC >= 183f && chip.TemperatureC <= 228f)
            {
                chip.Soldered = true;
                Context.Audio.PlayBeepSuccess();

                if (_chips[0].Soldered && _chips[1].Soldered)
                {
                    CompleteSuccess();
                }
            }
            else if (chip.TemperatureC > 228f)
            {
                CompleteFailure();
            }
        }

        public override void OnMouseDown(MinigameMouseButton button, Vector2 mousePos, Rectangle canvasRect)
        {
            _lastCanvasRect = canvasRect;
            if (button != MinigameMouseButton.Left) return;
            UpdateLayout(canvasRect);

            for (int i = 0; i < 2; i++)
            {
                ChipUnit chip = _chips[i];
                if (chip.Soldered) continue;

                if (!chip.Seated && _trayRects[i].Contains(mousePos))
                {
                    _draggingChip = i;
                    return;
                }

                if (chip.Seated && _socketRects[i].Contains(mousePos))
                {
                    _solderingChip = i;
                    return;
                }
            }
        }

        public override void OnMouseUp(MinigameMouseButton button, Vector2 mousePos, Rectangle canvasRect)
        {
            _lastCanvasRect = canvasRect;
            if (button != MinigameMouseButton.Left) return;

            if (_draggingChip >= 0)
            {
                UpdateLayout(canvasRect);
                TrySnapChipToSocket(_draggingChip, mousePos);
                _draggingChip = -1;
            }

            if (_solderingChip >= 0)
            {
                EvaluateSolderRelease(_chips[_solderingChip]);
                _solderingChip = -1;
            }
        }

        public override void OnMouseScroll(int scrollDelta, Vector2 mousePos, Rectangle canvasRect)
        {
            _lastCanvasRect = canvasRect;
            int dir = scrollDelta > 0 ? 1 : -1;
            RotateHoveredOrActiveChip(mousePos, canvasRect, dir);
        }

        public override void OnKeyDown(Keys key)
        {
            if (key == Keys.Q) RotateHoveredOrActiveChip(PlayerInput.MousePosition, _lastCanvasRect, -1);
            if (key == Keys.E) RotateHoveredOrActiveChip(PlayerInput.MousePosition, _lastCanvasRect, 1);
        }

        private void RotateHoveredOrActiveChip(Vector2 mousePos, Rectangle canvasRect, int dir)
        {
            int targetIdx = _draggingChip;
            if (targetIdx < 0)
            {
                if (canvasRect != Rectangle.Empty)
                {
                    UpdateLayout(canvasRect);
                }

                for (int i = 0; i < 2; i++)
                {
                    if (!_chips[i].Soldered && (_trayRects[i].Contains(mousePos) || _socketRects[i].Contains(mousePos)))
                    {
                        targetIdx = i;
                        break;
                    }
                }
            }

            if (targetIdx >= 0 && !_chips[targetIdx].Soldered)
            {
                _chips[targetIdx].CurrentOrientation = (_chips[targetIdx].CurrentOrientation + dir + 4) % 4;
                Context.Audio.PlayDialTick();
            }
        }

        public override void Draw(SpriteBatch sb, Rectangle canvasRect, Vector2 mousePos)
        {
            _lastCanvasRect = canvasRect;
            UpdateLayout(canvasRect);

            MinigameRenderHelpers.DrawLeftText(
                sb,
                T("rte.ui.nav_comp.hint", "SCROLL/Q-E: ROTATE NOTCH | HOLD: SOLDER"),
                new Vector2(canvasRect.X + S(5), canvasRect.Y + S(4)),
                MinigameRenderHelpers.TextMuted,
                0.64f * Scale);

            for (int i = 0; i < 2; i++)
            {
                Rectangle sRect = _socketRects[i];
                MinigameRenderHelpers.DrawPanelBox(sb, sRect, new Color(12, 34, 24, 250), MinigameRenderHelpers.NominalGreen, 1);
                DrawNotchMarker(sb, sRect, _chips[i].TargetOrientation, MinigameRenderHelpers.NominalGreen);
                MinigameRenderHelpers.DrawCenteredText(sb, Tf("rte.ui.nav_comp.socket", "SOCKET U{0}", i + 1), new Vector2(sRect.Center.X, sRect.Bottom + S(8)), MinigameRenderHelpers.TextMuted, 0.66f * Scale);
            }

            for (int i = 0; i < 2; i++)
            {
                MinigameRenderHelpers.DrawPanelBox(sb, _trayRects[i], MinigameRenderHelpers.ChassisHeader, MinigameRenderHelpers.BorderSteel, 1);

                ChipUnit chip = _chips[i];
                int chipSize = Si(38);
                var cRect = new Rectangle((int)(chip.CurrentPos.X - chipSize / 2), (int)(chip.CurrentPos.Y - chipSize / 2), chipSize, chipSize);
                Color border = chip.Soldered
                    ? MinigameRenderHelpers.NominalGreen
                    : (chip.CurrentOrientation == chip.TargetOrientation ? MinigameRenderHelpers.CyanTelemetry : MinigameRenderHelpers.AmberAlert);

                MinigameRenderHelpers.DrawPanelBox(sb, cRect, new Color(26, 30, 36, 255), border, 2);
                DrawNotchMarker(sb, cRect, chip.CurrentOrientation, border);
                MinigameRenderHelpers.DrawCenteredText(sb, chip.Label, cRect.Center.ToVector2(), MinigameRenderHelpers.TextPrimary, 0.66f * Scale);
            }

            float tempNorm = Math.Clamp((GetDisplayTemperature() - 25f) / 255f, 0f, 1f);
            var barRect = new Rectangle(canvasRect.X + Si(10), canvasRect.Bottom - Si(22), canvasRect.Width - Si(20), Si(15));
            Color barCol = GetDisplayTemperature() > 228f
                ? MinigameRenderHelpers.CriticalRed
                : (GetDisplayTemperature() >= 183f ? MinigameRenderHelpers.NominalGreen : MinigameRenderHelpers.CyanTelemetry);

            MinigameRenderHelpers.DrawLinearGauge(sb, barRect, tempNorm, (183f - 25f) / 255f, (228f - 25f) / 255f, barCol, vertical: false);
            MinigameRenderHelpers.DrawCenteredText(sb, $"{GetDisplayTemperature():0}°C (185-225°C)", barRect.Center.ToVector2(), MinigameRenderHelpers.TextPrimary, 0.66f * Scale);
        }

        private float GetDisplayTemperature()
        {
            if (_solderingChip >= 0) return _chips[_solderingChip].TemperatureC;
            return Math.Max(_chips[0].TemperatureC, _chips[1].TemperatureC);
        }

        private void DrawNotchMarker(SpriteBatch sb, Rectangle rect, int orientation, Color color)
        {
            int size = Si(6);
            Rectangle notch = orientation switch
            {
                0 => new Rectangle(rect.Center.X - size / 2, rect.Y + 1, size, size),
                1 => new Rectangle(rect.Right - size - 1, rect.Center.Y - size / 2, size, size),
                2 => new Rectangle(rect.Center.X - size / 2, rect.Bottom - size - 1, size, size),
                _ => new Rectangle(rect.X + 1, rect.Center.Y - size / 2, size, size)
            };
            GUI.DrawRectangle(sb, notch, color, isFilled: true);
        }

        private void UpdateLayout(Rectangle canvas)
        {
            int size = Si(42);
            _trayRects[0] = new Rectangle(canvas.X + Si(18), canvas.Y + Si(24), size, size);
            _trayRects[1] = new Rectangle(canvas.X + Si(18), canvas.Y + Si(82), size, size);

            _socketRects[0] = new Rectangle(canvas.Right - Si(66), canvas.Y + Si(24), size, size);
            _socketRects[1] = new Rectangle(canvas.Right - Si(66), canvas.Y + Si(82), size, size);
        }
    }
}
#endif