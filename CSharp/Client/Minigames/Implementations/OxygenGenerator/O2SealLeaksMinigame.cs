#if CLIENT
using System;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using RepairTasksEvolved.Client.UI;
using RepairTasksEvolved.Config;
using RepairTasksEvolved.Core;

namespace RepairTasksEvolved.Client.Minigames.Implementations.OxygenGenerator
{
    public sealed partial class O2SealLeaksMinigame : RepairMinigameBase, IDisposable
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
        private const int AtlasSize = 1024;
        private const int GrimeTexSize = 192;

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

        // Regiões sem sobreposição no atlas único 1024×1024 assado 1× na GPU (texturas industriais PBR/desgastadas).
        private static readonly Rectangle SrcDisc = new(0, 0, 256, 256);
        private static readonly Rectangle SrcFlange = new(256, 0, 256, 256);
        private static readonly Rectangle SrcGaugeFace = new(512, 0, 256, 256);
        private static readonly Rectangle SrcPtfeGasket = new(768, 0, 256, 256);
        private static readonly Rectangle SrcThinRing = new(0, 256, 256, 256);
        private static readonly Rectangle SrcRing = new(256, 256, 256, 256);
        private static readonly Rectangle SrcHex = new(512, 256, 128, 128);
        private static readonly Rectangle SrcWasher = new(640, 256, 128, 128);
        private static readonly Rectangle SrcValveLever = new(768, 256, 256, 128);
        private static readonly Rectangle SrcPixel = new(520, 392, 1, 1);

        // 4 variações orgânicas de crosta rachada de junta velha (y=512) e 4 de película de óleo viscoso (y=640).
        private static readonly Rectangle[] SrcCrustVars =
        {
            new(0, 512, 128, 128),
            new(128, 512, 128, 128),
            new(256, 512, 128, 128),
            new(384, 512, 128, 128)
        };

        private static readonly Rectangle[] SrcOilVars =
        {
            new(0, 640, 128, 128),
            new(128, 640, 128, 128),
            new(256, 640, 128, 128),
            new(384, 640, 128, 128)
        };

        // Ponteiro nativo do Reator vanilla (Content/UI/UIAtlasDevices.png -> MeterPointer).
        private static readonly Rectangle VanillaMeterPointerSrc = new(938, 846, 31, 167);
        private static readonly Vector2 VanillaMeterPointerOrigin = new(15.5f, 150.3f);

        private static readonly Vector2 OrigDisc = new(128f, 128f);
        private static readonly Vector2 OrigHex = new(64f, 64f);
        private static readonly Vector2 OrigChunk = new(64f, 64f);
        private static readonly Vector2 OrigValveLever = new(96f, 64f);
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

        // Atlas procedural único + anel contínuo dinâmico de junta/óleo (sem repetições/carimbos).
        private static GraphicsDevice _texDevice;
        private static Texture2D _atlasTex;
        private static Texture2D _grimeRingTex;
        private static Color[] _baseCrustRing;
        private static Color[] _baseOilRing;
        private static Color[] _grimeWorkBuf;
        private static byte[] _grimeErodeNoise;
        private static byte[] _grimeSectorIdx;
        private static byte[] _grimeSectorBlend;
        private static int[] _grimeActivePixels;
        private bool _grimeRingDirty = true;
        private int _grimeRingBuiltStage = -1;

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

        public override RepairSessionOutcome? OverlayFeedbackOutcome => _isEnding
            ? (_endIsSuccess ? RepairSessionOutcome.Success : RepairSessionOutcome.Failed)
            : base.OverlayFeedbackOutcome;

        public override float OverlayFeedbackProgress => _isEnding
            ? Math.Clamp(1f - _endTimer / 0.50f, 0f, 1f)
            : base.OverlayFeedbackProgress;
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
            _grimeRingDirty = true;
            _grimeRingBuiltStage = -1;
            UpdateTextCaches();
        }

        public override bool ShouldHideDefaultCursor(Rectangle canvasRect, Vector2 mousePos)
        {
            if (_isEnding || PendingOutcome.HasValue) return false;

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
                    _grimeRingDirty = true;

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
                _grimeRingDirty = true;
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
                    _grimeRingDirty = true;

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
    }
}
#endif
