#if CLIENT
using System;
using System.IO;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using RepairTasksEvolved.Client.UI;
using RepairTasksEvolved.Config;
using RepairTasksEvolved.Core;

namespace RepairTasksEvolved.Client.Minigames.Implementations.Engine
{
    /// <summary>
    /// Minigame do Motor: Reabastecimento de Óleo Lubrificante.
    /// - Esquerda: galão de óleo interativo (EngineOil.png) que inclina suavemente ao segurar LMB/ESPAÇO
    ///   (SHIFT = fluxo fino) despejando óleo viscoso no funil do cárter.
    /// - Direita: PowerButton vanilla no topo superior direito + visor de nível de óleo vertical
    ///   (TempMeterFrame vanilla) com faixa alvo MIN–MAX e balanço físico pelo movimento do submarino.
    /// </summary>
    public sealed class EngineRefillOilMinigame : RepairMinigameBase, IDisposable
    {
        private struct OilDrop
        {
            public bool Active;
            public Vector2 Pos;
            public Vector2 Vel;
            public float Radius;
            public float Age;
            public float Life;
        }

        private const int MaxDrops = 28;
        private const string OilSpriteRelPath = "Sprites/Engine/EngineOil.png";

        // Sprites nativos do medidor vertical do Reator vanilla (UIAtlasDevices.png).
        private static readonly Rectangle VanillaTempFrameTopSrc = new Rectangle(92, 517, 59, 16);
        private static readonly Rectangle VanillaTempFrameMidSrc = new Rectangle(92, 533, 59, 233);
        private static readonly Rectangle VanillaTempFrameBotSrc = new Rectangle(92, 766, 59, 16);
        private static readonly Rectangle VanillaTempBarSrc = new Rectangle(290, 414, 66, 47);
        private static readonly Rectangle VanillaRangeTriLeftSrc = new Rectangle(31, 614, 21, 25);
        private static readonly Rectangle VanillaRangeTriRightSrc = new Rectangle(62, 614, 21, 25);

        private static readonly Color OilDarkColor = new Color(138, 92, 26, 255);
        private static readonly Color OilBrightColor = new Color(196, 144, 48, 255);
        private static readonly Color OilOkBarColor = new Color(164, 128, 52, 255);
        private static readonly Color OilOverBarColor = new Color(166, 68, 58, 255);

        private static Texture2D? _oilJugTex;
        private static bool _oilJugLoadAttempted;
        private static Texture2D? _softDiscTex;
        private static GraphicsDevice? _discDevice;

        private readonly OilDrop[] _drops = new OilDrop[MaxDrops];

        private float _oilLevel;       // 0..1.05 nível real no cárter
        private float _visualSlosh;    // leve oscilação no visor causada pelo movimento do submarino
        private float _tiltNorm;       // 0 = em pé, 1 = inclinação máxima de despejo
        private float _streamFlow;     // 0..1 vazão viscosa com inércia (escorre um pouco após soltar!)
        private float _targetMin;
        private float _targetMax;
        private float _dropTimer;
        private float _animTime;
        private bool _isPouring;
        private byte _faultReason;     // 0 = nenhum, 1 = nível baixo, 2 = excesso/transbordamento

        private Rectangle _leftBayRect;
        private Rectangle _rightBayRect;
        private Rectangle _confirmModuleRect;
        private Rectangle _confirmHitRect;
        private Rectangle _sightGlassRect;
        private Rectangle _funnelRect;
        private Vector2 _jugPivotPos;
        private int _vDividerX;
        private int _hRightDivY;

        private string _txtSealBtn = string.Empty;

        protected override void OnInitialize()
        {
            float skill = Context.EffectiveSkillFactor;
            float diff = Context.FinalDifficulty;

            float minStart = ModBalanceConfig.Minigames.EngineOil.StartLevelMin;
            float maxStart = ModBalanceConfig.Minigames.EngineOil.StartLevelMax;
            _oilLevel = minStart + (float)Rng.NextDouble() * (maxStart - minStart);

            // Faixa ideal MIN–MAX ajusta sutilmente com habilidade e dificuldade.
            float baseMin = ModBalanceConfig.Minigames.EngineOil.TargetMinLevel;
            float baseMax = ModBalanceConfig.Minigames.EngineOil.TargetMaxLevel;
            float halfBand = (baseMax - baseMin) * 0.5f;
            float center = (baseMin + baseMax) * 0.5f;
            float scaledHalf = Math.Clamp(halfBand * MathHelper.Lerp(0.86f, 1.15f, skill) / Math.Clamp(0.85f + diff * 0.25f, 0.80f, 1.30f), 0.055f, 0.11f);
            _targetMin = Math.Clamp(center - scaledHalf, 0.62f, 0.80f);
            _targetMax = Math.Clamp(center + scaledHalf, 0.80f, 0.93f);

            _visualSlosh = 0f;
            _tiltNorm = 0f;
            _streamFlow = 0f;
            _dropTimer = 0f;
            _animTime = 0f;
            _isPouring = false;
            _faultReason = 0;
            for (int i = 0; i < MaxDrops; i++) _drops[i].Active = false;

            _txtSealBtn = T("rte.ui.eng_oil.confirm", "SEAL");
            UpdateStatusReadout();
        }

        public void Dispose()
        {
            Context?.Audio.SetOilPourActive(false);
        }

        internal static void DisposeStaticTextures()
        {
            if (_oilJugTex != null && !_oilJugTex.IsDisposed) _oilJugTex.Dispose();
            if (_softDiscTex != null && !_softDiscTex.IsDisposed) _softDiscTex.Dispose();
            _oilJugTex = null;
            _oilJugLoadAttempted = false;
            _softDiscTex = null;
            _discDevice = null;
        }

        public override void OnMouseDown(MinigameMouseButton button, Vector2 mousePos, Rectangle canvasRect)
        {
            base.OnMouseDown(button, mousePos, canvasRect);
            if (IsEndingTransition || button != MinigameMouseButton.Left) return;

            ComputeLayout(canvasRect);
            if (_confirmHitRect.Contains((int)mousePos.X, (int)mousePos.Y))
            {
                TrySealCap();
            }
        }

        public override void OnKeyDown(Keys key)
        {
            if (IsEndingTransition) return;
            if (key == Keys.Enter)
            {
                TrySealCap();
                return;
            }
            base.OnKeyDown(key);
        }

        private bool IsLevelInTargetZone() => _oilLevel >= _targetMin && _oilLevel <= _targetMax;

        private void TrySealCap()
        {
            _isPouring = false;
            Context.Audio.SetOilPourActive(false);

            if (IsLevelInTargetZone())
            {
                Context.Audio.PlayDoorLatch();
                string okMsg = T("rte.ui.eng_oil.outcome_ok", "OIL LEVEL OK");
                OutcomeBannerText = okMsg;
                StatusReadout = okMsg;
                TriggerSuccessTransition(duration: 1.15f);
            }
            else if (_oilLevel > _targetMax)
            {
                _faultReason = 2;
                string overMsg = T("rte.ui.eng_oil.outcome_over", "OIL OVERFILLED");
                OutcomeBannerText = overMsg;
                StatusReadout = overMsg;
                TriggerFailureTransition(duration: 1.25f);
            }
            else
            {
                _faultReason = 1;
                string lowMsg = T("rte.ui.eng_oil.outcome_low", "OIL LEVEL TOO LOW");
                OutcomeBannerText = lowMsg;
                StatusReadout = lowMsg;
                TriggerFailureTransition(duration: 1.25f);
            }
        }

        public override void Update(float deltaTime, Rectangle canvasRect, Vector2 mousePos)
        {
            ComputeLayout(canvasRect);
            _animTime += deltaTime;

            if (IsEndingTransition)
            {
                _isPouring = false;
                _streamFlow = Math.Max(0f, _streamFlow - deltaTime * 3.5f);
                _tiltNorm = Math.Max(0f, _tiltNorm - deltaTime * 2.4f);
                Context.Audio.SetOilPourActive(false);
                UpdateDrops(deltaTime);
                return;
            }

            bool keyPour = (GameMain.Instance == null || GameMain.Instance.IsActive)
                && GUI.KeyboardDispatcher?.Subscriber == null
                && Keyboard.GetState().IsKeyDown(Keys.Space);
            bool inLeftBay = _leftBayRect.Contains((int)mousePos.X, (int)mousePos.Y);
            bool mousePour = IsMouseHeldInCanvas(canvasRect, mousePos, allowOutsideWhileDragging: false)
                && inLeftBay
                && !_confirmHitRect.Contains((int)mousePos.X, (int)mousePos.Y);

            _isPouring = mousePour || keyPour;

            float fineScale = IsFineMode() ? ModBalanceConfig.Minigames.EngineOil.FinePourScale : 1.0f;
            float targetTilt = _isPouring ? (IsFineMode() ? 0.52f : 1.0f) : 0f;
            float tiltRate = _isPouring ? 2.15f : 3.20f;
            _tiltNorm = MathHelper.Lerp(_tiltNorm, targetTilt, 1f - MathF.Exp(-tiltRate * 3.0f * deltaTime));
            if (!_isPouring && _tiltNorm < 0.01f) _tiltNorm = 0f;

            // Óleo começa a escorrer após inclinar ~26% do ângulo máximo, com leve inércia viscosa ao soltar!
            float targetFlow = _tiltNorm > 0.24f
                ? Math.Clamp((_tiltNorm - 0.24f) / 0.76f, 0f, 1f) * fineScale
                : 0f;
            float flowLerp = targetFlow > _streamFlow ? 7.5f : 4.2f;
            _streamFlow = MathHelper.Lerp(_streamFlow, targetFlow, 1f - MathF.Exp(-flowLerp * deltaTime));
            if (_streamFlow < 0.015f && targetFlow <= 0f) _streamFlow = 0f;

            if (_streamFlow > 0.02f)
            {
                float diffScale = 0.90f + Context.FinalDifficulty * 0.25f;
                float pourRate = ModBalanceConfig.Minigames.EngineOil.MaxPourRatePerSec * diffScale * _streamFlow;
                _oilLevel += pourRate * deltaTime;

                _dropTimer -= deltaTime;
                if (_dropTimer <= 0f)
                {
                    _dropTimer = MathHelper.Lerp(0.11f, 0.032f, _streamFlow);
                    SpawnOilDrop(GetSpoutWorldPosition());
                }

                if (_oilLevel >= 1.02f)
                {
                    _oilLevel = 1.02f;
                    _faultReason = 2;
                    _isPouring = false;
                    Context.Audio.SetOilPourActive(false);
                    string overMsg = T("rte.ui.eng_oil.outcome_over", "OIL OVERFILLED");
                    OutcomeBannerText = overMsg;
                    StatusReadout = overMsg;
                    TriggerFailureTransition(duration: 1.25f);
                    return;
                }
            }

            Context.Audio.SetOilPourActive(_streamFlow > 0.06f, MathHelper.Lerp(0.16f, 0.42f, _streamFlow));

            // Balanço sutil do óleo no visor de nível causado por aceleração/impactos do submarino.
            Vector2 jitter = GetJitter(0.45f);
            float targetSlosh = Math.Clamp((jitter.Y - jitter.X * 0.5f) * 0.008f, -0.035f, 0.035f);
            _visualSlosh = MathHelper.Lerp(_visualSlosh, targetSlosh, 1f - MathF.Exp(-8f * deltaTime));

            UpdateDrops(deltaTime);
            UpdateStatusReadout();
        }

        public override void Draw(SpriteBatch sb, Rectangle canvasRect, Vector2 mousePos)
        {
            EnsureTextures(sb.GraphicsDevice);
            ComputeLayout(canvasRect);

            // 1. Divisor vertical separando área de abastecimento (esquerda) e painel de nível/controle (direita).
            MinigameRenderHelpers.DrawVanillaDivider(
                sb,
                new Rectangle(_vDividerX, canvasRect.Y + Si(4f), 2, Math.Max(20, canvasRect.Height - Si(8f))),
                vertical: true);

            // 2. Esquerda: bocal/funil do cárter, fluxo viscoso de óleo, gotas e galão EngineOil.png inclinando.
            DrawCrankcaseBay(sb);

            // 3. Direita: PowerButton (FECHAR) no topo superior direito + divisor + visor vertical de nível de óleo.
            DrawControlAndSightGlassBay(sb, mousePos);
        }

        private void DrawCrankcaseBay(SpriteBatch sb)
        {
            // Painel rebaixado escuro discreto atrás da cena de abastecimento.
            var bayBg = new Rectangle(
                _leftBayRect.X + Si(2f),
                _leftBayRect.Y + Si(2f),
                Math.Max(40, _leftBayRect.Width - Si(4f)),
                Math.Max(40, _leftBayRect.Height - Si(18f)));
            GUI.DrawRectangle(sb, bayBg, new Color(18, 22, 22, 225), isFilled: true);
            GUI.DrawRectangle(sb, bayBg, VanillaUiTheme.BorderSteel, isFilled: false);

            // Bloco do motor + bocal do funil na parte inferior direita da baia.
            int blockTopY = _funnelRect.Bottom - Si(2f);
            var engineBlock = new Rectangle(
                bayBg.X + 1,
                blockTopY,
                Math.Max(10, bayBg.Width - 2),
                Math.Max(8, bayBg.Bottom - blockTopY - 1));
            GUI.DrawRectangle(sb, engineBlock, new Color(42, 48, 46, 255), isFilled: true);
            GUI.DrawRectangle(sb, new Rectangle(engineBlock.X, engineBlock.Y, engineBlock.Width, 2), new Color(82, 92, 88, 230), isFilled: true);

            // Funil metálico chanfrado (parte traseira).
            DrawOilFunnel(sb, frontLayer: false);

            // Fluxo viscoso de óleo do bico do galão até o funil.
            Vector2 spoutPos = GetSpoutWorldPosition();
            Vector2 funnelTarget = new Vector2(_funnelRect.Center.X, _funnelRect.Y + Si(4f));
            if (_streamFlow > 0.02f)
            {
                DrawViscousOilStream(sb, spoutPos, funnelTarget, _streamFlow);
            }

            // Gotas caindo.
            DrawOilDrops(sb);

            // Galão de óleo (EngineOil.png extraído do Immersive Repairs).
            DrawOilJug(sb);

            // Borda frontal do funil para o jato entrar por dentro do bocal.
            DrawOilFunnel(sb, frontLayer: true);

            // Linha única de instrução tática abaixo da baia esquerda.
            string hint = GetTacticalHint(out Color hintCol);
            VanillaUiTheme.DrawCenteredText(
                sb,
                hint,
                new Vector2(_leftBayRect.Center.X, _leftBayRect.Bottom - Si(7f)),
                hintCol,
                UiFontRole.Caption,
                Scale * 0.90f,
                _leftBayRect.Width);
        }

        private void DrawOilFunnel(SpriteBatch sb, bool frontLayer)
        {
            int mouthW = _funnelRect.Width;
            int mouthH = Math.Max(6, Si(8f));
            int neckW = Math.Max(10, (int)MathF.Round(mouthW * 0.42f));
            int neckX = _funnelRect.Center.X - neckW / 2;
            int neckH = Math.Max(8, _funnelRect.Height - mouthH);

            if (!frontLayer)
            {
                // Interior escuro da boca do funil.
                var cavity = new Rectangle(_funnelRect.X + 2, _funnelRect.Y + 2, Math.Max(6, mouthW - 4), mouthH);
                GUI.DrawRectangle(sb, cavity, new Color(10, 12, 12, 255), isFilled: true);
                if (_oilLevel > _targetMax)
                {
                    // Óleo subindo na boca do funil quando está cheio demais!
                    float overT = Math.Clamp((_oilLevel - _targetMax) / (1.02f - _targetMax), 0f, 1f);
                    int poolH = Math.Max(2, (int)MathF.Round(mouthH * overT));
                    GUI.DrawRectangle(sb, new Rectangle(cavity.X, cavity.Bottom - poolH, cavity.Width, poolH), OilBrightColor * 0.90f, isFilled: true);
                }
                return;
            }

            // Corpo cônico + pescoço metálico do bocal do cárter.
            int steps = Math.Max(4, mouthH);
            for (int i = 0; i < steps; i++)
            {
                float t = i / (float)Math.Max(1, steps - 1);
                int w = (int)MathF.Round(MathHelper.Lerp(mouthW, neckW, t));
                int x = _funnelRect.Center.X - w / 2;
                int y = _funnelRect.Y + mouthH / 2 + i;
                int shade = 68 - (int)MathF.Round(t * 18f);
                GUI.DrawRectangle(sb, new Rectangle(x, y, w, 2), new Color(shade, shade + 5, shade + 3, 255), isFilled: true);
            }

            var neckRect = new Rectangle(neckX, _funnelRect.Y + mouthH + steps / 2, neckW, Math.Max(4, neckH - steps / 2));
            GUI.DrawRectangle(sb, neckRect, new Color(56, 62, 60, 255), isFilled: true);
            GUI.DrawRectangle(sb, neckRect, new Color(92, 102, 98, 220), isFilled: false);

            // Aro superior metálico.
            var rimRect = new Rectangle(_funnelRect.X, _funnelRect.Y, mouthW, Math.Max(3, Si(3.5f)));
            GUI.DrawRectangle(sb, rimRect, new Color(98, 108, 104, 255), isFilled: true);
            GUI.DrawRectangle(sb, new Rectangle(rimRect.X, rimRect.Y, rimRect.Width, 1), new Color(152, 164, 158, 220), isFilled: true);

            // Rótulo industrial estampado no bloco abaixo do funil.
            string fillLbl = T("rte.ui.eng_oil.filler_lbl", "OIL FILL");
            VanillaUiTheme.DrawCenteredText(
                sb,
                fillLbl,
                new Vector2(_funnelRect.Center.X, _funnelRect.Bottom + Si(8f)),
                VanillaUiTheme.TextDim,
                UiFontRole.Caption,
                Scale * 0.80f,
                _leftBayRect.Width - Si(10f));
        }

        private void DrawOilJug(SpriteBatch sb)
        {
            float jugAngle = _tiltNorm * 1.62f; // 0 rad em pé até ~93° despejando no funil
            float jugH = Math.Max(S(64f), _leftBayRect.Height * 0.44f);
            float jugW = jugH * (85f / 120f);

            if (_oilJugTex != null && !_oilJugTex.IsDisposed)
            {
                float scale = jugH / _oilJugTex.Height;
                Vector2 origin = new Vector2(_oilJugTex.Width * 0.62f, _oilJugTex.Height * 0.42f);
                // Sombra sutil atrás do galão.
                sb.Draw(_oilJugTex, _jugPivotPos + new Vector2(S(3f), S(4f)), null, Color.Black * 0.42f, jugAngle, origin, scale, SpriteEffects.None, 0f);
                sb.Draw(_oilJugTex, _jugPivotPos, null, Color.White, jugAngle, origin, scale, SpriteEffects.None, 0f);
                return;
            }

            // Fallback procedural caso o arquivo EngineOil.png não esteja presente.
            var fallbackRect = new Rectangle((int)(_jugPivotPos.X - jugW * 0.5f), (int)(_jugPivotPos.Y - jugH * 0.5f), (int)jugW, (int)jugH);
            GUI.DrawRectangle(sb, fallbackRect, new Color(34, 42, 66, 255), isFilled: true);
            GUI.DrawRectangle(sb, fallbackRect, OilBrightColor, isFilled: false);
        }

        private void DrawViscousOilStream(SpriteBatch sb, Vector2 spout, Vector2 target, float flow)
        {
            float thick = Math.Max(S(2.0f), S(2.0f + flow * 5.2f));
            int segs = 12;
            Vector2 prev = spout;
            float wave = MathF.Sin(_animTime * 18f) * S(0.8f);

            for (int i = 1; i <= segs; i++)
            {
                float t = i / (float)segs;
                // Curva parabólica natural de líquido viscoso sob gravidade.
                float x = MathHelper.Lerp(spout.X, target.X, MathF.Pow(t, 0.72f)) + wave * MathF.Sin(t * MathF.PI);
                float y = MathHelper.Lerp(spout.Y, target.Y, t * t * 0.65f + t * 0.35f);
                Vector2 cur = new Vector2(x, y);

                float segW = thick * (1.05f - t * 0.25f);
                GUI.DrawLine(sb, prev, cur, OilDarkColor * 0.95f, width: segW);
                GUI.DrawLine(sb, prev + new Vector2(-segW * 0.18f, 0f), cur + new Vector2(-segW * 0.18f, 0f), OilBrightColor * 0.85f, width: Math.Max(1f, segW * 0.36f));
                prev = cur;
            }

            if (_softDiscTex != null && !_softDiscTex.IsDisposed)
            {
                float splashDia = S(6f + flow * 7f);
                sb.Draw(_softDiscTex, target, null, OilBrightColor * 0.65f, 0f, new Vector2(32f, 32f), splashDia / 64f, SpriteEffects.None, 0f);
            }
        }

        private void DrawOilDrops(SpriteBatch sb)
        {
            if (_softDiscTex == null || _softDiscTex.IsDisposed) return;
            for (int i = 0; i < MaxDrops; i++)
            {
                if (!_drops[i].Active) continue;
                float t = 1f - (_drops[i].Age / _drops[i].Life);
                sb.Draw(_softDiscTex, _drops[i].Pos, null, OilBrightColor * (0.85f * t), 0f, new Vector2(32f, 32f), (_drops[i].Radius * 2f) / 64f, SpriteEffects.None, 0f);
            }
        }

        private void DrawControlAndSightGlassBay(SpriteBatch sb, Vector2 mousePos)
        {
            bool inZone = IsLevelInTargetZone();

            // 1. PowerButton padrão no topo superior direito.
            MinigameRenderHelpers.DrawPowerButtonModule(
                sb,
                _confirmModuleRect,
                _txtSealBtn,
                mousePos,
                Scale,
                indicatorLit: inZone,
                out _confirmHitRect,
                indicatorStyleName: "IndicatorLightGreen",
                enabled: !IsEndingTransition,
                alignRight: false,
                autoFitWidth: true);

            // 2. Divisor horizontal vanilla abaixo do PowerButton.
            MinigameRenderHelpers.DrawVanillaDivider(
                sb,
                new Rectangle(_rightBayRect.X + Si(4f), _hRightDivY, Math.Max(20, _rightBayRect.Width - Si(8f)), 2),
                vertical: false);

            // 3. Visor vertical de nível de óleo (TempMeterFrame vanilla + triângulos MIN/MAX).
            int levelPct = (int)MathF.Round(Math.Clamp(_oilLevel, 0f, 1f) * 100f);
            bool over = _oilLevel > _targetMax;
            Color lblCol = over
                ? VanillaUiTheme.CriticalRed
                : (inZone ? VanillaUiTheme.NominalGreen : VanillaUiTheme.TextNormal);
            string levelLbl = Tf("rte.ui.eng_oil.level_lbl", "OIL {0}%", levelPct);
            VanillaUiTheme.DrawCenteredText(
                sb,
                levelLbl,
                new Vector2(_sightGlassRect.Center.X, _sightGlassRect.Y - Si(7f)),
                lblCol,
                UiFontRole.Caption,
                Scale * 0.92f,
                _rightBayRect.Width);

            Texture2D? devicesTex = GetDevicesAtlasTexture();
            Rectangle inner = GetVerticalMeterInnerRect(_sightGlassRect, out int capH);

            if (devicesTex != null)
            {
                int midH = Math.Max(0, _sightGlassRect.Height - capH * 2);
                sb.Draw(devicesTex, new Rectangle(_sightGlassRect.X, _sightGlassRect.Y, _sightGlassRect.Width, capH), VanillaTempFrameTopSrc, Color.White);
                if (midH > 0)
                {
                    sb.Draw(devicesTex, new Rectangle(_sightGlassRect.X, _sightGlassRect.Y + capH, _sightGlassRect.Width, midH), VanillaTempFrameMidSrc, Color.White);
                }
                sb.Draw(devicesTex, new Rectangle(_sightGlassRect.X, _sightGlassRect.Bottom - capH, _sightGlassRect.Width, capH), VanillaTempFrameBotSrc, Color.White);
            }
            else
            {
                GUI.DrawRectangle(sb, _sightGlassRect, VanillaUiTheme.RecessSurface, isFilled: true);
                GUI.DrawRectangle(sb, _sightGlassRect, VanillaUiTheme.BorderSteel, isFilled: false);
            }

            float shownLevel = Math.Clamp(_oilLevel + _visualSlosh, 0f, 1f);
            int fillH = (int)MathF.Round(inner.Height * shownLevel);
            if (fillH > 0)
            {
                Color barCol = over ? OilOverBarColor : (inZone ? OilOkBarColor : OilDarkColor);
                var fillRect = new Rectangle(inner.X, inner.Bottom - fillH, inner.Width, fillH);
                if (devicesTex != null)
                {
                    sb.Draw(devicesTex, fillRect, VanillaTempBarSrc, barCol);
                }
                else
                {
                    GUI.DrawRectangle(sb, fillRect, barCol, isFilled: true);
                }
                // Menisco brilhante na superfície do óleo.
                GUI.DrawRectangle(sb, new Rectangle(fillRect.X, fillRect.Y, fillRect.Width, Math.Max(1, Si(1.5f))), OilBrightColor * 0.70f, isFilled: true);
            }

            // Triângulos nativos do Reator marcando a faixa ideal MIN–MAX.
            int yMax = inner.Bottom - (int)MathF.Round(inner.Height * _targetMax);
            int yMin = inner.Bottom - (int)MathF.Round(inner.Height * _targetMin);
            int bandH = Math.Max(6, yMin - yMax);
            int triW = Math.Clamp((int)MathF.Round(inner.Width * 0.41f), 5, Math.Max(5, inner.Width / 2 - 1));
            int triH = Math.Clamp((int)MathF.Round(triW * (25f / 21f)), 6, Math.Max(6, bandH - 1));
            triW = Math.Max(5, (int)MathF.Round(triH * (21f / 25f)));
            Color triTint = inZone ? Color.White : new Color(242, 242, 242, 245);

            if (devicesTex != null)
            {
                int leftEdge = inner.X - 1;
                int rightEdge = inner.Right + 1;
                sb.Draw(devicesTex, new Rectangle(leftEdge, yMax - triH / 2, triW, triH), VanillaRangeTriLeftSrc, triTint);
                sb.Draw(devicesTex, new Rectangle(rightEdge - triW, yMax - triH / 2, triW, triH), VanillaRangeTriRightSrc, triTint);
                sb.Draw(devicesTex, new Rectangle(leftEdge, yMin - triH / 2, triW, triH), VanillaRangeTriLeftSrc, triTint);
                sb.Draw(devicesTex, new Rectangle(rightEdge - triW, yMin - triH / 2, triW, triH), VanillaRangeTriRightSrc, triTint);
            }
            else
            {
                GUI.DrawRectangle(sb, new Rectangle(inner.X, yMax, inner.Width, 1), VanillaUiTheme.CriticalRed, isFilled: true);
                GUI.DrawRectangle(sb, new Rectangle(inner.X, yMin, inner.Width, 1), VanillaUiTheme.CriticalRed, isFilled: true);
            }
        }

        private Vector2 GetSpoutWorldPosition()
        {
            float jugH = Math.Max(S(64f), _leftBayRect.Height * 0.44f);
            float jugW = jugH * (85f / 120f);
            // Bocal do frasco EngineOil.png fica no canto superior direito (x=0.82, y=0.05) relativo ao pivô (0.62, 0.42).
            Vector2 localSpout = new Vector2((0.82f - 0.62f) * jugW, (0.05f - 0.42f) * jugH);
            float ang = _tiltNorm * 1.62f;
            float cos = MathF.Cos(ang);
            float sin = MathF.Sin(ang);
            return _jugPivotPos + new Vector2(localSpout.X * cos - localSpout.Y * sin, localSpout.X * sin + localSpout.Y * cos);
        }

        private void SpawnOilDrop(Vector2 origin)
        {
            for (int i = 0; i < MaxDrops; i++)
            {
                if (_drops[i].Active) continue;
                float spread = (float)(Rng.NextDouble() * 2.0 - 1.0) * S(8f);
                _drops[i] = new OilDrop
                {
                    Active = true,
                    Pos = origin + new Vector2(spread * 0.2f, 0f),
                    Vel = new Vector2(S(14f) + spread, S(24f + (float)Rng.NextDouble() * 20f)),
                    Radius = S(1.6f + (float)Rng.NextDouble() * 1.6f),
                    Age = 0f,
                    Life = 0.52f
                };
                return;
            }
        }

        private void UpdateDrops(float dt)
        {
            float grav = S(260f);
            float stopY = _funnelRect.Y + Si(6f);
            for (int i = 0; i < MaxDrops; i++)
            {
                if (!_drops[i].Active) continue;
                _drops[i].Age += dt;
                _drops[i].Vel.Y += grav * dt;
                _drops[i].Pos += _drops[i].Vel * dt;
                if (_drops[i].Age >= _drops[i].Life || _drops[i].Pos.Y >= stopY)
                {
                    _drops[i].Active = false;
                }
            }
        }

        private string GetTacticalHint(out Color color)
        {
            if (_faultReason == 2)
            {
                color = VanillaUiTheme.CriticalRed;
                return T("rte.ui.eng_oil.outcome_over", "OIL OVERFILLED");
            }
            if (_faultReason == 1)
            {
                color = VanillaUiTheme.CriticalRed;
                return T("rte.ui.eng_oil.outcome_low", "OIL LEVEL TOO LOW");
            }
            if (_oilLevel > _targetMax)
            {
                color = VanillaUiTheme.CriticalRed;
                return T("rte.ui.eng_oil.hint_over", "TOO MUCH OIL!");
            }
            if (IsLevelInTargetZone())
            {
                color = VanillaUiTheme.NominalGreen;
                return T("rte.ui.eng_oil.hint_ready", "LEVEL OK — PRESS SEAL");
            }
            if (_isPouring)
            {
                color = IsFineMode() ? VanillaUiTheme.CyanTelemetry : VanillaUiTheme.AmberAlert;
                return IsFineMode()
                    ? T("rte.ui.eng_oil.hint_fine", "FINE POUR (SHIFT)")
                    : T("rte.ui.eng_oil.hint_pouring", "POURING... (SHIFT: SLOW)");
            }
            color = VanillaUiTheme.TextDim;
            return T("rte.ui.eng_oil.hint_idle", "HOLD LMB / SPACE TO POUR");
        }

        private static Texture2D? GetDevicesAtlasTexture()
        {
            Sprite? s = MinigameRenderHelpers.GetStyleSprite("PowerButton")
                     ?? MinigameRenderHelpers.GetStyleSprite("IndicatorLightGreen");
            Texture2D? tex = s?.Texture;
            return (tex != null && !tex.IsDisposed && tex.Width >= 512 && tex.Height >= 800) ? tex : null;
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

        private static void EnsureTextures(GraphicsDevice gd)
        {
            if (!_oilJugLoadAttempted)
            {
                _oilJugLoadAttempted = true;
                try
                {
                    string modRoot = PluginEntry.GetModRootDirectory();
                    string path = Path.Combine(modRoot, OilSpriteRelPath);
                    if (File.Exists(path))
                    {
                        _oilJugTex = TextureLoader.FromFile(path, compress: false);
                    }
                }
                catch (Exception ex)
                {
                    ModLog.Warn($"EngineRefillOilMinigame: failed to load EngineOil.png: {ex.Message}");
                }
            }

            if (_discDevice == gd && _softDiscTex != null && !_softDiscTex.IsDisposed) return;
            if (_softDiscTex != null && !_softDiscTex.IsDisposed) _softDiscTex.Dispose();
            _discDevice = gd;

            const int sz = 64;
            var tex = new Texture2D(gd, sz, sz, false, SurfaceFormat.Color);
            var data = new Color[sz * sz];
            float c = (sz - 1) * 0.5f;
            for (int y = 0; y < sz; y++)
            {
                for (int x = 0; x < sz; x++)
                {
                    float dx = (x - c) / c;
                    float dy = (y - c) / c;
                    float d = MathF.Sqrt(dx * dx + dy * dy);
                    float a = Math.Clamp(1f - d * d, 0f, 1f);
                    data[y * sz + x] = new Color((byte)255, (byte)255, (byte)255, (byte)(a * a * 255f));
                }
            }
            tex.SetData(data);
            _softDiscTex = tex;
        }

        private void ComputeLayout(Rectangle canvasRect)
        {
            int rightW = Math.Max(VanillaUiTheme.PowerModuleWidth(Scale) + Si(10f), (int)MathF.Round(canvasRect.Width * 0.34f));
            int divGap = Si(6f);
            int leftW = Math.Max(110, canvasRect.Width - rightW - divGap);

            _leftBayRect = new Rectangle(canvasRect.X, canvasRect.Y, leftW, canvasRect.Height);
            _vDividerX = _leftBayRect.Right + divGap / 2 - 1;
            _rightBayRect = new Rectangle(_leftBayRect.Right + divGap, canvasRect.Y, rightW, canvasRect.Height);

            // Topo superior direito: PowerButton padrão.
            int modH = VanillaUiTheme.PowerModuleHeight(Scale);
            int modW = Math.Min(_rightBayRect.Width - Si(4f), Math.Max(VanillaUiTheme.PowerModuleWidth(Scale), _rightBayRect.Width - Si(6f)));
            _confirmModuleRect = new Rectangle(
                _rightBayRect.Center.X - modW / 2,
                _rightBayRect.Y + Si(4f),
                modW,
                modH);

            _hRightDivY = _confirmModuleRect.Bottom + Si(8f);

            // Abaixo do divisor direito: visor vertical de nível de óleo.
            int sgTop = _hRightDivY + Si(16f);
            int sgBottom = _rightBayRect.Bottom - Si(4f);
            int sgH = Math.Max(Si(56f), sgBottom - sgTop);
            int sgW = Math.Clamp(Si(26f), 20, Math.Max(20, _rightBayRect.Width / 2));
            _sightGlassRect = new Rectangle(_rightBayRect.Center.X - sgW / 2, sgTop, sgW, sgH);

            // Esquerda: funil na base direita + galão no quadrante superior esquerdo inclinando sobre o funil.
            int funnelW = Math.Max(Si(34f), (int)MathF.Round(_leftBayRect.Width * 0.24f));
            int funnelH = Math.Max(Si(22f), Si(26f));
            int funnelX = _leftBayRect.X + (int)MathF.Round(_leftBayRect.Width * 0.64f) - funnelW / 2;
            int funnelY = _leftBayRect.Bottom - Si(44f) - funnelH;
            _funnelRect = new Rectangle(funnelX, funnelY, funnelW, funnelH);

            _jugPivotPos = new Vector2(
                _leftBayRect.X + _leftBayRect.Width * 0.34f,
                _leftBayRect.Y + _leftBayRect.Height * 0.35f);
        }

        private void UpdateStatusReadout()
        {
            if (IsEndingTransition) return;
            int pct = (int)MathF.Round(Math.Clamp(_oilLevel, 0f, 1f) * 100f);
            int minPct = (int)MathF.Round(_targetMin * 100f);
            int maxPct = (int)MathF.Round(_targetMax * 100f);
            StatusReadout = Tf("rte.ui.eng_oil.status", "OIL: {0}% ({1}-{2}%)", pct, minPct, maxPct);
        }
    }
}
#endif
