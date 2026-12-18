#if CLIENT
using System;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using RepairTasksEvolved.Client.UI;

namespace RepairTasksEvolved.Client.Minigames.Implementations.NavigationTerminal
{
    public sealed class NavAlignCoordinatesMinigame : RepairMinigameBase
    {
        private const float GridMaxMeters = 600f;
        private const float MinRadiusMeters = 50f;
        private const float MaxRadiusMeters = 550f;
        private const float RadiusStepMeters = 25f;
        private const float MaxEchoTimeMs = 800f;
        private const float SoundSpeedMs = 1500f;
        private const float RangeMatchToleranceMeters = 15f;
        private const float PingCycleSeconds = 2.6f;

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

        private static Texture2D? _pixelTex;
        private static Texture2D? _circleTex;
        private static Texture2D? _glowTex;
        private static Texture2D? _sonarBgTex;
        private static Texture2D? _sweepFanTex;

        private static readonly Color AbyssBg = new Color(5, 13, 18, 255);
        private static readonly Color CardBg = new Color(9, 17, 23, 246);
        private static readonly Color ScopeBg = new Color(5, 11, 15, 255);
        private static readonly Color GridLineColor = new Color(28, 66, 78, 255);
        private static readonly Color GridMinorColor = new Color(18, 44, 52, 255);

        private readonly CableRenderHelpers.SparkParticle[] _sparks = new CableRenderHelpers.SparkParticle[28];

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
        private Vector2 _outcomeCenterMeters;
        private ClickRipple _clickRipple;

        private float _lastOutcomeCheckTime;
        private bool _hasFixCache;
        private Vector2 _currentFixCacheMeters;
        private Vector2 _secondaryFixCacheMeters;
        private bool _hasSecondaryCache;
        private bool _tooFarCache;

        protected override void OnInitialize()
        {
            EnsureRenderTextures();

            bool validGeometry = false;
            for (int attempt = 0; attempt < 40; attempt++)
            {
                _beacon1Meters = new Vector2(Rng.Next(3, 6) * 25f, Rng.Next(6, 15) * 25f);
                _beacon2Meters = new Vector2(Rng.Next(6, 17) * 25f, Rng.Next(19, 22) * 25f);

                float beaconDist = Vector2.Distance(_beacon1Meters, _beacon2Meters);
                float r1 = Rng.Next(8, 17) * RadiusStepMeters;
                float r2 = Rng.Next(8, 17) * RadiusStepMeters;

                if (!CirclesProperlyIntersect(beaconDist, r1, r2))
                {
                    continue;
                }

                Vector2 candidate = ComputeInteriorIntersection(_beacon1Meters, r1, _beacon2Meters, r2, out _, out _);
                float snappedR1 = MathF.Round(Vector2.Distance(_beacon1Meters, candidate) / RadiusStepMeters) * RadiusStepMeters;
                float snappedR2 = MathF.Round(Vector2.Distance(_beacon2Meters, candidate) / RadiusStepMeters) * RadiusStepMeters;

                if (snappedR1 < 100f || snappedR1 > 500f || snappedR2 < 100f || snappedR2 > 500f)
                {
                    continue;
                }

                if (!CirclesProperlyIntersect(beaconDist, snappedR1, snappedR2))
                {
                    continue;
                }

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
            _clickRipple = default;
            Array.Clear(_sparks, 0, _sparks.Length);

            RecomputeGeometryCache();
            UpdateStatusReadout();
        }

        private float PickOffsetStartRadius(float target)
        {
            for (int i = 0; i < 24; i++)
            {
                float candidate = Rng.Next(3, 21) * RadiusStepMeters; // 75m..500m
                if (MathF.Abs(candidate - target) >= 75f)
                {
                    return candidate;
                }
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

        private void UpdateStatusReadout()
        {
            if (_visualState == PendingVisualState.SuccessFlash)
            {
                StatusReadout = T("rte.ui.nav_coord.lock_ok", "FIX CONFIRMED");
                return;
            }

            if (_visualState == PendingVisualState.FailureFlash)
            {
                StatusReadout = T("rte.ui.nav_coord.lock_err", "TRIANGULATION ERROR");
                return;
            }

            if (AreBothAligned && _hasFixCache)
            {
                StatusReadout = T("rte.ui.nav_coord.ready", "ECHO LOCKED - CLICK FIX");
                return;
            }

            StatusReadout = Tf("rte.ui.nav_coord.status", "c={0:0}m/s d=c·Δt/2", SoundSpeedMs);
        }

        public override void Update(float deltaTime, Rectangle canvasRect, Vector2 mousePos)
        {
            if (deltaTime <= 0f)
            {
                return;
            }

            float dt = Math.Min(deltaTime, 0.05f);
            _animTime += dt;
            _sweepAngle = (_sweepAngle + dt * 1.15f) % MathHelper.TwoPi;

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

            // Smooth spring interpolation for visual radius rings
            float radiusAlpha = 1f - MathF.Exp(-22f * dt);
            _displayR1Meters = MathHelper.Lerp(_displayR1Meters, _selectedR1Meters, radiusAlpha);
            _displayR2Meters = MathHelper.Lerp(_displayR2Meters, _selectedR2Meters, radiusAlpha);

            // Ping wave expansion & ring resonance flash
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

            // Handle outcome transition animations
            if (_visualState != PendingVisualState.None)
            {
                _visualStateTimer -= dt;
                _lastOutcomeCheckTime += dt;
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
                UpdateStatusReadout();
                return;
            }

            Layout layout = ComputeLayout(canvasRect);
            UpdateHoveredBeacon(mousePos, layout);

            // Handle active ring / oscilloscope dragging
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

            UpdateStatusReadout();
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
                float grabBand = GetGrabBandPx();
                int closest = PickClosestBeaconRing(mousePos, layout.ChartInner, grabBand, out _);
                _hoveredBeacon = closest;
                return;
            }

            _hoveredBeacon = 0;
        }

        private float GetGrabBandPx() => MathHelper.Lerp(S(11f), S(15f), Context.EffectiveSkillFactor);

        private int PickClosestBeaconRing(Vector2 mousePos, Rectangle chartInner, float maxBandPx, out float bestDistPx)
        {
            float pxPerMeter = chartInner.Width / GridMaxMeters;
            Vector2 b1Screen = MetersToGridScreen(_beacon1Meters, chartInner);
            Vector2 b2Screen = MetersToGridScreen(_beacon2Meters, chartInner);

            float d1 = MathF.Abs(Vector2.Distance(mousePos, b1Screen) - _selectedR1Meters * pxPerMeter);
            float d2 = MathF.Abs(Vector2.Distance(mousePos, b2Screen) - _selectedR2Meters * pxPerMeter);

            if (d1 <= d2 && d1 <= maxBandPx)
            {
                bestDistPx = d1;
                return 1;
            }

            if (d2 < d1 && d2 <= maxBandPx)
            {
                bestDistPx = d2;
                return 2;
            }

            bestDistPx = Math.Min(d1, d2);
            return 0;
        }

        public override void OnMouseDown(MinigameMouseButton button, Vector2 mousePos, Rectangle canvasRect)
        {
            if (button != MinigameMouseButton.Left || _visualState != PendingVisualState.None)
            {
                return;
            }

            Layout layout = ComputeLayout(canvasRect);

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

            if (layout.ConfirmBtn.Contains(mousePos))
            {
                TrySubmitFix(layout.ChartInner);
                return;
            }

            if (layout.ChartInner.Contains(mousePos))
            {
                // When both echo gates are locked and the player clicks the glowing FIX reticle, confirm immediately.
                if (AreBothAligned && _hasFixCache)
                {
                    Vector2 fixScreen = MetersToGridScreen(_trueFixMeters, layout.ChartInner);
                    float captureRadius = MathHelper.Lerp(S(13f), S(21f), Context.EffectiveSkillFactor);
                    if (Vector2.Distance(mousePos, fixScreen) <= captureRadius)
                    {
                        TrySubmitFix(layout.ChartInner);
                        return;
                    }
                }

                // Otherwise grab whichever ring perimeter is under the cursor for direct manipulation.
                int grabbed = PickClosestBeaconRing(mousePos, layout.ChartInner, GetGrabBandPx(), out _);
                if (grabbed != 0)
                {
                    _activeBeacon = grabbed;
                    _draggingBeacon = grabbed;
                    ApplyRingDrag(grabbed, mousePos, layout.ChartInner);
                    return;
                }

                // Clicking open water emits a harmless passive ping ripple.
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
            if (_visualState != PendingVisualState.None || scrollDelta == 0)
            {
                return;
            }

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
                int near = PickClosestBeaconRing(mousePos, layout.ChartInner, float.MaxValue, out _);
                SetActiveAndAdjust(near != 0 ? near : _activeBeacon, dir * RadiusStepMeters);
                return;
            }

            SetActiveAndAdjust(_activeBeacon, dir * RadiusStepMeters);
        }

        public override void OnKeyDown(Keys key)
        {
            if (_visualState != PendingVisualState.None)
            {
                return;
            }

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
            if (_visualState != PendingVisualState.None)
            {
                return;
            }

            // Use a nominal chart origin when confirmed via keyboard shortcut
            TrySubmitFix(Rectangle.Empty);
        }

        private void TrySubmitFix(Rectangle chartInner)
        {
            if (!_hasFixCache)
            {
                _noFixFlashTimer = 0.55f;
                Context.Audio.PlayBuzzError();
                return;
            }

            _outcomeCenterMeters = AreBothAligned ? _trueFixMeters : _currentFixCacheMeters;
            Vector2 fxOrigin = chartInner.Width > 0
                ? MetersToGridScreen(_outcomeCenterMeters, chartInner)
                : Vector2.Zero;

            if (AreBothAligned)
            {
                _visualState = PendingVisualState.SuccessFlash;
                _visualStateTimer = 0.55f;
                Context.Audio.PlayBeepSuccess();
                if (chartInner.Width > 0)
                {
                    CableRenderHelpers.SpawnSparks(_sparks, Rng, fxOrigin, MinigameRenderHelpers.NominalGreen, 14, Scale);
                }
            }
            else
            {
                _visualState = PendingVisualState.FailureFlash;
                _visualStateTimer = 0.45f;
                Context.Audio.PlayBuzzError();
                if (chartInner.Width > 0)
                {
                    CableRenderHelpers.SpawnSparks(_sparks, Rng, fxOrigin, MinigameRenderHelpers.CriticalRed, 16, Scale);
                }
            }

            _draggingBeacon = 0;
            _draggingScope = 0;
            UpdateStatusReadout();
        }

        private void SetActiveAndAdjust(int beacon, float delta)
        {
            _activeBeacon = beacon;
            if (beacon == 1)
            {
                SetBeaconRadius(1, _selectedR1Meters + delta);
            }
            else
            {
                SetBeaconRadius(2, _selectedR2Meters + delta);
            }
        }

        private void ApplyRingDrag(int beacon, Vector2 mousePos, Rectangle chartInner)
        {
            float pxPerMeter = chartInner.Width / GridMaxMeters;
            if (pxPerMeter <= 0.001f)
            {
                return;
            }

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
                _ringFlash1 = Math.Max(_ringFlash1, 0.45f);
                bool nowAligned = IsR1Aligned;
                if (nowAligned && !_wasR1Aligned)
                {
                    Context.Audio.PlayTorqueClick();
                }
                else
                {
                    Context.Audio.PlayDialTick();
                }
                _wasR1Aligned = nowAligned;
            }
            else
            {
                if (MathF.Abs(clamped - _selectedR2Meters) < 0.5f) return;
                _selectedR2Meters = clamped;
                _ringFlash2 = Math.Max(_ringFlash2, 0.45f);
                bool nowAligned = IsR2Aligned;
                if (nowAligned && !_wasR2Aligned)
                {
                    Context.Audio.PlayTorqueClick();
                }
                else
                {
                    Context.Audio.PlayDialTick();
                }
                _wasR2Aligned = nowAligned;
            }

            RecomputeGeometryCache();
        }

        public override void Draw(SpriteBatch sb, Rectangle canvasRect, Vector2 mousePos)
        {
            EnsureRenderTextures();
            Layout layout = ComputeLayout(canvasRect);

            Vector2 jitter = GetJitter(_visualState == PendingVisualState.FailureFlash ? 1.4f : 0.45f);
            if (_visualState == PendingVisualState.FailureFlash)
            {
                jitter += new Vector2(
                    MathF.Sin(_animTime * 95f) * S(2.5f),
                    MathF.Cos(_animTime * 83f) * S(2.0f));
            }

            DrawSonarViewport(sb, layout, mousePos, jitter);
            DrawBeaconCard(
                sb,
                cardRect: layout.B1Card,
                scopeRect: layout.B1Scope,
                minusBtn: layout.B1Minus,
                plusBtn: layout.B1Plus,
                beaconIndex: 1,
                label: "B1",
                echoTimeMs: _echoTime1Ms,
                selectedMeters: _selectedR1Meters,
                displayMeters: _displayR1Meters,
                accentColor: MinigameRenderHelpers.CyanTelemetry,
                aligned: IsR1Aligned,
                pingFlash: _ringFlash1,
                mousePos: mousePos);

            DrawBeaconCard(
                sb,
                cardRect: layout.B2Card,
                scopeRect: layout.B2Scope,
                minusBtn: layout.B2Minus,
                plusBtn: layout.B2Plus,
                beaconIndex: 2,
                label: "B2",
                echoTimeMs: _echoTime2Ms,
                selectedMeters: _selectedR2Meters,
                displayMeters: _displayR2Meters,
                accentColor: MinigameRenderHelpers.AmberAlert,
                aligned: IsR2Aligned,
                pingFlash: _ringFlash2,
                mousePos: mousePos);

            DrawStatusAndConfirmPanel(sb, layout, mousePos);

            // Sparks drawn above chassis for crisp confirmation punch
            CableRenderHelpers.DrawSparks(sb, _sparks, Scale);
        }

        private void DrawSonarViewport(SpriteBatch sb, Layout layout, Vector2 mousePos, Vector2 jitter)
        {
            Rectangle outer = layout.GridRect;
            Rectangle inner = layout.ChartInner;

            // Industrial outer bezel + corner mounting screws
            Color bezelBorder = _visualState == PendingVisualState.SuccessFlash
                ? MinigameRenderHelpers.NominalGreen
                : (_visualState == PendingVisualState.FailureFlash
                    ? MinigameRenderHelpers.CriticalRed
                    : (AreBothAligned && _hasFixCache
                        ? Color.Lerp(MinigameRenderHelpers.BorderSteel, MinigameRenderHelpers.NominalGreen, 0.55f + 0.35f * MathF.Sin(_animTime * 6f))
                        : MinigameRenderHelpers.BorderSteel));

            MinigameRenderHelpers.DrawPanelBox(sb, outer, AbyssBg, bezelBorder, 1);

            if (inner.Width <= 4 || inner.Height <= 4)
            {
                return;
            }

            Rectangle prevScissor = sb.GraphicsDevice.ScissorRectangle;
            RasterizerState prevRasterizer = sb.GraphicsDevice.RasterizerState;
            Rectangle viewportBounds = sb.GraphicsDevice.Viewport.Bounds;

            Rectangle clipped = Rectangle.Intersect(inner, viewportBounds);
            if (prevScissor.Width > 0 && prevScissor.Height > 0)
            {
                Rectangle withPrev = Rectangle.Intersect(prevScissor, clipped);
                if (withPrev.Width > 0 && withPrev.Height > 0)
                {
                    clipped = withPrev;
                }
            }

            bool useScissor = clipped.Width > 0 && clipped.Height > 0;
            if (useScissor)
            {
                sb.End();
                sb.GraphicsDevice.ScissorRectangle = clipped;
                sb.Begin(SpriteSortMode.Deferred, samplerState: GUI.SamplerState, rasterizerState: GameMain.ScissorTestEnable);
            }

            try
            {
                DrawSonarInterior(sb, inner, mousePos, jitter);
            }
            finally
            {
                if (useScissor)
                {
                    sb.End();
                    sb.GraphicsDevice.ScissorRectangle = prevScissor;
                    sb.Begin(SpriteSortMode.Deferred, samplerState: GUI.SamplerState, rasterizerState: prevRasterizer);
                }
            }

            // Tiny corner frame brackets & mounting screws over bezel edge
            DrawCornerBrackets(sb, inner, S(8f), Premul(bezelBorder, 0.72f), Math.Max(1f, S(1.2f)));
            MinigameRenderHelpers.DrawChassisCornerBolts(sb, outer, Scale * 0.85f);
        }

        private void DrawSonarInterior(SpriteBatch sb, Rectangle inner, Vector2 mousePos, Vector2 jitter)
        {
            Vector2 center = inner.Center.ToVector2() + jitter * 0.2f;
            float pxPerMeter = inner.Width / GridMaxMeters;

            // 1. Pre-baked deep bathymetric CRT background
            if (_sonarBgTex != null)
            {
                sb.Draw(_sonarBgTex, inner, Color.White);
            }
            else
            {
                DrawSolidRect(sb, inner, AbyssBg);
            }

            // 2. Polar range guide rings around chart center
            DrawCircleArc(sb, center, 150f * pxPerMeter, 0f, MathHelper.TwoPi, Premul(GridMinorColor, 0.65f), 1f, 56);
            DrawCircleArc(sb, center, 300f * pxPerMeter, 0f, MathHelper.TwoPi, Premul(GridMinorColor, 0.45f), 1f, 64);

            // 3. Cartesian grid + edge ruler ticks (0..600m)
            for (int m = 150; m < 600; m += 150)
            {
                float frac = m / GridMaxMeters;
                float gx = inner.X + inner.Width * frac;
                float gy = inner.Y + inner.Height * frac;
                DrawLineAA(sb, new Vector2(gx, inner.Y), new Vector2(gx, inner.Bottom), Premul(GridLineColor, m == 300 ? 0.55f : 0.35f), 1f);
                DrawLineAA(sb, new Vector2(inner.X, gy), new Vector2(inner.Right, gy), Premul(GridLineColor, m == 300 ? 0.55f : 0.35f), 1f);
            }

            for (int m = 50; m < 600; m += 50)
            {
                float frac = m / GridMaxMeters;
                float tickLen = (m % 150 == 0) ? S(5f) : S(2.8f);
                float gx = inner.X + inner.Width * frac;
                float gy = inner.Y + inner.Height * frac;
                Color tc = Premul(MinigameRenderHelpers.CyanTelemetry, m % 150 == 0 ? 0.38f : 0.20f);
                DrawLineAA(sb, new Vector2(gx, inner.Y), new Vector2(gx, inner.Y + tickLen), tc, 1f);
                DrawLineAA(sb, new Vector2(inner.X, gy), new Vector2(inner.X + tickLen, gy), tc, 1f);
            }

            // Tiny axis scale labels inside top & left margins
            DrawMicroLabel(sb, "150", new Vector2(inner.X + inner.Width * 0.25f + S(2), inner.Y + S(2)), Premul(MinigameRenderHelpers.CyanTelemetry, 0.42f));
            DrawMicroLabel(sb, "300", new Vector2(inner.X + inner.Width * 0.50f + S(2), inner.Y + S(2)), Premul(MinigameRenderHelpers.CyanTelemetry, 0.42f));
            DrawMicroLabel(sb, "450", new Vector2(inner.X + inner.Width * 0.75f + S(2), inner.Y + S(2)), Premul(MinigameRenderHelpers.CyanTelemetry, 0.42f));

            // 4. Rotating phosphor sweep fan
            if (_sweepFanTex != null)
            {
                float sweepScale = (inner.Width * 1.48f) / _sweepFanTex.Width;
                sb.Draw(
                    _sweepFanTex,
                    center,
                    null,
                    Premul(new Color(70, 210, 225, 255), 0.34f),
                    _sweepAngle,
                    new Vector2(_sweepFanTex.Width * 0.5f, _sweepFanTex.Height * 0.5f),
                    sweepScale,
                    SpriteEffects.None,
                    0f);
            }

            // 5. Passive ambient marine static blips
            DrawAmbientStaticBlips(sb, inner, jitter);

            // 6. Expanding hydroacoustic TX ping waves from B1 and B2
            Vector2 b1Screen = MetersToGridScreen(_beacon1Meters, inner) + jitter;
            Vector2 b2Screen = MetersToGridScreen(_beacon2Meters, inner) + jitter;

            DrawPingWave(sb, b1Screen, (_pingPhase1 / PingCycleSeconds) * 660f * pxPerMeter, _pingPhase1 / PingCycleSeconds, MinigameRenderHelpers.CyanTelemetry);
            DrawPingWave(sb, b2Screen, (_pingPhase2 / PingCycleSeconds) * 660f * pxPerMeter, _pingPhase2 / PingCycleSeconds, MinigameRenderHelpers.AmberAlert);

            if (_clickRipple.Active)
            {
                float t = _clickRipple.Timer / 0.75f;
                Vector2 cp = MetersToGridScreen(_clickRipple.Meters, inner) + jitter;
                float cr = S(4f) + t * S(26f);
                DrawCircleArc(sb, cp, cr, 0f, MathHelper.TwoPi, Premul(MinigameRenderHelpers.TextPrimary, (1f - t) * 0.45f), Math.Max(1f, S(1.1f)), 32);
            }

            // 7. Non-intersection gap helper or live triangulation bearing vectors
            float r1Px = _displayR1Meters * pxPerMeter;
            float r2Px = _displayR2Meters * pxPerMeter;

            if (_hasFixCache)
            {
                Vector2 fixScreen = MetersToGridScreen(_currentFixCacheMeters, inner) + jitter;
                DrawDashedLineAA(sb, b1Screen, fixScreen, Premul(MinigameRenderHelpers.CyanTelemetry, AreBothAligned ? 0.55f : 0.28f), S(4f), S(3f), 1f);
                DrawDashedLineAA(sb, b2Screen, fixScreen, Premul(MinigameRenderHelpers.AmberAlert, AreBothAligned ? 0.55f : 0.28f), S(4f), S(3f), 1f);

                if (_hasSecondaryCache)
                {
                    Vector2 ghostScreen = MetersToGridScreen(_secondaryFixCacheMeters, inner) + jitter;
                    if (inner.Contains(ghostScreen))
                    {
                        float g = S(4f);
                        Color gc = Premul(MinigameRenderHelpers.TextMuted, 0.35f);
                        DrawLineAA(sb, ghostScreen + new Vector2(-g, -g), ghostScreen + new Vector2(g, g), gc, 1f);
                        DrawLineAA(sb, ghostScreen + new Vector2(-g, g), ghostScreen + new Vector2(g, -g), gc, 1f);
                    }
                }
            }
            else
            {
                DrawNoIntersectionIndicator(sb, b1Screen, r1Px, b2Screen, r2Px);
            }

            // 8. Interactive calibrated range rings (with resonance lock halo)
            DrawTunedRangeRing(
                sb, b1Screen, r1Px, _displayR1Meters,
                MinigameRenderHelpers.CyanTelemetry,
                aligned: IsR1Aligned,
                focused: _hoveredBeacon == 1 || _draggingBeacon == 1 || _draggingScope == 1,
                pingFlash: _ringFlash1,
                mousePos: mousePos,
                chartInner: inner);

            DrawTunedRangeRing(
                sb, b2Screen, r2Px, _displayR2Meters,
                MinigameRenderHelpers.AmberAlert,
                aligned: IsR2Aligned,
                focused: _hoveredBeacon == 2 || _draggingBeacon == 2 || _draggingScope == 2,
                pingFlash: _ringFlash2,
                mousePos: mousePos,
                chartInner: inner);

            // 9. Live intersection reticle / materializing submarine contact
            if (_hasFixCache)
            {
                Vector2 fixScreen = MetersToGridScreen(_currentFixCacheMeters, inner) + jitter;
                DrawFixReticle(sb, fixScreen, AreBothAligned, mousePos);
            }

            // 10. Hydroacoustic transponder beacons B1 & B2
            DrawBeaconGlyph(sb, b1Screen, "B1", MinigameRenderHelpers.CyanTelemetry, inner, IsR1Aligned, _activeBeacon == 1);
            DrawBeaconGlyph(sb, b2Screen, "B2", MinigameRenderHelpers.AmberAlert, inner, IsR2Aligned, _activeBeacon == 2);

            // 11. Subtle CRT badge top-right + live acoustic playback tag bottom-left
            float pulse = 0.55f + 0.45f * MathF.Sin(_animTime * 4.5f);
            DrawFilledCircleAA(sb, new Vector2(inner.Right - S(8), inner.Y + S(8)), S(2.4f), Premul(MinigameRenderHelpers.NominalGreen, pulse));
            DrawMicroLabel(sb, "SONAR", new Vector2(inner.Right - S(38), inner.Y + S(3.5f)), Premul(MinigameRenderHelpers.TextPrimary, 0.55f));
            DrawMicroLabel(sb, $"{SoundSpeedMs:0} m/s", new Vector2(inner.X + S(4), inner.Bottom - S(11)), Premul(MinigameRenderHelpers.CyanTelemetry, 0.52f));

            // 12. Success / Failure shockwave overlay inside CRT
            if (_visualState != PendingVisualState.None)
            {
                DrawOutcomeShockwave(sb, inner, jitter);
            }
        }

        private void DrawTunedRangeRing(
            SpriteBatch sb,
            Vector2 beaconPos,
            float radiusPx,
            float meters,
            Color baseColor,
            bool aligned,
            bool focused,
            float pingFlash,
            Vector2 mousePos,
            Rectangle chartInner)
        {
            Color drawCol = aligned
                ? Color.Lerp(baseColor, MinigameRenderHelpers.NominalGreen, 0.65f)
                : baseColor;

            int segments = Math.Clamp((int)(radiusPx * 1.45f), 40, 96);

            // Soft outer glow bloom
            float glowAlpha = (focused ? 0.24f : 0.11f) + pingFlash * 0.25f + (aligned ? 0.14f : 0f);
            DrawCircleArc(sb, beaconPos, radiusPx, 0f, MathHelper.TwoPi, Premul(drawCol, glowAlpha), S(focused ? 5.0f : 3.4f), segments);

            // Primary crisp vector stroke
            float strokeW = Math.Max(1.1f, S(focused ? 2.0f : (aligned ? 1.8f : 1.35f)));
            float coreAlpha = (focused ? 0.96f : 0.78f) + pingFlash * 0.20f;
            DrawCircleArc(sb, beaconPos, radiusPx, 0f, MathHelper.TwoPi, Premul(drawCol, Math.Min(1f, coreAlpha)), strokeW, segments);

            // Double inner calibration ring when echo-locked
            if (aligned)
            {
                DrawCircleArc(sb, beaconPos, Math.Max(2f, radiusPx - S(3.2f)), 0f, MathHelper.TwoPi, Premul(MinigameRenderHelpers.NominalGreen, 0.55f), Math.Max(0.8f, S(0.9f)), segments);
            }

            // Radial caliper arm & draggable diamond handle when hovering or dragging
            if (focused || aligned)
            {
                Vector2 dir = Vector2.Normalize(mousePos - beaconPos);
                if (float.IsNaN(dir.X) || float.IsNaN(dir.Y))
                {
                    dir = new Vector2(0.707f, -0.707f);
                }

                // If not actively dragging inside the chart, point caliper toward chart center
                if (!chartInner.Contains(mousePos) || _draggingScope != 0)
                {
                    dir = Vector2.Normalize(chartInner.Center.ToVector2() - beaconPos);
                    if (float.IsNaN(dir.X) || float.IsNaN(dir.Y))
                    {
                        dir = new Vector2(0.707f, -0.707f);
                    }
                }

                Vector2 rimPt = beaconPos + dir * radiusPx;
                if (focused)
                {
                    DrawDashedLineAA(sb, beaconPos, rimPt, Premul(drawCol, 0.45f), S(3.5f), S(3f), Math.Max(0.9f, S(1f)));
                    DrawDiamond(sb, rimPt, S(4.2f), Premul(drawCol, 0.95f), Premul(AbyssBg, 0.95f), Math.Max(1f, S(1.2f)));

                    Vector2 tagPos = Vector2.Lerp(beaconPos, rimPt, 0.58f) + new Vector2(-S(14), -S(10));
                    tagPos.X = Math.Clamp(tagPos.X, chartInner.X + S(4), chartInner.Right - S(34));
                    tagPos.Y = Math.Clamp(tagPos.Y, chartInner.Y + S(12), chartInner.Bottom - S(16));
                    DrawSolidRect(sb, new Rectangle((int)tagPos.X - 2, (int)tagPos.Y - 1, Si(30), Si(11)), Premul(AbyssBg, 0.85f));
                    DrawMicroLabel(sb, $"{meters:0}m", tagPos, drawCol);
                }
            }
        }

        private void DrawNoIntersectionIndicator(SpriteBatch sb, Vector2 b1, float r1, Vector2 b2, float r2)
        {
            Vector2 delta = b2 - b1;
            float d = delta.Length();
            if (d < 1f) return;

            Vector2 dir = delta / d;
            Vector2 edge1 = b1 + dir * r1;
            Vector2 edge2 = b2 - dir * r2;
            if (!_tooFarCache)
            {
                // One ring completely encloses the other: connect outer rim sides
                edge1 = b1 + dir * (r1 > r2 ? r1 : -r1);
                edge2 = b2 + dir * (r1 > r2 ? r2 : -r2);
            }

            float pulse = 0.45f + 0.45f * MathF.Sin(_animTime * 6f);
            Color warnCol = Premul(MinigameRenderHelpers.CriticalRed, pulse * (_noFixFlashTimer > 0f ? 1f : 0.7f));
            DrawDashedLineAA(sb, edge1, edge2, warnCol, S(3f), S(3f), Math.Max(1f, S(1.2f)));

            Vector2 mid = (edge1 + edge2) * 0.5f;
            DrawMicroLabel(sb, _tooFarCache ? "FAR" : "IN", mid + new Vector2(-S(8), -S(6)), warnCol);
        }

        private void DrawFixReticle(SpriteBatch sb, Vector2 fixPos, bool locked, Vector2 mousePos)
        {
            float pulse = 0.5f + 0.5f * MathF.Sin(_animTime * (locked ? 7f : 3.5f));
            Color col = locked ? MinigameRenderHelpers.NominalGreen : MinigameRenderHelpers.AmberAlert;

            bool hovered = Vector2.Distance(mousePos, fixPos) <= MathHelper.Lerp(S(13f), S(21f), Context.EffectiveSkillFactor);

            // Soft volumetric glow at the triangulation point
            DrawGlow(sb, fixPos, locked ? S(22f + pulse * 6f) : S(14f), col, locked ? 0.36f : 0.16f);

            // Rotating caliper brackets closing inward as lockAnim -> 1
            float bracketR = MathHelper.Lerp(S(13f), S(8.5f), _lockAnim) + (hovered && locked ? S(1.5f) : 0f);
            float spin = locked ? _animTime * 0.6f : _animTime * 1.4f;

            for (int i = 0; i < 4; i++)
            {
                float start = spin + i * MathHelper.PiOver2 + 0.22f;
                DrawCircleArc(sb, fixPos, bracketR, start, 0.72f, Premul(col, locked ? 0.96f : 0.72f), Math.Max(1.1f, S(1.7f)), 10);
            }

            if (locked)
            {
                // Materialize stylized vector submarine contact silhouette on lock!
                DrawSubmarineContactGlyph(sb, fixPos, S(6.5f), Premul(MinigameRenderHelpers.NominalGreen, 0.85f + pulse * 0.15f));
                DrawCircleArc(sb, fixPos, S(12f + ((_animTime * 1.4f) % 1f) * 14f), 0f, MathHelper.TwoPi, Premul(MinigameRenderHelpers.NominalGreen, (1f - ((_animTime * 1.4f) % 1f)) * 0.5f), 1f, 28);
            }
            else
            {
                DrawDiamond(sb, fixPos, S(3.5f), Premul(col, 0.9f), Premul(AbyssBg, 0.95f), 1f);
            }
        }

        private void DrawSubmarineContactGlyph(SpriteBatch sb, Vector2 center, float size, Color color)
        {
            // Minimal hull body + sail fin + tail planes
            Vector2 nose = center + new Vector2(size * 1.15f, 0f);
            Vector2 tail = center + new Vector2(-size * 1.15f, 0f);
            DrawLineAA(sb, tail + new Vector2(size * 0.25f, 0f), nose - new Vector2(size * 0.2f, 0f), color, Math.Max(2f, S(3.8f)));
            DrawFilledCircleAA(sb, nose - new Vector2(size * 0.2f, 0f), S(1.9f), color);
            DrawFilledCircleAA(sb, tail + new Vector2(size * 0.35f, 0f), S(1.5f), color);
            // Conning tower sail
            DrawLineAA(sb, center + new Vector2(-S(0.6f), -S(1.8f)), center + new Vector2(S(1.6f), -S(1.8f)), color, Math.Max(1.2f, S(2.0f)));
            DrawLineAA(sb, center + new Vector2(-S(0.8f), 0f), center + new Vector2(-S(0.6f), -S(2.1f)), color, Math.Max(1.0f, S(1.5f)));
            // Tail fin
            DrawLineAA(sb, tail + new Vector2(S(0.5f), -S(2.2f)), tail + new Vector2(S(0.5f), S(2.2f)), color, Math.Max(1.0f, S(1.4f)));
        }

        private void DrawBeaconGlyph(SpriteBatch sb, Vector2 pos, string name, Color accent, Rectangle inner, bool aligned, bool isActive)
        {
            float pulse = 0.5f + 0.5f * MathF.Sin(_animTime * 5f + (name == "B2" ? 1.5f : 0f));
            Color col = aligned ? Color.Lerp(accent, MinigameRenderHelpers.NominalGreen, 0.55f) : accent;

            DrawGlow(sb, pos, S(isActive ? 13f : 9f), col, isActive ? 0.34f : 0.20f);
            DrawCircleArc(sb, pos, S(6.2f + pulse * 1.4f), 0f, MathHelper.TwoPi, Premul(col, 0.48f), 1f, 20);
            DrawDiamond(sb, pos, S(4.2f), Premul(col, 0.98f), new Color(8, 18, 24, 255), Math.Max(1f, S(1.2f)));
            DrawFilledCircleAA(sb, pos, S(1.7f), aligned ? MinigameRenderHelpers.NominalGreen : Color.White);

            Vector2 labelOffset = new Vector2(S(6f), -S(7f));
            if (pos.X + S(22f) > inner.Right) labelOffset.X = -S(18f);
            if (pos.Y - S(12f) < inner.Y) labelOffset.Y = S(4f);
            if (pos.Y + S(12f) > inner.Bottom) labelOffset.Y = -S(12f);

            DrawMicroLabel(sb, name, pos + labelOffset, col);
        }

        private void DrawPingWave(SpriteBatch sb, Vector2 origin, float radiusPx, float normalizedLife, Color color)
        {
            if (radiusPx < 2f) return;
            float fade = MathF.Pow(1f - normalizedLife, 1.85f);
            if (fade <= 0.02f) return;

            int segs = Math.Clamp((int)(radiusPx * 1.2f), 28, 76);
            DrawCircleArc(sb, origin, radiusPx, 0f, MathHelper.TwoPi, Premul(color, fade * 0.34f), Math.Max(0.9f, S(1.2f)), segs);
        }

        private void DrawAmbientStaticBlips(SpriteBatch sb, Rectangle inner, Vector2 jitter)
        {
            float instab = Context.SubmarineInstability;
            int blipCount = 4 + (int)(instab * 6f);
            for (int i = 0; i < blipCount; i++)
            {
                float seed = i * 37.13f + MathF.Floor((_animTime + i * 0.41f) * 0.7f) * 19.7f;
                float u = Frac(MathF.Sin(seed) * 43758.5453f);
                float v = Frac(MathF.Sin(seed * 1.37f) * 24634.6345f);
                float life = Frac(_animTime * 0.7f + i * 0.41f);
                float alpha = MathF.Sin(life * MathHelper.Pi) * (0.14f + instab * 0.14f);

                Vector2 bp = new Vector2(inner.X + u * inner.Width, inner.Y + v * inner.Height) + jitter * 0.4f;
                DrawFilledCircleAA(sb, bp, S(1.2f), Premul(MinigameRenderHelpers.CyanTelemetry, alpha));
            }
        }

        private void DrawOutcomeShockwave(SpriteBatch sb, Rectangle inner, Vector2 jitter)
        {
            bool ok = _visualState == PendingVisualState.SuccessFlash;
            float total = ok ? 0.55f : 0.45f;
            float p = 1f - Math.Clamp(_visualStateTimer / total, 0f, 1f);
            Color col = ok ? MinigameRenderHelpers.NominalGreen : MinigameRenderHelpers.CriticalRed;

            Vector2 origin = MetersToGridScreen(_outcomeCenterMeters, inner) + jitter;
            float waveR = S(6f) + p * inner.Width * 0.85f;
            DrawCircleArc(sb, origin, waveR, 0f, MathHelper.TwoPi, Premul(col, (1f - p) * 0.90f), Math.Max(1.5f, S(3.2f * (1f - p * 0.5f))), 64);
            DrawSolidRect(sb, inner, Premul(col, (1f - p) * (ok ? 0.16f : 0.24f)));

            string badge = ok ? "LOCKED" : "ERROR";
            DrawCrispCenteredText(sb, badge, inner.Center.ToVector2(), col, 0.82f * Scale);
        }

        private void DrawBeaconCard(
            SpriteBatch sb,
            Rectangle cardRect,
            Rectangle scopeRect,
            Rectangle minusBtn,
            Rectangle plusBtn,
            int beaconIndex,
            string label,
            int echoTimeMs,
            float selectedMeters,
            float displayMeters,
            Color accentColor,
            bool aligned,
            float pingFlash,
            Vector2 mousePos)
        {
            bool active = _activeBeacon == beaconIndex || _hoveredBeacon == beaconIndex || _draggingBeacon == beaconIndex || _draggingScope == beaconIndex;
            Color stateAccent = aligned
                ? Color.Lerp(accentColor, MinigameRenderHelpers.NominalGreen, 0.65f)
                : accentColor;
            Color border = aligned
                ? MinigameRenderHelpers.NominalGreen
                : (active ? accentColor : MinigameRenderHelpers.BorderSteel);

            MinigameRenderHelpers.DrawPanelBox(sb, cardRect, CardBg, border, active || aligned ? 1 : 1);
            if (active || aligned)
            {
                DrawLineAA(sb, new Vector2(cardRect.X + 1, cardRect.Y + 1), new Vector2(cardRect.X + 1, cardRect.Bottom - 1), Premul(stateAccent, 0.85f), Math.Max(1.5f, S(2.0f)));
            }

            // Header row: LED + B1/B2 + Δt readout
            Vector2 ledPos = new Vector2(cardRect.X + S(9), cardRect.Y + S(8.5f));
            MinigameRenderHelpers.DrawStatusLed(sb, ledPos, S(2.8f), aligned ? MinigameRenderHelpers.NominalGreen : accentColor, lit: aligned || pingFlash > 0.25f || active);
            DrawCrispLeftText(sb, label, new Vector2(cardRect.X + S(16), cardRect.Y + S(2)), stateAccent, 0.62f * Scale);
            DrawCrispRightText(sb, $"Δt:{echoTimeMs}ms", new Vector2(cardRect.Right - S(4), cardRect.Y + S(2.5f)), aligned ? MinigameRenderHelpers.NominalGreen : MinigameRenderHelpers.TextPrimary, 0.56f * Scale);

            // Interactive mini echo time-base oscilloscope
            DrawEchoOscilloscope(sb, scopeRect, echoTimeMs, displayMeters, accentColor, stateAccent, aligned, mousePos);

            // Bottom control row: [-]  R:250m  [+]
            DrawCompactStepButton(sb, minusBtn, "-", selectedMeters > MinRadiusMeters, stateAccent, mousePos);
            DrawCompactStepButton(sb, plusBtn, "+", selectedMeters < MaxRadiusMeters, stateAccent, mousePos);

            Vector2 valCenter = new Vector2((minusBtn.Right + plusBtn.Left) * 0.5f, minusBtn.Center.Y);
            DrawCrispCenteredText(sb, $"{selectedMeters:0}m", valCenter, aligned ? MinigameRenderHelpers.NominalGreen : stateAccent, 0.64f * Scale);
        }

        private void DrawEchoOscilloscope(
            SpriteBatch sb,
            Rectangle scopeRect,
            int echoTimeMs,
            float displayMeters,
            Color baseColor,
            Color stateColor,
            bool aligned,
            Vector2 mousePos)
        {
            MinigameRenderHelpers.DrawPanelBox(sb, scopeRect, ScopeBg, aligned ? MinigameRenderHelpers.NominalGreen : new Color(36, 56, 66, 255), 1);

            float padX = S(5f);
            float usableW = Math.Max(4f, scopeRect.Width - padX * 2f);
            float baseLineY = scopeRect.Bottom - S(5.5f);
            float maxAmp = Math.Max(S(6f), scopeRect.Height - S(10f));

            // Time-base grid ticks (200ms, 400ms, 600ms)
            for (int ms = 200; ms < 800; ms += 200)
            {
                float gx = scopeRect.X + padX + (ms / MaxEchoTimeMs) * usableW;
                DrawLineAA(sb, new Vector2(gx, scopeRect.Y + 2), new Vector2(gx, scopeRect.Bottom - 2), Premul(GridLineColor, 0.45f), 1f);
            }

            DrawLineAA(sb, new Vector2(scopeRect.X + 2, baseLineY), new Vector2(scopeRect.Right - 2, baseLineY), Premul(GridLineColor, 0.7f), 1f);

            // Live oscilloscope waveform: TX pulse at t=0 + returning acoustic echo at echoTimeMs + vibration noise
            const int sampleCount = 46;
            float instability = Context.SubmarineInstability;
            float gateMs = (2f * displayMeters / SoundSpeedMs) * 1000f;
            float echoX = scopeRect.X + padX + (echoTimeMs / MaxEchoTimeMs) * usableW;
            float gateX = scopeRect.X + padX + Math.Clamp(gateMs / MaxEchoTimeMs, 0f, 1f) * usableW;

            Vector2 prev = Vector2.Zero;
            Color traceCol = aligned ? MinigameRenderHelpers.NominalGreen : baseColor;
            for (int i = 0; i < sampleCount; i++)
            {
                float u = i / (float)(sampleCount - 1);
                float tMs = u * MaxEchoTimeMs;
                float x = scopeRect.X + padX + u * usableW;

                // Initial transmit spike
                float txEnv = MathF.Exp(-(tMs * tMs) / 700f);
                // Returning hydroacoustic echo pulse packet
                float dtEcho = tMs - echoTimeMs;
                float echoEnv = MathF.Exp(-(dtEcho * dtEcho) / 950f);
                float echoCarrier = 0.65f + 0.35f * MathF.Cos(dtEcho * 0.14f - _animTime * 8f);
                // Subtle vibration noise floor
                float noise = (MathF.Sin(i * 3.7f + _animTime * 19f) * 0.5f + MathF.Cos(i * 7.1f - _animTime * 14f) * 0.5f)
                              * (0.04f + instability * 0.12f);

                float amp = Math.Clamp(txEnv * 0.78f + echoEnv * echoCarrier * 0.92f + noise, -0.1f, 1.0f);
                Vector2 pt = new Vector2(x, baseLineY - amp * maxAmp);

                if (i > 0)
                {
                    DrawLineAA(sb, prev, pt, Premul(traceCol, 0.92f), Math.Max(1f, S(1.25f)));
                }
                prev = pt;
            }

            // Highlight echo spike subtly when aligned
            if (aligned)
            {
                DrawSolidRect(sb, new Rectangle((int)(echoX - S(4)), scopeRect.Y + 2, Math.Max(2, Si(8)), Math.Max(2, scopeRect.Height - 4)), Premul(MinigameRenderHelpers.NominalGreen, 0.18f));
            }

            // Player's sliding range-gate bracket [ | ] at t = 2·R/c
            bool scopeHover = scopeRect.Contains(mousePos);
            Color gateCol = aligned
                ? MinigameRenderHelpers.NominalGreen
                : (scopeHover ? Color.White : stateColor);

            float gTop = scopeRect.Y + S(2);
            float gBot = scopeRect.Bottom - S(2);
            float halfW = S(4.0f);
            float cap = S(2.2f);
            float gw = Math.Max(1f, S(1.2f));

            DrawLineAA(sb, new Vector2(gateX, gTop), new Vector2(gateX, gBot), Premul(gateCol, aligned ? 0.95f : 0.65f), 1f);
            DrawLineAA(sb, new Vector2(gateX - halfW, gTop), new Vector2(gateX - halfW + cap, gTop), gateCol, gw);
            DrawLineAA(sb, new Vector2(gateX - halfW, gTop), new Vector2(gateX - halfW, gBot), gateCol, gw);
            DrawLineAA(sb, new Vector2(gateX - halfW, gBot), new Vector2(gateX - halfW + cap, gBot), gateCol, gw);

            DrawLineAA(sb, new Vector2(gateX + halfW, gTop), new Vector2(gateX + halfW - cap, gTop), gateCol, gw);
            DrawLineAA(sb, new Vector2(gateX + halfW, gTop), new Vector2(gateX + halfW, gBot), gateCol, gw);
            DrawLineAA(sb, new Vector2(gateX + halfW, gBot), new Vector2(gateX + halfW - cap, gBot), gateCol, gw);
        }

        private void DrawCompactStepButton(SpriteBatch sb, Rectangle rect, string symbol, bool enabled, Color accent, Vector2 mousePos)
        {
            bool hovered = enabled && rect.Contains(mousePos);
            Color fill = !enabled
                ? new Color(15, 20, 24, 220)
                : (hovered ? Color.Lerp(MinigameRenderHelpers.ChassisHeader, accent, 0.25f) : MinigameRenderHelpers.ChassisHeader);
            Color border = !enabled
                ? new Color(40, 48, 56, 200)
                : (hovered ? accent : MinigameRenderHelpers.BorderSteel);
            Color textCol = !enabled
                ? MinigameRenderHelpers.TextMuted * 0.55f
                : (hovered ? Color.White : MinigameRenderHelpers.TextPrimary);

            MinigameRenderHelpers.DrawPanelBox(sb, rect, fill, border, 1);
            DrawCrispCenteredText(sb, symbol, rect.Center.ToVector2(), textCol, 0.66f * Scale, shadow: false);
        }

        private void DrawStatusAndConfirmPanel(SpriteBatch sb, Layout layout, Vector2 mousePos)
        {
            bool bothReady = AreBothAligned && _hasFixCache;
            Color statusBorder = _noFixFlashTimer > 0f
                ? MinigameRenderHelpers.CriticalRed
                : (bothReady ? MinigameRenderHelpers.NominalGreen : MinigameRenderHelpers.BorderSteel);

            MinigameRenderHelpers.DrawPanelBox(sb, layout.StatusCard, CardBg, statusBorder, 1);

            // Top mini readout: Fix coordinates or status warning
            string line1;
            Color line1Col;
            if (!_hasFixCache)
            {
                line1 = _tooFarCache ? "NO CROSS (FAR)" : "NO CROSS (IN)";
                line1Col = _noFixFlashTimer > 0f ? MinigameRenderHelpers.CriticalRed : MinigameRenderHelpers.AmberAlert;
            }
            else if (bothReady)
            {
                line1 = $"FIX {_currentFixCacheMeters.X:0},{_currentFixCacheMeters.Y:0}";
                line1Col = MinigameRenderHelpers.NominalGreen;
            }
            else
            {
                line1 = $"X:{_currentFixCacheMeters.X:0} Y:{_currentFixCacheMeters.Y:0}";
                line1Col = MinigameRenderHelpers.TextPrimary;
            }

            float statusTextY = layout.StatusCard.Y + S(3.5f);
            DrawCrispCenteredText(sb, line1, new Vector2(layout.StatusCard.Center.X, statusTextY + S(5.5f)), line1Col, 0.55f * Scale);

            // Tiny lock pips B1 / B2 inside status card above button
            float pipY = layout.ConfirmBtn.Y - S(7f);
            DrawMiniStatusPip(sb, new Vector2(layout.StatusCard.X + S(24), pipY), "B1", IsR1Aligned, MinigameRenderHelpers.CyanTelemetry);
            DrawMiniStatusPip(sb, new Vector2(layout.StatusCard.Right - S(28), pipY), "B2", IsR2Aligned, MinigameRenderHelpers.AmberAlert);

            // Confirm / Lock Fix button
            bool hovered = layout.ConfirmBtn.Contains(mousePos);
            float pulse = 0.5f + 0.5f * MathF.Sin(_animTime * 6f);
            string btnLabel = !_hasFixCache
                ? T("rte.ui.nav_coord.no_fix", "NO FIX")
                : (bothReady
                    ? T("rte.ui.nav_coord.lock_ok", "LOCK FIX [OK]")
                    : T("rte.ui.nav_coord.lock", "LOCK FIX"));

            Color btnFill;
            Color btnBorder;
            Color btnText;
            if (!_hasFixCache)
            {
                btnFill = new Color(24, 28, 32, 240);
                btnBorder = _noFixFlashTimer > 0f ? MinigameRenderHelpers.CriticalRed : new Color(56, 66, 74, 220);
                btnText = MinigameRenderHelpers.TextMuted * 0.7f;
            }
            else if (bothReady)
            {
                btnFill = hovered
                    ? new Color(36, 108, 68, 255)
                    : Color.Lerp(new Color(22, 68, 44, 255), new Color(36, 98, 62, 255), pulse);
                btnBorder = MinigameRenderHelpers.NominalGreen;
                btnText = Color.White;
            }
            else
            {
                btnFill = hovered ? new Color(68, 50, 22, 255) : new Color(34, 38, 42, 250);
                btnBorder = hovered ? MinigameRenderHelpers.AmberAlert : MinigameRenderHelpers.BorderSteel;
                btnText = hovered ? MinigameRenderHelpers.AmberAlert : MinigameRenderHelpers.TextPrimary;
            }

            MinigameRenderHelpers.DrawPanelBox(sb, layout.ConfirmBtn, btnFill, btnBorder, 1);
            DrawCrispCenteredText(sb, btnLabel, layout.ConfirmBtn.Center.ToVector2(), btnText, 0.58f * Scale);
        }

        private void DrawMiniStatusPip(SpriteBatch sb, Vector2 pos, string label, bool ok, Color baseCol)
        {
            Color c = ok ? MinigameRenderHelpers.NominalGreen : Premul(baseCol, 0.45f);
            DrawFilledCircleAA(sb, pos, S(2.6f), c);
            DrawMicroLabel(sb, label, pos + new Vector2(S(4.5f), -S(4.2f)), ok ? MinigameRenderHelpers.NominalGreen : MinigameRenderHelpers.TextMuted);
        }

        private void DrawMicroLabel(SpriteBatch sb, string text, Vector2 topLeft, Color color)
        {
            if (string.IsNullOrEmpty(text)) return;

            GUIFont? refFont = GUIStyle.SmallFont ?? GUIStyle.Font;
            if (refFont == null) return;

            float desiredH = refFont.MeasureString("Ag").Y * (0.50f * Scale);
            GUIFont? font = MinigameRenderHelpers.SelectCrispFont(desiredH, out float drawScale);
            if (font == null) return;

            Vector2 pos = new Vector2(MathF.Round(topLeft.X), MathF.Round(topLeft.Y));
            font.DrawString(sb, text, pos + new Vector2(1f, 1f), Premul(Color.Black, 0.72f), 0f, Vector2.Zero, drawScale, SpriteEffects.None, 0f);
            font.DrawString(sb, text, pos, color, 0f, Vector2.Zero, drawScale, SpriteEffects.None, 0f);
        }

        private void DrawCrispRightText(SpriteBatch sb, string text, Vector2 topRight, Color color, float smallFontEquivalentScale)
        {
            if (string.IsNullOrEmpty(text)) return;

            GUIFont? refFont = GUIStyle.SmallFont ?? GUIStyle.Font;
            if (refFont == null) return;

            float desiredH = refFont.MeasureString("Ag").Y * smallFontEquivalentScale;
            GUIFont? font = MinigameRenderHelpers.SelectCrispFont(desiredH, out float drawScale);
            if (font == null) return;

            Vector2 size = font.MeasureString(text) * drawScale;
            Vector2 pos = new Vector2(MathF.Round(topRight.X - size.X), MathF.Round(topRight.Y));
            font.DrawString(sb, text, pos + new Vector2(1f, 1f), Premul(Color.Black, 0.78f), 0f, Vector2.Zero, drawScale, SpriteEffects.None, 0f);
            font.DrawString(sb, text, pos, color, 0f, Vector2.Zero, drawScale, SpriteEffects.None, 0f);
        }

        // --- Procedural Vector Primitives (AlphaBlend / premultiplied safe) ---

        private static Color Premul(Color color, float alpha)
        {
            float a = Math.Clamp(alpha, 0f, 1f);
            return new Color(color.R, color.G, color.B) * a;
        }

        private static float Frac(float v) => v - MathF.Floor(v);

        private static void DrawSolidRect(SpriteBatch sb, Rectangle rect, Color color)
        {
            if (_pixelTex != null)
            {
                sb.Draw(_pixelTex, rect, color);
            }
        }

        private static void DrawLineAA(SpriteBatch sb, Vector2 start, Vector2 end, Color color, float thickness)
        {
            if (_pixelTex == null) return;
            Vector2 delta = end - start;
            float len = delta.Length();
            if (len < 0.05f) return;

            float angle = MathF.Atan2(delta.Y, delta.X);
            sb.Draw(_pixelTex, start, null, color, angle, new Vector2(0f, 0.5f), new Vector2(len + 0.5f, Math.Max(0.75f, thickness)), SpriteEffects.None, 0f);
        }

        private static void DrawDashedLineAA(SpriteBatch sb, Vector2 start, Vector2 end, Color color, float dashLen, float gapLen, float thickness)
        {
            Vector2 delta = end - start;
            float total = delta.Length();
            if (total < 0.5f) return;

            Vector2 dir = delta / total;
            float step = Math.Max(2f, dashLen + gapLen);
            for (float d = 0f; d < total; d += step)
            {
                float endD = Math.Min(total, d + dashLen);
                DrawLineAA(sb, start + dir * d, start + dir * endD, color, thickness);
            }
        }

        private static void DrawCircleArc(SpriteBatch sb, Vector2 center, float radius, float startAngle, float sweepAngle, Color color, float thickness, int segments)
        {
            if (_pixelTex == null || radius <= 0.5f || segments < 2) return;

            float step = sweepAngle / segments;
            Vector2 prev = center + new Vector2(MathF.Cos(startAngle) * radius, MathF.Sin(startAngle) * radius);
            for (int i = 1; i <= segments; i++)
            {
                float ang = startAngle + step * i;
                Vector2 next = center + new Vector2(MathF.Cos(ang) * radius, MathF.Sin(ang) * radius);
                DrawLineAA(sb, prev, next, color, thickness);
                prev = next;
            }
        }

        private static void DrawFilledCircleAA(SpriteBatch sb, Vector2 center, float radius, Color color)
        {
            if (_circleTex == null || radius <= 0.1f) return;
            float scale = (radius * 2f) / _circleTex.Width;
            sb.Draw(_circleTex, center, null, color, 0f, new Vector2(_circleTex.Width * 0.5f, _circleTex.Height * 0.5f), scale, SpriteEffects.None, 0f);
        }

        private static void DrawGlow(SpriteBatch sb, Vector2 center, float radius, Color color, float alpha)
        {
            if (_glowTex == null || radius <= 0.5f) return;
            float scale = (radius * 2f) / _glowTex.Width;
            sb.Draw(_glowTex, center, null, Premul(color, alpha), 0f, new Vector2(_glowTex.Width * 0.5f, _glowTex.Height * 0.5f), scale, SpriteEffects.None, 0f);
        }

        private static void DrawDiamond(SpriteBatch sb, Vector2 center, float radius, Color strokeColor, Color fillColor, float thickness)
        {
            // Fill rotated square using _pixelTex
            if (_pixelTex != null)
            {
                float side = radius * MathF.Sqrt(2f);
                sb.Draw(_pixelTex, center, null, fillColor, MathHelper.PiOver4, new Vector2(0.5f, 0.5f), new Vector2(side, side), SpriteEffects.None, 0f);
            }

            Vector2 top = center + new Vector2(0f, -radius);
            Vector2 right = center + new Vector2(radius, 0f);
            Vector2 bottom = center + new Vector2(0f, radius);
            Vector2 left = center + new Vector2(-radius, 0f);

            DrawLineAA(sb, top, right, strokeColor, thickness);
            DrawLineAA(sb, right, bottom, strokeColor, thickness);
            DrawLineAA(sb, bottom, left, strokeColor, thickness);
            DrawLineAA(sb, left, top, strokeColor, thickness);
        }

        private static void DrawCornerBrackets(SpriteBatch sb, Rectangle r, float len, Color color, float thickness)
        {
            // Top-left
            DrawLineAA(sb, new Vector2(r.Left, r.Top), new Vector2(r.Left + len, r.Top), color, thickness);
            DrawLineAA(sb, new Vector2(r.Left, r.Top), new Vector2(r.Left, r.Top + len), color, thickness);
            // Top-right
            DrawLineAA(sb, new Vector2(r.Right - len, r.Top), new Vector2(r.Right, r.Top), color, thickness);
            DrawLineAA(sb, new Vector2(r.Right, r.Top), new Vector2(r.Right, r.Top + len), color, thickness);
            // Bottom-left
            DrawLineAA(sb, new Vector2(r.Left, r.Bottom), new Vector2(r.Left + len, r.Bottom), color, thickness);
            DrawLineAA(sb, new Vector2(r.Left, r.Bottom - len), new Vector2(r.Left, r.Bottom), color, thickness);
            // Bottom-right
            DrawLineAA(sb, new Vector2(r.Right - len, r.Bottom), new Vector2(r.Right, r.Bottom), color, thickness);
            DrawLineAA(sb, new Vector2(r.Right, r.Bottom - len), new Vector2(r.Right, r.Bottom), color, thickness);
        }

        private static void EnsureRenderTextures()
        {
            GraphicsDevice? gd = GameMain.Instance?.GraphicsDevice;
            if (gd == null)
            {
                return;
            }

            if (_pixelTex == null || _pixelTex.IsDisposed)
            {
                _pixelTex = new Texture2D(gd, 1, 1);
                _pixelTex.SetData(new[] { Color.White });
            }

            if (_circleTex == null || _circleTex.IsDisposed)
            {
                const int size = 64;
                _circleTex = new Texture2D(gd, size, size);
                var data = new Color[size * size];
                float c = (size - 1) * 0.5f;
                float maxR = size * 0.5f - 1.5f;

                for (int y = 0; y < size; y++)
                {
                    for (int x = 0; x < size; x++)
                    {
                        float d = Vector2.Distance(new Vector2(x, y), new Vector2(c, c));
                        float a = Math.Clamp(maxR - d + 0.75f, 0f, 1f);
                        byte b = (byte)MathF.Round(a * 255f);
                        data[y * size + x] = new Color(b, b, b, b);
                    }
                }
                _circleTex.SetData(data);
            }

            if (_glowTex == null || _glowTex.IsDisposed)
            {
                const int size = 128;
                _glowTex = new Texture2D(gd, size, size);
                var data = new Color[size * size];
                float c = (size - 1) * 0.5f;
                float maxR = size * 0.5f;

                for (int y = 0; y < size; y++)
                {
                    for (int x = 0; x < size; x++)
                    {
                        float t = Vector2.Distance(new Vector2(x, y), new Vector2(c, c)) / maxR;
                        float a = t >= 1f ? 0f : MathF.Pow(1f - t, 2.35f);
                        byte b = (byte)MathF.Round(a * 255f);
                        data[y * size + x] = new Color(b, b, b, b);
                    }
                }
                _glowTex.SetData(data);
            }

            if (_sonarBgTex == null || _sonarBgTex.IsDisposed)
            {
                const int size = 256;
                _sonarBgTex = new Texture2D(gd, size, size);
                var data = new Color[size * size];
                float c = (size - 1) * 0.5f;

                for (int y = 0; y < size; y++)
                {
                    float scanline = (y % 3 == 0) ? 0.84f : 1.0f;
                    for (int x = 0; x < size; x++)
                    {
                        float nx = (x - c) / c;
                        float ny = (y - c) / c;
                        float radial = Math.Clamp(MathF.Sqrt(nx * nx + ny * ny), 0f, 1.414f);
                        float glow = MathF.Max(0f, 1f - radial * 0.85f);

                        // Subtle synthetic bathymetric terrain contours
                        float ridge = MathF.Sin(nx * 5.2f + MathF.Cos(ny * 3.8f) * 1.1f)
                                    + MathF.Cos(ny * 4.7f - nx * 2.1f) * 0.6f;
                        float contour = MathF.Abs(Frac(ridge * 0.85f) - 0.5f) < 0.032f ? 0.08f : 0f;

                        // Faint vignette corners
                        float vig = Math.Clamp(1.06f - radial * radial * 0.28f, 0.55f, 1f);

                        float r = (4f + glow * 8f + contour * 26f) * scanline * vig;
                        float g = (14f + glow * 28f + contour * 95f) * scanline * vig;
                        float b = (19f + glow * 34f + contour * 110f) * scanline * vig;

                        data[y * size + x] = new Color(
                            (byte)Math.Clamp((int)r, 0, 255),
                            (byte)Math.Clamp((int)g, 0, 255),
                            (byte)Math.Clamp((int)b, 0, 255),
                            (byte)255);
                    }
                }
                _sonarBgTex.SetData(data);
            }

            if (_sweepFanTex == null || _sweepFanTex.IsDisposed)
            {
                const int size = 192;
                const float sweepArc = 1.18f; // ~67 deg phosphor persistence tail
                _sweepFanTex = new Texture2D(gd, size, size);
                var data = new Color[size * size];
                float c = (size - 1) * 0.5f;
                float maxR = size * 0.5f - 2f;

                for (int y = 0; y < size; y++)
                {
                    for (int x = 0; x < size; x++)
                    {
                        float dx = x - c;
                        float dy = y - c;
                        float r = MathF.Sqrt(dx * dx + dy * dy);
                        if (r > maxR || r < 2f)
                        {
                            data[y * size + x] = Color.Transparent;
                            continue;
                        }

                        float theta = MathF.Atan2(dy, dx);
                        if (theta < 0f) theta += MathHelper.TwoPi;
                        // Trail lies behind clockwise leading edge at theta = 0
                        float deltaBehind = theta == 0f ? 0f : (MathHelper.TwoPi - theta);
                        if (deltaBehind > sweepArc)
                        {
                            data[y * size + x] = Color.Transparent;
                            continue;
                        }

                        float trail = MathF.Pow(1f - deltaBehind / sweepArc, 2.3f);
                        float edgeLine = deltaBehind < 0.042f ? 0.85f : 0f;
                        float radialFade = Math.Clamp((r / maxR) * 1.15f, 0.15f, 1f) * Math.Clamp((maxR - r) / 8f, 0f, 1f);
                        float a = Math.Clamp(MathF.Max(trail * 0.65f, edgeLine) * radialFade, 0f, 1f);
                        byte b = (byte)MathF.Round(a * 255f);
                        data[y * size + x] = new Color(b, b, b, b);
                    }
                }
                _sweepFanTex.SetData(data);
            }
        }

        private static Vector2 MetersToGridScreen(Vector2 meters, Rectangle inner)
        {
            return new Vector2(
                inner.X + (meters.X / GridMaxMeters) * inner.Width,
                inner.Y + (meters.Y / GridMaxMeters) * inner.Height);
        }

        private static Vector2 ScreenToMeters(Vector2 screenPos, Rectangle inner)
        {
            float nx = Math.Clamp((screenPos.X - inner.X) / Math.Max(1f, inner.Width), 0f, 1f);
            float ny = Math.Clamp((screenPos.Y - inner.Y) / Math.Max(1f, inner.Height), 0f, 1f);
            return new Vector2(nx * GridMaxMeters, ny * GridMaxMeters);
        }

        private struct Layout
        {
            public Rectangle GridRect;
            public Rectangle ChartInner;
            public Rectangle B1Card;
            public Rectangle B1Scope;
            public Rectangle B1Minus;
            public Rectangle B1Plus;
            public Rectangle B2Card;
            public Rectangle B2Scope;
            public Rectangle B2Minus;
            public Rectangle B2Plus;
            public Rectangle StatusCard;
            public Rectangle ConfirmBtn;
        }

        private Layout ComputeLayout(Rectangle canvas)
        {
            int margin = Si(2);
            int gap = Si(5);

            int sidePanelW = Math.Clamp((int)(canvas.Width * 0.34f), Si(92), Si(112));
            int availGridW = Math.Max(Si(104), canvas.Width - sidePanelW - gap - margin * 2);
            int availGridH = Math.Max(Si(104), canvas.Height - margin * 2);
            int gridSize = Math.Min(availGridW, availGridH);

            int gridX = canvas.X + margin;
            int gridY = canvas.Y + (canvas.Height - gridSize) / 2;

            var gridRect = new Rectangle(gridX, gridY, gridSize, gridSize);
            int inset = Math.Max(2, Si(2));
            var chartInner = new Rectangle(
                gridRect.X + inset,
                gridRect.Y + inset,
                Math.Max(16, gridRect.Width - inset * 2),
                Math.Max(16, gridRect.Height - inset * 2));

            int panelX = gridRect.Right + gap;
            int panelW = Math.Max(Si(82), canvas.Right - panelX - margin);
            int cardGap = Si(4);
            int cardH = Math.Clamp((canvas.Height - margin * 2 - cardGap * 2 - Si(52)) / 2, Si(56), Si(76));

            var b1Card = new Rectangle(panelX, canvas.Y + margin, panelW, cardH);
            var b2Card = new Rectangle(panelX, b1Card.Bottom + cardGap, panelW, cardH);

            int statusTop = b2Card.Bottom + cardGap;
            int statusH = Math.Max(Si(44), canvas.Bottom - margin - statusTop);
            var statusCard = new Rectangle(panelX, statusTop, panelW, statusH);

            PopulateCardChildren(b1Card, out Rectangle b1Scope, out Rectangle b1Minus, out Rectangle b1Plus);
            PopulateCardChildren(b2Card, out Rectangle b2Scope, out Rectangle b2Minus, out Rectangle b2Plus);

            int btnH = Math.Clamp(Si(20), Si(16), statusCard.Height - Si(22));
            var confirmBtn = new Rectangle(
                statusCard.X + Si(4),
                statusCard.Bottom - btnH - Si(4),
                Math.Max(Si(40), statusCard.Width - Si(8)),
                btnH);

            return new Layout
            {
                GridRect = gridRect,
                ChartInner = chartInner,
                B1Card = b1Card,
                B1Scope = b1Scope,
                B1Minus = b1Minus,
                B1Plus = b1Plus,
                B2Card = b2Card,
                B2Scope = b2Scope,
                B2Minus = b2Minus,
                B2Plus = b2Plus,
                StatusCard = statusCard,
                ConfirmBtn = confirmBtn
            };
        }

        private void PopulateCardChildren(Rectangle card, out Rectangle scope, out Rectangle minusBtn, out Rectangle plusBtn)
        {
            int padX = Si(4);
            int btnSize = Math.Clamp(Si(17), Si(14), Si(19));
            int btnY = card.Bottom - btnSize - Si(3);

            minusBtn = new Rectangle(card.X + padX, btnY, btnSize, btnSize);
            plusBtn = new Rectangle(card.Right - padX - btnSize, btnY, btnSize, btnSize);

            int scopeTop = card.Y + Si(15);
            int scopeBottom = btnY - Si(3);
            scope = new Rectangle(
                card.X + padX,
                scopeTop,
                Math.Max(Si(40), card.Width - padX * 2),
                Math.Max(Si(18), scopeBottom - scopeTop));
        }
    }
}
#endif