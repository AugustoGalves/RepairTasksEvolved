#if CLIENT
using System;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using RepairTasksEvolved.Client.UI;

namespace RepairTasksEvolved.Client.Minigames.Implementations.OxygenGenerator
{
    public sealed class O2SealLeaksMinigame : RepairMinigameBase
    {
        private struct Particle
        {
            public bool Active;
            public Vector2 Pos;
            public Vector2 Vel;
            public float Age;
            public float Life;
            public float Size;
            public byte Kind; // 0 = lasca junta, 1 = névoa solvente, 2 = centelha ok, 3 = faísca erro, 4 = vapor alívio
        }

        private const int ChunkCount = 12;
        private const float GaugeMaxBar = 25.0f;
        private const float TargetMinBar = 18.5f;
        private const float TargetMaxBar = 22.5f;
        private const float ReliefTriggerBar = 23.0f;
        private const float HoldDurationSec = 1.5f;
        private const float InvSqrt2 = 0.70710678f;

        private const float GaugeMinAng = -2.3561945f; // -135° (7h30)
        private const float GaugeMaxAng = 2.3561945f;  // +135° (4h30)
        private const float GaugeSpanAng = GaugeMaxAng - GaugeMinAng;

        // Resolução nativa alta (1:1 em painéis grandes sem esticar/borrar).
        private const int MaxTexWidth = 960;
        private const int MaxTexHeight = 540;
        private const int MinTexSize = 24;
        private const int MaxParticles = 36;

        // Direções dos 4 parafusos em 45°: #1 TL, #2 TR, #3 BR, #4 BL.
        private static readonly Vector2[] BoltDirs =
        {
            new(-InvSqrt2, -InvSqrt2),
            new( InvSqrt2, -InvSqrt2),
            new( InvSqrt2,  InvSqrt2),
            new(-InvSqrt2,  InvSqrt2)
        };

        // Ângulo inicial da chave catraca (giro de +90° CW permanece sobre o flange).
        private static readonly float[] WrenchBaseAngles =
        {
            0f,
            MathHelper.PiOver2,
            MathF.PI,
            -MathHelper.PiOver2
        };

        private static readonly float[] ChunkCos = new float[ChunkCount];
        private static readonly float[] ChunkSin = new float[ChunkCount];
        private static readonly float[] ChunkSeed = new float[ChunkCount];

        // Labels fixos do manômetro analógico (zero alocação).
        private static readonly int[] GaugeMajorVals = { 5, 10, 15, 20 };
        private static readonly string[] GaugeMajorStrs = { "5", "10", "15", "20" };
        private static readonly string[] BoltIndexStrs = { "1", "2", "3", "4" };
        private static readonly string[] StepLabelFallbacks = { "SCRAPE", "DEGREASE", "PTFE", "TORQUE", "TEST" };
        private static readonly string[] StepLabelKeys =
        {
            "rte.ui.o2_seal.step_0",
            "rte.ui.o2_seal.step_1",
            "rte.ui.o2_seal.step_2",
            "rte.ui.o2_seal.step_3",
            "rte.ui.o2_seal.step_4"
        };

        static O2SealLeaksMinigame()
        {
            for (int i = 0; i < ChunkCount; i++)
            {
                float a = -MathHelper.PiOver2 + (i / (float)ChunkCount) * MathHelper.TwoPi;
                ChunkCos[i] = MathF.Cos(a);
                ChunkSin[i] = MathF.Sin(a);
                ChunkSeed[i] = 0.76f + 0.24f * MathF.Sin(i * 2.37f + 0.9f);
            }
        }

        // Cache estático double-buffered: nunca chama SetData() na textura enfileirada no SpriteBatch.
        private static GraphicsDevice _consoleDevice;
        private static readonly Texture2D[] _consoleTextures = new Texture2D[2];
        private static Color[] _consolePixels;
        private static int _consoleTexW;
        private static int _consoleTexH;
        private static int _consoleBufIndex;

        // Scratch arrays para renderização rápida de partículas sem alocar por frame.
        private readonly float[] _pTexX = new float[MaxParticles];
        private readonly float[] _pTexY = new float[MaxParticles];
        private readonly float[] _pRad = new float[MaxParticles];
        private readonly float[] _pFade = new float[MaxParticles];
        private readonly byte[] _pKind = new byte[MaxParticles];

        // 0 = raspar crosta, 1 = desengraxar óleo, 2 = assentar PTFE (auto-equipado), 3 = torque em cruz, 4 = válvula/teste 20 bar
        private int _stage;
        private readonly float[] _crustAmount = new float[ChunkCount];
        private readonly float[] _oilAmount = new float[ChunkCount];
        private int _crustLeft;
        private int _oilLeft;

        // Etapa 2: anel de PTFE equipado automaticamente na mão do jogador.
        private Vector2 _ptfePos;
        private float _ptfePopAnim;
        private float _ptfeSeatAnim;
        private float _ptfeNudgeTimer;
        private bool _ptfeSnapped;
        private bool _ptfeSnappedPreview;
        private bool _ptfeRequireFreshClick;

        // Etapa 3: torque progressivo em cruz com chave catraca física.
        private readonly bool[] _boltTorqued = new bool[4];
        private readonly float[] _boltTorque = new float[4];
        private readonly int[] _boltTickStage = new int[4];
        private readonly float[] _boltErrorTimer = new float[4];
        private readonly float[] _boltCompressAnim = new float[4];
        private int _activeBolt = -1;
        private int _hoveredBolt = -1;
        private int _torquedCount;
        private int _lastBolt = -1;
        private float _wrenchRecoilTimer;
        private int _recoilBolt = -1;

        // Etapa 4: válvula de esfera, tubo dobrado inox, manômetro analógico e varredura de espuma.
        private bool _valveHeld;
        private float _valveOpenVisual;
        private float _pressureBar;
        private float _lockedPressureBar;
        private bool _leakScanActive;
        private float _leakScanTimer;
        private float _flowPhase;
        private float _reliefBurstTimer;
        private float _reliefLift;
        private float _ventSpawnAccum;
        private float _audioAirCooldown;
        private float _audioScrapeCooldown;
        private bool _hoverValve;

        // Rastreamento contínuo do mouse (sem depender de override OnMouseUp).
        private bool _pointerDown;
        private bool _hasPrevMouse;
        private Vector2 _cursorScreen;
        private Vector2 _prevCursorScreen;
        private bool _toolContactActive;
        private float _toolJitter;

        // Partículas físicas.
        private readonly Particle[] _particles = new Particle[MaxParticles];
        private int _activeParticleCount;
        private int _particleCursor;

        // Geometria de layout.
        private Rectangle _consoleRect = Rectangle.Empty;
        private Rectangle _consoleInner = Rectangle.Empty;
        private Rectangle _stripRect = Rectangle.Empty;
        private readonly Rectangle[] _stripCells = new Rectangle[5];
        private Rectangle _manifoldRect = Rectangle.Empty;
        private Vector2 _flangeCenter;
        private float _flangeRadius;
        private float _boltCircleRadius;
        private float _boltRadius;
        private float _gasketInnerRadius;
        private float _gasketOuterRadius;
        private float _boreRadius;
        private readonly Vector2[] _boltCenters = new Vector2[4];
        private readonly Vector2[] _boltLabelPos = new Vector2[4];
        private Vector2 _reliefBasePos;
        private Vector2 _reliefVentPos;

        private Vector2 _gaugeCenter;
        private float _gaugeRadius;
        private Vector2 _valveCenter;
        private float _valveHalfW;
        private float _valveHalfH;
        private Vector2 _pipeValveEnd;
        private Vector2 _pipeFlangeEnd;
        private float _pipeElbowX;
        private float _pipeHalfH;
        private float _pipeArcR;

        // Estado geral e tentativas.
        private float _elapsed;
        private float _faultFlashTimer;
        private float _shakeTimer;
        private float _endTimer;
        private bool _isEnding;
        private bool _endIsSuccess;
        private int _maxAttempts;
        private int _attemptsLeft;
        private string _transientMsg = "";
        private float _transientTimer;

        // Cache de strings (zero alocação por frame).
        private int _lastTextHash = int.MinValue;
        private string _gaugeText = "0.0";
        private string _boreText = "";
        private string _headerText = "";

        // Controle inteligente de invalidação SDF.
        private bool _consoleDirty = true;
        private float _lastRenderAnimTime;
        private int _lastRenderFlags = -1;
        private Vector2 _lastRenderCursor = new(-9999f, -9999f);
        private float _lastRenderPressure = -1f;
        private float _lastRenderValve = -1f;
        private float _lastRenderPtfePop = -1f;
        private float _lastRenderPtfeSeat = -1f;
        private float _lastRenderCrustSum = -1f;
        private float _lastRenderOilSum = -1f;
        private float _lastRenderTorqueSum = -1f;

        // Paleta industrial naval limpa (alto contraste e metal 3D suave).
        private static readonly Vector3 PanelCenter = new(16f, 31f, 40f);
        private static readonly Vector3 PanelEdge = new(9f, 18f, 24f);
        private static readonly Vector3 SubPanelBg = new(11f, 22f, 29f);
        private static readonly Vector3 RecessBg = new(6f, 12f, 17f);
        private static readonly Vector3 StripBg = new(10f, 19f, 25f);

        private static readonly Vector3 FlangeTop = new(74f, 90f, 102f);
        private static readonly Vector3 FlangeBot = new(33f, 43f, 52f);
        private static readonly Vector3 SteelEdge = new(88f, 110f, 124f);
        private static readonly Vector3 SteelBright = new(196f, 216f, 228f);
        private static readonly Vector3 BrassTop = new(198f, 162f, 92f);
        private static readonly Vector3 BrassDark = new(112f, 84f, 42f);
        private static readonly Vector3 BoreBg = new(7f, 14f, 19f);
        private static readonly Vector3 PipeWall = new(44f, 62f, 74f);
        private static readonly Vector3 PipeSheen = new(110f, 136f, 152f);

        // Paleta aprimorada para junta queimada / crosta oxidada.
        private static readonly Vector3 OldGasketChar = new(42f, 24f, 14f);
        private static readonly Vector3 OldGasketDark = new(98f, 50f, 24f);
        private static readonly Vector3 OldGasketMid = new(156f, 86f, 38f);
        private static readonly Vector3 OldGasketLight = new(198f, 126f, 62f);

        private static readonly Vector3 OilDark = new(78f, 66f, 24f);
        private static readonly Vector3 OilLight = new(176f, 152f, 58f);
        private static readonly Vector3 PtfeWhite = new(236f, 246f, 252f);
        private static readonly Vector3 PtfeShade = new(168f, 192f, 206f);
        private static readonly Vector3 PtfeSealed = new(168f, 240f, 202f);

        private static readonly Vector3 ScraperHandleTop = new(218f, 128f, 48f);
        private static readonly Vector3 ScraperHandleBot = new(146f, 74f, 24f);

        // Chave catraca de alto contraste (cromado claro + cabo amarelo industrial).
        private static readonly Vector3 WrenchChrome = new(214f, 226f, 236f);
        private static readonly Vector3 WrenchShade = new(116f, 132f, 146f);
        private static readonly Vector3 WrenchGripTop = new(246f, 194f, 54f);
        private static readonly Vector3 WrenchGripBot = new(186f, 124f, 24f);
        private static readonly Vector3 WrenchOutline = new(8f, 12f, 16f);

        private static readonly Vector3 ValveRedTop = new(224f, 84f, 74f);
        private static readonly Vector3 ValveRedBot = new(148f, 40f, 36f);

        private static readonly Vector3 ColNominal = new(78f, 224f, 142f);
        private static readonly Vector3 ColCyan = new(78f, 206f, 234f);
        private static readonly Vector3 ColAmber = new(244f, 184f, 68f);
        private static readonly Vector3 ColRed = new(236f, 84f, 76f);

        private static readonly Color PipEmptyCol = new(40, 54, 64, 210);
        private static readonly Color ShadowTextCol = new(4, 8, 12, 235);
        private static readonly Color FaultRed = new(236, 84, 76);

        private int ExpectedOppositeBolt =>
            (_stage == 3 && (_torquedCount % 2 == 1) && _lastBolt >= 0)
                ? (_lastBolt + 2) % 4
                : -1;

        protected override void OnInitialize()
        {
            _stage = 0;
            for (int i = 0; i < ChunkCount; i++)
            {
                _crustAmount[i] = 1f;
                _oilAmount[i] = 1f;
            }
            _crustLeft = ChunkCount;
            _oilLeft = ChunkCount;

            _ptfePopAnim = 0f;
            _ptfeSeatAnim = 0f;
            _ptfeNudgeTimer = 0f;
            _ptfeSnapped = false;
            _ptfeSnappedPreview = false;
            _ptfeRequireFreshClick = false;

            Array.Clear(_boltTorqued, 0, 4);
            Array.Clear(_boltTorque, 0, 4);
            Array.Clear(_boltTickStage, 0, 4);
            Array.Clear(_boltErrorTimer, 0, 4);
            Array.Clear(_boltCompressAnim, 0, 4);
            _activeBolt = -1;
            _hoveredBolt = -1;
            _torquedCount = 0;
            _lastBolt = -1;
            _wrenchRecoilTimer = 0f;
            _recoilBolt = -1;

            _valveHeld = false;
            _valveOpenVisual = 0f;
            _pressureBar = 0f;
            _lockedPressureBar = 0f;
            _leakScanActive = false;
            _leakScanTimer = 0f;
            _flowPhase = 0f;
            _reliefBurstTimer = 0f;
            _reliefLift = 0f;
            _ventSpawnAccum = 0f;
            _audioAirCooldown = 0f;
            _audioScrapeCooldown = 0f;
            _hoverValve = false;

            _pointerDown = false;
            _hasPrevMouse = false;
            _toolContactActive = false;
            _toolJitter = 0f;

            Array.Clear(_particles, 0, _particles.Length);
            _activeParticleCount = 0;
            _particleCursor = 0;

            _elapsed = 0f;
            _faultFlashTimer = 0f;
            _shakeTimer = 0f;
            _endTimer = 0f;
            _isEnding = false;
            _endIsSuccess = false;
            _transientMsg = "";
            _transientTimer = 0f;

            _maxAttempts = Context.EffectiveSkillFactor >= 0.50f ? 3 : 2;
            _attemptsLeft = _maxAttempts;

            _lastTextHash = int.MinValue;
            _lastRenderFlags = -1;
            _consoleDirty = true;
            UpdateTextCaches();
        }

        public override void Update(float deltaTime, Rectangle canvasRect, Vector2 mousePos)
        {
            float dt = Math.Clamp(deltaTime, 0f, 0.1f);
            _elapsed += dt;

            UpdateLayout(canvasRect);

            if (!_hasPrevMouse)
            {
                _prevCursorScreen = mousePos;
                _cursorScreen = mousePos;
                _hasPrevMouse = true;
            }
            else
            {
                _prevCursorScreen = _cursorScreen;
                _cursorScreen = mousePos;
            }

            if (_faultFlashTimer > 0f) _faultFlashTimer = MathF.Max(0f, _faultFlashTimer - dt);
            if (_shakeTimer > 0f) _shakeTimer = MathF.Max(0f, _shakeTimer - dt);
            if (_wrenchRecoilTimer > 0f) _wrenchRecoilTimer = MathF.Max(0f, _wrenchRecoilTimer - dt);
            if (_reliefBurstTimer > 0f) _reliefBurstTimer = MathF.Max(0f, _reliefBurstTimer - dt);
            if (_ptfeNudgeTimer > 0f) _ptfeNudgeTimer = MathF.Max(0f, _ptfeNudgeTimer - dt);
            if (_audioAirCooldown > 0f) _audioAirCooldown = MathF.Max(0f, _audioAirCooldown - dt);
            if (_audioScrapeCooldown > 0f) _audioScrapeCooldown = MathF.Max(0f, _audioScrapeCooldown - dt);

            float targetLift = _reliefBurstTimer > 0f ? 1f : 0f;
            _reliefLift += (targetLift - _reliefLift) * (1f - MathF.Exp(-18f * dt));

            if (_transientTimer > 0f)
            {
                _transientTimer = MathF.Max(0f, _transientTimer - dt);
                if (_transientTimer <= 0f) _transientMsg = "";
            }

            for (int i = 0; i < 4; i++)
            {
                if (_boltErrorTimer[i] > 0f) _boltErrorTimer[i] = MathF.Max(0f, _boltErrorTimer[i] - dt);
                float targetComp = _boltTorqued[i] ? 1f : _boltTorque[i] * 0.48f;
                float diff = targetComp - _boltCompressAnim[i];
                _boltCompressAnim[i] = MathF.Abs(diff) < 0.004f ? targetComp : _boltCompressAnim[i] + diff * (1f - MathF.Exp(-15f * dt));
            }

            // Detecta soltar do botão esquerdo sem exigir override OnMouseUp.
            bool leftDown = Mouse.GetState().LeftButton == ButtonState.Pressed;
            if (_pointerDown && !leftDown)
            {
                HandlePointerRelease();
                _pointerDown = false;
            }

            UpdateParticles(dt);

            if (_isEnding)
            {
                _endTimer -= dt;
                if (_endTimer <= 0f)
                {
                    if (_endIsSuccess) CompleteSuccess();
                    else CompleteFailure();
                }
                UpdateTextCaches();
                return;
            }

            _toolContactActive = false;
            UpdateHoverState(mousePos);

            switch (_stage)
            {
                case 0:
                    UpdateScrapeStage(dt, mousePos);
                    break;
                case 1:
                    UpdateDegreaseStage(dt, mousePos);
                    break;
                case 2:
                    UpdatePtfeStage(dt, mousePos);
                    break;
                case 3:
                    UpdateTorqueStage(dt);
                    break;
                case 4:
                    UpdateValveTestStage(dt);
                    break;
            }

            UpdateTextCaches();
        }

        private void UpdateHoverState(Vector2 mousePos)
        {
            _hoveredBolt = -1;
            _hoverValve = false;

            if (_stage == 3)
            {
                float hitR = _boltRadius + S(8f);
                float bestSq = hitR * hitR;
                for (int i = 0; i < 4; i++)
                {
                    if (_boltTorqued[i]) continue;
                    float dSq = Vector2.DistanceSquared(mousePos, _boltCenters[i]);
                    if (dSq <= bestSq)
                    {
                        bestSq = dSq;
                        _hoveredBolt = i;
                    }
                }
            }
            else if (_stage == 4 && !_leakScanActive)
            {
                _hoverValve = IsOverValve(mousePos);
            }
        }

        private bool IsOverValve(Vector2 pos)
        {
            Rectangle hit = new Rectangle(
                (int)(_valveCenter.X - _valveHalfW - S(7f)),
                (int)(_valveCenter.Y - _valveHalfH - S(9f)),
                (int)((_valveHalfW + S(7f)) * 2f),
                (int)((_valveHalfH + S(9f)) * 2f));
            return hit.Contains(pos);
        }

        public override void OnMouseDown(MinigameMouseButton button, Vector2 mousePos, Rectangle canvasRect)
        {
            if (_isEnding || button != MinigameMouseButton.Left) return;

            UpdateLayout(canvasRect);
            _pointerDown = true;
            _cursorScreen = mousePos;
            _prevCursorScreen = mousePos;
            _hasPrevMouse = true;
            _consoleDirty = true;

            if (_stage == 2)
            {
                if (_ptfeRequireFreshClick) return;

                if (_ptfeSnappedPreview || Vector2.Distance(mousePos, _flangeCenter) <= _flangeRadius * 1.05f)
                {
                    SeatPtfeRing();
                }
                else
                {
                    _ptfeNudgeTimer = 0.55f;
                    Context.Audio.PlayDialTick();
                    ShowTransient(T("rte.ui.o2_seal.msg_center_ptfe", "CLICK ON FLANGE TO SEAT PTFE"), 0.85f);
                }
                return;
            }

            if (_stage == 3)
            {
                int clicked = FindBoltAt(mousePos);
                if (clicked >= 0)
                {
                    int expected = ExpectedOppositeBolt;
                    if (expected >= 0 && clicked != expected)
                    {
                        TriggerWrongBolt(clicked);
                        return;
                    }

                    _activeBolt = clicked;
                    Context.Audio.PlayDialTick();
                }
                return;
            }

            if (_stage == 4 && !_leakScanActive && IsOverValve(mousePos))
            {
                _valveHeld = true;
                Context.Audio.PlaySwitchToggle();
            }
        }

        private void HandlePointerRelease()
        {
            _consoleDirty = true;

            if (_stage == 2 && _ptfeRequireFreshClick)
            {
                _ptfeRequireFreshClick = false;
                return;
            }

            if (_stage == 3 && _activeBolt >= 0)
            {
                _activeBolt = -1;
                return;
            }

            if (_stage == 4 && _valveHeld)
            {
                _valveHeld = false;
                if (_pressureBar >= TargetMinBar && _pressureBar <= TargetMaxBar)
                {
                    _leakScanActive = true;
                    _leakScanTimer = 0f;
                    _lockedPressureBar = _pressureBar;
                    Context.Audio.PlayWireSnap();
                }
                else if (_pressureBar > TargetMaxBar)
                {
                    TriggerOverpressureVent();
                }
                else
                {
                    Context.Audio.PlaySwitchToggle();
                    ShowTransient(T("rte.ui.o2_seal.msg_low_press", "HOLD VALVE TO 20 BAR"), 0.85f);
                }
            }
        }

        private void TriggerOverpressureVent()
        {
            _reliefBurstTimer = 0.85f;
            _pressureBar = 14.5f;
            _shakeTimer = 0.22f;
            SpawnReliefBurst(16);
            Context.Audio.PlayLiquidOrAir();
            ShowTransient(T("rte.ui.o2_seal.msg_overpress", "OVERPRESSURE! VENTED"), 1.0f);
        }

        private void SeatPtfeRing()
        {
            _ptfePos = _flangeCenter;
            _ptfeSnapped = true;
            _ptfeSnappedPreview = false;
            _ptfeSeatAnim = 0f;
            _stage = 3;
            Context.Audio.PlayWireSnap();
            SpawnRingBurst(14, 2);
            _consoleDirty = true;
        }

        protected override void OnConfirmShortcut()
        {
            // Interação física direta com o mouse: ignora Enter para evitar pular/errar etapas.
        }

        private void UpdateScrapeStage(float dt, Vector2 mousePos)
        {
            if (!_pointerDown) return;

            float ringR = 0.5f * (_gasketInnerRadius + _gasketOuterRadius);
            float hitR = (_gasketOuterRadius - _gasketInnerRadius) * 1.45f + S(10f);
            Vector2 moveVec = _cursorScreen - _prevCursorScreen;
            float moveSpeed = moveVec.Length();

            int removedNow = 0;
            for (int i = 0; i < ChunkCount; i++)
            {
                if (_crustAmount[i] <= 0f) continue;

                Vector2 chunkPos = _flangeCenter + new Vector2(ChunkCos[i], ChunkSin[i]) * ringR;
                float d = DistToSegment(chunkPos.X, chunkPos.Y, _prevCursorScreen.X, _prevCursorScreen.Y, mousePos.X, mousePos.Y);
                if (d <= hitR)
                {
                    _toolContactActive = true;
                    float wear = moveSpeed > 0.5f ? (0.45f + moveSpeed * 0.048f) : (2.75f * dt);
                    _crustAmount[i] = MathF.Max(0f, _crustAmount[i] - wear);

                    if (_crustAmount[i] <= 0.02f)
                    {
                        _crustAmount[i] = 0f;
                        _crustLeft--;
                        removedNow++;
                        SpawnScrapeFlakes(chunkPos, moveVec, 3);
                    }
                    else if (_audioScrapeCooldown <= 0f && Rng.Next(0, 3) == 0)
                    {
                        SpawnScrapeFlakes(chunkPos, moveVec, 1);
                    }
                }
            }

            if (_toolContactActive)
            {
                _toolJitter = MathF.Sin(_elapsed * 58f) * S(1.0f);
                if (_audioScrapeCooldown <= 0f)
                {
                    Context.Audio.PlayDialTick();
                    _audioScrapeCooldown = removedNow > 0 ? 0.065f : 0.135f;
                }
            }
            else
            {
                _toolJitter = 0f;
            }

            if (_crustLeft <= 0)
            {
                _stage = 1;
                Context.Audio.PlayWireSnap();
                SpawnRingBurst(12, 2);
                _consoleDirty = true;
            }
        }

        private void UpdateDegreaseStage(float dt, Vector2 mousePos)
        {
            if (!_pointerDown) return;

            float ringR = 0.5f * (_gasketInnerRadius + _gasketOuterRadius);
            float hitR = (_gasketOuterRadius - _gasketInnerRadius) * 1.65f + S(12f);
            Vector2 moveVec = _cursorScreen - _prevCursorScreen;
            float moveSpeed = moveVec.Length();

            for (int i = 0; i < ChunkCount; i++)
            {
                if (_oilAmount[i] <= 0f) continue;

                Vector2 patchPos = _flangeCenter + new Vector2(ChunkCos[i], ChunkSin[i]) * ringR;
                float d = DistToSegment(patchPos.X, patchPos.Y, _prevCursorScreen.X, _prevCursorScreen.Y, mousePos.X, mousePos.Y);
                if (d <= hitR)
                {
                    _toolContactActive = true;
                    float clean = (moveSpeed > 0.5f ? 0.28f : 0f) + 3.9f * dt;
                    _oilAmount[i] = MathF.Max(0f, _oilAmount[i] - clean);

                    if (_oilAmount[i] <= 0.03f)
                    {
                        _oilAmount[i] = 0f;
                        _oilLeft--;
                        SpawnSolventMist(patchPos, 2);
                    }
                }
            }

            if (_toolContactActive)
            {
                if (Rng.Next(0, 2) == 0) SpawnSolventMist(mousePos, 1);
                if (_audioAirCooldown <= 0f)
                {
                    Context.Audio.PlayLiquidOrAir();
                    _audioAirCooldown = 0.15f;
                }
            }

            if (_oilLeft <= 0)
            {
                // Equipa automaticamente o anel novo de PTFE na mão do jogador!
                _stage = 2;
                _ptfePopAnim = 0f;
                _ptfeSnapped = false;
                _ptfeRequireFreshClick = _pointerDown;
                _ptfePos = _flangeCenter + new Vector2(S(14f), -S(14f));
                Context.Audio.PlayWireSnap();
                SpawnRingBurst(12, 2);
                _consoleDirty = true;
            }
        }

        private void UpdatePtfeStage(float dt, Vector2 mousePos)
        {
            if (_ptfePopAnim < 1f)
            {
                _ptfePopAnim = MathF.Min(1f, _ptfePopAnim + dt * 4.5f);
            }

            float distToFlange = Vector2.Distance(mousePos, _flangeCenter);
            _ptfeSnappedPreview = distToFlange <= _flangeRadius * 0.78f;

            Vector2 target = _ptfeSnappedPreview ? _flangeCenter : mousePos;
            if (_ptfeNudgeTimer > 0f && !_ptfeSnappedPreview)
            {
                target = Vector2.Lerp(target, _flangeCenter, 0.35f * (_ptfeNudgeTimer / 0.55f));
            }
            _ptfePos = Vector2.Lerp(_ptfePos, target, 1f - MathF.Exp(-22f * dt));
        }

        private void UpdateTorqueStage(float dt)
        {
            if (_ptfeSeatAnim < 1f)
            {
                _ptfeSeatAnim = MathF.Min(1f, _ptfeSeatAnim + dt * 5.2f);
            }

            if (!_pointerDown || _activeBolt < 0) return;

            int idx = _activeBolt;
            if (_boltTorqued[idx])
            {
                _activeBolt = -1;
                return;
            }

            float moveBonus = (_cursorScreen - _prevCursorScreen).Length() * 0.018f;
            _boltTorque[idx] = MathF.Min(1f, _boltTorque[idx] + dt * 2.4f + MathF.Min(moveBonus, 0.10f));

            int tickStep = (int)(_boltTorque[idx] * 4f);
            if (tickStep > _boltTickStage[idx] && tickStep < 4)
            {
                _boltTickStage[idx] = tickStep;
                Context.Audio.PlayTorqueClick();
            }

            if (_boltTorque[idx] >= 1f)
            {
                _boltTorqued[idx] = true;
                _lastBolt = idx;
                _torquedCount++;
                _activeBolt = -1;
                SpawnBoltBurst(_boltCenters[idx], 8, 2);

                if (_torquedCount == 4)
                {
                    _stage = 4;
                    Context.Audio.PlayWireSnap();
                    SpawnRingBurst(14, 2);
                }
                else
                {
                    Context.Audio.PlayTorqueClick();
                }
                _consoleDirty = true;
            }
        }

        private void UpdateValveTestStage(float dt)
        {
            float targetValve = _valveHeld ? 1f : 0f;
            _valveOpenVisual += (targetValve - _valveOpenVisual) * (1f - MathF.Exp(-16f * dt));
            if (MathF.Abs(_valveOpenVisual - targetValve) < 0.004f) _valveOpenVisual = targetValve;

            if (_leakScanActive)
            {
                _pressureBar = _lockedPressureBar;
                _leakScanTimer = MathF.Min(HoldDurationSec, _leakScanTimer + dt);
                if (_leakScanTimer >= HoldDurationSec)
                {
                    _isEnding = true;
                    _endIsSuccess = true;
                    _endTimer = 0.45f;
                    Context.Audio.PlayBeepSuccess();
                    SpawnRingBurst(16, 2);
                    _consoleDirty = true;
                }
                return;
            }

            if (_valveHeld)
            {
                _pressureBar = MathF.Min(GaugeMaxBar, _pressureBar + 8.6f * dt);
                _flowPhase = (_flowPhase + dt * (1.25f + 1.35f * _valveOpenVisual)) % 1f;

                if (_audioAirCooldown <= 0f)
                {
                    Context.Audio.PlayLiquidOrAir();
                    _audioAirCooldown = 0.18f;
                }

                if (_pressureBar >= ReliefTriggerBar)
                {
                    _reliefBurstTimer = 0.28f;
                    _ventSpawnAccum += dt;
                    if (_ventSpawnAccum >= 0.038f)
                    {
                        _ventSpawnAccum = 0f;
                        SpawnReliefBurst(2);
                    }
                }
            }
            else if (_pressureBar > 0f)
            {
                _pressureBar = MathF.Max(0f, _pressureBar - 4.6f * dt);
                _flowPhase = (_flowPhase - dt * 0.7f + 1f) % 1f;
                if (_pressureBar > 1f && _audioAirCooldown <= 0f)
                {
                    Context.Audio.PlayLiquidOrAir();
                    _audioAirCooldown = 0.28f;
                }
            }
        }

        private void TriggerWrongBolt(int idx)
        {
            _attemptsLeft--;
            _boltErrorTimer[idx] = 0.65f;
            _recoilBolt = idx;
            _wrenchRecoilTimer = 0.34f;
            _faultFlashTimer = 0.55f;
            _shakeTimer = 0.28f;
            _activeBolt = -1;

            SpawnBoltBurst(_boltCenters[idx], 8, 3);
            Context.Audio.PlayDialTick();
            ShowTransient(T("rte.ui.o2_seal.status_cross_fault", "CROSS PATTERN! OPPOSITE BOLT"), 1.0f);

            if (_attemptsLeft <= 0)
            {
                _isEnding = true;
                _endIsSuccess = false;
                _endTimer = 0.42f;
            }
            _consoleDirty = true;
        }

        private int FindBoltAt(Vector2 pos)
        {
            float hitR = _boltRadius + S(8f);
            float bestSq = hitR * hitR;
            int found = -1;
            for (int i = 0; i < 4; i++)
            {
                if (_boltTorqued[i]) continue;
                float dSq = Vector2.DistanceSquared(pos, _boltCenters[i]);
                if (dSq <= bestSq)
                {
                    bestSq = dSq;
                    found = i;
                }
            }
            return found;
        }

        private void ShowTransient(string message, float duration)
        {
            _transientMsg = message;
            _transientTimer = duration;
            _lastTextHash = int.MinValue;
        }

        private void SpawnParticle(Vector2 innerLocalPos, Vector2 vel, float life, float size, byte kind)
        {
            ref Particle p = ref _particles[_particleCursor];
            if (!p.Active) _activeParticleCount++;
            p.Active = true;
            p.Pos = innerLocalPos;
            p.Vel = vel;
            p.Age = 0f;
            p.Life = life;
            p.Size = size;
            p.Kind = kind;
            _particleCursor = (_particleCursor + 1) % MaxParticles;
        }

        private void SpawnScrapeFlakes(Vector2 screenPos, Vector2 dragVel, int count)
        {
            Vector2 local = screenPos - _consoleInner.Location.ToVector2();
            float len = dragVel.Length();
            Vector2 baseDir = len > 0.5f ? (dragVel / len) : new Vector2(0f, -1f);
            for (int i = 0; i < count; i++)
            {
                float jitter = (float)(Rng.NextDouble() * 1.4 - 0.7);
                float c = MathF.Cos(jitter), s = MathF.Sin(jitter);
                Vector2 dir = new Vector2(baseDir.X * c - baseDir.Y * s, baseDir.X * s + baseDir.Y * c);
                float spd = 30f + (float)(Rng.NextDouble() * 40f);
                SpawnParticle(local, dir * spd, 0.25f + (float)Rng.NextDouble() * 0.20f, 2.1f, 0);
            }
        }

        private void SpawnSolventMist(Vector2 screenPos, int count)
        {
            Vector2 local = screenPos - _consoleInner.Location.ToVector2();
            for (int i = 0; i < count; i++)
            {
                float a = (float)(Rng.NextDouble() * Math.PI * 2.0);
                float spd = 12f + (float)(Rng.NextDouble() * 22f);
                SpawnParticle(local, new Vector2(MathF.Cos(a) * spd, MathF.Sin(a) * spd), 0.30f + (float)Rng.NextDouble() * 0.22f, 2.9f, 1);
            }
        }

        private void SpawnRingBurst(int count, byte kind)
        {
            float ringR = 0.5f * (_gasketInnerRadius + _gasketOuterRadius);
            Vector2 centerLocal = _flangeCenter - _consoleInner.Location.ToVector2();
            for (int i = 0; i < count; i++)
            {
                float a = (i / (float)count) * MathHelper.TwoPi;
                Vector2 dir = new Vector2(MathF.Cos(a), MathF.Sin(a));
                float spd = 18f + (float)(Rng.NextDouble() * 24f);
                SpawnParticle(centerLocal + dir * ringR, dir * spd, 0.28f + (float)Rng.NextDouble() * 0.20f, 1.9f, kind);
            }
        }

        private void SpawnBoltBurst(Vector2 screenPos, int count, byte kind)
        {
            Vector2 local = screenPos - _consoleInner.Location.ToVector2();
            for (int i = 0; i < count; i++)
            {
                float a = (float)(Rng.NextDouble() * Math.PI * 2.0);
                float spd = 22f + (float)(Rng.NextDouble() * 38f);
                SpawnParticle(local, new Vector2(MathF.Cos(a) * spd, MathF.Sin(a) * spd), 0.22f + (float)Rng.NextDouble() * 0.18f, 2.0f, kind);
            }
        }

        private void SpawnReliefBurst(int count)
        {
            Vector2 local = _reliefVentPos - _consoleInner.Location.ToVector2();
            for (int i = 0; i < count; i++)
            {
                float vx = (float)(Rng.NextDouble() * 38.0 - 19.0);
                float vy = -38f - (float)(Rng.NextDouble() * 48.0);
                SpawnParticle(local, new Vector2(vx, vy), 0.34f + (float)Rng.NextDouble() * 0.24f, 3.1f, 4);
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
                if (p.Kind == 0) p.Vel.Y += 105f * dt;
                else p.Vel *= 1f - 2.6f * dt;
            }
        }

        private void UpdateTextCaches()
        {
            int barTenths = (int)MathF.Round(_pressureBar * 10f);
            int hash = _stage
                | (_crustLeft << 3)
                | (_oilLeft << 7)
                | (_torquedCount << 11)
                | (_leakScanActive ? (1 << 14) : 0)
                | (_valveHeld ? (1 << 15) : 0)
                | (_ptfeSnappedPreview ? (1 << 16) : 0)
                | (_ptfeRequireFreshClick ? (1 << 17) : 0)
                | (_transientTimer > 0f ? (1 << 18) : 0)
                | (_isEnding ? (1 << 19) : 0)
                | (_endIsSuccess ? (1 << 20) : 0)
                | ((barTenths & 0x3FF) << 21);

            if (hash == _lastTextHash) return;
            _lastTextHash = hash;

            _gaugeText = $"{_pressureBar:0.0}b";

            if (_isEnding)
            {
                _headerText = _endIsSuccess
                    ? T("rte.ui.o2_seal.status_done", "SEAL VERIFIED [OK]")
                    : T("rte.ui.o2_seal.status_fail", "SEAL FAILED");
                _boreText = _endIsSuccess ? "OK" : "ERR";
                StatusReadout = _headerText;
                return;
            }

            if (_transientTimer > 0f)
            {
                _headerText = _transientMsg;
            }
            else
            {
                _headerText = _stage switch
                {
                    0 => Tf("rte.ui.o2_seal.hint_scrape", "HOLD & SCRAPE OLD GASKET ({0})", _crustLeft),
                    1 => Tf("rte.ui.o2_seal.hint_clean", "HOLD & SPRAY OIL RESIDUE ({0})", _oilLeft),
                    2 => _ptfeSnappedPreview
                        ? T("rte.ui.o2_seal.hint_ptfe_click", "CLICK TO SEAT PTFE RING")
                        : T("rte.ui.o2_seal.hint_ptfe_move", "MOVE PTFE RING TO FLANGE"),
                    3 => ExpectedOppositeBolt >= 0
                        ? T("rte.ui.o2_seal.hint_opp", "HOLD OPPOSITE BOLT TO TORQUE")
                        : T("rte.ui.o2_seal.hint_cross", "HOLD ANY BOLT (CROSS ORDER)"),
                    _ => _leakScanActive
                        ? T("rte.ui.o2_seal.hint_scan", "ISOLATED • CHECKING FOR LEAKS")
                        : (_pressureBar >= TargetMinBar && _pressureBar <= TargetMaxBar
                            ? T("rte.ui.o2_seal.hint_release", "IN GREEN! RELEASE VALVE TO LOCK")
                            : (_pressureBar > TargetMaxBar
                                ? T("rte.ui.o2_seal.hint_over", "OVERPRESSURE! RELEASE VALVE")
                                : T("rte.ui.o2_seal.hint_valve", "HOLD VALVE TO 20 BAR")))
                };
            }

            _boreText = _stage switch
            {
                0 => $"{ChunkCount - _crustLeft}/{ChunkCount}",
                1 => $"{ChunkCount - _oilLeft}/{ChunkCount}",
                2 => "PTFE",
                3 => $"{_torquedCount}/4",
                _ => $"{_pressureBar:0.0}b"
            };

            StatusReadout = _stage switch
            {
                0 => Tf("rte.ui.o2_seal.st_scrape", "SCRAPE: {0}/{1}", ChunkCount - _crustLeft, ChunkCount),
                1 => Tf("rte.ui.o2_seal.st_clean", "CLEAN: {0}/{1}", ChunkCount - _oilLeft, ChunkCount),
                2 => T("rte.ui.o2_seal.st_ptfe", "SEAT PTFE RING"),
                3 => Tf("rte.ui.o2_seal.st_bolts", "TORQUE: {0}/4", _torquedCount),
                _ => Tf("rte.ui.o2_seal.status_test", "LEAK TEST: {0:0.0}/20b", _pressureBar)
            };
        }

        public override void Draw(SpriteBatch sb, Rectangle canvasRect, Vector2 mousePos)
        {
            UpdateLayout(canvasRect);

            Vector2 shake = Vector2.Zero;
            if (_shakeTimer > 0f)
            {
                float k = _shakeTimer / 0.28f;
                shake = new Vector2(
                    MathF.Sin(_elapsed * 82f) * S(2.5f) * k,
                    MathF.Cos(_elapsed * 68f) * S(1.2f) * k);
            }
            int sxOff = (int)MathF.Round(shake.X);
            int syOff = (int)MathF.Round(shake.Y);

            // 1. Cabeçalho contextual + pips de tentativas.
            float headerScale = Math.Clamp(0.65f * Scale, 0.56f * Scale, 0.72f * Scale);
            Color hintCol = _transientTimer > 0f
                ? FaultRed
                : (_isEnding
                    ? (_endIsSuccess ? MinigameRenderHelpers.NominalGreen : FaultRed)
                    : (_leakScanActive
                        || (_stage == 2 && _ptfeSnappedPreview)
                        || (_stage == 4 && _pressureBar >= TargetMinBar && _pressureBar <= TargetMaxBar)
                        ? MinigameRenderHelpers.NominalGreen
                        : (_stage == 3 && ExpectedOppositeBolt >= 0
                            ? MinigameRenderHelpers.AmberAlert
                            : MinigameRenderHelpers.CyanTelemetry)));

            MinigameRenderHelpers.DrawLeftText(
                sb, _headerText,
                new Vector2(canvasRect.X + Si(6), canvasRect.Y + Si(3)),
                hintCol, headerScale * 0.92f);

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

            // 2. Console SDF em resolução nativa 1:1.
            Rectangle drawConsole = new Rectangle(_consoleRect.X + sxOff, _consoleRect.Y + syOff, _consoleRect.Width, _consoleRect.Height);
            Rectangle drawInner = new Rectangle(_consoleInner.X + sxOff, _consoleInner.Y + syOff, _consoleInner.Width, _consoleInner.Height);

            Color borderCol = _faultFlashTimer > 0f || (_isEnding && !_endIsSuccess)
                ? FaultRed
                : ((_isEnding && _endIsSuccess) || _leakScanActive
                    ? MinigameRenderHelpers.NominalGreen
                    : MinigameRenderHelpers.BorderSteel);

            MinigameRenderHelpers.DrawPanelBox(sb, drawConsole, new Color(9, 18, 24, 255), borderCol, 1);

            if (drawInner.Width >= MinTexSize && drawInner.Height >= MinTexSize)
            {
                DrawConsoleTexture(sb, drawInner);
            }

            // 3. Textos nítidos sobre a câmara interna (sem ícone central).
            float boreScale = Math.Clamp(_boreRadius / 29f, 0.56f, 0.80f);
            Color boreCol = _leakScanActive || (_isEnding && _endIsSuccess)
                ? MinigameRenderHelpers.NominalGreen
                : (_stage == 4 && _pressureBar > TargetMaxBar
                    ? FaultRed
                    : (_stage < 2 ? MinigameRenderHelpers.AmberAlert : MinigameRenderHelpers.TextPrimary));
            DrawShadowedCenteredText(sb, _boreText, new Vector2(_flangeCenter.X + sxOff, _flangeCenter.Y + syOff), boreCol, boreScale);

            // 4. Numeração discreta 1–4 dos parafusos.
            if (_flangeRadius >= S(40f))
            {
                float bIdxScale = Math.Clamp(_flangeRadius / 118f, 0.44f, 0.56f);
                int expected = ExpectedOppositeBolt;
                for (int i = 0; i < 4; i++)
                {
                    Color numCol = _boltTorqued[i]
                        ? new Color(78, 224, 142, 185)
                        : (i == expected
                            ? MinigameRenderHelpers.AmberAlert
                            : (_stage == 3 ? new Color(175, 200, 214, 195) : new Color(110, 130, 142, 115)));
                    DrawShadowedCenteredText(sb, BoltIndexStrs[i], new Vector2(_boltLabelPos[i].X + sxOff, _boltLabelPos[i].Y + syOff), numCol, bIdxScale);
                }
            }

            // 5. Textos nítidos do manômetro analógico ampliado (5, 10, 15, 20 + leitura digital).
            if (_gaugeRadius >= S(26f))
            {
                float tickTextScale = Math.Clamp(_gaugeRadius / 78f, 0.46f, 0.64f);
                float lblR = _gaugeRadius * 0.53f;
                for (int i = 0; i < GaugeMajorVals.Length; i++)
                {
                    float barVal = GaugeMajorVals[i];
                    float ang = GaugeMinAng + (barVal / GaugeMaxBar) * GaugeSpanAng;
                    Vector2 pos = _gaugeCenter + new Vector2(MathF.Sin(ang) * lblR + sxOff, -MathF.Cos(ang) * lblR + syOff);
                    Color tCol = barVal == 20 ? MinigameRenderHelpers.NominalGreen : new Color(190, 208, 220, 225);
                    DrawCrispCenteredText(sb, GaugeMajorStrs[i], pos, tCol, tickTextScale);
                }
            }

            float gaugeReadoutScale = Math.Clamp(_gaugeRadius / 62f, 0.50f, 0.72f);
            Color gCol = _pressureBar >= TargetMinBar && _pressureBar <= TargetMaxBar
                ? MinigameRenderHelpers.NominalGreen
                : (_pressureBar > TargetMaxBar ? FaultRed : MinigameRenderHelpers.TextPrimary);
            DrawShadowedCenteredText(
                sb, _gaugeText,
                new Vector2(_gaugeCenter.X + sxOff, _gaugeCenter.Y + _gaugeRadius * 0.49f + syOff),
                gCol, gaugeReadoutScale);

            // 6. Rótulo curto da válvula de esfera.
            string valveLabel = _leakScanActive
                ? T("rte.ui.o2_seal.v_lock", "LOCKED")
                : (_valveHeld
                    ? T("rte.ui.o2_seal.v_open", "OPEN")
                    : T("rte.ui.o2_seal.v_shut", "VALVE"));
            Color vCol = _leakScanActive
                ? MinigameRenderHelpers.NominalGreen
                : (_valveHeld
                    ? MinigameRenderHelpers.CyanTelemetry
                    : (_stage == 4 ? MinigameRenderHelpers.AmberAlert : new Color(116, 136, 148, 165)));
            DrawShadowedCenteredText(
                sb, valveLabel,
                new Vector2(_valveCenter.X + sxOff, _valveCenter.Y + _valveHalfH + Math.Max(6, Si(8)) + syOff),
                vCol, Math.Clamp(gaugeReadoutScale * 0.80f, 0.46f, 0.60f));

            // 7. Textos discretos da faixa inferior de etapas.
            if (_stripCells[0].Width >= Si(56))
            {
                float stripScale = Math.Clamp(_stripRect.Height / 42f, 0.42f, 0.54f);
                for (int i = 0; i < 5; i++)
                {
                    Rectangle c = _stripCells[i];
                    bool done = _stage > i || (_isEnding && _endIsSuccess);
                    bool active = _stage == i && !_isEnding;
                    Color lCol = done
                        ? new Color(78, 224, 142, 135)
                        : (active
                            ? new Color(235, 240, 244, 215)
                            : new Color(84, 102, 114, 145));

                    float textCenterX = c.X + Math.Min(c.Height * 0.95f, Si(20)) + (c.Width - Math.Min(c.Height * 0.95f, Si(20))) * 0.5f + sxOff;
                    DrawCrispCenteredText(
                        sb, T(StepLabelKeys[i], StepLabelFallbacks[i]),
                        new Vector2(textCenterX, c.Center.Y + syOff),
                        lCol, stripScale);
                }
            }
        }

        private static void DrawShadowedCenteredText(SpriteBatch sb, string text, Vector2 center, Color color, float scale)
        {
            Vector2 snapped = new Vector2((int)MathF.Round(center.X), (int)MathF.Round(center.Y));
            DrawCrispCenteredText(sb, text, snapped + new Vector2(1f, 1f), ShadowTextCol, scale);
            DrawCrispCenteredText(sb, text, snapped, color, scale);
        }

        private void DrawConsoleTexture(SpriteBatch sb, Rectangle destRect)
        {
            GraphicsDevice gd = sb.GraphicsDevice;
            if (gd == null || gd.IsDisposed) return;

            int texW = Math.Clamp(_consoleInner.Width, MinTexSize, MaxTexWidth);
            int texH = Math.Clamp(_consoleInner.Height, MinTexSize, MaxTexHeight);
            bool recreated = EnsureConsoleTextures(gd, texW, texH);

            float crustSum = 0f, oilSum = 0f;
            if (_stage == 0) { for (int i = 0; i < ChunkCount; i++) crustSum += _crustAmount[i]; }
            else if (_stage == 1) { for (int i = 0; i < ChunkCount; i++) oilSum += _oilAmount[i]; }

            float torqueSum = 0f;
            for (int i = 0; i < 4; i++) torqueSum += _boltTorque[i] + _boltCompressAnim[i];

            int flags = _stage
                | (_crustLeft << 3)
                | (_oilLeft << 7)
                | (_torquedCount << 11)
                | ((_activeBolt + 2) << 14)
                | ((_hoveredBolt + 2) << 17)
                | (_pointerDown ? (1 << 20) : 0)
                | (_toolContactActive ? (1 << 21) : 0)
                | (_hoverValve ? (1 << 22) : 0)
                | (_valveHeld ? (1 << 23) : 0)
                | (_leakScanActive ? (1 << 24) : 0)
                | (_ptfeSnappedPreview ? (1 << 25) : 0)
                | (_faultFlashTimer > 0f ? (1 << 26) : 0)
                | (_isEnding ? (1 << 27) : 0)
                | (_endIsSuccess ? (1 << 28) : 0);

            bool cursorMatters = !_isEnding && (_stage == 0 || _stage == 1 || _stage == 2);
            bool cursorMoved = cursorMatters && Vector2.DistanceSquared(_cursorScreen, _lastRenderCursor) >= 0.25f;

            bool needsContinuousAnim = _activeParticleCount > 0
                || _leakScanActive
                || _valveHeld
                || _pressureBar > 0.05f
                || _reliefBurstTimer > 0f
                || _reliefLift > 0.005f
                || _faultFlashTimer > 0f
                || _wrenchRecoilTimer > 0f
                || _ptfeNudgeTimer > 0f
                || _boltErrorTimer[0] > 0f || _boltErrorTimer[1] > 0f || _boltErrorTimer[2] > 0f || _boltErrorTimer[3] > 0f
                || _stage == 2
                || (_stage == 3 && ExpectedOppositeBolt >= 0)
                || (_stage == 4 && !_leakScanActive)
                || _isEnding;

            bool stateChanged = recreated
                || _consoleDirty
                || flags != _lastRenderFlags
                || cursorMoved
                || MathF.Abs(_pressureBar - _lastRenderPressure) > 0.02f
                || MathF.Abs(_valveOpenVisual - _lastRenderValve) > 0.004f
                || MathF.Abs(_ptfePopAnim - _lastRenderPtfePop) > 0.005f
                || MathF.Abs(_ptfeSeatAnim - _lastRenderPtfeSeat) > 0.005f
                || MathF.Abs(crustSum - _lastRenderCrustSum) > 0.01f
                || MathF.Abs(oilSum - _lastRenderOilSum) > 0.01f
                || MathF.Abs(torqueSum - _lastRenderTorqueSum) > 0.01f;

            if (stateChanged || (needsContinuousAnim && MathF.Abs(_elapsed - _lastRenderAnimTime) >= 0.016f))
            {
                _consoleBufIndex ^= 1;
                RasterizeConsoleFrame(texW, texH);
                _consoleTextures[_consoleBufIndex].SetData(_consolePixels);

                _consoleDirty = false;
                _lastRenderFlags = flags;
                _lastRenderCursor = _cursorScreen;
                _lastRenderPressure = _pressureBar;
                _lastRenderValve = _valveOpenVisual;
                _lastRenderPtfePop = _ptfePopAnim;
                _lastRenderPtfeSeat = _ptfeSeatAnim;
                _lastRenderCrustSum = crustSum;
                _lastRenderOilSum = oilSum;
                _lastRenderTorqueSum = torqueSum;
                _lastRenderAnimTime = _elapsed;
            }

            sb.Draw(_consoleTextures[_consoleBufIndex], destRect, Color.White);
        }

        private static bool EnsureConsoleTextures(GraphicsDevice gd, int texW, int texH)
        {
            if (_consoleDevice == gd
                && _consoleTexW == texW
                && _consoleTexH == texH
                && _consoleTextures[0] != null && !_consoleTextures[0].IsDisposed
                && _consoleTextures[1] != null && !_consoleTextures[1].IsDisposed)
            {
                return false;
            }

            if (_consoleTextures[0] != null && !_consoleTextures[0].IsDisposed) _consoleTextures[0].Dispose();
            if (_consoleTextures[1] != null && !_consoleTextures[1].IsDisposed) _consoleTextures[1].Dispose();

            _consoleDevice = gd;
            _consoleTexW = texW;
            _consoleTexH = texH;
            _consoleTextures[0] = new Texture2D(gd, texW, texH, false, SurfaceFormat.Color);
            _consoleTextures[1] = new Texture2D(gd, texW, texH, false, SurfaceFormat.Color);
            _consolePixels = new Color[texW * texH];
            _consoleBufIndex = 0;
            return true;
        }

        private void RasterizeConsoleFrame(int w, int h)
        {
            float sx = w / MathF.Max(1f, _consoleInner.Width);
            float sy = h / MathF.Max(1f, _consoleInner.Height);
            float sAvg = 0.5f * (sx + sy);

            // Geometria do flange.
            Vector2 fC = ToTex(_flangeCenter, sx, sy);
            float flangeR = _flangeRadius * sAvg;
            float invFlangeR = flangeR > 1e-3f ? 1f / flangeR : 1f;
            float boltCircleR = _boltCircleRadius * sAvg;
            float boltR = _boltRadius * sAvg;
            float washerR = boltR * 1.20f;
            float gInR = _gasketInnerRadius * sAvg;
            float gOutR = _gasketOuterRadius * sAvg;
            float gMidR = 0.5f * (gInR + gOutR);
            float gHalfW = 0.5f * (gOutR - gInR);
            float boreR = _boreRadius * sAvg;
            float flangePad = flangeR + 8f * sAvg;

            float fMinX = fC.X - flangePad, fMaxX = fC.X + flangePad;
            float fMinY = fC.Y - flangePad, fMaxY = fC.Y + flangePad;

            Vector2[] boltTex = new Vector2[4];
            for (int i = 0; i < 4; i++)
            {
                boltTex[i] = new Vector2(fC.X + BoltDirs[i].X * boltCircleR, fC.Y + BoltDirs[i].Y * boltCircleR);
            }

            // Válvula de alívio superior (12h).
            Vector2 relBase = ToTex(_reliefBasePos, sx, sy);
            float relLiftPx = _reliefLift * 3.8f * sAvg;
            float relMinX = relBase.X - 8f * sAvg, relMaxX = relBase.X + 8f * sAvg;
            float relMinY = relBase.Y - 14f * sAvg - relLiftPx, relMaxY = fC.Y - flangeR + 3f * sAvg;

            // Subpainel direito (manômetro + tubo capilar + válvula).
            float mL = (_manifoldRect.Left - _consoleInner.Left) * sx;
            float mR = (_manifoldRect.Right - _consoleInner.Left) * sx;
            float mT = (_manifoldRect.Top - _consoleInner.Top) * sy;
            float mB = (_manifoldRect.Bottom - _consoleInner.Top) * sy;

            Vector2 gC = ToTex(_gaugeCenter, sx, sy);
            float gRad = _gaugeRadius * sAvg;
            float gMinX = gC.X - gRad - 3f * sAvg, gMaxX = gC.X + gRad + 3f * sAvg;
            float gMinY = gC.Y - gRad - 3f * sAvg, gMaxY = gC.Y + gRad + 3f * sAvg;

            Vector2 vC = ToTex(_valveCenter, sx, sy);
            float vHW = _valveHalfW * sx;
            float vHH = _valveHalfH * sy;
            float vMinX = vC.X - vHW - 5f * sAvg, vMaxX = vC.X + vHW + 5f * sAvg;
            float vMinY = vC.Y - vHH - 5f * sAvg, vMaxY = vC.Y + vHH + 5f * sAvg;

            // Tubo inox curvado em 90° ligando a válvula ao flange (exatamente às 3h).
            Vector2 pValve = ToTex(_pipeValveEnd, sx, sy);
            Vector2 pFlange = ToTex(_pipeFlangeEnd, sx, sy);
            float elbowX = (_pipeElbowX - _consoleInner.Left) * sx;
            float pHH = MathF.Max(2.6f, _pipeHalfH * sAvg);
            float arcR = _pipeArcR * sAvg;
            bool straightPipe = MathF.Abs(pValve.Y - pFlange.Y) <= 2.5f * sAvg || arcR < 1.5f * sAvg;
            float pipeMinX = MathF.Min(pFlange.X, pValve.X) - 3f * sAvg;
            float pipeMaxX = MathF.Max(pFlange.X, pValve.X) + 3f * sAvg;
            float pipeMinY = MathF.Min(pFlange.Y, pValve.Y) - pHH - 4f * sAvg;
            float pipeMaxY = MathF.Max(pFlange.Y, pValve.Y) + pHH + 4f * sAvg;

            // Comprimentos de segmento do tubo dobrado para animar fluxo contínuo de gás.
            float lenS1 = MathF.Max(0f, pValve.X - (elbowX + arcR));
            float lenA1 = MathHelper.PiOver2 * arcR;
            float lenS2 = MathF.Max(0f, (pValve.Y - arcR) - (pFlange.Y + arcR));
            float lenA2 = MathHelper.PiOver2 * arcR;
            float lenS3 = MathF.Max(0f, (elbowX - arcR) - pFlange.X);
            float totalPipeLen = straightPipe
                ? MathF.Max(1f, MathF.Abs(pValve.X - pFlange.X))
                : MathF.Max(1f, lenS1 + lenA1 + lenS2 + lenA2 + lenS3);

            // Faixa discreta inferior (5 etapas / ferramentas).
            float stL = (_stripRect.Left - _consoleInner.Left) * sx;
            float stR = (_stripRect.Right - _consoleInner.Left) * sx;
            float stT = (_stripRect.Top - _consoleInner.Top) * sy;
            float stB = (_stripRect.Bottom - _consoleInner.Top) * sy;

            // Cursor e ferramentas ativas.
            Vector2 curT = ToTex(_cursorScreen, sx, sy);
            Vector2 ptfeT = ToTex(_ptfePos, sx, sy);
            Vector2 toolOut = curT - fC;
            float toolLen = toolOut.Length();
            if (toolLen > 1f) toolOut /= toolLen;
            else toolOut = new Vector2(0.707f, -0.707f);
            Vector2 toolTan = new Vector2(-toolOut.Y, toolOut.X);

            bool drawToolInHand = !_isEnding && (_stage == 0 || _stage == 1);
            bool drawPtfeFloating = _stage == 2 && !_ptfeSnapped;
            float ptfeEase = 1f - MathF.Pow(1f - _ptfePopAnim, 3f);
            float ptfeDrawScale = MathHelper.Lerp(1.18f, 1.04f, _ptfeSnappedPreview ? 1f : 0f) * MathHelper.Lerp(0.75f, 1f, ptfeEase);
            float ptfeDrawR = gMidR * ptfeDrawScale;
            float ptfeThick = gHalfW * 1.06f * ptfeDrawScale;
            float ptfeMinX = ptfeT.X - ptfeDrawR - ptfeThick - 8f * sAvg;
            float ptfeMaxX = ptfeT.X + ptfeDrawR + ptfeThick + 8f * sAvg;
            float ptfeMinY = ptfeT.Y - ptfeDrawR - ptfeThick - 8f * sAvg;
            float ptfeMaxY = ptfeT.Y + ptfeDrawR + ptfeThick + 8f * sAvg;

            float toolMinX = curT.X - 32f * sAvg, toolMaxX = curT.X + 32f * sAvg;
            float toolMinY = curT.Y - 32f * sAvg, toolMaxY = curT.Y + 32f * sAvg;

            // Chave catraca de alto contraste (etapa 3).
            bool drawWrench = _stage == 3 && !_isEnding;
            int wrenchBolt = -1;
            float wrenchAngle = 0f;
            float wrenchProg = 0f;
            Vector2 wrenchPivot = Vector2.Zero;
            float wrenchLen = boltCircleR * 1.28f;
            if (drawWrench)
            {
                if (_wrenchRecoilTimer > 0f && _recoilBolt >= 0)
                {
                    wrenchBolt = _recoilBolt;
                    wrenchPivot = boltTex[wrenchBolt];
                    wrenchAngle = WrenchBaseAngles[wrenchBolt] - 0.30f * (_wrenchRecoilTimer / 0.34f);
                }
                else if (_activeBolt >= 0)
                {
                    wrenchBolt = _activeBolt;
                    wrenchPivot = boltTex[wrenchBolt];
                    wrenchProg = _boltTorque[wrenchBolt];
                    wrenchAngle = WrenchBaseAngles[wrenchBolt] + wrenchProg * MathHelper.PiOver2;
                }
                else if (_hoveredBolt >= 0)
                {
                    wrenchBolt = _hoveredBolt;
                    wrenchPivot = boltTex[wrenchBolt];
                    wrenchProg = _boltTorque[wrenchBolt];
                    wrenchAngle = WrenchBaseAngles[wrenchBolt] + wrenchProg * MathHelper.PiOver2;
                }
                else
                {
                    drawWrench = false;
                }
            }
            Vector2 wDir = new Vector2(MathF.Cos(wrenchAngle), MathF.Sin(wrenchAngle));
            Vector2 wPerp = new Vector2(-wDir.Y, wDir.X);
            float wBoxPad = wrenchLen + boltR * 2.5f;

            // Guia diagonal tracejada em cruz.
            int expectedBolt = ExpectedOppositeBolt;
            bool showCrossLine = expectedBolt >= 0 && _lastBolt >= 0;
            Vector2 crossA = showCrossLine ? boltTex[_lastBolt] : Vector2.Zero;
            Vector2 crossB = showCrossLine ? boltTex[expectedBolt] : Vector2.Zero;
            float crossVx = crossB.X - crossA.X;
            float crossVy = crossB.Y - crossA.Y;
            float crossLenSq = MathF.Max(1f, crossVx * crossVx + crossVy * crossVy);

            // Pré-cálculo das partículas e AABB global para pular pixels vazios.
            float pMinX = 99999f, pMaxX = -1f, pMinY = 99999f, pMaxY = -1f;
            int liveParticles = 0;
            if (_activeParticleCount > 0)
            {
                for (int pi = 0; pi < MaxParticles; pi++)
                {
                    ref Particle p = ref _particles[pi];
                    if (!p.Active) continue;
                    float pxT = p.Pos.X * sx;
                    float pyT = p.Pos.Y * sy;
                    float pr = p.Size * sAvg * ((p.Kind == 1 || p.Kind == 4) ? (1f + p.Age * 2.5f) : 1f);
                    float reach = pr * 1.45f;
                    _pTexX[liveParticles] = pxT;
                    _pTexY[liveParticles] = pyT;
                    _pRad[liveParticles] = pr;
                    _pFade[liveParticles] = 1f - p.Age / p.Life;
                    _pKind[liveParticles] = p.Kind;
                    liveParticles++;

                    if (pxT - reach < pMinX) pMinX = pxT - reach;
                    if (pxT + reach > pMaxX) pMaxX = pxT + reach;
                    if (pyT - reach < pMinY) pMinY = pyT - reach;
                    if (pyT + reach > pMaxY) pMaxY = pyT + reach;
                }
            }

            // Ponteiro analógico e alavanca da válvula.
            float pressNorm = Math.Clamp(_pressureBar / GaugeMaxBar, 0f, 1f);
            float scanNorm = _leakScanActive ? Math.Clamp(_leakScanTimer / HoldDurationSec, 0f, 1f) : 0f;
            float gaugeJitter = (_valveHeld && _pressureBar > 0.5f) ? MathF.Sin(_elapsed * 42f) * 0.012f : 0f;
            float needleAng = GaugeMinAng + Math.Clamp(pressNorm + gaugeJitter, 0f, 1f) * GaugeSpanAng;
            Vector2 needleDir = new Vector2(MathF.Sin(needleAng), -MathF.Cos(needleAng));

            float leverAng = MathHelper.Lerp(-MathHelper.PiOver2, 0f, _valveOpenVisual);
            Vector2 leverDir = new Vector2(MathF.Cos(leverAng), MathF.Sin(leverAng));

            float pulseSlow = 0.55f + 0.45f * MathF.Sin(_elapsed * 5.6f);
            float pulseFast = 0.50f + 0.50f * MathF.Sin(_elapsed * 10.2f);
            float invCornerSq = 1f / MathF.Max(1f, fC.X * fC.X + fC.Y * fC.Y + (w - fC.X) * (w - fC.X));
            float screwInset = 6.5f * sAvg;

            for (int py = 0; py < h; py++)
            {
                float y = py + 0.5f;
                int rowOffset = py * w;
                bool inStripY = y >= stT - 1.5f && y <= stB + 1.5f;
                bool inManifoldY = y >= mT - 1.5f && y <= mB + 1.5f;
                bool inPipeY = y >= pipeMinY && y <= pipeMaxY;
                bool inReliefY = y >= relMinY && y <= relMaxY;
                bool inFlangeY = y >= fMinY && y <= fMaxY;
                bool inGaugeY = y >= gMinY && y <= gMaxY;
                bool inValveY = y >= vMinY && y <= vMaxY;
                bool inPtfeY = drawPtfeFloating && y >= ptfeMinY && y <= ptfeMaxY;
                bool inWrenchY = drawWrench && MathF.Abs(y - wrenchPivot.Y) <= wBoxPad;
                bool inParticlesY = liveParticles > 0 && y >= pMinY && y <= pMaxY;
                bool inToolY = drawToolInHand && y >= toolMinY && y <= toolMaxY;

                float dyBg = y - fC.Y;
                float dyBgSq = dyBg * dyBg;

                for (int px = 0; px < w; px++)
                {
                    float x = px + 0.5f;

                    // 1. Fundo liso com spotlight radial rápido (sem Sqrt por pixel).
                    float dxBg = x - fC.X;
                    float vig = Math.Clamp((dxBg * dxBg + dyBgSq) * invCornerSq * 1.45f, 0f, 1f);
                    float r = MathHelper.Lerp(PanelCenter.X, PanelEdge.X, vig);
                    float g = MathHelper.Lerp(PanelCenter.Y, PanelEdge.Y, vig);
                    float b = MathHelper.Lerp(PanelCenter.Z, PanelEdge.Z, vig);

                    // 4 micro-parafusos nos cantos da carcaça do console.
                    if ((x < screwInset + 5f * sAvg || x > w - screwInset - 5f * sAvg)
                        && (y < screwInset + 5f * sAvg || y > h - screwInset - 5f * sAvg))
                    {
                        float csx = x < w * 0.5f ? screwInset : (w - screwInset);
                        float csy = y < h * 0.5f ? screwInset : (h - screwInset);
                        float sd = MathF.Sqrt((x - csx) * (x - csx) + (y - csy) * (y - csy));
                        if (sd <= 3.0f * sAvg)
                        {
                            BlendPixel(ref r, ref g, ref b, 34f, 48f, 58f, Smooth(2.6f * sAvg, 1.8f * sAvg, sd) * 0.85f);
                            float slotD = MathF.Abs((x - csx) * 0.7f + (y - csy) * 0.7f);
                            if (sd < 1.8f * sAvg && slotD < 0.55f * sAvg)
                            {
                                BlendPixel(ref r, ref g, ref b, 10f, 16f, 22f, 0.8f);
                            }
                        }
                    }

                    // 2. Subpainel direito discreto agrupando manômetro + válvula.
                    if (inManifoldY && x >= mL - 1.5f && x <= mR + 1.5f)
                    {
                        float md = BoxSdf(x - 0.5f * (mL + mR), y - 0.5f * (mT + mB), 0.5f * (mR - mL), 0.5f * (mB - mT), 4f * sAvg);
                        BlendPixel(ref r, ref g, ref b, SubPanelBg.X, SubPanelBg.Y, SubPanelBg.Z, Smooth(0.6f, -0.6f, md) * 0.88f);
                        BlendPixel(ref r, ref g, ref b, SteelEdge.X * 0.58f, SteelEdge.Y * 0.58f, SteelEdge.Z * 0.58f, Smooth(1.0f, 0.2f, MathF.Abs(md)) * 0.72f);
                    }

                    // 3. Faixa horizontal discreta de etapas na base (ênfase reduzida).
                    if (inStripY && x >= stL - 1.5f && x <= stR + 1.5f)
                    {
                        DrawStepStripPixel(ref r, ref g, ref b, x, y, stL, stR, stT, stB, sx, sy, sAvg, pulseSlow);
                    }

                    // 4. Tubo capilar vertical entre manômetro e válvula.
                    float capTopY = gC.Y + gRad - 1f;
                    float capBotY = vC.Y - vHH + 1f;
                    if (y >= capTopY - 1f && y <= capBotY + 1f && MathF.Abs(x - gC.X) <= 3.6f * sAvg)
                    {
                        float dxC = MathF.Abs(x - gC.X);
                        float outer = Smooth(2.9f * sAvg, 1.9f * sAvg, dxC);
                        Vector3 wall = Vector3.Lerp(PipeWall, PipeSheen, Smooth(2.8f * sAvg, 0f, x - gC.X + 1.6f * sAvg) * 0.45f);
                        BlendPixel(ref r, ref g, ref b, wall.X, wall.Y, wall.Z, outer);
                        if (dxC < 1.3f * sAvg)
                        {
                            BlendPixel(ref r, ref g, ref b, RecessBg.X, RecessBg.Y, RecessBg.Z, 0.9f);
                            if (_pressureBar > 0.2f)
                            {
                                Vector3 fCol = _leakScanActive ? ColNominal : (_pressureBar > TargetMaxBar ? ColRed : ColCyan);
                                BlendPixel(ref r, ref g, ref b, fCol.X, fCol.Y, fCol.Z, Math.Clamp(_pressureBar / 20f, 0.25f, 0.9f));
                            }
                        }
                    }

                    // 5. Tubo principal inox curvado em 90° (válvula -> flange às 3h) + uniões de latão.
                    if (inPipeY && x >= pipeMinX && x <= pipeMaxX)
                    {
                        DrawBentPipePixel(
                            ref r, ref g, ref b, x, y,
                            pValve, pFlange, elbowX, arcR, pHH, straightPipe,
                            lenS1, lenA1, lenS2, lenA2, lenS3, totalPipeLen, sAvg);
                    }

                    // 6. Válvula de alívio superior (corpo de latão + mola + tampa móvel).
                    if (inReliefY && x >= relMinX && x <= relMaxX)
                    {
                        DrawReliefValvePixel(ref r, ref g, ref b, x, y, relBase, fC.Y - flangeR + 2f * sAvg, relLiftPx, sAvg);
                    }

                    // 7. Flange usinado circular + canal de vedação + 4 parafusos com arruelas.
                    if (inFlangeY && x >= fMinX && x <= fMaxX)
                    {
                        float fdx = x - fC.X;
                        float fdy = y - fC.Y;
                        float fDistSq = fdx * fdx + fdy * fdy;
                        if (fDistSq <= flangePad * flangePad)
                        {
                            float fDist = MathF.Sqrt(fDistSq);

                            // Sombra projetada realista.
                            float shDx = fdx - 1.6f * sAvg;
                            float shDy = fdy - 2.6f * sAvg;
                            float shD = MathF.Sqrt(shDx * shDx + shDy * shDy);
                            if (shD < flangeR + 4.5f * sAvg)
                            {
                                float sh = Smooth(flangeR + 4.2f * sAvg, flangeR - 1.8f * sAvg, shD) * 0.44f;
                                r *= 1f - sh; g *= 1f - sh; b *= 1f - sh;
                            }

                            if (fDist <= flangeR + 1.0f)
                            {
                                float bodyCov = Smooth(flangeR + 0.6f, flangeR - 0.6f, fDist);
                                float grad = Math.Clamp((fdx + fdy) * invFlangeR * 0.42f + 0.5f, 0f, 1f);
                                float fr = MathHelper.Lerp(FlangeTop.X, FlangeBot.X, grad);
                                float fg = MathHelper.Lerp(FlangeTop.Y, FlangeBot.Y, grad);
                                float fb = MathHelper.Lerp(FlangeTop.Z, FlangeBot.Z, grad);

                                // Brilho radial sutil de aço torneado.
                                if (fDist > gOutR && fDist < flangeR - 1.8f * sAvg)
                                {
                                    float c2 = (fdx * fdx - fdy * fdy) / MathF.Max(1f, fDistSq);
                                    float s2 = (2f * fdx * fdy) / MathF.Max(1f, fDistSq);
                                    float sheen = (c2 * 0.64f + s2 * 0.76f) * 5.2f;
                                    fr += sheen; fg += sheen; fb += sheen;
                                }

                                // Degrau interno sutil entre face de vedação e coroa dos parafusos.
                                float stepR = (gOutR + boltCircleR - washerR) * 0.5f;
                                BlendPixel(ref fr, ref fg, ref fb, 20f, 28f, 36f, Smooth(1.2f * sAvg, 0.25f, MathF.Abs(fDist - stepR)) * 0.45f);

                                // Chanfro externo iluminado.
                                Vector3 rimCol = _leakScanActive || (_isEnding && _endIsSuccess) ? ColNominal : SteelEdge;
                                BlendPixel(ref fr, ref fg, ref fb, rimCol.X, rimCol.Y, rimCol.Z, Smooth(1.4f * sAvg, 0.25f, MathF.Abs(fDist - flangeR + 0.6f * sAvg)) * 0.90f);

                                // Canal de vedação (crostas queimadas / óleo / serrilha limpa / PTFE comprimido).
                                if (MathF.Abs(fDist - gMidR) <= gHalfW + 4.5f * sAvg)
                                {
                                    DrawGasketGroovePixel(ref fr, ref fg, ref fb, fdx, fdy, fDist, gMidR, gHalfW, sAvg, pulseFast);
                                }

                                // Câmara interna funda.
                                if (fDist <= boreR + 1.0f)
                                {
                                    float boreCov = Smooth(boreR + 0.55f, boreR - 0.55f, fDist);
                                    Vector3 bBase = BoreBg;
                                    if (_stage == 4)
                                    {
                                        Vector3 gasTint = _leakScanActive
                                            ? new Vector3(16f, 52f, 38f)
                                            : (_pressureBar > TargetMaxBar ? new Vector3(62f, 22f, 24f) : new Vector3(16f, 46f, 64f));
                                        bBase = Vector3.Lerp(BoreBg, gasTint, Math.Clamp(_pressureBar / 20f, 0f, 1f) * 0.80f);
                                    }
                                    float depth = Smooth(boreR * 0.4f, boreR, fDist) * 0.35f;
                                    bBase *= 1f - depth;
                                    BlendPixel(ref fr, ref fg, ref fb, bBase.X, bBase.Y, bBase.Z, boreCov);

                                    Vector3 bRim = _leakScanActive ? ColNominal : (_stage == 4 && _pressureBar > 0.3f ? ColCyan : SteelEdge * 0.82f);
                                    BlendPixel(ref fr, ref fg, ref fb, bRim.X, bRim.Y, bRim.Z, Smooth(1.1f * sAvg, 0.2f, MathF.Abs(fDist - boreR)) * 0.86f);
                                }

                                BlendPixel(ref r, ref g, ref b, fr, fg, fb, bodyCov);
                            }

                            // Onda translúcida de espuma/sabão varrendo o flange no isolamento de 20 bar.
                            if (_leakScanActive)
                            {
                                float waveR = MathHelper.Lerp(gInR * 0.85f, boltCircleR + washerR * 1.1f, (scanNorm * 2.0f) % 1f);
                                float wd = MathF.Abs(fDist - waveR);
                                if (wd < 4.8f * sAvg)
                                {
                                    BlendPixel(ref r, ref g, ref b, 192f, 250f, 255f, Smooth(4.5f * sAvg, 0.3f, wd) * 0.34f);
                                }
                            }

                            // Guia diagonal tracejada em cruz.
                            if (showCrossLine)
                            {
                                float dLine = DistToSegment(x, y, crossA.X, crossA.Y, crossB.X, crossB.Y);
                                if (dLine < 2.2f * sAvg)
                                {
                                    float t = Math.Clamp(((x - crossA.X) * crossVx + (y - crossA.Y) * crossVy) / crossLenSq, 0f, 1f);
                                    if ((((t * 9f - _elapsed * 2.4f) % 1f) + 1f) % 1f < 0.54f)
                                    {
                                        float alpha = (fDist < boreR * 0.9f ? 0.32f : 0.95f) * (0.65f + 0.35f * pulseFast);
                                        BlendPixel(ref r, ref g, ref b, ColAmber.X, ColAmber.Y, ColAmber.Z, Smooth(1.45f * sAvg, 0.35f * sAvg, dLine) * alpha);
                                    }
                                }
                            }

                            // 4 parafusos hexagonais com arruelas chanfradas.
                            if (fDist >= boltCircleR - washerR - 4f * sAvg && fDist <= boltCircleR + washerR + 4f * sAvg)
                            {
                                for (int i = 0; i < 4; i++)
                                {
                                    float bdx = x - boltTex[i].X;
                                    float bdy = y - boltTex[i].Y;
                                    if (MathF.Abs(bdx) > washerR + 3.5f * sAvg || MathF.Abs(bdy) > washerR + 3.5f * sAvg) continue;
                                    DrawBoltPixel(ref r, ref g, ref b, i, bdx, bdy, boltR, washerR, i == expectedBolt, _hoveredBolt == i, pulseSlow, pulseFast, sAvg);
                                }
                            }
                        }
                    }

                    // 8. Manômetro analógico de Bourdon (0–25 bar) ampliado com reflexo de vidro.
                    if (inGaugeY && x >= gMinX && x <= gMaxX)
                    {
                        DrawGaugePixel(ref r, ref g, ref b, x - gC.X, y - gC.Y, gRad, needleDir, scanNorm, sAvg);
                    }

                    // 9. Válvula industrial de esfera com manete vermelho.
                    if (inValveY && x >= vMinX && x <= vMaxX)
                    {
                        DrawValvePixel(ref r, ref g, ref b, x - vC.X, y - vC.Y, vHW, vHH, leverDir, pulseSlow, sAvg);
                    }

                    // 10. Anel branco de PTFE flutuando automaticamente na mão (etapa 2).
                    if (inPtfeY && x >= ptfeMinX && x <= ptfeMaxX)
                    {
                        float pdx = x - ptfeT.X;
                        float pdy = y - ptfeT.Y;
                        float pDist = MathF.Sqrt(pdx * pdx + pdy * pdy);
                        float dRing = MathF.Abs(pDist - ptfeDrawR);
                        if (dRing < ptfeThick + 6f * sAvg)
                        {
                            float shOff = _ptfeSnappedPreview ? 2.2f * sAvg : 4.2f * sAvg;
                            float shD = MathF.Abs(MathF.Sqrt((pdx - shOff * 0.7f) * (pdx - shOff * 0.7f) + (pdy - shOff) * (pdy - shOff)) - ptfeDrawR);
                            BlendPixel(ref r, ref g, ref b, 0f, 0f, 0f, Smooth(ptfeThick + 2.2f * sAvg, ptfeThick - 0.8f * sAvg, shD) * 0.36f);

                            float cov = Smooth(ptfeThick + 0.6f, ptfeThick - 0.5f, dRing);
                            if (cov > 0f)
                            {
                                float bevel = Math.Clamp((-pdx - pdy) / (ptfeDrawR * 2.1f) + 0.5f, 0f, 1f);
                                Vector3 pCol = Vector3.Lerp(PtfeShade, PtfeWhite, 0.35f + 0.65f * bevel);
                                BlendPixel(ref r, ref g, ref b, pCol.X, pCol.Y, pCol.Z, cov * 0.96f);

                                Vector3 rimC = _ptfeSnappedPreview ? ColNominal : ColCyan;
                                float rimCov = Smooth(1.1f * sAvg, 0.2f, MathF.Abs(dRing - ptfeThick * 0.88f));
                                BlendPixel(ref r, ref g, ref b, rimC.X, rimC.Y, rimC.Z, rimCov * (_ptfeSnappedPreview ? 0.92f : 0.45f));
                            }
                        }
                    }

                    // 11. Chave catraca de alto contraste (etapa 3).
                    if (inWrenchY && MathF.Abs(x - wrenchPivot.X) <= wBoxPad)
                    {
                        DrawWrenchPixel(ref r, ref g, ref b, x - wrenchPivot.X, y - wrenchPivot.Y, wDir, wPerp, boltR, wrenchLen, wrenchProg, _wrenchRecoilTimer > 0f, sAvg);
                    }

                    // 12. Partículas físicas (somente dentro do AABB vivo).
                    if (inParticlesY && x >= pMinX && x <= pMaxX)
                    {
                        for (int pi = 0; pi < liveParticles; pi++)
                        {
                            float pr = _pRad[pi];
                            float pdx = x - _pTexX[pi];
                            float pdy = y - _pTexY[pi];
                            if (MathF.Abs(pdx) > pr * 1.4f || MathF.Abs(pdy) > pr * 1.4f) continue;

                            float dist = MathF.Sqrt(pdx * pdx + pdy * pdy);
                            float fade = _pFade[pi];
                            byte kind = _pKind[pi];
                            if (kind == 1 || kind == 4)
                            {
                                float cov = MathF.Exp(-(dist * dist) / MathF.Max(0.8f, pr * pr * 0.42f)) * fade * (kind == 4 ? 0.56f : 0.36f);
                                Vector3 mc = kind == 4 ? new Vector3(222f, 246f, 255f) : new Vector3(115f, 226f, 252f);
                                BlendPixel(ref r, ref g, ref b, mc.X, mc.Y, mc.Z, cov);
                            }
                            else
                            {
                                float cov = Smooth(pr, 0.1f, dist) * fade;
                                Vector3 pc = kind == 0 ? OldGasketLight : (kind == 3 ? ColRed : ColNominal);
                                BlendPixel(ref r, ref g, ref b, MathF.Min(255f, pc.X + 20f), MathF.Min(255f, pc.Y + 20f), MathF.Min(255f, pc.Z + 18f), cov);
                            }
                        }
                    }

                    // 13. Ferramenta física ativa no cursor (espátula ou aerosol de solvente).
                    if (inToolY && x >= toolMinX && x <= toolMaxX)
                    {
                        float tx = x - curT.X;
                        float ty = y - curT.Y;
                        float lx = tx * toolOut.X + ty * toolOut.Y;
                        float ly = tx * toolTan.X + ty * toolTan.Y;
                        if (_stage == 0) DrawScraperPixel(ref r, ref g, ref b, lx, ly, sAvg);
                        else DrawDegreaserPixel(ref r, ref g, ref b, lx, ly, sAvg);
                    }

                    if (_faultFlashTimer > 0f)
                    {
                        BlendPixel(ref r, ref g, ref b, ColRed.X, ColRed.Y, ColRed.Z, (_faultFlashTimer / 0.55f) * 0.13f);
                    }

                    _consolePixels[rowOffset + px] = new Color(
                        (byte)Math.Clamp(r, 0f, 255f),
                        (byte)Math.Clamp(g, 0f, 255f),
                        (byte)Math.Clamp(b, 0f, 255f),
                        (byte)255);
                }
            }
        }

        private void DrawStepStripPixel(
            ref float r, ref float g, ref float b,
            float x, float y, float stL, float stR, float stT, float stB,
            float sx, float sy, float sAvg, float pulseSlow)
        {
            float stD = BoxSdf(x - 0.5f * (stL + stR), y - 0.5f * (stT + stB), 0.5f * (stR - stL), 0.5f * (stB - stT), 2.5f * sAvg);
            BlendPixel(ref r, ref g, ref b, StripBg.X, StripBg.Y, StripBg.Z, Smooth(0.6f, -0.6f, stD) * 0.86f);
            BlendPixel(ref r, ref g, ref b, SteelEdge.X * 0.35f, SteelEdge.Y * 0.35f, SteelEdge.Z * 0.35f, Smooth(0.95f, 0.2f, MathF.Abs(stD)) * 0.65f);

            for (int i = 0; i < 5; i++)
            {
                Rectangle c = _stripCells[i];
                float cL = (c.Left - _consoleInner.Left) * sx;
                float cR = (c.Right - _consoleInner.Left) * sx;
                if (x < cL || x > cR) continue;

                bool done = _stage > i || (_isEnding && _endIsSuccess);
                bool active = _stage == i && !_isEnding;

                if (active && y >= stB - 2.3f * sAvg && y <= stB - 0.7f * sAvg)
                {
                    Vector3 uCol = i == 4 ? ColCyan : ColAmber;
                    BlendPixel(ref r, ref g, ref b, uCol.X, uCol.Y, uCol.Z, 0.60f + 0.30f * pulseSlow);
                }

                if (i > 0 && MathF.Abs(x - cL) < 0.7f * sAvg && y > stT + 4f * sAvg && y < stB - 4f * sAvg)
                {
                    BlendPixel(ref r, ref g, ref b, SteelEdge.X * 0.35f, SteelEdge.Y * 0.35f, SteelEdge.Z * 0.35f, 0.55f);
                }

                float cH = stB - stT;
                float icoX = c.Width >= Si(56) ? (cL + MathF.Min(cH * 0.55f, 12f * sAvg)) : (0.5f * (cL + cR));
                float icoY = 0.5f * (stT + stB);
                float ir = MathF.Min(cH * 0.28f, 5.5f * sAvg);
                float ix = x - icoX, iy = y - icoY;
                if (MathF.Abs(ix) <= ir + 2f && MathF.Abs(iy) <= ir + 2f)
                {
                    Vector3 icCol = done ? ColNominal * 0.78f : (active ? (i == 4 ? ColCyan : ColAmber) : new Vector3(74f, 92f, 104f));
                    if (done)
                    {
                        float d1 = DistToSegment(ix, iy, -0.55f * ir, 0.05f * ir, -0.10f * ir, 0.48f * ir);
                        float d2 = DistToSegment(ix, iy, -0.10f * ir, 0.48f * ir, 0.58f * ir, -0.40f * ir);
                        BlendPixel(ref r, ref g, ref b, icCol.X, icCol.Y, icCol.Z, Smooth(1.25f * sAvg, 0.35f, MathF.Min(d1, d2)));
                    }
                    else if (i == 0)
                    {
                        float db = BoxSdf(ix, iy + ir * 0.3f, ir * 0.6f, ir * 0.28f, 0.5f);
                        float dh = BoxSdf(ix, iy - ir * 0.32f, ir * 0.22f, ir * 0.44f, 0.5f);
                        BlendPixel(ref r, ref g, ref b, icCol.X, icCol.Y, icCol.Z, Smooth(0.6f, -0.35f, MathF.Min(db, dh)));
                    }
                    else if (i == 1)
                    {
                        float dc = BoxSdf(ix, iy + ir * 0.14f, ir * 0.36f, ir * 0.55f, 1.0f);
                        BlendPixel(ref r, ref g, ref b, icCol.X, icCol.Y, icCol.Z, Smooth(0.6f, -0.35f, dc));
                    }
                    else if (i == 2)
                    {
                        float dr = MathF.Abs(MathF.Sqrt(ix * ix + iy * iy) - ir * 0.65f);
                        BlendPixel(ref r, ref g, ref b, icCol.X, icCol.Y, icCol.Z, Smooth(1.4f * sAvg, 0.35f, dr));
                    }
                    else if (i == 3)
                    {
                        float ds = DistToSegment(ix, iy, -ir * 0.55f, ir * 0.45f, ir * 0.48f, -ir * 0.45f);
                        BlendPixel(ref r, ref g, ref b, icCol.X, icCol.Y, icCol.Z, Smooth(1.4f * sAvg, 0.35f, ds));
                    }
                    else
                    {
                        float dg = MathF.Abs(MathF.Sqrt(ix * ix + iy * iy) - ir * 0.7f);
                        float dn = DistToSegment(ix, iy, 0f, 0f, ir * 0.4f, -ir * 0.4f);
                        BlendPixel(ref r, ref g, ref b, icCol.X, icCol.Y, icCol.Z, Smooth(1.2f * sAvg, 0.3f, MathF.Min(dg, dn)));
                    }
                }
            }
        }

        private void DrawBentPipePixel(
            ref float r, ref float g, ref float b,
            float x, float y, Vector2 pValve, Vector2 pFlange, float elbowX, float arcR, float pHH,
            bool straightPipe, float lenS1, float lenA1, float lenS2, float lenA2, float lenS3, float totalLen, float sAvg)
        {
            float dist = 999f;
            float sPos = 0f;

            if (straightPipe)
            {
                dist = DistToSegment(x, y, pValve.X, pValve.Y, pFlange.X, pFlange.Y);
                sPos = Math.Clamp(pValve.X - x, 0f, totalLen);
            }
            else
            {
                float d1 = DistToSegment(x, y, pValve.X, pValve.Y, elbowX + arcR, pValve.Y);
                if (d1 < dist) { dist = d1; sPos = Math.Clamp(pValve.X - x, 0f, lenS1); }

                float a1x = elbowX + arcR, a1y = pValve.Y - arcR;
                float q1x = x - a1x, q1y = y - a1y;
                if (q1x <= 0.1f && q1y >= -0.1f)
                {
                    float da1 = MathF.Abs(MathF.Sqrt(q1x * q1x + q1y * q1y) - arcR);
                    if (da1 < dist)
                    {
                        dist = da1;
                        float ang = MathF.Atan2(q1y, -q1x);
                        sPos = lenS1 + (MathHelper.PiOver2 - Math.Clamp(ang, 0f, MathHelper.PiOver2)) * arcR;
                    }
                }

                float d2 = DistToSegment(x, y, elbowX, pValve.Y - arcR, elbowX, pFlange.Y + arcR);
                if (d2 < dist) { dist = d2; sPos = lenS1 + lenA1 + Math.Clamp((pValve.Y - arcR) - y, 0f, lenS2); }

                float a2x = elbowX - arcR, a2y = pFlange.Y + arcR;
                float q2x = x - a2x, q2y = y - a2y;
                if (q2x >= -0.1f && q2y <= 0.1f)
                {
                    float da2 = MathF.Abs(MathF.Sqrt(q2x * q2x + q2y * q2y) - arcR);
                    if (da2 < dist)
                    {
                        dist = da2;
                        float ang = MathF.Atan2(-q2y, q2x);
                        sPos = lenS1 + lenA1 + lenS2 + Math.Clamp(ang, 0f, MathHelper.PiOver2) * arcR;
                    }
                }

                float d3 = DistToSegment(x, y, elbowX - arcR, pFlange.Y, pFlange.X, pFlange.Y);
                if (d3 < dist) { dist = d3; sPos = lenS1 + lenA1 + lenS2 + lenA2 + Math.Clamp((elbowX - arcR) - x, 0f, lenS3); }
            }

            if (dist <= pHH + 2.5f * sAvg)
            {
                float outerC = Smooth(pHH + 0.6f, pHH - 0.4f, dist);
                Vector3 wall = Vector3.Lerp(PipeWall, PipeSheen, Smooth(pHH, 0f, dist) * 0.45f);
                BlendPixel(ref r, ref g, ref b, wall.X, wall.Y, wall.Z, outerC);

                float innerHH = MathF.Max(1.1f, pHH - 1.5f * sAvg);
                float innerC = Smooth(innerHH + 0.4f, innerHH - 0.35f, dist);
                if (innerC > 0f)
                {
                    BlendPixel(ref r, ref g, ref b, RecessBg.X, RecessBg.Y, RecessBg.Z, innerC);
                    if (_pressureBar > 0.2f || _valveOpenVisual > 0.05f)
                    {
                        float u = sPos / totalLen;
                        const float sp = 0.45f;
                        float fu = ((u - _flowPhase) % sp + sp) % sp;
                        float fd = MathF.Min(fu, sp - fu);
                        float pulse = (_valveHeld || _pressureBar > 0.5f) ? MathF.Exp(-fd * fd * 95f) : 0f;
                        Vector3 fCol = _leakScanActive ? ColNominal : (_pressureBar > TargetMaxBar ? ColRed : ColCyan);
                        float amt = _leakScanActive ? 0.52f : Math.Clamp(_pressureBar / 20f, 0.20f, 0.90f) * (0.45f + 0.55f * pulse);
                        BlendPixel(ref r, ref g, ref b, fCol.X, fCol.Y, fCol.Z, innerC * amt);
                    }
                }
            }

            if (MathF.Abs(x - pFlange.X) <= 3.0f * sAvg && MathF.Abs(y - pFlange.Y) <= pHH + 2.6f * sAvg)
            {
                float ud = BoxSdf(x - pFlange.X - 1.0f * sAvg, y - pFlange.Y, 2.2f * sAvg, pHH + 2.0f * sAvg, 1.0f);
                BlendPixel(ref r, ref g, ref b, BrassTop.X, BrassTop.Y, BrassTop.Z, Smooth(0.6f, -0.5f, ud));
            }
            if (MathF.Abs(x - pValve.X) <= 3.0f * sAvg && MathF.Abs(y - pValve.Y) <= pHH + 2.4f * sAvg)
            {
                float ud = BoxSdf(x - pValve.X + 0.8f * sAvg, y - pValve.Y, 2.2f * sAvg, pHH + 1.8f * sAvg, 1.0f);
                BlendPixel(ref r, ref g, ref b, BrassDark.X, BrassDark.Y, BrassDark.Z, Smooth(0.6f, -0.5f, ud));
            }
        }

        private void DrawReliefValvePixel(ref float r, ref float g, ref float b, float x, float y, Vector2 basePt, float flangeTopY, float liftPx, float sAvg)
        {
            float dx = x - basePt.X;
            if (y >= basePt.Y - 4.2f * sAvg && y <= flangeTopY)
            {
                float nutD = BoxSdf(dx, y - 0.5f * (basePt.Y + flangeTopY), 4.8f * sAvg, 0.5f * MathF.Max(2f, flangeTopY - (basePt.Y - 3.6f * sAvg)), 1.0f);
                Vector3 nutCol = Vector3.Lerp(BrassDark, BrassTop, Math.Clamp(-dx / (8f * sAvg) + 0.55f, 0f, 1f));
                BlendPixel(ref r, ref g, ref b, nutCol.X, nutCol.Y, nutCol.Z, Smooth(0.6f, -0.5f, nutD));
            }

            float capY = basePt.Y - 6.2f * sAvg - liftPx;
            if (y >= capY && y <= basePt.Y - 3.6f * sAvg && MathF.Abs(dx) <= 3.2f * sAvg)
            {
                Vector3 stemCol = _reliefBurstTimer > 0f ? ColRed : SteelEdge;
                BlendPixel(ref r, ref g, ref b, stemCol.X, stemCol.Y, stemCol.Z, Smooth(2.6f * sAvg, 1.7f * sAvg, MathF.Abs(dx)));
            }

            float capD = BoxSdf(dx, y - capY, 6.0f * sAvg, 2.0f * sAvg, 1.0f);
            Vector3 capCol = _reliefBurstTimer > 0f ? ColRed : SteelBright;
            BlendPixel(ref r, ref g, ref b, capCol.X, capCol.Y, capCol.Z, Smooth(0.6f, -0.5f, capD));
        }

        private void DrawGasketGroovePixel(
            ref float r, ref float g, ref float b,
            float fdx, float fdy, float fDist,
            float midR, float halfW, float sAvg, float pulseFast)
        {
            float dRing = MathF.Abs(fDist - midR);
            float grooveCov = Smooth(halfW + 1.0f * sAvg, halfW - 0.1f, dRing);
            if (grooveCov > 0f)
            {
                float serration = MathF.Sin(dRing * (2.6f / sAvg)) * 4.5f;
                BlendPixel(ref r, ref g, ref b, RecessBg.X + serration, RecessBg.Y + serration, RecessBg.Z + serration, grooveCov * 0.92f);
            }

            float ang = MathF.Atan2(fdy, fdx);
            float fIdx = ((ang + MathHelper.PiOver2) / MathHelper.TwoPi) * ChunkCount;
            fIdx = ((fIdx % ChunkCount) + ChunkCount) % ChunkCount;
            int ci = (int)MathF.Round(fIdx) % ChunkCount;
            float fracDist = MathF.Abs(fIdx - MathF.Round(fIdx));

            if (_stage == 0)
            {
                float amt = _crustAmount[ci];
                float residualOil = (1f - amt) * 0.60f;
                if (residualOil > 0.05f && grooveCov > 0f)
                {
                    BlendPixel(ref r, ref g, ref b, OilDark.X, OilDark.Y, OilDark.Z, grooveCov * residualOil);
                }

                if (amt > 0.01f)
                {
                    // Ruído determinístico multi-frequência para lascas orgânicas e queimadas.
                    float n1 = MathF.Sin(ang * 21f + ci * 1.7f) * 0.16f;
                    float n2 = MathF.Cos(ang * 47f - ci * 2.3f + (fDist - midR) * (0.45f / sAvg)) * 0.10f;
                    float n3 = MathF.Sin(ang * 83f + ci * 0.9f) * 0.06f;
                    float jagged = Math.Clamp((0.82f + n1 + n2 + n3) * ChunkSeed[ci], 0.45f, 1.32f);

                    float wChunk = halfW * (0.45f + 0.72f * amt) * jagged;
                    float edgeIrreg = 0.48f + 0.06f * MathF.Sin((fDist - midR) * (1.2f / sAvg) + ci * 2.1f);
                    float crackMask = Smooth(edgeIrreg, edgeIrreg - 0.18f, fracDist);

                    // Sombra projetada da crosta espessa dentro do canal.
                    float shRing = MathF.Abs((fDist - 0.7f * sAvg) - midR);
                    float shCov = Smooth(wChunk + 1.1f * sAvg, wChunk - 0.2f * sAvg, shRing) * crackMask;
                    if (shCov > 0f)
                    {
                        BlendPixel(ref r, ref g, ref b, 6f, 4f, 4f, shCov * 0.45f * amt);
                    }

                    float cCov = Smooth(wChunk + 0.6f, wChunk - 0.35f, dRing) * crackMask;
                    if (cCov > 0f)
                    {
                        // Borda externa escurecida (carbonizada) + relevo superior iluminado.
                        float edgeDistNorm = Math.Clamp(1f - dRing / MathF.Max(1f, wChunk), 0f, 1f);
                        float grain = 0.5f + 0.5f * MathF.Sin(ang * 61f + fDist * (1.35f / sAvg) + ci * 1.3f);
                        float lit = Math.Clamp((-fdx - fdy) / (midR * 2f) + 0.55f, 0f, 1f);

                        // Fissuras internas secas atravessando cada lasca.
                        float fissure = MathF.Abs(MathF.Sin(ang * 31f + (fDist - midR) * (0.55f / sAvg) + ci * 2.9f));
                        float crackDark = Smooth(0.14f, 0.02f, fissure) * 0.55f;

                        Vector3 gBase = Vector3.Lerp(OldGasketChar, OldGasketDark, Smooth(0.05f, 0.32f, edgeDistNorm));
                        Vector3 gTop = Vector3.Lerp(OldGasketMid, OldGasketLight, Math.Clamp(lit * 0.65f + grain * 0.35f, 0f, 1f));
                        Vector3 gCol = Vector3.Lerp(gBase, gTop, Smooth(0.18f, 0.72f, edgeDistNorm) * (0.45f + 0.55f * amt));
                        gCol *= 1f - crackDark;

                        BlendPixel(ref r, ref g, ref b, gCol.X, gCol.Y, gCol.Z, cCov);
                    }
                }
            }
            else if (_stage == 1)
            {
                float amt = _oilAmount[ci];
                if (amt > 0.01f)
                {
                    float sheen = 0.5f + 0.5f * MathF.Sin(ang * 9f + ci * 0.9f);
                    float wOil = halfW * (0.52f + 0.48f * amt);
                    float oCov = Smooth(wOil + 0.7f, wOil - 0.6f, dRing) * Smooth(0.54f, 0.20f, fracDist);
                    if (oCov > 0f)
                    {
                        Vector3 oCol = Vector3.Lerp(OilDark, OilLight, sheen);
                        BlendPixel(ref r, ref g, ref b, oCol.X, oCol.Y, oCol.Z, oCov * Math.Clamp(amt * 1.15f, 0f, 0.92f));
                    }
                }
                else if (grooveCov > 0f)
                {
                    BlendPixel(ref r, ref g, ref b, 46f, 76f, 92f, grooveCov * 0.45f);
                }
            }
            else if (_stage == 2)
            {
                float dash = (((ang * 6f - _elapsed * 1.8f) % 1f) + 1f) % 1f;
                if (dash < 0.62f)
                {
                    Vector3 tCol = _ptfeSnappedPreview ? ColNominal : (_ptfeNudgeTimer > 0f ? ColAmber : ColCyan);
                    float alpha = (_ptfeSnappedPreview ? 0.85f : 0.45f + 0.30f * pulseFast);
                    BlendPixel(ref r, ref g, ref b, tCol.X, tCol.Y, tCol.Z, Smooth(halfW * 0.95f, halfW * 0.45f, dRing) * alpha * 0.55f);
                }
            }
            else if (_ptfeSnapped)
            {
                float maxComp = 0f;
                float invR = fDist > 1f ? 1f / fDist : 0f;
                float nx = fdx * invR, ny = fdy * invR;
                for (int bi = 0; bi < 4; bi++)
                {
                    float dot = MathF.Max(0f, nx * BoltDirs[bi].X + ny * BoltDirs[bi].Y);
                    maxComp = MathF.Max(maxComp, dot * _boltCompressAnim[bi]);
                }

                float spring = _ptfeSeatAnim < 1f ? MathHelper.Lerp(1.16f, 1f, 1f - MathF.Pow(1f - _ptfeSeatAnim, 3f)) : 1f;
                float localHalfW = halfW * MathHelper.Lerp(1.06f, 0.78f, maxComp) * spring;
                float ptfeCov = Smooth(localHalfW + 0.55f, localHalfW - 0.5f, dRing);
                if (ptfeCov > 0f)
                {
                    float bevel = Math.Clamp(1f - dRing / MathF.Max(1f, localHalfW), 0f, 1f);
                    Vector3 pCol = _leakScanActive
                        ? Vector3.Lerp(PtfeSealed * 0.88f, PtfeSealed, bevel)
                        : Vector3.Lerp(Vector3.Lerp(PtfeShade, PtfeWhite, bevel), PtfeSealed, maxComp * 0.6f);
                    BlendPixel(ref r, ref g, ref b, pCol.X, pCol.Y, pCol.Z, ptfeCov * 0.98f);
                }
                if (maxComp > 0.72f || _leakScanActive)
                {
                    BlendPixel(ref r, ref g, ref b, ColNominal.X, ColNominal.Y, ColNominal.Z, Smooth(1.0f * sAvg, 0.2f, MathF.Abs(dRing - localHalfW)) * (_leakScanActive ? 0.88f : 0.45f));
                }
            }
        }

        private void DrawBoltPixel(
            ref float r, ref float g, ref float b,
            int idx, float bdx, float bdy, float boltR, float washerR,
            bool isExpected, bool isHovered,
            float pulseSlow, float pulseFast, float sAvg)
        {
            bool done = _boltTorqued[idx];
            bool wrongFlash = _boltErrorTimer[idx] > 0f && !done;
            float angle = _boltTorque[idx] * MathHelper.PiOver2;
            float cosA = MathF.Cos(angle), sinA = MathF.Sin(angle);
            float lx = bdx * cosA + bdy * sinA;
            float ly = -bdx * sinA + bdy * cosA;
            float dist = MathF.Sqrt(bdx * bdx + bdy * bdy);

            if (dist <= washerR + 1.0f)
            {
                BlendPixel(ref r, ref g, ref b, RecessBg.X, RecessBg.Y, RecessBg.Z, Smooth(washerR + 0.9f * sAvg, washerR - 0.1f, dist) * 0.82f);
                float wRing = Smooth(washerR + 0.2f, washerR - 0.6f, dist);
                Vector3 wCol = done ? new Vector3(68f, 108f, 88f) : new Vector3(58f, 72f, 82f);
                BlendPixel(ref r, ref g, ref b, wCol.X, wCol.Y, wCol.Z, wRing * 0.92f);
            }

            if (isExpected && !wrongFlash)
            {
                float haloD = MathF.Abs(dist - (washerR + 1.8f * sAvg));
                if (haloD < 1.8f * sAvg)
                {
                    BlendPixel(ref r, ref g, ref b, ColAmber.X, ColAmber.Y, ColAmber.Z, Smooth(1.5f * sAvg, 0.3f * sAvg, haloD) * (0.58f + 0.42f * pulseFast));
                }
            }

            if (!done && _boltTorque[idx] > 0.02f)
            {
                float arcD = MathF.Abs(dist - (washerR + 1.6f * sAvg));
                if (arcD < 1.8f * sAvg)
                {
                    float cw = MathF.Atan2(bdx, -bdy);
                    if (cw < 0f) cw += MathHelper.TwoPi;
                    if (cw / MathHelper.TwoPi <= _boltTorque[idx])
                    {
                        BlendPixel(ref r, ref g, ref b, ColNominal.X, ColNominal.Y, ColNominal.Z, Smooth(1.4f * sAvg, 0.3f, arcD));
                    }
                }
            }

            float hexD = HexSdf(lx, ly, boltR * 0.82f);
            float hexCov = Smooth(0.6f, -0.6f, hexD);
            if (hexCov > 0f)
            {
                float bevel = Math.Clamp((-bdx - bdy) / (boltR * 2.2f) + 0.55f, 0f, 1f);
                Vector3 head = done
                    ? Vector3.Lerp(new Vector3(32f, 72f, 52f), new Vector3(58f, 114f, 84f), bevel)
                    : (_stage < 3
                        ? Vector3.Lerp(new Vector3(30f, 40f, 48f), new Vector3(48f, 60f, 70f), bevel)
                        : Vector3.Lerp(new Vector3(52f, 66f, 78f), new Vector3(98f, 118f, 132f), bevel));
                if (isHovered && _stage == 3) head += new Vector3(14f, 18f, 22f);
                BlendPixel(ref r, ref g, ref b, head.X, head.Y, head.Z, hexCov);

                if (done)
                {
                    float cr = boltR * 0.56f;
                    float d1 = DistToSegment(bdx, bdy, -0.45f * cr, 0.05f * cr, -0.10f * cr, 0.42f * cr);
                    float d2 = DistToSegment(bdx, bdy, -0.10f * cr, 0.42f * cr, 0.48f * cr, -0.34f * cr);
                    BlendPixel(ref r, ref g, ref b, ColNominal.X, ColNominal.Y, ColNominal.Z, Smooth(1.35f * sAvg, 0.35f * sAvg, MathF.Min(d1, d2)));
                }
                else
                {
                    float sockR = boltR * 0.30f;
                    BlendPixel(ref r, ref g, ref b, 15f, 21f, 27f, Smooth(sockR + 0.5f, sockR - 0.5f, dist) * 0.90f);
                }
            }

            Vector3 edgeCol = wrongFlash ? ColRed : (done ? ColNominal : (_stage < 3 ? SteelEdge * 0.52f : (isExpected ? ColAmber : ColCyan)));
            BlendPixel(ref r, ref g, ref b, edgeCol.X, edgeCol.Y, edgeCol.Z, Smooth(1.05f * sAvg, 0.22f, MathF.Abs(hexD)) * (isExpected ? (0.65f + 0.35f * pulseFast) : (0.85f + 0.15f * pulseSlow)));

            if (wrongFlash)
            {
                float xr = boltR * 0.56f;
                float dX = MathF.Min(DistToSegment(bdx, bdy, -xr, -xr, xr, xr), DistToSegment(bdx, bdy, -xr, xr, xr, -xr));
                BlendPixel(ref r, ref g, ref b, ColRed.X, ColRed.Y, ColRed.Z, Smooth(1.7f * sAvg, 0.4f * sAvg, dX));
            }
        }

        private void DrawWrenchPixel(
            ref float r, ref float g, ref float b,
            float wx, float wy, Vector2 dir, Vector2 perp,
            float boltR, float len, float prog, bool recoilRed, float sAvg)
        {
            float lx = wx * dir.X + wy * dir.Y;
            float ly = wx * perp.X + wy * perp.Y;

            float headOutR = boltR * 1.38f;
            float headInR = boltR * 0.88f;
            float distHead = MathF.Sqrt(wx * wx + wy * wy);
            float shaftD = BoxSdf(lx - len * 0.45f, ly, len * 0.38f, boltR * 0.30f, boltR * 0.14f);
            float gripD = BoxSdf(lx - len * 0.88f, ly, len * 0.24f, boltR * 0.44f, boltR * 0.22f);

            // Sombra projetada nítida para descolar a ferramenta do flange.
            float sShift = 2.6f * sAvg;
            float sShaft = BoxSdf(lx - len * 0.45f - sShift * 0.4f, ly - sShift, len * 0.38f, boltR * 0.32f, boltR * 0.16f);
            float sGrip = BoxSdf(lx - len * 0.88f - sShift * 0.4f, ly - sShift, len * 0.24f, boltR * 0.46f, boltR * 0.24f);
            BlendPixel(ref r, ref g, ref b, 0f, 0f, 0f, Smooth(1.8f * sAvg, -0.5f, MathF.Min(sShaft, sGrip)) * 0.42f);

            // Contorno escuro forte ao redor de toda a chave (leitura imediata).
            float ringDist = MathF.Abs(distHead - 0.5f * (headOutR + headInR)) - 0.5f * (headOutR - headInR);
            float bodyMask = MathF.Min(ringDist, MathF.Min(shaftD, gripD));
            BlendPixel(ref r, ref g, ref b, WrenchOutline.X, WrenchOutline.Y, WrenchOutline.Z, Smooth(1.4f * sAvg, 0.2f * sAvg, bodyMask) * 0.92f);

            // Cabeça fechada da catraca cromada.
            Vector3 metal = recoilRed ? ColRed : Vector3.Lerp(WrenchShade, WrenchChrome, Math.Clamp(-ly / (boltR * 0.7f) + 0.55f, 0f, 1f));
            BlendPixel(ref r, ref g, ref b, metal.X, metal.Y, metal.Z, Smooth(0.6f, -0.5f, ringDist));

            // Haste metálica com friso central de brilho.
            if (shaftD <= 0.6f)
            {
                BlendPixel(ref r, ref g, ref b, metal.X, metal.Y, metal.Z, Smooth(0.6f, -0.5f, shaftD));
                float sheen = Smooth(boltR * 0.12f, 0f, MathF.Abs(ly + boltR * 0.08f));
                BlendPixel(ref r, ref g, ref b, 245f, 250f, 255f, sheen * 0.45f);
            }

            // Cabo ergonômico amarelo-âmbar industrial de alto contraste.
            if (gripD <= 0.6f)
            {
                float gyGrad = Math.Clamp(-ly / (boltR * 0.8f) + 0.5f, 0f, 1f);
                Vector3 gCol = recoilRed ? ColRed : Vector3.Lerp(WrenchGripBot, WrenchGripTop, gyGrad);
                float knurl = Smooth(0.18f, -0.18f, MathF.Sin(lx * (2.0f / sAvg))) * 0.16f;
                gCol *= 1f - knurl;
                BlendPixel(ref r, ref g, ref b, gCol.X, gCol.Y, gCol.Z, Smooth(0.6f, -0.5f, gripD));
            }

            // LED indicador grande de torque (âmbar -> verde no estalo).
            float ledX = lx - len * 0.74f;
            float ledD = MathF.Sqrt(ledX * ledX + ly * ly);
            if (ledD <= 3.6f * sAvg)
            {
                Vector3 led = recoilRed ? ColRed : (prog > 0.76f ? ColNominal : ColAmber);
                BlendPixel(ref r, ref g, ref b, WrenchOutline.X, WrenchOutline.Y, WrenchOutline.Z, Smooth(3.5f * sAvg, 2.7f * sAvg, ledD));
                BlendPixel(ref r, ref g, ref b, led.X, led.Y, led.Z, Smooth(2.6f * sAvg, 1.2f * sAvg, ledD));
            }
        }

        private void DrawScraperPixel(ref float r, ref float g, ref float b, float lx, float ly, float sAvg)
        {
            float shift = _toolContactActive ? -1.4f * sAvg : 0f;
            float ax = lx - shift;
            float ay = ly - _toolJitter;

            float shBlade = BoxSdf(ax - 7f * sAvg, ay - 2.6f * sAvg, 7.5f * sAvg, 4.2f * sAvg, 1.5f);
            BlendPixel(ref r, ref g, ref b, 0f, 0f, 0f, Smooth(1.8f, -0.5f, shBlade) * 0.26f);

            if (ax >= -1f && ax <= 12.5f * sAvg)
            {
                float t = Math.Clamp(ax / (11.5f * sAvg), 0f, 1f);
                float halfW = MathHelper.Lerp(6.8f * sAvg, 2.5f * sAvg, t);
                float edgeCov = Smooth(halfW + 0.5f, halfW - 0.5f, MathF.Abs(ay))
                              * Smooth(-0.5f, 0.5f, ax)
                              * Smooth(12.2f * sAvg, 11.2f * sAvg, ax);
                if (edgeCov > 0f)
                {
                    float sheen = Math.Clamp(-ay / MathF.Max(1f, halfW) * 0.5f + 0.5f, 0f, 1f);
                    Vector3 bCol = ax < 2.2f * sAvg
                        ? new Vector3(242f, 248f, 255f)
                        : Vector3.Lerp(WrenchShade, SteelBright, sheen);
                    BlendPixel(ref r, ref g, ref b, bCol.X, bCol.Y, bCol.Z, edgeCov);
                }
            }

            float ferD = BoxSdf(ax - 12.2f * sAvg, ay, 1.6f * sAvg, 2.7f * sAvg, 0.6f);
            BlendPixel(ref r, ref g, ref b, SteelBright.X, SteelBright.Y, SteelBright.Z, Smooth(0.55f, -0.55f, ferD));

            float hd = BoxSdf(ax - 20.5f * sAvg, ay, 7.6f * sAvg, 3.2f * sAvg, 1.6f * sAvg);
            if (hd <= 0.6f)
            {
                Vector3 hc = Vector3.Lerp(ScraperHandleBot, ScraperHandleTop, Math.Clamp(-ay / (5f * sAvg) + 0.5f, 0f, 1f));
                BlendPixel(ref r, ref g, ref b, hc.X, hc.Y, hc.Z, Smooth(0.55f, -0.55f, hd));
            }
        }

        private void DrawDegreaserPixel(ref float r, ref float g, ref float b, float lx, float ly, float sAvg)
        {
            if (_pointerDown && lx <= 4f * sAvg && lx >= -16f * sAvg)
            {
                float t = Math.Clamp((4f * sAvg - lx) / (19f * sAvg), 0f, 1f);
                float maxW = (1.6f + t * 10.5f) * sAvg;
                float streak = 0.72f + 0.28f * MathF.Sin((lx + _elapsed * 95f) * (0.85f / sAvg));
                float cov = Smooth(maxW + 1.0f, maxW * 0.22f, MathF.Abs(ly)) * (1f - t * 0.85f) * 0.52f * streak;
                BlendPixel(ref r, ref g, ref b, 118f, 232f, 255f, cov);
            }

            float noz = BoxSdf(lx - 4.5f * sAvg, ly, 2.4f * sAvg, 1.9f * sAvg, 0.8f * sAvg);
            BlendPixel(ref r, ref g, ref b, ColCyan.X, ColCyan.Y, ColCyan.Z, Smooth(0.55f, -0.55f, noz));
            float cap = BoxSdf(lx - 7.8f * sAvg, ly, 1.6f * sAvg, 3.6f * sAvg, 0.8f * sAvg);
            BlendPixel(ref r, ref g, ref b, SteelBright.X, SteelBright.Y, SteelBright.Z, Smooth(0.55f, -0.55f, cap));
            float can = BoxSdf(lx - 15.8f * sAvg, ly, 7.2f * sAvg, 4.4f * sAvg, 1.9f * sAvg);
            if (can <= 0.6f)
            {
                float cyGrad = Math.Clamp(-ly / (7f * sAvg) + 0.5f, 0f, 1f);
                Vector3 cCol = Vector3.Lerp(new Vector3(26f, 60f, 76f), new Vector3(68f, 148f, 178f), cyGrad);
                BlendPixel(ref r, ref g, ref b, cCol.X, cCol.Y, cCol.Z, Smooth(0.55f, -0.55f, can));
            }
        }

        private void DrawGaugePixel(ref float r, ref float g, ref float b, float gdx, float gdy, float gRad, Vector2 needleDir, float scanNorm, float sAvg)
        {
            float dist = MathF.Sqrt(gdx * gdx + gdy * gdy);

            float shD = MathF.Sqrt((gdx - 1.2f * sAvg) * (gdx - 1.2f * sAvg) + (gdy - 2.0f * sAvg) * (gdy - 2.0f * sAvg));
            if (shD < gRad + 3f * sAvg)
            {
                float sh = Smooth(gRad + 2.8f * sAvg, gRad - 1.2f * sAvg, shD) * 0.40f;
                r *= 1f - sh; g *= 1f - sh; b *= 1f - sh;
            }

            float faceCov = Smooth(gRad + 0.6f, gRad - 0.5f, dist);
            if (faceCov > 0f)
            {
                BlendPixel(ref r, ref g, ref b, RecessBg.X + 2f, RecessBg.Y + 3f, RecessBg.Z + 4f, faceCov);

                float arcR = gRad * 0.80f;
                float dArc = MathF.Abs(dist - arcR);
                if (dArc < 3.2f * sAvg)
                {
                    float ang = MathF.Atan2(gdx, -gdy);
                    if (ang >= GaugeMinAng && ang <= GaugeMaxAng)
                    {
                        float bar = ((ang - GaugeMinAng) / GaugeSpanAng) * GaugeMaxBar;
                        Vector3 aCol = bar >= ReliefTriggerBar
                            ? ColRed
                            : (bar >= TargetMinBar && bar <= TargetMaxBar ? ColNominal : SteelEdge * 0.58f);
                        float thick = bar >= TargetMinBar ? 2.6f * sAvg : 1.2f * sAvg;
                        BlendPixel(ref r, ref g, ref b, aCol.X, aCol.Y, aCol.Z, Smooth(thick, 0.35f * sAvg, dArc) * 0.94f);
                    }
                }

                for (int ti = 0; ti <= 25; ti++)
                {
                    bool major = ti % 5 == 0;
                    float ta = GaugeMinAng + (ti / 25f) * GaugeSpanAng;
                    float tx = MathF.Sin(ta), ty = -MathF.Cos(ta);
                    float innerF = major ? 0.62f : 0.70f;
                    float dTick = DistToSegment(gdx, gdy, tx * gRad * innerF, ty * gRad * innerF, tx * gRad * 0.77f, ty * gRad * 0.77f);
                    if (dTick < (major ? 1.5f : 0.95f) * sAvg)
                    {
                        Vector3 tkCol = ti == 20 ? ColNominal : (major ? SteelBright : SteelEdge * 0.7f);
                        BlendPixel(ref r, ref g, ref b, tkCol.X, tkCol.Y, tkCol.Z, Smooth((major ? 1.15f : 0.7f) * sAvg, 0.25f, dTick) * 0.92f);
                    }
                }

                float winD = BoxSdf(gdx, gdy - gRad * 0.49f, gRad * 0.37f, gRad * 0.16f, 2.0f * sAvg);
                BlendPixel(ref r, ref g, ref b, 4f, 8f, 12f, Smooth(0.6f, -0.5f, winD) * 0.94f);
                BlendPixel(ref r, ref g, ref b, SteelEdge.X * 0.5f, SteelEdge.Y * 0.5f, SteelEdge.Z * 0.5f, Smooth(0.9f, 0.2f, MathF.Abs(winD)) * 0.75f);

                if (gdx + gdy < -gRad * 0.22f && dist < gRad * 0.88f && dist > gRad * 0.52f)
                {
                    float gl = Smooth(-gRad * 0.22f, -gRad * 0.85f, gdx + gdy) * 0.08f;
                    BlendPixel(ref r, ref g, ref b, 210f, 238f, 255f, gl);
                }

                float dNeedle = DistToSegment(gdx, gdy, -needleDir.X * gRad * 0.16f, -needleDir.Y * gRad * 0.16f, needleDir.X * gRad * 0.74f, needleDir.Y * gRad * 0.74f);
                if (dNeedle < 2.1f * sAvg)
                {
                    Vector3 nCol = _pressureBar > TargetMaxBar ? ColRed : (_pressureBar >= TargetMinBar ? ColNominal : new Vector3(244f, 98f, 86f));
                    BlendPixel(ref r, ref g, ref b, nCol.X, nCol.Y, nCol.Z, Smooth(1.45f * sAvg, 0.35f * sAvg, dNeedle));
                }

                if (dist <= 3.8f * sAvg)
                {
                    BlendPixel(ref r, ref g, ref b, BrassTop.X, BrassTop.Y, BrassTop.Z, Smooth(3.1f * sAvg, 1.9f * sAvg, dist));
                }
            }

            Vector3 rimCol = _leakScanActive
                ? ColNominal
                : (_stage == 4 && _pressureBar > TargetMaxBar ? ColRed : SteelEdge);
            BlendPixel(ref r, ref g, ref b, rimCol.X, rimCol.Y, rimCol.Z, Smooth(1.6f * sAvg, 0.3f, MathF.Abs(dist - gRad)) * 0.94f);

            if (_leakScanActive && MathF.Abs(dist - (gRad + 2.2f * sAvg)) < 1.8f * sAvg)
            {
                float cw = MathF.Atan2(gdx, -gdy);
                if (cw < 0f) cw += MathHelper.TwoPi;
                if (cw / MathHelper.TwoPi <= scanNorm)
                {
                    BlendPixel(ref r, ref g, ref b, ColNominal.X, ColNominal.Y, ColNominal.Z, Smooth(1.5f * sAvg, 0.3f, MathF.Abs(dist - (gRad + 2.2f * sAvg))));
                }
            }
        }

        private void DrawValvePixel(ref float r, ref float g, ref float b, float vx, float vy, float vHW, float vHH, Vector2 leverDir, float pulseSlow, float sAvg)
        {
            float bodyD = BoxSdf(vx, vy, vHW * 0.84f, vHH * 0.66f, 3.2f * sAvg);
            BlendPixel(ref r, ref g, ref b, 24f, 36f, 44f, Smooth(0.6f, -0.5f, bodyD) * 0.96f);

            Vector3 bCol = _leakScanActive
                ? ColNominal
                : (_stage == 4 ? (_hoverValve || _valveHeld ? ColCyan : ColAmber) : SteelEdge * 0.55f);
            float ba = (_stage == 4 && !_valveHeld && !_leakScanActive) ? (0.65f + 0.35f * pulseSlow) : 0.92f;
            BlendPixel(ref r, ref g, ref b, bCol.X, bCol.Y, bCol.Z, Smooth(1.1f * sAvg, 0.25f, MathF.Abs(bodyD)) * ba);

            float leverLen = MathF.Min(vHW, vHH) * 0.96f;
            float dSh = DistToSegment(vx - 1.2f * sAvg, vy - 1.8f * sAvg, -leverDir.X * leverLen, -leverDir.Y * leverLen, leverDir.X * leverLen, leverDir.Y * leverLen);
            BlendPixel(ref r, ref g, ref b, 0f, 0f, 0f, Smooth(3.6f * sAvg, 1.0f * sAvg, dSh) * 0.36f);

            float dLever = DistToSegment(vx, vy, -leverDir.X * leverLen, -leverDir.Y * leverLen, leverDir.X * leverLen, leverDir.Y * leverLen);
            if (dLever <= 3.2f * sAvg)
            {
                Vector3 lCol = _valveHeld
                    ? ColCyan
                    : (_leakScanActive ? ColNominal : (_stage == 4 ? Vector3.Lerp(ValveRedBot, ValveRedTop, Smooth(3.0f * sAvg, 0f, dLever)) : SteelEdge * 0.6f));
                BlendPixel(ref r, ref g, ref b, lCol.X, lCol.Y, lCol.Z, Smooth(2.9f * sAvg, 1.2f * sAvg, dLever));
            }

            float hubD = MathF.Sqrt(vx * vx + vy * vy);
            BlendPixel(ref r, ref g, ref b, BrassTop.X, BrassTop.Y, BrassTop.Z, Smooth(3.6f * sAvg, 2.2f * sAvg, hubD));
        }

        private Vector2 ToTex(Vector2 screenPt, float sx, float sy)
            => new Vector2((screenPt.X - _consoleInner.X) * sx, (screenPt.Y - _consoleInner.Y) * sy);

        private static float HexSdf(float px, float py, float r)
        {
            const float kx = -0.866025404f, ky = 0.5f, kz = 0.577350269f;
            float ax = MathF.Abs(px), ay = MathF.Abs(py);
            float d = MathF.Min(kx * ax + ky * ay, 0f);
            ax -= 2f * d * kx;
            ay -= 2f * d * ky;
            ax -= Math.Clamp(ax, -kz * r, kz * r);
            ay -= r;
            float len = MathF.Sqrt(ax * ax + ay * ay);
            return ay < 0f ? -len : len;
        }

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
            if (alpha >= 1f) { r = tr; g = tg; b = tb; return; }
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

            _consoleRect = new Rectangle(
                canvas.X + pad,
                canvas.Y + headerH,
                Math.Max(MinTexSize + 2, canvas.Width - pad * 2),
                Math.Max(MinTexSize + 2, canvas.Height - headerH - pad));

            _consoleInner = new Rectangle(
                _consoleRect.X + 1,
                _consoleRect.Y + 1,
                Math.Max(MinTexSize, _consoleRect.Width - 2),
                Math.Max(MinTexSize, _consoleRect.Height - 2));

            int innerPad = Math.Max(5, Si(6));

            // Faixa discreta de etapas na base.
            int stripH = Math.Clamp((int)(_consoleInner.Height * 0.115f), Si(17), Si(26));
            _stripRect = new Rectangle(
                _consoleInner.X + innerPad,
                _consoleInner.Bottom - innerPad - stripH,
                Math.Max(Si(60), _consoleInner.Width - innerPad * 2),
                stripH);

            int cellW = _stripRect.Width / 5;
            for (int i = 0; i < 5; i++)
            {
                int cx = _stripRect.X + i * cellW;
                int cw = i == 4 ? (_stripRect.Right - cx) : cellW;
                _stripCells[i] = new Rectangle(cx, _stripRect.Y, cw, _stripRect.Height);
            }

            int workTop = _consoleInner.Y + innerPad;
            int workBot = _stripRect.Top - Math.Max(5, Si(6));
            float workH = MathF.Max(S(64f), workBot - workTop);
            float workW = MathF.Max(S(120f), _consoleInner.Width - innerPad * 2);

            // Subpainel pneumático direito alargado para acomodar um manômetro maior.
            int manW = Math.Clamp((int)(workW * 0.36f), Si(88), Si(196));
            _manifoldRect = new Rectangle(
                _consoleInner.Right - innerPad - manW,
                workTop,
                manW,
                (int)workH);

            float rightCX = _manifoldRect.X + manW * 0.5f;
            _gaugeRadius = Math.Clamp(MathF.Min((manW - Si(10)) * 0.48f, (workH - Si(12)) * 0.34f), S(24f), S(72f));
            _gaugeCenter = new Vector2(rightCX, _manifoldRect.Y + S(5f) + _gaugeRadius);

            _valveHalfH = Math.Clamp(workH * 0.105f, S(11f), S(18f));
            _valveHalfW = Math.Clamp(manW * 0.31f, S(17f), S(32f));
            float valveMinY = _gaugeCenter.Y + _gaugeRadius + _valveHalfH + S(9f);
            float valveMaxY = _manifoldRect.Bottom - S(12f) - _valveHalfH;
            _valveCenter = new Vector2(rightCX, Math.Clamp(valveMaxY, valveMinY, _manifoldRect.Bottom - _valveHalfH - S(4f)));

            // Flange usinado à esquerda/centro.
            float pipeGap = Math.Clamp(workW * 0.05f, S(12f), S(30f));
            float bayLeft = _consoleInner.X + innerPad;
            float bayRight = _manifoldRect.Left - pipeGap;
            float bayW = MathF.Max(S(56f), bayRight - bayLeft);

            float maxRByH = (workH - S(8f)) / 2.22f;
            float maxRByW = (bayW - S(6f)) * 0.47f;
            _flangeRadius = Math.Clamp(MathF.Min(maxRByH, maxRByW), S(26f), S(82f));

            float reliefReserve = _flangeRadius * 0.18f + S(3f);
            float flangeY = workTop + reliefReserve + (workH - reliefReserve) * 0.5f;
            _flangeCenter = new Vector2(0.5f * (bayLeft + bayRight), flangeY);

            _boltCircleRadius = _flangeRadius * 0.76f;
            _boltRadius = Math.Clamp(_flangeRadius * 0.145f, S(6.5f), S(14.5f));
            _gasketOuterRadius = _flangeRadius * 0.51f;
            _gasketInnerRadius = _flangeRadius * 0.39f;
            _boreRadius = _flangeRadius * 0.355f;

            float lblDist = _boltCircleRadius + _boltRadius * 1.72f;
            for (int i = 0; i < 4; i++)
            {
                _boltCenters[i] = _flangeCenter + BoltDirs[i] * _boltCircleRadius;
                _boltLabelPos[i] = _flangeCenter + BoltDirs[i] * MathF.Min(lblDist, _flangeRadius * 1.07f);
            }

            _reliefBasePos = new Vector2(_flangeCenter.X, _flangeCenter.Y - _flangeRadius);
            _reliefVentPos = new Vector2(_flangeCenter.X, _flangeCenter.Y - _flangeRadius - S(8f));

            _pipeValveEnd = new Vector2(_valveCenter.X - _valveHalfW * 0.80f, _valveCenter.Y);
            _pipeFlangeEnd = new Vector2(_flangeCenter.X + _flangeRadius - S(1.5f), _flangeCenter.Y);
            _pipeElbowX = 0.5f * (_pipeFlangeEnd.X + _manifoldRect.Left);
            _pipeHalfH = Math.Clamp(_flangeRadius * 0.068f, 2.8f, 6.2f);
            float dyPipe = MathF.Abs(_pipeValveEnd.Y - _pipeFlangeEnd.Y);
            float dxHalf = MathF.Min(_pipeElbowX - _pipeFlangeEnd.X, _pipeValveEnd.X - _pipeElbowX);
            _pipeArcR = Math.Clamp(MathF.Min(dyPipe, dxHalf) * 0.48f, 0f, S(10f));
        }
    }
}
#endif