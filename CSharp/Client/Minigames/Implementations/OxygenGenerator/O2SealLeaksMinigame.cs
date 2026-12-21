#if CLIENT
using System;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using RepairTasksEvolved.Client.UI;
using RepairTasksEvolved.Config;

namespace RepairTasksEvolved.Client.Minigames.Implementations.OxygenGenerator
{
    public sealed class O2SealLeaksMinigame : RepairMinigameBase, IDisposable
    {
        private struct Particle
        {
            public bool Active;
            public Vector2 Pos; // relativo a _layoutOrigin
            public Vector2 Vel;
            public float Age;
            public float Life;
            public float Size;
            public byte Kind; // 0 = lasca junta, 1 = névoa solvente, 2 = glint ok, 3 = faísca erro, 4 = vapor alívio
        }

        private const int ChunkCount = ModBalanceConfig.Minigames.O2Seal.ChunkCount;
        private const int MaxParticles = 32;
        private const int AtlasSize = 256;

        private const float GaugeMaxBar = ModBalanceConfig.Minigames.O2Seal.GaugeMaxBar;
        private const float TargetMinBar = ModBalanceConfig.Minigames.O2Seal.TargetMinBar;
        private const float TargetMaxBar = ModBalanceConfig.Minigames.O2Seal.TargetMaxBar;
        private const float ReliefTriggerBar = ModBalanceConfig.Minigames.O2Seal.ReliefTriggerBar;
        private const float HoldDurationSec = ModBalanceConfig.Minigames.O2Seal.HoldDurationSec;
        private const float InvSqrt2 = 0.70710678f;

        private const float GaugeMinAng = -2.3561945f; // -135° (7h30)
        private const float GaugeMaxAng = 2.3561945f;  // +135° (4h30)
        private const float GaugeSpanAng = GaugeMaxAng - GaugeMinAng;
        private const float GaugeTargetMinAng = GaugeMinAng + (TargetMinBar / GaugeMaxBar) * GaugeSpanAng;
        private const float GaugeTargetMaxAng = GaugeMinAng + (TargetMaxBar / GaugeMaxBar) * GaugeSpanAng;
        private const float GaugeReliefAng = GaugeMinAng + (ReliefTriggerBar / GaugeMaxBar) * GaugeSpanAng;

        // Regiões sem sobreposição no atlas único 256×256 (com margem transparente/branca para evitar bleed).
        private static readonly Rectangle SrcDisc = new(0, 0, 128, 128);
        private static readonly Rectangle SrcRing = new(128, 0, 128, 128);
        private static readonly Rectangle SrcThinRing = new(0, 128, 128, 128);
        private static readonly Rectangle SrcHex = new(128, 128, 64, 64);
        private static readonly Rectangle SrcChunk = new(192, 128, 48, 48);
        private static readonly Rectangle SrcPixel = new(249, 133, 1, 1);

        private static readonly Vector2 Orig64 = new(64f, 64f);
        private static readonly Vector2 Orig32 = new(32f, 32f);
        private static readonly Vector2 Orig24 = new(24f, 24f);
        private static readonly Vector2 OrigLine = new(0f, 0.5f);

        // Direções dos 4 parafusos em 45°: #1 TL, #2 TR, #3 BR, #4 BL.
        private static readonly Vector2[] BoltDirs =
        {
            new(-InvSqrt2, -InvSqrt2),
            new( InvSqrt2, -InvSqrt2),
            new( InvSqrt2,  InvSqrt2),
            new(-InvSqrt2,  InvSqrt2)
        };

        // Ângulo para onde o CABO da chave aponta (giro de +90° CW permanece sobre o flange).
        private static readonly float[] WrenchBaseAngles =
        {
            0f,
            MathHelper.PiOver2,
            MathF.PI,
            -MathHelper.PiOver2
        };

        private static readonly float[] ChunkCos = new float[ChunkCount];
        private static readonly float[] ChunkSin = new float[ChunkCount];
        private static readonly float[] ChunkRot = new float[ChunkCount];
        private static readonly float[] ChunkSeed = new float[ChunkCount];

        // Direções base dos 12 segmentos tracejados da etapa PTFE (rotacionadas por 1 Sin/Cos por frame).
        private static readonly float[] PtfeDashCos0 = new float[12];
        private static readonly float[] PtfeDashSin0 = new float[12];
        private static readonly float[] PtfeDashCos1 = new float[12];
        private static readonly float[] PtfeDashSin1 = new float[12];

        // Trigonometria pré-calculada dos ticks do manômetro (0..25 bar).
        private static readonly float[] TickSin = new float[26];
        private static readonly float[] TickCos = new float[26];

        // Labels fixos (zero alocação por frame).
        private static readonly int[] GaugeMajorVals = { 5, 10, 15, 20 };
        private static readonly string[] GaugeMajorStrs = { "5", "10", "15", "20" };
        private static readonly string[] StepLabelFallbacks = { "SCRAPE", "DEGREASE", "PTFE", "TORQUE", "TEST" };
        private static readonly string[] StepLabelKeys =
        {
            "rte.ui.o2_seal.step_0",
            "rte.ui.o2_seal.step_1",
            "rte.ui.o2_seal.step_2",
            "rte.ui.o2_seal.step_3",
            "rte.ui.o2_seal.step_4"
        };

        // Identificadores vanilla usados nos ícones da barra e nas ferramentas ativas.
        private static readonly string[] StepIconIds = { "divingknife", "sprayer", null, "wrench", "oxygentank" };

        static O2SealLeaksMinigame()
        {
            for (int i = 0; i < ChunkCount; i++)
            {
                float a = -MathHelper.PiOver2 + (i / (float)ChunkCount) * MathHelper.TwoPi;
                ChunkCos[i] = MathF.Cos(a);
                ChunkSin[i] = MathF.Sin(a);
                ChunkRot[i] = a + MathHelper.PiOver2;
                ChunkSeed[i] = 0.84f + 0.16f * MathF.Sin(i * 2.37f + 0.9f);

                float d0 = (i / 12f) * MathHelper.TwoPi;
                float d1 = d0 + 0.28f;
                PtfeDashCos0[i] = MathF.Cos(d0);
                PtfeDashSin0[i] = MathF.Sin(d0);
                PtfeDashCos1[i] = MathF.Cos(d1);
                PtfeDashSin1[i] = MathF.Sin(d1);
            }

            for (int i = 0; i <= 25; i++)
            {
                float ta = GaugeMinAng + (i / 25f) * GaugeSpanAng;
                TickSin[i] = MathF.Sin(ta);
                TickCos[i] = -MathF.Cos(ta);
            }
        }

        // Atlas procedural único assado UMA VEZ na GPU (zero SetData por frame, mínimo de trocas de textura).
        private static GraphicsDevice _texDevice;
        private static Texture2D _atlasTex;

        // Sprites vanilla em cache (células da barra e ferramentas nativas).
        private static Sprite _stepCellSprite;
        private static bool _vanillaStylesResolved;
        private static readonly Sprite[] _stepIcons = new Sprite[5];
        private static readonly Color[] _stepIconColors = new Color[5];
        private static Sprite _scraperWorldSprite;
        private static Color _scraperWorldColor = Color.White;
        private static Sprite _sprayerWorldSprite;
        private static Color _sprayerWorldColor = Color.White;
        private static Sprite _wrenchWorldSprite;
        private static Color _wrenchWorldColor = Color.White;
        private static bool _itemSpritesResolved;

        // Labels localizados cacheados em OnInitialize (zero consulta a dicionário durante Draw).
        private readonly string[] _stepLabels = new string[5];
        private string _valveLabelLocked = "LOCKED";
        private string _valveLabelOpen = "OPEN";
        private string _valveLabelShut = "VALVE";

        // 0 = raspar crosta, 1 = desengraxar óleo, 2 = assentar PTFE, 3 = torque em cruz, 4 = válvula/teste 20 bar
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

        // Etapa 3: torque progressivo em cruz.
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

        // Etapa 4: válvula de esfera, tubo dobrado, manômetro Bourdon e varredura de espuma.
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

        // Rastreamento contínuo do mouse e ocultação segura do cursor nativo.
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

        // Geometria de layout em cache (só recalcula quando canvasRect ou Scale mudam).
        private Rectangle _lastCanvasRect = Rectangle.Empty;
        private float _lastLayoutScale = -1f;
        private Vector2 _layoutOrigin;
        private Rectangle _stripRect = Rectangle.Empty;
        private readonly Rectangle[] _stripCells = new Rectangle[5];
        private bool _stripShowText;
        private float _stripScale;
        private float _headerScale;
        private float _boreScale;
        private float _gaugeTickTextScale;
        private float _gaugeReadoutScale;
        private float _valveLblScale;

        private Vector2 _flangeCenter;
        private float _flangeRadius;
        private float _boltCircleRadius;
        private float _boltRadius;
        private float _boltHitRadiusSq;
        private float _washerRadius;
        private float _hexScale;
        private float _gasketInnerRadius;
        private float _gasketOuterRadius;
        private float _midGasketRadius;
        private float _gasketScale;
        private float _stepRingRadius;
        private float _boreRadius;
        private float _ptfeDashThick;
        private float _scrapeHitRadiusSq;
        private float _degreaseHitRadiusSq;
        private float _ptfeSnapRadiusSq;
        private float _ptfeClickRadiusSq;

        private readonly Vector2[] _boltCenters = new Vector2[4];
        private readonly Vector2[] _chunkPositions = new Vector2[ChunkCount];
        private Vector2 _reliefBasePos;
        private Vector2 _reliefVentPos;

        private Vector2 _gaugeCenter;
        private float _gaugeRadius;
        private Rectangle _gaugeWinRect = Rectangle.Empty;
        private readonly Vector2[] _gaugeArcNeutral = new Vector2[13];
        private readonly Vector2[] _gaugeArcGreen = new Vector2[7];
        private readonly Vector2[] _gaugeArcRed = new Vector2[5];
        private readonly Vector2[] _gaugeTickStart = new Vector2[26];
        private readonly Vector2[] _gaugeTickEnd = new Vector2[26];
        private readonly Vector2[] _gaugeLabelPos = new Vector2[4];

        private Vector2 _valveCenter;
        private float _valveHalfW;
        private float _valveHalfH;
        private float _valveLeverLen;
        private Rectangle _valveBoxRect = Rectangle.Empty;
        private Rectangle _valveFramePadRect = Rectangle.Empty;
        private Rectangle _valveHitRect = Rectangle.Empty;
        private Rectangle _pipeNutFlange = Rectangle.Empty;
        private Rectangle _pipeNutValve = Rectangle.Empty;
        private Vector2 _pipeValveEnd;
        private Vector2 _pipeFlangeEnd;
        private Vector2 _pipeC1;
        private Vector2 _pipeC2;
        private Vector2 _capA;
        private Vector2 _capB;
        private float _pipeThickness;
        private float _pipeOuterThick;
        private float _pipeInnerThick;
        private float _pipeLen1;
        private float _pipeLen2;
        private float _pipeLen3;
        private float _pipeTotalLen;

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
        private string _gaugeText = "0.0b";
        private string _boreText = "";
        private string _headerText = "";

        // Paleta vanilla dessaturada alinhada à UI nativa do Barotrauma.
        private static readonly Color VanillaCream = new(224, 218, 188, 255);
        private static readonly Color VanillaTextDim = new(138, 140, 134, 210);
        private static readonly Color VanillaGreen = new(106, 170, 114, 255);
        private static readonly Color VanillaAmber = new(206, 152, 82, 255);
        private static readonly Color VanillaSteelBlue = new(124, 162, 178, 255);
        private static readonly Color VanillaRed = new(184, 74, 66, 255);
        private static readonly Color VanillaBorder = new(78, 86, 86, 210);
        private static readonly Color FaintOutline = new(218, 214, 188, 34);

        private static readonly Color FlangeSteel = new(76, 81, 82, 255);
        private static readonly Color FlangeRim = new(118, 124, 122, 255);
        private static readonly Color FlangeStep = new(54, 58, 60, 255);
        private static readonly Color GrooveBg = new(14, 16, 17, 255);
        private static readonly Color BoreBg = new(9, 11, 12, 255);
        private static readonly Color PipeOuterCol = new(44, 48, 50, 255);
        private static readonly Color PipeBodyCol = new(88, 94, 96, 255);
        private static readonly Color BrassCol = new(140, 116, 74, 255);
        private static readonly Color BrassDarkCol = new(88, 72, 46, 255);
        private static readonly Color GaugeFaceCol = new(16, 18, 19, 250);
        private static readonly Color ValveBodyCol = new(22, 25, 26, 225);
        private static readonly Color ValveLeverRed = new(146, 56, 48, 255);
        private static readonly Color OilCol = new(98, 84, 38, 225);
        private static readonly Color PtfeCol = new(204, 208, 204, 248);
        private static readonly Color PtfeSealedCol = new(156, 192, 162, 248);
        private static readonly Color BoltSteelCol = new(102, 108, 110, 255);
        private static readonly Color BoltHoverCol = new(134, 140, 140, 255);
        private static readonly Color BoltIdleCol = new(68, 73, 74, 255);
        private static readonly Color BoltDoneCol = new(64, 96, 68, 255);
        private static readonly Color WasherCol = new(48, 52, 54, 255);
        private static readonly Color WasherDoneCol = new(64, 86, 68, 255);
        private static readonly Color PipEmptyCol = new(28, 32, 34, 210);
        private static readonly Color ShadowCol = new(0, 0, 0, 128);
        private static readonly Color ShadowTextCol = new(0, 0, 0, 230);
        private static readonly Color SlotFill = new(14, 17, 18, 190);
        private static readonly Color SlotActive = new(32, 36, 36, 220);
        private static readonly Color SlotDone = new(20, 30, 22, 210);
        private static readonly Color MistCol = new(168, 192, 200, 255);
        private static readonly Color SteamCol = new(208, 212, 208, 255);
        private static readonly Color FlakeCol = new(150, 98, 60, 255);

        private static readonly Color GasTintOk = new(22, 42, 28, 255);
        private static readonly Color GasTintOver = new(48, 20, 18, 255);
        private static readonly Color GasTintNorm = new(20, 36, 44, 255);
        private static readonly Color CellTintDone = new(156, 194, 160, 200);
        private static readonly Color CellTintActive = new(210, 208, 196, 225);
        private static readonly Color CellTintIdle = new(96, 102, 104, 175);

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

            _maxAttempts = Context.EffectiveSkillFactor >= ModBalanceConfig.Minigames.O2Seal.HighSkillAttemptsThreshold
                ? ModBalanceConfig.Minigames.O2Seal.AttemptsHighSkill
                : ModBalanceConfig.Minigames.O2Seal.AttemptsLowSkill;
            _attemptsLeft = _maxAttempts;

            for (int i = 0; i < 5; i++)
            {
                _stepLabels[i] = T(StepLabelKeys[i], StepLabelFallbacks[i]);
            }
            _valveLabelLocked = T("rte.ui.o2_seal.v_lock", "LOCKED");
            _valveLabelOpen = T("rte.ui.o2_seal.v_open", "OPEN");
            _valveLabelShut = T("rte.ui.o2_seal.v_shut", "VALVE");

            _lastCanvasRect = Rectangle.Empty;
            _lastTextHash = int.MinValue;
            UpdateTextCaches();
        }

        public override bool ShouldHideDefaultCursor(Rectangle canvasRect, Vector2 mousePos)
        {
            if (_isEnding || PendingOutcome.HasValue)
            {
                return false;
            }

            bool inside = canvasRect.Contains(mousePos);
            return ((_stage == 0 || _stage == 1 || (_stage == 2 && !_ptfeSnapped)) && (inside || _pointerDown))
                || (_stage == 3 && (_activeBolt >= 0 || _hoveredBolt >= 0 || (_wrenchRecoilTimer > 0f && _recoilBolt >= 0)));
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
            float liftDiff = targetLift - _reliefLift;
            if (MathF.Abs(liftDiff) > 0.002f)
            {
                _reliefLift += liftDiff * (1f - MathF.Exp(-18f * dt));
            }
            else
            {
                _reliefLift = targetLift;
            }

            if (_transientTimer > 0f)
            {
                _transientTimer = MathF.Max(0f, _transientTimer - dt);
                if (_transientTimer <= 0f) _transientMsg = "";
            }

            if (_stage == 3)
            {
                for (int i = 0; i < 4; i++)
                {
                    if (_boltErrorTimer[i] > 0f) _boltErrorTimer[i] = MathF.Max(0f, _boltErrorTimer[i] - dt);
                    float targetComp = _boltTorqued[i] ? 1f : _boltTorque[i] * 0.48f;
                    float diff = targetComp - _boltCompressAnim[i];
                    _boltCompressAnim[i] = MathF.Abs(diff) < 0.004f ? targetComp : _boltCompressAnim[i] + diff * (1f - MathF.Exp(-15f * dt));
                }
            }

            // Detecta soltar do botão esquerdo sem exigir override OnMouseUp.
            if (_pointerDown && Mouse.GetState().LeftButton != ButtonState.Pressed)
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
                float bestSq = _boltHitRadiusSq;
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
                _hoverValve = _valveHitRect.Contains(mousePos);
            }
        }

        public override void OnMouseDown(MinigameMouseButton button, Vector2 mousePos, Rectangle canvasRect)
        {
            if (_isEnding || button != MinigameMouseButton.Left) return;

            UpdateLayout(canvasRect);
            _pointerDown = true;
            _cursorScreen = mousePos;
            _prevCursorScreen = mousePos;
            _hasPrevMouse = true;

            if (_stage == 2)
            {
                if (_ptfeRequireFreshClick) return;

                if (_ptfeSnappedPreview || Vector2.DistanceSquared(mousePos, _flangeCenter) <= _ptfeClickRadiusSq)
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

            if (_stage == 4 && !_leakScanActive && _valveHitRect.Contains(mousePos))
            {
                _valveHeld = true;
                Context.Audio.PlaySwitchToggle();
            }
        }

        private void HandlePointerRelease()
        {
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
            SpawnReliefBurst(14);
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
            SpawnRingBurst(12, 2);
        }

        protected override void OnConfirmShortcut()
        {
            // Interação física direta com o mouse: ignora Enter para evitar pular/errar etapas.
        }

        private void UpdateScrapeStage(float dt, Vector2 mousePos)
        {
            if (!_pointerDown) return;

            Vector2 moveVec = _cursorScreen - _prevCursorScreen;
            float moveSpeed = moveVec.Length();

            int removedNow = 0;
            for (int i = 0; i < ChunkCount; i++)
            {
                if (_crustAmount[i] <= 0f) continue;

                Vector2 chunkPos = _chunkPositions[i];
                if (DistToSegmentSq(chunkPos.X, chunkPos.Y, _prevCursorScreen.X, _prevCursorScreen.Y, mousePos.X, mousePos.Y) <= _scrapeHitRadiusSq)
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
                SpawnRingBurst(10, 2);
            }
        }

        private void UpdateDegreaseStage(float dt, Vector2 mousePos)
        {
            if (!_pointerDown) return;

            Vector2 moveVec = _cursorScreen - _prevCursorScreen;
            float moveSpeed = moveVec.Length();

            for (int i = 0; i < ChunkCount; i++)
            {
                if (_oilAmount[i] <= 0f) continue;

                Vector2 patchPos = _chunkPositions[i];
                if (DistToSegmentSq(patchPos.X, patchPos.Y, _prevCursorScreen.X, _prevCursorScreen.Y, mousePos.X, mousePos.Y) <= _degreaseHitRadiusSq)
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
                _stage = 2;
                _ptfePopAnim = 0f;
                _ptfeSnapped = false;
                _ptfeRequireFreshClick = _pointerDown;
                _ptfePos = _flangeCenter + new Vector2(S(14f), -S(14f));
                Context.Audio.PlayWireSnap();
                SpawnRingBurst(10, 2);
            }
        }

        private void UpdatePtfeStage(float dt, Vector2 mousePos)
        {
            if (_ptfePopAnim < 1f)
            {
                _ptfePopAnim = MathF.Min(1f, _ptfePopAnim + dt * 4.5f);
            }

            _ptfeSnappedPreview = Vector2.DistanceSquared(mousePos, _flangeCenter) <= _ptfeSnapRadiusSq;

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
                _hoveredBolt = -1;
                SpawnBoltBurst(_boltCenters[idx], 8, 2);

                if (_torquedCount == 4)
                {
                    _stage = 4;
                    Context.Audio.PlayWireSnap();
                    SpawnRingBurst(12, 2);
                }
                else
                {
                    Context.Audio.PlayTorqueClick();
                }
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
                    SpawnRingBurst(14, 2);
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
                    if (_ventSpawnAccum >= 0.045f)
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
            _faultFlashTimer = 0.50f;
            _shakeTimer = 0.26f;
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
        }

        private int FindBoltAt(Vector2 pos)
        {
            float bestSq = _boltHitRadiusSq;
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

        private void SpawnParticle(Vector2 localPos, Vector2 vel, float life, float size, byte kind)
        {
            ref Particle p = ref _particles[_particleCursor];
            if (!p.Active) _activeParticleCount++;
            p.Active = true;
            p.Pos = localPos;
            p.Vel = vel;
            p.Age = 0f;
            p.Life = life;
            p.Size = size;
            p.Kind = kind;
            _particleCursor = (_particleCursor + 1) % MaxParticles;
        }

        private void SpawnScrapeFlakes(Vector2 screenPos, Vector2 dragVel, int count)
        {
            Vector2 local = screenPos - _layoutOrigin;
            float lenSq = dragVel.LengthSquared();
            Vector2 baseDir = lenSq > 0.25f ? (dragVel / MathF.Sqrt(lenSq)) : new Vector2(0f, -1f);
            for (int i = 0; i < count; i++)
            {
                float jitter = (float)(Rng.NextDouble() * 1.4 - 0.7);
                float c = MathF.Cos(jitter), s = MathF.Sin(jitter);
                Vector2 dir = new Vector2(baseDir.X * c - baseDir.Y * s, baseDir.X * s + baseDir.Y * c);
                float spd = 30f + (float)(Rng.NextDouble() * 40f);
                SpawnParticle(local, dir * spd, 0.25f + (float)Rng.NextDouble() * 0.20f, 3.2f, 0);
            }
        }

        private void SpawnSolventMist(Vector2 screenPos, int count)
        {
            Vector2 local = screenPos - _layoutOrigin;
            for (int i = 0; i < count; i++)
            {
                float a = (float)(Rng.NextDouble() * Math.PI * 2.0);
                float spd = 12f + (float)(Rng.NextDouble() * 22f);
                SpawnParticle(local, new Vector2(MathF.Cos(a) * spd, MathF.Sin(a) * spd), 0.30f + (float)Rng.NextDouble() * 0.22f, 5.5f, 1);
            }
        }

        private void SpawnRingBurst(int count, byte kind)
        {
            Vector2 centerLocal = _flangeCenter - _layoutOrigin;
            float step = MathHelper.TwoPi / count;
            float cs = MathF.Cos(step), sn = MathF.Sin(step);
            float dx = 1f, dy = 0f;
            for (int i = 0; i < count; i++)
            {
                Vector2 dir = new Vector2(dx, dy);
                float spd = 18f + (float)(Rng.NextDouble() * 24f);
                SpawnParticle(centerLocal + dir * _midGasketRadius, dir * spd, 0.28f + (float)Rng.NextDouble() * 0.20f, 3.4f, kind);
                float ndx = dx * cs - dy * sn;
                float ndy = dx * sn + dy * cs;
                dx = ndx;
                dy = ndy;
            }
        }

        private void SpawnBoltBurst(Vector2 screenPos, int count, byte kind)
        {
            Vector2 local = screenPos - _layoutOrigin;
            for (int i = 0; i < count; i++)
            {
                float a = (float)(Rng.NextDouble() * Math.PI * 2.0);
                float spd = 22f + (float)(Rng.NextDouble() * 38f);
                SpawnParticle(local, new Vector2(MathF.Cos(a) * spd, MathF.Sin(a) * spd), 0.22f + (float)Rng.NextDouble() * 0.18f, 3.4f, kind);
            }
        }

        private void SpawnReliefBurst(int count)
        {
            Vector2 local = _reliefVentPos - _layoutOrigin;
            for (int i = 0; i < count; i++)
            {
                float vx = (float)(Rng.NextDouble() * 38.0 - 19.0);
                float vy = -38f - (float)(Rng.NextDouble() * 48.0);
                SpawnParticle(local, new Vector2(vx, vy), 0.34f + (float)Rng.NextDouble() * 0.24f, 6.2f, 4);
            }
        }

        private void UpdateParticles(float dt)
        {
            if (_activeParticleCount <= 0) return;

            float drag = 1f - 2.6f * dt;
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
                else p.Vel *= drag;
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
                _ => _gaugeText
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

        private static void EnsureProceduralAtlas(GraphicsDevice gd)
        {
            if (gd == null || gd.IsDisposed) return;
            if (_texDevice == gd && _atlasTex != null && !_atlasTex.IsDisposed) return;

            if (_atlasTex != null && !_atlasTex.IsDisposed) _atlasTex.Dispose();
            _texDevice = gd;

            var tex = new Texture2D(gd, AtlasSize, AtlasSize, false, SurfaceFormat.Color);
            var data = new Color[AtlasSize * AtlasSize];

            // 1. Disco suave em (0, 0, 128, 128), raio efetivo 61px (borda 0px garantida).
            for (int y = 0; y < 128; y++)
            {
                float dy = y + 0.5f - 64f;
                int row = y * AtlasSize;
                for (int x = 0; x < 128; x++)
                {
                    float dx = x + 0.5f - 64f;
                    float dist = MathF.Sqrt(dx * dx + dy * dy);
                    byte ab = (byte)(Math.Clamp((61.7f - dist) / 1.4f, 0f, 1f) * 255f);
                    data[row + x] = new Color(ab, ab, ab, ab);
                }
            }

            // 2. Anel grosso em (128, 0, 128, 128).
            BakeRingRegion(data, 128, 0, 128, 0.406f, 0.056f);

            // 3. Anel fino em (0, 128, 128, 128).
            BakeRingRegion(data, 0, 128, 128, 0.455f, 0.018f);

            // 4. Sextavado com chanfro em (128, 128, 64, 64).
            const float hexR = 64f * 0.40f;
            const float kx = -0.866025404f, ky = 0.5f, kz = 0.577350269f;
            for (int y = 0; y < 64; y++)
            {
                float py = y + 0.5f - 32f;
                int row = (128 + y) * AtlasSize + 128;
                for (int x = 0; x < 64; x++)
                {
                    float px = x + 0.5f - 32f;
                    float ax = MathF.Abs(px), ay = MathF.Abs(py);
                    float d = MathF.Min(kx * ax + ky * ay, 0f);
                    ax -= 2f * d * kx;
                    ay -= 2f * d * ky;
                    ax -= Math.Clamp(ax, -kz * hexR, kz * hexR);
                    ay -= hexR;
                    float len = MathF.Sqrt(ax * ax + ay * ay);
                    float sdf = ay < 0f ? -len : len;
                    float a = Math.Clamp((0.8f - sdf) / 1.6f, 0f, 1f);

                    float bevel = Math.Clamp((-px - py) / (hexR * 2.4f) + 0.65f, 0.45f, 1.0f);
                    if (sdf > -1.8f) bevel = Math.Min(1.0f, bevel + 0.12f);
                    byte v = (byte)(bevel * a * 255f);
                    byte ab = (byte)(a * 255f);
                    data[row + x] = new Color(v, v, v, ab);
                }
            }

            // 5. Lasca de junta/crosta em (192, 128, 48, 48).
            for (int y = 1; y < 47; y++)
            {
                float dy = (y + 0.5f - 24f) / 24f;
                int row = (128 + y) * AtlasSize + 192;
                for (int x = 1; x < 47; x++)
                {
                    float dx = (x + 0.5f - 24f) / 24f;
                    float ang = MathF.Atan2(dy, dx);
                    float rad = MathF.Sqrt((dx * dx) / 0.85f + (dy * dy) / 0.48f);
                    float edge = 0.78f + 0.14f * MathF.Sin(ang * 5f + 0.4f) + 0.08f * MathF.Cos(ang * 9f - 0.8f);
                    float a = Math.Clamp((edge - rad) / 0.16f, 0f, 1f);

                    float shade = Math.Clamp(1.0f - rad * 0.45f + (-dx - dy) * 0.18f, 0.35f, 1.0f);
                    data[row + x] = new Color(
                        (byte)Math.Clamp(MathHelper.Lerp(54f, 148f, shade) * a, 0f, 255f),
                        (byte)Math.Clamp(MathHelper.Lerp(32f, 94f, shade) * a, 0f, 255f),
                        (byte)Math.Clamp(MathHelper.Lerp(22f, 58f, shade) * a, 0f, 255f),
                        (byte)(a * 255f));
                }
            }

            // 6. Bloco sólido branco 12×12 em (244..255, 128..139) -> SrcPixel no centro (249, 133).
            for (int y = 128; y < 140; y++)
            {
                int row = y * AtlasSize;
                for (int x = 244; x < 256; x++)
                {
                    data[row + x] = Color.White;
                }
            }

            tex.SetData(data);
            _atlasTex = tex;
        }

        private static void BakeRingRegion(Color[] data, int ox, int oy, int size, float midNorm, float halfWidthNorm)
        {
            float c = size * 0.5f;
            float midR = size * midNorm;
            float halfW = size * halfWidthNorm;

            for (int y = 0; y < size; y++)
            {
                float dy = y + 0.5f - c;
                int row = (oy + y) * AtlasSize + ox;
                for (int x = 0; x < size; x++)
                {
                    float dx = x + 0.5f - c;
                    float d = MathF.Abs(MathF.Sqrt(dx * dx + dy * dy) - midR);
                    byte ab = (byte)(Math.Clamp((halfW + 0.7f - d) / 1.4f, 0f, 1f) * 255f);
                    data[row + x] = new Color(ab, ab, ab, ab);
                }
            }
        }

        private static void EnsureVanillaAssets()
        {
            if (!_vanillaStylesResolved)
            {
                _vanillaStylesResolved = true;
                _stepCellSprite = TryGetVanillaStyle("InnerFrame", "GUIButton", "GUIFrame");
            }

            if (!_itemSpritesResolved)
            {
                _itemSpritesResolved = true;
                for (int i = 0; i < StepIconIds.Length; i++)
                {
                    if (StepIconIds[i] != null)
                    {
                        TryGetItemSprite(StepIconIds[i], preferInventoryIcon: true, out _stepIcons[i], out _stepIconColors[i]);
                    }
                }

                TryGetItemSprite("divingknife", preferInventoryIcon: false, out _scraperWorldSprite, out _scraperWorldColor);
                TryGetItemSprite("sprayer", preferInventoryIcon: false, out _sprayerWorldSprite, out _sprayerWorldColor);
                TryGetItemSprite("wrench", preferInventoryIcon: false, out _wrenchWorldSprite, out _wrenchWorldColor);
            }
        }

        private static Sprite TryGetVanillaStyle(params string[] names)
        {
            for (int i = 0; i < names.Length; i++)
            {
                GUIComponentStyle style = GUIStyle.GetComponentStyle(names[i]);
                Sprite sprite = style?.GetDefaultSprite();
                if (IsSpriteValid(sprite)) return sprite;
            }
            return null;
        }

        private static void DrawNineSliceSprite(SpriteBatch sb, Sprite sprite, Rectangle dest, Color tint, int borderSrc)
        {
            if (!IsSpriteValid(sprite) || dest.Width <= 0 || dest.Height <= 0) return;

            Rectangle src = sprite.SourceRect;
            if (src.Width < 3 || src.Height < 3)
            {
                sb.Draw(sprite.Texture, dest, src, tint);
                return;
            }

            int bX = Math.Clamp(borderSrc, 1, Math.Max(1, src.Width / 3));
            int bY = Math.Clamp(borderSrc, 1, Math.Max(1, src.Height / 3));
            int dX = Math.Min(bX, dest.Width / 2);
            int dY = Math.Min(bY, dest.Height / 2);

            int sx0 = src.X, sx1 = src.X + bX, sx2 = src.Right - bX;
            int sy0 = src.Y, sy1 = src.Y + bY, sy2 = src.Bottom - bY;
            int sMidW = src.Width - bX * 2;
            int sMidH = src.Height - bY * 2;

            int dx0 = dest.X, dx1 = dest.X + dX, dx2 = dest.Right - dX;
            int dy0 = dest.Y, dy1 = dest.Y + dY, dy2 = dest.Bottom - dY;
            int dMidW = dest.Width - dX * 2;
            int dMidH = dest.Height - dY * 2;

            Texture2D tex = sprite.Texture;
            if (dX > 0 && dY > 0)
            {
                sb.Draw(tex, new Rectangle(dx0, dy0, dX, dY), new Rectangle(sx0, sy0, bX, bY), tint);
                sb.Draw(tex, new Rectangle(dx2, dy0, dX, dY), new Rectangle(sx2, sy0, bX, bY), tint);
                sb.Draw(tex, new Rectangle(dx0, dy2, dX, dY), new Rectangle(sx0, sy2, bX, bY), tint);
                sb.Draw(tex, new Rectangle(dx2, dy2, dX, dY), new Rectangle(sx2, sy2, bX, bY), tint);
            }
            if (dMidW > 0 && sMidW > 0 && dY > 0)
            {
                sb.Draw(tex, new Rectangle(dx1, dy0, dMidW, dY), new Rectangle(sx1, sy0, sMidW, bY), tint);
                sb.Draw(tex, new Rectangle(dx1, dy2, dMidW, dY), new Rectangle(sx1, sy2, sMidW, bY), tint);
            }
            if (dMidH > 0 && sMidH > 0 && dX > 0)
            {
                sb.Draw(tex, new Rectangle(dx0, dy1, dX, dMidH), new Rectangle(sx0, sy1, bX, sMidH), tint);
                sb.Draw(tex, new Rectangle(dx2, dy1, dX, dMidH), new Rectangle(sx2, sy1, bX, sMidH), tint);
            }
            if (dMidW > 0 && dMidH > 0 && sMidW > 0 && sMidH > 0)
            {
                sb.Draw(tex, new Rectangle(dx1, dy1, dMidW, dMidH), new Rectangle(sx1, sy1, sMidW, sMidH), tint);
            }
        }

        private static bool TryGetItemSprite(string id, bool preferInventoryIcon, out Sprite sprite, out Color color)
        {
            sprite = null;
            color = Color.White;
            if (!ItemPrefab.Prefabs.TryGet(id, out ItemPrefab prefab) || prefab == null) return false;

            Sprite chosen = preferInventoryIcon ? (prefab.InventoryIcon ?? prefab.Sprite) : (prefab.Sprite ?? prefab.InventoryIcon);
            if (chosen?.Texture == null || chosen.Texture.IsDisposed) return false;

            sprite = chosen;
            color = preferInventoryIcon ? prefab.InventoryIconColor : Color.White;
            return true;
        }

        private static bool IsSpriteValid(Sprite s)
            => s?.Texture != null && !s.Texture.IsDisposed && s.SourceRect.Width > 0 && s.SourceRect.Height > 0;

        public override void Draw(SpriteBatch sb, Rectangle canvasRect, Vector2 mousePos)
        {
            UpdateLayout(canvasRect);
            EnsureProceduralAtlas(sb.GraphicsDevice);
            EnsureVanillaAssets();

            if (_atlasTex == null) return;

            Vector2 sh = Vector2.Zero;
            if (_shakeTimer > 0f)
            {
                float k = _shakeTimer / 0.26f;
                sh = new Vector2(
                    (int)MathF.Round(MathF.Sin(_elapsed * 82f) * S(2.5f) * k),
                    (int)MathF.Round(MathF.Cos(_elapsed * 68f) * S(1.2f) * k));
            }
            int sxOff = (int)sh.X;
            int syOff = (int)sh.Y;

            // --- PASSO 1: TODAS as formas no atlas único (1 único batch de GPU!) ---
            if (_faultFlashTimer > 0f)
            {
                FillRect(sb, canvasRect, VanillaRed * ((_faultFlashTimer / 0.50f) * 0.14f));
            }

            DrawAttemptPips(sb, canvasRect);
            DrawPipeAndCapillary(sb, sh);
            DrawReliefValve(sb, sh);
            DrawFlangeShapes(sb, sh);
            DrawGaugeShapes(sb, sh);
            DrawValveShapes(sb, sh, sxOff, syOff);
            DrawParticles(sb, sh);

            // --- PASSO 2: Textos (agrupados na textura da fonte) ---
            DrawHudTexts(sb, canvasRect, sh);

            // --- PASSO 3: Anel PTFE flutuante por cima do flange e do texto central (etapa 2) ---
            if (_stage == 2 && !_ptfeSnapped)
            {
                DrawFloatingPtfe(sb, sh);
            }

            // --- PASSO 4: Barra inferior de etapas agrupada por textura ---
            DrawVanillaStepStrip(sb, sxOff, syOff);

            // --- PASSO 5: Ferramentas físicas nativas por cima de tudo ---
            if (!_isEnding)
            {
                if (_stage == 0)
                {
                    DrawCursorToolSprite(sb, _scraperWorldSprite, _scraperWorldColor, isScraper: true, sxOff, syOff);
                }
                else if (_stage == 1)
                {
                    DrawCursorToolSprite(sb, _sprayerWorldSprite, _sprayerWorldColor, isScraper: false, sxOff, syOff);
                }
                else if (_stage == 3)
                {
                    DrawWrenchOverlay(sb, sxOff, syOff);
                }
            }
        }

        private void DrawAttemptPips(SpriteBatch sb, Rectangle canvasRect)
        {
            int pipW = Math.Max(6, Si(8));
            int pipH = Math.Max(5, Si(5));
            int pipGap = Math.Max(3, Si(4));
            int py = canvasRect.Y + Si(7);
            for (int i = 0; i < _maxAttempts; i++)
            {
                int px = canvasRect.Right - Si(8) - (i + 1) * pipW - i * pipGap;
                Rectangle pipRect = new Rectangle(px, py, pipW, pipH);
                Color pipFill = i < _attemptsLeft
                    ? (_faultFlashTimer > 0f ? VanillaRed : VanillaGreen)
                    : PipEmptyCol;
                FillRect(sb, pipRect, pipFill);
                StrokeRect(sb, pipRect, VanillaBorder, 1);
            }
        }

        private void DrawPipeAndCapillary(SpriteBatch sb, Vector2 sh)
        {
            Vector2 pV = _pipeValveEnd + sh;
            Vector2 pF = _pipeFlangeEnd + sh;
            Vector2 c1 = _pipeC1 + sh;
            Vector2 c2 = _pipeC2 + sh;

            DrawPixelLine(sb, pV, c1, PipeOuterCol, _pipeOuterThick);
            DrawPixelLine(sb, c1, c2, PipeOuterCol, _pipeOuterThick);
            DrawPixelLine(sb, c2, pF, PipeOuterCol, _pipeOuterThick);
            DrawDisc(sb, c1, _pipeOuterThick * 0.5f, PipeOuterCol);
            DrawDisc(sb, c2, _pipeOuterThick * 0.5f, PipeOuterCol);

            DrawPixelLine(sb, pV, c1, PipeBodyCol, _pipeThickness);
            DrawPixelLine(sb, c1, c2, PipeBodyCol, _pipeThickness);
            DrawPixelLine(sb, c2, pF, PipeBodyCol, _pipeThickness);
            DrawDisc(sb, c1, _pipeThickness * 0.5f, PipeBodyCol);
            DrawDisc(sb, c2, _pipeThickness * 0.5f, PipeBodyCol);

            DrawPixelLine(sb, pV, c1, BoreBg, _pipeInnerThick);
            DrawPixelLine(sb, c1, c2, BoreBg, _pipeInnerThick);
            DrawPixelLine(sb, c2, pF, BoreBg, _pipeInnerThick);

            if (_pressureBar > 0.2f || _valveOpenVisual > 0.05f)
            {
                Color flowCol = _leakScanActive
                    ? VanillaGreen
                    : (_pressureBar > TargetMaxBar ? VanillaRed : VanillaSteelBlue);
                float baseAlpha = _leakScanActive ? 0.65f : Math.Clamp(_pressureBar / 20f, 0.22f, 0.72f);
                Color tinted = flowCol * baseAlpha;
                DrawPixelLine(sb, pV, c1, tinted, _pipeInnerThick);
                DrawPixelLine(sb, c1, c2, tinted, _pipeInnerThick);
                DrawPixelLine(sb, c2, pF, tinted, _pipeInnerThick);

                if (_valveHeld || _pressureBar > 0.5f)
                {
                    float dotR = _pipeInnerThick * 0.78f;
                    DrawDisc(sb, SamplePipePoint(_flowPhase, sh), dotR, flowCol);
                    DrawDisc(sb, SamplePipePoint((_flowPhase + 0.5f) % 1f, sh), dotR, flowCol);
                }
            }

            int sx = (int)sh.X, sy = (int)sh.Y;
            FillRect(sb, UiGeometry.OffsetRect(_pipeNutFlange, sx, sy), BrassCol);
            FillRect(sb, UiGeometry.OffsetRect(_pipeNutValve, sx, sy), BrassCol);

            if (_capB.Y > _capA.Y + 1f)
            {
                Vector2 ca = _capA + sh;
                Vector2 cb = _capB + sh;
                DrawPixelLine(sb, ca, cb, PipeOuterCol, S(5.0f));
                DrawPixelLine(sb, ca, cb, PipeBodyCol, S(3.0f));
                if (_pressureBar > 0.2f)
                {
                    Color capCol = _leakScanActive ? VanillaGreen : (_pressureBar > TargetMaxBar ? VanillaRed : VanillaSteelBlue);
                    DrawPixelLine(sb, ca, cb, capCol * Math.Clamp(_pressureBar / 20f, 0.30f, 0.85f), S(1.4f));
                }
            }
        }

        private Vector2 SamplePipePoint(float t, Vector2 sh)
        {
            float d = Math.Clamp(t, 0f, 1f) * _pipeTotalLen;
            if (d <= _pipeLen1 && _pipeLen1 > 0.01f)
            {
                return Vector2.Lerp(_pipeValveEnd, _pipeC1, d / _pipeLen1) + sh;
            }
            d -= _pipeLen1;
            if (d <= _pipeLen2 && _pipeLen2 > 0.01f)
            {
                return Vector2.Lerp(_pipeC1, _pipeC2, d / _pipeLen2) + sh;
            }
            d -= _pipeLen2;
            return (_pipeLen3 > 0.01f ? Vector2.Lerp(_pipeC2, _pipeFlangeEnd, Math.Clamp(d / _pipeLen3, 0f, 1f)) : _pipeFlangeEnd) + sh;
        }

        private void DrawReliefValve(SpriteBatch sb, Vector2 sh)
        {
            Vector2 basePt = _reliefBasePos + sh;
            float liftPx = _reliefLift * S(3.8f);
            float stemTop = basePt.Y - S(6.5f) - liftPx;
            bool bursting = _reliefBurstTimer > 0f;

            int bw = Math.Max(7, Si(9));
            int bh = Math.Max(4, Si(5));
            FillRect(sb, new Rectangle((int)basePt.X - bw / 2, (int)basePt.Y - bh + 2, bw, bh), BrassCol);

            Color stemCol = bursting ? VanillaRed : FlangeRim;
            DrawPixelLine(sb, new Vector2(basePt.X, basePt.Y - bh + 2), new Vector2(basePt.X, stemTop), stemCol, S(2.6f));
            Color coilCol = VanillaCream * 0.7f;
            float halfCoil = S(3.2f);
            for (int c = 0; c < 2; c++)
            {
                float cy = MathHelper.Lerp(basePt.Y - bh, stemTop + S(1.5f), (c + 0.5f) / 2f);
                DrawPixelLine(sb, new Vector2(basePt.X - halfCoil, cy), new Vector2(basePt.X + halfCoil, cy), coilCol, 1.2f);
            }

            int cw = Math.Max(10, Si(12));
            int ch = Math.Max(3, Si(4));
            FillRect(sb, new Rectangle((int)basePt.X - cw / 2, (int)stemTop - ch / 2, cw, ch), bursting ? VanillaRed : FlangeRim);
        }

        private void DrawFlangeShapes(SpriteBatch sb, Vector2 sh)
        {
            Vector2 fc = _flangeCenter + sh;
            float pulseFast = 0.55f + 0.45f * MathF.Sin(_elapsed * 10f);

            // Sombra suave + disco principal + degrau + chanfro externo.
            DrawDisc(sb, fc + new Vector2(S(2f), S(3f)), _flangeRadius + S(1.5f), ShadowCol);
            DrawDisc(sb, fc, _flangeRadius, FlangeSteel);
            DrawThinRing(sb, fc, _stepRingRadius, FlangeStep);
            Color rimCol = _leakScanActive || (_isEnding && _endIsSuccess) ? VanillaGreen : FlangeRim;
            DrawThinRing(sb, fc, _flangeRadius, rimCol);

            // Canal de vedação escuro.
            DrawRing(sb, fc, _gasketScale, GrooveBg);

            // Conteúdo do canal por etapa.
            if (_stage == 0)
            {
                float span = _gasketOuterRadius - _gasketInnerRadius;
                for (int i = 0; i < ChunkCount; i++)
                {
                    float amt = _crustAmount[i];
                    if (amt <= 0.01f) continue;

                    float chunkW = span * (1.20f + 0.55f * amt) * ChunkSeed[i];
                    float chunkH = chunkW * 0.86f;
                    Color tint = Color.White * Math.Clamp(0.45f + amt * 0.55f, 0f, 1f);
                    sb.Draw(_atlasTex, _chunkPositions[i] + sh, SrcChunk, tint, ChunkRot[i], Orig24,
                        new Vector2(chunkW / 32f, chunkH / 24f), SpriteEffects.None, 0f);
                }
            }
            else if (_stage == 1)
            {
                float span = _gasketOuterRadius - _gasketInnerRadius;
                for (int i = 0; i < ChunkCount; i++)
                {
                    float amt = _oilAmount[i];
                    if (amt <= 0.01f) continue;

                    float sz = span * (0.62f + 0.48f * amt);
                    sb.Draw(_atlasTex, _chunkPositions[i] + sh, SrcDisc, OilCol * Math.Clamp(amt * 1.1f, 0f, 0.90f),
                        ChunkRot[i], Orig64, new Vector2((sz * 1.45f) / 122f, sz / 122f), SpriteEffects.None, 0f);
                }
            }
            else if (_stage == 2)
            {
                Color dashCol = (_ptfeSnappedPreview ? VanillaGreen : (_ptfeNudgeTimer > 0f ? VanillaAmber : VanillaSteelBlue))
                    * (0.55f + 0.35f * MathF.Sin(_elapsed * 7.5f));
                float spin = _elapsed * 0.55f;
                float cs = MathF.Cos(spin);
                float sn = MathF.Sin(spin);
                for (int i = 0; i < 12; i++)
                {
                    float x0 = (PtfeDashCos0[i] * cs - PtfeDashSin0[i] * sn) * _midGasketRadius;
                    float y0 = (PtfeDashCos0[i] * sn + PtfeDashSin0[i] * cs) * _midGasketRadius;
                    float x1 = (PtfeDashCos1[i] * cs - PtfeDashSin1[i] * sn) * _midGasketRadius;
                    float y1 = (PtfeDashCos1[i] * sn + PtfeDashSin1[i] * cs) * _midGasketRadius;
                    DrawPixelLine(sb, new Vector2(fc.X + x0, fc.Y + y0), new Vector2(fc.X + x1, fc.Y + y1), dashCol, _ptfeDashThick);
                }
            }
            else if (_ptfeSnapped)
            {
                float avgComp = 0.25f * (_boltCompressAnim[0] + _boltCompressAnim[1] + _boltCompressAnim[2] + _boltCompressAnim[3]);
                float spring = _ptfeSeatAnim < 1f ? MathHelper.Lerp(1.14f, 1f, 1f - MathF.Pow(1f - _ptfeSeatAnim, 3f)) : 1f;
                Color pCol = _leakScanActive ? PtfeSealedCol : Color.Lerp(PtfeCol, PtfeSealedCol, avgComp * 0.65f);
                DrawRing(sb, fc, _gasketScale * spring, pCol);
                if (_leakScanActive)
                {
                    DrawThinRing(sb, fc, _gasketOuterRadius, VanillaGreen * 0.85f);
                }
            }

            // Câmara interna funda.
            Color boreCol = BoreBg;
            if (_stage == 4 && _pressureBar > 0.3f)
            {
                Color gasTint = _leakScanActive ? GasTintOk : (_pressureBar > TargetMaxBar ? GasTintOver : GasTintNorm);
                boreCol = Color.Lerp(BoreBg, gasTint, Math.Clamp(_pressureBar / 20f, 0f, 0.85f));
            }
            DrawDisc(sb, fc, _boreRadius, boreCol);
            Color boreRim = _leakScanActive ? VanillaGreen : (_stage == 4 && _pressureBar > 0.3f ? VanillaSteelBlue : FlangeRim * 0.72f);
            DrawThinRing(sb, fc, _boreRadius, boreRim);

            // Onda de espuma/sabão durante o teste de estanqueidade.
            if (_leakScanActive)
            {
                float waveT = ((_leakScanTimer / HoldDurationSec) * 2.0f) % 1f;
                float waveR = MathHelper.Lerp(_gasketInnerRadius * 0.9f, _boltCircleRadius + _boltRadius * 1.1f, waveT);
                DrawThinRing(sb, fc, waveR, VanillaCream * ((1f - waveT) * 0.45f));
            }

            // Guia diagonal tracejada em cruz.
            int expected = ExpectedOppositeBolt;
            if (expected >= 0 && _lastBolt >= 0)
            {
                Vector2 a = _boltCenters[_lastBolt] + sh;
                Vector2 b = _boltCenters[expected] + sh;
                Color guideCol = VanillaAmber * pulseFast;
                float phase = (_elapsed * 0.25f) % (1f / 9f);
                float thick = S(2.2f);
                for (int s = 0; s < 9; s++)
                {
                    float t0 = ((s / 9f) + phase) % 1f;
                    float t1 = MathF.Min(1f, t0 + 0.055f);
                    if (t1 > t0 + 0.01f)
                    {
                        DrawPixelLine(sb, Vector2.Lerp(a, b, t0), Vector2.Lerp(a, b, t1), guideCol, thick);
                    }
                }
            }

            // 4 parafusos hexagonais com arruelas, progresso de torque e lacre de tinta (sem numeração).
            float progressR = _washerRadius + S(2.2f);
            float progressThick = S(2.2f);
            for (int i = 0; i < 4; i++)
            {
                Vector2 bc = _boltCenters[i] + sh;
                bool done = _boltTorqued[i];
                bool wrongFlash = _boltErrorTimer[i] > 0f && !done;

                DrawDisc(sb, bc, _washerRadius + S(1f), GrooveBg * 0.85f);
                DrawDisc(sb, bc, _washerRadius, done ? WasherDoneCol : WasherCol);

                if (i == expected && !wrongFlash)
                {
                    DrawThinRing(sb, bc, _washerRadius + S(2.5f), VanillaAmber * pulseFast);
                }

                if (!done && _boltTorque[i] > 0.02f)
                {
                    DrawArc(sb, bc, progressR, 0f, _boltTorque[i] * MathHelper.TwoPi, 8, VanillaGreen, progressThick);
                }

                Color headCol = done
                    ? BoltDoneCol
                    : (_stage < 3
                        ? BoltIdleCol
                        : (_hoveredBolt == i ? BoltHoverCol : BoltSteelCol));
                sb.Draw(_atlasTex, bc, SrcHex, headCol, _boltTorque[i] * MathHelper.PiOver2, Orig32, _hexScale, SpriteEffects.None, 0f);

                if (!done)
                {
                    DrawDisc(sb, bc, _boltRadius * 0.28f, GrooveBg);
                }
                else
                {
                    DrawPixelLine(sb,
                        bc + new Vector2(-_boltRadius * 0.42f, -_boltRadius * 0.50f),
                        bc + new Vector2(_boltRadius * 0.72f, _boltRadius * 0.78f),
                        VanillaGreen, S(2.2f));
                }

                if (wrongFlash)
                {
                    float xr = _boltRadius * 0.56f;
                    DrawPixelLine(sb, bc + new Vector2(-xr, -xr), bc + new Vector2(xr, xr), VanillaRed, S(2.6f));
                    DrawPixelLine(sb, bc + new Vector2(-xr, xr), bc + new Vector2(xr, -xr), VanillaRed, S(2.6f));
                }
            }
        }

        private void DrawGaugeShapes(SpriteBatch sb, Vector2 sh)
        {
            Vector2 gc = _gaugeCenter + sh;
            float gR = _gaugeRadius;

            DrawDisc(sb, gc + new Vector2(S(1.5f), S(2.5f)), gR + S(2f), ShadowCol);
            DrawDisc(sb, gc, gR + S(2f), BrassDarkCol);
            DrawDisc(sb, gc, gR, GaugeFaceCol);

            Color rimCol = _leakScanActive
                ? VanillaGreen
                : (_stage == 4 && _pressureBar > TargetMaxBar ? VanillaRed : BrassCol);
            DrawThinRing(sb, gc, gR + S(0.8f), rimCol);

            // Arcos estáticos pré-calculados em UpdateLayout.
            DrawPolyline(sb, _gaugeArcNeutral, sh, VanillaBorder, S(1.4f));
            DrawPolyline(sb, _gaugeArcGreen, sh, VanillaGreen, S(3.0f));
            DrawPolyline(sb, _gaugeArcRed, sh, VanillaRed, S(3.0f));

            // 26 marcas de escala pré-calculadas.
            float majorT = S(1.6f);
            float minorT = S(0.95f);
            for (int ti = 0; ti <= 25; ti++)
            {
                bool major = ti % 5 == 0;
                Color tkCol = ti == 20 ? VanillaGreen : (major ? VanillaCream : VanillaBorder);
                DrawPixelLine(sb, _gaugeTickStart[ti] + sh, _gaugeTickEnd[ti] + sh, tkCol, major ? majorT : minorT);
            }

            // Moldura do visor digital.
            Rectangle winRect = UiGeometry.OffsetRect(_gaugeWinRect, (int)sh.X, (int)sh.Y);
            FillRect(sb, winRect, BoreBg);
            StrokeRect(sb, winRect, VanillaBorder * 0.75f, 1);

            // Ponteiro analógico Bourdon.
            float pressNorm = Math.Clamp(_pressureBar / GaugeMaxBar, 0f, 1f);
            float jitter = (_valveHeld && _pressureBar > 0.5f) ? MathF.Sin(_elapsed * 42f) * 0.012f : 0f;
            float needleAng = GaugeMinAng + Math.Clamp(pressNorm + jitter, 0f, 1f) * GaugeSpanAng;
            Vector2 needleDir = new Vector2(MathF.Sin(needleAng), -MathF.Cos(needleAng));
            Color needleCol = _pressureBar > TargetMaxBar ? VanillaRed : (_pressureBar >= TargetMinBar ? VanillaGreen : ValveLeverRed);
            DrawPixelLine(sb, gc - needleDir * (gR * 0.16f), gc + needleDir * (gR * 0.74f), needleCol, S(2.1f));
            DrawDisc(sb, gc, S(3.8f), BrassCol);

            if (_leakScanActive)
            {
                float scanNorm = Math.Clamp(_leakScanTimer / HoldDurationSec, 0f, 1f);
                DrawArc(sb, gc, gR + S(4.2f), 0f, scanNorm * MathHelper.TwoPi, 20, VanillaGreen, S(2.4f));
            }
        }

        private void DrawValveShapes(SpriteBatch sb, Vector2 sh, int sxOff, int syOff)
        {
            Vector2 vc = _valveCenter + sh;
            Rectangle framePad = UiGeometry.OffsetRect(_valveFramePadRect, sxOff, syOff);
            Rectangle box = UiGeometry.OffsetRect(_valveBoxRect, sxOff, syOff);

            StrokeRect(sb, framePad, FaintOutline, 1);
            FillRect(sb, box, ValveBodyCol);

            Color bCol = _leakScanActive
                ? VanillaGreen
                : (_stage == 4
                    ? (_hoverValve || _valveHeld ? VanillaSteelBlue : VanillaAmber * (0.65f + 0.35f * MathF.Sin(_elapsed * 5.6f)))
                    : VanillaBorder * 0.7f);
            StrokeRect(sb, box, bCol, 1);

            float leverAng = MathHelper.Lerp(-MathHelper.PiOver2, 0f, _valveOpenVisual);
            Vector2 leverDir = new Vector2(MathF.Cos(leverAng), MathF.Sin(leverAng));
            Vector2 leverHalf = leverDir * _valveLeverLen;
            Vector2 shOff = new Vector2(S(1.2f), S(2f));
            Color lCol = _valveHeld
                ? VanillaSteelBlue
                : (_leakScanActive ? VanillaGreen : (_stage == 4 ? ValveLeverRed : FlangeRim * 0.65f));

            DrawPixelLine(sb, vc + shOff - leverHalf, vc + shOff + leverHalf, ShadowCol, S(4.8f));
            DrawPixelLine(sb, vc - leverHalf, vc + leverHalf, lCol, S(4.2f));
            DrawDisc(sb, vc, S(3.5f), BrassCol);
        }

        private void DrawHudTexts(SpriteBatch sb, Rectangle canvasRect, Vector2 sh)
        {
            // Cabeçalho contextual.
            Color hintCol = _transientTimer > 0f
                ? VanillaRed
                : (_isEnding
                    ? (_endIsSuccess ? VanillaGreen : VanillaRed)
                    : (_leakScanActive
                        || (_stage == 2 && _ptfeSnappedPreview)
                        || (_stage == 4 && _pressureBar >= TargetMinBar && _pressureBar <= TargetMaxBar)
                        ? VanillaGreen
                        : (_stage == 3 && ExpectedOppositeBolt >= 0 ? VanillaAmber : VanillaCream)));

            MinigameRenderHelpers.DrawLeftText(
                sb, _headerText,
                new Vector2(canvasRect.X + Si(8), canvasRect.Y + Si(4)),
                hintCol, _headerScale);

            // Texto central na câmara interna do flange.
            Color boreTextCol = _leakScanActive || (_isEnding && _endIsSuccess)
                ? VanillaGreen
                : (_stage == 4 && _pressureBar > TargetMaxBar
                    ? VanillaRed
                    : (_stage < 2 ? VanillaAmber : VanillaCream));
            DrawShadowedCenteredText(sb, _boreText, _flangeCenter + sh, boreTextCol, _boreScale);

            // Números principais do manômetro (5, 10, 15, 20).
            if (_gaugeRadius >= S(26f))
            {
                Color normLblCol = VanillaCream * 0.9f;
                for (int i = 0; i < GaugeMajorVals.Length; i++)
                {
                    DrawCrispCenteredText(sb, GaugeMajorStrs[i], _gaugeLabelPos[i] + sh,
                        GaugeMajorVals[i] == 20 ? VanillaGreen : normLblCol, _gaugeTickTextScale);
                }
            }

            // Visor digital do manômetro.
            Color gCol = _pressureBar >= TargetMinBar && _pressureBar <= TargetMaxBar
                ? VanillaGreen
                : (_pressureBar > TargetMaxBar ? VanillaRed : VanillaCream);
            DrawShadowedCenteredText(sb, _gaugeText,
                new Vector2(_gaugeCenter.X + sh.X, _gaugeWinRect.Center.Y + sh.Y),
                gCol, _gaugeReadoutScale);

            // Rótulo da válvula.
            string valveLabel = _leakScanActive
                ? _valveLabelLocked
                : (_valveHeld ? _valveLabelOpen : _valveLabelShut);
            Color vCol = _leakScanActive
                ? VanillaGreen
                : (_valveHeld ? VanillaSteelBlue : (_stage == 4 ? VanillaAmber : VanillaTextDim));
            DrawShadowedCenteredText(sb, valveLabel,
                new Vector2(_valveCenter.X + sh.X, _valveBoxRect.Bottom + sh.Y + Math.Max(7, Si(9))),
                vCol, _valveLblScale);
        }

        private void DrawFloatingPtfe(SpriteBatch sb, Vector2 sh)
        {
            Vector2 pPos = _ptfePos + sh;
            float ease = 1f - MathF.Pow(1f - _ptfePopAnim, 3f);
            float sc = (_ptfeSnappedPreview ? 1.03f : 1.16f) * MathHelper.Lerp(0.75f, 1f, ease);
            float ringScale = _gasketScale * sc;
            float shOff = _ptfeSnappedPreview ? S(2.0f) : S(4.0f);

            DrawRing(sb, pPos + new Vector2(shOff * 0.7f, shOff), ringScale, ShadowCol);
            DrawRing(sb, pPos, ringScale, PtfeCol);
            if (_ptfeSnappedPreview)
            {
                DrawThinRing(sb, pPos, _gasketOuterRadius * sc, VanillaGreen * 0.85f);
            }
        }

        private void DrawParticles(SpriteBatch sb, Vector2 sh)
        {
            if (_activeParticleCount <= 0) return;

            Vector2 origin = _layoutOrigin + sh;
            for (int i = 0; i < MaxParticles; i++)
            {
                ref Particle p = ref _particles[i];
                if (!p.Active) continue;

                float fade = 1f - p.Age / p.Life;
                Vector2 pos = origin + p.Pos;
                if (p.Kind == 1 || p.Kind == 4)
                {
                    float r = p.Size * (1f + p.Age * 2.2f);
                    Color c = (p.Kind == 4 ? SteamCol : MistCol) * (fade * (p.Kind == 4 ? 0.48f : 0.34f));
                    DrawDisc(sb, pos, r, c);
                }
                else
                {
                    Color c = (p.Kind == 0 ? FlakeCol : (p.Kind == 3 ? VanillaRed : VanillaGreen)) * fade;
                    DrawDisc(sb, pos, p.Size * 0.65f, c);
                }
            }
        }

        private void DrawVanillaStepStrip(SpriteBatch sb, int sxOff, int syOff)
        {
            bool successEnd = _isEnding && _endIsSuccess;
            int barH = Math.Max(2, Si(2));
            int maxIcon = Math.Max(10, Si(18));

            // Passe A: fundos nine-slice nativos agrupados.
            if (_stepCellSprite != null)
            {
                for (int i = 0; i < 5; i++)
                {
                    Rectangle cell = UiGeometry.OffsetRect(_stripCells[i], sxOff, syOff);
                    bool done = _stage > i || successEnd;
                    bool active = _stage == i && !_isEnding;
                    Color tint = done ? CellTintDone : (active ? CellTintActive : CellTintIdle);
                    DrawNineSliceSprite(sb, _stepCellSprite, cell, tint, 6);
                }
            }

            // Passe B: fallback, barras de progresso e ícone PTFE no atlas único.
            for (int i = 0; i < 5; i++)
            {
                Rectangle cell = UiGeometry.OffsetRect(_stripCells[i], sxOff, syOff);
                bool done = _stage > i || successEnd;
                bool active = _stage == i && !_isEnding;

                if (_stepCellSprite == null)
                {
                    Color fill = done ? SlotDone : (active ? SlotActive : SlotFill);
                    FillRect(sb, cell, fill);
                    StrokeRect(sb, cell, active ? (i == 4 ? VanillaSteelBlue : VanillaAmber) : VanillaBorder * 0.6f, 1);
                }

                if (active || done)
                {
                    Color barCol = done ? VanillaGreen : (i == 4 ? VanillaSteelBlue : VanillaAmber);
                    FillRect(sb, new Rectangle(cell.X + 2, cell.Bottom - barH - 1, Math.Max(1, cell.Width - 4), barH), barCol);
                }

                int iconSize = Math.Clamp(cell.Height - Si(6), 10, maxIcon);
                int iconCenterX = _stripShowText
                    ? cell.X + (int)MathF.Round(MathF.Min(cell.Height * 0.58f, Si(15)))
                    : cell.Center.X;
                Vector2 iconCenter = new Vector2(iconCenterX, cell.Center.Y - (active ? 1f : 0f));

                if (i == 2)
                {
                    Color ptfeIconCol = done ? VanillaGreen : (active ? VanillaCream : VanillaTextDim * 0.7f);
                    DrawRing(sb, iconCenter, (iconSize * 0.44f) / (128f * 0.406f), ptfeIconCol);
                }
                else if (!IsSpriteValid(_stepIcons[i]))
                {
                    Color fallbackCol = done ? VanillaGreen : (active ? VanillaAmber : VanillaTextDim);
                    int r = Math.Max(2, iconSize / 4);
                    StrokeRect(sb, new Rectangle((int)iconCenter.X - r, (int)iconCenter.Y - r, r * 2, r * 2), fallbackCol, 1);
                }
            }

            // Passe C: ícones de itens vanilla.
            for (int i = 0; i < 5; i++)
            {
                if (i == 2 || !IsSpriteValid(_stepIcons[i])) continue;

                Rectangle cell = UiGeometry.OffsetRect(_stripCells[i], sxOff, syOff);
                bool done = _stage > i || successEnd;
                bool active = _stage == i && !_isEnding;
                int iconSize = Math.Clamp(cell.Height - Si(6), 10, maxIcon);
                int iconCenterX = _stripShowText
                    ? cell.X + (int)MathF.Round(MathF.Min(cell.Height * 0.58f, Si(15)))
                    : cell.Center.X;
                Vector2 iconCenter = new Vector2(iconCenterX, cell.Center.Y - (active ? 1f : 0f));

                Rectangle src = _stepIcons[i].SourceRect;
                float fit = (iconSize * 0.96f) / MathF.Max(src.Width, src.Height);
                Color baseCol = _stepIconColors[i];
                Color tint = done
                    ? new Color((byte)(baseCol.R * 0.55f), (byte)Math.Min(255f, baseCol.G * 0.85f), (byte)(baseCol.B * 0.55f), (byte)205)
                    : (active ? baseCol : new Color((byte)(baseCol.R * 0.55f), (byte)(baseCol.G * 0.55f), (byte)(baseCol.B * 0.55f), (byte)155));
                sb.Draw(_stepIcons[i].Texture, iconCenter, src, tint, 0f,
                    new Vector2(src.Width * 0.5f, src.Height * 0.5f), fit, SpriteEffects.None, 0f);
            }

            // Passe D: textos das etapas (cacheados em OnInitialize).
            if (_stripShowText)
            {
                for (int i = 0; i < 5; i++)
                {
                    Rectangle cell = UiGeometry.OffsetRect(_stripCells[i], sxOff, syOff);
                    bool done = _stage > i || successEnd;
                    bool active = _stage == i && !_isEnding;
                    Color lCol = done ? VanillaGreen * 0.85f : (active ? VanillaCream : VanillaTextDim);
                    float leftPad = Math.Min(cell.Height * 0.98f, Si(22));
                    float textCenterX = cell.X + leftPad + (cell.Width - leftPad) * 0.5f;
                    DrawCrispCenteredText(sb, _stepLabels[i], new Vector2(textCenterX, cell.Center.Y), lCol, _stripScale);
                }
            }
        }

        private void DrawCursorToolSprite(SpriteBatch sb, Sprite sprite, Color spriteBaseCol, bool isScraper, int sxOff, int syOff)
        {
            Vector2 sh = new Vector2(sxOff, syOff);
            Vector2 tipPos = _cursorScreen + sh;
            Vector2 outDir = tipPos - (_flangeCenter + sh);
            if (outDir.LengthSquared() < 1f) outDir = new Vector2(InvSqrt2, -InvSqrt2);
            else outDir.Normalize();

            if (isScraper && _toolContactActive)
            {
                Vector2 tan = new Vector2(-outDir.Y, outDir.X);
                tipPos += outDir * S(1.4f) + tan * _toolJitter;
            }

            if (!isScraper && _pointerDown)
            {
                float baseAng = MathF.Atan2(-outDir.Y, -outDir.X);
                float coneLen = S(22f);
                float thick = S(2.2f);
                for (int ray = -2; ray <= 2; ray++)
                {
                    float a = baseAng + ray * 0.14f + MathF.Sin(_elapsed * 34f + ray) * 0.03f;
                    Vector2 end = tipPos + new Vector2(MathF.Cos(a), MathF.Sin(a)) * coneLen;
                    float alpha = ray == 0 ? 0.26f : (Math.Abs(ray) == 1 ? 0.16f : 0.09f);
                    DrawPixelLine(sb, tipPos, end, MistCol * alpha, thick);
                }
            }

            float drawRot = MathF.Atan2(outDir.Y, outDir.X) + MathF.PI;
            SpriteEffects fx = outDir.X >= 0f ? SpriteEffects.FlipVertically : SpriteEffects.None;

            if (IsSpriteValid(sprite))
            {
                Rectangle src = sprite.SourceRect;
                float targetLen = isScraper ? S(44f) : S(46f);
                float scale = targetLen / MathF.Max(src.Width, src.Height);
                Vector2 origin = new Vector2(src.Width * 0.88f, src.Height * 0.50f);
                Color tint = new Color(
                    (byte)Math.Clamp(spriteBaseCol.R * 0.90f, 0f, 255f),
                    (byte)Math.Clamp(spriteBaseCol.G * 0.90f, 0f, 255f),
                    (byte)Math.Clamp(spriteBaseCol.B * 0.88f, 0f, 255f),
                    (byte)255);

                sb.Draw(sprite.Texture, tipPos + new Vector2(S(2f), S(3f)), src, ShadowCol, drawRot, origin, scale, fx, 0f);
                sb.Draw(sprite.Texture, tipPos, src, tint, drawRot, origin, scale, fx, 0f);
            }
            else
            {
                Vector2 handleEnd = tipPos + outDir * S(24f);
                Vector2 mid = tipPos + outDir * S(11f);
                DrawPixelLine(sb, tipPos, mid, new Color(172, 178, 180), S(isScraper ? 5.5f : 6.0f));
                DrawPixelLine(sb, mid, handleEnd, isScraper ? new Color(108, 72, 46) : new Color(72, 92, 102), S(6.5f));
            }
        }

        private void DrawWrenchOverlay(SpriteBatch sb, int sxOff, int syOff)
        {
            int boltIdx;
            bool recoilRed = false;
            float angle;

            if (_wrenchRecoilTimer > 0f && _recoilBolt >= 0)
            {
                boltIdx = _recoilBolt;
                recoilRed = true;
                angle = WrenchBaseAngles[boltIdx] - 0.30f * (_wrenchRecoilTimer / 0.34f);
            }
            else if (_activeBolt >= 0)
            {
                boltIdx = _activeBolt;
                angle = WrenchBaseAngles[boltIdx] + _boltTorque[boltIdx] * MathHelper.PiOver2;
            }
            else if (_hoveredBolt >= 0)
            {
                boltIdx = _hoveredBolt;
                angle = WrenchBaseAngles[boltIdx] + _boltTorque[boltIdx] * MathHelper.PiOver2;
            }
            else
            {
                return;
            }

            Vector2 pivot = _boltCenters[boltIdx] + new Vector2(sxOff, syOff);
            float wrenchLen = _boltCircleRadius * 1.48f;

            if (IsSpriteValid(_wrenchWorldSprite))
            {
                Rectangle src = _wrenchWorldSprite.SourceRect;
                float scale = wrenchLen / MathF.Max(src.Width, src.Height);
                Vector2 origin = new Vector2(src.Width * 0.84f, src.Height * 0.50f);
                float drawRot = angle + MathF.PI;
                Color tint = recoilRed
                    ? VanillaRed
                    : new Color(
                        (byte)Math.Clamp(_wrenchWorldColor.R * 0.90f, 0f, 255f),
                        (byte)Math.Clamp(_wrenchWorldColor.G * 0.90f, 0f, 255f),
                        (byte)Math.Clamp(_wrenchWorldColor.B * 0.88f, 0f, 255f),
                        (byte)255);

                sb.Draw(_wrenchWorldSprite.Texture, pivot + new Vector2(S(2f), S(3f)), src, ShadowCol, drawRot, origin, scale, SpriteEffects.None, 0f);
                sb.Draw(_wrenchWorldSprite.Texture, pivot, src, tint, drawRot, origin, scale, SpriteEffects.None, 0f);
            }
            else
            {
                Vector2 dir = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
                Vector2 end = pivot + dir * wrenchLen * 0.82f;
                DrawPixelLine(sb, pivot + new Vector2(S(2f), S(3f)), end + new Vector2(S(2f), S(3f)), ShadowCol, S(7f));
                DrawPixelLine(sb, pivot, end, recoilRed ? VanillaRed : new Color(152, 158, 160), S(5.5f));
                DrawPixelLine(sb, pivot + dir * (wrenchLen * 0.52f), end, recoilRed ? VanillaRed : new Color(84, 88, 90), S(6.8f));
            }
        }

        private void FillRect(SpriteBatch sb, Rectangle rect, Color color)
            => sb.Draw(_atlasTex, rect, SrcPixel, color);

        private void StrokeRect(SpriteBatch sb, Rectangle rect, Color color, int thickness)
        {
            int t = Math.Max(1, thickness);
            sb.Draw(_atlasTex, new Rectangle(rect.X, rect.Y, rect.Width, t), SrcPixel, color);
            sb.Draw(_atlasTex, new Rectangle(rect.X, rect.Bottom - t, rect.Width, t), SrcPixel, color);
            sb.Draw(_atlasTex, new Rectangle(rect.X, rect.Y + t, t, Math.Max(0, rect.Height - t * 2)), SrcPixel, color);
            sb.Draw(_atlasTex, new Rectangle(rect.Right - t, rect.Y + t, t, Math.Max(0, rect.Height - t * 2)), SrcPixel, color);
        }

        private void DrawDisc(SpriteBatch sb, Vector2 center, float radius, Color color)
        {
            if (radius <= 0.1f) return;
            sb.Draw(_atlasTex, center, SrcDisc, color, 0f, Orig64, radius / 61f, SpriteEffects.None, 0f);
        }

        private void DrawRing(SpriteBatch sb, Vector2 center, float scale, Color color)
        {
            if (scale <= 0.01f) return;
            sb.Draw(_atlasTex, center, SrcRing, color, 0f, Orig64, scale, SpriteEffects.None, 0f);
        }

        private void DrawThinRing(SpriteBatch sb, Vector2 center, float radius, Color color)
        {
            if (radius <= 0.5f) return;
            sb.Draw(_atlasTex, center, SrcThinRing, color, 0f, Orig64, radius / (128f * 0.455f), SpriteEffects.None, 0f);
        }

        private void DrawPolyline(SpriteBatch sb, Vector2[] pts, Vector2 sh, Color color, float thickness)
        {
            if (pts == null || pts.Length < 2) return;
            Vector2 prev = pts[0] + sh;
            for (int i = 1; i < pts.Length; i++)
            {
                Vector2 cur = pts[i] + sh;
                DrawPixelLine(sb, prev, cur, color, thickness);
                prev = cur;
            }
        }

        private void DrawArc(SpriteBatch sb, Vector2 center, float radius, float startAng, float endAng, int segments, Color color, float thickness)
        {
            if (segments < 1 || endAng <= startAng + 0.001f) return;
            float step = (endAng - startAng) / segments;
            float cs = MathF.Cos(step);
            float sn = MathF.Sin(step);
            float dx = MathF.Sin(startAng) * radius;
            float dy = -MathF.Cos(startAng) * radius;
            Vector2 prev = new Vector2(center.X + dx, center.Y + dy);
            for (int i = 1; i <= segments; i++)
            {
                float ndx = dx * cs - dy * sn;
                float ndy = dx * sn + dy * cs;
                dx = ndx;
                dy = ndy;
                Vector2 cur = new Vector2(center.X + dx, center.Y + dy);
                DrawPixelLine(sb, prev, cur, color, thickness);
                prev = cur;
            }
        }

        private void DrawPixelLine(SpriteBatch sb, Vector2 a, Vector2 b, Color color, float thickness)
        {
            Vector2 delta = b - a;
            float len = delta.Length();
            if (len < 0.4f) return;
            sb.Draw(_atlasTex, a, SrcPixel, color, MathF.Atan2(delta.Y, delta.X), OrigLine, new Vector2(len, thickness), SpriteEffects.None, 0f);
        }

        private static void BuildArcPoints(Vector2[] dst, Vector2 center, float radius, float startAng, float endAng)
        {
            int segs = dst.Length - 1;
            float step = (endAng - startAng) / segs;
            float cs = MathF.Cos(step);
            float sn = MathF.Sin(step);
            float dx = MathF.Sin(startAng) * radius;
            float dy = -MathF.Cos(startAng) * radius;
            dst[0] = new Vector2(center.X + dx, center.Y + dy);
            for (int i = 1; i <= segs; i++)
            {
                float ndx = dx * cs - dy * sn;
                float ndy = dx * sn + dy * cs;
                dx = ndx;
                dy = ndy;
                dst[i] = new Vector2(center.X + dx, center.Y + dy);
            }
        }

        private static void DrawShadowedCenteredText(SpriteBatch sb, string text, Vector2 center, Color color, float scale)
        {
            Vector2 snapped = new Vector2((int)MathF.Round(center.X), (int)MathF.Round(center.Y));
            DrawCrispCenteredText(sb, text, snapped, color, scale, shadow: true);
        }

        private static float DistToSegmentSq(float px, float py, float ax, float ay, float bx, float by)
        {
            float vx = bx - ax, vy = by - ay;
            float wx = px - ax, wy = py - ay;
            float lenSq = vx * vx + vy * vy;
            if (lenSq < 1e-6f) return wx * wx + wy * wy;
            float t = Math.Clamp((wx * vx + wy * vy) / lenSq, 0f, 1f);
            float dx = px - (ax + t * vx);
            float dy = py - (ay + t * vy);
            return dx * dx + dy * dy;
        }

        private void UpdateLayout(Rectangle canvas)
        {
            if (canvas == Rectangle.Empty ||
                (canvas == _lastCanvasRect && MathF.Abs(Scale - _lastLayoutScale) < 0.001f))
            {
                return;
            }
            _lastCanvasRect = canvas;
            _lastLayoutScale = Scale;

            _layoutOrigin = new Vector2(canvas.X, canvas.Y);

            int pad = Math.Max(6, Si(8));
            int headerH = Math.Max(18, Si(20));

            // Barra inferior de etapas.
            int stripH = Math.Clamp((int)(canvas.Height * 0.115f), Si(20), Si(30));
            _stripRect = new Rectangle(
                canvas.X + pad,
                canvas.Bottom - pad - stripH,
                Math.Max(Si(80), canvas.Width - pad * 2),
                stripH);

            int cellGap = Math.Max(3, Si(3));
            int cellW = (_stripRect.Width - cellGap * 4) / 5;
            for (int i = 0; i < 5; i++)
            {
                int cx = _stripRect.X + i * (cellW + cellGap);
                int cw = i == 4 ? (_stripRect.Right - cx) : cellW;
                _stripCells[i] = new Rectangle(cx, _stripRect.Y, Math.Max(6, cw), _stripRect.Height);
            }
            _stripScale = Math.Clamp(_stripRect.Height / 42f, 0.42f, 0.54f);
            _stripShowText = _stripCells[0].Width >= Si(58);
            _headerScale = Math.Clamp(0.64f * Scale, 0.55f * Scale, 0.72f * Scale) * 0.92f;

            int workTop = canvas.Y + headerH + Si(4);
            int workBot = _stripRect.Top - Math.Max(6, Si(8));
            float workH = MathF.Max(S(72f), workBot - workTop);
            float workW = MathF.Max(S(140f), canvas.Width - pad * 2);

            int rightW = Math.Clamp((int)(workW * 0.34f), Si(92), Si(190));
            int rightLeft = canvas.Right - pad - rightW;
            float rightCX = rightLeft + rightW * 0.5f;

            _gaugeRadius = Math.Clamp(MathF.Min((rightW - Si(10)) * 0.46f, (workH - Si(16)) * 0.33f), S(24f), S(70f));
            _gaugeCenter = new Vector2(rightCX, workTop + S(6f) + _gaugeRadius);
            _gaugeTickTextScale = Math.Clamp(_gaugeRadius / 78f, 0.46f, 0.62f);
            _gaugeReadoutScale = Math.Clamp(_gaugeRadius / 62f, 0.48f, 0.70f);
            _valveLblScale = Math.Clamp(_gaugeRadius / 78f, 0.48f, 0.60f);

            int winW = Math.Max(28, (int)(_gaugeRadius * 0.74f));
            int winH = Math.Max(14, (int)(_gaugeRadius * 0.30f));
            _gaugeWinRect = new Rectangle((int)_gaugeCenter.X - winW / 2, (int)(_gaugeCenter.Y + _gaugeRadius * 0.49f) - winH / 2, winW, winH);

            float arcR = _gaugeRadius * 0.80f;
            BuildArcPoints(_gaugeArcNeutral, _gaugeCenter, arcR, GaugeMinAng, GaugeTargetMinAng);
            BuildArcPoints(_gaugeArcGreen, _gaugeCenter, arcR, GaugeTargetMinAng, GaugeTargetMaxAng);
            BuildArcPoints(_gaugeArcRed, _gaugeCenter, arcR, GaugeReliefAng, GaugeMaxAng);

            float outerTickR = _gaugeRadius * 0.77f;
            for (int ti = 0; ti <= 25; ti++)
            {
                bool major = ti % 5 == 0;
                float innerR = _gaugeRadius * (major ? 0.63f : 0.71f);
                Vector2 dir = new Vector2(TickSin[ti], TickCos[ti]);
                _gaugeTickStart[ti] = _gaugeCenter + dir * innerR;
                _gaugeTickEnd[ti] = _gaugeCenter + dir * outerTickR;
            }

            float lblR = _gaugeRadius * 0.52f;
            for (int i = 0; i < GaugeMajorVals.Length; i++)
            {
                int ti = GaugeMajorVals[i];
                _gaugeLabelPos[i] = _gaugeCenter + new Vector2(TickSin[ti] * lblR, TickCos[ti] * lblR);
            }

            _valveHalfH = Math.Clamp(workH * 0.105f, S(12f), S(18f));
            _valveHalfW = Math.Clamp(rightW * 0.30f, S(18f), S(32f));
            _valveLeverLen = MathF.Min(_valveHalfW, _valveHalfH) * 0.96f;
            float valveMinY = _gaugeCenter.Y + _gaugeRadius + _valveHalfH + S(12f);
            float valveMaxLimit = MathF.Max(valveMinY, workBot - _valveHalfH - S(16f));
            float valveTargetY = workBot - S(20f) - _valveHalfH;
            _valveCenter = new Vector2(rightCX, Math.Clamp(valveTargetY, valveMinY, valveMaxLimit));

            int vBoxW = Math.Max(20, (int)(_valveHalfW * 1.68f));
            int vBoxH = Math.Max(14, (int)(_valveHalfH * 1.32f));
            _valveBoxRect = new Rectangle((int)_valveCenter.X - vBoxW / 2, (int)_valveCenter.Y - vBoxH / 2, vBoxW, vBoxH);
            int padF = Si(6);
            _valveFramePadRect = new Rectangle(_valveBoxRect.X - padF, _valveBoxRect.Y - padF, _valveBoxRect.Width + padF * 2, _valveBoxRect.Height + padF * 2);
            _valveHitRect = new Rectangle(
                (int)(_valveCenter.X - _valveHalfW - S(7f)),
                (int)(_valveCenter.Y - _valveHalfH - S(9f)),
                (int)((_valveHalfW + S(7f)) * 2f),
                (int)((_valveHalfH + S(9f)) * 2f));

            float pipeGap = Math.Clamp(workW * 0.06f, S(16f), S(36f));
            float bayLeft = canvas.X + pad;
            float bayRight = rightLeft - pipeGap;
            float bayW = MathF.Max(S(64f), bayRight - bayLeft);

            float maxRByH = (workH - S(26f)) * 0.5f;
            float maxRByW = (bayW - S(24f)) * 0.5f;
            _flangeRadius = Math.Clamp(MathF.Min(maxRByH, maxRByW), S(26f), S(82f));

            float reliefReserve = S(8f);
            float flangeY = workTop + reliefReserve + (workH - reliefReserve) * 0.5f;
            _flangeCenter = new Vector2(0.5f * (bayLeft + bayRight), flangeY);

            _boltCircleRadius = _flangeRadius * 0.74f;
            _boltRadius = Math.Clamp(_flangeRadius * 0.145f, S(6.5f), S(14.5f));
            float hitR = _boltRadius + S(8f);
            _boltHitRadiusSq = hitR * hitR;
            _washerRadius = _boltRadius * 1.20f;
            _hexScale = (_boltRadius * 1.88f) / 64f;

            _gasketOuterRadius = _flangeRadius * 0.51f;
            _gasketInnerRadius = _flangeRadius * 0.39f;
            _midGasketRadius = 0.5f * (_gasketInnerRadius + _gasketOuterRadius);
            _gasketScale = _midGasketRadius / (128f * 0.406f);
            _stepRingRadius = (_gasketOuterRadius + _boltCircleRadius - _boltRadius * 1.2f) * 0.5f;
            _boreRadius = _flangeRadius * 0.355f;
            _boreScale = Math.Clamp(_boreRadius / 28f, 0.56f, 0.80f);

            float gasketSpan = _gasketOuterRadius - _gasketInnerRadius;
            _ptfeDashThick = MathF.Max(2.0f, gasketSpan * 0.32f);
            float scrapeR = gasketSpan * 1.45f + S(10f);
            float degreaseR = gasketSpan * 1.65f + S(12f);
            _scrapeHitRadiusSq = scrapeR * scrapeR;
            _degreaseHitRadiusSq = degreaseR * degreaseR;
            float snapR = _flangeRadius * 0.78f;
            float clickR = _flangeRadius * 1.05f;
            _ptfeSnapRadiusSq = snapR * snapR;
            _ptfeClickRadiusSq = clickR * clickR;

            for (int i = 0; i < 4; i++)
            {
                _boltCenters[i] = _flangeCenter + BoltDirs[i] * _boltCircleRadius;
            }
            for (int i = 0; i < ChunkCount; i++)
            {
                _chunkPositions[i] = _flangeCenter + new Vector2(ChunkCos[i], ChunkSin[i]) * _midGasketRadius;
            }

            _reliefBasePos = new Vector2(_flangeCenter.X, _flangeCenter.Y - _flangeRadius);
            _reliefVentPos = new Vector2(_flangeCenter.X, _flangeCenter.Y - _flangeRadius - S(8f));

            _pipeValveEnd = new Vector2(_valveBoxRect.Left, _valveCenter.Y);
            _pipeFlangeEnd = new Vector2(_flangeCenter.X + _flangeRadius - S(1.5f), _flangeCenter.Y);
            float elbowX = 0.5f * (_pipeFlangeEnd.X + rightLeft);
            _pipeC1 = new Vector2(elbowX, _pipeValveEnd.Y);
            _pipeC2 = new Vector2(elbowX, _pipeFlangeEnd.Y);
            _capA = new Vector2(_gaugeCenter.X, _gaugeCenter.Y + _gaugeRadius);
            _capB = new Vector2(_gaugeCenter.X, _valveCenter.Y - _valveHalfH * 0.72f);

            _pipeThickness = Math.Clamp(_flangeRadius * 0.11f, 4.5f, 9.5f);
            _pipeOuterThick = _pipeThickness + S(2.0f);
            _pipeInnerThick = MathF.Max(2.0f, _pipeThickness * 0.34f);

            int nutW = Math.Max(4, Si(5));
            int nutH = Math.Max(6, (int)(_pipeOuterThick + S(3f)));
            _pipeNutFlange = new Rectangle((int)_pipeFlangeEnd.X - 1, (int)_pipeFlangeEnd.Y - nutH / 2, nutW, nutH);
            _pipeNutValve = new Rectangle((int)_pipeValveEnd.X - nutW + 1, (int)_pipeValveEnd.Y - nutH / 2, nutW, nutH);

            _pipeLen1 = MathF.Abs(_pipeValveEnd.X - elbowX);
            _pipeLen2 = MathF.Abs(_pipeValveEnd.Y - _pipeFlangeEnd.Y);
            _pipeLen3 = MathF.Abs(elbowX - _pipeFlangeEnd.X);
            _pipeTotalLen = MathF.Max(1f, _pipeLen1 + _pipeLen2 + _pipeLen3);
        }

        public void Dispose()
        {
        }

        internal static void DisposeStaticTextures()
        {
            if (_atlasTex != null && !_atlasTex.IsDisposed)
            {
                _atlasTex.Dispose();
            }
            _atlasTex = null!;
            _texDevice = null!;
            _stepCellSprite = null!;
            _vanillaStylesResolved = false;
            Array.Clear(_stepIcons, 0, _stepIcons.Length);
            _scraperWorldSprite = null!;
            _sprayerWorldSprite = null!;
            _wrenchWorldSprite = null!;
            _itemSpritesResolved = false;
        }
    }
}
#endif