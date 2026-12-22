#if CLIENT
using System;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using RepairTasksEvolved.Client.UI;
using RepairTasksEvolved.Config;
using RepairTasksEvolved.Core;

namespace RepairTasksEvolved.Client.Minigames.Implementations.NavigationTerminal
{
    public sealed partial class NavAlignCoordinatesMinigame : RepairMinigameBase
    {
        private const float GridMaxMeters = 600f;
        private const float MinRadiusMeters = 50f;
        private const float MaxRadiusMeters = 550f;
        private const float RadiusStepMeters = 25f;
        private const float MaxEchoTimeMs = 800f;
        private const float SoundSpeedMs = 1500f;
        private const float RangeMatchToleranceMeters = ModBalanceConfig.Minigames.NavCoordinates.RangeMatchToleranceMeters;
        private const float PingCycleSeconds = ModBalanceConfig.Minigames.NavCoordinates.PingCycleSeconds;
        private const int ScopeSampleCount = 72;

        private enum PendingVisualState : byte
        {
            None = 0,
            SuccessFlash = 1,
            FailureFlash = 2
        }

        private struct ClickRipple
        {
            public bool Active;
            public Vector2 Meters;
            public float Timer;
        }

        private static GraphicsDevice? _renderDevice;
        private static Texture2D? _pixelTex;
        private static Texture2D? _circleTex;
        private static Texture2D? _glowTex;
        private static Texture2D? _sonarBgTex;
        private static Texture2D? _sweepFanTex;

        private static Sprite? _vanillaBeaconSprite;
        private static Rectangle _vanillaBeaconTrimRect;
        private static bool _vanillaBeaconLookupDone;

        private static readonly Color AbyssBg = new Color(10, 14, 16, 255);
        private static readonly Color CardBg = new Color(16, 20, 22, 248);
        private static readonly Color ScopeBg = new Color(9, 12, 14, 255);
        private static readonly Color GridLineColor = new Color(68, 76, 74, 255);
        private static readonly Color GridMinorColor = new Color(46, 52, 52, 255);

        private static readonly Color Beacon1Color = new Color(132, 184, 194, 255);
        private static readonly Color Beacon2Color = new Color(214, 174, 96, 255);
        private static Color NominalGreen => VanillaUiTheme.NominalGreen;
        private static Color CriticalRed => VanillaUiTheme.CriticalRed;
        private static Color BorderNeutral => VanillaUiTheme.BorderSteel;

        private readonly CableRenderHelpers.SparkParticle[] _sparks = new CableRenderHelpers.SparkParticle[24];
        private readonly Vector2[] _scopePoints = new Vector2[ScopeSampleCount];
        private readonly float[] _scopeEnergy = new float[ScopeSampleCount];

        private Vector2 _beacon1Meters;
        private Vector2 _beacon2Meters;
        private Vector2 _trueFixMeters;

        private float _targetDist1Meters;
        private float _targetDist2Meters;
        private int _echoTime1Ms;
        private int _echoTime2Ms;

        private float _selectedR1Meters;
        private float _selectedR2Meters;
        private float _displayR1Meters;
        private float _displayR2Meters;

        private bool _wasR1Aligned;
        private bool _wasR2Aligned;

        private int _activeBeacon = 1;
        private int _draggingBeacon; // 0=none, 1=B1, 2=B2
        private int _draggingScope;  // 0=none, 1=B1, 2=B2
        private int _hoveredBeacon;

        private float _animTime;
        private float _sweepAngle;
        private float _pingPhase1;
        private float _pingPhase2;
        private float _prevPingRadius1;
        private float _prevPingRadius2;
        private float _ringFlash1;
        private float _ringFlash2;
        private float _lockAnim;
        private float _noFixFlashTimer;

        private PendingVisualState _visualState;
        private float _visualStateTimer;

        public override RepairSessionOutcome? OverlayFeedbackOutcome => _visualState switch
        {
            PendingVisualState.SuccessFlash => RepairSessionOutcome.Success,
            PendingVisualState.FailureFlash => RepairSessionOutcome.Failed,
            _ => base.OverlayFeedbackOutcome
        };

        public override float OverlayFeedbackProgress => _visualState switch
        {
            PendingVisualState.SuccessFlash => Math.Clamp(1f - _visualStateTimer / 0.50f, 0f, 1f),
            PendingVisualState.FailureFlash => Math.Clamp(1f - _visualStateTimer / 0.44f, 0f, 1f),
            _ => base.OverlayFeedbackProgress
        };
        private Vector2 _outcomeCenterMeters;
        private Rectangle _lastChartInner;
        private ClickRipple _clickRipple;

        private bool _hasFixCache;
        private Vector2 _currentFixCacheMeters;
        private Vector2 _secondaryFixCacheMeters;
        private bool _hasSecondaryCache;
        private bool _tooFarCache;

        // Caches de layout e strings para evitar recálculos e alocações por frame.
        private Rectangle _lastLayoutCanvas = Rectangle.Empty;
        private float _lastLayoutScale = -1f;
        private Layout _cachedLayout;
        private string _txtLockFix = "FIX";
        private int _cachedEchoMs1 = int.MinValue;
        private int _cachedEchoMs2 = int.MinValue;
        private string _cachedEchoLabel1 = "Δt:0ms";
        private string _cachedEchoLabel2 = "Δt:0ms";
        private int _cachedMetersInt1 = int.MinValue;
        private int _cachedMetersInt2 = int.MinValue;
        private string _cachedMetersLabel1 = "0m";
        private string _cachedMetersLabel2 = "0m";

        protected override void OnInitialize()
        {
            EnsureRenderTextures();
            EnsureVanillaBeaconSprite();
            _lastLayoutCanvas = Rectangle.Empty;
            _lastLayoutScale = -1f;
            _txtLockFix = T("rte.ui.nav_coord.lock", "FIX");
            _cachedEchoMs1 = int.MinValue;
            _cachedEchoMs2 = int.MinValue;
            _cachedMetersInt1 = int.MinValue;
            _cachedMetersInt2 = int.MinValue;

            bool validGeometry = false;
            for (int attempt = 0; attempt < 40; attempt++)
            {
                _beacon1Meters = new Vector2(Rng.Next(3, 6) * 25f, Rng.Next(6, 15) * 25f);
                _beacon2Meters = new Vector2(Rng.Next(6, 17) * 25f, Rng.Next(19, 22) * 25f);

                float beaconDist = Vector2.Distance(_beacon1Meters, _beacon2Meters);
                float r1 = Rng.Next(8, 17) * RadiusStepMeters;
                float r2 = Rng.Next(8, 17) * RadiusStepMeters;

                if (!CirclesProperlyIntersect(beaconDist, r1, r2)) continue;

                Vector2 candidate = ComputeInteriorIntersection(_beacon1Meters, r1, _beacon2Meters, r2, out _, out _);
                float snappedR1 = MathF.Round(Vector2.Distance(_beacon1Meters, candidate) / RadiusStepMeters) * RadiusStepMeters;
                float snappedR2 = MathF.Round(Vector2.Distance(_beacon2Meters, candidate) / RadiusStepMeters) * RadiusStepMeters;

                if (snappedR1 < 100f || snappedR1 > 500f || snappedR2 < 100f || snappedR2 > 500f) continue;

                if (!CirclesProperlyIntersect(beaconDist, snappedR1, snappedR2)) continue;

                Vector2 refinedFix = ComputeInteriorIntersection(_beacon1Meters, snappedR1, _beacon2Meters, snappedR2, out _, out _);
                if (refinedFix.X >= 75f && refinedFix.X <= 525f &&
                    refinedFix.Y >= 75f && refinedFix.Y <= 525f)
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
                _beacon1Meters = new Vector2(100f, 275f);
                _beacon2Meters = new Vector2(325f, 500f);
                _targetDist1Meters = 225f;
                _targetDist2Meters = 225f;
                _trueFixMeters = new Vector2(325f, 275f);
            }

            _echoTime1Ms = (int)MathF.Round((2f * _targetDist1Meters / SoundSpeedMs) * 1000f);
            _echoTime2Ms = (int)MathF.Round((2f * _targetDist2Meters / SoundSpeedMs) * 1000f);

            _selectedR1Meters = PickOffsetStartRadius(_targetDist1Meters);
            _selectedR2Meters = PickOffsetStartRadius(_targetDist2Meters);
            _displayR1Meters = _selectedR1Meters;
            _displayR2Meters = _selectedR2Meters;

            _wasR1Aligned = false;
            _wasR2Aligned = false;
            _activeBeacon = 1;
            _draggingBeacon = 0;
            _draggingScope = 0;
            _hoveredBeacon = 0;

            _animTime = 0f;
            _sweepAngle = (float)(Rng.NextDouble() * MathHelper.TwoPi);
            _pingPhase1 = 0f;
            _pingPhase2 = PingCycleSeconds * 0.5f;
            _prevPingRadius1 = 0f;
            _prevPingRadius2 = 0f;
            _ringFlash1 = 0f;
            _ringFlash2 = 0f;
            _lockAnim = 0f;
            _noFixFlashTimer = 0f;

            _visualState = PendingVisualState.None;
            _visualStateTimer = 0f;
            _outcomeCenterMeters = _trueFixMeters;
            _lastChartInner = Rectangle.Empty;
            _clickRipple = default;
            Array.Clear(_sparks, 0, _sparks.Length);

            RecomputeGeometryCache();
            StatusReadout = string.Empty;
        }

        private float PickOffsetStartRadius(float target)
        {
            for (int i = 0; i < 24; i++)
            {
                float candidate = Rng.Next(3, 21) * RadiusStepMeters;
                if (MathF.Abs(candidate - target) >= 75f) return candidate;
            }

            return target <= 300f ? target + 125f : target - 125f;
        }

        private bool IsR1Aligned => MathF.Abs(_selectedR1Meters - _targetDist1Meters) <= RangeMatchToleranceMeters;
        private bool IsR2Aligned => MathF.Abs(_selectedR2Meters - _targetDist2Meters) <= RangeMatchToleranceMeters;
        private bool AreBothAligned => IsR1Aligned && IsR2Aligned;

        private static bool CirclesProperlyIntersect(float d, float r1, float r2)
        {
            return d > MathF.Abs(r1 - r2) + 20f && d < (r1 + r2) - 20f;
        }

        private static Vector2 ComputeInteriorIntersection(
            Vector2 c1,
            float r1,
            Vector2 c2,
            float r2,
            out Vector2 secondary,
            out bool hasDistinctSecondary)
        {
            Vector2 delta = c2 - c1;
            float d = delta.Length();
            if (d < 1f)
            {
                secondary = (c1 + c2) * 0.5f;
                hasDistinctSecondary = false;
                return secondary;
            }

            float a = (r1 * r1 - r2 * r2 + d * d) / (2f * d);
            float hSq = Math.Max(0f, r1 * r1 - a * a);
            float h = MathF.Sqrt(hSq);

            Vector2 dir = delta / d;
            Vector2 pMid = c1 + dir * a;
            Vector2 perp = new Vector2(-dir.Y, dir.X);

            Vector2 i1 = pMid + perp * h;
            Vector2 i2 = pMid - perp * h;

            var chartCenter = new Vector2(GridMaxMeters * 0.5f, GridMaxMeters * 0.5f);
            bool i1Closer = Vector2.DistanceSquared(i1, chartCenter) <= Vector2.DistanceSquared(i2, chartCenter);
            secondary = i1Closer ? i2 : i1;
            hasDistinctSecondary = h > 6f;
            return i1Closer ? i1 : i2;
        }

        private void RecomputeGeometryCache()
        {
            float d = Vector2.Distance(_beacon1Meters, _beacon2Meters);
            float r1 = _selectedR1Meters;
            float r2 = _selectedR2Meters;

            if (d <= r1 + r2 && d >= MathF.Abs(r1 - r2) && d > 1f)
            {
                _hasFixCache = true;
                _currentFixCacheMeters = ComputeInteriorIntersection(
                    _beacon1Meters, r1, _beacon2Meters, r2,
                    out _secondaryFixCacheMeters, out _hasSecondaryCache);
                _tooFarCache = false;
            }
            else
            {
                _hasFixCache = false;
                _hasSecondaryCache = false;
                _tooFarCache = d > r1 + r2;
            }
        }

        private static Color GetVanillaTextColor()
        {
            Color fallback = new Color(228, 217, 167, 255);
            Color resolved = GUIStyle.TextColorNormal.Value;
            return resolved == default ? fallback : resolved;
        }

        private static void EnsureVanillaBeaconSprite()
        {
            Sprite? direct = GUIStyle.BeaconIcon?.Value?.Sprite;
            if (_vanillaBeaconLookupDone &&
                IsSpriteValid(_vanillaBeaconSprite) &&
                _vanillaBeaconTrimRect.Width > 0 &&
                _vanillaBeaconTrimRect.Height > 0 &&
                (direct == null || ReferenceEquals(direct, _vanillaBeaconSprite)))
            {
                return;
            }

            Sprite? resolved = IsSpriteValid(direct) ? direct : null;
            if (!IsSpriteValid(resolved))
            {
                _vanillaBeaconSprite = null;
                _vanillaBeaconTrimRect = Rectangle.Empty;
                _vanillaBeaconLookupDone = true;
                return;
            }

            if (!ReferenceEquals(resolved, _vanillaBeaconSprite) || _vanillaBeaconTrimRect.Width <= 0 || _vanillaBeaconTrimRect.Height <= 0)
            {
                _vanillaBeaconSprite = resolved;
                _vanillaBeaconTrimRect = ComputeVisibleTrimRect(resolved!);
            }

            _vanillaBeaconLookupDone = true;
        }

        private static Rectangle ComputeVisibleTrimRect(Sprite sprite)
        {
            Rectangle src = sprite.SourceRect;
            Texture2D? tex = sprite.Texture;
            if (tex == null || tex.IsDisposed || tex.Format != SurfaceFormat.Color ||
                src.Width <= 0 || src.Height <= 0 ||
                src.X < 0 || src.Y < 0 || src.Right > tex.Width || src.Bottom > tex.Height)
            {
                return src;
            }

            try
            {
                var pixels = new Color[src.Width * src.Height];
                tex.GetData(0, src, pixels, 0, pixels.Length);

                int minX = src.Width;
                int minY = src.Height;
                int maxX = -1;
                int maxY = -1;

                for (int y = 0; y < src.Height; y++)
                {
                    int rowOffset = y * src.Width;
                    for (int x = 0; x < src.Width; x++)
                    {
                        if (pixels[rowOffset + x].A > 8)
                        {
                            if (x < minX) minX = x;
                            if (x > maxX) maxX = x;
                            if (y < minY) minY = y;
                            if (y > maxY) maxY = y;
                        }
                    }
                }

                if (maxX >= minX && maxY >= minY)
                {
                    return new Rectangle(src.X + minX, src.Y + minY, maxX - minX + 1, maxY - minY + 1);
                }
            }
            catch (Exception ex)
            {
                // Se o driver ou formato impedir leitura do atlas, usa o SourceRect completo.
                ModLog.Warn($"Failed to trim atlas sprite bounds in NavAlignCoordinatesMinigame: {ex.Message}");
            }

            return src;
        }

        private static bool IsSpriteValid(Sprite? sprite)
            => sprite?.Texture != null
               && !sprite.Texture.IsDisposed
               && sprite.SourceRect.Width > 0
               && sprite.SourceRect.Height > 0;

        public override void Update(float deltaTime, Rectangle canvasRect, Vector2 mousePos)
        {
            if (deltaTime <= 0f) return;

            float dt = Math.Min(deltaTime, 0.05f);
            _animTime += dt;
            _sweepAngle = (_sweepAngle + dt * 1.05f) % MathHelper.TwoPi;

            CableRenderHelpers.UpdateSparks(_sparks, dt);

            if (_noFixFlashTimer > 0f)
            {
                _noFixFlashTimer = Math.Max(0f, _noFixFlashTimer - dt);
            }

            if (_clickRipple.Active)
            {
                _clickRipple.Timer += dt;
                if (_clickRipple.Timer >= 0.75f)
                {
                    _clickRipple.Active = false;
                }
            }

            float radiusAlpha = 1f - MathF.Exp(-22f * dt);
            _displayR1Meters = MathHelper.Lerp(_displayR1Meters, _selectedR1Meters, radiusAlpha);
            _displayR2Meters = MathHelper.Lerp(_displayR2Meters, _selectedR2Meters, radiusAlpha);

            _pingPhase1 = (_pingPhase1 + dt) % PingCycleSeconds;
            _pingPhase2 = (_pingPhase2 + dt) % PingCycleSeconds;

            float pingRadius1 = (_pingPhase1 / PingCycleSeconds) * 660f;
            float pingRadius2 = (_pingPhase2 / PingCycleSeconds) * 660f;

            if (_prevPingRadius1 < _displayR1Meters && pingRadius1 >= _displayR1Meters)
            {
                _ringFlash1 = 1f;
            }
            if (_prevPingRadius2 < _displayR2Meters && pingRadius2 >= _displayR2Meters)
            {
                _ringFlash2 = 1f;
            }
            _prevPingRadius1 = pingRadius1;
            _prevPingRadius2 = pingRadius2;

            _ringFlash1 = Math.Max(0f, _ringFlash1 - dt * 2.8f);
            _ringFlash2 = Math.Max(0f, _ringFlash2 - dt * 2.8f);

            float lockTarget = (AreBothAligned && _hasFixCache) ? 1f : 0f;
            float lockAlpha = 1f - MathF.Exp(-10f * dt);
            _lockAnim = MathHelper.Lerp(_lockAnim, lockTarget, lockAlpha);

            if (_visualState != PendingVisualState.None)
            {
                _visualStateTimer -= dt;
                if (_visualStateTimer <= 0f)
                {
                    if (_visualState == PendingVisualState.SuccessFlash)
                    {
                        CompleteSuccess();
                    }
                    else
                    {
                        CompleteFailure();
                    }
                }
                return;
            }

            Layout layout = ComputeLayout(canvasRect);
            _lastChartInner = layout.ChartInner;
            UpdateHoveredBeacon(mousePos, layout);

            if (_draggingBeacon != 0 || _draggingScope != 0)
            {
                if (!IsPrimaryMouseDown())
                {
                    _draggingBeacon = 0;
                    _draggingScope = 0;
                }
                else if (_draggingBeacon != 0)
                {
                    ApplyRingDrag(_draggingBeacon, mousePos, layout.ChartInner);
                }
                else if (_draggingScope != 0)
                {
                    Rectangle scopeRect = _draggingScope == 1 ? layout.B1Scope : layout.B2Scope;
                    ApplyScopeDrag(_draggingScope, mousePos, scopeRect);
                }
            }
        }

        private void UpdateHoveredBeacon(Vector2 mousePos, Layout layout)
        {
            if (_draggingBeacon != 0)
            {
                _hoveredBeacon = _draggingBeacon;
                return;
            }

            if (_draggingScope != 0)
            {
                _hoveredBeacon = _draggingScope;
                return;
            }

            if (layout.B1Card.Contains(mousePos))
            {
                _hoveredBeacon = 1;
                return;
            }

            if (layout.B2Card.Contains(mousePos))
            {
                _hoveredBeacon = 2;
                return;
            }

            if (layout.ChartInner.Contains(mousePos))
            {
                _hoveredBeacon = PickClosestBeaconRing(mousePos, layout.ChartInner, GetGrabBandPx());
                return;
            }

            _hoveredBeacon = 0;
        }

        private float GetGrabBandPx() => MathHelper.Lerp(
            S(ModBalanceConfig.Minigames.NavCoordinates.GrabBandLowSkillPx),
            S(ModBalanceConfig.Minigames.NavCoordinates.GrabBandHighSkillPx),
            Context.EffectiveSkillFactor);

        private int PickClosestBeaconRing(Vector2 mousePos, Rectangle chartInner, float maxBandPx)
        {
            float pxPerMeter = MathF.Min(chartInner.Width, chartInner.Height) / GridMaxMeters;
            Vector2 b1Screen = MetersToGridScreen(_beacon1Meters, chartInner);
            Vector2 b2Screen = MetersToGridScreen(_beacon2Meters, chartInner);

            float d1 = MathF.Abs(Vector2.Distance(mousePos, b1Screen) - _selectedR1Meters * pxPerMeter);
            float d2 = MathF.Abs(Vector2.Distance(mousePos, b2Screen) - _selectedR2Meters * pxPerMeter);

            if (d1 <= d2 && d1 <= maxBandPx) return 1;

            if (d2 < d1 && d2 <= maxBandPx) return 2;

            return 0;
        }

        public override void OnMouseDown(MinigameMouseButton button, Vector2 mousePos, Rectangle canvasRect)
        {
            if (button != MinigameMouseButton.Left || _visualState != PendingVisualState.None) return;

            Layout layout = ComputeLayout(canvasRect);
            _lastChartInner = layout.ChartInner;

            if (layout.B1Minus.Contains(mousePos)) { SetActiveAndAdjust(1, -RadiusStepMeters); return; }
            if (layout.B1Plus.Contains(mousePos)) { SetActiveAndAdjust(1, RadiusStepMeters); return; }
            if (layout.B2Minus.Contains(mousePos)) { SetActiveAndAdjust(2, -RadiusStepMeters); return; }
            if (layout.B2Plus.Contains(mousePos)) { SetActiveAndAdjust(2, RadiusStepMeters); return; }

            if (layout.B1Scope.Contains(mousePos))
            {
                _activeBeacon = 1;
                _draggingScope = 1;
                ApplyScopeDrag(1, mousePos, layout.B1Scope);
                return;
            }

            if (layout.B2Scope.Contains(mousePos))
            {
                _activeBeacon = 2;
                _draggingScope = 2;
                ApplyScopeDrag(2, mousePos, layout.B2Scope);
                return;
            }

            if (layout.B1Card.Contains(mousePos))
            {
                if (_activeBeacon != 1)
                {
                    _activeBeacon = 1;
                    Context.Audio.PlaySwitchToggle();
                }
                return;
            }

            if (layout.B2Card.Contains(mousePos))
            {
                if (_activeBeacon != 2)
                {
                    _activeBeacon = 2;
                    Context.Audio.PlaySwitchToggle();
                }
                return;
            }

            if (layout.ConfirmBtn.Contains(mousePos))
            {
                TrySubmitFix(layout.ChartInner);
                return;
            }

            if (layout.ChartInner.Contains(mousePos))
            {
                if (AreBothAligned && _hasFixCache)
                {
                    Vector2 fixScreen = MetersToGridScreen(_trueFixMeters, layout.ChartInner);
                    float captureRadius = MathHelper.Lerp(
                        S(ModBalanceConfig.Minigames.NavCoordinates.CaptureRadiusLowSkillPx),
                        S(ModBalanceConfig.Minigames.NavCoordinates.CaptureRadiusHighSkillPx),
                        Context.EffectiveSkillFactor);
                    if (Vector2.Distance(mousePos, fixScreen) <= captureRadius)
                    {
                        TrySubmitFix(layout.ChartInner);
                        return;
                    }
                }

                int grabbed = PickClosestBeaconRing(mousePos, layout.ChartInner, GetGrabBandPx());
                if (grabbed != 0)
                {
                    _activeBeacon = grabbed;
                    _draggingBeacon = grabbed;
                    ApplyRingDrag(grabbed, mousePos, layout.ChartInner);
                    return;
                }

                _clickRipple = new ClickRipple
                {
                    Active = true,
                    Meters = ScreenToMeters(mousePos, layout.ChartInner),
                    Timer = 0f
                };
                Context.Audio.PlayDialTick();
            }
        }

        public override void OnMouseUp(MinigameMouseButton button, Vector2 mousePos, Rectangle canvasRect)
        {
            base.OnMouseUp(button, mousePos, canvasRect);
            if (button == MinigameMouseButton.Left)
            {
                _draggingBeacon = 0;
                _draggingScope = 0;
            }
        }

        public override void OnMouseScroll(int scrollDelta, Vector2 mousePos, Rectangle canvasRect)
        {
            if (_visualState != PendingVisualState.None || scrollDelta == 0) return;

            int dir = scrollDelta > 0 ? 1 : -1;
            Layout layout = ComputeLayout(canvasRect);

            if (layout.B1Card.Contains(mousePos))
            {
                SetActiveAndAdjust(1, dir * RadiusStepMeters);
                return;
            }

            if (layout.B2Card.Contains(mousePos))
            {
                SetActiveAndAdjust(2, dir * RadiusStepMeters);
                return;
            }

            if (layout.ChartInner.Contains(mousePos))
            {
                int near = PickClosestBeaconRing(mousePos, layout.ChartInner, float.MaxValue);
                SetActiveAndAdjust(near != 0 ? near : _activeBeacon, dir * RadiusStepMeters);
                return;
            }

            SetActiveAndAdjust(_activeBeacon, dir * RadiusStepMeters);
        }

        public override void OnKeyDown(Keys key)
        {
            if (_visualState != PendingVisualState.None) return;

            switch (key)
            {
                case Keys.Q: SetActiveAndAdjust(1, -RadiusStepMeters); return;
                case Keys.E: SetActiveAndAdjust(1, RadiusStepMeters); return;
                case Keys.A:
                case Keys.Left: SetActiveAndAdjust(2, -RadiusStepMeters); return;
                case Keys.D:
                case Keys.Right: SetActiveAndAdjust(2, RadiusStepMeters); return;
                case Keys.W:
                case Keys.Up: SetActiveAndAdjust(_activeBeacon, RadiusStepMeters); return;
                case Keys.S:
                case Keys.Down: SetActiveAndAdjust(_activeBeacon, -RadiusStepMeters); return;
                case Keys.D1: _activeBeacon = 1; Context.Audio.PlaySwitchToggle(); return;
                case Keys.D2: _activeBeacon = 2; Context.Audio.PlaySwitchToggle(); return;
            }

            base.OnKeyDown(key);
        }

        protected override void OnConfirmShortcut()
        {
            if (_visualState != PendingVisualState.None) return;

            TrySubmitFix(_lastChartInner);
        }

        private void TrySubmitFix(Rectangle chartInner)
        {
            if (!_hasFixCache)
            {
                _noFixFlashTimer = 0.46f;
                _outcomeCenterMeters = new Vector2(GridMaxMeters * 0.5f, GridMaxMeters * 0.5f);
                _visualState = PendingVisualState.FailureFlash;
                _visualStateTimer = 0.44f;
                Context.Audio.PlayBuzzError();
                if (chartInner.Width > 0)
                {
                    CableRenderHelpers.SpawnSparks(_sparks, Rng, chartInner.Center.ToVector2(), CriticalRed, 14, Scale);
                }
                _draggingBeacon = 0;
                _draggingScope = 0;
                return;
            }

            _outcomeCenterMeters = AreBothAligned ? _trueFixMeters : _currentFixCacheMeters;
            Vector2 fxOrigin = chartInner.Width > 0
                ? MetersToGridScreen(_outcomeCenterMeters, chartInner)
                : Vector2.Zero;

            if (AreBothAligned)
            {
                _visualState = PendingVisualState.SuccessFlash;
                _visualStateTimer = 0.50f;
                Context.Audio.PlayBeepSuccess();
                if (chartInner.Width > 0)
                {
                    CableRenderHelpers.SpawnSparks(_sparks, Rng, fxOrigin, Color.White, 12, Scale);
                }
            }
            else
            {
                _visualState = PendingVisualState.FailureFlash;
                _visualStateTimer = 0.42f;
                Context.Audio.PlayBuzzError();
                if (chartInner.Width > 0)
                {
                    CableRenderHelpers.SpawnSparks(_sparks, Rng, fxOrigin, CriticalRed, 14, Scale);
                }
            }

            _draggingBeacon = 0;
            _draggingScope = 0;
        }

        private void SetActiveAndAdjust(int beacon, float delta)
        {
            _activeBeacon = beacon;
            SetBeaconRadius(beacon, (beacon == 1 ? _selectedR1Meters : _selectedR2Meters) + delta);
        }

        private void ApplyRingDrag(int beacon, Vector2 mousePos, Rectangle chartInner)
        {
            float pxPerMeter = MathF.Min(chartInner.Width, chartInner.Height) / GridMaxMeters;
            if (pxPerMeter <= 0.001f) return;

            Vector2 beaconPos = MetersToGridScreen(beacon == 1 ? _beacon1Meters : _beacon2Meters, chartInner);
            float distMeters = Vector2.Distance(mousePos, beaconPos) / pxPerMeter;
            float snapped = MathF.Round(distMeters / RadiusStepMeters) * RadiusStepMeters;
            SetBeaconRadius(beacon, snapped);
        }

        private void ApplyScopeDrag(int beacon, Vector2 mousePos, Rectangle scopeRect)
        {
            float padX = S(5f);
            float usableW = Math.Max(1f, scopeRect.Width - padX * 2f);
            float tNorm = Math.Clamp((mousePos.X - (scopeRect.X + padX)) / usableW, 0f, 1f);
            float timeMs = tNorm * MaxEchoTimeMs;
            float rawMeters = (SoundSpeedMs * (timeMs / 1000f)) * 0.5f;
            float snapped = MathF.Round(rawMeters / RadiusStepMeters) * RadiusStepMeters;
            SetBeaconRadius(beacon, snapped);
        }

        private void SetBeaconRadius(int beacon, float newValue)
        {
            float clamped = Math.Clamp(newValue, MinRadiusMeters, MaxRadiusMeters);
            if (beacon == 1)
            {
                if (MathF.Abs(clamped - _selectedR1Meters) < 0.5f) return;
                _selectedR1Meters = clamped;
                _ringFlash1 = Math.Max(_ringFlash1, 0.40f);
                bool nowAligned = IsR1Aligned;
                if (nowAligned && !_wasR1Aligned) Context.Audio.PlayTorqueClick();
                else Context.Audio.PlayDialTick();
                _wasR1Aligned = nowAligned;
            }
            else
            {
                if (MathF.Abs(clamped - _selectedR2Meters) < 0.5f) return;
                _selectedR2Meters = clamped;
                _ringFlash2 = Math.Max(_ringFlash2, 0.40f);
                bool nowAligned = IsR2Aligned;
                if (nowAligned && !_wasR2Aligned) Context.Audio.PlayTorqueClick();
                else Context.Audio.PlayDialTick();
                _wasR2Aligned = nowAligned;
            }

            RecomputeGeometryCache();
        }
    }
}
#endif
