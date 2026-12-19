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
            public string ShortLabel = "";
            public int TargetOrientation;
            public int CurrentOrientation;
            public float VisualAngleRad;
            // Offset relativo ao centro do slot âncora (bandeja se solto, soquete se encaixado).
            public Vector2 LocalOffset;
            public bool Seated;
            public bool Soldered;
            public float TemperatureC = AmbientTempC;
            public float WetProgress;
            public float FlashTimer;
        }

        private struct Particle
        {
            public bool Active;
            public Vector2 Pos;
            public Vector2 Vel;
            public float Age;
            public float Life;
            public float Size;
            public byte Kind; // 0 = fumaça leve, 1 = faísca vermelha, 2 = centelha verde
        }

        private readonly struct VanillaSlice
        {
            public readonly Texture2D Texture;
            public readonly Rectangle Source;
            public readonly int Left;
            public readonly int Top;
            public readonly int Right;
            public readonly int Bottom;

            public bool IsValid =>
                Texture != null
                && !Texture.IsDisposed
                && Source.Width > 0
                && Source.Height > 0;

            public VanillaSlice(
                Texture2D texture,
                Rectangle source,
                int refW,
                int refH,
                int refLeft,
                int refTop,
                int refRight,
                int refBottom)
            {
                Texture = texture;
                Source = source;

                if (source.Width <= 0 || source.Height <= 0 || refW <= 0 || refH <= 0)
                {
                    Left = Top = Right = Bottom = 0;
                    return;
                }

                float sx = source.Width / (float)refW;
                float sy = source.Height / (float)refH;

                int l = (int)MathF.Round(refLeft * sx);
                int r = (int)MathF.Round(refRight * sx);
                int t = (int)MathF.Round(refTop * sy);
                int b = (int)MathF.Round(refBottom * sy);

                // Garante bordas válidas mesmo se um mod substituir o atlas.
                if (l + r >= source.Width)
                {
                    int maxBorder = Math.Max(0, (source.Width - 1) / 2);
                    l = Math.Min(l, maxBorder);
                    r = Math.Min(r, maxBorder);
                }
                if (t + b >= source.Height)
                {
                    int maxBorder = Math.Max(0, (source.Height - 1) / 2);
                    t = Math.Min(t, maxBorder);
                    b = Math.Min(b, maxBorder);
                }

                Left = Math.Max(0, l);
                Right = Math.Max(0, r);
                Top = Math.Max(0, t);
                Bottom = Math.Max(0, b);
            }

            public static VanillaSlice FromStyle(
                GUIComponentStyle style,
                int refW,
                int refH,
                int refLeft,
                int refTop,
                int refRight,
                int refBottom,
                GUIComponent.ComponentState state = GUIComponent.ComponentState.None)
            {
                Sprite sp = TryGetStyleSprite(style, state);
                if (sp?.Texture == null || sp.Texture.IsDisposed)
                {
                    return default;
                }
                return new VanillaSlice(sp.Texture, sp.SourceRect, refW, refH, refLeft, refTop, refRight, refBottom);
            }
        }

        private readonly struct VanillaUiAssets
        {
            public readonly VanillaSlice ProgressBarFrame;
            public readonly VanillaSlice ProgressBarSlider;
            public readonly Sprite HorizontalLine;

            public VanillaUiAssets(
                VanillaSlice progressBarFrame,
                VanillaSlice progressBarSlider,
                Sprite horizontalLine)
            {
                ProgressBarFrame = progressBarFrame;
                ProgressBarSlider = progressBarSlider;
                HorizontalLine = horizontalLine;
            }

            public bool IsAlive => ProgressBarFrame.IsValid && ProgressBarSlider.IsValid;

            public static VanillaUiAssets Load()
            {
                GUIComponentStyle progressBar = GUIStyle.GetComponentStyle("DeviceProgressBar");

                GUIComponentStyle pbFrame = null;
                GUIComponentStyle pbSlider = null;
                if (progressBar?.ChildStyles != null)
                {
                    progressBar.ChildStyles.TryGetValue(new Identifier("GUIFrame"), out pbFrame);
                    progressBar.ChildStyles.TryGetValue(new Identifier("Slider"), out pbSlider);
                }

                // Medidas e borders de slice extraídos diretamente de Content/UI/style.xml.
                return new VanillaUiAssets(
                    // DeviceProgressBar: frame 120,404,134,67 slice="150,436,224,439"
                    progressBarFrame: VanillaSlice.FromStyle(pbFrame, 134, 67, 30, 32, 30, 32),
                    // DeviceProgressBar: slider 256,404,134,67 slice="286,436,360,439"
                    progressBarSlider: VanillaSlice.FromStyle(pbSlider, 134, 67, 30, 32, 30, 32),
                    horizontalLine: TryGetStyleSprite(GUIStyle.GetComponentStyle("HorizontalLine")));
            }
        }

        // Temperaturas e janelas eutéticas.
        private const float AmbientTempC = 25f;
        private const float EutecticMinC = 183f;
        private const float EutecticMaxC = 228f;
        private const float ThermalTripC = 290f;
        private const float GaugeMaxC = 295f;

        // Aquecimento constante em todas as faixas (+15% sobre os 70°C/s anteriores).
        private const float ConstantHeatRatePerSec = 80.5f;
        private const float CoolReleasedRatePerSec = 20f;
        private const float CoolOffSocketRatePerSec = 14f;

        private const int MaxTexWidth = 768;
        private const int MaxTexHeight = 480;
        private const int MinTexSize = 24;
        private const int MaxParticles = 18;

        // Cache estático double-buffered: nunca sobrescreve a textura enfileirada no SpriteBatch.
        private static GraphicsDevice _boardDevice;
        private static readonly Texture2D[] _boardTextures = new Texture2D[2];
        private static Color[] _boardPixels;
        private static int _boardTexW;
        private static int _boardTexH;
        private static int _boardBufIndex;

        private static bool _uiLoaded;
        private static VanillaUiAssets _ui;

        private readonly ChipUnit[] _chips = new ChipUnit[2];
        private readonly Rectangle[] _trayRects = new Rectangle[2];
        private readonly Rectangle[] _socketRects = new Rectangle[2];
        private readonly Rectangle[] _socketLabelRects = new Rectangle[2];
        private readonly Particle[] _particles = new Particle[MaxParticles];
        private int _activeParticleCount;
        private int _particleCursor;

        private Rectangle _headerRect = Rectangle.Empty;
        private int _dividerY;
        private Rectangle _boardInner = Rectangle.Empty;
        private Rectangle _gaugeLabelRect = Rectangle.Empty;
        private Rectangle _gaugeTrackRect = Rectangle.Empty;
        private Rectangle _gaugeScaleRect = Rectangle.Empty;
        private Rectangle _lastCanvasRect = Rectangle.Empty;
        private int _contentX;
        private int _contentW;
        private int _slotSize;

        private int _draggingChip = -1;
        private int _solderingChip = -1;
        private int _hoveredChip = -1;
        private int _wrongHoverIdx = -1;
        private int _wrongSocketIdx = -1;

        // Offset da ponta do ferro em relação ao centro do soquete em solda.
        private Vector2 _currentTipOffset;
        private bool _tipOnSocket;
        private int _lastTempZone; // 0 = frio, 1 = eutético, 2 = acima

        private float _elapsed;
        private float _smokeSpawnTimer;
        private float _wrongSocketFlashTimer;
        private float _faultFlashTimer;
        private float _rotateHintTimer;
        private float _shakeTimer;
        private float _endTimer;
        private bool _isEnding;
        private bool _endIsSuccess;

        // Cache de strings (evita alocações desnecessárias por frame).
        private int _lastTempInt = int.MinValue;
        private int _lastStateCode = -1;
        private string _tempLeftText = "TEMP: 25°C";
        private string _gaugeAlertText = "";
        private string _transientMsg = "";
        private float _transientTimer;

        // Cache de invalidação SDF.
        private bool _boardDirty = true;
        private int _lastRenderBoardW;
        private int _lastRenderBoardH;
        private int _lastRenderSlotSize;
        private int _lastRenderFlags = -1;
        private int _lastRenderTargetRot0 = -1;
        private int _lastRenderTargetRot1 = -1;
        private float _lastRenderAnimTime;
        private float _lastRenderTemp0;
        private float _lastRenderTemp1;
        private float _lastRenderWet0;
        private float _lastRenderWet1;
        private float _lastRenderAngle0;
        private float _lastRenderAngle1;
        private Vector2 _lastRenderOffset0;
        private Vector2 _lastRenderOffset1;
        private Vector2 _lastRenderTipOffset;
        private int _lastRenderHoverHash = -1;

        // Paleta dessaturada alinhada ao estilo vanilla de Barotrauma.
        private static readonly Color VanTextCream = new(228, 217, 167, 255);
        private static readonly Color VanTextMuted = new(162, 154, 124, 230);
        private static readonly Color VanTextDim = new(126, 120, 98, 210);
        private static readonly Color VanSage = new(138, 188, 146, 255);
        private static readonly Color VanSteelBlue = new(120, 168, 178, 255);
        private static readonly Color VanAmber = new(212, 154, 76, 255);
        private static readonly Color VanBrick = new(198, 96, 88, 255);
        private static readonly Color VanDividerFallback = new(62, 70, 65, 165);

        private static readonly Color GaugeGrooveBg = new(7, 9, 8, 255);
        private static readonly Color GaugeBevelHi = new(96, 102, 96, 255);
        private static readonly Color GaugeBevelLo = new(22, 26, 24, 255);
        private static readonly Color GaugePipMetal = new(210, 216, 208, 240);

        // Vetores para o rasterizador SDF (barramentos, soquetes e bandejas).
        private static readonly Vector3 SdfRecess = new(8f, 10f, 9f);
        private static readonly Vector3 SdfTrayEdge = new(58f, 66f, 62f);
        private static readonly Vector3 SdfBusIdle = new(58f, 64f, 61f);
        private static readonly Vector3 SdfSteelEdge = new(98f, 106f, 104f);
        private static readonly Vector3 SdfSage = new(138f, 188f, 146f);
        private static readonly Vector3 SdfSteelBlue = new(120, 168, 178);
        private static readonly Vector3 SdfAmber = new(212, 154, 76);
        private static readonly Vector3 SdfBrick = new(198, 96, 88);

        // Paleta realista/dessaturada dos chips (geometria, 16 pinos e barra-chave preservados).
        private static readonly Vector3 EpoxyTop = new(34f, 39f, 37f);
        private static readonly Vector3 EpoxyBot = new(18f, 22f, 20f);
        private static readonly Vector3 LeadIdle = new(136f, 144f, 142f);
        private static readonly Vector3 LeadMolten = new(194f, 208f, 206f);
        private static readonly Vector3 PadBrass = new(148f, 124f, 72f);

        protected override void OnInitialize()
        {
            for (int i = 0; i < 2; i++)
            {
                int targetRot = Rng.Next(0, 4);
                int startRot = (targetRot + Rng.Next(1, 4)) % 4;
                _chips[i] = new ChipUnit
                {
                    ShortLabel = $"U{i + 1}",
                    TargetOrientation = targetRot,
                    CurrentOrientation = startRot,
                    VisualAngleRad = startRot * MathHelper.PiOver2,
                    LocalOffset = Vector2.Zero,
                    Seated = false,
                    Soldered = false,
                    TemperatureC = AmbientTempC,
                    WetProgress = 0f,
                    FlashTimer = 0f
                };
            }

            Array.Clear(_particles, 0, _particles.Length);
            _activeParticleCount = 0;
            _particleCursor = 0;

            _draggingChip = -1;
            _solderingChip = -1;
            _hoveredChip = -1;
            _wrongHoverIdx = -1;
            _wrongSocketIdx = -1;
            _currentTipOffset = Vector2.Zero;
            _lastTempZone = 0;

            _elapsed = 0f;
            _smokeSpawnTimer = 0f;
            _wrongSocketFlashTimer = 0f;
            _faultFlashTimer = 0f;
            _rotateHintTimer = 0f;
            _shakeTimer = 0f;
            _endTimer = 0f;
            _isEnding = false;
            _endIsSuccess = false;
            _transientTimer = 0f;
            _transientMsg = "";

            _lastTempInt = int.MinValue;
            _lastStateCode = -1;
            _boardDirty = true;

            UpdateReadoutCaches();
        }

        private Vector2 GetChipScreenPos(int i)
        {
            Rectangle anchor = _chips[i].Seated ? _socketRects[i] : _trayRects[i];
            return anchor.Center.ToVector2() + _chips[i].LocalOffset;
        }

        private Vector2 GetChipBoardLocalPos(int i)
        {
            Rectangle anchor = _chips[i].Seated ? _socketRects[i] : _trayRects[i];
            return new Vector2(anchor.Center.X - _boardInner.X, anchor.Center.Y - _boardInner.Y) + _chips[i].LocalOffset;
        }

        private Vector2 GetSocketBoardLocalCenter(int i)
            => new Vector2(_socketRects[i].Center.X - _boardInner.X, _socketRects[i].Center.Y - _boardInner.Y);

        private Vector2 GetTrayBoardLocalCenter(int i)
            => new Vector2(_trayRects[i].Center.X - _boardInner.X, _trayRects[i].Center.Y - _boardInner.Y);

        public override void Update(float deltaTime, Rectangle canvasRect, Vector2 mousePos)
        {
            float dt = Math.Clamp(deltaTime, 0f, 0.1f);
            _elapsed += dt;

            _lastCanvasRect = canvasRect;
            UpdateLayout(canvasRect);

            if (_wrongSocketFlashTimer > 0f) _wrongSocketFlashTimer = MathF.Max(0f, _wrongSocketFlashTimer - dt);
            if (_faultFlashTimer > 0f) _faultFlashTimer = MathF.Max(0f, _faultFlashTimer - dt);
            if (_rotateHintTimer > 0f) _rotateHintTimer = MathF.Max(0f, _rotateHintTimer - dt);
            if (_shakeTimer > 0f) _shakeTimer = MathF.Max(0f, _shakeTimer - dt);
            if (_transientTimer > 0f)
            {
                _transientTimer = MathF.Max(0f, _transientTimer - dt);
                if (_transientTimer <= 0f) _transientMsg = "";
            }

            if (_isEnding)
            {
                UpdateParticles(dt);
                UpdateChipVisuals(dt);
                _endTimer -= dt;
                if (_endTimer <= 0f)
                {
                    if (_endIsSuccess) CompleteSuccess();
                    else CompleteFailure();
                }
                UpdateReadoutCaches();
                return;
            }

            bool primaryDown = IsPrimaryMouseDown();
            UpdateHoverState(mousePos);

            for (int i = 0; i < 2; i++)
            {
                ChipUnit chip = _chips[i];
                if (chip.FlashTimer > 0f) chip.FlashTimer = MathF.Max(0f, chip.FlashTimer - dt);

                if (chip.Seated)
                {
                    chip.LocalOffset = Vector2.Zero;
                }
                else if (_draggingChip != i && chip.LocalOffset != Vector2.Zero)
                {
                    float snapAlpha = 1f - MathF.Exp(-18f * dt);
                    chip.LocalOffset = Vector2.Lerp(chip.LocalOffset, Vector2.Zero, snapAlpha);
                    if (chip.LocalOffset.LengthSquared() < 0.05f)
                    {
                        chip.LocalOffset = Vector2.Zero;
                    }
                }
            }

            if (_draggingChip >= 0)
            {
                int idx = _draggingChip;
                if (primaryDown)
                {
                    _chips[idx].LocalOffset = mousePos - _trayRects[idx].Center.ToVector2();
                    int other = 1 - idx;
                    float warnDist = GetSnapDistance() * 1.15f;
                    _wrongHoverIdx = Vector2.Distance(mousePos, _socketRects[other].Center.ToVector2()) <= warnDist ? other : -1;
                }
                else
                {
                    _draggingChip = -1;
                    _wrongHoverIdx = -1;
                    TrySnapChipToSocket(idx, mousePos);
                }
            }
            else
            {
                _wrongHoverIdx = -1;
            }

            if (_solderingChip >= 0)
            {
                int idx = _solderingChip;
                ChipUnit chip = _chips[idx];
                if (!primaryDown)
                {
                    _solderingChip = -1;
                    EvaluateSolderRelease(idx);
                }
                else
                {
                    // Jitter amortecido para continuar imersivo sem interromper o aquecimento à toa.
                    float jitterScale = 0.45f * (1f - 0.55f * Context.EffectiveSkillFactor);
                    Vector2 tipScreen = mousePos + Context.MotionTracker.MechanicalJitterPixels * jitterScale;
                    _currentTipOffset = tipScreen - _socketRects[idx].Center.ToVector2();

                    Rectangle hitBox = _socketRects[idx];
                    hitBox.Inflate(Si(10), Si(10));
                    _tipOnSocket = hitBox.Contains(tipScreen);

                    if (_tipOnSocket)
                    {
                        float heatRate = ConstantHeatRatePerSec;
                        if (IsFineMode()) heatRate *= 0.55f;

                        chip.TemperatureC += heatRate * dt;
                        Context.Audio.PlayWeldPulse();

                        int zone = chip.TemperatureC > EutecticMaxC ? 2 : (chip.TemperatureC >= EutecticMinC ? 1 : 0);
                        if (zone != _lastTempZone)
                        {
                            if (zone == 1) Context.Audio.PlayWireSnap();
                            else if (zone == 2) Context.Audio.PlayDialTick();
                            _lastTempZone = zone;
                        }

                        if (chip.TemperatureC >= EutecticMinC)
                        {
                            chip.WetProgress = MathF.Min(1f, chip.WetProgress + dt * 2.2f);
                        }

                        if (chip.TemperatureC >= 145f)
                        {
                            _smokeSpawnTimer -= dt;
                            if (_smokeSpawnTimer <= 0f)
                            {
                                _smokeSpawnTimer = chip.TemperatureC > EutecticMaxC ? 0.08f : 0.12f;
                                SpawnParticle(
                                    GetSocketBoardLocalCenter(idx) + _currentTipOffset,
                                    new Vector2((float)(Rng.NextDouble() * 10.0 - 5.0), -18f - (float)(Rng.NextDouble() * 12.0)),
                                    0.60f + (float)(Rng.NextDouble() * 0.28),
                                    chip.TemperatureC > EutecticMaxC ? 4.4f : 3.4f,
                                    0);
                            }
                        }

                        if (chip.TemperatureC >= ThermalTripC)
                        {
                            _solderingChip = -1;
                            TriggerFailure(idx, T("rte.ui.nav_comp.status_trip", "THERMAL TRIP!"));
                        }
                    }
                    else
                    {
                        CoolChip(chip, dt, CoolOffSocketRatePerSec);
                    }
                }
            }
            else
            {
                _tipOnSocket = false;
                for (int i = 0; i < 2; i++)
                {
                    if (!_chips[i].Soldered)
                    {
                        CoolChip(_chips[i], dt, CoolReleasedRatePerSec);
                    }
                }
            }

            UpdateChipVisuals(dt);
            UpdateParticles(dt);
            UpdateReadoutCaches();
        }

        private float GetSnapDistance()
            => MathF.Max(S(28f), _slotSize * MathHelper.Lerp(0.46f, 0.62f, Context.EffectiveSkillFactor));

        private void UpdateChipVisuals(float dt)
        {
            float rotAlpha = 1f - MathF.Exp(-24f * dt);
            for (int i = 0; i < 2; i++)
            {
                ChipUnit chip = _chips[i];
                float targetRad = chip.CurrentOrientation * MathHelper.PiOver2;
                float diff = MathHelper.WrapAngle(targetRad - chip.VisualAngleRad);
                chip.VisualAngleRad = MathF.Abs(diff) < 0.002f ? targetRad : chip.VisualAngleRad + diff * rotAlpha;
            }
        }

        private static void CoolChip(ChipUnit chip, float dt, float rate)
        {
            if (chip.TemperatureC > AmbientTempC)
            {
                chip.TemperatureC = MathF.Max(AmbientTempC, chip.TemperatureC - rate * dt);
            }
            if (chip.TemperatureC < 170f && chip.WetProgress > 0f)
            {
                chip.WetProgress = MathF.Max(0f, chip.WetProgress - dt * 0.25f);
            }
        }

        private void UpdateHoverState(Vector2 mousePos)
        {
            _hoveredChip = -1;
            for (int i = 0; i < 2; i++)
            {
                if (_chips[i].Soldered) continue;

                if (_chips[i].Seated && _socketRects[i].Contains(mousePos))
                {
                    _hoveredChip = i;
                    return;
                }
                if (!_chips[i].Seated && _trayRects[i].Contains(mousePos))
                {
                    _hoveredChip = i;
                    return;
                }
            }
        }

        private void TrySnapChipToSocket(int chipIndex, Vector2 dropPos)
        {
            float snapDist = GetSnapDistance();

            if (Vector2.Distance(dropPos, _socketRects[chipIndex].Center.ToVector2()) <= snapDist)
            {
                _chips[chipIndex].Seated = true;
                _chips[chipIndex].LocalOffset = Vector2.Zero;
                _boardDirty = true;
                Context.Audio.PlayWireSnap();
                SpawnBurst(GetSocketBoardLocalCenter(chipIndex), 5, 2);
                return;
            }

            _chips[chipIndex].LocalOffset = dropPos - _trayRects[chipIndex].Center.ToVector2();

            int otherIdx = 1 - chipIndex;
            if (Vector2.Distance(dropPos, _socketRects[otherIdx].Center.ToVector2()) <= snapDist)
            {
                _wrongSocketIdx = otherIdx;
                _wrongSocketFlashTimer = 0.75f;
                ShowTransient(T("rte.ui.nav_comp.status_wrong_sock", "WRONG SOCKET"), 0.85f);
                _boardDirty = true;
                Context.Audio.PlayDialTick();
            }
        }

        private void EvaluateSolderRelease(int chipIndex)
        {
            ChipUnit chip = _chips[chipIndex];
            float temp = chip.TemperatureC;

            if (temp >= EutecticMinC && temp <= EutecticMaxC)
            {
                chip.Soldered = true;
                chip.WetProgress = 1f;
                chip.TemperatureC = AmbientTempC;
                chip.FlashTimer = 0.45f;
                _lastTempZone = 0;
                _boardDirty = true;
                Context.Audio.PlayBeepSuccess();
                SpawnBurst(GetSocketBoardLocalCenter(chipIndex), 9, 2);

                if (_chips[0].Soldered && _chips[1].Soldered)
                {
                    _isEnding = true;
                    _endIsSuccess = true;
                    _endTimer = 0.40f;
                }
                return;
            }

            if (temp > EutecticMaxC)
            {
                TriggerFailure(chipIndex, T("rte.ui.nav_comp.status_overheat", "OVERHEAT!"));
                return;
            }

            if (temp >= 90f)
            {
                ShowTransient(T("rte.ui.nav_comp.status_hold_more", "HOLD LONGER"), 0.65f);
            }
        }

        private void TriggerFailure(int chipIndex, string reason)
        {
            _faultFlashTimer = 0.65f;
            _shakeTimer = 0.28f;
            _lastTempZone = 0;

            ChipUnit chip = _chips[chipIndex];
            chip.WetProgress = 0f;
            chip.FlashTimer = 0.50f;

            ShowTransient(reason, 0.95f);
            SpawnBurst(GetSocketBoardLocalCenter(chipIndex), 10, 1);
            _boardDirty = true;
            Context.Audio.PlayDialTick();

            _isEnding = true;
            _endIsSuccess = false;
            _endTimer = 0.40f;
        }

        private void ShowTransient(string message, float duration)
        {
            _transientMsg = message;
            _transientTimer = duration;
            _lastStateCode = -1;
        }

        public override void OnMouseDown(MinigameMouseButton button, Vector2 mousePos, Rectangle canvasRect)
        {
            _lastCanvasRect = canvasRect;
            if (_isEnding || button != MinigameMouseButton.Left) return;
            UpdateLayout(canvasRect);

            for (int i = 0; i < 2; i++)
            {
                ChipUnit chip = _chips[i];
                if (chip.Soldered) continue;

                if (!chip.Seated && _trayRects[i].Contains(mousePos))
                {
                    _draggingChip = i;
                    chip.LocalOffset = mousePos - _trayRects[i].Center.ToVector2();
                    _boardDirty = true;
                    Context.Audio.PlayDialTick();
                    return;
                }

                if (chip.Seated && _socketRects[i].Contains(mousePos))
                {
                    if (chip.CurrentOrientation != chip.TargetOrientation)
                    {
                        _rotateHintTimer = 0.65f;
                        ShowTransient(T("rte.ui.nav_comp.status_align", "ROTATE FIRST (Q/E)"), 0.90f);
                        _boardDirty = true;
                        Context.Audio.PlayDialTick();
                        return;
                    }

                    _solderingChip = i;
                    _currentTipOffset = mousePos - _socketRects[i].Center.ToVector2();
                    _tipOnSocket = true;
                    _lastTempZone = chip.TemperatureC > EutecticMaxC ? 2 : (chip.TemperatureC >= EutecticMinC ? 1 : 0);
                    _boardDirty = true;
                    return;
                }
            }
        }

        public override void OnMouseUp(MinigameMouseButton button, Vector2 mousePos, Rectangle canvasRect)
        {
            _lastCanvasRect = canvasRect;
            if (_isEnding || button != MinigameMouseButton.Left) return;

            if (_draggingChip >= 0)
            {
                UpdateLayout(canvasRect);
                int idx = _draggingChip;
                _draggingChip = -1;
                _wrongHoverIdx = -1;
                TrySnapChipToSocket(idx, mousePos);
            }

            if (_solderingChip >= 0)
            {
                int idx = _solderingChip;
                _solderingChip = -1;
                EvaluateSolderRelease(idx);
            }
        }

        public override void OnMouseScroll(int scrollDelta, Vector2 mousePos, Rectangle canvasRect)
        {
            _lastCanvasRect = canvasRect;
            if (_isEnding || scrollDelta == 0) return;
            RotateHoveredOrActiveChip(mousePos, canvasRect, scrollDelta > 0 ? 1 : -1);
        }

        public override void OnKeyDown(Keys key)
        {
            if (_isEnding) return;
            if (key == Keys.Q) RotateHoveredOrActiveChip(PlayerInput.MousePosition, _lastCanvasRect, -1);
            if (key == Keys.E || key == Keys.R) RotateHoveredOrActiveChip(PlayerInput.MousePosition, _lastCanvasRect, 1);
        }

        private void RotateHoveredOrActiveChip(Vector2 mousePos, Rectangle canvasRect, int dir)
        {
            int targetIdx = _draggingChip;
            if (targetIdx < 0)
            {
                if (canvasRect != Rectangle.Empty) UpdateLayout(canvasRect);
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
                if (_chips[targetIdx].CurrentOrientation == _chips[targetIdx].TargetOrientation)
                {
                    Context.Audio.PlayWireSnap();
                }
                else
                {
                    Context.Audio.PlayDialTick();
                }
                _boardDirty = true;
            }
        }

        private static bool IsFineMode()
        {
            KeyboardState ks = Keyboard.GetState();
            return ks.IsKeyDown(Keys.LeftShift) || ks.IsKeyDown(Keys.RightShift);
        }

        private float GetActiveTemperature()
        {
            if (_solderingChip >= 0) return _chips[_solderingChip].TemperatureC;
            return MathF.Max(_chips[0].TemperatureC, _chips[1].TemperatureC);
        }

        private void UpdateReadoutCaches()
        {
            float activeTemp = GetActiveTemperature();
            int tempInt = (int)MathF.Round(activeTemp);

            int stateCode;
            if (_isEnding) stateCode = _endIsSuccess ? 5 : 4;
            else if (_transientTimer > 0f) stateCode = 3;
            else if (activeTemp > EutecticMaxC) stateCode = 2;
            else if (activeTemp >= EutecticMinC) stateCode = 1;
            else stateCode = 0;

            if (tempInt == _lastTempInt && stateCode == _lastStateCode) return;

            _lastTempInt = tempInt;
            _lastStateCode = stateCode;
            _tempLeftText = $"{T("rte.ui.nav_comp.temp_lbl", "TEMP")}: {tempInt}°C";

            // Sem redundância no estado ocioso (o rodapé externo já mostra a faixa eutética).
            _gaugeAlertText = stateCode switch
            {
                5 => T("rte.ui.nav_comp.status_done", "JOINTS VERIFIED [OK]"),
                4 => T("rte.ui.nav_comp.status_fail", "BOARD DAMAGED"),
                3 => _transientMsg,
                2 => T("rte.ui.nav_comp.overheat_bar", "TOO HOT!"),
                1 => T("rte.ui.nav_comp.release_bar", "RELEASE NOW!"),
                _ => ""
            };

            StatusReadout = stateCode switch
            {
                5 => T("rte.ui.nav_comp.status_done", "JOINTS VERIFIED [OK]"),
                4 => T("rte.ui.nav_comp.status_fail", "BOARD DAMAGED"),
                3 => _transientMsg,
                2 => T("rte.ui.nav_comp.status_overheat", "OVERHEAT!"),
                1 => T("rte.ui.nav_comp.status_release", "EUTECTIC LOCK: RELEASE!"),
                _ => T("rte.ui.nav_comp.status", "EUTECTIC: 183-228°C")
            };
        }

        private void SpawnParticle(Vector2 boardLocalPos, Vector2 vel, float life, float size, byte kind)
        {
            ref Particle p = ref _particles[_particleCursor];
            if (!p.Active) _activeParticleCount++;
            p.Active = true;
            p.Pos = boardLocalPos;
            p.Vel = vel;
            p.Age = 0f;
            p.Life = life;
            p.Size = size;
            p.Kind = kind;
            _particleCursor = (_particleCursor + 1) % MaxParticles;
        }

        private void SpawnBurst(Vector2 boardLocalPos, int count, byte kind)
        {
            for (int i = 0; i < count; i++)
            {
                float a = (float)(Rng.NextDouble() * Math.PI * 2.0);
                float spd = 28f + (float)(Rng.NextDouble() * 52.0);
                SpawnParticle(
                    boardLocalPos,
                    new Vector2(MathF.Cos(a) * spd, MathF.Sin(a) * spd),
                    0.22f + (float)(Rng.NextDouble() * 0.24),
                    kind == 1 ? 2.4f : 2.0f,
                    kind);
            }
        }

        private void UpdateParticles(float dt)
        {
            if (_activeParticleCount <= 0) return;

            for (int i = 0; i < MaxParticles; i++)
            {
                ref Particle p = ref _particles[i];
                if (!p.Active) continue;

                p.Age += dt;
                if (p.Age >= p.Life)
                {
                    p.Active = false;
                    _activeParticleCount--;
                    continue;
                }

                p.Pos += p.Vel * dt;
                if (p.Kind == 0)
                {
                    p.Vel.X += MathF.Sin(_elapsed * 5f + i) * 10f * dt;
                    p.Vel *= 1f - 1.2f * dt;
                }
                else
                {
                    p.Vel *= 1f - 5.2f * dt;
                }
            }
        }

        public override void Draw(SpriteBatch sb, Rectangle canvasRect, Vector2 mousePos)
        {
            _lastCanvasRect = canvasRect;
            UpdateLayout(canvasRect);
            EnsureVanillaAssets();

            Vector2 shake = Vector2.Zero;
            if (_shakeTimer > 0f)
            {
                float k = _shakeTimer / 0.28f;
                shake = new Vector2(
                    MathF.Sin(_elapsed * 80f) * S(2.8f) * k,
                    MathF.Cos(_elapsed * 66f) * S(1.4f) * k);
            }

            int sxOff = (int)MathF.Round(shake.X);
            int syOff = (int)MathF.Round(shake.Y);

            // Flash sutil de erro sobre o fundo preto do próprio painel vanilla.
            if (_faultFlashTimer > 0f)
            {
                float fk = (_faultFlashTimer / 0.65f) * 0.14f;
                GUI.DrawRectangle(sb, canvasRect, VanBrick * fk, true);
            }

            // 1. Faixa superior limpa direta no fundo preto (sem vidas extras nem LEDs).
            DrawHeaderStrip(sb, sxOff, syOff);

            // 2. Área principal transparente (bandejas finas, barramentos, soquetes, chips, partículas e ferro).
            Rectangle drawInner = OffsetRect(_boardInner, sxOff, syOff);
            if (drawInner.Width >= MinTexSize && drawInner.Height >= MinTexSize)
            {
                DrawBoardTexture(sb, drawInner);
            }

            // 3. Rótulo único e plano abaixo de cada soquete.
            DrawSocketLabels(sb, sxOff, syOff);

            // 4. Rótulos centralizados dentro dos chips (U1 / U2) sempre sincronizados com a janela atual.
            float chipLabelScale = Math.Clamp(_slotSize / 72f, 0.52f, Math.Min(1.30f * Scale, _slotSize / 60f));
            for (int pass = 0; pass < 2; pass++)
            {
                for (int i = 0; i < 2; i++)
                {
                    bool isDragged = _draggingChip == i;
                    if ((pass == 0) == isDragged) continue;

                    ChipUnit chip = _chips[i];
                    Color cText = chip.Soldered
                        ? VanSage
                        : (chip.TemperatureC > EutecticMaxC ? VanBrick : VanTextCream);

                    Vector2 chipScreen = GetChipScreenPos(i);
                    DrawFlatCenteredText(
                        sb,
                        chip.ShortLabel,
                        new Vector2(chipScreen.X + sxOff, chipScreen.Y + syOff),
                        cText,
                        chipLabelScale);
                }
            }

            // 5. Medidor térmico usando a DeviceProgressBar vanilla (sem texto sobreposto).
            DrawThermalGauge(sb, sxOff, syOff);
        }

        private void DrawHeaderStrip(SpriteBatch sb, int sxOff, int syOff)
        {
            Rectangle hRect = OffsetRect(_headerRect, sxOff, syOff);
            float hintScale = Math.Clamp(0.66f * Scale, 0.54f * Scale, 0.78f * Scale);
            bool fineMode = _solderingChip >= 0 && IsFineMode();
            string hint = fineMode
                ? T("rte.ui.nav_comp.hint_fine", "FINE HEAT (SHIFT)  •  183-228°C")
                : T("rte.ui.nav_comp.hint", "SCROLL/Q-E: ROTATE  •  HOLD: SOLDER");

            MinigameRenderHelpers.DrawLeftText(
                sb,
                hint,
                new Vector2(hRect.X, hRect.Y + Math.Max(0, (hRect.Height - Si(14)) / 2)),
                fineMode ? VanSteelBlue : VanTextMuted,
                hintScale);

            // Linha divisória fina e discreta sob o cabeçalho.
            int sepY = _dividerY + syOff;
            Rectangle sepRect = new Rectangle(_contentX + sxOff, sepY, _contentW, 1);
            if (IsSpriteValid(_ui.HorizontalLine))
            {
                sb.Draw(_ui.HorizontalLine.Texture, new Rectangle(sepRect.X, sepRect.Y, sepRect.Width, 2), _ui.HorizontalLine.SourceRect, new Color(130, 138, 130, 82));
            }
            else
            {
                GUI.DrawRectangle(sb, sepRect, VanDividerFallback, true);
            }
        }

        private void DrawSocketLabels(SpriteBatch sb, int sxOff, int syOff)
        {
            float statusScale = Math.Clamp(0.64f * Scale, 0.52f * Scale, 0.76f * Scale);

            for (int i = 0; i < 2; i++)
            {
                ChipUnit chip = _chips[i];
                Rectangle lblRect = OffsetRect(_socketLabelRects[i], sxOff, syOff);

                string sText;
                Color sCol;

                if (chip.Soldered)
                {
                    sText = "OK";
                    sCol = VanSage;
                }
                else if ((_wrongSocketIdx == i && _wrongSocketFlashTimer > 0f) || _wrongHoverIdx == i)
                {
                    sText = $"NOT U{2 - i}";
                    sCol = VanBrick;
                }
                else if (chip.Seated)
                {
                    if (chip.CurrentOrientation == chip.TargetOrientation)
                    {
                        sText = _solderingChip == i
                            ? $"{(int)MathF.Round(chip.TemperatureC)}°C"
                            : T("rte.ui.nav_comp.lbl_ready", "READY");
                        sCol = chip.TemperatureC > EutecticMaxC ? VanBrick : VanSage;
                    }
                    else
                    {
                        sText = T("rte.ui.nav_comp.lbl_rotate", "ROTATE");
                        sCol = VanAmber;
                    }
                }
                else
                {
                    sText = chip.ShortLabel;
                    sCol = VanTextDim;
                }

                DrawFlatCenteredText(
                    sb,
                    sText,
                    new Vector2(lblRect.Center.X, lblRect.Center.Y),
                    sCol,
                    statusScale);
            }
        }

        private void DrawThermalGauge(SpriteBatch sb, int sxOff, int syOff)
        {
            Rectangle lblRect = OffsetRect(_gaugeLabelRect, sxOff, syOff);
            Rectangle trkRect = OffsetRect(_gaugeTrackRect, sxOff, syOff);
            Rectangle sclRect = OffsetRect(_gaugeScaleRect, sxOff, syOff);
            if (trkRect.Width <= 4 || trkRect.Height <= 4) return;

            float activeTemp = GetActiveTemperature();
            float activeNorm = Math.Clamp((activeTemp - AmbientTempC) / (GaugeMaxC - AmbientTempC), 0f, 1f);
            float minWinNorm = (EutecticMinC - AmbientTempC) / (GaugeMaxC - AmbientTempC);
            float maxWinNorm = (EutecticMaxC - AmbientTempC) / (GaugeMaxC - AmbientTempC);
            bool inEutectic = activeTemp >= EutecticMinC && activeTemp <= EutecticMaxC;
            bool overheated = activeTemp > EutecticMaxC;

            // Linha superior: temperatura atual à esquerda e alertas à direita (sem texto sobre a barra).
            float labelScale = Math.Clamp(0.70f * Scale, 0.58f * Scale, 0.80f * Scale);
            Color tempCol = overheated ? VanBrick : (inEutectic ? VanSage : VanTextCream);
            MinigameRenderHelpers.DrawLeftText(
                sb,
                _tempLeftText,
                new Vector2(lblRect.X, lblRect.Y + Math.Max(0, (lblRect.Height - Si(14)) / 2)),
                tempCol,
                labelScale);

            if (!string.IsNullOrEmpty(_gaugeAlertText))
            {
                Color alertCol = overheated || (_isEnding && !_endIsSuccess)
                    ? VanBrick
                    : (inEutectic || (_isEnding && _endIsSuccess) ? VanSage : VanAmber);

                DrawFlatCenteredText(
                    sb,
                    _gaugeAlertText,
                    new Vector2(lblRect.X + lblRect.Width * 0.68f, lblRect.Center.Y),
                    alertCol,
                    labelScale * 0.94f);
            }

            // Medidor térmico usando o estilo vanilla DeviceProgressBar.
            Color activeCol = overheated
                ? VanBrick
                : (inEutectic ? VanSage : VanSteelBlue);
            Color frameTint = overheated
                ? new Color(235, 185, 182, 255)
                : (inEutectic ? new Color(205, 228, 208, 255) : Color.White);

            DrawDeviceProgressBar(sb, trkRect, activeNorm, activeCol, frameTint, minWinNorm, maxWinNorm, overheated);

            // Escala limpa abaixo da barra, alinhada às zonas eutética e de risco.
            float scaleFont = Math.Clamp(0.60f * Scale, 0.50f * Scale, 0.70f * Scale);
            MinigameRenderHelpers.DrawLeftText(
                sb,
                "25°C",
                new Vector2(sclRect.X + Si(4), sclRect.Y + 1),
                VanTextDim,
                scaleFont);

            int winX0 = trkRect.X + (int)MathF.Round(trkRect.Width * minWinNorm);
            int winX1 = trkRect.X + (int)MathF.Round(trkRect.Width * maxWinNorm);
            DrawFlatCenteredText(
                sb,
                "183–228°C",
                new Vector2((winX0 + winX1) * 0.5f, sclRect.Center.Y),
                VanSage * 0.88f,
                scaleFont);

            DrawFlatCenteredText(
                sb,
                "290°C",
                new Vector2(sclRect.Right - Si(20), sclRect.Center.Y),
                VanBrick * 0.78f,
                scaleFont);
        }

        private void DrawDeviceProgressBar(
            SpriteBatch sb,
            Rectangle dest,
            float fillNorm,
            Color fillColor,
            Color frameTint,
            float minWinNorm,
            float maxWinNorm,
            bool overheated)
        {
            if (dest.Width <= 0 || dest.Height <= 0) return;

            if (_ui.ProgressBarFrame.IsValid && _ui.ProgressBarSlider.IsValid)
            {
                // Moldura nativa DeviceProgressBar (GUIFrame).
                DrawSlice(sb, _ui.ProgressBarFrame, dest, frameTint, 1f);

                // Zonas de referência sutis usando o próprio Slider vanilla.
                DrawSliceRange(sb, _ui.ProgressBarSlider, dest, minWinNorm, maxWinNorm, VanSage * 0.30f, 1f);
                DrawSliceRange(sb, _ui.ProgressBarSlider, dest, maxWinNorm, 1f, VanBrick * 0.24f, 1f);

                // Preenchimento ativo recortado horizontalmente até fillNorm.
                float clamped = Math.Clamp(fillNorm, 0f, 1f);
                if (clamped > 0.004f)
                {
                    DrawSliceRange(sb, _ui.ProgressBarSlider, dest, 0f, clamped, fillColor, 1f);
                }

                // Marcadores finos nas fronteiras eutéticas (183°C / 228°C).
                int padY = Math.Max(3, (int)MathF.Round(dest.Height * 0.19f));
                int markH = Math.Max(2, dest.Height - padY * 2);
                int markW = Math.Max(2, Si(2));

                int xMin = dest.X + (int)MathF.Round(dest.Width * minWinNorm);
                int xMax = dest.X + (int)MathF.Round(dest.Width * maxWinNorm);
                GUI.DrawRectangle(sb, new Rectangle(xMin - markW / 2, dest.Y + padY, markW, markH), VanSage * 0.90f, true);
                GUI.DrawRectangle(sb, new Rectangle(xMax - markW / 2, dest.Y + padY, markW, markH), VanSage * 0.90f, true);

                // Ponteiro fino na borda atual para facilitar leitura no aquecimento rápido.
                if (clamped > 0.01f)
                {
                    int curX = dest.X + (int)MathF.Round(dest.Width * clamped);
                    int pipW = Math.Max(2, Si(2));
                    GUI.DrawRectangle(
                        sb,
                        new Rectangle(Math.Clamp(curX - pipW / 2, dest.X + 2, dest.Right - pipW - 2), dest.Y + padY - 1, pipW, markH + 2),
                        overheated ? VanBrick : GaugePipMetal,
                        true);
                }
                return;
            }

            // Fallback simples caso o estilo vanilla não esteja carregado.
            GUI.DrawRectangle(sb, dest, GaugeGrooveBg, true);
            GUI.DrawRectangle(sb, new Rectangle(dest.X, dest.Y, dest.Width, 1), GaugeBevelHi, true);
            GUI.DrawRectangle(sb, new Rectangle(dest.X, dest.Bottom - 1, dest.Width, 1), GaugeBevelLo, true);
            int innerW = (int)MathF.Round((dest.Width - 4) * Math.Clamp(fillNorm, 0f, 1f));
            if (innerW > 0 && dest.Height > 4)
            {
                GUI.DrawRectangle(sb, new Rectangle(dest.X + 2, dest.Y + 2, innerW, dest.Height - 4), fillColor, true);
            }
        }

        private static void DrawSlice(SpriteBatch sb, VanillaSlice slice, Rectangle dest, Color color, float maxBorderScale)
        {
            DrawSliceRange(sb, slice, dest, 0f, 1f, color, maxBorderScale);
        }

        private static void DrawSliceRange(
            SpriteBatch sb,
            VanillaSlice slice,
            Rectangle dest,
            float startNorm,
            float endNorm,
            Color color,
            float maxBorderScale)
        {
            if (!slice.IsValid || dest.Width <= 0 || dest.Height <= 0) return;

            float sN = Math.Clamp(startNorm, 0f, 1f);
            float eN = Math.Clamp(endNorm, 0f, 1f);
            if (eN <= sN) return;

            int clipLeft = dest.X + (int)MathF.Floor(dest.Width * sN);
            int clipRight = dest.X + (int)MathF.Ceiling(dest.Width * eN);
            clipLeft = Math.Clamp(clipLeft, dest.X, dest.Right);
            clipRight = Math.Clamp(clipRight, dest.X, dest.Right);
            if (clipRight <= clipLeft) return;

            float fitX = dest.Width / MathF.Max(1f, slice.Left + slice.Right);
            float fitY = dest.Height / MathF.Max(1f, slice.Top + slice.Bottom);
            float fitH = dest.Height / MathF.Max(1f, slice.Source.Height);
            float borderScale = MathF.Min(maxBorderScale, MathF.Min(fitH, MathF.Min(fitX, fitY)));
            borderScale = MathF.Max(0f, borderScale);

            int dL = (int)MathF.Round(slice.Left * borderScale);
            int dR = (int)MathF.Round(slice.Right * borderScale);
            int dT = (int)MathF.Round(slice.Top * borderScale);
            int dB = (int)MathF.Round(slice.Bottom * borderScale);

            if (dL + dR > dest.Width)
            {
                dL = dest.Width / 2;
                dR = dest.Width - dL;
            }
            if (dT + dB > dest.Height)
            {
                dT = dest.Height / 2;
                dB = dest.Height - dT;
            }

            int dMidW = dest.Width - dL - dR;
            int dMidH = dest.Height - dT - dB;

            int sMidW = slice.Source.Width - slice.Left - slice.Right;
            int sMidH = slice.Source.Height - slice.Top - slice.Bottom;

            int sx0 = slice.Source.X;
            int sx1 = sx0 + slice.Left;
            int sx2 = sx1 + sMidW;
            int sy0 = slice.Source.Y;
            int sy1 = sy0 + slice.Top;
            int sy2 = sy1 + sMidH;

            int dx0 = dest.X;
            int dx1 = dx0 + dL;
            int dx2 = dx1 + dMidW;
            int dy0 = dest.Y;
            int dy1 = dy0 + dT;
            int dy2 = dy1 + dMidH;

            // Linha superior.
            DrawClippedQuad(sb, slice.Texture, new Rectangle(dx0, dy0, dL, dT), new Rectangle(sx0, sy0, slice.Left, slice.Top), clipLeft, clipRight, color);
            DrawClippedQuad(sb, slice.Texture, new Rectangle(dx1, dy0, dMidW, dT), new Rectangle(sx1, sy0, sMidW, slice.Top), clipLeft, clipRight, color);
            DrawClippedQuad(sb, slice.Texture, new Rectangle(dx2, dy0, dR, dT), new Rectangle(sx2, sy0, slice.Right, slice.Top), clipLeft, clipRight, color);

            // Linha central.
            DrawClippedQuad(sb, slice.Texture, new Rectangle(dx0, dy1, dL, dMidH), new Rectangle(sx0, sy1, slice.Left, sMidH), clipLeft, clipRight, color);
            DrawClippedQuad(sb, slice.Texture, new Rectangle(dx1, dy1, dMidW, dMidH), new Rectangle(sx1, sy1, sMidW, sMidH), clipLeft, clipRight, color);
            DrawClippedQuad(sb, slice.Texture, new Rectangle(dx2, dy1, dR, dMidH), new Rectangle(sx2, sy1, slice.Right, sMidH), clipLeft, clipRight, color);

            // Linha inferior.
            DrawClippedQuad(sb, slice.Texture, new Rectangle(dx0, dy2, dL, dB), new Rectangle(sx0, sy2, slice.Left, slice.Bottom), clipLeft, clipRight, color);
            DrawClippedQuad(sb, slice.Texture, new Rectangle(dx1, dy2, dMidW, dB), new Rectangle(sx1, sy2, sMidW, slice.Bottom), clipLeft, clipRight, color);
            DrawClippedQuad(sb, slice.Texture, new Rectangle(dx2, dy2, dR, dB), new Rectangle(sx2, sy2, slice.Right, slice.Bottom), clipLeft, clipRight, color);
        }

        private static void DrawClippedQuad(
            SpriteBatch sb,
            Texture2D tex,
            Rectangle dst,
            Rectangle src,
            int clipLeft,
            int clipRight,
            Color color)
        {
            if (dst.Width <= 0 || dst.Height <= 0 || src.Width <= 0 || src.Height <= 0) return;

            int qLeft = Math.Max(dst.X, clipLeft);
            int qRight = Math.Min(dst.Right, clipRight);
            int qw = qRight - qLeft;
            if (qw <= 0) return;

            if (qLeft == dst.X && qRight == dst.Right)
            {
                sb.Draw(tex, dst, src, color);
                return;
            }

            float u0 = (qLeft - dst.X) / (float)dst.Width;
            float u1 = (qRight - dst.X) / (float)dst.Width;
            int sx = src.X + (int)MathF.Floor(src.Width * u0);
            int sw = Math.Max(1, (int)MathF.Ceiling(src.Width * (u1 - u0)));
            if (sx + sw > src.Right) sw = src.Right - sx;
            if (sw <= 0) return;

            sb.Draw(tex, new Rectangle(qLeft, dst.Y, qw, dst.Height), new Rectangle(sx, src.Y, sw, src.Height), color);
        }

        private static bool IsSpriteValid(Sprite sprite)
            => sprite?.Texture != null && !sprite.Texture.IsDisposed && sprite.SourceRect.Width > 0 && sprite.SourceRect.Height > 0;

        private static Sprite TryGetStyleSprite(
            GUIComponentStyle style,
            GUIComponent.ComponentState state = GUIComponent.ComponentState.None)
        {
            if (style == null) return null;

            if (style.Sprites != null
                && style.Sprites.TryGetValue(state, out var list)
                && list != null
                && list.Count > 0)
            {
                Sprite stateSprite = UnwrapSprite(list[0]);
                if (stateSprite != null) return stateSprite;
            }

            return UnwrapSprite(style.GetDefaultSprite());
        }

        private static Sprite UnwrapSprite(object candidate)
        {
            if (candidate is Sprite direct) return direct;
            if (candidate is UISprite uiSprite) return uiSprite.Sprite;
            return null;
        }

        private static void EnsureVanillaAssets()
        {
            if (_uiLoaded && _ui.IsAlive) return;
            _ui = VanillaUiAssets.Load();
            _uiLoaded = true;
        }

        private static Rectangle OffsetRect(Rectangle rect, int dx, int dy)
            => new Rectangle(rect.X + dx, rect.Y + dy, rect.Width, rect.Height);

        private static void DrawFlatCenteredText(SpriteBatch sb, string text, Vector2 center, Color color, float scale)
        {
            Vector2 snapped = new Vector2((int)MathF.Round(center.X), (int)MathF.Round(center.Y));
            DrawCrispCenteredText(sb, text, snapped, color, scale);
        }

        private void DrawBoardTexture(SpriteBatch sb, Rectangle destRect)
        {
            GraphicsDevice gd = sb.GraphicsDevice;
            if (gd == null || gd.IsDisposed) return;

            int texW = Math.Clamp(_boardInner.Width, MinTexSize, MaxTexWidth);
            int texH = Math.Clamp(_boardInner.Height, MinTexSize, MaxTexHeight);

            bool recreated = EnsureBoardTextures(gd, texW, texH);

            int flags = (_chips[0].Seated ? 1 : 0)
                | (_chips[1].Seated ? 2 : 0)
                | (_chips[0].Soldered ? 4 : 0)
                | (_chips[1].Soldered ? 8 : 0)
                | (_draggingChip >= 0 ? 16 : 0)
                | (_solderingChip >= 0 ? 32 : 0)
                | (_wrongSocketFlashTimer > 0f ? 64 : 0)
                | (_tipOnSocket ? 256 : 0)
                | (_rotateHintTimer > 0f ? 512 : 0)
                | (_isEnding ? 1024 : 0);

            int hoverHash = (_hoveredChip + 2) * 100 + (_wrongHoverIdx + 2) * 10 + (_draggingChip + 2);
            bool animated = _activeParticleCount > 0
                || _draggingChip >= 0
                || _solderingChip >= 0
                || _wrongSocketFlashTimer > 0f
                || _rotateHintTimer > 0f
                || _chips[0].FlashTimer > 0f
                || _chips[1].FlashTimer > 0f
                || _isEnding
                || (_chips[0].Seated && !_chips[0].Soldered && _chips[0].CurrentOrientation != _chips[0].TargetOrientation)
                || (_chips[1].Seated && !_chips[1].Soldered && _chips[1].CurrentOrientation != _chips[1].TargetOrientation);

            bool needsRedraw = recreated
                || _boardDirty
                || _boardInner.Width != _lastRenderBoardW
                || _boardInner.Height != _lastRenderBoardH
                || _slotSize != _lastRenderSlotSize
                || flags != _lastRenderFlags
                || hoverHash != _lastRenderHoverHash
                || _chips[0].TargetOrientation != _lastRenderTargetRot0
                || _chips[1].TargetOrientation != _lastRenderTargetRot1
                || MathF.Abs(_chips[0].TemperatureC - _lastRenderTemp0) > 0.25f
                || MathF.Abs(_chips[1].TemperatureC - _lastRenderTemp1) > 0.25f
                || MathF.Abs(_chips[0].WetProgress - _lastRenderWet0) > 0.005f
                || MathF.Abs(_chips[1].WetProgress - _lastRenderWet1) > 0.005f
                || MathF.Abs(_chips[0].VisualAngleRad - _lastRenderAngle0) > 0.004f
                || MathF.Abs(_chips[1].VisualAngleRad - _lastRenderAngle1) > 0.004f
                || Vector2.DistanceSquared(_chips[0].LocalOffset, _lastRenderOffset0) > 0.08f
                || Vector2.DistanceSquared(_chips[1].LocalOffset, _lastRenderOffset1) > 0.08f
                || (_solderingChip >= 0 && Vector2.DistanceSquared(_currentTipOffset, _lastRenderTipOffset) > 0.08f)
                || (animated && MathF.Abs(_elapsed - _lastRenderAnimTime) >= 0.016f);

            if (needsRedraw)
            {
                _boardBufIndex ^= 1;
                RasterizeBoardFrame(texW, texH);
                _boardTextures[_boardBufIndex].SetData(_boardPixels);

                _boardDirty = false;
                _lastRenderBoardW = _boardInner.Width;
                _lastRenderBoardH = _boardInner.Height;
                _lastRenderSlotSize = _slotSize;
                _lastRenderFlags = flags;
                _lastRenderHoverHash = hoverHash;
                _lastRenderTargetRot0 = _chips[0].TargetOrientation;
                _lastRenderTargetRot1 = _chips[1].TargetOrientation;
                _lastRenderTemp0 = _chips[0].TemperatureC;
                _lastRenderTemp1 = _chips[1].TemperatureC;
                _lastRenderWet0 = _chips[0].WetProgress;
                _lastRenderWet1 = _chips[1].WetProgress;
                _lastRenderAngle0 = _chips[0].VisualAngleRad;
                _lastRenderAngle1 = _chips[1].VisualAngleRad;
                _lastRenderOffset0 = _chips[0].LocalOffset;
                _lastRenderOffset1 = _chips[1].LocalOffset;
                _lastRenderTipOffset = _currentTipOffset;
                _lastRenderAnimTime = _elapsed;
            }

            sb.Draw(_boardTextures[_boardBufIndex], destRect, Color.White);
        }

        private static bool EnsureBoardTextures(GraphicsDevice gd, int texW, int texH)
        {
            if (_boardDevice == gd
                && _boardTexW == texW
                && _boardTexH == texH
                && _boardTextures[0] != null && !_boardTextures[0].IsDisposed
                && _boardTextures[1] != null && !_boardTextures[1].IsDisposed)
            {
                return false;
            }

            if (_boardTextures[0] != null && !_boardTextures[0].IsDisposed) _boardTextures[0].Dispose();
            if (_boardTextures[1] != null && !_boardTextures[1].IsDisposed) _boardTextures[1].Dispose();

            _boardDevice = gd;
            _boardTexW = texW;
            _boardTexH = texH;
            _boardTextures[0] = new Texture2D(gd, texW, texH, false, SurfaceFormat.Color);
            _boardTextures[1] = new Texture2D(gd, texW, texH, false, SurfaceFormat.Color);
            _boardPixels = new Color[texW * texH];
            _boardBufIndex = 0;
            return true;
        }

        private void RasterizeBoardFrame(int w, int h)
        {
            float sx = w / MathF.Max(1f, _boardInner.Width);
            float sy = h / MathF.Max(1f, _boardInner.Height);
            float sAvg = 0.5f * (sx + sy);

            Vector2[] trayC = new Vector2[2];
            Vector2[] sockC = new Vector2[2];
            Vector2[] chipC = new Vector2[2];
            float[] chipCos = new float[2];
            float[] chipSin = new float[2];
            float[] chipLift = new float[2];
            float[] busStartX = new float[2];
            float[] busEndX = new float[2];
            Vector2[] badgeC = new Vector2[2];
            int[] turnDir = new int[2];

            float halfSlot = _slotSize * 0.5f * sAvg;
            float sockHalf = halfSlot + 2.5f * sAvg;
            float bodyHalf = halfSlot * 0.65f;
            float pinOuter = halfSlot * 0.92f;
            float pinPitch = (bodyHalf * 1.52f) / 3f; // 4 terminais largos por lado
            float pinHalfW = Math.Clamp(pinPitch * 0.24f, 1.1f, 6.0f * sAvg);
            float padInner = bodyHalf * 0.94f;
            float padOuter = halfSlot * 0.97f;
            float keyHalfW = halfSlot * 0.64f;
            float badgeR = Math.Clamp(halfSlot * 0.36f, 9.5f * sAvg, 16.5f * sAvg);

            // Geometria do ícone de rotação (arco 259° com ponta triangular sólida).
            float rotArcR = badgeR * 0.48f;
            float rotStrokeHW = MathF.Max(0.85f * sAvg, badgeR * 0.085f);
            const float rotHalfGap = 0.88f;
            float rotSinGap = MathF.Sin(rotHalfGap);
            float rotCosGap = MathF.Cos(rotHalfGap);
            Vector2 rotArcEnd = new Vector2(rotArcR * rotCosGap, -rotArcR * rotSinGap);
            Vector2 rotTan = new Vector2(rotSinGap, rotCosGap);
            Vector2 rotNrm = new Vector2(rotCosGap, -rotSinGap);
            Vector2 rotBaseC = rotArcEnd - rotTan * (badgeR * 0.06f);
            Vector2 rotTriTip = rotBaseC + rotTan * (badgeR * 0.36f) - rotNrm * (badgeR * 0.05f);
            Vector2 rotTriA = rotBaseC + rotNrm * (badgeR * 0.24f);
            Vector2 rotTriB = rotBaseC - rotNrm * (badgeR * 0.24f);

            bool[] showGhost = new bool[2];
            float previewDist = GetSnapDistance() * 1.45f;

            for (int i = 0; i < 2; i++)
            {
                Vector2 trayLocal = GetTrayBoardLocalCenter(i);
                Vector2 sockLocal = GetSocketBoardLocalCenter(i);
                Vector2 chipLocal = GetChipBoardLocalPos(i);

                trayC[i] = LocalToTex(trayLocal, sx, sy);
                sockC[i] = LocalToTex(sockLocal, sx, sy);
                chipC[i] = LocalToTex(chipLocal, sx, sy);
                chipCos[i] = MathF.Cos(_chips[i].VisualAngleRad);
                chipSin[i] = MathF.Sin(_chips[i].VisualAngleRad);
                chipLift[i] = _draggingChip == i ? 1f : 0f;

                busStartX[i] = trayC[i].X + sockHalf + 7f * sAvg;
                busEndX[i] = sockC[i].X - sockHalf - 7f * sAvg;
                badgeC[i] = new Vector2(0.5f * (busStartX[i] + busEndX[i]), trayC[i].Y);

                int diff = (_chips[i].TargetOrientation - _chips[i].CurrentOrientation + 4) % 4;
                turnDir[i] = diff == 3 ? -1 : 1;

                showGhost[i] = _draggingChip == i && Vector2.Distance(chipLocal, sockLocal) <= previewDist;
            }

            Vector2 tipTex = _solderingChip >= 0
                ? LocalToTex(GetSocketBoardLocalCenter(_solderingChip) + _currentTipOffset, sx, sy)
                : Vector2.Zero;
            float pulse = 0.58f + 0.42f * MathF.Sin(_elapsed * 6.5f);
            float chevronFlow = (_elapsed * 1.4f) % 1f;

            int chipBack = _draggingChip == 0 ? 1 : 0;
            int chipFront = 1 - chipBack;
            float chipBoxLimit = halfSlot + 16f * sAvg;

            for (int py = 0; py < h; py++)
            {
                float y = py + 0.5f;
                int rowOffset = py * w;

                for (int px = 0; px < w; px++)
                {
                    float x = px + 0.5f;

                    // Base 100% transparente para fundir com o fundo preto vanilla da janela hospedeira.
                    float pr = 0f;
                    float pg = 0f;
                    float pb = 0f;
                    float pa = 0f;

                    // 1. Trilha fina entre bandeja e soquete + badge circular discreto.
                    for (int i = 0; i < 2; i++)
                    {
                        float by = trayC[i].Y;
                        if (MathF.Abs(y - by) <= badgeR + 2.5f && x >= busStartX[i] - 2f && x <= busEndX[i] + 2f)
                        {
                            ChipUnit chip = _chips[i];
                            bool draggingThis = _draggingChip == i;
                            bool busActive = chip.Soldered || draggingThis;

                            if (MathF.Abs(y - by) <= 2.8f * sAvg && x >= busStartX[i] && x <= busEndX[i])
                            {
                                float lineCov = Smooth(1.8f * sAvg, 0.55f * sAvg, MathF.Abs(y - by));
                                Vector3 bCol = chip.Soldered ? SdfSage : (draggingThis ? SdfSteelBlue : SdfBusIdle);
                                BlendOver(ref pr, ref pg, ref pb, ref pa, bCol.X, bCol.Y, bCol.Z, lineCov * (busActive ? 0.72f : 0.65f));

                                if (draggingThis)
                                {
                                    float span = MathF.Max(1f, busEndX[i] - busStartX[i]);
                                    float tPos = (x - busStartX[i]) / span;
                                    float u = (tPos - chevronFlow + 2f) % 0.5f;
                                    float dCh = MathF.Abs(u * span * 0.5f - MathF.Abs(y - by) * 0.75f);
                                    if (dCh < 2.2f * sAvg)
                                    {
                                        BlendOver(ref pr, ref pg, ref pb, ref pa, 200f, 214f, 216f, Smooth(1.6f * sAvg, 0.35f, dCh) * 0.78f);
                                    }
                                }
                            }

                            float bdx = x - badgeC[i].X;
                            float bdy = y - badgeC[i].Y;
                            float bd = MathF.Sqrt(bdx * bdx + bdy * bdy);
                            if (bd <= badgeR + 1.5f)
                            {
                                DrawBusBadgePixel(
                                    ref pr, ref pg, ref pb, ref pa,
                                    chip, bdx, bdy, bd, badgeR,
                                    rotArcR, rotStrokeHW, rotSinGap, rotCosGap,
                                    rotTriTip, rotTriA, rotTriB,
                                    draggingThis, turnDir[i], pulse, sAvg);
                            }
                        }
                    }

                    // 2. Bandeja minimalista: contorno fino de 1px no padrão vanilla.
                    for (int i = 0; i < 2; i++)
                    {
                        float ldx = x - trayC[i].X;
                        float ldy = y - trayC[i].Y;
                        if (MathF.Abs(ldx) <= sockHalf + 2.5f && MathF.Abs(ldy) <= sockHalf + 2.5f)
                        {
                            bool hov = _hoveredChip == i && !_chips[i].Seated;
                            float bd = BoxSdf(ldx, ldy, sockHalf, sockHalf, 1.5f * sAvg);
                            float borderCov = Smooth(1.1f * sAvg, 0.22f * sAvg, MathF.Abs(bd));
                            Vector3 edgeCol = hov ? SdfSteelBlue : SdfTrayEdge;
                            BlendOver(ref pr, ref pg, ref pb, ref pa, edgeCol.X, edgeCol.Y, edgeCol.Z, borderCov * (hov ? 0.90f : 0.72f));
                        }
                    }

                    // 3. Soquetes dessaturados com 16 pads + barra-chave do Pino 1 + prévia fantasma.
                    for (int i = 0; i < 2; i++)
                    {
                        float ldx = x - sockC[i].X;
                        float ldy = y - sockC[i].Y;
                        if (MathF.Abs(ldx) <= sockHalf + 11f * sAvg && MathF.Abs(ldy) <= sockHalf + 11f * sAvg)
                        {
                            DrawSocketPixel(
                                ref pr, ref pg, ref pb, ref pa,
                                i, ldx, ldy, sockHalf, bodyHalf,
                                padInner, padOuter, pinPitch, pinHalfW, keyHalfW,
                                showGhost[i], pulse, sAvg);
                        }
                    }

                    // 4. Chips esculpidos (geometria original preservada e escalada).
                    for (int pass = 0; pass < 2; pass++)
                    {
                        int ci = pass == 0 ? chipBack : chipFront;
                        float cdx = x - chipC[ci].X;
                        float cdy = y - chipC[ci].Y;
                        if (MathF.Abs(cdx) <= chipBoxLimit && MathF.Abs(cdy) <= chipBoxLimit)
                        {
                            DrawChipPixel(
                                ref pr, ref pg, ref pb, ref pa,
                                ci, cdx, cdy, chipCos[ci], chipSin[ci], chipLift[ci],
                                bodyHalf, pinOuter, pinPitch, pinHalfW, sAvg);
                        }
                    }

                    // 5. Partículas discretas (pouca fumaça translúcida + faíscas limpas).
                    if (_activeParticleCount > 0)
                    {
                        for (int pi = 0; pi < MaxParticles; pi++)
                        {
                            ref Particle p = ref _particles[pi];
                            if (!p.Active) continue;
                            float prRad = p.Size * sAvg * (p.Kind == 0 ? (1f + p.Age * 1.8f) : 1f);
                            float pdx = x - p.Pos.X * sx;
                            float pdy = y - p.Pos.Y * sy;
                            if (MathF.Abs(pdx) > prRad * 1.4f || MathF.Abs(pdy) > prRad * 1.4f) continue;

                            float dist = MathF.Sqrt(pdx * pdx + pdy * pdy);
                            float fade = 1f - p.Age / p.Life;
                            if (p.Kind == 0)
                            {
                                float cov = MathF.Exp(-(dist * dist) / MathF.Max(0.8f, prRad * prRad * 0.42f)) * fade * 0.20f;
                                BlendOver(ref pr, ref pg, ref pb, ref pa, 180f, 186f, 182f, cov);
                            }
                            else
                            {
                                float cov = Smooth(prRad, 0.1f, dist) * fade;
                                Vector3 sCol = p.Kind == 2 ? SdfSage : SdfBrick;
                                BlendOver(
                                    ref pr, ref pg, ref pb, ref pa,
                                    MathF.Min(255f, sCol.X + 24f),
                                    MathF.Min(255f, sCol.Y + 24f),
                                    MathF.Min(255f, sCol.Z + 18f),
                                    cov * 0.90f);
                            }
                        }
                    }

                    // 6. Ferro de solda proporcional aos chips maiores.
                    if (_solderingChip >= 0)
                    {
                        float tdx = x - tipTex.X;
                        float tdy = y - tipTex.Y;
                        if (tdx > -12f * sAvg && tdx < 34f * sAvg && tdy > -40f * sAvg && tdy < 12f * sAvg)
                        {
                            float dTip = MathF.Sqrt(tdx * tdx + tdy * tdy);
                            float activeT = _chips[_solderingChip].TemperatureC;
                            Vector3 glowCol = activeT > EutecticMaxC
                                ? SdfBrick
                                : (activeT >= EutecticMinC ? SdfSage : SdfAmber);

                            if (_tipOnSocket && dTip < 11f * sAvg)
                            {
                                BlendOver(ref pr, ref pg, ref pb, ref pa, glowCol.X, glowCol.Y, glowCol.Z, MathF.Exp(-dTip * (0.26f / sAvg)) * 0.24f);
                            }

                            Vector2 handleEnd = new Vector2(24f * sAvg, -28f * sAvg);
                            float shaftD = DistToSegment(tdx, tdy, 0f, 0f, handleEnd.X, handleEnd.Y);
                            float tProj = Math.Clamp((tdx * handleEnd.X + tdy * handleEnd.Y) / handleEnd.LengthSquared(), 0f, 1f);
                            float width = MathHelper.Lerp(1.2f, 3.8f, tProj) * sAvg;
                            if (shaftD < width + 0.8f)
                            {
                                float cov = Smooth(width + 0.6f, width - 0.45f, shaftD);
                                Vector3 ironCol = tProj > 0.55f
                                    ? new Vector3(48f, 52f, 50f)
                                    : Vector3.Lerp(glowCol, LeadIdle, MathF.Min(1f, tProj * 1.9f));
                                BlendOver(ref pr, ref pg, ref pb, ref pa, ironCol.X, ironCol.Y, ironCol.Z, cov * 0.94f);
                            }

                            if (dTip < 2.5f * sAvg)
                            {
                                BlendOver(ref pr, ref pg, ref pb, ref pa, 232f, 236f, 230f, Smooth(1.9f * sAvg, 0.5f * sAvg, dTip) * 0.90f);
                            }
                        }
                    }

                    _boardPixels[rowOffset + px] = new Color(
                        (byte)Math.Clamp(pr, 0f, 255f),
                        (byte)Math.Clamp(pg, 0f, 255f),
                        (byte)Math.Clamp(pb, 0f, 255f),
                        (byte)Math.Clamp(pa * 255f, 0f, 255f));
                }
            }
        }

        private void DrawBusBadgePixel(
            ref float pr,
            ref float pg,
            ref float pb,
            ref float pa,
            ChipUnit chip,
            float bdx,
            float bdy,
            float bd,
            float badgeR,
            float rotArcR,
            float rotStrokeHW,
            float rotSinGap,
            float rotCosGap,
            Vector2 rotTriTip,
            Vector2 rotTriA,
            Vector2 rotTriB,
            bool draggingThis,
            int turnDir,
            float pulse,
            float sAvg)
        {
            bool aligned = chip.CurrentOrientation == chip.TargetOrientation;
            bool needRotate = chip.Seated && !chip.Soldered && !aligned;

            Vector3 rimCol;
            if (chip.Soldered || (chip.Seated && aligned)) rimCol = SdfSage;
            else if (needRotate) rimCol = SdfAmber;
            else if (draggingThis) rimCol = SdfSteelBlue;
            else rimCol = SdfSteelEdge * 0.72f;

            float bgCov = Smooth(badgeR + 0.55f, badgeR - 0.55f, bd);
            if (bgCov > 0f)
            {
                BlendOver(ref pr, ref pg, ref pb, ref pa, SdfRecess.X, SdfRecess.Y, SdfRecess.Z, bgCov * 0.96f);
            }

            float rimAlpha = needRotate && _rotateHintTimer > 0f ? 0.95f : (needRotate ? 0.60f + 0.32f * pulse : 0.78f);
            float rimCov = Smooth(1.15f * sAvg, 0.25f * sAvg, MathF.Abs(bd - badgeR));
            BlendOver(ref pr, ref pg, ref pb, ref pa, rimCol.X, rimCol.Y, rimCol.Z, rimCov * rimAlpha);

            if (chip.Soldered)
            {
                float cr = badgeR * 0.80f;
                float d1 = DistToSegment(bdx, bdy, -0.42f * cr, 0.04f * cr, -0.10f * cr, 0.38f * cr);
                float d2 = DistToSegment(bdx, bdy, -0.10f * cr, 0.38f * cr, 0.44f * cr, -0.32f * cr);
                float dc = MathF.Min(d1, d2);
                BlendOver(ref pr, ref pg, ref pb, ref pa, SdfSage.X, SdfSage.Y, SdfSage.Z, Smooth(1.55f * sAvg, 0.45f * sAvg, dc) * 0.95f);
            }
            else if (needRotate)
            {
                // Espelha verticalmente para obter ↻ (CW) ou ↺ (CCW) a partir do mesmo SDF simétrico.
                float u = bdx;
                float v = turnDir > 0 ? bdy : -bdy;

                // Arco exato com extremidade traseira arredondada (sdArc).
                float qx = MathF.Abs(v);
                float qy = -u;
                float dArc;
                if (qy * rotSinGap > qx * (-rotCosGap))
                {
                    dArc = MathF.Abs(bd - rotArcR) - rotStrokeHW;
                }
                else
                {
                    float ex = qx - rotArcR * rotSinGap;
                    float ey = qy + rotArcR * rotCosGap;
                    dArc = MathF.Sqrt(ex * ex + ey * ey) - rotStrokeHW;
                }

                // Ponta de seta triangular sólida perfeitamente alinhada à tangente do arco.
                float dHead = TriangleSdf(u, v, rotTriTip, rotTriA, rotTriB);
                float dIcon = MathF.Min(dArc, dHead);

                BlendOver(ref pr, ref pg, ref pb, ref pa, SdfAmber.X, SdfAmber.Y, SdfAmber.Z, Smooth(0.65f, -0.45f, dIcon) * 0.95f);
            }
            else if (chip.Seated && aligned)
            {
                float dotR = badgeR * 0.28f;
                BlendOver(ref pr, ref pg, ref pb, ref pa, SdfSage.X, SdfSage.Y, SdfSage.Z, Smooth(dotR + 0.55f, dotR - 0.55f, bd) * 0.92f);
            }
            else
            {
                float cw = badgeR * 0.22f;
                float ch = badgeR * 0.36f;
                float d1 = DistToSegment(bdx, bdy, -cw * 0.6f, -ch, cw, 0f);
                float d2 = DistToSegment(bdx, bdy, cw, 0f, -cw * 0.6f, ch);
                Vector3 chCol = draggingThis ? SdfSteelBlue : SdfSteelEdge;
                BlendOver(ref pr, ref pg, ref pb, ref pa, chCol.X, chCol.Y, chCol.Z, Smooth(1.35f * sAvg, 0.38f * sAvg, MathF.Min(d1, d2)) * 0.78f);
            }
        }

        private void DrawSocketPixel(
            ref float pr,
            ref float pg,
            ref float pb,
            ref float pa,
            int idx,
            float dx,
            float dy,
            float sockHalf,
            float bodyHalf,
            float padInner,
            float padOuter,
            float pinPitch,
            float pinHalfW,
            float keyHalfW,
            bool showGhost,
            float pulse,
            float sAvg)
        {
            ChipUnit chip = _chips[idx];
            bool aligned = chip.CurrentOrientation == chip.TargetOrientation;
            bool wrongState = _wrongHoverIdx == idx || (_wrongSocketIdx == idx && _wrongSocketFlashTimer > 0f);
            bool draggingThis = _draggingChip == idx;

            float bd = BoxSdf(dx, dy, sockHalf, sockHalf, 2.4f * sAvg);
            float inCov = Smooth(0.6f, -0.6f, bd);
            if (inCov > 0f)
            {
                BlendOver(ref pr, ref pg, ref pb, ref pa, SdfRecess.X, SdfRecess.Y, SdfRecess.Z, inCov * 0.85f);
            }

            // 16 pads em latão envelhecido (4 por lado) que derretem para estanho conforme aquece.
            float absX = MathF.Abs(dx);
            float absY = MathF.Abs(dy);
            float wet = chip.Soldered ? 1f : chip.WetProgress;
            Vector3 padCol = Vector3.Lerp(PadBrass, LeadMolten, wet);
            float padHW = pinHalfW * 1.16f;

            float padCov = 0f;
            if (absX >= padInner - 0.5f && absX <= padOuter + 0.5f && absY <= bodyHalf * 0.92f)
            {
                float k = Math.Clamp(MathF.Floor(dy / pinPitch) + 0.5f, -1.5f, 1.5f);
                padCov = Smooth(padHW + 0.5f, padHW - 0.3f, MathF.Abs(dy - k * pinPitch))
                    * Smooth(padOuter + 0.4f, padOuter - 0.4f, absX)
                    * Smooth(padInner - 0.4f, padInner + 0.4f, absX);
            }
            if (absY >= padInner - 0.5f && absY <= padOuter + 0.5f && absX <= bodyHalf * 0.92f)
            {
                float k = Math.Clamp(MathF.Floor(dx / pinPitch) + 0.5f, -1.5f, 1.5f);
                float c2 = Smooth(padHW + 0.5f, padHW - 0.3f, MathF.Abs(dx - k * pinPitch))
                    * Smooth(padOuter + 0.4f, padOuter - 0.4f, absY)
                    * Smooth(padInner - 0.4f, padInner + 0.4f, absY);
                padCov = MathF.Max(padCov, c2);
            }
            if (padCov > 0f)
            {
                BlendOver(ref pr, ref pg, ref pb, ref pa, padCol.X, padCol.Y, padCol.Z, padCov * (chip.Soldered ? 0.90f : 0.72f));
            }

            // Prévia fantasma da orientação do chip quando arrastando perto do soquete.
            if (showGhost && !wrongState)
            {
                float cCos = MathF.Cos(chip.VisualAngleRad);
                float cSin = MathF.Sin(chip.VisualAngleRad);
                float glx = dx * cCos + dy * cSin;
                float gly = -dx * cSin + dy * cCos;
                float gd = MathF.Abs(BoxSdf(glx, gly, bodyHalf, bodyHalf, 2.8f * sAvg));
                Vector3 gCol = aligned ? SdfSage : SdfAmber;
                BlendOver(ref pr, ref pg, ref pb, ref pa, gCol.X, gCol.Y, gCol.Z, Smooth(1.2f * sAvg, 0.25f, gd) * 0.48f);

                float barHalfH = Math.Clamp(bodyHalf * 0.09f, 1.75f * sAvg, 3.2f * sAvg);
                float gBar = BoxSdf(glx, gly + bodyHalf - 3.0f * sAvg, bodyHalf * 0.66f, barHalfH, 0.9f * sAvg);
                BlendOver(ref pr, ref pg, ref pb, ref pa, gCol.X, gCol.Y, gCol.Z, Smooth(0.6f, -0.5f, gBar) * 0.50f);
            }

            // Borda fina e discreta do soquete.
            Vector3 borderCol = wrongState
                ? SdfBrick
                : (chip.Soldered || (chip.Seated && aligned)
                    ? SdfSage
                    : (draggingThis
                        ? SdfSteelBlue
                        : (chip.Seated ? SdfAmber : SdfTrayEdge * 1.25f)));

            float borderAlpha = (draggingThis || (chip.Seated && !aligned)) ? (0.55f + 0.35f * pulse) : 0.78f;
            float borderThickness = chip.Soldered || (chip.Seated && aligned) ? 1.45f * sAvg : 1.15f * sAvg;
            BlendOver(ref pr, ref pg, ref pb, ref pa, borderCol.X, borderCol.Y, borderCol.Z, Smooth(borderThickness, 0.22f, MathF.Abs(bd)) * borderAlpha);

            // Barra-chave externa larga do soquete (sempre visível mesmo com o chip encaixado).
            float tAng = chip.TargetOrientation * MathHelper.PiOver2;
            float tCos = MathF.Cos(tAng);
            float tSin = MathF.Sin(tAng);
            float lx = dx * tCos + dy * tSin;
            float ly = -dx * tSin + dy * tCos;

            float keyBarY = -(sockHalf + 2.6f * sAvg);
            float keyBarD = BoxSdf(lx, ly - keyBarY, keyHalfW, 2.0f * sAvg, 1.0f * sAvg);
            if (keyBarD < 1.2f)
            {
                Vector3 kCol = wrongState ? SdfBrick : SdfSage;
                float kAlpha = (chip.Seated && !aligned) ? (0.60f + 0.32f * pulse) : 0.85f;
                BlendOver(ref pr, ref pg, ref pb, ref pa, kCol.X, kCol.Y, kCol.Z, Smooth(0.65f, -0.55f, keyBarD) * kAlpha);
            }

            // Triângulo apontando para dentro, destacando a face de encaixe do Pino 1.
            float triTipY = -(sockHalf - 1.5f * sAvg);
            float triH = 4.5f * sAvg;
            float ty = (triTipY - ly) / triH;
            if (ty >= -0.1f && ty <= 1.1f)
            {
                float maxHW = MathF.Max(0f, ty) * (3.8f * sAvg);
                float triCov = Smooth(maxHW + 0.5f, maxHW - 0.5f, MathF.Abs(lx))
                    * Smooth(-0.08f, 0.08f, ty)
                    * Smooth(1.06f, 0.90f, ty);
                Vector3 tCol = wrongState ? SdfBrick : SdfSage;
                BlendOver(ref pr, ref pg, ref pb, ref pa, tCol.X, tCol.Y, tCol.Z, triCov * 0.86f);
            }

            // X vermelho sobre o soquete errado.
            if (wrongState)
            {
                float xr = bodyHalf * 0.72f;
                float dX = MathF.Min(
                    DistToSegment(dx, dy, -xr, -xr, xr, xr),
                    DistToSegment(dx, dy, -xr, xr, xr, -xr));
                BlendOver(ref pr, ref pg, ref pb, ref pa, SdfBrick.X, SdfBrick.Y, SdfBrick.Z, Smooth(2.4f * sAvg, 0.7f * sAvg, dX) * 0.90f);
            }

            // Flash curto de feedback ao soldar ou errar.
            if (chip.FlashTimer > 0f)
            {
                float fk = (chip.FlashTimer / 0.50f) * 0.24f;
                Vector3 fc = chip.Soldered ? SdfSage : SdfBrick;
                BlendOver(ref pr, ref pg, ref pb, ref pa, fc.X, fc.Y, fc.Z, inCov * fk);
            }
        }

        private void DrawChipPixel(
            ref float pr,
            ref float pg,
            ref float pb,
            ref float pa,
            int idx,
            float dx,
            float dy,
            float cosA,
            float sinA,
            float lift,
            float bodyHalf,
            float pinOuter,
            float pinPitch,
            float pinHalfW,
            float sAvg)
        {
            ChipUnit chip = _chips[idx];
            bool aligned = chip.CurrentOrientation == chip.TargetOrientation;

            // Sombra suave (cresce ao levantar/arrastar o chip).
            float shOff = MathHelper.Lerp(2.0f, 6.8f, lift) * sAvg;
            float shBlur = MathHelper.Lerp(3.0f, 6.8f, lift) * sAvg;
            float slx = (dx - shOff) * cosA + (dy - shOff * 1.15f) * sinA;
            float sly = -(dx - shOff) * sinA + (dy - shOff * 1.15f) * cosA;
            float sd = BoxSdf(slx, sly, bodyHalf + 0.8f * sAvg, bodyHalf + 0.8f * sAvg, 3.2f * sAvg);
            if (sd < shBlur)
            {
                float sh = Smooth(shBlur, -1.0f, sd) * MathHelper.Lerp(0.36f, 0.48f, lift);
                BlendOver(ref pr, ref pg, ref pb, ref pa, 0f, 0f, 0f, sh);
            }

            // Halo térmico discreto ao redor do chip quando está aquecido.
            if (chip.TemperatureC > 85f)
            {
                float heatNorm = Math.Clamp((chip.TemperatureC - 85f) / 180f, 0f, 1f);
                float distBody = MathF.Sqrt(dx * dx + dy * dy);
                float glow = MathF.Exp(-MathF.Max(0f, distBody - bodyHalf * 0.72f) * (0.18f / sAvg)) * heatNorm * 0.26f;
                Vector3 gc = chip.TemperatureC > EutecticMaxC
                    ? SdfBrick
                    : (chip.TemperatureC >= EutecticMinC ? SdfSage : SdfAmber);
                BlendOver(ref pr, ref pg, ref pb, ref pa, gc.X, gc.Y, gc.Z, glow);
            }

            float lx = dx * cosA + dy * sinA;
            float ly = -dx * sinA + dy * cosA;
            float absLx = MathF.Abs(lx);
            float absLy = MathF.Abs(ly);

            // 16 terminais metálicos largos (4 por lado) em tom estanho/aço fosco.
            float wet = chip.Soldered ? 1f : chip.WetProgress;
            Vector3 pinCol = chip.TemperatureC > EutecticMaxC
                ? Vector3.Lerp(SdfAmber, SdfBrick, Math.Clamp((chip.TemperatureC - EutecticMaxC) / 38f, 0f, 1f))
                : Vector3.Lerp(LeadIdle, LeadMolten, wet);

            float pinCov = 0f;
            if (absLx >= bodyHalf - 0.8f && absLx <= pinOuter + 0.5f && absLy <= bodyHalf * 0.90f)
            {
                float k = Math.Clamp(MathF.Floor(ly / pinPitch) + 0.5f, -1.5f, 1.5f);
                pinCov = Smooth(pinHalfW + 0.45f, pinHalfW - 0.30f, MathF.Abs(ly - k * pinPitch))
                    * Smooth(pinOuter + 0.45f, pinOuter - 0.45f, absLx);
            }
            if (absLy >= bodyHalf - 0.8f && absLy <= pinOuter + 0.5f && absLx <= bodyHalf * 0.90f)
            {
                float k = Math.Clamp(MathF.Floor(lx / pinPitch) + 0.5f, -1.5f, 1.5f);
                float c2 = Smooth(pinHalfW + 0.45f, pinHalfW - 0.30f, MathF.Abs(lx - k * pinPitch))
                    * Smooth(pinOuter + 0.45f, pinOuter - 0.45f, absLy);
                pinCov = MathF.Max(pinCov, c2);
            }
            if (pinCov > 0f)
            {
                BlendOver(ref pr, ref pg, ref pb, ref pa, pinCol.X, pinCol.Y, pinCol.Z, pinCov * 0.92f);
            }

            // Corpo epóxi esculpido.
            float bodyD = BoxSdf(lx, ly, bodyHalf, bodyHalf, 3.2f * sAvg);
            float bodyCov = Smooth(0.6f, -0.6f, bodyD);
            if (bodyCov > 0f)
            {
                float grad = Math.Clamp((lx + ly) / (bodyHalf * 2.8f) + 0.5f, 0f, 1f);
                float er = MathHelper.Lerp(EpoxyTop.X, EpoxyBot.X, grad);
                float eg = MathHelper.Lerp(EpoxyTop.Y, EpoxyBot.Y, grad);
                float eb = MathHelper.Lerp(EpoxyTop.Z, EpoxyBot.Z, grad);

                Vector3 keyCol = chip.Soldered
                    ? SdfSage
                    : (chip.TemperatureC > EutecticMaxC
                        ? SdfBrick
                        : (aligned ? SdfSage : SdfAmber));

                // Barra-chave larga ao longo da face do Pino 1 (ly = -bodyHalf).
                float barHalfH = Math.Clamp(bodyHalf * 0.09f, 1.75f * sAvg, 3.2f * sAvg);
                float barY = -bodyHalf + barHalfH + 1.1f * sAvg;
                float barD = BoxSdf(lx, ly - barY, bodyHalf * 0.72f, barHalfH, 0.9f * sAvg);
                if (barD < 1.0f)
                {
                    BlendPixel(ref er, ref eg, ref eb, keyCol.X, keyCol.Y, keyCol.Z, Smooth(0.6f, -0.5f, barD) * 0.92f);
                }

                // Ponto sutil central do Pino 1.
                float pipR = Math.Clamp(bodyHalf * 0.095f, 2.0f * sAvg, 3.4f * sAvg);
                float pipD = MathF.Sqrt(lx * lx + (ly - barY) * (ly - barY));
                if (pipD < pipR)
                {
                    BlendPixel(ref er, ref eg, ref eb, 218f, 224f, 216f, Smooth(pipR * 0.72f, pipR * 0.25f, pipD) * 0.72f);
                }

                // Contorno fino de status na face superior do chip.
                float edgeCov = Smooth(Math.Clamp(1.3f * sAvg, 1.0f, 1.8f * sAvg), 0.28f, MathF.Abs(bodyD + 0.45f));
                BlendPixel(ref er, ref eg, ref eb, keyCol.X, keyCol.Y, keyCol.Z, edgeCov * 0.78f);

                BlendOver(ref pr, ref pg, ref pb, ref pa, er, eg, eb, bodyCov);
            }
        }

        private static Vector2 LocalToTex(Vector2 boardLocalPt, float sx, float sy)
            => new Vector2(boardLocalPt.X * sx, boardLocalPt.Y * sy);

        private static float BoxSdf(float px, float py, float hx, float hy, float r)
        {
            float qx = MathF.Abs(px) - hx + r;
            float qy = MathF.Abs(py) - hy + r;
            return MathF.Sqrt(MathF.Max(qx, 0f) * MathF.Max(qx, 0f) + MathF.Max(qy, 0f) * MathF.Max(qy, 0f))
                 + MathF.Min(MathF.Max(qx, qy), 0f) - r;
        }

        // SDF exato de triângulo (negativo dentro, positivo fora) independente do sentido dos vértices.
        private static float TriangleSdf(float px, float py, Vector2 a, Vector2 b, Vector2 c)
        {
            Vector2 e0 = b - a;
            Vector2 e1 = c - b;
            Vector2 e2 = a - c;

            Vector2 v0 = new Vector2(px - a.X, py - a.Y);
            Vector2 v1 = new Vector2(px - b.X, py - b.Y);
            Vector2 v2 = new Vector2(px - c.X, py - c.Y);

            float t0 = Math.Clamp((v0.X * e0.X + v0.Y * e0.Y) / MathF.Max(1e-6f, e0.LengthSquared()), 0f, 1f);
            Vector2 pq0 = v0 - e0 * t0;

            float t1 = Math.Clamp((v1.X * e1.X + v1.Y * e1.Y) / MathF.Max(1e-6f, e1.LengthSquared()), 0f, 1f);
            Vector2 pq1 = v1 - e1 * t1;

            float t2 = Math.Clamp((v2.X * e2.X + v2.Y * e2.Y) / MathF.Max(1e-6f, e2.LengthSquared()), 0f, 1f);
            Vector2 pq2 = v2 - e2 * t2;

            float s = (e0.X * e2.Y - e0.Y * e2.X) >= 0f ? 1f : -1f;
            float d2 = MathF.Min(pq0.LengthSquared(), MathF.Min(pq1.LengthSquared(), pq2.LengthSquared()));
            float sMin = MathF.Min(
                s * (v0.X * e0.Y - v0.Y * e0.X),
                MathF.Min(
                    s * (v1.X * e1.Y - v1.Y * e1.X),
                    s * (v2.X * e2.Y - v2.Y * e2.X)));
            return -MathF.Sqrt(d2) * (sMin >= 0f ? 1f : -1f);
        }

        // Composição Porter-Duff source-over para textura RGBA premultiplicada.
        private static void BlendOver(
            ref float pr,
            ref float pg,
            ref float pb,
            ref float pa,
            float tr,
            float tg,
            float tb,
            float ta)
        {
            if (ta <= 0f) return;
            if (ta >= 1f)
            {
                pr = tr;
                pg = tg;
                pb = tb;
                pa = 1f;
                return;
            }
            float inv = 1f - ta;
            pr = tr * ta + pr * inv;
            pg = tg * ta + pg * inv;
            pb = tb * ta + pb * inv;
            pa = ta + pa * inv;
        }

        private static void BlendPixel(ref float r, ref float g, ref float b, float tr, float tg, float tb, float alpha)
        {
            if (alpha <= 0f) return;
            if (alpha >= 1f)
            {
                r = tr;
                g = tg;
                b = tb;
                return;
            }
            float inv = 1f - alpha;
            r = r * inv + tr * alpha;
            g = g * inv + tg * alpha;
            b = b * inv + tb * alpha;
        }

        private static float Smooth(float edge0, float edge1, float x)
        {
            float denom = edge1 - edge0;
            if (MathF.Abs(denom) < 1e-6f) return x >= edge1 ? 1f : 0f;
            float t = Math.Clamp((x - edge0) / denom, 0f, 1f);
            return t * t * (3f - 2f * t);
        }

        private static float DistToSegment(float px, float py, float ax, float ay, float bx, float by)
        {
            float vx = bx - ax, vy = by - ay;
            float wx = px - ax, wy = py - ay;
            float lenSq = vx * vx + vy * vy;
            if (lenSq < 1e-6f) return MathF.Sqrt(wx * wx + wy * wy);
            float t = Math.Clamp((wx * vx + wy * vy) / lenSq, 0f, 1f);
            float dx = px - (ax + t * vx);
            float dy = py - (ay + t * vy);
            return MathF.Sqrt(dx * dx + dy * dy);
        }

        private void UpdateLayout(Rectangle canvas)
        {
            if (canvas == Rectangle.Empty) return;

            int padX = Math.Clamp(Si(12), 8, 20);
            int padTop = Math.Clamp(Si(4), 3, 8);
            int padBot = Math.Clamp(Si(4), 3, 8);

            _contentX = canvas.X + padX;
            _contentW = Math.Max(MinTexSize + 16, canvas.Width - padX * 2);

            // Faixa superior compacta (sem barra nem indicadores de vidas extras).
            int headerH = Math.Clamp(Si(18), 18, 26);
            _headerRect = new Rectangle(_contentX, canvas.Y + padTop, _contentW, headerH);
            _dividerY = _headerRect.Bottom + Math.Clamp(Si(3), 2, 5);

            // Bloco inferior da DeviceProgressBar compacto e proporcional.
            int gaugeScaleH = Math.Clamp(Si(13), 12, 18);
            int gaugeTrackH = Math.Clamp(Si(24), 20, 28);
            int gaugeLabelH = Math.Clamp(Si(15), 14, 20);
            int gaugeGap = 2;

            _gaugeScaleRect = new Rectangle(
                _contentX,
                canvas.Bottom - padBot - gaugeScaleH,
                _contentW,
                gaugeScaleH);

            _gaugeTrackRect = new Rectangle(
                _contentX,
                _gaugeScaleRect.Y - gaugeGap - gaugeTrackH,
                _contentW,
                gaugeTrackH);

            _gaugeLabelRect = new Rectangle(
                _contentX,
                _gaugeTrackRect.Y - gaugeGap - gaugeLabelH,
                _contentW,
                gaugeLabelH);

            // Área útil central expandida entre o divisor e o medidor térmico.
            int boardTop = _dividerY + Math.Clamp(Si(3), 2, 6);
            int boardBottom = _gaugeLabelRect.Y - Math.Clamp(Si(4), 3, 8);
            _boardInner = new Rectangle(
                _contentX,
                boardTop,
                _contentW,
                Math.Max(MinTexSize, boardBottom - boardTop));

            // Margem exata para a barra-chave externa do Pino 1 (sockHalf + 4.6f ≈ slot/2 + 7.1px).
            int keyPad = Math.Clamp((int)MathF.Ceiling(Math.Clamp(Scale, 0.85f, 1.25f) * 7.5f), 7, 10);
            int labelOffset = Math.Clamp(Si(3), 2, 4);
            int labelH = Math.Clamp(Si(15), 14, 19);
            int betweenRowPad = Math.Clamp(Si(11), 8, 16);

            int slotFootprint = keyPad + labelOffset + labelH;
            int interRowSpace = slotFootprint + betweenRowPad + keyPad;

            int availForSlots = _boardInner.Height - keyPad - interRowSpace - slotFootprint;
            int maxByHeight = Math.Max(16, availForSlots / 2);
            int maxByWidth = Math.Max(16, (int)(_boardInner.Width * 0.25f));

            // Nunca permite que um limite mínimo empurre o chip inferior para fora da área visível.
            _slotSize = Math.Max(16, Math.Min(Math.Min(maxByHeight, maxByWidth), Math.Max(24, Si(106))));

            int totalRowsH = keyPad + _slotSize + interRowSpace + _slotSize + slotFootprint;
            int row0Y = _boardInner.Y + Math.Max(0, (_boardInner.Height - totalRowsH) / 2) + keyPad;
            int row1Y = row0Y + _slotSize + interRowSpace;

            int sideMargin = Math.Clamp((int)(_boardInner.Width * 0.08f), Si(18), Si(52));
            int trayX = _boardInner.X + sideMargin;
            int sockX = _boardInner.Right - sideMargin - _slotSize;

            _trayRects[0] = new Rectangle(trayX, row0Y, _slotSize, _slotSize);
            _trayRects[1] = new Rectangle(trayX, row1Y, _slotSize, _slotSize);

            _socketRects[0] = new Rectangle(sockX, row0Y, _slotSize, _slotSize);
            _socketRects[1] = new Rectangle(sockX, row1Y, _slotSize, _slotSize);

            int labelW = Math.Max(_slotSize + Si(24), Si(82));
            for (int i = 0; i < 2; i++)
            {
                int lx = _socketRects[i].Center.X - labelW / 2;
                int ly = _socketRects[i].Bottom + keyPad + labelOffset;
                _socketLabelRects[i] = new Rectangle(lx, ly, labelW, labelH);
            }
        }
    }
}
#endif