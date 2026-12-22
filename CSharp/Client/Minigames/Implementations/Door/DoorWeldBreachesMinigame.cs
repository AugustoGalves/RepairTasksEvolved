#if CLIENT
using System;
using System.Globalization;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using RepairTasksEvolved.Client.UI;
using RepairTasksEvolved.Config;
using RepairTasksEvolved.Core;

namespace RepairTasksEvolved.Client.Minigames.Implementations.Door
{
    /// <summary>
    /// Minigame de Porta e Escotilha: Soldagem Realista de Fissura em Close-Up (Orientação Padrão).
    /// - Parte superior (100% da largura): chapa desgastada estilo Barotrauma (448×256) com longa fissura fractal.
    /// - Console inferior: visor lateral da distância da vareta (esquerda) + duas barras verticais estilo
    ///   Reator vanilla (Qualidade >= 80% e Preenchimento >= 90%) com marcadores triangulares na direita.
    /// - Repassar a solda sobre um trecho já solidificado é permitido sem falha instantânea, mas deixa o cordão
    ///   visivelmente mais irregular/empelotado/escurecido com respingos naquele ponto.
    /// </summary>
    public sealed class DoorWeldBreachesMinigame : RepairMinigameBase, IDisposable
    {
        private struct SeamNode
        {
            public float Fill;           // 0..1 metal depositado
            public float Quality;        // 0..1 qualidade do cordão neste ponto
            public float HeatGlow;       // 0..1 incandescência resfriando
            public float WidthScale;     // largura do cordão
            public float CooldownAge;    // segundos desde que deixou de ser soldado após Fill >= 0.88
            public bool Solidified;      // true após esfriar: repassar por cima deixa o ponto bagunçado/irregular
            public float Messiness;      // 0..1 intensidade visual de sobreposição/escória irregular
            public float MessyAngle;     // inclinação torta determinística das escamas sobrepostas
            public float MessyJitterY;   // desvio lateral determinístico (cordão torto/empelotado)
            public float MessyBlobScale; // tamanho do caroço secundário de solda sobreposta
        }

        private struct Spark
        {
            public bool Active;
            public Vector2 Pos;
            public Vector2 Vel;
            public float Age;
            public float Life;
            public float Size;
            public bool IsMist;
        }

        private struct SpatterDot
        {
            public bool Active;
            public float NormX;
            public float NormY;
            public float SizeNorm;
        }

        private const int SeamSamples = ModBalanceConfig.Minigames.DoorWeld.SeamSamples;
        private const int MaxSparks = 56;
        private const int MaxSpatter = 48;
        private const float SolidifyDelaySeconds = 0.55f;

        // Sprites nativos do Reator vanilla (UIAtlasDevices.png + Content/Items/Reactor/reactor.png).
        private static readonly Rectangle VanillaTempFrameTopSrc = new Rectangle(92, 517, 59, 16);
        private static readonly Rectangle VanillaTempFrameMidSrc = new Rectangle(92, 533, 59, 233);
        private static readonly Rectangle VanillaTempFrameBotSrc = new Rectangle(92, 766, 59, 16);
        private static readonly Rectangle VanillaTempBarSrc = new Rectangle(290, 414, 66, 47);
        private static readonly Rectangle VanillaRangeTriLeftSrc = new Rectangle(31, 614, 21, 25);
        private static readonly Rectangle VanillaRangeTriRightSrc = new Rectangle(62, 614, 21, 25);
        private static readonly Rectangle VanillaReactorDialSrc = new Rectangle(544, 770, 441, 240);
        private static readonly Rectangle VanillaMeterPointerSrc = new Rectangle(938, 846, 31, 167);
        private static readonly Vector2 VanillaMeterPointerOrigin = new Vector2(15.5f, 150.3f);

        // Paleta dessaturada oficial do Barotrauma.
        private static readonly Color BarSlateColor = new Color(92, 118, 130, 255);
        private static readonly Color BarMossGreenColor = new Color(82, 126, 94, 255);
        private static readonly Color BarMutedAmberColor = new Color(174, 132, 62, 255);
        private static readonly Color BarMutedRedColor = new Color(166, 68, 58, 255);

        private readonly SeamNode[] _nodes = new SeamNode[SeamSamples];
        private readonly Vector2[] _seamPoints = new Vector2[SeamSamples];
        private readonly Spark[] _sparks = new Spark[MaxSparks];
        private readonly SpatterDot[] _spatter = new SpatterDot[MaxSpatter];

        private float _crackSlope;
        private float _crackWaveAmp;
        private float _crackWavePhase;
        private int _plateSeed;
        private bool _plateBakedForSession;

        private float _rodGap;
        private float _plateHeat;
        private float _coverage;
        private float _avgQuality;
        private float _smoothedSpeed;
        private int _speedState;
        private Vector2 _prevMousePos;
        private bool _hasPrevMouse;

        private bool _isWelding;
        private bool _onSeam;
        private bool _rodSticking;
        private bool _isOverlappingSolidWeld;
        private byte _faultReason; // 0 = nenhum, 1 = baixa qualidade, 2 = chapa empenada
        private float _arcFlicker;
        private float _sparkTimer;
        private float _spatterTimer;
        private float _mistTimer;
        private int _nextSpatterSlot;

        private Rectangle _plateRect;
        private Rectangle _cachedPlateRect;
        private Rectangle _tempDialRect;
        private Rectangle _rodGaugeRect;
        private Rectangle _qualBarRect;
        private Rectangle _fillBarRect;
        private int _hDividerY;
        private int _vDividerX;
        private int _consoleTopY;
        private int _consoleBottomY;
        private int _consoleLabelY;
        private int _rightColWidth;
        private int _feedbackCenterX;
        private int _feedbackY;
        private int _feedbackMaxW;

        public override bool ShouldHideDefaultCursor(Rectangle canvasRect, Vector2 mousePos) =>
            !IsEndingTransition && _plateRect.Contains((int)mousePos.X, (int)mousePos.Y);

        protected override void OnInitialize()
        {
            _crackSlope = (float)(Rng.NextDouble() * 0.14 - 0.07);
            _crackWaveAmp = 0.042f + (float)(Rng.NextDouble() * 0.032f);
            _crackWavePhase = (float)(Rng.NextDouble() * MathHelper.TwoPi);
            _plateSeed = Rng.Next(1000, 90000);
            _plateBakedForSession = false;

            for (int i = 0; i < SeamSamples; i++)
            {
                _nodes[i] = new SeamNode
                {
                    MessyAngle = (float)(Rng.NextDouble() * 1.25 - 0.625),
                    MessyJitterY = (float)(Rng.NextDouble() * 4.0 - 2.0),
                    MessyBlobScale = 0.62f + (float)(Rng.NextDouble() * 0.36)
                };
            }
            for (int i = 0; i < MaxSparks; i++) _sparks[i].Active = false;
            for (int i = 0; i < MaxSpatter; i++) _spatter[i].Active = false;

            _rodGap = 0.46f;
            _plateHeat = 0f;
            _coverage = 0f;
            _avgQuality = 1f;
            _smoothedSpeed = ModBalanceConfig.Minigames.DoorWeld.IdealSpeedNormPerSec;
            _speedState = 0;
            _hasPrevMouse = false;
            _isWelding = false;
            _onSeam = false;
            _rodSticking = false;
            _isOverlappingSolidWeld = false;
            _faultReason = 0;
            _arcFlicker = 0f;
            _sparkTimer = 0f;
            _spatterTimer = 0f;
            _mistTimer = 0f;
            _nextSpatterSlot = 0;
            _cachedPlateRect = Rectangle.Empty;

            UpdateStatusReadout();
        }

        public void Dispose()
        {
            Context?.Audio.SetWeldingTorchActive(false);
        }

        public override void OnMouseUp(MinigameMouseButton button, Vector2 mousePos, Rectangle canvasRect)
        {
            base.OnMouseUp(button, mousePos, canvasRect);
            if (button == MinigameMouseButton.Left)
            {
                // Ao soltar o gatilho, trechos já concluídos solidificam para que eventuais retoques deixem textura de sobreposição.
                for (int i = 0; i < SeamSamples; i++)
                {
                    if (_nodes[i].Fill >= 0.88f)
                    {
                        _nodes[i].Solidified = true;
                    }
                }
            }
        }

        public override void OnMouseScroll(int scrollDelta, Vector2 mousePos, Rectangle canvasRect)
        {
            if (IsEndingTransition || scrollDelta == 0) return;

            float step = IsFineMode() ? 0.035f : 0.075f;
            _rodGap = Math.Clamp(_rodGap + (scrollDelta > 0 ? -step : step), 0.04f, 0.96f);
            Context.Audio.PlayDialTick();
        }

        public override void OnKeyDown(Keys key)
        {
            if (key == Keys.W || key == Keys.Up)
            {
                _rodGap = Math.Clamp(_rodGap - 0.08f, 0.04f, 0.96f);
                Context.Audio.PlayDialTick();
                return;
            }
            if (key == Keys.S || key == Keys.Down)
            {
                _rodGap = Math.Clamp(_rodGap + 0.08f, 0.04f, 0.96f);
                Context.Audio.PlayDialTick();
                return;
            }
            base.OnKeyDown(key);
        }

        public override void Update(float deltaTime, Rectangle canvasRect, Vector2 mousePos)
        {
            ComputeLayout(canvasRect);
            EnsureSeamPoints();
            _arcFlicker += deltaTime * 42f;

            if (IsEndingTransition)
            {
                _isWelding = false;
                _onSeam = false;
                _isOverlappingSolidWeld = false;
                Context.Audio.SetWeldingTorchActive(false);
                UpdateSparks(deltaTime);
                return;
            }

            if ((GameMain.Instance == null || GameMain.Instance.IsActive) && GUI.KeyboardDispatcher?.Subscriber == null)
            {
                KeyboardState ks = Keyboard.GetState();
                float keyDir = (ks.IsKeyDown(Keys.S) || ks.IsKeyDown(Keys.Down) ? 1f : 0f)
                             - (ks.IsKeyDown(Keys.W) || ks.IsKeyDown(Keys.Up) ? 1f : 0f);
                if (keyDir != 0f)
                {
                    _rodGap = Math.Clamp(_rodGap + keyDir * 0.55f * deltaTime, 0.04f, 0.96f);
                }
            }

            bool inPlate = _plateRect.Contains((int)mousePos.X, (int)mousePos.Y);
            bool held = IsMouseHeldInCanvas(canvasRect, mousePos, allowOutsideWhileDragging: false) && inPlate;
            _isWelding = held;
            _onSeam = false;
            _rodSticking = false;
            _isOverlappingSolidWeld = false;

            float skill = Context.EffectiveSkillFactor;
            float diff = Context.FinalDifficulty;
            float seamLenPx = Math.Max(80f, _plateRect.Width * 0.88f);

            if (_hasPrevMouse && deltaTime > 0.0005f)
            {
                float instNormSpeed = Vector2.Distance(mousePos, _prevMousePos) / (seamLenPx * deltaTime);
                float alpha = 1f - MathF.Exp(-10f * deltaTime);
                _smoothedSpeed = MathHelper.Lerp(_smoothedSpeed, instNormSpeed, alpha);
            }
            _prevMousePos = mousePos;
            _hasPrevMouse = true;

            float rodHalfTol = MathHelper.Lerp(0.18f, 0.24f, skill);
            bool rodTooClose = _rodGap < (0.50f - rodHalfTol);
            bool rodTooFar = _rodGap > (0.50f + rodHalfTol);
            float rodQuality = rodTooClose
                ? Math.Clamp(1f - ((0.50f - rodHalfTol) - _rodGap) * 2.6f, 0.30f, 0.84f)
                : (rodTooFar ? Math.Clamp(1f - (_rodGap - (0.50f + rodHalfTol)) * 3.0f, 0.22f, 0.82f) : 1.0f);

            float idealSpd = ModBalanceConfig.Minigames.DoorWeld.IdealSpeedNormPerSec;
            float minSpd = idealSpd * MathHelper.Lerp(0.42f, 0.30f, skill);
            float maxSpd = idealSpd * MathHelper.Lerp(1.90f, 2.30f, skill);
            if (_smoothedSpeed < minSpd) _speedState = -1;
            else if (_smoothedSpeed > maxSpd) _speedState = 1;
            else _speedState = 0;

            float speedQuality = _speedState == 0
                ? 1.0f
                : (_speedState < 0
                    ? Math.Clamp(0.64f + 0.36f * (_smoothedSpeed / Math.Max(0.01f, minSpd)), 0.56f, 0.96f)
                    : Math.Clamp(1.0f - (_smoothedSpeed - maxSpd) / (idealSpd * 2.4f), 0.38f, 0.94f));

            // Identifica o ponto ativo da fenda sob o cursor.
            int activeIdx = -1;
            float activeDist = float.MaxValue;
            if (_isWelding)
            {
                for (int i = 0; i < SeamSamples; i++)
                {
                    float d = Vector2.Distance(mousePos, _seamPoints[i]);
                    if (d < activeDist)
                    {
                        activeDist = d;
                        activeIdx = i;
                    }
                }
            }

            float alignRadius = Math.Max(S(13f), S(MathHelper.Lerp(14f, 19f, skill)));
            bool cursorOverSeam = _isWelding && activeIdx >= 0 && activeDist <= alignRadius;

            // Resfria e solidifica trechos concluídos fora da poça de fusão ativa.
            for (int i = 0; i < SeamSamples; i++)
            {
                if (_nodes[i].HeatGlow > 0f)
                {
                    _nodes[i].HeatGlow = Math.Max(0f, _nodes[i].HeatGlow - deltaTime * 0.48f);
                }

                bool underActivePuddle = cursorOverSeam && Math.Abs(i - activeIdx) <= 3;
                if (_nodes[i].Fill >= 0.88f && !underActivePuddle)
                {
                    _nodes[i].CooldownAge += deltaTime;
                    if (_nodes[i].CooldownAge >= SolidifyDelaySeconds)
                    {
                        _nodes[i].Solidified = true;
                    }
                }
            }

            if (_isWelding)
            {
                float driftRate = ModBalanceConfig.Minigames.DoorWeld.ArcDriftPerSec * (0.78f + diff * 0.52f) * (1.12f - skill * 0.28f);
                _rodGap = Math.Clamp(_rodGap + driftRate * deltaTime, 0.04f, 0.96f);

                if (cursorOverSeam)
                {
                    _onSeam = true;
                    _rodSticking = rodTooClose;

                    float alignFactor = Math.Clamp(1.06f - (activeDist / alignRadius) * 0.42f, 0.60f, 1.0f);
                    float heatPenalty = _plateHeat > 0.82f ? Math.Clamp(1f - (_plateHeat - 0.82f) * 2.2f, 0.52f, 1f) : 1f;
                    float sampleQuality = Math.Clamp(rodQuality * speedQuality * alignFactor * heatPenalty, 0.25f, 1.0f);
                    float depositWidth = _speedState < 0 || _plateHeat > 0.78f
                        ? 1.26f
                        : (_speedState > 0 || rodTooFar ? 0.74f : 1.0f);

                    // Repassar sobre um trecho já solidificado é permitido: deixa o cordão visualmente mais feio/bagunçado (sem falha punitiva).
                    if (_nodes[activeIdx].Solidified)
                    {
                        _isOverlappingSolidWeld = true;
                        for (int k = -1; k <= 1; k++)
                        {
                            int idx = activeIdx + k;
                            if (idx < 0 || idx >= SeamSamples || !_nodes[idx].Solidified) continue;
                            float w = k == 0 ? 1.0f : 0.55f;
                            _nodes[idx].Messiness = Math.Min(1f, _nodes[idx].Messiness + deltaTime * 1.75f * w);
                            _nodes[idx].WidthScale = Math.Min(1.56f, MathHelper.Lerp(_nodes[idx].WidthScale, 1.48f, deltaTime * 2.8f * w));
                            _nodes[idx].Quality = Math.Max(0.58f, _nodes[idx].Quality - deltaTime * 0.14f * w);
                            _nodes[idx].HeatGlow = Math.Min(1f, _nodes[idx].HeatGlow + deltaTime * 2.6f * w);
                        }

                        _spatterTimer -= deltaTime;
                        if (_spatterTimer <= 0f)
                        {
                            _spatterTimer = 0.065f;
                            RecordSpatter(mousePos);
                        }
                    }

                    // Continua depositando normalmente nos nós ainda não solidificados (inclusive adjacentes a um trecho já pronto).
                    float fillRate = (rodTooFar ? 1.55f : 2.95f) * (0.85f + 0.30f * skill);
                    for (int k = -2; k <= 2; k++)
                    {
                        int idx = activeIdx + k;
                        if (idx < 0 || idx >= SeamSamples || _nodes[idx].Solidified) continue;
                        float falloff = k == 0 ? 1.0f : (Math.Abs(k) == 1 ? 0.72f : 0.34f);
                        float prevFill = _nodes[idx].Fill;
                        float add = fillRate * falloff * deltaTime;
                        float newFill = Math.Min(1f, prevFill + add);
                        if (newFill > 0.001f)
                        {
                            float blend = Math.Clamp(add / Math.Max(0.25f, newFill), 0.12f, 0.65f);
                            _nodes[idx].Quality = prevFill <= 0.02f
                                ? sampleQuality
                                : MathHelper.Lerp(_nodes[idx].Quality, sampleQuality, blend);
                            _nodes[idx].WidthScale = prevFill <= 0.02f
                                ? depositWidth
                                : MathHelper.Lerp(_nodes[idx].WidthScale, depositWidth, blend);
                        }
                        _nodes[idx].Fill = newFill;
                        _nodes[idx].CooldownAge = 0f;
                        _nodes[idx].HeatGlow = Math.Min(1f, _nodes[idx].HeatGlow + deltaTime * 3.4f * falloff);
                    }

                    if (!_isOverlappingSolidWeld && (rodTooFar || rodTooClose || _speedState > 0))
                    {
                        _spatterTimer -= deltaTime;
                        if (_spatterTimer <= 0f)
                        {
                            _spatterTimer = 0.085f;
                            RecordSpatter(mousePos);
                        }
                    }
                }

                // Temperatura sobe mais rapidamente exigindo controle de ritmo e pausas para resfriar.
                float slowHeatBoost = _speedState < 0 ? 1.45f : (_speedState > 0 ? 0.80f : 1.0f);
                float stickHeatBoost = rodTooClose ? 1.65f : (rodTooFar ? 0.72f : 1.0f);
                float overlapHeatBoost = _isOverlappingSolidWeld ? 1.25f : 1.0f;
                float heatRise = ModBalanceConfig.Minigames.DoorWeld.HeatRiseBasePerSec
                    * (0.85f + diff * 0.45f)
                    * slowHeatBoost * stickHeatBoost * overlapHeatBoost;
                _plateHeat = Math.Min(1.05f, _plateHeat + heatRise * deltaTime);

                _sparkTimer -= deltaTime;
                if (_sparkTimer <= 0f)
                {
                    _sparkTimer = rodTooClose ? 0.013f : (_isOverlappingSolidWeld ? 0.016f : (_onSeam ? 0.022f : 0.048f));
                    SpawnSpark(mousePos, isMist: false, extraWild: rodTooFar || rodTooClose || _isOverlappingSolidWeld);
                }

                if (_plateHeat >= 1.0f)
                {
                    _faultReason = 2;
                    _isWelding = false;
                    Context.Audio.SetWeldingTorchActive(false);
                    string warpedMsg = T("rte.ui.door_weld.outcome_warped", "Chapa Empenada");
                    OutcomeBannerText = warpedMsg;
                    StatusReadout = warpedMsg;
                    TriggerFailureTransition(duration: 1.45f);
                    return;
                }
            }
            else
            {
                float coolRate = ModBalanceConfig.Minigames.DoorWeld.CoolRatePerSec * (0.85f + 0.30f * skill);
                _plateHeat = Math.Max(0f, _plateHeat - coolRate * deltaTime);
            }

            Context.Audio.SetWeldingTorchActive(_isWelding, _onSeam && !rodTooFar);

            int filledCount = 0;
            float qualSum = 0f;
            for (int i = 0; i < SeamSamples; i++)
            {
                if (_nodes[i].Fill >= 0.75f)
                {
                    filledCount++;
                    qualSum += _nodes[i].Quality;
                }
            }
            _coverage = filledCount / (float)SeamSamples;
            _avgQuality = filledCount > 0 ? (qualSum / filledCount) : 1f;

            // Conclusão automática ao atingir 90% de preenchimento: vence com >= 80% de qualidade média.
            if (_coverage >= ModBalanceConfig.Minigames.DoorWeld.RequiredCoverage)
            {
                _isWelding = false;
                Context.Audio.SetWeldingTorchActive(false);
                if (_avgQuality >= ModBalanceConfig.Minigames.DoorWeld.RequiredQuality)
                {
                    Context.Audio.PlayDoorLatch();
                    string okMsg = T("rte.ui.door_weld.outcome_success", "Solda Concluída");
                    OutcomeBannerText = okMsg;
                    StatusReadout = okMsg;
                    TriggerSuccessTransition(duration: 1.35f);
                }
                else
                {
                    _faultReason = 1;
                    string lowQualMsg = T("rte.ui.door_weld.outcome_low_quality", "Solda de baixa qualidade");
                    OutcomeBannerText = lowQualMsg;
                    StatusReadout = lowQualMsg;
                    TriggerFailureTransition(duration: 1.45f);
                }
                return;
            }

            if (_coverage < 0.98f)
            {
                _mistTimer -= deltaTime;
                if (_mistTimer <= 0f)
                {
                    _mistTimer = 0.16f;
                    int sample = Rng.Next(SeamSamples);
                    if (_nodes[sample].Fill < 0.50f)
                    {
                        SpawnSpark(_seamPoints[sample], isMist: true, extraWild: false);
                    }
                }
            }

            UpdateSparks(deltaTime);
            UpdateStatusReadout();
        }

        public override void Draw(SpriteBatch sb, Rectangle canvasRect, Vector2 mousePos)
        {
            DoorRenderAtlas.EnsureUtilityAtlas(sb.GraphicsDevice);
            if (!_plateBakedForSession || DoorRenderAtlas.PlateTexture == null || DoorRenderAtlas.PlateTexture.IsDisposed)
            {
                DoorRenderAtlas.BakeSessionPlateWithCrack(sb.GraphicsDevice, _crackSlope, _crackWaveAmp, _crackWavePhase, _plateSeed);
                _plateBakedForSession = true;
            }

            ComputeLayout(canvasRect);
            EnsureSeamPoints();

            Texture2D? util = DoorRenderAtlas.UtilityAtlas;
            Texture2D? plateTex = DoorRenderAtlas.PlateTexture;

            // 1. Chapa desgastada em largura total (448×256) com fissura fractal por pixel.
            if (plateTex != null && !plateTex.IsDisposed)
            {
                sb.Draw(plateTex, _plateRect, Color.White);
            }

            if (util != null && !util.IsDisposed)
            {
                if (_isWelding && !IsEndingTransition)
                {
                    float flicker = 0.80f + 0.20f * MathF.Sin(_arcFlicker);
                    Color wash = _isOverlappingSolidWeld || _rodGap < 0.28f
                        ? new Color(255, 140, 52, 56)
                        : new Color(160, 210, 255, 48);
                    sb.Draw(util, mousePos, DoorRenderAtlas.SrcSoftDisc, wash * flicker, 0f, DoorRenderAtlas.Orig128, S(124f) / 128f, SpriteEffects.None, 0f);
                }

                DrawWeldBeadOverlay(sb, util);
                DrawSpatter(sb, util);

                if (_isWelding && !IsEndingTransition)
                {
                    float flicker = 0.76f + 0.24f * MathF.Sin(_arcFlicker);
                    bool rodFar = _rodGap > 0.74f;
                    bool rodClose = _rodGap < 0.26f;
                    float glowDia = S(rodClose ? 44f : (rodFar ? 22f : 36f)) * flicker;
                    Color outerArc = rodClose
                        ? new Color(255, 108, 34, 210)
                        : (_isOverlappingSolidWeld
                            ? new Color(255, 152, 62, 195)
                            : (rodFar ? new Color(160, 195, 255, 130) : new Color(255, 178, 86, 185)));
                    Color coreArc = rodFar
                        ? new Color(200, 232, 255, 220)
                        : new Color(242, 250, 255, 248);

                    sb.Draw(util, mousePos, DoorRenderAtlas.SrcSoftDisc, outerArc * flicker, 0f, DoorRenderAtlas.Orig128, glowDia / 128f, SpriteEffects.None, 0f);
                    sb.Draw(util, mousePos, DoorRenderAtlas.SrcSoftDisc, coreArc, 0f, DoorRenderAtlas.Orig128, (glowDia * 0.34f) / 128f, SpriteEffects.None, 0f);
                }

                DrawSparks(sb, util);
            }

            // 1b. Mostrador analógico de temperatura acoplado/sobreposto na base central da chapa (FissionRateMeter vanilla, sem LED).
            DrawPlateTemperatureGauge(sb, util);

            // 2. Divisores vanilla entre chapa superior e as 2 baias amplas do console inferior.
            MinigameRenderHelpers.DrawVanillaDivider(
                sb,
                new Rectangle(canvasRect.X + Si(4f), _hDividerY, Math.Max(40, canvasRect.Width - Si(8f)), 2),
                vertical: false);

            int vDivH = Math.Max(20, (_feedbackY - Si(8f)) - (_consoleTopY + Si(2f)));
            MinigameRenderHelpers.DrawVanillaDivider(
                sb,
                new Rectangle(_vDividerX, _consoleTopY + Si(2f), 2, vDivH),
                vertical: true);

            // 3. Console Inferior Esquerdo: Visor Industrial da Distância da Vareta.
            if (util != null && !util.IsDisposed)
            {
                DrawRodDistanceSideGauge(sb, util);
            }

            // 4. Console Inferior Direito: Duas Barras Verticais estilo Reator vanilla (Qualidade 80% + Preenchimento 90%).
            DrawVerticalMetersColumn(sb);

            // 5. Linha única de instrução / feedback tático centralizada na base do console.
            string feedback = GetTacticalFeedback(out Color fbColor);
            VanillaUiTheme.DrawCenteredText(
                sb,
                feedback,
                new Vector2(_feedbackCenterX, _feedbackY),
                fbColor,
                UiFontRole.Caption,
                Scale,
                _feedbackMaxW);

            // 6. Alicate porta-eletrodo industrial sobre a chapa.
            if (util != null && !util.IsDisposed && !IsEndingTransition && _plateRect.Contains((int)mousePos.X, (int)mousePos.Y))
            {
                DrawElectrodeClampCursor(sb, util, mousePos);
            }
        }

        private static Texture2D? GetDevicesAtlasTexture()
        {
            Sprite? s = MinigameRenderHelpers.GetStyleSprite("PowerButton")
                     ?? MinigameRenderHelpers.GetStyleSprite("IndicatorLightGreen");
            Texture2D? tex = s?.Texture;
            return (tex != null && !tex.IsDisposed && tex.Width >= 512 && tex.Height >= 800) ? tex : null;
        }

        private static Texture2D? GetReactorAtlasTexture()
        {
            if (ItemPrefab.Prefabs.TryGet("reactor1".ToIdentifier(), out ItemPrefab? prefab) &&
                prefab?.Sprite?.Texture != null)
            {
                Texture2D tex = prefab.Sprite.Texture;
                if (!tex.IsDisposed && tex.Width >= 985 && tex.Height >= 1010)
                {
                    return tex;
                }
            }
            return null;
        }

        private static Rectangle GetVerticalMeterInnerRect(Rectangle gaugeRect, out int capH)
        {
            capH = Math.Min(gaugeRect.Height / 3, Math.Max(4, (int)MathF.Round(gaugeRect.Width * (16f / 59f))));
            int padX = Math.Max(2, (int)MathF.Round(gaugeRect.Width * (5f / 59f)));
            int padY = Math.Max(2, (int)MathF.Round(capH * (6f / 16f)));
            return new Rectangle(
                gaugeRect.X + padX,
                gaugeRect.Y + padY,
                Math.Max(4, gaugeRect.Width - padX * 2),
                Math.Max(4, gaugeRect.Height - padY * 2));
        }

        private void DrawPlateTemperatureGauge(SpriteBatch sb, Texture2D? util)
        {
            Texture2D? reactorTex = GetReactorAtlasTexture();
            Texture2D? devicesTex = GetDevicesAtlasTexture();
            float heatNorm = Math.Clamp(_plateHeat, 0f, 1f);
            bool heatCrit = heatNorm >= 0.78f;
            bool heatWarm = heatNorm >= 0.50f;
            Color txtCol = heatCrit ? VanillaUiTheme.CriticalRed : (heatWarm ? VanillaUiTheme.AmberAlert : VanillaUiTheme.TextNormal);

            // Sombra suave atrás do mostrador para dar profundidade de peça montada sobre a chapa metálica.
            if (util != null && !util.IsDisposed)
            {
                Vector2 shadowCenter = new Vector2(_tempDialRect.Center.X, _tempDialRect.Bottom - _tempDialRect.Height * 0.25f);
                sb.Draw(
                    util,
                    shadowCenter,
                    DoorRenderAtlas.SrcSoftDisc,
                    Color.Black * 0.62f,
                    0f,
                    DoorRenderAtlas.Orig128,
                    new Vector2(_tempDialRect.Width * 1.18f / 128f, _tempDialRect.Height * 1.15f / 128f),
                    SpriteEffects.None,
                    0f);
            }

            // Pivô e escala exatos do FissionRateMeter (441×240, centro do arco próximo à base).
            float dialScale = _tempDialRect.Width / (float)VanillaReactorDialSrc.Width;
            Vector2 arcCenter = new Vector2(
                _tempDialRect.X + _tempDialRect.Width * 0.5f,
                _tempDialRect.Y + _tempDialRect.Height * 0.933f);
            Vector2 pivot = new Vector2(
                _tempDialRect.X + _tempDialRect.Width * 0.5f,
                _tempDialRect.Y + _tempDialRect.Height * 0.892f);

            const float minAng = -1.32f; // 0 na escala do mostrador
            const float maxAng = 1.32f;  // 100 na escala do mostrador

            // 1. Setores coloridos atrás das janelas vazadas do vidro riscado (verde seguro -> âmbar -> vermelho crítico).
            float outerMidR = 190f * dialScale;
            float outerThick = 30f * dialScale;
            float bandMin = -1.48f;
            float bandMax = 1.48f;
            float warmStart = MathHelper.Lerp(minAng, maxAng, 0.55f);
            float critStart = MathHelper.Lerp(minAng, maxAng, 0.78f);
            DrawDialArcBand(sb, arcCenter, outerMidR, outerThick, bandMin, warmStart, 14, new Color(54, 96, 68, 238));
            DrawDialArcBand(sb, arcCenter, outerMidR, outerThick, warmStart, critStart, 8, new Color(152, 108, 42, 245));
            Color redBandCol = heatCrit
                ? new Color(212, 54, 46, 255)
                : new Color(168, 46, 44, 248);
            DrawDialArcBand(sb, arcCenter, outerMidR, outerThick, critStart, bandMax, 10, redBandCol);

            // Arco interno central refletindo a faixa térmica atual.
            float innerMidR = 84f * dialScale;
            float innerThick = 14f * dialScale;
            Color innerArcCol = heatCrit
                ? new Color(196, 54, 46, 245)
                : (heatWarm ? new Color(154, 108, 44, 235) : new Color(116, 48, 46, 225));
            DrawDialArcBand(sb, arcCenter, innerMidR, innerThick, -1.24f, 1.24f, 16, innerArcCol);

            // 2. Carcaça e vidro riscado originais do FissionRateMeter (reactor.png).
            if (reactorTex != null)
            {
                sb.Draw(reactorTex, _tempDialRect, VanillaReactorDialSrc, Color.White);
            }
            else
            {
                GUI.DrawRectangle(sb, _tempDialRect, VanillaUiTheme.RecessSurface, isFilled: true);
                GUI.DrawRectangle(sb, _tempDialRect, VanillaUiTheme.BorderSteel, isFilled: false);
            }

            // 3. Ponteiro vermelho original MeterPointer (UIAtlasDevices.png) varrendo de 0 a 100.
            float jitterAng = (_isWelding && heatNorm > 0.65f)
                ? MathF.Sin(_arcFlicker * 1.3f) * 0.025f * heatNorm
                : 0f;
            float pointerAng = MathHelper.Lerp(minAng, maxAng, heatNorm) + jitterAng;

            if (devicesTex != null)
            {
                sb.Draw(
                    devicesTex,
                    pivot,
                    VanillaMeterPointerSrc,
                    Color.White,
                    pointerAng,
                    VanillaMeterPointerOrigin,
                    dialScale,
                    SpriteEffects.None,
                    0f);
            }
            else
            {
                Vector2 tip = pivot + new Vector2(MathF.Sin(pointerAng), -MathF.Cos(pointerAng)) * (145f * dialScale);
                DoorRenderAtlas.DrawLine(sb, pivot, tip, Math.Max(2f, S(2.2f)), VanillaUiTheme.CriticalRed);
            }

            // 4. Plaqueta metálica escura rebitada logo abaixo da base do mostrador exibindo "TEMP. 24°C" com alto contraste sobre o aço.
            int tempC = (int)MathF.Round(24f + heatNorm * 926f);
            string tempLbl = T("rte.ui.door_weld.temp_label", "TEMP.");
            string badgeText = string.Format(CultureInfo.InvariantCulture, "{0} {1}°C", tempLbl, tempC);
            int badgeW = Math.Max(Si(64f), (int)MathF.Round(_tempDialRect.Width * 0.78f));
            int badgeH = Math.Max(Si(11f), 11);
            var badgeRect = new Rectangle(
                _tempDialRect.Center.X - badgeW / 2,
                _tempDialRect.Bottom + Si(1f),
                badgeW,
                badgeH);

            GUI.DrawRectangle(sb, badgeRect, new Color(14, 17, 17, 232), isFilled: true);
            GUI.DrawRectangle(sb, badgeRect, heatCrit ? VanillaUiTheme.CriticalRed * 0.80f : VanillaUiTheme.BorderSteel, isFilled: false);
            VanillaUiTheme.DrawCenteredText(
                sb,
                badgeText,
                new Vector2(badgeRect.Center.X, badgeRect.Center.Y),
                txtCol,
                UiFontRole.Mono,
                Scale * 0.76f,
                badgeRect.Width - S(4f));
        }

        private static void DrawDialArcBand(
            SpriteBatch sb,
            Vector2 pivot,
            float radius,
            float thickness,
            float startAng,
            float endAng,
            int segments,
            Color color)
        {
            if (segments <= 0 || radius <= 1f || thickness <= 0.5f) return;
            Vector2 prev = pivot + new Vector2(MathF.Sin(startAng), -MathF.Cos(startAng)) * radius;
            for (int i = 1; i <= segments; i++)
            {
                float t = i / (float)segments;
                float ang = MathHelper.Lerp(startAng, endAng, t);
                Vector2 cur = pivot + new Vector2(MathF.Sin(ang), -MathF.Cos(ang)) * radius;
                DoorRenderAtlas.DrawLine(sb, prev, cur, thickness, color);
                prev = cur;
            }
        }

        private void DrawVerticalMetersColumn(SpriteBatch sb)
        {
            Texture2D? devicesTex = GetDevicesAtlasTexture();
            float reqQual = ModBalanceConfig.Minigames.DoorWeld.RequiredQuality;
            float reqCov = ModBalanceConfig.Minigames.DoorWeld.RequiredCoverage;

            // --- A. Barra Vertical 1: QUALIDADE (meta >= 80%) ---
            float qualNorm = Math.Clamp(_avgQuality, 0f, 1f);
            int qualPct = (int)MathF.Round(qualNorm * 100f);
            bool qualOk = qualNorm >= reqQual;
            Color qualFillCol = qualOk
                ? BarMossGreenColor
                : (qualNorm >= reqQual - 0.14f ? BarMutedAmberColor : BarMutedRedColor);
            Color qualTxtCol = qualOk
                ? VanillaUiTheme.TextNormal
                : (qualNorm >= reqQual - 0.14f ? VanillaUiTheme.AmberAlert : VanillaUiTheme.CriticalRed);

            string qualLbl = Tf("rte.ui.door_weld.quality_bar", "QUAL. {0}%", qualPct);
            DrawVanillaVerticalMeter(sb, devicesTex, _qualBarRect, qualNorm, reqQual, qualFillCol, qualLbl, qualTxtCol, qualOk);

            // --- B. Barra Vertical 2: PREENCHIMENTO (meta >= 90%) ---
            float covNorm = Math.Clamp(_coverage, 0f, 1f);
            int covPct = (int)MathF.Round(covNorm * 100f);
            bool covOk = covNorm >= reqCov;
            Color covFillCol = covOk ? BarMossGreenColor : BarSlateColor;
            Color covTxtCol = covOk ? VanillaUiTheme.NominalGreen : VanillaUiTheme.TextNormal;

            string covLbl = Tf("rte.ui.door_weld.fill_bar", "FILL {0}%", covPct);
            DrawVanillaVerticalMeter(sb, devicesTex, _fillBarRect, covNorm, reqCov, covFillCol, covLbl, covTxtCol, covOk);
        }

        private void DrawVanillaVerticalMeter(
            SpriteBatch sb,
            Texture2D? devicesTex,
            Rectangle gaugeRect,
            float valueNorm,
            float targetNorm,
            Color barColor,
            string topLabel,
            Color labelColor,
            bool targetMet)
        {
            float colMaxW = Math.Max(42f, _rightColWidth * 0.49f);
            VanillaUiTheme.DrawCenteredText(
                sb,
                topLabel,
                new Vector2(gaugeRect.Center.X, _consoleLabelY),
                labelColor,
                UiFontRole.Caption,
                Scale * 0.92f,
                colMaxW);

            Rectangle inner = GetVerticalMeterInnerRect(gaugeRect, out int capH);

            // 1. Moldura vertical nativa do Reator vanilla (3-slice TempMeterFrame).
            if (devicesTex != null)
            {
                int midH = Math.Max(0, gaugeRect.Height - capH * 2);
                sb.Draw(devicesTex, new Rectangle(gaugeRect.X, gaugeRect.Y, gaugeRect.Width, capH), VanillaTempFrameTopSrc, Color.White);
                if (midH > 0)
                {
                    sb.Draw(devicesTex, new Rectangle(gaugeRect.X, gaugeRect.Y + capH, gaugeRect.Width, midH), VanillaTempFrameMidSrc, Color.White);
                }
                sb.Draw(devicesTex, new Rectangle(gaugeRect.X, gaugeRect.Bottom - capH, gaugeRect.Width, capH), VanillaTempFrameBotSrc, Color.White);
            }
            else
            {
                GUI.DrawRectangle(sb, gaugeRect, VanillaUiTheme.RecessSurface, isFilled: true);
                GUI.DrawRectangle(sb, gaugeRect, VanillaUiTheme.BorderSteel, isFilled: false);
            }

            // 2. Preenchimento vertical dessaturado de baixo para cima (TempMeterBar).
            int fillH = (int)MathF.Round(inner.Height * Math.Clamp(valueNorm, 0f, 1f));
            if (fillH > 0)
            {
                var fillRect = new Rectangle(inner.X, inner.Bottom - fillH, inner.Width, fillH);
                if (devicesTex != null)
                {
                    sb.Draw(devicesTex, fillRect, VanillaTempBarSrc, barColor);
                }
                else
                {
                    GUI.DrawRectangle(sb, fillRect, barColor, isFilled: true);
                }
            }

            // 3. Marcador de meta (triângulos laterais nativos TempRangeIndicator do Reator vanilla no nível 80% / 90%).
            int targetY = inner.Bottom - (int)MathF.Round(inner.Height * Math.Clamp(targetNorm, 0.05f, 0.96f));
            int triW = Math.Clamp((int)MathF.Round(inner.Width * 0.42f), 5, Math.Max(5, inner.Width / 2 - 1));
            int triH = Math.Max(6, (int)MathF.Round(triW * (25f / 21f)));
            Color triTint = targetMet ? Color.White : new Color(242, 242, 242, 245);

            if (devicesTex != null)
            {
                int leftEdge = inner.X - 1;
                int rightEdge = inner.Right + 1;
                sb.Draw(devicesTex, new Rectangle(leftEdge, targetY - triH / 2, triW, triH), VanillaRangeTriLeftSrc, triTint);
                sb.Draw(devicesTex, new Rectangle(rightEdge - triW, targetY - triH / 2, triW, triH), VanillaRangeTriRightSrc, triTint);
            }
            else
            {
                GUI.DrawRectangle(sb, new Rectangle(inner.X, targetY, inner.Width, 1), VanillaUiTheme.CriticalRed, isFilled: true);
            }
        }

        private void DrawRodDistanceSideGauge(SpriteBatch sb, Texture2D util)
        {
            bool rodInZone = _rodGap >= 0.28f && _rodGap <= 0.72f;
            bool rodClose = _rodGap < 0.28f;
            Color stateCol = rodInZone
                ? VanillaUiTheme.NominalGreen
                : (rodClose ? VanillaUiTheme.CriticalRed : VanillaUiTheme.AmberAlert);

            string title = T("rte.ui.door_weld.rod_label", "ROD DISTANCE");
            VanillaUiTheme.DrawCenteredText(
                sb,
                title,
                new Vector2(_rodGaugeRect.Center.X, _consoleLabelY),
                rodInZone ? VanillaUiTheme.TextNormal : stateCol,
                UiFontRole.Caption,
                Scale * 0.92f,
                _rodGaugeRect.Width + S(4f));

            sb.Draw(util, _rodGaugeRect, DoorRenderAtlas.SrcGaugeBezel, Color.White);

            int padX = Math.Max(5, Si(6f));
            int padTop = Math.Max(5, Si(5f));
            int plateH = Math.Max(6, Si(7f));
            int plateTopY = _rodGaugeRect.Bottom - plateH - Math.Max(4, Si(4f));
            int innerLeft = _rodGaugeRect.X + padX;
            int innerRight = _rodGaugeRect.Right - padX;
            int innerW = Math.Max(20, innerRight - innerLeft);
            int airTopY = _rodGaugeRect.Y + padTop;
            int airSpan = Math.Max(18, plateTopY - airTopY);

            // 1. Chapa em corte na base.
            var steelRect = new Rectangle(innerLeft, plateTopY, innerW, plateH);
            GUI.DrawRectangle(sb, steelRect, new Color(62, 68, 66, 255), isFilled: true);
            GUI.DrawRectangle(sb, new Rectangle(steelRect.X, steelRect.Y, steelRect.Width, 1), new Color(128, 138, 134, 225), isFilled: true);

            // 2. Zona ideal verde-oliva industrial + marcas de escala laterais.
            int zoneTopY = plateTopY - (int)MathF.Round(airSpan * 0.72f);
            int zoneBotY = plateTopY - (int)MathF.Round(airSpan * 0.28f);
            int zoneH = Math.Max(4, zoneBotY - zoneTopY);
            GUI.DrawRectangle(sb, new Rectangle(innerLeft, zoneTopY, innerW, zoneH), new Color(76, 136, 98, 42), isFilled: true);
            GUI.DrawRectangle(sb, new Rectangle(innerLeft, zoneTopY, innerW, 1), new Color(110, 174, 128, 125), isFilled: true);
            GUI.DrawRectangle(sb, new Rectangle(innerLeft, zoneBotY, innerW, 1), new Color(110, 174, 128, 125), isFilled: true);

            int tickW = Math.Max(3, Si(4f));
            GUI.DrawRectangle(sb, new Rectangle(innerRight - tickW, zoneTopY, tickW, 2), VanillaUiTheme.NominalGreen * 0.80f, isFilled: true);
            GUI.DrawRectangle(sb, new Rectangle(innerRight - tickW, zoneBotY - 1, tickW, 2), VanillaUiTheme.NominalGreen * 0.80f, isFilled: true);

            // 3. Vareta vetorial subindo/descendo em tempo real.
            float tipX = _rodGaugeRect.X + _rodGaugeRect.Width * 0.62f;
            float tipY = plateTopY - Math.Clamp(_rodGap, 0.04f, 0.96f) * (airSpan - S(2f));
            Vector2 tip = new Vector2(tipX, tipY);
            Vector2 plateContact = new Vector2(tipX, plateTopY);

            if (_isWelding && !IsEndingTransition)
            {
                float flick = 0.75f + 0.25f * MathF.Sin(_arcFlicker);
                Color arcCore = rodClose
                    ? new Color(255, 130, 48, 245)
                    : (rodInZone ? new Color(220, 246, 255, 245) : new Color(150, 195, 255, 165));
                DoorRenderAtlas.DrawLine(sb, tip, plateContact, Math.Max(2f, S(rodClose ? 3.4f : 2.2f)), arcCore * flick);
                sb.Draw(util, plateContact, DoorRenderAtlas.SrcSoftDisc, stateCol * (0.72f * flick), 0f, DoorRenderAtlas.Orig128, S(13f) / 128f, SpriteEffects.None, 0f);
            }

            Vector2 rodDir = new Vector2(0.40f, -0.92f);
            float rodLen = Math.Max(18f, airSpan * 0.92f);
            Vector2 rodTop = tip + rodDir * rodLen;
            if (rodTop.Y < airTopY)
            {
                float tClip = (airTopY - tip.Y) / Math.Min(-0.001f, rodTop.Y - tip.Y);
                rodTop = tip + (rodTop - tip) * Math.Clamp(tClip, 0.1f, 1f);
            }

            Vector2 coatStart = Vector2.Lerp(tip, rodTop, 0.18f);
            DoorRenderAtlas.DrawLine(sb, tip, coatStart, Math.Max(1.6f, S(2.0f)), new Color(214, 218, 212, 255));
            DoorRenderAtlas.DrawLine(sb, coatStart, rodTop, Math.Max(2.8f, S(3.4f)), new Color(118, 126, 128, 255));
            DoorRenderAtlas.DrawLine(sb, coatStart + new Vector2(-0.7f, -0.3f), rodTop + new Vector2(-0.7f, -0.3f), Math.Max(1.0f, S(1.0f)), new Color(176, 186, 184, 195));
            Vector2 clampBase = Vector2.Lerp(rodTop, tip, 0.22f);
            DoorRenderAtlas.DrawLine(sb, clampBase, rodTop, Math.Max(4.2f, S(5.0f)), new Color(148, 106, 64, 255));

            sb.Draw(util, tip, DoorRenderAtlas.SrcSoftDisc, (_isWelding ? new Color(255, 224, 156, 255) : stateCol), 0f, DoorRenderAtlas.Orig128, S(_isWelding ? 7.0f : 4.6f) / 128f, SpriteEffects.None, 0f);

            // 4. Cota de distância em mm + indicação discreta de controle.
            Color readoutCol = rodInZone ? VanillaUiTheme.TextNormal : stateCol;
            float dimX = tipX - S(11f);
            DoorRenderAtlas.DrawLine(sb, new Vector2(dimX, tipY), new Vector2(dimX, plateTopY), 1.1f, readoutCol * 0.85f);
            DoorRenderAtlas.DrawLine(sb, new Vector2(dimX - S(2.2f), tipY), new Vector2(dimX + S(2.2f), tipY), 1.1f, readoutCol * 0.85f);
            DoorRenderAtlas.DrawLine(sb, new Vector2(dimX - S(2.2f), plateTopY), new Vector2(dimX + S(2.2f), plateTopY), 1.1f, readoutCol * 0.85f);

            float gapMm = 0.5f + _rodGap * 5.5f;
            string mmText = string.Format(CultureInfo.InvariantCulture, "{0:0.0}mm", gapMm);
            VanillaUiTheme.DrawLeftText(
                sb,
                mmText,
                new Vector2(innerLeft + S(2f), plateTopY - S(13f)),
                readoutCol,
                UiFontRole.Mono,
                Scale * 0.82f,
                Math.Max(20f, dimX - innerLeft - S(4f)));

            VanillaUiTheme.DrawLeftText(
                sb,
                "SCROLL / W·S",
                new Vector2(innerLeft + S(2f), airTopY + S(1f)),
                VanillaUiTheme.TextDim * 0.80f,
                UiFontRole.Caption,
                Scale * 0.72f,
                Math.Max(24f, tipX - innerLeft - S(4f)));
        }

        private string GetTacticalFeedback(out Color color)
        {
            if (_faultReason == 2)
            {
                color = VanillaUiTheme.CriticalRed;
                return T("rte.ui.door_weld.outcome_warped", "Chapa Empenada");
            }
            if (_faultReason == 1)
            {
                color = VanillaUiTheme.CriticalRed;
                return T("rte.ui.door_weld.outcome_low_quality", "Solda de baixa qualidade");
            }
            if (_plateHeat >= 0.78f)
            {
                color = VanillaUiTheme.CriticalRed;
                return T("rte.ui.door_weld.hint_cool", "RELEASE TO COOL!");
            }
            if (_isOverlappingSolidWeld)
            {
                color = VanillaUiTheme.AmberAlert;
                return T("rte.ui.door_weld.hint_messy", "MESSY OVERLAP");
            }
            if (_isWelding)
            {
                if (_rodSticking)
                {
                    color = VanillaUiTheme.CriticalRed;
                    return T("rte.ui.door_weld.hint_pull_back", "PULL BACK (SCROLL ↓)");
                }
                if (_rodGap > 0.74f)
                {
                    color = VanillaUiTheme.AmberAlert;
                    return T("rte.ui.door_weld.hint_push_in", "MOVE CLOSER (SCROLL ↑)");
                }
                if (_speedState > 0)
                {
                    color = VanillaUiTheme.AmberAlert;
                    return T("rte.ui.door_weld.hint_slow", "TOO FAST — SLOW DOWN");
                }
                if (_speedState < 0)
                {
                    color = VanillaUiTheme.AmberAlert;
                    return T("rte.ui.door_weld.hint_faster", "KEEP MOVING");
                }
                color = VanillaUiTheme.NominalGreen;
                return T("rte.ui.door_weld.hint_good", "GOOD WELD — STEADY");
            }
            color = VanillaUiTheme.TextDim;
            return T("rte.ui.door_weld.hint_weld", "HOLD LEFT-CLICK & WELD");
        }

        private void DrawWeldBeadOverlay(SpriteBatch sb, Texture2D util)
        {
            float baseBeadDia = Math.Max(S(12f), _plateRect.Width * 0.050f);

            // Guia sutil indicando o próximo ponto ainda aberto.
            for (int i = 0; i < SeamSamples; i++)
            {
                if (_nodes[i].Fill < 0.70f)
                {
                    float pulse = 0.45f + 0.55f * MathF.Sin(_arcFlicker * 0.14f);
                    sb.Draw(util, _seamPoints[i], DoorRenderAtlas.SrcSoftDisc, VanillaUiTheme.AmberAlert * (0.44f * pulse), 0f, DoorRenderAtlas.Orig128, S(12f) / 128f, SpriteEffects.None, 0f);
                    break;
                }
            }

            for (int i = 0; i < SeamSamples; i++)
            {
                ref SeamNode node = ref _nodes[i];
                if (node.Fill <= 0.04f) continue;

                Vector2 p = _seamPoints[i];
                float tangentAng = i < SeamSamples - 1
                    ? MathF.Atan2(_seamPoints[i + 1].Y - p.Y, _seamPoints[i + 1].X - p.X)
                    : 0f;

                float messy = node.Messiness;
                float dia = baseBeadDia * (0.58f + 0.44f * node.Fill) * node.WidthScale;

                // Zona afetada pelo calor (mais escura/fuliginosa se o ponto foi ressoldado por cima).
                Color cleanHaz = Color.Lerp(new Color(18, 16, 15, 145), new Color(72, 58, 42, 112), node.Quality);
                Color messyHaz = new Color(22, 18, 14, 195);
                Color hazTint = Color.Lerp(cleanHaz, messyHaz, messy);
                float hazMul = 1.48f + messy * 0.48f;
                sb.Draw(util, p, DoorRenderAtlas.SrcSoftDisc, hazTint * node.Fill, 0f, DoorRenderAtlas.Orig128, (dia * hazMul) / 128f, SpriteEffects.None, 0f);

                // Escama metálica principal do cordão.
                Color goodSteel = new Color(142, 152, 148, 255);
                Color burntSteel = new Color(72, 64, 58, 240);
                Color baseMetal = Color.Lerp(burntSteel, goodSteel, node.Quality);
                if (messy > 0.02f)
                {
                    // Solda sobreposta fica mais escura, manchada de escória e ligeiramente torta.
                    baseMetal = Color.Lerp(baseMetal, new Color(78, 70, 62, 252), messy * 0.65f);
                }
                Color tint = Color.Lerp(baseMetal, new Color(255, 148, 52, 255), node.HeatGlow * 0.90f);

                Vector2 beadPos = messy > 0.02f
                    ? p + new Vector2(0f, S(node.MessyJitterY) * messy * 0.7f)
                    : p;
                float beadAng = tangentAng + node.MessyAngle * messy * 0.85f;
                sb.Draw(util, beadPos, DoorRenderAtlas.SrcWeldScale, tint, beadAng, DoorRenderAtlas.Orig128, dia / 128f, SpriteEffects.None, 0f);

                // Caroço irregular secundário visível apenas nos trechos onde o jogador passou a solda por cima.
                if (messy > 0.14f)
                {
                    Vector2 lumpOffset = new Vector2(
                        S(node.MessyJitterY * 0.55f) * messy,
                        S(-node.MessyJitterY * 0.85f) * messy);
                    Color slagCol = Color.Lerp(new Color(54, 48, 44, 215), new Color(235, 128, 44, 235), node.HeatGlow * 0.75f) * Math.Clamp(messy * 1.15f, 0f, 1f);
                    float lumpDia = dia * node.MessyBlobScale * (0.72f + 0.32f * messy);
                    sb.Draw(util, p + lumpOffset, DoorRenderAtlas.SrcWeldScale, slagCol, tangentAng - node.MessyAngle * 1.25f, DoorRenderAtlas.Orig128, lumpDia / 128f, SpriteEffects.None, 0f);
                }

                if (node.HeatGlow > 0.06f)
                {
                    sb.Draw(util, p, DoorRenderAtlas.SrcSoftDisc, new Color(255, 118, 32, 110) * node.HeatGlow, 0f, DoorRenderAtlas.Orig128, (dia * 1.15f) / 128f, SpriteEffects.None, 0f);
                }
            }
        }

        private void DrawElectrodeClampCursor(SpriteBatch sb, Texture2D util, Vector2 targetPos)
        {
            float liftPx = S(_rodGap * 14f);
            float drawScale = S(80f) / 320f;
            float angle = -0.54f;

            Vector2 shadowPos = targetPos + new Vector2(S(3f) + liftPx * 0.55f, S(3f) + liftPx * 0.72f);
            sb.Draw(util, shadowPos, DoorRenderAtlas.SrcElectrodeClamp, Color.Black * (0.50f - _rodGap * 0.16f), angle, DoorRenderAtlas.OrigRodTip, drawScale, SpriteEffects.None, 0f);

            Vector2 tipPos = targetPos + new Vector2(liftPx * 0.35f, -liftPx * 0.55f);
            sb.Draw(util, tipPos, DoorRenderAtlas.SrcElectrodeClamp, Color.White, angle, DoorRenderAtlas.OrigRodTip, drawScale, SpriteEffects.None, 0f);

            if (_isWelding)
            {
                Color arcLine = _rodGap > 0.74f ? new Color(175, 212, 255, 220) : new Color(255, 245, 215, 248);
                DoorRenderAtlas.DrawLine(sb, tipPos, targetPos, Math.Max(1.8f, S(2.4f)), arcLine);
            }
        }

        private void RecordSpatter(Vector2 worldPos)
        {
            if (_plateRect.Width <= 4 || _plateRect.Height <= 4) return;
            float ang = (float)(Rng.NextDouble() * MathHelper.TwoPi);
            float dist = S(7f + (float)Rng.NextDouble() * 14f);
            Vector2 p = worldPos + new Vector2(MathF.Cos(ang) * dist, MathF.Sin(ang) * dist);
            float nx = Math.Clamp((p.X - _plateRect.X) / _plateRect.Width, 0.03f, 0.97f);
            float ny = Math.Clamp((p.Y - _plateRect.Y) / _plateRect.Height, 0.14f, 0.86f);

            _spatter[_nextSpatterSlot] = new SpatterDot
            {
                Active = true,
                NormX = nx,
                NormY = ny,
                SizeNorm = 2.0f + (float)Rng.NextDouble() * 2.4f
            };
            _nextSpatterSlot = (_nextSpatterSlot + 1) % MaxSpatter;
        }

        private void DrawSpatter(SpriteBatch sb, Texture2D util)
        {
            Color col = new Color(30, 26, 24, 210);
            for (int i = 0; i < MaxSpatter; i++)
            {
                if (!_spatter[i].Active) continue;
                Vector2 p = new Vector2(
                    _plateRect.X + _spatter[i].NormX * _plateRect.Width,
                    _plateRect.Y + _spatter[i].NormY * _plateRect.Height);
                sb.Draw(util, p, DoorRenderAtlas.SrcSoftDisc, col, 0f, DoorRenderAtlas.Orig128, S(_spatter[i].SizeNorm) / 128f, SpriteEffects.None, 0f);
            }
        }

        private void SpawnSpark(Vector2 pos, bool isMist, bool extraWild)
        {
            for (int i = 0; i < MaxSparks; i++)
            {
                if (_sparks[i].Active) continue;
                float ang = isMist
                    ? -MathHelper.PiOver2 + (float)(Rng.NextDouble() * 1.2 - 0.6)
                    : (float)(Rng.NextDouble() * MathHelper.TwoPi);
                float spd = isMist
                    ? S(14f + (float)Rng.NextDouble() * 16f)
                    : S((extraWild ? 85f : 50f) + (float)Rng.NextDouble() * (extraWild ? 120f : 82f));
                _sparks[i] = new Spark
                {
                    Active = true,
                    Pos = pos,
                    Vel = new Vector2(MathF.Cos(ang) * spd, MathF.Sin(ang) * spd - (isMist ? 0f : S(24f))),
                    Age = 0f,
                    Life = isMist ? (0.42f + (float)Rng.NextDouble() * 0.28f) : (0.16f + (float)Rng.NextDouble() * 0.22f),
                    Size = isMist ? S(4.2f + (float)Rng.NextDouble() * 4.0f) : S(2.0f + (float)Rng.NextDouble() * 2.2f),
                    IsMist = isMist
                };
                return;
            }
        }

        private void UpdateSparks(float dt)
        {
            float grav = S(220f);
            for (int i = 0; i < MaxSparks; i++)
            {
                if (!_sparks[i].Active) continue;
                _sparks[i].Age += dt;
                if (_sparks[i].Age >= _sparks[i].Life)
                {
                    _sparks[i].Active = false;
                    continue;
                }
                if (!_sparks[i].IsMist) _sparks[i].Vel.Y += grav * dt;
                _sparks[i].Pos += _sparks[i].Vel * dt;
            }
        }

        private void DrawSparks(SpriteBatch sb, Texture2D util)
        {
            for (int i = 0; i < MaxSparks; i++)
            {
                if (!_sparks[i].Active) continue;
                float t = 1f - (_sparks[i].Age / _sparks[i].Life);
                if (_sparks[i].IsMist)
                {
                    Color mist = new Color(170, 205, 212, 85) * t;
                    float sz = _sparks[i].Size * (1.0f + (1f - t) * 1.1f);
                    sb.Draw(util, _sparks[i].Pos, DoorRenderAtlas.SrcSoftDisc, mist, 0f, DoorRenderAtlas.Orig128, sz / 128f, SpriteEffects.None, 0f);
                }
                else
                {
                    Color sparkCol = Color.Lerp(new Color(255, 112, 28, 255), new Color(255, 246, 196, 255), t) * t;
                    sb.Draw(util, _sparks[i].Pos, DoorRenderAtlas.SrcSoftDisc, sparkCol, 0f, DoorRenderAtlas.Orig128, _sparks[i].Size / 128f, SpriteEffects.None, 0f);
                }
            }
        }

        private void EnsureSeamPoints()
        {
            if (_cachedPlateRect == _plateRect && _plateRect.Width > 0) return;
            _cachedPlateRect = _plateRect;

            float x0 = _plateRect.X + _plateRect.Width * 0.06f;
            float x1 = _plateRect.X + _plateRect.Width * 0.94f;
            float cy = _plateRect.Y + _plateRect.Height * DoorRenderAtlas.CrackCenterYNorm;
            float h = _plateRect.Height;

            for (int i = 0; i < SeamSamples; i++)
            {
                float t = i / (float)(SeamSamples - 1);
                float x = MathHelper.Lerp(x0, x1, t);
                float wave = MathF.Sin(t * MathF.PI * 2.15f + _crackWavePhase) * _crackWaveAmp * h;
                float slope = (t - 0.5f) * _crackSlope * h;
                _seamPoints[i] = new Vector2(x, cy + slope + wave);
            }
        }

        private void ComputeLayout(Rectangle canvasRect)
        {
            // Padrão Retrato (PortraitW × PortraitH):
            // Topo = chapa alta (512×342) ocupando toda a largura e altura livre, com o mostrador de temperatura sobreposto na base central;
            // Baixo = console espaçoso em 2 baias [Distância da Vareta | Barras Verticais Qual. & Solda] + linha de feedback na base.
            int consoleH = Math.Max(Si(94f), (int)MathF.Round(canvasRect.Height * 0.33f));
            int availPlateH = Math.Max(110, canvasRect.Height - consoleH - Si(6f));
            int sidePad = Si(4f);
            int availPlateW = Math.Max(140, canvasRect.Width - sidePad * 2);

            float plateAspect = (float)DoorRenderAtlas.PlateTexW / DoorRenderAtlas.PlateTexH;
            int plateW = availPlateW;
            int plateH = (int)MathF.Round(plateW / plateAspect);
            if (plateH > availPlateH)
            {
                plateH = availPlateH;
                plateW = (int)MathF.Round(plateH * plateAspect);
            }

            _plateRect = new Rectangle(
                canvasRect.X + (canvasRect.Width - plateW) / 2,
                canvasRect.Y + Si(1f) + Math.Max(0, (availPlateH - plateH) / 2),
                Math.Max(100, plateW),
                Math.Max(80, plateH));

            // Mostrador semicircular de temperatura (FissionRateMeter vanilla) acoplado/sobreposto na base central da chapa.
            float dialAspect = (float)VanillaReactorDialSrc.Width / VanillaReactorDialSrc.Height;
            int dialW = Math.Clamp((int)MathF.Round(_plateRect.Width * 0.35f), Si(80f), Si(106f));
            int dialH = Math.Max(Si(40f), (int)MathF.Round(dialW / dialAspect));
            int badgeClearance = Si(14f);
            int dialY = _plateRect.Bottom - badgeClearance - dialH;
            _tempDialRect = new Rectangle(_plateRect.Center.X - dialW / 2, dialY, dialW, dialH);

            _hDividerY = _plateRect.Bottom + Si(4f);
            _consoleTopY = _hDividerY + Si(3f);
            _consoleBottomY = canvasRect.Bottom - Si(1f);

            // Faixa de rótulos unificada no topo do console e feedback tático centralizado na base.
            _consoleLabelY = _consoleTopY + Si(6f);
            _feedbackCenterX = canvasRect.Center.X;
            _feedbackY = _consoleBottomY - Si(5f);
            _feedbackMaxW = Math.Max(120, canvasRect.Width - Si(12f));

            int instTop = _consoleTopY + Si(13f);
            int instBottom = _feedbackY - Si(8f);
            int instH = Math.Max(Si(44f), instBottom - instTop);

            // 2 baias inferiores amplas e equilibradas (46% esquerda | 54% direita).
            int innerLeft = canvasRect.X + sidePad;
            int innerW = Math.Max(160, canvasRect.Width - sidePad * 2);
            int divGap = Si(8f);
            int leftW = (int)MathF.Round((innerW - divGap) * 0.47f);
            int rightW = Math.Max(80, innerW - divGap - leftW);

            _vDividerX = innerLeft + leftW + divGap / 2 - 1;
            int rightX = innerLeft + leftW + divGap;

            // Baia Esquerda: Visor lateral da distância da vareta.
            int gaugePad = Si(4f);
            _rodGaugeRect = new Rectangle(
                innerLeft + gaugePad,
                instTop,
                Math.Max(72, leftW - gaugePad * 2),
                instH);

            // Baia Direita: Duas barras verticais (Qualidade e Preenchimento).
            _rightColWidth = rightW;
            int barW = Math.Clamp(Si(24f), 18, Math.Max(18, rightW / 4));
            int col1CenterX = rightX + rightW / 4;
            int col2CenterX = rightX + (rightW * 3) / 4;

            _qualBarRect = new Rectangle(col1CenterX - barW / 2, instTop, barW, instH);
            _fillBarRect = new Rectangle(col2CenterX - barW / 2, instTop, barW, instH);
        }

        private void UpdateStatusReadout()
        {
            if (IsEndingTransition) return;
            int covPct = (int)MathF.Round(Math.Clamp(_coverage, 0f, 1f) * 100f);
            int qualPct = (int)MathF.Round(Math.Clamp(_avgQuality, 0f, 1f) * 100f);
            StatusReadout = Tf("rte.ui.door_weld.status", "WELD: {0}% | QUAL: {1}%", covPct, qualPct);
        }
    }
}
#endif
