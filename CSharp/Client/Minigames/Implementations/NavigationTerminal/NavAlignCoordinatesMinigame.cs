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
        private const int ScopeSampleCount = 104;

        // No style.xml vanilla, <BeaconIcon texture="Content/UI/UIPositionIndicators.png" sourcerect="0,256,128,128" origin="0.5,0.5"/>
        // é carregado diretamente em GUIStyle.BeaconIcon (GUISprite). Mantido como fallback caso um style.xml customizado defina GUIComponentStyle.
        private const string VanillaBeaconStylePath = "BeaconIcon";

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
        private static readonly Color NominalGreen = new Color(115, 198, 132, 255);
        private static readonly Color CriticalRed = new Color(212, 86, 76, 255);
        private static readonly Color BorderNeutral = new Color(78, 84, 80, 255);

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
        private Vector2 _outcomeCenterMeters;
        private Rectangle _lastChartInner;
        private ClickRipple _clickRipple;

        private bool _hasFixCache;
        private Vector2 _currentFixCacheMeters;
        private Vector2 _secondaryFixCacheMeters;
        private bool _hasSecondaryCache;
        private bool _tooFarCache;

        protected override void OnInitialize()
        {
            EnsureRenderTextures();
            EnsureVanillaBeaconSprite();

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
            _lastChartInner = Rectangle.Empty;
            _clickRipple = default;
            Array.Clear(_sparks, 0, _sparks.Length);

            RecomputeGeometryCache();
            UpdateStatusReadout();
        }

        private float PickOffsetStartRadius(float target)
        {
            for (int i = 0; i < 24; i++)
            {
                float candidate = Rng.Next(3, 21) * RadiusStepMeters;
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
            StatusReadout = string.Empty;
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

            Sprite? resolved = IsSpriteValid(direct) ? direct : LoadStyleSprite(VanillaBeaconStylePath);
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
            catch
            {
                // Se o driver ou formato impedir leitura do atlas, usa o SourceRect completo.
            }

            return src;
        }

        private static Sprite? LoadStyleSprite(string stylePath)
        {
            if (string.IsNullOrWhiteSpace(stylePath))
            {
                return null;
            }

            string[] parts = stylePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0)
            {
                return null;
            }

            string rootName = parts[0].Trim();
            if (rootName.Length == 0)
            {
                return null;
            }

            GUIComponentStyle? style = GUIStyle.GetComponentStyle(rootName);
            for (int i = 1; i < parts.Length && style != null; i++)
            {
                string childName = parts[i].Trim();
                if (childName.Length == 0
                    || style.ChildStyles == null
                    || !style.ChildStyles.TryGetValue(new Identifier(childName), out style))
                {
                    return null;
                }
            }

            return TryGetStyleSprite(style);
        }

        private static Sprite? TryGetStyleSprite(
            GUIComponentStyle? style,
            GUIComponent.ComponentState state = GUIComponent.ComponentState.None)
        {
            if (style == null)
            {
                return null;
            }

            if (style.Sprites != null
                && style.Sprites.TryGetValue(state, out var list)
                && list != null
                && list.Count > 0)
            {
                Sprite? stateSprite = UnwrapSprite(list[0]);
                if (IsSpriteValid(stateSprite))
                {
                    return stateSprite;
                }
            }

            Sprite? fallback = UnwrapSprite(style.GetDefaultSprite());
            return IsSpriteValid(fallback) ? fallback : null;
        }

        private static Sprite? UnwrapSprite(object? candidate)
        {
            if (candidate is Sprite direct) return direct;
            if (candidate is UISprite uiSprite) return uiSprite.Sprite;
            return null;
        }

        private static bool IsSpriteValid(Sprite? sprite)
            => sprite?.Texture != null
               && !sprite.Texture.IsDisposed
               && sprite.SourceRect.Width > 0
               && sprite.SourceRect.Height > 0;

        public override void Update(float deltaTime, Rectangle canvasRect, Vector2 mousePos)
        {
            if (deltaTime <= 0f)
            {
                return;
            }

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
                _hoveredBeacon = PickClosestBeaconRing(mousePos, layout.ChartInner, GetGrabBandPx(), out _);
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
                    float captureRadius = MathHelper.Lerp(S(14f), S(22f), Context.EffectiveSkillFactor);
                    if (Vector2.Distance(mousePos, fixScreen) <= captureRadius)
                    {
                        TrySubmitFix(layout.ChartInner);
                        return;
                    }
                }

                int grabbed = PickClosestBeaconRing(mousePos, layout.ChartInner, GetGrabBandPx(), out _);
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

            TrySubmitFix(_lastChartInner);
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

        public override void Draw(SpriteBatch sb, Rectangle canvasRect, Vector2 mousePos)
        {
            EnsureRenderTextures();
            Layout layout = ComputeLayout(canvasRect);
            _lastChartInner = layout.ChartInner;
            Color vanillaText = GetVanillaTextColor();

            Vector2 jitter = GetJitter(_visualState == PendingVisualState.FailureFlash ? 1.2f : 0.35f);
            if (_visualState == PendingVisualState.FailureFlash)
            {
                jitter += new Vector2(
                    MathF.Sin(_animTime * 90f) * S(2.0f),
                    MathF.Cos(_animTime * 78f) * S(1.6f));
            }

            DrawSonarViewport(sb, layout, mousePos, jitter, vanillaText);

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
                accentColor: Beacon1Color,
                aligned: IsR1Aligned,
                pingNorm: _pingPhase1 / PingCycleSeconds,
                pingFlash: _ringFlash1,
                mousePos: mousePos,
                vanillaText: vanillaText);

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
                accentColor: Beacon2Color,
                aligned: IsR2Aligned,
                pingNorm: _pingPhase2 / PingCycleSeconds,
                pingFlash: _ringFlash2,
                mousePos: mousePos,
                vanillaText: vanillaText);

            DrawConfirmButton(sb, layout, mousePos, vanillaText);

            CableRenderHelpers.DrawSparks(sb, _sparks, Scale);
        }

        private void DrawSonarViewport(SpriteBatch sb, Layout layout, Vector2 mousePos, Vector2 jitter, Color vanillaText)
        {
            Rectangle outer = layout.GridRect;
            Rectangle inner = layout.ChartInner;

            bool isFailure = _visualState == PendingVisualState.FailureFlash;
            Color bezelBorder = isFailure ? CriticalRed : BorderNeutral;
            DrawPanelFrame(sb, outer, AbyssBg, bezelBorder, drawAccentBorder: isFailure);

            if (inner.Width <= 4 || inner.Height <= 4)
            {
                return;
            }

            GraphicsDevice gd = sb.GraphicsDevice;
            Rectangle prevScissor = gd.ScissorRectangle;
            RasterizerState prevRasterizer = gd.RasterizerState;
            BlendState prevBlend = gd.BlendState;
            DepthStencilState prevDepth = gd.DepthStencilState;
            SamplerState? prevSampler = gd.SamplerStates[0];
            Rectangle viewportBounds = gd.Viewport.Bounds;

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
                gd.ScissorRectangle = clipped;
                sb.Begin(
                    SpriteSortMode.Deferred,
                    blendState: prevBlend,
                    samplerState: GUI.SamplerState,
                    depthStencilState: prevDepth,
                    rasterizerState: GameMain.ScissorTestEnable);
            }

            try
            {
                DrawSonarInterior(sb, inner, mousePos, jitter, vanillaText);
            }
            finally
            {
                if (useScissor)
                {
                    sb.End();
                    gd.ScissorRectangle = prevScissor;
                    sb.Begin(
                        SpriteSortMode.Deferred,
                        blendState: prevBlend,
                        samplerState: prevSampler ?? GUI.SamplerState,
                        depthStencilState: prevDepth,
                        rasterizerState: prevRasterizer);
                }
            }
        }

        private void DrawSonarInterior(SpriteBatch sb, Rectangle inner, Vector2 mousePos, Vector2 jitter, Color vanillaText)
        {
            Vector2 center = inner.Center.ToVector2() + jitter * 0.2f;
            float pxPerMeter = inner.Width / GridMaxMeters;

            if (_sonarBgTex != null)
            {
                sb.Draw(_sonarBgTex, inner, Color.White);
            }
            else
            {
                DrawSolidRect(sb, inner, AbyssBg);
            }

            DrawCircleArc(sb, center, 150f * pxPerMeter, 0f, MathHelper.TwoPi, Premul(GridMinorColor, 0.55f), 1f, 56);
            DrawCircleArc(sb, center, 300f * pxPerMeter, 0f, MathHelper.TwoPi, Premul(GridMinorColor, 0.40f), 1f, 64);

            for (int m = 150; m < 600; m += 150)
            {
                float frac = m / GridMaxMeters;
                float gx = inner.X + inner.Width * frac;
                float gy = inner.Y + inner.Height * frac;
                DrawLineAA(sb, new Vector2(gx, inner.Y), new Vector2(gx, inner.Bottom), Premul(GridLineColor, m == 300 ? 0.45f : 0.28f), 1f);
                DrawLineAA(sb, new Vector2(inner.X, gy), new Vector2(inner.Right, gy), Premul(GridLineColor, m == 300 ? 0.45f : 0.28f), 1f);
            }

            if (_sweepFanTex != null)
            {
                float sweepScale = (inner.Width * 1.48f) / _sweepFanTex.Width;
                sb.Draw(
                    _sweepFanTex,
                    center,
                    null,
                    Premul(new Color(110, 145, 148, 255), 0.20f),
                    _sweepAngle,
                    new Vector2(_sweepFanTex.Width * 0.5f, _sweepFanTex.Height * 0.5f),
                    sweepScale,
                    SpriteEffects.None,
                    0f);
            }

            Vector2 b1Screen = MetersToGridScreen(_beacon1Meters, inner) + jitter;
            Vector2 b2Screen = MetersToGridScreen(_beacon2Meters, inner) + jitter;

            DrawPingWave(sb, b1Screen, (_pingPhase1 / PingCycleSeconds) * 660f * pxPerMeter, _pingPhase1 / PingCycleSeconds, Beacon1Color);
            DrawPingWave(sb, b2Screen, (_pingPhase2 / PingCycleSeconds) * 660f * pxPerMeter, _pingPhase2 / PingCycleSeconds, Beacon2Color);

            if (_clickRipple.Active)
            {
                float t = _clickRipple.Timer / 0.75f;
                Vector2 cp = MetersToGridScreen(_clickRipple.Meters, inner) + jitter;
                float cr = S(4f) + t * S(24f);
                DrawCircleArc(sb, cp, cr, 0f, MathHelper.TwoPi, Premul(vanillaText, (1f - t) * 0.35f), Math.Max(1f, S(1.0f)), 32);
            }

            float r1Px = _displayR1Meters * pxPerMeter;
            float r2Px = _displayR2Meters * pxPerMeter;

            if (_hasFixCache)
            {
                Vector2 fixScreen = MetersToGridScreen(_currentFixCacheMeters, inner) + jitter;
                DrawDashedLineAA(sb, b1Screen, fixScreen, Premul(Beacon1Color, 0.35f), S(4f), S(3f), 1f);
                DrawDashedLineAA(sb, b2Screen, fixScreen, Premul(Beacon2Color, 0.35f), S(4f), S(3f), 1f);

                if (_hasSecondaryCache)
                {
                    Vector2 ghostScreen = MetersToGridScreen(_secondaryFixCacheMeters, inner) + jitter;
                    if (inner.Contains(ghostScreen))
                    {
                        float g = S(3.5f);
                        Color gc = Premul(vanillaText, 0.28f);
                        DrawLineAA(sb, ghostScreen + new Vector2(-g, -g), ghostScreen + new Vector2(g, g), gc, 1f);
                        DrawLineAA(sb, ghostScreen + new Vector2(-g, g), ghostScreen + new Vector2(g, -g), gc, 1f);
                    }
                }
            }
            else
            {
                DrawNoIntersectionIndicator(sb, b1Screen, r1Px, b2Screen, r2Px);
            }

            DrawTunedRangeRing(
                sb, b1Screen, r1Px, _displayR1Meters,
                Beacon1Color,
                aligned: IsR1Aligned,
                focused: _hoveredBeacon == 1 || _draggingBeacon == 1 || _draggingScope == 1,
                pingFlash: _ringFlash1,
                mousePos: mousePos,
                chartInner: inner,
                vanillaText: vanillaText);

            DrawTunedRangeRing(
                sb, b2Screen, r2Px, _displayR2Meters,
                Beacon2Color,
                aligned: IsR2Aligned,
                focused: _hoveredBeacon == 2 || _draggingBeacon == 2 || _draggingScope == 2,
                pingFlash: _ringFlash2,
                mousePos: mousePos,
                chartInner: inner,
                vanillaText: vanillaText);

            if (_hasFixCache)
            {
                Vector2 fixScreen = MetersToGridScreen(_currentFixCacheMeters, inner) + jitter;
                DrawFixReticle(sb, fixScreen, AreBothAligned, mousePos);
            }

            DrawBeaconGlyph(sb, b1Screen, "B1", Beacon1Color, inner, IsR1Aligned, _activeBeacon == 1);
            DrawBeaconGlyph(sb, b2Screen, "B2", Beacon2Color, inner, IsR2Aligned, _activeBeacon == 2);

            if (_visualState != PendingVisualState.None)
            {
                DrawOutcomeShockwave(sb, inner, jitter);
            }

            // Ícone oficial de beacon (GUIStyle.BeaconIcon -> UIPositionIndicators.png) exibido após a triangulação.
            if (_hasFixCache && AreBothAligned)
            {
                Vector2 fixScreen = MetersToGridScreen(_currentFixCacheMeters, inner) + jitter;
                DrawTriangulationMarker(sb, fixScreen, S(26f), Color.White);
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
            Rectangle chartInner,
            Color vanillaText)
        {
            Color drawCol = aligned ? Color.Lerp(baseColor, NominalGreen, 0.40f) : baseColor;
            int segments = Math.Clamp((int)(radiusPx * 1.45f), 40, 96);

            float glowAlpha = (focused ? 0.16f : 0.07f) + pingFlash * 0.15f + (aligned ? 0.05f : 0f);
            DrawCircleArc(sb, beaconPos, radiusPx, 0f, MathHelper.TwoPi, Premul(drawCol, glowAlpha), S(focused ? 4.0f : 2.6f), segments);

            float strokeW = Math.Max(1.0f, S(focused ? 1.9f : (aligned ? 1.6f : 1.3f)));
            float coreAlpha = (focused ? 0.94f : 0.76f) + pingFlash * 0.18f;
            DrawCircleArc(sb, beaconPos, radiusPx, 0f, MathHelper.TwoPi, Premul(drawCol, Math.Min(1f, coreAlpha)), strokeW, segments);

            if (focused)
            {
                Vector2 delta = (chartInner.Contains(mousePos) && _draggingScope == 0)
                    ? (mousePos - beaconPos)
                    : (chartInner.Center.ToVector2() - beaconPos);
                Vector2 dir = delta.LengthSquared() > 1f
                    ? delta / delta.Length()
                    : new Vector2(0.7071f, -0.7071f);

                Vector2 rimPt = beaconPos + dir * radiusPx;
                DrawDashedLineAA(sb, beaconPos, rimPt, Premul(drawCol, 0.40f), S(3.5f), S(3f), Math.Max(0.9f, S(1f)));
                DrawDiamond(sb, rimPt, S(3.8f), Premul(drawCol, 0.92f), Premul(AbyssBg, 0.95f), Math.Max(1f, S(1.1f)));

                Vector2 tagPos = Vector2.Lerp(beaconPos, rimPt, 0.58f) + new Vector2(-S(14), -S(10));
                tagPos.X = Math.Clamp(tagPos.X, chartInner.X + S(4), chartInner.Right - S(34));
                tagPos.Y = Math.Clamp(tagPos.Y, chartInner.Y + S(12), chartInner.Bottom - S(16));
                DrawSolidRect(sb, new Rectangle((int)MathF.Round(tagPos.X) - 2, (int)MathF.Round(tagPos.Y) - 1, Si(30), Si(11)), Premul(AbyssBg, 0.85f));
                DrawMicroLabel(sb, $"{meters:0}m", tagPos, vanillaText);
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
                edge1 = b1 + dir * (r1 > r2 ? r1 : -r1);
                edge2 = b2 + dir * (r1 > r2 ? r2 : -r2);
            }

            float pulse = 0.45f + 0.45f * MathF.Sin(_animTime * 6f);
            Color warnCol = Premul(CriticalRed, pulse * (_noFixFlashTimer > 0f ? 1f : 0.65f));
            DrawDashedLineAA(sb, edge1, edge2, warnCol, S(3f), S(3f), Math.Max(1f, S(1.2f)));
        }

        private void DrawFixReticle(SpriteBatch sb, Vector2 fixPos, bool locked, Vector2 mousePos)
        {
            float pulse = 0.5f + 0.5f * MathF.Sin(_animTime * (locked ? 6.5f : 3.5f));
            Color col = locked ? Color.White : Beacon2Color;

            bool hovered = Vector2.Distance(mousePos, fixPos) <= MathHelper.Lerp(S(14f), S(22f), Context.EffectiveSkillFactor);

            DrawGlow(sb, fixPos, locked ? S(25f + pulse * 3f) : S(11f), col, locked ? 0.17f : 0.12f);

            float bracketR = MathHelper.Lerp(S(12f), S(18.5f), _lockAnim) + (hovered && locked ? S(1.5f) : 0f);
            float spin = locked ? _animTime * 0.5f : _animTime * 1.2f;

            for (int i = 0; i < 4; i++)
            {
                float start = spin + i * MathHelper.PiOver2 + 0.22f;
                DrawCircleArc(sb, fixPos, bracketR, start, 0.72f, Premul(col, locked ? 0.92f : 0.70f), Math.Max(1.1f, S(1.6f)), 10);
            }

            if (!locked)
            {
                DrawDiamond(sb, fixPos, S(3.2f), Premul(col, 0.88f), Premul(AbyssBg, 0.95f), 1f);
            }
        }

        private void DrawTriangulationMarker(SpriteBatch sb, Vector2 center, float targetSize, Color color)
        {
            EnsureVanillaBeaconSprite();
            if (IsSpriteValid(_vanillaBeaconSprite) && _vanillaBeaconSprite != null)
            {
                Rectangle src = (_vanillaBeaconTrimRect.Width > 0 && _vanillaBeaconTrimRect.Height > 0)
                    ? _vanillaBeaconTrimRect
                    : _vanillaBeaconSprite.SourceRect;
                float maxDim = MathF.Max(1f, MathF.Max(src.Width, src.Height));
                float drawScale = targetSize / maxDim;
                Vector2 origin = new Vector2(src.Width * 0.5f, src.Height * 0.5f);
                Vector2 snapped = new Vector2(MathF.Round(center.X), MathF.Round(center.Y));

                sb.Draw(
                    _vanillaBeaconSprite.Texture,
                    snapped + new Vector2(0f, Math.Max(1f, S(1f))),
                    src,
                    Premul(Color.Black, 0.72f),
                    0f,
                    origin,
                    drawScale,
                    SpriteEffects.None,
                    0f);

                sb.Draw(
                    _vanillaBeaconSprite.Texture,
                    snapped,
                    src,
                    color,
                    0f,
                    origin,
                    drawScale,
                    SpriteEffects.None,
                    0f);
                return;
            }

            // Fallback caso GUIStyle.BeaconIcon não esteja disponível.
            DrawAntennaGlyph(sb, center, targetSize * 0.46f, color);
        }

        private void DrawAntennaGlyph(SpriteBatch sb, Vector2 center, float size, Color color)
        {
            float stroke = Math.Max(1.4f, S(1.8f));

            Vector2 baseLeft = center + new Vector2(-size * 0.55f, size * 0.85f);
            Vector2 baseRight = center + new Vector2(size * 0.35f, size * 0.85f);
            Vector2 mountTop = center + new Vector2(-size * 0.12f, size * 0.42f);
            DrawLineAA(sb, baseLeft, baseRight, color, stroke);
            DrawLineAA(sb, baseLeft + new Vector2(size * 0.16f, 0f), mountTop, color, stroke);
            DrawLineAA(sb, baseRight - new Vector2(size * 0.12f, 0f), mountTop, color, stroke);

            Vector2 dishCenter = center + new Vector2(size * 0.25f, -size * 0.25f);
            DrawCircleArc(sb, dishCenter, size * 0.72f, MathF.PI * 0.58f, MathF.PI * 0.84f, color, stroke * 1.25f, 18);

            Vector2 feedRoot = dishCenter + new Vector2(-size * 0.24f, size * 0.24f);
            Vector2 feedTip = dishCenter + new Vector2(size * 0.16f, -size * 0.16f);
            DrawLineAA(sb, feedRoot, feedTip, color, stroke);
            DrawFilledCircleAA(sb, feedTip, Math.Max(1.8f, S(2.1f)), color);

            Vector2 waveOrigin = center + new Vector2(size * 0.05f, -size * 0.05f);
            DrawCircleArc(sb, waveOrigin, size * 0.52f, -1.15f, 0.95f, color, stroke * 0.9f, 12);
            DrawCircleArc(sb, waveOrigin, size * 0.82f, -1.15f, 0.95f, Premul(color, 0.85f), stroke * 0.85f, 14);
            DrawCircleArc(sb, waveOrigin, size * 1.10f, -1.15f, 0.95f, Premul(color, 0.70f), stroke * 0.8f, 16);
        }

        private void DrawBeaconGlyph(SpriteBatch sb, Vector2 pos, string name, Color accent, Rectangle inner, bool aligned, bool isActive)
        {
            float pulse = 0.5f + 0.5f * MathF.Sin(_animTime * 5f + (name == "B2" ? 1.5f : 0f));
            Color glyphColor = aligned ? Color.Lerp(accent, NominalGreen, 0.45f) : accent;

            DrawGlow(sb, pos, S(isActive ? 11f : 8f), glyphColor, isActive ? 0.22f : 0.12f);
            DrawCircleArc(sb, pos, S(6.0f + pulse * 1.0f), 0f, MathHelper.TwoPi, Premul(glyphColor, aligned ? 0.55f : 0.42f), 1f, 20);
            DrawDiamond(sb, pos, S(4.0f), Premul(glyphColor, 0.96f), new Color(12, 16, 18, 255), Math.Max(1f, S(1.1f)));

            Vector2 labelOffset = new Vector2(S(6f), -S(7f));
            if (pos.X + S(22f) > inner.Right) labelOffset.X = -S(18f);
            if (pos.Y - S(12f) < inner.Y) labelOffset.Y = S(4f);
            if (pos.Y + S(12f) > inner.Bottom) labelOffset.Y = -S(12f);

            DrawMicroLabel(sb, name, pos + labelOffset, glyphColor);
        }

        private void DrawPingWave(SpriteBatch sb, Vector2 origin, float radiusPx, float normalizedLife, Color color)
        {
            if (radiusPx < 2f) return;
            float fade = MathF.Pow(1f - normalizedLife, 1.85f);
            if (fade <= 0.02f) return;

            int segs = Math.Clamp((int)(radiusPx * 1.2f), 28, 76);
            DrawCircleArc(sb, origin, radiusPx, 0f, MathHelper.TwoPi, Premul(color, fade * 0.24f), Math.Max(0.9f, S(1.1f)), segs);
        }

        private void DrawOutcomeShockwave(SpriteBatch sb, Rectangle inner, Vector2 jitter)
        {
            bool ok = _visualState == PendingVisualState.SuccessFlash;
            float total = ok ? 0.50f : 0.42f;
            float p = 1f - Math.Clamp(_visualStateTimer / total, 0f, 1f);
            Color col = ok ? Color.White : CriticalRed;

            Vector2 origin = MetersToGridScreen(_outcomeCenterMeters, inner) + jitter;
            float waveR = S(6f) + p * inner.Width * 0.80f;
            DrawCircleArc(sb, origin, waveR, 0f, MathHelper.TwoPi, Premul(col, (1f - p) * 0.75f), Math.Max(1.5f, S(2.6f * (1f - p * 0.5f))), 64);
            DrawSolidRect(sb, inner, Premul(col, (1f - p) * (ok ? 0.08f : 0.16f)));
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
            float pingNorm,
            float pingFlash,
            Vector2 mousePos,
            Color vanillaText)
        {
            bool active = _activeBeacon == beaconIndex || _hoveredBeacon == beaconIndex || _draggingBeacon == beaconIndex || _draggingScope == beaconIndex;
            Color border = active ? Premul(accentColor, 0.78f) : BorderNeutral;
            DrawPanelFrame(sb, cardRect, CardBg, border, drawAccentBorder: active);

            float headerCenterY = cardRect.Y + S(9.5f);

            // LED maior e aceso exclusivamente quando o beacon está calibrado corretamente.
            // Usa o sprite nativo IndicatorLightGreen em Color.White para não escurecer o brilho original do atlas.
            Vector2 ledPos = new Vector2(cardRect.X + S(11f), headerCenterY);
            float ledRadius = S(4.6f);
            int ledSize = Math.Max(10, (int)MathF.Round(ledRadius * 2.6f));
            var ledBox = new Rectangle(
                (int)MathF.Round(ledPos.X - ledSize * 0.5f),
                (int)MathF.Round(ledPos.Y - ledSize * 0.5f),
                ledSize,
                ledSize);
            GUIComponent.ComponentState ledState = aligned
                ? GUIComponent.ComponentState.Selected
                : GUIComponent.ComponentState.None;
            if (!MinigameRenderHelpers.DrawStyleSpriteFit(sb, "IndicatorLightGreen", ledBox, ledState, Color.White))
            {
                MinigameRenderHelpers.DrawStatusLed(sb, ledPos, ledRadius, aligned ? NominalGreen : accentColor, lit: aligned);
            }

            DrawCrispLeftCenteredY(sb, label, cardRect.X + S(20f), headerCenterY, accentColor, 0.62f * Scale);
            DrawCrispRightCenteredY(sb, $"Δt:{echoTimeMs}ms", cardRect.Right - S(4.5f), headerCenterY, vanillaText, 0.54f * Scale);

            DrawEchoOscilloscope(sb, scopeRect, echoTimeMs, displayMeters, accentColor, aligned, pingNorm, pingFlash, mousePos);

            Color minusCol = selectedMeters > MinRadiusMeters ? vanillaText : vanillaText * 0.45f;
            Color plusCol = selectedMeters < MaxRadiusMeters ? vanillaText : vanillaText * 0.45f;
            MinigameRenderHelpers.DrawActionButton(sb, minusBtn, "-", mousePos, minusCol);
            MinigameRenderHelpers.DrawActionButton(sb, plusBtn, "+", mousePos, plusCol);

            Vector2 valCenter = new Vector2((minusBtn.Right + plusBtn.Left) * 0.5f, minusBtn.Center.Y);
            DrawCrispCenteredText(sb, $"{selectedMeters:0}m", valCenter, vanillaText, 0.64f * Scale);
        }

        private void DrawEchoOscilloscope(
            SpriteBatch sb,
            Rectangle scopeRect,
            int echoTimeMs,
            float displayMeters,
            Color baseColor,
            bool aligned,
            float pingNorm,
            float pingFlash,
            Vector2 mousePos)
        {
            bool scopeHover = scopeRect.Contains(mousePos);
            float gateMs = (2f * displayMeters / SoundSpeedMs) * 1000f;
            float gateErrNorm = Math.Clamp(MathF.Abs(gateMs - echoTimeMs) / 140f, 0f, 1f);
            Color activeCol = aligned
                ? Color.Lerp(baseColor, NominalGreen, 0.52f)
                : Color.Lerp(baseColor, NominalGreen, (1f - gateErrNorm) * 0.14f);

            MinigameRenderHelpers.DrawPanelBox(sb, scopeRect, ScopeBg, BorderNeutral, 1);

            if (scopeRect.Width <= 8 || scopeRect.Height <= 8)
            {
                return;
            }

            Rectangle innerScope = new Rectangle(
                scopeRect.X + 1,
                scopeRect.Y + 1,
                scopeRect.Width - 2,
                scopeRect.Height - 2);

            float padX = S(5f);
            float usableW = Math.Max(4f, scopeRect.Width - padX * 2f);
            float glowWidth = Math.Max(2.2f, S(2.9f));
            float baseLineY = scopeRect.Bottom - S(5.0f);
            float topClampY = scopeRect.Y + S(2.2f) + glowWidth * 0.5f;
            float botClampY = scopeRect.Bottom - S(2.0f);
            float maxAmp = Math.Max(S(6f), baseLineY - topClampY - S(1.2f));

            // 1. Scanlines CRT sutis e vinheta interna nas bordas superior/inferior.
            int scanStep = Math.Max(2, Si(2));
            for (int sy = innerScope.Y + 1; sy < innerScope.Bottom; sy += scanStep)
            {
                DrawSolidRect(sb, new Rectangle(innerScope.X, sy, innerScope.Width, 1), Premul(Color.Black, 0.12f));
            }
            int vigH = Math.Max(2, Math.Min(Si(4), innerScope.Height / 4));
            DrawSolidRect(sb, new Rectangle(innerScope.X, innerScope.Y, innerScope.Width, vigH), Premul(Color.Black, 0.18f));
            DrawSolidRect(sb, new Rectangle(innerScope.X, innerScope.Bottom - vigH, innerScope.Width, vigH), Premul(Color.Black, 0.18f));

            // 2. Grade horizontal (33% / 66%) e vertical (200/400/600ms + ticks em 100ms).
            float hGrid1 = baseLineY - maxAmp * 0.33f;
            float hGrid2 = baseLineY - maxAmp * 0.66f;
            DrawLineAA(sb, new Vector2(innerScope.X, hGrid1), new Vector2(innerScope.Right, hGrid1), Premul(GridLineColor, 0.08f), 1f);
            DrawLineAA(sb, new Vector2(innerScope.X, hGrid2), new Vector2(innerScope.Right, hGrid2), Premul(GridLineColor, 0.08f), 1f);

            for (int ms = 100; ms < 800; ms += 100)
            {
                float gx = scopeRect.X + padX + (ms / MaxEchoTimeMs) * usableW;
                if (ms % 200 == 0)
                {
                    DrawLineAA(sb, new Vector2(gx, innerScope.Y + 1), new Vector2(gx, innerScope.Bottom - 1), Premul(GridLineColor, 0.14f), 1f);
                }
                else
                {
                    DrawLineAA(sb, new Vector2(gx, baseLineY - S(2.2f)), new Vector2(gx, baseLineY + S(1.4f)), Premul(GridLineColor, 0.18f), 1f);
                }
            }

            // Linha de base discreta (sem camada colorida extra).
            DrawLineAA(sb, new Vector2(innerScope.X, baseLineY), new Vector2(innerScope.Right, baseLineY), Premul(GridLineColor, 0.28f), 1f);

            // 3. Feixe de varredura sincronizado com o ciclo de ping do beacon.
            float clampedPing = Math.Clamp(pingNorm, 0f, 1f);
            float sweepX = scopeRect.X + padX + clampedPing * usableW;
            const float trailFrac = 0.25f;
            const int trailSlices = 12;
            float trailPx = usableW * trailFrac;
            float sliceW = trailPx / trailSlices;

            for (int s = 0; s < trailSlices; s++)
            {
                float xRight = sweepX - s * sliceW;
                float xLeft = xRight - sliceW;
                int rx0 = Math.Max(innerScope.X, (int)MathF.Round(xLeft));
                int rx1 = Math.Min(innerScope.Right, (int)MathF.Round(xRight));
                if (rx1 <= rx0) continue;

                float tFade = 1f - (s + 0.5f) / trailSlices;
                float alpha = tFade * tFade * (0.14f + pingFlash * 0.06f);
                DrawSolidRect(sb, new Rectangle(rx0, innerScope.Y, rx1 - rx0, innerScope.Height), Premul(activeCol, alpha));
            }

            // Excitação quando a varredura cruza o eco real.
            float echoNorm = Math.Clamp(echoTimeMs / MaxEchoTimeMs, 0f, 1f);
            float sinceSweep = clampedPing - echoNorm;
            if (sinceSweep < 0f) sinceSweep += 1f;
            float echoExcite = MathF.Exp(-sinceSweep * 6.5f);

            float instability = Context.SubmarineInstability;
            float transientSpike = _visualState == PendingVisualState.FailureFlash
                ? 0.22f
                : (_noFixFlashTimer > 0f ? 0.12f * (_noFixFlashTimer / 0.55f) : 0f);
            float echoX = scopeRect.X + padX + echoNorm * usableW;
            float gateX = scopeRect.X + padX + Math.Clamp(gateMs / MaxEchoTimeMs, 0f, 1f) * usableW;

            // 4. Forma de onda independente da resolução amostral (baseada em tMs), com pulso TX, eco e reverberação.
            float echoBoost = 1f + echoExcite * 0.22f + (aligned ? 0.10f : 0f) + pingFlash * 0.08f;
            for (int i = 0; i < ScopeSampleCount; i++)
            {
                float u = i / (float)(ScopeSampleCount - 1);
                float tMs = u * MaxEchoTimeMs;
                float x = scopeRect.X + padX + u * usableW;

                float txEnv = MathF.Exp(-(tMs * tMs) / 560f) * (0.86f + 0.14f * MathF.Cos(tMs * 0.26f));
                float dtEcho = tMs - echoTimeMs;
                float echoEnv = MathF.Exp(-(dtEcho * dtEcho) / 860f);
                float echoCarrier = 0.64f + 0.36f * MathF.Cos(dtEcho * 0.22f - _animTime * 9.5f);
                float reverbTail = dtEcho > 0f
                    ? MathF.Exp(-dtEcho / 60f) * 0.16f * (0.55f + 0.45f * MathF.Cos(dtEcho * 0.17f - _animTime * 5f))
                    : 0f;
                float noise = (MathF.Sin(tMs * 0.29f + _animTime * 21f) * 0.55f + MathF.Cos(tMs * 0.57f - _animTime * 16f) * 0.45f)
                    * (0.022f + instability * 0.080f + transientSpike);

                float echoComponent = echoEnv * echoCarrier * 0.78f * echoBoost;
                float amp = Math.Clamp(txEnv * 0.78f + echoComponent + reverbTail + noise, -0.06f, 1.0f);
                float y = Math.Clamp(baseLineY - amp * maxAmp, topClampY, botClampY);

                float behind = clampedPing - u;
                if (behind < 0f) behind += 1f;
                float sweepHere = behind <= trailFrac ? MathF.Pow(1f - behind / trailFrac, 1.8f) : 0f;

                _scopePoints[i] = new Vector2(x, y);
                _scopeEnergy[i] = Math.Clamp(amp * 0.68f + sweepHere * 0.48f + echoEnv * echoExcite * 0.38f, 0f, 1f);
            }

            // Camada A: preenchimento fosforescente translúcido sob a curva.
            int fillX0 = (int)MathF.Round(scopeRect.X + padX);
            int baseLineInt = (int)MathF.Round(baseLineY);
            for (int i = 0; i < ScopeSampleCount; i++)
            {
                int nextX = i == ScopeSampleCount - 1
                    ? (int)MathF.Round(scopeRect.Right - padX)
                    : (int)MathF.Round((_scopePoints[i].X + _scopePoints[i + 1].X) * 0.5f);
                int colW = nextX - fillX0;
                int topY = (int)MathF.Round(_scopePoints[i].Y);
                int colH = baseLineInt - topY;
                if (colW > 0 && colH > 0)
                {
                    float e = _scopeEnergy[i];
                    float fillAlpha = 0.04f + e * 0.16f + (aligned ? 0.04f : 0f);
                    DrawSolidRect(sb, new Rectangle(fillX0, topY, colW, colH), Premul(activeCol, fillAlpha));
                }
                fillX0 = nextX;
            }

            // Linha principal do feixe de varredura.
            if (sweepX >= innerScope.X && sweepX <= innerScope.Right)
            {
                DrawLineAA(
                    sb,
                    new Vector2(sweepX, innerScope.Y),
                    new Vector2(sweepX, innerScope.Bottom),
                    Premul(Color.Lerp(activeCol, Color.White, 0.35f), 0.34f + pingFlash * 0.16f),
                    1f);
            }

            // Camada B: halo difuso de fósforo atrás do traço.
            for (int i = 1; i < ScopeSampleCount; i++)
            {
                float e = 0.5f * (_scopeEnergy[i - 1] + _scopeEnergy[i]);
                float glowAlpha = 0.14f + e * 0.20f + (aligned ? 0.05f : 0f);
                DrawLineAA(sb, _scopePoints[i - 1], _scopePoints[i], Premul(activeCol, glowAlpha), glowWidth);
            }

            // Camada C: núcleo nítido do traço (clareia nos picos e sob a varredura).
            float coreWidth = Math.Max(1.0f, S(1.30f));
            for (int i = 1; i < ScopeSampleCount; i++)
            {
                float e = 0.5f * (_scopeEnergy[i - 1] + _scopeEnergy[i]);
                Color segCol = Color.Lerp(activeCol, Color.White, e * (aligned ? 0.40f : 0.36f));
                DrawLineAA(sb, _scopePoints[i - 1], _scopePoints[i], Premul(segCol, 0.88f + e * 0.12f), coreWidth);
            }

            // Bloom ressonante no pico de eco quando excitado pela varredura.
            if (echoExcite > 0.08f)
            {
                int echoIdx = Math.Clamp((int)MathF.Round(echoNorm * (ScopeSampleCount - 1)), 0, ScopeSampleCount - 1);
                DrawGlow(sb, _scopePoints[echoIdx], S(8.5f), activeCol, echoExcite * 0.26f);
            }

            // Ponto luminoso CRT seguindo o traço exatamente em sweepX.
            float fIdx = clampedPing * (ScopeSampleCount - 1);
            int idx0 = Math.Clamp((int)MathF.Floor(fIdx), 0, ScopeSampleCount - 2);
            Vector2 beamSpot = Vector2.Lerp(_scopePoints[idx0], _scopePoints[idx0 + 1], fIdx - idx0);
            DrawGlow(sb, beamSpot, S(7.0f + pingFlash * 2.0f), Color.Lerp(activeCol, Color.White, 0.45f), 0.28f + pingFlash * 0.14f);
            DrawFilledCircleAA(sb, beamSpot, Math.Max(1.1f, S(1.6f)), Premul(Color.Lerp(activeCol, Color.White, 0.72f), 0.92f));

            // 5. Faixa sutil de travamento quando alinhado (sem excesso de verde).
            float toleranceMs = (2f * RangeMatchToleranceMeters / SoundSpeedMs) * 1000f;
            float halfW = Math.Clamp((toleranceMs / MaxEchoTimeMs) * usableW, S(3.8f), S(6.5f));
            if (aligned)
            {
                float lockPulse = 0.10f + 0.05f * MathF.Sin(_animTime * 6.0f);
                int lx0 = Math.Max(innerScope.X, (int)MathF.Round(echoX - halfW));
                int lx1 = Math.Min(innerScope.Right, (int)MathF.Round(echoX + halfW));
                if (lx1 > lx0)
                {
                    DrawSolidRect(sb, new Rectangle(lx0, innerScope.Y, lx1 - lx0, innerScope.Height), Premul(NominalGreen, lockPulse));
                }
            }

            // 6. Colchetes da janela de eco (gate) proporcionais à tolerância física.
            Color gateCol = aligned ? Color.Lerp(baseColor, NominalGreen, 0.72f) : (scopeHover ? Color.White : baseColor);
            float gTop = scopeRect.Y + S(2);
            float gBot = scopeRect.Bottom - S(2);
            float cap = S(2.2f);
            float gw = Math.Max(1f, S(1.2f));

            DrawLineAA(sb, new Vector2(gateX, gTop), new Vector2(gateX, gBot), Premul(gateCol, aligned ? 0.85f : 0.72f), 1f);
            DrawLineAA(sb, new Vector2(gateX - halfW, gTop), new Vector2(gateX - halfW + cap, gTop), gateCol, gw);
            DrawLineAA(sb, new Vector2(gateX - halfW, gTop), new Vector2(gateX - halfW, gBot), gateCol, gw);
            DrawLineAA(sb, new Vector2(gateX - halfW, gBot), new Vector2(gateX - halfW + cap, gBot), gateCol, gw);

            DrawLineAA(sb, new Vector2(gateX + halfW, gTop), new Vector2(gateX + halfW - cap, gTop), gateCol, gw);
            DrawLineAA(sb, new Vector2(gateX + halfW, gTop), new Vector2(gateX + halfW, gBot), gateCol, gw);
            DrawLineAA(sb, new Vector2(gateX + halfW, gBot), new Vector2(gateX + halfW - cap, gBot), gateCol, gw);
        }

        private void DrawConfirmButton(SpriteBatch sb, Layout layout, Vector2 mousePos, Color vanillaText)
        {
            string btnLabel = T("rte.ui.nav_coord.lock", "LOCK FIX");
            Color btnColor = !_hasFixCache
                ? (_noFixFlashTimer > 0f ? CriticalRed : vanillaText * 0.55f)
                : vanillaText;

            MinigameRenderHelpers.DrawActionButton(sb, layout.ConfirmBtn, btnLabel, mousePos, btnColor);

            if (!_hasFixCache && _noFixFlashTimer > 0f)
            {
                DrawOutlineRect(sb, layout.ConfirmBtn, Premul(CriticalRed, 0.85f), 1);
            }
            else if (AreBothAligned && _hasFixCache)
            {
                float readyPulse = 0.25f + 0.22f * MathF.Sin(_animTime * 5.0f);
                DrawOutlineRect(sb, layout.ConfirmBtn, Premul(vanillaText, readyPulse), 1);
            }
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

        private void DrawCrispLeftCenteredY(SpriteBatch sb, string text, float leftX, float centerY, Color color, float smallFontEquivalentScale)
        {
            if (string.IsNullOrEmpty(text)) return;

            GUIFont? refFont = GUIStyle.SmallFont ?? GUIStyle.Font;
            if (refFont == null) return;

            float desiredH = refFont.MeasureString("Ag").Y * smallFontEquivalentScale;
            GUIFont? font = MinigameRenderHelpers.SelectCrispFont(desiredH, out float drawScale);
            if (font == null) return;

            Vector2 size = font.MeasureString(text) * drawScale;
            Vector2 pos = new Vector2(MathF.Round(leftX), MathF.Round(centerY - size.Y * 0.5f));
            font.DrawString(sb, text, pos + new Vector2(1f, 1f), Premul(Color.Black, 0.78f), 0f, Vector2.Zero, drawScale, SpriteEffects.None, 0f);
            font.DrawString(sb, text, pos, color, 0f, Vector2.Zero, drawScale, SpriteEffects.None, 0f);
        }

        private void DrawCrispRightCenteredY(SpriteBatch sb, string text, float rightX, float centerY, Color color, float smallFontEquivalentScale)
        {
            if (string.IsNullOrEmpty(text)) return;

            GUIFont? refFont = GUIStyle.SmallFont ?? GUIStyle.Font;
            if (refFont == null) return;

            float desiredH = refFont.MeasureString("Ag").Y * smallFontEquivalentScale;
            GUIFont? font = MinigameRenderHelpers.SelectCrispFont(desiredH, out float drawScale);
            if (font == null) return;

            Vector2 size = font.MeasureString(text) * drawScale;
            Vector2 pos = new Vector2(MathF.Round(rightX - size.X), MathF.Round(centerY - size.Y * 0.5f));
            font.DrawString(sb, text, pos + new Vector2(1f, 1f), Premul(Color.Black, 0.78f), 0f, Vector2.Zero, drawScale, SpriteEffects.None, 0f);
            font.DrawString(sb, text, pos, color, 0f, Vector2.Zero, drawScale, SpriteEffects.None, 0f);
        }

        private static Color Premul(Color color, float alpha)
        {
            float a = Math.Clamp(alpha, 0f, 1f);
            return new Color(color.R, color.G, color.B) * a;
        }

        private static float Frac(float v) => v - MathF.Floor(v);

        private static void DrawPanelFrame(SpriteBatch sb, Rectangle rect, Color fill, Color border, bool drawAccentBorder)
        {
            MinigameRenderHelpers.DrawPanelBox(sb, rect, fill, border, 1);
            if (drawAccentBorder && rect.Width >= 2 && rect.Height >= 2)
            {
                DrawOutlineRect(sb, rect, border, 1);
            }
        }

        private static void DrawOutlineRect(SpriteBatch sb, Rectangle rect, Color color, int thickness)
        {
            if (_pixelTex == null || rect.Width <= 0 || rect.Height <= 0 || thickness <= 0)
            {
                return;
            }

            int t = Math.Min(thickness, Math.Min(rect.Width, rect.Height));
            sb.Draw(_pixelTex, new Rectangle(rect.X, rect.Y, rect.Width, t), color);
            sb.Draw(_pixelTex, new Rectangle(rect.X, rect.Bottom - t, rect.Width, t), color);
            sb.Draw(_pixelTex, new Rectangle(rect.X, rect.Y + t, t, Math.Max(0, rect.Height - t * 2)), color);
            sb.Draw(_pixelTex, new Rectangle(rect.Right - t, rect.Y + t, t, Math.Max(0, rect.Height - t * 2)), color);
        }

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

        private static void EnsureRenderTextures()
        {
            GraphicsDevice? gd = GameMain.Instance?.GraphicsDevice;
            if (gd == null || gd.IsDisposed)
            {
                return;
            }

            bool deviceChanged = _renderDevice != gd;
            if (deviceChanged)
            {
                _pixelTex?.Dispose();
                _circleTex?.Dispose();
                _glowTex?.Dispose();
                _sonarBgTex?.Dispose();
                _sweepFanTex?.Dispose();
                _pixelTex = null;
                _circleTex = null;
                _glowTex = null;
                _sonarBgTex = null;
                _sweepFanTex = null;
                _renderDevice = gd;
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
                    float scanline = (y % 3 == 0) ? 0.90f : 1.0f;
                    for (int x = 0; x < size; x++)
                    {
                        float nx = (x - c) / c;
                        float ny = (y - c) / c;
                        float radial = Math.Clamp(MathF.Sqrt(nx * nx + ny * ny), 0f, 1.414f);
                        float glow = MathF.Max(0f, 1f - radial * 0.85f);

                        float ridge = MathF.Sin(nx * 5.2f + MathF.Cos(ny * 3.8f) * 1.1f)
                                    + MathF.Cos(ny * 4.7f - nx * 2.1f) * 0.6f;
                        float contour = MathF.Abs(Frac(ridge * 0.85f) - 0.5f) < 0.032f ? 0.05f : 0f;
                        float vig = Math.Clamp(1.04f - radial * radial * 0.24f, 0.65f, 1f);

                        float r = (9f + glow * 7f + contour * 24f) * scanline * vig;
                        float g = (13f + glow * 11f + contour * 34f) * scanline * vig;
                        float b = (15f + glow * 12f + contour * 36f) * scanline * vig;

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
                const float sweepArc = 1.18f;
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
                        float deltaBehind = theta == 0f ? 0f : (MathHelper.TwoPi - theta);
                        if (deltaBehind > sweepArc)
                        {
                            data[y * size + x] = Color.Transparent;
                            continue;
                        }

                        float trail = MathF.Pow(1f - deltaBehind / sweepArc, 2.3f);
                        float edgeLine = deltaBehind < 0.042f ? 0.70f : 0f;
                        float radialFade = Math.Clamp((r / maxR) * 1.15f, 0.15f, 1f) * Math.Clamp((maxR - r) / 8f, 0f, 1f);
                        float a = Math.Clamp(MathF.Max(trail * 0.55f, edgeLine) * radialFade, 0f, 1f);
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
            int btnH = Math.Clamp(Si(22), Si(18), Si(26));

            int cardsAvailH = Math.Max(Si(92), gridRect.Height - btnH - cardGap);
            int cardH = Math.Max(Si(44), (cardsAvailH - cardGap) / 2);

            var b1Card = new Rectangle(panelX, gridRect.Y, panelW, cardH);
            var b2Card = new Rectangle(panelX, b1Card.Bottom + cardGap, panelW, cardH);

            var confirmBtn = new Rectangle(
                panelX,
                gridRect.Bottom - btnH,
                panelW,
                btnH);

            PopulateCardChildren(b1Card, out Rectangle b1Scope, out Rectangle b1Minus, out Rectangle b1Plus);
            PopulateCardChildren(b2Card, out Rectangle b2Scope, out Rectangle b2Minus, out Rectangle b2Plus);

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
                ConfirmBtn = confirmBtn
            };
        }

        private void PopulateCardChildren(Rectangle card, out Rectangle scope, out Rectangle minusBtn, out Rectangle plusBtn)
        {
            int padX = Si(4);
            int btnSize = Math.Clamp(Si(18), Si(15), Si(21));
            int btnY = card.Bottom - btnSize - Si(3);

            minusBtn = new Rectangle(card.X + padX, btnY, btnSize, btnSize);
            plusBtn = new Rectangle(card.Right - padX - btnSize, btnY, btnSize, btnSize);

            // Folga vertical aumentada para comportar o LED maior sem encostar no osciloscópio.
            int scopeTop = card.Y + Si(19);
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