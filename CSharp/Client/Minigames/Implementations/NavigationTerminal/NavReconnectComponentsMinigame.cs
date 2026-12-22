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
    public sealed partial class NavReconnectComponentsMinigame : RepairMinigameBase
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

        // Temperaturas e janelas eutéticas.
        private const float AmbientTempC = 25f;
        private const float EutecticMinC = ModBalanceConfig.Minigames.NavComponents.EutecticMinC;
        private const float EutecticMaxC = ModBalanceConfig.Minigames.NavComponents.EutecticMaxC;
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

        private readonly ChipUnit[] _chips = new ChipUnit[2];
        private readonly Rectangle[] _trayRects = new Rectangle[2];
        private readonly Rectangle[] _socketRects = new Rectangle[2];
        private readonly Rectangle[] _socketLabelRects = new Rectangle[2];
        private readonly Particle[] _particles = new Particle[MaxParticles];
        private int _activeParticleCount;
        private int _particleCursor;

        // Buffers reutilizáveis do rasterizador SDF (evita 11 alocações de array por frame)
        private readonly Vector2[] _sdfTrayC = new Vector2[2];
        private readonly Vector2[] _sdfSockC = new Vector2[2];
        private readonly Vector2[] _sdfChipC = new Vector2[2];
        private readonly float[] _sdfChipCos = new float[2];
        private readonly float[] _sdfChipSin = new float[2];
        private readonly float[] _sdfChipLift = new float[2];
        private readonly float[] _sdfBusStartX = new float[2];
        private readonly float[] _sdfBusEndX = new float[2];
        private readonly Vector2[] _sdfBadgeC = new Vector2[2];
        private readonly int[] _sdfTurnDir = new int[2];
        private readonly bool[] _sdfShowGhost = new bool[2];

        // Strings localizadas em cache (evita lookups no TextManager durante Update)
        private string _txtTempLbl = "TEMP";
        private string _txtStatusDone = "JOINTS VERIFIED [OK]";
        private string _txtStatusFail = "BOARD DAMAGED";
        private string _txtOverheatBar = "TOO HOT!";
        private string _txtReleaseBar = "RELEASE NOW!";
        private string _txtStatusOverheat = "OVERHEAT!";
        private string _txtStatusRelease = "EUTECTIC LOCK: RELEASE!";
        private string _txtStatusIdle = "EUTECTIC: 183-228°C";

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

        public override RepairSessionOutcome? OverlayFeedbackOutcome => _isEnding
            ? (_endIsSuccess ? RepairSessionOutcome.Success : RepairSessionOutcome.Failed)
            : base.OverlayFeedbackOutcome;

        public override float OverlayFeedbackProgress => _isEnding
            ? Math.Clamp(1f - _endTimer / 0.52f, 0f, 1f)
            : base.OverlayFeedbackProgress;

        // Cache de strings (evita alocações desnecessárias por frame).
        private int _lastTempInt = int.MinValue;
        private int _lastStateCode = -1;
        private string _tempLeftText = "TEMP: 25°C";
        private string _gaugeAlertText = "";
        private string _transientMsg = "";
        private float _transientTimer;
        private string _txtLblReady = "READY";
        private string _txtLblRotate = "ROTATE";
        private string _txtLblOk = "OK";
        private readonly string[] _notChipLabels = { "NOT U2", "NOT U1" };
        private readonly int[] _socketTempInts = { int.MinValue, int.MinValue };
        private readonly string[] _socketTempTexts = { "25°C", "25°C" };

        // Cache de layout.
        private Rectangle _lastLayoutCanvas = Rectangle.Empty;
        private float _lastLayoutScale = -1f;
        private readonly float[] _sdfTargetCos = new float[2];
        private readonly float[] _sdfTargetSin = new float[2];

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
            _socketTempInts[0] = int.MinValue;
            _socketTempInts[1] = int.MinValue;
            _lastLayoutCanvas = Rectangle.Empty;
            _lastLayoutScale = -1f;
            _boardDirty = true;

            _txtTempLbl = T("rte.ui.nav_comp.temp_lbl", "TEMP");
            _txtStatusDone = T("rte.ui.nav_comp.status_done", "JOINTS VERIFIED [OK]");
            _txtStatusFail = T("rte.ui.nav_comp.status_fail", "BOARD DAMAGED");
            _txtOverheatBar = T("rte.ui.nav_comp.overheat_bar", "TOO HOT!");
            _txtReleaseBar = T("rte.ui.nav_comp.release_bar", "RELEASE NOW!");
            _txtStatusOverheat = T("rte.ui.nav_comp.status_overheat", "OVERHEAT!");
            _txtStatusRelease = T("rte.ui.nav_comp.status_release", "EUTECTIC LOCK: RELEASE!");
            _txtStatusIdle = T("rte.ui.nav_comp.status", "EUTECTIC: 183-228°C");
            _txtLblReady = T("rte.ui.nav_comp.lbl_ready", "READY");
            _txtLblRotate = T("rte.ui.nav_comp.lbl_rotate", "ROTATE");
            _txtLblOk = T("rte.ui.nav_comp.ok", "OK");
            _notChipLabels[0] = Tf("rte.ui.nav_comp.not_chip", "NOT U{0}", 2);
            _notChipLabels[1] = Tf("rte.ui.nav_comp.not_chip", "NOT U{0}", 1);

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
                    _endTimer = 0.52f;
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
            _endTimer = 0.52f;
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
            _tempLeftText = $"{_txtTempLbl}: {tempInt}°C";

            // Sem redundância no estado ocioso (o rodapé externo já mostra a faixa eutética).
            _gaugeAlertText = stateCode switch
            {
                5 => _txtStatusDone,
                4 => _txtStatusFail,
                3 => _transientMsg,
                2 => _txtOverheatBar,
                1 => _txtReleaseBar,
                _ => ""
            };

            StatusReadout = stateCode switch
            {
                5 => _txtStatusDone,
                4 => _txtStatusFail,
                3 => _transientMsg,
                2 => _txtStatusOverheat,
                1 => _txtStatusRelease,
                _ => _txtStatusIdle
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
    }
}
#endif
