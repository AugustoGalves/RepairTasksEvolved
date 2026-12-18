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
            public Vector2 CurrentPos;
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
            public byte Kind; // 0 = fumaça leve, 1 = faísca vermelha/âmbar, 2 = centelha verde
        }

        // Temperaturas e janelas eutéticas (mantém compatibilidade com o rótulo 185-225°C do XML).
        private const float AmbientTempC = 25f;
        private const float EutecticMinC = 183f;
        private const float EutecticMaxC = 228f;
        private const float ThermalTripC = 290f;
        private const float GaugeMaxC = 295f;
        private const float OverheatResetTempC = 120f;

        // Taxas calibradas para soldagem calma, com platô de fusão na faixa verde.
        private const float PreheatRatePerSec = 48f;
        private const float CoolReleasedRatePerSec = 20f;
        private const float CoolOffSocketRatePerSec = 14f;

        private const int MaxTexWidth = 640;
        private const int MaxTexHeight = 360;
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
        private readonly Particle[] _particles = new Particle[MaxParticles];
        private int _activeParticleCount;
        private int _particleCursor;

        private Rectangle _boardRect = Rectangle.Empty;
        private Rectangle _boardInner = Rectangle.Empty;
        private Rectangle _gaugeRect = Rectangle.Empty;
        private Rectangle _lastCanvasRect = Rectangle.Empty;
        private int _slotSize;

        private int _draggingChip = -1;
        private int _solderingChip = -1;
        private int _hoveredChip = -1;
        private int _wrongHoverIdx = -1;
        private int _wrongSocketIdx = -1;

        private Vector2 _currentTipPos;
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

        private int _maxAttempts;
        private int _attemptsLeft;

        // Cache de strings (evita alocações desnecessárias por frame).
        private int _lastTempInt = int.MinValue;
        private int _lastStateCode = -1;
        private string _tempBarText = "25°C  •  TARGET 183-228°C";
        private string _transientMsg = "";
        private float _transientTimer;

        // Cache de invalidação SDF.
        private bool _boardDirty = true;
        private int _lastRenderFlags = -1;
        private float _lastRenderAnimTime;
        private float _lastRenderTemp0;
        private float _lastRenderTemp1;
        private float _lastRenderWet0;
        private float _lastRenderWet1;
        private float _lastRenderAngle0;
        private float _lastRenderAngle1;
        private Vector2 _lastRenderPos0;
        private Vector2 _lastRenderPos1;
        private Vector2 _lastRenderTipPos;
        private int _lastRenderHoverHash = -1;

        // Paleta limpa (sem ruído de textura): contraste alto entre placa, trilhas, chip e chaves.
        private static readonly Vector3 PcbCenter = new(13f, 29f, 36f);
        private static readonly Vector3 PcbEdge = new(8f, 18f, 23f);
        private static readonly Vector3 RecessFill = new(7f, 14f, 18f);
        private static readonly Vector3 BusIdle = new(28f, 54f, 62f);
        private static readonly Vector3 EpoxyTop = new(34f, 41f, 49f);
        private static readonly Vector3 EpoxyBot = new(19f, 24f, 30f);
        private static readonly Vector3 LeadIdle = new(156f, 170f, 182f);
        private static readonly Vector3 LeadMolten = new(218f, 238f, 248f);
        private static readonly Vector3 PadGold = new(176f, 146f, 82f);
        private static readonly Vector3 SteelEdge = new(62f, 80f, 92f);

        private static readonly Vector3 ColNominal = new(80f, 224f, 142f);
        private static readonly Vector3 ColCyan = new(80f, 204f, 228f);
        private static readonly Vector3 ColAmber = new(244f, 182f, 68f);
        private static readonly Vector3 ColRed = new(236f, 84f, 76f);
        private static readonly Vector3 ColTrackBg = new(10f, 18f, 24f);

        private static readonly Color PipEmptyCol = new(40, 54, 64, 210);
        private static readonly Color ShadowTextCol = new(4, 8, 12, 230);
        private static readonly Color FaultRed = new(236, 84, 76);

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
                    CurrentPos = Vector2.Zero,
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

            _maxAttempts = Context.EffectiveSkillFactor >= 0.50f ? 3 : 2;
            _attemptsLeft = _maxAttempts;

            _lastTempInt = int.MinValue;
            _lastStateCode = -1;
            _boardDirty = true;

            UpdateReadoutCaches();
        }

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
                    chip.CurrentPos = _socketRects[i].Center.ToVector2();
                }
                else if (_draggingChip != i)
                {
                    Vector2 target = _trayRects[i].Center.ToVector2();
                    if (chip.CurrentPos == Vector2.Zero)
                    {
                        chip.CurrentPos = target;
                    }
                    else
                    {
                        float snapAlpha = 1f - MathF.Exp(-18f * dt);
                        chip.CurrentPos = Vector2.Lerp(chip.CurrentPos, target, snapAlpha);
                    }
                }
            }

            if (_draggingChip >= 0)
            {
                int idx = _draggingChip;
                if (primaryDown)
                {
                    _chips[idx].CurrentPos = mousePos;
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
                    _currentTipPos = mousePos + Context.MotionTracker.MechanicalJitterPixels * jitterScale;

                    Rectangle hitBox = _socketRects[idx];
                    hitBox.Inflate(Si(8), Si(8));
                    _tipOnSocket = hitBox.Contains(_currentTipPos);

                    if (_tipOnSocket)
                    {
                        float heatRate = GetCurrentHeatRate(chip.TemperatureC);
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
                                _smokeSpawnTimer = chip.TemperatureC > EutecticMaxC ? 0.09f : 0.14f;
                                SpawnParticle(
                                    _currentTipPos - _boardInner.Location.ToVector2(),
                                    new Vector2((float)(Rng.NextDouble() * 10.0 - 5.0), -16f - (float)(Rng.NextDouble() * 10.0)),
                                    0.60f + (float)(Rng.NextDouble() * 0.28),
                                    chip.TemperatureC > EutecticMaxC ? 3.8f : 2.9f,
                                    0);
                            }
                        }

                        if (chip.TemperatureC >= ThermalTripC)
                        {
                            _solderingChip = -1;
                            RegisterFault(idx, T("rte.ui.nav_comp.status_trip", "THERMAL TRIP!"), OverheatResetTempC);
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

        private float GetCurrentHeatRate(float tempC)
        {
            // Abaixo de 183°C: pré-aquecimento calmo e linear.
            if (tempC < EutecticMinC)
            {
                return PreheatRatePerSec;
            }
            // Dentro da faixa 183–228°C: platô de fusão eutética (~2,5s a 3,75s para soltar com folga).
            if (tempC <= EutecticMaxC)
            {
                return MathHelper.Lerp(18f, 12f, Context.EffectiveSkillFactor);
            }
            // Acima de 228°C: rampa de aviso lenta (~2,4s a 3,4s até thermal trip em 290°C).
            return MathHelper.Lerp(26f, 18f, Context.EffectiveSkillFactor);
        }

        private float GetSnapDistance() => MathHelper.Lerp(S(24f), S(34f), Context.EffectiveSkillFactor);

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
                _chips[chipIndex].CurrentPos = _socketRects[chipIndex].Center.ToVector2();
                _boardDirty = true;
                Context.Audio.PlayWireSnap();
                SpawnBurst(_chips[chipIndex].CurrentPos - _boardInner.Location.ToVector2(), 5, 2);
                return;
            }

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
                SpawnBurst(_socketRects[chipIndex].Center.ToVector2() - _boardInner.Location.ToVector2(), 8, 2);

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
                RegisterFault(chipIndex, T("rte.ui.nav_comp.status_overheat", "OVERHEAT! RE-SOLDER"), OverheatResetTempC);
                return;
            }

            if (temp >= 90f)
            {
                ShowTransient(T("rte.ui.nav_comp.status_hold_more", "HOLD LONGER"), 0.65f);
            }
        }

        private void RegisterFault(int chipIndex, string reason, float coolToC)
        {
            _attemptsLeft--;
            _faultFlashTimer = 0.65f;
            _shakeTimer = 0.28f;
            _lastTempZone = 0;

            ChipUnit chip = _chips[chipIndex];
            chip.TemperatureC = MathF.Min(chip.TemperatureC, coolToC);
            chip.WetProgress = 0f;
            chip.FlashTimer = 0.50f;

            ShowTransient(reason, 0.95f);
            SpawnBurst(_socketRects[chipIndex].Center.ToVector2() - _boardInner.Location.ToVector2(), 8, 1);
            _boardDirty = true;
            Context.Audio.PlayDialTick();

            if (_attemptsLeft <= 0)
            {
                _isEnding = true;
                _endIsSuccess = false;
                _endTimer = 0.36f;
            }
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
                    _boardDirty = true;
                    Context.Audio.PlayDialTick();
                    return;
                }

                if (chip.Seated && _socketRects[i].Contains(mousePos))
                {
                    // Não pune nem aquece se a orientação ainda estiver errada: apenas alerta para girar.
                    if (chip.CurrentOrientation != chip.TargetOrientation)
                    {
                        _rotateHintTimer = 0.65f;
                        ShowTransient(T("rte.ui.nav_comp.status_align", "ROTATE FIRST (Q/E)"), 0.90f);
                        _boardDirty = true;
                        Context.Audio.PlayDialTick();
                        return;
                    }

                    _solderingChip = i;
                    _currentTipPos = mousePos;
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

            _tempBarText = stateCode switch
            {
                5 => T("rte.ui.nav_comp.status_done", "JOINTS VERIFIED [OK]"),
                4 => T("rte.ui.nav_comp.status_fail", "BOARD DAMAGED"),
                3 => _transientMsg,
                2 => $"{tempInt}°C  •  " + T("rte.ui.nav_comp.overheat_bar", "TOO HOT!"),
                1 => $"{tempInt}°C  •  " + T("rte.ui.nav_comp.release_bar", "RELEASE NOW!"),
                _ => $"{tempInt}°C  •  TARGET 183-228°C"
            };

            StatusReadout = stateCode switch
            {
                5 => T("rte.ui.nav_comp.status_done", "JOINTS VERIFIED [OK]"),
                3 => _transientMsg,
                2 => T("rte.ui.nav_comp.status_overheat", "OVERHEAT! RE-SOLDER"),
                1 => T("rte.ui.nav_comp.status_release", "EUTECTIC LOCK: RELEASE!"),
                _ => T("rte.ui.nav_comp.status", "EUTECTIC: 185-225°C")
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
                float spd = 24f + (float)(Rng.NextDouble() * 44.0);
                SpawnParticle(
                    boardLocalPos,
                    new Vector2(MathF.Cos(a) * spd, MathF.Sin(a) * spd),
                    0.20f + (float)(Rng.NextDouble() * 0.22),
                    kind == 1 ? 2.0f : 1.7f,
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

            // Cabeçalho único e enxuto + pips de tentativas.
            float headerScale = Math.Clamp(0.66f * Scale, 0.58f * Scale, 0.76f * Scale);
            bool fineMode = _solderingChip >= 0 && IsFineMode();
            string hint = fineMode
                ? T("rte.ui.nav_comp.hint_fine", "FINE HEAT (SHIFT)  •  183-228°C")
                : T("rte.ui.nav_comp.hint", "SCROLL/Q-E: ROTATE  •  HOLD: SOLDER");

            MinigameRenderHelpers.DrawLeftText(
                sb,
                hint,
                new Vector2(canvasRect.X + Si(6), canvasRect.Y + Si(3)),
                fineMode ? MinigameRenderHelpers.CyanTelemetry : MinigameRenderHelpers.TextMuted,
                headerScale * 0.92f);

            int pipW = Math.Max(5, Si(7));
            int pipH = Math.Max(4, Si(4));
            int pipGap = Math.Max(2, Si(3));
            for (int i = 0; i < _maxAttempts; i++)
            {
                int px = canvasRect.Right - Si(6) - (i + 1) * pipW - i * pipGap;
                int py = canvasRect.Y + Si(6);
                Color pipCol = i < _attemptsLeft
                    ? (_faultFlashTimer > 0f ? FaultRed : MinigameRenderHelpers.NominalGreen)
                    : PipEmptyCol;
                GUI.DrawRectangle(sb, new Rectangle(px, py, pipW, pipH), pipCol, true);
            }

            // Painel principal da PCB.
            Rectangle drawBoard = new Rectangle(_boardRect.X + sxOff, _boardRect.Y + syOff, _boardRect.Width, _boardRect.Height);
            Rectangle drawInner = new Rectangle(_boardInner.X + sxOff, _boardInner.Y + syOff, _boardInner.Width, _boardInner.Height);

            Color borderCol = _faultFlashTimer > 0f || (_isEnding && !_endIsSuccess)
                ? FaultRed
                : ((_isEnding && _endIsSuccess) || (_chips[0].Soldered && _chips[1].Soldered)
                    ? MinigameRenderHelpers.NominalGreen
                    : MinigameRenderHelpers.BorderSteel);

            MinigameRenderHelpers.DrawPanelBox(sb, drawBoard, new Color(8, 18, 23, 255), borderCol, 1);

            if (drawInner.Width >= MinTexSize && drawInner.Height >= MinTexSize)
            {
                DrawBoardTexture(sb, drawInner);
            }

            // Legenda curta e contextual sob cada soquete.
            float statusScale = Math.Clamp(0.62f * Scale, 0.55f * Scale, 0.72f * Scale);
            int labelYOff = Math.Max(6, Si(8));
            for (int i = 0; i < 2; i++)
            {
                ChipUnit chip = _chips[i];
                Rectangle sr = _socketRects[i];
                string sText;
                Color sCol;

                if (chip.Soldered)
                {
                    sText = "OK";
                    sCol = MinigameRenderHelpers.NominalGreen;
                }
                else if (_wrongSocketIdx == i && _wrongSocketFlashTimer > 0f || _wrongHoverIdx == i)
                {
                    sText = $"NOT U{2 - i}";
                    sCol = FaultRed;
                }
                else if (chip.Seated)
                {
                    if (chip.CurrentOrientation == chip.TargetOrientation)
                    {
                        sText = _solderingChip == i ? $"{(int)MathF.Round(chip.TemperatureC)}°C" : T("rte.ui.nav_comp.lbl_ready", "READY");
                        sCol = chip.TemperatureC > EutecticMaxC
                            ? FaultRed
                            : MinigameRenderHelpers.NominalGreen;
                    }
                    else
                    {
                        sText = T("rte.ui.nav_comp.lbl_rotate", "ROTATE");
                        sCol = MinigameRenderHelpers.AmberAlert;
                    }
                }
                else
                {
                    sText = chip.ShortLabel;
                    sCol = MinigameRenderHelpers.TextMuted;
                }

                DrawShadowedCenteredText(
                    sb,
                    sText,
                    new Vector2(sr.Center.X + sxOff, sr.Bottom + labelYOff + syOff),
                    sCol,
                    statusScale);
            }

            // Rótulo minimalista centralizado em cada chip (U1 / U2).
            float chipLabelScale = Math.Clamp(_slotSize / 52f, 0.62f, 0.88f);
            for (int pass = 0; pass < 2; pass++)
            {
                for (int i = 0; i < 2; i++)
                {
                    bool isDragged = _draggingChip == i;
                    if ((pass == 0) == isDragged) continue;

                    ChipUnit chip = _chips[i];
                    Color cText = chip.Soldered
                        ? MinigameRenderHelpers.NominalGreen
                        : (chip.TemperatureC > EutecticMaxC
                            ? new Color(255, 224, 218)
                            : MinigameRenderHelpers.TextPrimary);

                    DrawShadowedCenteredText(
                        sb,
                        chip.ShortLabel,
                        new Vector2(chip.CurrentPos.X + sxOff, chip.CurrentPos.Y + syOff),
                        cText,
                        chipLabelScale);
                }
            }

            // Texto limpo da barra eutética inferior.
            DrawShadowedCenteredText(
                sb,
                _tempBarText,
                new Vector2(_gaugeRect.Center.X + sxOff, _gaugeRect.Center.Y + syOff),
                MinigameRenderHelpers.TextPrimary,
                Math.Clamp(0.66f * Scale, 0.58f * Scale, 0.76f * Scale));
        }

        private static void DrawShadowedCenteredText(SpriteBatch sb, string text, Vector2 center, Color color, float scale)
        {
            Vector2 snapped = new Vector2((int)MathF.Round(center.X), (int)MathF.Round(center.Y));
            DrawCrispCenteredText(sb, text, snapped + new Vector2(1f, 1f), ShadowTextCol, scale);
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
                | (_faultFlashTimer > 0f ? 128 : 0)
                | (_tipOnSocket ? 256 : 0)
                | (_rotateHintTimer > 0f ? 512 : 0)
                | (_isEnding ? 1024 : 0);

            int hoverHash = (_hoveredChip + 2) * 100 + (_wrongHoverIdx + 2) * 10 + (_draggingChip + 2);
            bool animated = _activeParticleCount > 0
                || _draggingChip >= 0
                || _solderingChip >= 0
                || _wrongSocketFlashTimer > 0f
                || _faultFlashTimer > 0f
                || _rotateHintTimer > 0f
                || _chips[0].FlashTimer > 0f
                || _chips[1].FlashTimer > 0f
                || _isEnding
                || (_chips[0].Seated && !_chips[0].Soldered && _chips[0].CurrentOrientation != _chips[0].TargetOrientation)
                || (_chips[1].Seated && !_chips[1].Soldered && _chips[1].CurrentOrientation != _chips[1].TargetOrientation);

            bool needsRedraw = recreated
                || _boardDirty
                || flags != _lastRenderFlags
                || hoverHash != _lastRenderHoverHash
                || MathF.Abs(_chips[0].TemperatureC - _lastRenderTemp0) > 0.25f
                || MathF.Abs(_chips[1].TemperatureC - _lastRenderTemp1) > 0.25f
                || MathF.Abs(_chips[0].WetProgress - _lastRenderWet0) > 0.005f
                || MathF.Abs(_chips[1].WetProgress - _lastRenderWet1) > 0.005f
                || MathF.Abs(_chips[0].VisualAngleRad - _lastRenderAngle0) > 0.004f
                || MathF.Abs(_chips[1].VisualAngleRad - _lastRenderAngle1) > 0.004f
                || Vector2.DistanceSquared(_chips[0].CurrentPos, _lastRenderPos0) > 0.08f
                || Vector2.DistanceSquared(_chips[1].CurrentPos, _lastRenderPos1) > 0.08f
                || (_solderingChip >= 0 && Vector2.DistanceSquared(_currentTipPos, _lastRenderTipPos) > 0.08f)
                || (animated && MathF.Abs(_elapsed - _lastRenderAnimTime) >= 0.016f);

            if (needsRedraw)
            {
                _boardBufIndex ^= 1;
                RasterizeBoardFrame(texW, texH);
                _boardTextures[_boardBufIndex].SetData(_boardPixels);

                _boardDirty = false;
                _lastRenderFlags = flags;
                _lastRenderHoverHash = hoverHash;
                _lastRenderTemp0 = _chips[0].TemperatureC;
                _lastRenderTemp1 = _chips[1].TemperatureC;
                _lastRenderWet0 = _chips[0].WetProgress;
                _lastRenderWet1 = _chips[1].WetProgress;
                _lastRenderAngle0 = _chips[0].VisualAngleRad;
                _lastRenderAngle1 = _chips[1].VisualAngleRad;
                _lastRenderPos0 = _chips[0].CurrentPos;
                _lastRenderPos1 = _chips[1].CurrentPos;
                _lastRenderTipPos = _currentTipPos;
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

            float cx = w * 0.5f;
            float cy = h * 0.43f;
            float maxCorner = MathF.Sqrt(cx * cx + cy * cy);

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

            // Geometria limpa e proporcional: soquete maior que o chip para manter a barra-chave visível.
            float halfSlot = _slotSize * 0.5f * sAvg;
            float sockHalf = halfSlot + 2.2f * sAvg;
            float bodyHalf = halfSlot * 0.65f;
            float pinOuter = halfSlot * 0.92f;
            float pinPitch = (bodyHalf * 1.52f) / 3f; // 4 terminais largos por lado
            float pinHalfW = Math.Clamp(pinPitch * 0.24f, 1.1f, 2.7f);
            float padInner = bodyHalf * 0.94f;
            float padOuter = halfSlot * 0.97f;
            float keyHalfW = halfSlot * 0.64f;
            float badgeR = Math.Clamp(halfSlot * 0.46f, 8.5f * sAvg, 13.5f * sAvg);
            float arcR = badgeR * 0.52f;

            bool[] showGhost = new bool[2];
            float previewDist = GetSnapDistance() * 1.55f;

            for (int i = 0; i < 2; i++)
            {
                trayC[i] = ToTex(_trayRects[i].Center.ToVector2(), sx, sy);
                sockC[i] = ToTex(_socketRects[i].Center.ToVector2(), sx, sy);
                chipC[i] = ToTex(_chips[i].CurrentPos, sx, sy);
                chipCos[i] = MathF.Cos(_chips[i].VisualAngleRad);
                chipSin[i] = MathF.Sin(_chips[i].VisualAngleRad);
                chipLift[i] = _draggingChip == i ? 1f : 0f;

                busStartX[i] = trayC[i].X + halfSlot + 3f * sAvg;
                busEndX[i] = sockC[i].X - sockHalf - 5f * sAvg;
                badgeC[i] = new Vector2(0.5f * (busStartX[i] + busEndX[i]), trayC[i].Y);

                int diff = (_chips[i].TargetOrientation - _chips[i].CurrentOrientation + 4) % 4;
                turnDir[i] = diff == 3 ? -1 : 1;

                showGhost[i] = _draggingChip == i
                    && Vector2.Distance(_chips[i].CurrentPos, _socketRects[i].Center.ToVector2()) <= previewDist;
            }

            // Pré-cálculo das pontas da seta curva de rotação (evita trig dentro do loop).
            Vector2 arrowTipCw = new Vector2(arcR * MathF.Cos(-0.62f), arcR * MathF.Sin(-0.62f));
            Vector2 arrowTanCw = new Vector2(MathF.Sin(0.62f), MathF.Cos(0.62f));
            Vector2 arrowPerpCw = new Vector2(-arrowTanCw.Y, arrowTanCw.X);
            float headLen = Math.Clamp(arcR * 0.62f, 2.8f, 4.4f);
            Vector2 cwWingA = arrowTipCw - arrowTanCw * headLen + arrowPerpCw * (headLen * 0.68f);
            Vector2 cwWingB = arrowTipCw - arrowTanCw * headLen - arrowPerpCw * (headLen * 0.68f);

            Vector2 arrowTipCcw = new Vector2(arcR * MathF.Cos(0.62f), arcR * MathF.Sin(0.62f));
            Vector2 arrowTanCcw = new Vector2(MathF.Sin(0.62f), -MathF.Cos(0.62f));
            Vector2 arrowPerpCcw = new Vector2(-arrowTanCcw.Y, arrowTanCcw.X);
            Vector2 ccwWingA = arrowTipCcw - arrowTanCcw * headLen + arrowPerpCcw * (headLen * 0.68f);
            Vector2 ccwWingB = arrowTipCcw - arrowTanCcw * headLen - arrowPerpCcw * (headLen * 0.68f);

            // Barra térmica eutética no rodapé.
            float gLeft = (_gaugeRect.Left - _boardInner.Left) * sx;
            float gRight = (_gaugeRect.Right - _boardInner.Left) * sx;
            float gTop = (_gaugeRect.Top - _boardInner.Top) * sy;
            float gBot = (_gaugeRect.Bottom - _boardInner.Top) * sy;
            float gW = MathF.Max(1f, gRight - gLeft);
            float gMidY = 0.5f * (gTop + gBot);
            float gHalfH = 0.5f * (gBot - gTop);
            float activeTemp = GetActiveTemperature();
            float activeNorm = Math.Clamp((activeTemp - AmbientTempC) / (GaugeMaxC - AmbientTempC), 0f, 1f);
            float minWinNorm = (EutecticMinC - AmbientTempC) / (GaugeMaxC - AmbientTempC);
            float maxWinNorm = (EutecticMaxC - AmbientTempC) / (GaugeMaxC - AmbientTempC);

            Vector2 tipTex = _solderingChip >= 0 ? ToTex(_currentTipPos, sx, sy) : Vector2.Zero;
            float pulse = 0.55f + 0.45f * MathF.Sin(_elapsed * 7.2f);
            float chevronFlow = (_elapsed * 1.4f) % 1f;

            int chipBack = _draggingChip == 0 ? 1 : 0;
            int chipFront = 1 - chipBack;
            float chipBoxLimit = halfSlot + 13f * sAvg;

            for (int py = 0; py < h; py++)
            {
                float y = py + 0.5f;
                int rowOffset = py * w;

                for (int px = 0; px < w; px++)
                {
                    float x = px + 0.5f;
                    float dxC = x - cx;
                    float dyC = y - cy;
                    float vig = Math.Clamp(MathF.Sqrt(dxC * dxC + dyC * dyC) / maxCorner, 0f, 1f);

                    // 1. Base limpa de aviônica naval (zero scanlines, zero trama).
                    float r = MathHelper.Lerp(PcbCenter.X, PcbEdge.X, vig);
                    float g = MathHelper.Lerp(PcbCenter.Y, PcbEdge.Y, vig);
                    float b = MathHelper.Lerp(PcbCenter.Z, PcbEdge.Z, vig);

                    // 2. Barramento único direto ligando TRAY -> SOCKET + badge central de estado.
                    for (int i = 0; i < 2; i++)
                    {
                        float by = trayC[i].Y;
                        if (MathF.Abs(y - by) <= badgeR + 3f && x >= busStartX[i] - 3f && x <= busEndX[i] + 3f)
                        {
                            ChipUnit chip = _chips[i];
                            bool draggingThis = _draggingChip == i;
                            bool busActive = chip.Soldered || draggingThis;

                            if (MathF.Abs(y - by) <= 2.6f * sAvg && x >= busStartX[i] && x <= busEndX[i])
                            {
                                float lineCov = Smooth(1.9f * sAvg, 0.7f * sAvg, MathF.Abs(y - by));
                                Vector3 bCol = chip.Soldered ? ColNominal : (draggingThis ? ColCyan : BusIdle);
                                BlendPixel(ref r, ref g, ref b, bCol.X, bCol.Y, bCol.Z, lineCov * (busActive ? 0.85f : 0.75f));

                                // Chevrons animados ao arrastar o chip para guiar até o soquete certo.
                                if (draggingThis)
                                {
                                    float span = MathF.Max(1f, busEndX[i] - busStartX[i]);
                                    float tPos = (x - busStartX[i]) / span;
                                    float u = (tPos - chevronFlow + 2f) % 0.5f;
                                    float dCh = MathF.Abs(u * span * 0.5f - MathF.Abs(y - by) * 0.75f);
                                    if (dCh < 2.2f * sAvg)
                                    {
                                        BlendPixel(ref r, ref g, ref b, 175f, 245f, 255f, Smooth(1.6f * sAvg, 0.3f, dCh) * 0.85f);
                                    }
                                }
                            }

                            // Badge circular de estado no centro do barramento.
                            float bdx = x - badgeC[i].X;
                            float bdy = y - badgeC[i].Y;
                            float bd = MathF.Sqrt(bdx * bdx + bdy * bdy);
                            if (bd <= badgeR + 1.5f)
                            {
                                DrawBusBadgePixel(
                                    ref r, ref g, ref b,
                                    chip, bdx, bdy, bd, badgeR, arcR,
                                    draggingThis, turnDir[i], pulse, sAvg,
                                    arrowTipCw, cwWingA, cwWingB,
                                    arrowTipCcw, ccwWingA, ccwWingB);
                            }
                        }
                    }

                    // 3. Baias de bandeja ESD (esquerda, minimalista).
                    for (int i = 0; i < 2; i++)
                    {
                        float ldx = x - trayC[i].X;
                        float ldy = y - trayC[i].Y;
                        if (MathF.Abs(ldx) <= halfSlot + 3f && MathF.Abs(ldy) <= halfSlot + 3f)
                        {
                            float bd = BoxSdf(ldx, ldy, halfSlot, halfSlot, 3.5f * sAvg);
                            float inCov = Smooth(0.6f, -0.6f, bd);
                            if (inCov > 0f)
                            {
                                BlendPixel(ref r, ref g, ref b, RecessFill.X, RecessFill.Y, RecessFill.Z, inCov * 0.88f);
                            }
                            bool hov = _hoveredChip == i && !_chips[i].Seated;
                            float borderCov = Smooth(1.0f, 0.25f, MathF.Abs(bd));
                            Vector3 bc = hov ? ColCyan : SteelEdge * 0.82f;
                            BlendPixel(ref r, ref g, ref b, bc.X, bc.Y, bc.Z, borderCov * (hov ? 0.90f : 0.65f));
                        }
                    }

                    // 4. Soquetes com barra-chave externa larga + prévia fantasma ao aproximar.
                    for (int i = 0; i < 2; i++)
                    {
                        float ldx = x - sockC[i].X;
                        float ldy = y - sockC[i].Y;
                        if (MathF.Abs(ldx) <= sockHalf + 9f * sAvg && MathF.Abs(ldy) <= sockHalf + 9f * sAvg)
                        {
                            DrawSocketPixel(
                                ref r, ref g, ref b,
                                i, ldx, ldy, sockHalf, bodyHalf,
                                padInner, padOuter, pinPitch, pinHalfW, keyHalfW,
                                showGhost[i], pulse, sAvg);
                        }
                    }

                    // 5. Chips esculpidos (o arrastado sempre desenha por cima).
                    for (int pass = 0; pass < 2; pass++)
                    {
                        int ci = pass == 0 ? chipBack : chipFront;
                        float cdx = x - chipC[ci].X;
                        float cdy = y - chipC[ci].Y;
                        if (MathF.Abs(cdx) <= chipBoxLimit && MathF.Abs(cdy) <= chipBoxLimit)
                        {
                            DrawChipPixel(
                                ref r, ref g, ref b,
                                ci, cdx, cdy, chipCos[ci], chipSin[ci], chipLift[ci],
                                bodyHalf, pinOuter, pinPitch, pinHalfW, sAvg);
                        }
                    }

                    // 6. Partículas leves (pouca fumaça translúcida + faíscas limpas).
                    if (_activeParticleCount > 0)
                    {
                        for (int pi = 0; pi < MaxParticles; pi++)
                        {
                            ref Particle p = ref _particles[pi];
                            if (!p.Active) continue;
                            float pr = p.Size * sAvg * (p.Kind == 0 ? (1f + p.Age * 1.8f) : 1f);
                            float pdx = x - p.Pos.X * sx;
                            float pdy = y - p.Pos.Y * sy;
                            if (MathF.Abs(pdx) > pr * 1.4f || MathF.Abs(pdy) > pr * 1.4f) continue;

                            float dist = MathF.Sqrt(pdx * pdx + pdy * pdy);
                            float fade = 1f - p.Age / p.Life;
                            if (p.Kind == 0)
                            {
                                float cov = MathF.Exp(-(dist * dist) / MathF.Max(0.8f, pr * pr * 0.42f)) * fade * 0.24f;
                                BlendPixel(ref r, ref g, ref b, 195f, 212f, 222f, cov);
                            }
                            else
                            {
                                float cov = Smooth(pr, 0.1f, dist) * fade;
                                Vector3 sCol = p.Kind == 2 ? ColNominal : ColRed;
                                BlendPixel(ref r, ref g, ref b, sCol.X + 30f, sCol.Y + 30f, sCol.Z + 20f, cov);
                            }
                        }
                    }

                    // 7. Ferro de solda minimalista (não invade a barra térmica inferior).
                    if (_solderingChip >= 0 && y < gTop - 2f)
                    {
                        float tdx = x - tipTex.X;
                        float tdy = y - tipTex.Y;
                        if (tdx > -10f * sAvg && tdx < 28f * sAvg && tdy > -32f * sAvg && tdy < 10f * sAvg)
                        {
                            float dTip = MathF.Sqrt(tdx * tdx + tdy * tdy);
                            float activeT = _chips[_solderingChip].TemperatureC;
                            Vector3 glowCol = activeT > EutecticMaxC
                                ? ColRed
                                : (activeT >= EutecticMinC ? ColNominal : ColAmber);

                            if (_tipOnSocket && dTip < 9f * sAvg)
                            {
                                BlendPixel(ref r, ref g, ref b, glowCol.X, glowCol.Y, glowCol.Z, MathF.Exp(-dTip * (0.30f / sAvg)) * 0.30f);
                            }

                            Vector2 handleEnd = new Vector2(18f * sAvg, -21f * sAvg);
                            float shaftD = DistToSegment(tdx, tdy, 0f, 0f, handleEnd.X, handleEnd.Y);
                            float tProj = Math.Clamp((tdx * handleEnd.X + tdy * handleEnd.Y) / handleEnd.LengthSquared(), 0f, 1f);
                            float width = MathHelper.Lerp(0.9f, 3.1f, tProj) * sAvg;
                            if (shaftD < width + 0.8f)
                            {
                                float cov = Smooth(width + 0.55f, width - 0.45f, shaftD);
                                Vector3 ironCol = tProj > 0.55f
                                    ? new Vector3(44f, 60f, 72f)
                                    : Vector3.Lerp(glowCol, LeadIdle, MathF.Min(1f, tProj * 1.9f));
                                BlendPixel(ref r, ref g, ref b, ironCol.X, ironCol.Y, ironCol.Z, cov * 0.92f);
                            }

                            if (dTip < 2.1f * sAvg)
                            {
                                BlendPixel(ref r, ref g, ref b, 255f, 255f, 255f, Smooth(1.6f * sAvg, 0.45f * sAvg, dTip) * 0.95f);
                            }
                        }
                    }

                    // 8. Barra térmica eutética limpa (único indicador de temperatura).
                    if (y >= gTop - 1.5f && y <= gBot + 1.5f && x >= gLeft - 1.5f && x <= gRight + 1.5f)
                    {
                        float bd = BoxSdf(x - (gLeft + gW * 0.5f), y - gMidY, gW * 0.5f, gHalfH, gHalfH * 0.48f);
                        float inCov = Smooth(0.6f, -0.6f, bd);
                        if (inCov > 0f)
                        {
                            float tn = (x - gLeft) / gW;
                            Vector3 zoneBg = tn < minWinNorm
                                ? ColTrackBg
                                : (tn <= maxWinNorm
                                    ? new Vector3(18f, 52f, 38f)
                                    : new Vector3(54f, 20f, 22f));

                            BlendPixel(ref r, ref g, ref b, zoneBg.X, zoneBg.Y, zoneBg.Z, inCov * 0.96f);

                            if (tn <= activeNorm && activeNorm > 0.005f)
                            {
                                Vector3 fCol = activeNorm < minWinNorm
                                    ? ColCyan
                                    : (activeNorm <= maxWinNorm ? ColNominal : ColRed);
                                float edgeGlow = Smooth(0.055f, 0f, activeNorm - tn) * 0.30f;
                                BlendPixel(
                                    ref r, ref g, ref b,
                                    MathF.Min(255f, fCol.X + edgeGlow * 90f),
                                    MathF.Min(255f, fCol.Y + edgeGlow * 90f),
                                    MathF.Min(255f, fCol.Z + edgeGlow * 90f),
                                    inCov * 0.88f);
                            }

                            // Marcadores limpos da janela verde (183°C / 228°C).
                            float dMin = MathF.Abs(x - (gLeft + gW * minWinNorm));
                            float dMax = MathF.Abs(x - (gLeft + gW * maxWinNorm));
                            if (dMin < 1.15f || dMax < 1.15f)
                            {
                                BlendPixel(ref r, ref g, ref b, ColNominal.X, ColNominal.Y, ColNominal.Z, Smooth(1.05f, 0.25f, MathF.Min(dMin, dMax)) * inCov);
                            }
                        }

                        float border = Smooth(0.95f, 0.2f, MathF.Abs(bd));
                        Vector3 gb = activeTemp > EutecticMaxC
                            ? ColRed
                            : (activeTemp >= EutecticMinC ? ColNominal : SteelEdge);
                        BlendPixel(ref r, ref g, ref b, gb.X, gb.Y, gb.Z, border * 0.88f);
                    }

                    // Flash global sutil em falha.
                    if (_faultFlashTimer > 0f)
                    {
                        BlendPixel(ref r, ref g, ref b, ColRed.X, ColRed.Y, ColRed.Z, (_faultFlashTimer / 0.65f) * 0.14f);
                    }

                    _boardPixels[rowOffset + px] = new Color(
                        (byte)Math.Clamp(r, 0f, 255f),
                        (byte)Math.Clamp(g, 0f, 255f),
                        (byte)Math.Clamp(b, 0f, 255f),
                        (byte)255);
                }
            }
        }

        private void DrawBusBadgePixel(
            ref float r,
            ref float g,
            ref float b,
            ChipUnit chip,
            float bdx,
            float bdy,
            float bd,
            float badgeR,
            float arcR,
            bool draggingThis,
            int turnDir,
            float pulse,
            float sAvg,
            Vector2 arrowTipCw,
            Vector2 cwWingA,
            Vector2 cwWingB,
            Vector2 arrowTipCcw,
            Vector2 ccwWingA,
            Vector2 ccwWingB)
        {
            bool aligned = chip.CurrentOrientation == chip.TargetOrientation;
            bool needRotate = chip.Seated && !chip.Soldered && !aligned;

            Vector3 rimCol;
            if (chip.Soldered || (chip.Seated && aligned)) rimCol = ColNominal;
            else if (needRotate) rimCol = ColAmber;
            else if (draggingThis) rimCol = ColCyan;
            else rimCol = SteelEdge * 0.85f;

            float bgCov = Smooth(badgeR + 0.55f, badgeR - 0.55f, bd);
            if (bgCov > 0f)
            {
                BlendPixel(ref r, ref g, ref b, RecessFill.X, RecessFill.Y, RecessFill.Z, bgCov * 0.96f);
            }

            float rimAlpha = needRotate && _rotateHintTimer > 0f ? 1f : (needRotate ? 0.65f + 0.35f * pulse : 0.85f);
            float rimCov = Smooth(1.05f, 0.25f, MathF.Abs(bd - badgeR));
            BlendPixel(ref r, ref g, ref b, rimCol.X, rimCol.Y, rimCol.Z, rimCov * rimAlpha);

            if (chip.Soldered)
            {
                // Checkmark verde nítido.
                float cr = badgeR * 0.82f;
                float d1 = DistToSegment(bdx, bdy, -0.42f * cr, 0.04f * cr, -0.10f * cr, 0.38f * cr);
                float d2 = DistToSegment(bdx, bdy, -0.10f * cr, 0.38f * cr, 0.44f * cr, -0.32f * cr);
                float dc = MathF.Min(d1, d2);
                BlendPixel(ref r, ref g, ref b, ColNominal.X, ColNominal.Y, ColNominal.Z, Smooth(1.5f * sAvg, 0.45f * sAvg, dc));
            }
            else if (needRotate)
            {
                // Seta circular indicando o lado mais curto para girar (horário ou anti-horário).
                float ang = MathF.Atan2(bdy, bdx);
                float dArc = MathF.Abs(ang) >= 0.62f ? MathF.Abs(bd - arcR) : 99f;
                float dHead = turnDir > 0
                    ? MathF.Min(
                        DistToSegment(bdx, bdy, arrowTipCw.X, arrowTipCw.Y, cwWingA.X, cwWingA.Y),
                        DistToSegment(bdx, bdy, arrowTipCw.X, arrowTipCw.Y, cwWingB.X, cwWingB.Y))
                    : MathF.Min(
                        DistToSegment(bdx, bdy, arrowTipCcw.X, arrowTipCcw.Y, ccwWingA.X, ccwWingA.Y),
                        DistToSegment(bdx, bdy, arrowTipCcw.X, arrowTipCcw.Y, ccwWingB.X, ccwWingB.Y));
                float dIcon = MathF.Min(dArc, dHead);
                BlendPixel(ref r, ref g, ref b, ColAmber.X, ColAmber.Y, ColAmber.Z, Smooth(1.35f * sAvg, 0.38f * sAvg, dIcon));
            }
            else if (chip.Seated && aligned)
            {
                // Ponto verde central sólido: encaixado e pronto para soldar.
                float dotR = badgeR * 0.30f;
                BlendPixel(ref r, ref g, ref b, ColNominal.X, ColNominal.Y, ColNominal.Z, Smooth(dotR + 0.55f, dotR - 0.55f, bd));
            }
            else
            {
                // Chevron apontando para a direita (bandeja -> soquete).
                float cw = badgeR * 0.22f;
                float ch = badgeR * 0.36f;
                float d1 = DistToSegment(bdx, bdy, -cw * 0.6f, -ch, cw, 0f);
                float d2 = DistToSegment(bdx, bdy, cw, 0f, -cw * 0.6f, ch);
                Vector3 chCol = draggingThis ? ColCyan : SteelEdge;
                BlendPixel(ref r, ref g, ref b, chCol.X, chCol.Y, chCol.Z, Smooth(1.25f * sAvg, 0.35f * sAvg, MathF.Min(d1, d2)) * 0.90f);
            }
        }

        private void DrawSocketPixel(
            ref float r,
            ref float g,
            ref float b,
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

            float bd = BoxSdf(dx, dy, sockHalf, sockHalf, 4.0f * sAvg);
            float inCov = Smooth(0.6f, -0.6f, bd);
            if (inCov > 0f)
            {
                BlendPixel(ref r, ref g, ref b, RecessFill.X, RecessFill.Y, RecessFill.Z, inCov * 0.92f);
            }

            // 16 pads dourados (4 por lado) que derretem para estanho conforme aquece.
            float absX = MathF.Abs(dx);
            float absY = MathF.Abs(dy);
            float wet = chip.Soldered ? 1f : chip.WetProgress;
            Vector3 padCol = Vector3.Lerp(PadGold, LeadMolten, wet);
            float padHW = pinHalfW * 1.18f;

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
                BlendPixel(ref r, ref g, ref b, padCol.X, padCol.Y, padCol.Z, padCov * (chip.Soldered ? 0.96f : 0.80f));
            }

            // Prévia fantasma da orientação do chip quando arrastando perto do soquete.
            if (showGhost && !wrongState)
            {
                float cCos = MathF.Cos(chip.VisualAngleRad);
                float cSin = MathF.Sin(chip.VisualAngleRad);
                float glx = dx * cCos + dy * cSin;
                float gly = -dx * cSin + dy * cCos;
                float gd = MathF.Abs(BoxSdf(glx, gly, bodyHalf, bodyHalf, 2.5f * sAvg));
                Vector3 gCol = aligned ? ColNominal : ColAmber;
                BlendPixel(ref r, ref g, ref b, gCol.X, gCol.Y, gCol.Z, Smooth(1.0f, 0.25f, gd) * 0.52f);

                // Barra fantasma do Pino 1 na borda local superior do chip.
                float gBar = BoxSdf(glx, gly + bodyHalf - 2.3f * sAvg, bodyHalf * 0.66f, 1.8f * sAvg, 0.8f * sAvg);
                BlendPixel(ref r, ref g, ref b, gCol.X, gCol.Y, gCol.Z, Smooth(0.6f, -0.5f, gBar) * 0.55f);
            }

            // Borda principal do soquete.
            Vector3 borderCol = wrongState
                ? ColRed
                : (chip.Soldered || (chip.Seated && aligned)
                    ? ColNominal
                    : (draggingThis
                        ? ColCyan
                        : (chip.Seated ? ColAmber : ColNominal * 0.72f)));

            float borderAlpha = (draggingThis || (chip.Seated && !aligned)) ? (0.58f + 0.42f * pulse) : 0.90f;
            float borderThickness = chip.Soldered || (chip.Seated && aligned) ? 1.45f * sAvg : 1.15f * sAvg;
            BlendPixel(ref r, ref g, ref b, borderCol.X, borderCol.Y, borderCol.Z, Smooth(borderThickness, 0.25f, MathF.Abs(bd)) * borderAlpha);

            // Barra-chave externa larga do soquete (sempre visível mesmo com o chip encaixado).
            float tAng = chip.TargetOrientation * MathHelper.PiOver2;
            float tCos = MathF.Cos(tAng);
            float tSin = MathF.Sin(tAng);
            float lx = dx * tCos + dy * tSin;
            float ly = -dx * tSin + dy * tCos;

            float keyBarY = -(sockHalf + 2.4f * sAvg);
            float keyBarD = BoxSdf(lx, ly - keyBarY, keyHalfW, 1.8f * sAvg, 1.1f * sAvg);
            if (keyBarD < 1.2f)
            {
                Vector3 kCol = wrongState ? ColRed : ColNominal;
                float kAlpha = (chip.Seated && !aligned) ? (0.62f + 0.38f * pulse) : 0.98f;
                BlendPixel(ref r, ref g, ref b, kCol.X, kCol.Y, kCol.Z, Smooth(0.65f, -0.55f, keyBarD) * kAlpha);
            }

            // Triângulo apontando para dentro, destacando a face de encaixe do Pino 1.
            float triTipY = -(sockHalf - 1.2f * sAvg);
            float triH = 3.8f * sAvg;
            float ty = (triTipY - ly) / triH; // 0 na ponta, 1 na base
            if (ty >= -0.1f && ty <= 1.1f)
            {
                float maxHW = MathF.Max(0f, ty) * (3.2f * sAvg);
                float triCov = Smooth(maxHW + 0.5f, maxHW - 0.5f, MathF.Abs(lx))
                             * Smooth(-0.08f, 0.08f, ty)
                             * Smooth(1.06f, 0.90f, ty);
                Vector3 tCol = wrongState ? ColRed : ColNominal;
                BlendPixel(ref r, ref g, ref b, tCol.X, tCol.Y, tCol.Z, triCov * 0.96f);
            }

            // X vermelho grande e inconfundível sobre o soquete errado.
            if (wrongState)
            {
                float xr = bodyHalf * 0.72f;
                float dX = MathF.Min(
                    DistToSegment(dx, dy, -xr, -xr, xr, xr),
                    DistToSegment(dx, dy, -xr, xr, xr, -xr));
                BlendPixel(ref r, ref g, ref b, ColRed.X, ColRed.Y, ColRed.Z, Smooth(2.2f * sAvg, 0.7f * sAvg, dX));
            }

            // Flash curto de feedback ao soldar ou errar.
            if (chip.FlashTimer > 0f)
            {
                float fk = (chip.FlashTimer / 0.50f) * 0.30f;
                Vector3 fc = chip.Soldered ? ColNominal : ColRed;
                BlendPixel(ref r, ref g, ref b, fc.X, fc.Y, fc.Z, inCov * fk);
            }
        }

        private void DrawChipPixel(
            ref float r,
            ref float g,
            ref float b,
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
            float shOff = MathHelper.Lerp(1.8f, 6.2f, lift) * sAvg;
            float shBlur = MathHelper.Lerp(2.8f, 6.0f, lift) * sAvg;
            float slx = (dx - shOff) * cosA + (dy - shOff * 1.15f) * sinA;
            float sly = -(dx - shOff) * sinA + (dy - shOff * 1.15f) * cosA;
            float sd = BoxSdf(slx, sly, bodyHalf + 0.8f * sAvg, bodyHalf + 0.8f * sAvg, 3.0f * sAvg);
            if (sd < shBlur)
            {
                float sh = Smooth(shBlur, -1.0f, sd) * MathHelper.Lerp(0.40f, 0.52f, lift);
                r *= 1f - sh;
                g *= 1f - sh;
                b *= 1f - sh;
            }

            // Halo térmico discreto ao redor do chip quando está aquecido.
            if (chip.TemperatureC > 85f)
            {
                float heatNorm = Math.Clamp((chip.TemperatureC - 85f) / 180f, 0f, 1f);
                float distBody = MathF.Sqrt(dx * dx + dy * dy);
                float glow = MathF.Exp(-MathF.Max(0f, distBody - bodyHalf * 0.72f) * (0.20f / sAvg)) * heatNorm * 0.36f;
                Vector3 gc = chip.TemperatureC > EutecticMaxC
                    ? ColRed
                    : (chip.TemperatureC >= EutecticMinC ? ColNominal : ColAmber);
                BlendPixel(ref r, ref g, ref b, gc.X, gc.Y, gc.Z, glow);
            }

            float lx = dx * cosA + dy * sinA;
            float ly = -dx * sinA + dy * cosA;
            float absLx = MathF.Abs(lx);
            float absLy = MathF.Abs(ly);

            // 16 terminais metálicos largos (4 por lado).
            float wet = chip.Soldered ? 1f : chip.WetProgress;
            Vector3 pinCol = chip.TemperatureC > EutecticMaxC
                ? Vector3.Lerp(ColAmber, ColRed, Math.Clamp((chip.TemperatureC - EutecticMaxC) / 38f, 0f, 1f))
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
                BlendPixel(ref r, ref g, ref b, pinCol.X, pinCol.Y, pinCol.Z, pinCov);
            }

            // Corpo epóxi esculpido.
            float bodyD = BoxSdf(lx, ly, bodyHalf, bodyHalf, 2.8f * sAvg);
            float bodyCov = Smooth(0.6f, -0.6f, bodyD);
            if (bodyCov > 0f)
            {
                float grad = Math.Clamp((lx + ly) / (bodyHalf * 2.8f) + 0.5f, 0f, 1f);
                float er = MathHelper.Lerp(EpoxyTop.X, EpoxyBot.X, grad);
                float eg = MathHelper.Lerp(EpoxyTop.Y, EpoxyBot.Y, grad);
                float eb = MathHelper.Lerp(EpoxyTop.Z, EpoxyBot.Z, grad);

                // Verde quando alinhado/soldado, vermelho se superaqueceu, âmbar se desalinhado.
                Vector3 keyCol = chip.Soldered
                    ? ColNominal
                    : (chip.TemperatureC > EutecticMaxC
                        ? ColRed
                        : (aligned ? ColNominal : ColAmber));

                // Barra-chave larga ao longo de toda a face de Pino 1 (ly = -bodyHalf).
                float barY = -bodyHalf + 2.5f * sAvg;
                float barD = BoxSdf(lx, ly - barY, bodyHalf * 0.72f, 1.85f * sAvg, 0.9f * sAvg);
                if (barD < 1.0f)
                {
                    BlendPixel(ref er, ref eg, ref eb, keyCol.X, keyCol.Y, keyCol.Z, Smooth(0.6f, -0.5f, barD));
                }

                // Ponto brilhante central de Pino 1 na borda da barra-chave.
                float pipD = MathF.Sqrt(lx * lx + (ly - barY) * (ly - barY));
                if (pipD < 2.2f * sAvg)
                {
                    BlendPixel(ref er, ref eg, ref eb, 240f, 255f, 248f, Smooth(1.5f * sAvg, 0.5f * sAvg, pipD) * 0.85f);
                }

                // Contorno limpo de status ao redor da face superior do chip.
                float edgeCov = Smooth(1.25f * sAvg, 0.30f, MathF.Abs(bodyD + 0.45f));
                BlendPixel(ref er, ref eg, ref eb, keyCol.X, keyCol.Y, keyCol.Z, edgeCov * 0.92f);

                BlendPixel(ref r, ref g, ref b, er, eg, eb, bodyCov);
            }
        }

        private Vector2 ToTex(Vector2 screenPt, float sx, float sy)
            => new Vector2((screenPt.X - _boardInner.X) * sx, (screenPt.Y - _boardInner.Y) * sy);

        private static float BoxSdf(float px, float py, float hx, float hy, float r)
        {
            float qx = MathF.Abs(px) - hx + r;
            float qy = MathF.Abs(py) - hy + r;
            return MathF.Sqrt(MathF.Max(qx, 0f) * MathF.Max(qx, 0f) + MathF.Max(qy, 0f) * MathF.Max(qy, 0f))
                 + MathF.Min(MathF.Max(qx, qy), 0f) - r;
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

            int pad = Si(5);
            int headerH = Math.Max(15, Si(17));

            _boardRect = new Rectangle(
                canvas.X + pad,
                canvas.Y + headerH,
                Math.Max(MinTexSize + 2, canvas.Width - pad * 2),
                Math.Max(MinTexSize + 2, canvas.Height - headerH - pad));

            _boardInner = new Rectangle(
                _boardRect.X + 1,
                _boardRect.Y + 1,
                Math.Max(MinTexSize, _boardRect.Width - 2),
                Math.Max(MinTexSize, _boardRect.Height - 2));

            int gaugeH = Math.Clamp((int)(_boardInner.Height * 0.135f), Si(16), Si(23));
            int gaugePadX = Si(10);
            int gaugePadBot = Si(7);
            _gaugeRect = new Rectangle(
                _boardInner.X + gaugePadX,
                _boardInner.Bottom - gaugePadBot - gaugeH,
                Math.Max(Si(40), _boardInner.Width - gaugePadX * 2),
                gaugeH);

            int workTop = _boardInner.Y + Si(10);
            int workBottom = _gaugeRect.Y - Si(8);
            int workH = Math.Max(Si(68), workBottom - workTop);

            int labelH = Math.Max(10, Si(12));
            int rowGap = Math.Max(8, Si(12));
            int maxByHeight = (workH - labelH * 2 - rowGap) / 2;
            int maxByWidth = (int)(_boardInner.Width * 0.22f);
            _slotSize = Math.Clamp(Math.Min(maxByHeight, maxByWidth), Si(32), Si(56));

            int totalRowsH = _slotSize * 2 + labelH * 2 + rowGap;
            int row0Y = workTop + Math.Max(0, (workH - totalRowsH) / 2);
            int row1Y = row0Y + _slotSize + labelH + rowGap;

            int sideMargin = Math.Clamp((int)(_boardInner.Width * 0.11f), Si(12), Si(36));
            int trayX = _boardInner.X + sideMargin;
            int sockX = _boardInner.Right - sideMargin - _slotSize;

            _trayRects[0] = new Rectangle(trayX, row0Y, _slotSize, _slotSize);
            _trayRects[1] = new Rectangle(trayX, row1Y, _slotSize, _slotSize);

            _socketRects[0] = new Rectangle(sockX, row0Y, _slotSize, _slotSize);
            _socketRects[1] = new Rectangle(sockX, row1Y, _slotSize, _slotSize);
        }
    }
}
#endif