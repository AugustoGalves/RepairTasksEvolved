#if CLIENT
using System;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using RepairTasksEvolved.Client.UI;

namespace RepairTasksEvolved.Client.Minigames.Implementations.NavigationTerminal
{
    public sealed class NavAlignCoordinatesMinigame : RepairMinigameBase
    {
        private const float GridMaxMeters = 600f;

        private float _soundSpeedMs;
        private Vector2 _beacon1Meters;
        private Vector2 _beacon2Meters;
        private Vector2 _trueFixMeters;

        private float _targetDist1Meters;
        private float _targetDist2Meters;
        private int _echoTime1Ms;
        private int _echoTime2Ms;

        private float _selectedR1Meters;
        private float _selectedR2Meters;

        protected override void OnInitialize()
        {
            _soundSpeedMs = 1500f;

            bool validGeometry = false;
            for (int attempt = 0; attempt < 32; attempt++)
            {
                _beacon1Meters = new Vector2(75f, Rng.Next(4, 13) * 25f + 100f);
                _beacon2Meters = new Vector2(Rng.Next(4, 13) * 25f + 100f, 525f);

                float beaconDist = Vector2.Distance(_beacon1Meters, _beacon2Meters);
                float r1 = Rng.Next(8, 17) * 25f;
                float r2 = Rng.Next(8, 17) * 25f;

                if (!CirclesProperlyIntersect(beaconDist, r1, r2))
                {
                    continue;
                }

                Vector2 candidate = ComputeInteriorIntersection(_beacon1Meters, r1, _beacon2Meters, r2);
                float snappedR1 = MathF.Round(Vector2.Distance(_beacon1Meters, candidate) / 25f) * 25f;
                float snappedR2 = MathF.Round(Vector2.Distance(_beacon2Meters, candidate) / 25f) * 25f;

                if (!CirclesProperlyIntersect(beaconDist, snappedR1, snappedR2))
                {
                    continue;
                }

                Vector2 refinedFix = ComputeInteriorIntersection(_beacon1Meters, snappedR1, _beacon2Meters, snappedR2);
                if (refinedFix.X >= 60f && refinedFix.X <= 540f &&
                    refinedFix.Y >= 60f && refinedFix.Y <= 540f)
                {
                    _targetDist1Meters = snappedR1;
                    _targetDist2Meters = snappedR2;
                    _trueFixMeters = refinedFix;
                    validGeometry = true;
                    break;
                }
            }

            if (!validGeometry)
            {
                _beacon1Meters = new Vector2(100f, 300f);
                _beacon2Meters = new Vector2(300f, 500f);
                _targetDist1Meters = 200f;
                _targetDist2Meters = 200f;
                _trueFixMeters = new Vector2(300f, 300f);
            }

            _echoTime1Ms = (int)MathF.Round((2f * _targetDist1Meters / _soundSpeedMs) * 1000f);
            _echoTime2Ms = (int)MathF.Round((2f * _targetDist2Meters / _soundSpeedMs) * 1000f);

            _selectedR1Meters = 150f;
            _selectedR2Meters = 150f;

            StatusReadout = Tf("rte.ui.nav_coord.status", "c={0:0}m/s d=c·Δt/2", _soundSpeedMs);
        }

        private static bool CirclesProperlyIntersect(float d, float r1, float r2)
        {
            return d > MathF.Abs(r1 - r2) + 20f && d < (r1 + r2) - 20f;
        }

        private static Vector2 ComputeInteriorIntersection(Vector2 c1, float r1, Vector2 c2, float r2)
        {
            Vector2 delta = c2 - c1;
            float d = delta.Length();
            if (d < 1f) return (c1 + c2) * 0.5f;

            float a = (r1 * r1 - r2 * r2 + d * d) / (2f * d);
            float hSq = Math.Max(0f, r1 * r1 - a * a);
            float h = MathF.Sqrt(hSq);

            Vector2 dir = delta / d;
            Vector2 pMid = c1 + dir * a;
            Vector2 perp = new Vector2(-dir.Y, dir.X);

            Vector2 i1 = pMid + perp * h;
            Vector2 i2 = pMid - perp * h;

            var chartCenter = new Vector2(300f, 300f);
            return Vector2.DistanceSquared(i1, chartCenter) <= Vector2.DistanceSquared(i2, chartCenter) ? i1 : i2;
        }

        public override void Update(float deltaTime, Rectangle canvasRect, Vector2 mousePos) { }

        public override void OnMouseDown(MinigameMouseButton button, Vector2 mousePos, Rectangle canvasRect)
        {
            if (button != MinigameMouseButton.Left) return;

            GetLayout(canvasRect, out Rectangle gridRect, out Rectangle r1Minus, out Rectangle r1Plus, out Rectangle r2Minus, out Rectangle r2Plus);

            if (r1Minus.Contains(mousePos)) { AdjustRadius(ref _selectedR1Meters, -25f); return; }
            if (r1Plus.Contains(mousePos)) { AdjustRadius(ref _selectedR1Meters, 25f); return; }
            if (r2Minus.Contains(mousePos)) { AdjustRadius(ref _selectedR2Meters, -25f); return; }
            if (r2Plus.Contains(mousePos)) { AdjustRadius(ref _selectedR2Meters, 25f); return; }

            if (gridRect.Contains(mousePos))
            {
                Vector2 fixScreen = MetersToGridScreen(_trueFixMeters, gridRect);
                float captureRadius = MathHelper.Lerp(S(11f), S(19f), Context.EffectiveSkillFactor);

                bool rangesCorrect = MathF.Abs(_selectedR1Meters - _targetDist1Meters) <= 15f &&
                                     MathF.Abs(_selectedR2Meters - _targetDist2Meters) <= 15f;

                if (rangesCorrect && Vector2.Distance(mousePos, fixScreen) <= captureRadius)
                    CompleteSuccess();
                else
                    CompleteFailure();
            }
        }

        public override void OnMouseScroll(int scrollDelta, Vector2 mousePos, Rectangle canvasRect)
        {
            int dir = scrollDelta > 0 ? 1 : -1;
            if (mousePos.Y < canvasRect.Center.Y)
                AdjustRadius(ref _selectedR1Meters, dir * 25f);
            else
                AdjustRadius(ref _selectedR2Meters, dir * 25f);
        }

        private void AdjustRadius(ref float radius, float delta)
        {
            radius = Math.Clamp(radius + delta, 50f, 550f);
            Context.Audio.PlayDialTick();
        }

        public override void Draw(SpriteBatch sb, Rectangle canvasRect, Vector2 mousePos)
        {
            GetLayout(canvasRect, out Rectangle gridRect, out Rectangle r1Minus, out Rectangle r1Plus, out Rectangle r2Minus, out Rectangle r2Plus);

            MinigameRenderHelpers.DrawLeftText(
                sb,
                Tf("rte.ui.nav_coord.echoes", "B1 Δt:{0}ms | B2 Δt:{1}ms", _echoTime1Ms, _echoTime2Ms),
                new Vector2(canvasRect.X + S(6), canvasRect.Y + S(4)),
                MinigameRenderHelpers.CyanTelemetry,
                0.70f * Scale);

            MinigameRenderHelpers.DrawPanelBox(sb, gridRect, new Color(7, 17, 22, 250), MinigameRenderHelpers.BorderSteel, 1);

            for (int i = 1; i <= 3; i++)
            {
                float frac = i / 4f;
                int gx = gridRect.X + (int)(gridRect.Width * frac);
                int gy = gridRect.Y + (int)(gridRect.Height * frac);
                GUI.DrawLine(sb, new Vector2(gx, gridRect.Y + 1), new Vector2(gx, gridRect.Bottom - 1), new Color(24, 48, 56, 150), 1);
                GUI.DrawLine(sb, new Vector2(gridRect.X + 1, gy), new Vector2(gridRect.Right - 1, gy), new Color(24, 48, 56, 150), 1);
            }

            Vector2 jitter = GetJitter(0.4f);
            Vector2 b1Screen = MetersToGridScreen(_beacon1Meters, gridRect) + jitter;
            Vector2 b2Screen = MetersToGridScreen(_beacon2Meters, gridRect) + jitter;

            float pxPerMeter = gridRect.Width / GridMaxMeters;
            MinigameRenderHelpers.DrawCircleOutline(sb, b1Screen, _selectedR1Meters * pxPerMeter, MinigameRenderHelpers.CyanTelemetry, 40, 1);
            MinigameRenderHelpers.DrawCircleOutline(sb, b2Screen, _selectedR2Meters * pxPerMeter, MinigameRenderHelpers.AmberAlert, 40, 1);

            MinigameRenderHelpers.DrawStatusLed(sb, b1Screen, S(3.5f), MinigameRenderHelpers.CyanTelemetry, true);
            MinigameRenderHelpers.DrawLeftText(sb, "B1", b1Screen + new Vector2(S(4), -S(6)), MinigameRenderHelpers.CyanTelemetry, 0.65f * Scale);

            MinigameRenderHelpers.DrawStatusLed(sb, b2Screen, S(3.5f), MinigameRenderHelpers.AmberAlert, true);
            MinigameRenderHelpers.DrawLeftText(sb, "B2", b2Screen + new Vector2(S(4), -S(12)), MinigameRenderHelpers.AmberAlert, 0.65f * Scale);

            MinigameRenderHelpers.DrawLeftText(sb, $"R1:{_selectedR1Meters:0}m", new Vector2(canvasRect.X + S(6), r1Minus.Y + S(2)), MinigameRenderHelpers.CyanTelemetry, 0.68f * Scale);
            MinigameRenderHelpers.DrawActionButton(sb, r1Minus, "-", mousePos, MinigameRenderHelpers.CyanTelemetry);
            MinigameRenderHelpers.DrawActionButton(sb, r1Plus, "+", mousePos, MinigameRenderHelpers.CyanTelemetry);

            MinigameRenderHelpers.DrawLeftText(sb, $"R2:{_selectedR2Meters:0}m", new Vector2(canvasRect.Center.X + S(4), r2Minus.Y + S(2)), MinigameRenderHelpers.AmberAlert, 0.68f * Scale);
            MinigameRenderHelpers.DrawActionButton(sb, r2Minus, "-", mousePos, MinigameRenderHelpers.AmberAlert);
            MinigameRenderHelpers.DrawActionButton(sb, r2Plus, "+", mousePos, MinigameRenderHelpers.AmberAlert);
        }

        private static Vector2 MetersToGridScreen(Vector2 meters, Rectangle gridRect)
        {
            float nx = meters.X / GridMaxMeters;
            float ny = meters.Y / GridMaxMeters;
            return new Vector2(gridRect.X + nx * gridRect.Width, gridRect.Y + ny * gridRect.Height);
        }

        private void GetLayout(
            Rectangle canvas,
            out Rectangle gridRect,
            out Rectangle r1Minus,
            out Rectangle r1Plus,
            out Rectangle r2Minus,
            out Rectangle r2Plus)
        {
            int maxGrid = Math.Max(Si(96), Math.Min(canvas.Width - Si(16), canvas.Height - Si(50)));
            int gridSize = Math.Min(Si(136), maxGrid);
            gridRect = new Rectangle(canvas.Center.X - gridSize / 2, canvas.Y + Si(20), gridSize, gridSize);

            int btnY = canvas.Bottom - Si(24);
            int btnW = Si(19);
            int btnH = Si(19);

            r1Minus = new Rectangle(canvas.Center.X - Si(46), btnY, btnW, btnH);
            r1Plus = new Rectangle(canvas.Center.X - Si(24), btnY, btnW, btnH);

            r2Minus = new Rectangle(canvas.Right - Si(46), btnY, btnW, btnH);
            r2Plus = new Rectangle(canvas.Right - Si(24), btnY, btnW, btnH);
        }
    }
}
#endif