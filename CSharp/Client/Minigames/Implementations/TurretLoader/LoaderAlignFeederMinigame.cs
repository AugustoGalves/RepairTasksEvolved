#if CLIENT
using System;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using RepairTasksEvolved.Client.UI;
using RepairTasksEvolved.Config;
using RepairTasksEvolved.Core;

namespace RepairTasksEvolved.Client.Minigames.Implementations.TurretLoader
{
    /// <summary>
    /// Minigame de Carregador de Armamento (1/2): Desobstrução, Cinta de Munição e Ciclo de Culatra.
    ///   1. EXTRAIR: puxar 3 cartuchos amassados/encravados para fora da calha na direção das setas.
    ///   2. CINTA: puxar a cinta metálica (projéteis verticais paralelos com elos) até a culatra e girar
    ///      a catraca serrilhada inferior para indexar os dentes da cinta no entalhe verde da culatra.
    ///   3. CICLAR: puxar a alavanca recartilhada superior contra a mola até o batente traseiro e apertar LIGAR.
    /// </summary>
    public sealed class LoaderAlignFeederMinigame : RepairMinigameBase
    {
        private struct JammedShell
        {
            public bool Extracted;
            public Vector2 BaseNorm;
            public Vector2 PullDir;
            public float Angle;
            public float PullProgress;
            public Vector2 FlyPos;
            public Vector2 FlyVel;
            public float FlyAlpha;
        }

        private const int JammedCount = 3;
        private const int MaxBeltRounds = 72;

        private readonly JammedShell[] _jammed = new JammedShell[JammedCount];
        private readonly Vector2[] _beltPts = new Vector2[MaxBeltRounds];
        private readonly float[] _beltRots = new float[MaxBeltRounds];

        private int _stage; // 0 = Extrair, 1 = Engatar cinta + indexar catraca, 2 = Ciclar alavanca, 3 = Pronto p/ LIGAR
        private int _draggedShellIdx = -1;
        private Vector2 _dragStartMouse;

        // Fase 2: cinta de munição + roda da catraca serrilhada.
        private float _beltSeatProgress;
        private float _beltPullTension;
        private int _lastBeltTickStep;
        private bool _draggingBelt;
        private float _pawlNorm;       // 0..1 posição angular da catraca (visivelmente micro-ajusta a posição da cinta!)
        private float _pawlTargetNorm; // 0.36..0.64
        private float _pawlTolerance;
        private bool _draggingPawl;
        private float _pawlLastMouseX;

        // Fase 3: alavanca recartilhada do ferrolho com mola espiral comprimindo.
        private float _boltPullNorm;
        private bool _draggingBolt;
        private bool _boltCycled;
        private bool _boltCockSoundPlayed;
        private int _boltSpringNotch;
        private float _chamberAdvance;

        private float _animTime;

        private Rectangle _leftBayRect;
        private Rectangle _rightBayRect;
        private Rectangle _chamberRect;
        private Rectangle _chuteInnerRect;
        private Rectangle _boltTrackRect;
        private Rectangle _boltHandleRect;
        private Rectangle _beltHeadRect;
        private Rectangle _pawlWheelRect;
        private Rectangle _confirmModuleRect;
        private Rectangle _confirmHitRect;
        private int _vDividerX;
        private int _hRightDivY;

        private string _txtPowerBtn = string.Empty;

        protected override void OnInitialize()
        {
            float skill = Context.EffectiveSkillFactor;
            float diff = Context.FinalDifficulty;

            _stage = 0;
            _draggedShellIdx = -1;
            _beltSeatProgress = 0f;
            _beltPullTension = 0f;
            _lastBeltTickStep = 0;
            _draggingBelt = false;
            _pawlTargetNorm = 0.36f + (float)Rng.NextDouble() * 0.28f;
            _pawlNorm = _pawlTargetNorm > 0.5f ? 0.14f : 0.86f;
            _pawlTolerance = Math.Clamp(
                ModBalanceConfig.Minigames.TurretLoader.BaseAlignTolerance * MathHelper.Lerp(0.84f, 1.24f, skill) / Math.Clamp(0.88f + diff * 0.25f, 0.85f, 1.30f),
                0.065f,
                0.125f);
            _draggingPawl = false;
            _boltPullNorm = 0f;
            _draggingBolt = false;
            _boltCycled = false;
            _boltCockSoundPlayed = false;
            _boltSpringNotch = 0;
            _chamberAdvance = 0f;
            _animTime = 0f;

            for (int i = 0; i < JammedCount; i++)
            {
                float nx = 0.24f + i * 0.25f + (float)(Rng.NextDouble() * 0.05 - 0.025);
                float ny = 0.52f + (float)(Rng.NextDouble() * 0.10 - 0.05);
                bool pullUp = ((i + Rng.Next(2)) & 1) == 0;
                float tilt = (float)(Rng.NextDouble() * 0.70 - 0.35) + (pullUp ? -0.40f : 0.40f);
                Vector2 dir = Vector2.Normalize(new Vector2((float)(Rng.NextDouble() * 0.36 - 0.18), pullUp ? -1f : 1f));

                _jammed[i] = new JammedShell
                {
                    Extracted = false,
                    BaseNorm = new Vector2(nx, ny),
                    PullDir = dir,
                    Angle = tilt,
                    PullProgress = 0f,
                    FlyAlpha = 0f
                };
            }

            _txtPowerBtn = T("rte.ui.ldr_feed.confirm", "POWER");
            UpdateStatusReadout();
        }

        internal static void DisposeStaticTextures() => LoaderFeederAtlas.DisposeStaticTextures();

        private int CountExtracted()
        {
            int c = 0;
            for (int i = 0; i < JammedCount; i++) if (_jammed[i].Extracted) c++;
            return c;
        }

        private bool IsPawlAligned() => MathF.Abs(_pawlNorm - _pawlTargetNorm) <= _pawlTolerance;

        public override void OnMouseDown(MinigameMouseButton button, Vector2 mousePos, Rectangle canvasRect)
        {
            base.OnMouseDown(button, mousePos, canvasRect);
            if (IsEndingTransition || button != MinigameMouseButton.Left) return;

            ComputeLayout(canvasRect);
            if (_confirmHitRect.Contains((int)mousePos.X, (int)mousePos.Y))
            {
                TryConfirmFeed();
                return;
            }

            if (_stage == 0)
            {
                for (int i = 0; i < JammedCount; i++)
                {
                    if (_jammed[i].Extracted) continue;
                    Vector2 p = GetJammedShellPos(i);
                    if (Vector2.Distance(mousePos, p) <= S(22f))
                    {
                        _draggedShellIdx = i;
                        _dragStartMouse = mousePos;
                        Context.Audio.PlayScrapeTick();
                        return;
                    }
                }
            }
            else if (_stage == 1)
            {
                if (_beltSeatProgress < 0.99f)
                {
                    Rectangle hit = _beltHeadRect;
                    hit.Inflate(Si(18f), Si(14f));
                    Rectangle chuteLeadHit = new Rectangle(
                        _chamberRect.X - Si(12f),
                        _chuteInnerRect.Y,
                        Math.Max(hit.Width, hit.Right - (_chamberRect.X - Si(12f))),
                        _chuteInnerRect.Height);
                    if (hit.Contains((int)mousePos.X, (int)mousePos.Y) || chuteLeadHit.Contains((int)mousePos.X, (int)mousePos.Y))
                    {
                        _draggingBelt = true;
                        Context.Audio.PlayWireSnap();
                        return;
                    }
                }
                else
                {
                    Rectangle hit = _pawlWheelRect;
                    hit.Inflate(Si(10f), Si(8f));
                    if (hit.Contains((int)mousePos.X, (int)mousePos.Y))
                    {
                        _draggingPawl = true;
                        _pawlLastMouseX = mousePos.X;
                        Context.Audio.PlayDialTick();
                        return;
                    }
                }
            }
            else if (_stage == 2)
            {
                Rectangle hit = _boltHandleRect;
                hit.Inflate(Si(10f), Si(10f));
                if (hit.Contains((int)mousePos.X, (int)mousePos.Y))
                {
                    _draggingBolt = true;
                    Context.Audio.PlayWireSnap();
                    return;
                }
            }
        }

        public override void OnMouseUp(MinigameMouseButton button, Vector2 mousePos, Rectangle canvasRect)
        {
            base.OnMouseUp(button, mousePos, canvasRect);
            if (button != MinigameMouseButton.Left) return;

            _draggedShellIdx = -1;
            _draggingBelt = false;
            if (_draggingPawl && _stage == 1 && _beltSeatProgress >= 0.99f && IsPawlAligned())
            {
                _pawlNorm = _pawlTargetNorm;
                _stage = 2;
                Context.Audio.PlayTorqueClick();
            }
            _draggingPawl = false;
            if (_draggingBolt && _stage == 2 && !_boltCycled && _boltPullNorm > 0.16f)
            {
                Context.Audio.PlayScrapeTick();
            }
            _draggingBolt = false;
        }

        public override void OnMouseScroll(int scrollDelta, Vector2 mousePos, Rectangle canvasRect)
        {
            if (IsEndingTransition || scrollDelta == 0) return;
            if (_stage == 1 && _beltSeatProgress >= 0.99f)
            {
                float step = IsFineMode() ? 0.025f : 0.06f;
                _pawlNorm = Math.Clamp(_pawlNorm + (scrollDelta > 0 ? step : -step), 0.04f, 0.96f);
                if (IsPawlAligned())
                {
                    _pawlNorm = _pawlTargetNorm;
                    _stage = 2;
                    Context.Audio.PlayTorqueClick();
                }
                else
                {
                    Context.Audio.PlayDialTick();
                }
            }
        }

        public override void OnKeyDown(Keys key)
        {
            if (IsEndingTransition) return;
            if (key == Keys.Enter)
            {
                TryConfirmFeed();
                return;
            }
            base.OnKeyDown(key);
        }

        private void TryConfirmFeed()
        {
            if (_stage >= 3)
            {
                Context.Audio.PlayDoorLatch();
                string okMsg = T("rte.ui.ldr_feed.outcome_ok", "FEEDER OPERATIONAL");
                OutcomeBannerText = okMsg;
                StatusReadout = okMsg;
                TriggerSuccessTransition(duration: 1.15f);
            }
            else
            {
                string failMsg = T("rte.ui.ldr_feed.outcome_jam", "AMMO FEED JAM");
                OutcomeBannerText = failMsg;
                StatusReadout = failMsg;
                TriggerFailureTransition(duration: 1.25f);
            }
        }

        public override void Update(float deltaTime, Rectangle canvasRect, Vector2 mousePos)
        {
            ComputeLayout(canvasRect);
            _animTime += deltaTime;

            for (int i = 0; i < JammedCount; i++)
            {
                if (_jammed[i].Extracted && _jammed[i].FlyAlpha > 0f)
                {
                    _jammed[i].FlyPos += _jammed[i].FlyVel * deltaTime;
                    _jammed[i].FlyVel.Y += S(220f) * deltaTime;
                    _jammed[i].Angle += 4.2f * deltaTime;
                    _jammed[i].FlyAlpha = Math.Max(0f, _jammed[i].FlyAlpha - deltaTime * 2.1f);
                }
            }

            if (IsEndingTransition)
            {
                if (ActiveTransitionOutcome == RepairSessionOutcome.Success)
                {
                    _chamberAdvance = Math.Min(1f, _chamberAdvance + deltaTime * 2.4f);
                }
                return;
            }

            bool mouseHeld = IsPrimaryMouseDown();

            if (_stage == 0)
            {
                if (_draggedShellIdx >= 0 && mouseHeld)
                {
                    ref JammedShell sh = ref _jammed[_draggedShellIdx];
                    float proj = Vector2.Dot(mousePos - _dragStartMouse, sh.PullDir);
                    sh.PullProgress = Math.Clamp(proj / Math.Max(S(24f), S(30f)), 0f, 1.05f);

                    if (sh.PullProgress >= 1.0f)
                    {
                        sh.Extracted = true;
                        sh.FlyPos = GetJammedShellPos(_draggedShellIdx);
                        sh.FlyVel = sh.PullDir * S(125f) + new Vector2(0f, -S(32f));
                        sh.FlyAlpha = 1f;
                        _draggedShellIdx = -1;
                        Context.Audio.PlayTorqueClick();

                        if (CountExtracted() >= JammedCount) _stage = 1;
                    }
                }
                else
                {
                    _draggedShellIdx = -1;
                    for (int i = 0; i < JammedCount; i++)
                    {
                        if (!_jammed[i].Extracted)
                        {
                            _jammed[i].PullProgress = Math.Max(0f, _jammed[i].PullProgress - deltaTime * 3.8f);
                        }
                    }
                }
            }
            else if (_stage == 1)
            {
                if (_draggingBelt && mouseHeld && _beltSeatProgress < 0.99f)
                {
                    float startX = _chuteInnerRect.X + S(18f);
                    float endX = _chuteInnerRect.Right - S(26f);
                    _beltSeatProgress = Math.Clamp((mousePos.X - startX) / Math.Max(20f, endX - startX), 0f, 1f);
                    _beltPullTension = MathHelper.Lerp(_beltPullTension, 1f, 1f - MathF.Exp(-10f * deltaTime));

                    int beltStep = (int)MathF.Floor(_beltSeatProgress * 8f);
                    if (beltStep != _lastBeltTickStep)
                    {
                        _lastBeltTickStep = beltStep;
                        Context.Audio.PlayDialTick();
                    }

                    if (_beltSeatProgress >= 0.95f)
                    {
                        _beltSeatProgress = 1f;
                        _draggingBelt = false;
                        Context.Audio.PlayTorqueClick();
                    }
                }
                else if (!_draggingBelt && _beltSeatProgress < 0.99f)
                {
                    _beltSeatProgress = Math.Max(0f, _beltSeatProgress - deltaTime * 1.4f);
                    _beltPullTension = MathHelper.Lerp(_beltPullTension, 0f, 1f - MathF.Exp(-5.5f * deltaTime));
                    _lastBeltTickStep = (int)MathF.Floor(_beltSeatProgress * 8f);
                }
                else if (_beltSeatProgress >= 0.99f)
                {
                    _beltPullTension = MathHelper.Lerp(_beltPullTension, 0f, 1f - MathF.Exp(-5.5f * deltaTime));
                    if (_draggingPawl && mouseHeld)
                    {
                        float dx = mousePos.X - _pawlLastMouseX;
                        _pawlLastMouseX = mousePos.X;
                        float sens = (IsFineMode() ? 0.0022f : 0.0058f) / Math.Max(0.75f, Scale);
                        _pawlNorm = Math.Clamp(_pawlNorm + dx * sens, 0.04f, 0.96f);
                    }
                    else
                    {
                        float nudge = GetJitter(0.24f).X * 0.0035f * deltaTime;
                        _pawlNorm = Math.Clamp(_pawlNorm + nudge, 0.04f, 0.96f);
                    }
                }
            }
            else if (_stage == 2)
            {
                _beltPullTension = MathHelper.Lerp(_beltPullTension, 0f, 1f - MathF.Exp(-5.5f * deltaTime));
                if (_draggingBolt && mouseHeld)
                {
                    float leftX = _boltTrackRect.X + S(12f);
                    float rightX = _boltTrackRect.Right - S(12f);
                    float target = Math.Clamp((mousePos.X - leftX) / Math.Max(20f, rightX - leftX), 0f, 1f);
                    _boltPullNorm = MathHelper.Lerp(_boltPullNorm, target, 1f - MathF.Exp(-8.5f * deltaTime));

                    // Efeito sonoro real de engatilhamento da culatra / mola ao tracionar a alavanca.
                    if (_boltPullNorm >= 0.14f && !_boltCockSoundPlayed)
                    {
                        _boltCockSoundPlayed = true;
                        Context.Audio.PlayBoltCock();
                    }

                    int notch = _boltPullNorm >= 0.72f ? 2 : (_boltPullNorm >= 0.42f ? 1 : 0);
                    if (notch > _boltSpringNotch)
                    {
                        _boltSpringNotch = notch;
                        Context.Audio.PlayDialTick();
                    }

                    if (_boltPullNorm >= 0.93f)
                    {
                        _boltPullNorm = 1f;
                        _boltCycled = true;
                        _draggingBolt = false;
                        _stage = 3;
                        Context.Audio.PlayBoltLock();
                    }
                }
                else
                {
                    _boltPullNorm = Math.Max(0f, _boltPullNorm - deltaTime * 2.8f);
                    if (_boltPullNorm < 0.08f)
                    {
                        _boltCockSoundPlayed = false;
                        _boltSpringNotch = 0;
                    }
                }
            }
            else if (_stage == 3)
            {
                _beltPullTension = MathHelper.Lerp(_beltPullTension, 0f, 1f - MathF.Exp(-5.5f * deltaTime));
                _boltPullNorm = Math.Max(0f, _boltPullNorm - deltaTime * 4.5f);
                _chamberAdvance = Math.Min(1f, _chamberAdvance + deltaTime * 2.4f);
            }

            UpdateStatusReadout();
        }

        public override void Draw(SpriteBatch sb, Rectangle canvasRect, Vector2 mousePos)
        {
            LoaderFeederAtlas.EnsureTextures(sb.GraphicsDevice);
            ComputeLayout(canvasRect);

            MinigameRenderHelpers.DrawVanillaDivider(
                sb,
                new Rectangle(_vDividerX, canvasRect.Y + Si(4f), 2, Math.Max(20, canvasRect.Height - Si(8f))),
                vertical: true);

            DrawBreechWorkspace(sb, mousePos);
            DrawRightControlBay(sb, mousePos);
        }

        private void DrawBreechWorkspace(SpriteBatch sb, Vector2 mousePos)
        {
            Texture2D? recTex = LoaderFeederAtlas.ReceiverTexture;
            Texture2D? sprTex = LoaderFeederAtlas.SpritesTexture;

            // 1. Carcaça usinada de culatra com calha rebaixada, trilhos e bloco da câmara à direita.
            if (recTex != null && !recTex.IsDisposed)
            {
                sb.Draw(recTex, _chamberRect, Color.White);
            }
            else
            {
                GUI.DrawRectangle(sb, _chamberRect, new Color(24, 28, 28, 245), isFilled: true);
            }

            // 2. Canal superior do ferrolho + mola de retorno comprimindo + alavanca recartilhada real.
            DrawChargingBoltAssembly(sb, sprTex, mousePos);

            // 3. Fase 1 — 3 Cartuchos 3D amassados/encravados na calha + setas de ejeção.
            if (sprTex != null && !sprTex.IsDisposed)
            {
                float shellH = Math.Max(S(38f), _chuteInnerRect.Height * 0.72f);
                float shellScale = shellH / LoaderFeederAtlas.SrcLiveShell.Height;

                for (int i = 0; i < JammedCount; i++)
                {
                    ref JammedShell sh = ref _jammed[i];
                    if (sh.Extracted)
                    {
                        if (sh.FlyAlpha > 0.02f)
                        {
                            sb.Draw(sprTex, sh.FlyPos, LoaderFeederAtlas.SrcJammedShell, Color.White * sh.FlyAlpha, sh.Angle, LoaderFeederAtlas.OrigShell, shellScale, SpriteEffects.None, 0f);
                        }
                        continue;
                    }

                    Vector2 pos = GetJammedShellPos(i);
                    bool hovered = _stage == 0 && Vector2.Distance(mousePos, pos) <= S(22f);
                    bool active = i == _draggedShellIdx;

                    // Seta de extração metálica/âmbar pulsando.
                    float pulse = 0.55f + 0.45f * MathF.Sin(_animTime * 5.5f + i);
                    Vector2 arrowStart = pos + sh.PullDir * S(10f);
                    Vector2 arrowEnd = pos + sh.PullDir * S(28f);
                    Color arrowCol = active ? VanillaUiTheme.CyanTelemetry : VanillaUiTheme.AmberAlert * pulse;
                    GUI.DrawLine(sb, arrowStart, arrowEnd, arrowCol, width: Math.Max(2f, S(2.2f)));
                    Vector2 perp = new Vector2(-sh.PullDir.Y, sh.PullDir.X);
                    GUI.DrawLine(sb, arrowEnd, arrowEnd - sh.PullDir * S(5f) + perp * S(4f), arrowCol, width: Math.Max(1.8f, S(2f)));
                    GUI.DrawLine(sb, arrowEnd, arrowEnd - sh.PullDir * S(5f) - perp * S(4f), arrowCol, width: Math.Max(1.8f, S(2f)));

                    sb.Draw(sprTex, pos + new Vector2(S(2f), S(3f)), LoaderFeederAtlas.SrcJammedShell, Color.Black * 0.52f, sh.Angle, LoaderFeederAtlas.OrigShell, shellScale, SpriteEffects.None, 0f);
                    Color tint = active || hovered ? new Color(255, 242, 214, 255) : Color.White;
                    sb.Draw(sprTex, pos, LoaderFeederAtlas.SrcJammedShell, tint, sh.Angle, LoaderFeederAtlas.OrigShell, shellScale, SpriteEffects.None, 0f);
                }

                // 4. Fase 2 & 3 — Cinta real horizontal com projéteis verticais paralelos + elos metálicos!
                if (_stage >= 1)
                {
                    DrawLinkedAmmoBelt(sb, sprTex, shellScale);
                }

                // 5. Catraca serrilhada inferior (em vez de quadrado genérico!) para indexação fina da cinta.
                DrawPawlIndexerWheel(sb, sprTex, mousePos);
            }

            // 6. Instrução tática única abaixo da carcaça.
            string hint = GetTacticalHint(out Color hintCol);
            VanillaUiTheme.DrawCenteredText(
                sb,
                hint,
                new Vector2(_leftBayRect.Center.X, _leftBayRect.Bottom - Si(6f)),
                hintCol,
                UiFontRole.Caption,
                Scale * 0.88f,
                _leftBayRect.Width);
        }

        private void DrawChargingBoltAssembly(SpriteBatch sb, Texture2D? sprTex, Vector2 mousePos)
        {
            // Rasgo escurecido do ferrolho.
            GUI.DrawRectangle(sb, _boltTrackRect, new Color(8, 11, 11, 255), isFilled: true);
            GUI.DrawRectangle(sb, new Rectangle(_boltTrackRect.X, _boltTrackRect.Y, _boltTrackRect.Width, 1), Color.Black, isFilled: true);
            GUI.DrawRectangle(sb, new Rectangle(_boltTrackRect.X, _boltTrackRect.Bottom - 1, _boltTrackRect.Width, 1), new Color(82, 92, 88, 180), isFilled: true);

            // Mola helicoidal de aço comprimindo entre a alavanca e o batente traseiro à direita!
            int springStart = _boltHandleRect.Right - Si(2f);
            int springEnd = _boltTrackRect.Right - Si(5f);
            if (springEnd > springStart + 4)
            {
                const int coils = 10;
                float halfH = _boltTrackRect.Height * 0.36f;
                Vector2 prev = new Vector2(springStart, _boltTrackRect.Center.Y);
                for (int i = 1; i <= coils; i++)
                {
                    float t = i / (float)coils;
                    float x = MathHelper.Lerp(springStart, springEnd, t);
                    float y = i == coils ? _boltTrackRect.Center.Y : _boltTrackRect.Center.Y + ((i & 1) == 0 ? -halfH : halfH);
                    Vector2 cur = new Vector2(x, y);
                    GUI.DrawLine(sb, prev, cur, new Color(118, 128, 126, 210), width: Math.Max(1.1f, S(1.3f)));
                    prev = cur;
                }
            }

            // Batente traseiro (marca verde quando ciclado, âmbar pulsando na Fase 3).
            int stopW = Math.Max(4, Si(5f));
            Color stopCol = _boltCycled
                ? VanillaUiTheme.NominalGreen
                : (_stage == 2 ? VanillaUiTheme.AmberAlert * (0.65f + 0.35f * MathF.Sin(_animTime * 6f)) : new Color(76, 84, 80, 210));
            GUI.DrawRectangle(sb, new Rectangle(_boltTrackRect.Right - stopW, _boltTrackRect.Y + 1, stopW, _boltTrackRect.Height - 2), stopCol, isFilled: true);

            // Alavanca recartilhada 3D.
            bool boltHover = _stage == 2 && _boltHandleRect.Contains((int)mousePos.X, (int)mousePos.Y);
            Color handleTint = _boltCycled
                ? new Color(152, 206, 168, 255)
                : (_draggingBolt || boltHover ? new Color(242, 214, 148, 255) : (_stage == 2 ? new Color(224, 198, 138, 255) : Color.White));
            if (sprTex != null && !sprTex.IsDisposed)
            {
                float hScale = _boltHandleRect.Height / 46f;
                sb.Draw(sprTex, _boltHandleRect.Center.ToVector2() + new Vector2(S(2f), S(2.5f)), LoaderFeederAtlas.SrcBoltHandle, Color.Black * 0.50f, 0f, LoaderFeederAtlas.Orig64, hScale, SpriteEffects.None, 0f);
                sb.Draw(sprTex, _boltHandleRect.Center.ToVector2(), LoaderFeederAtlas.SrcBoltHandle, handleTint, 0f, LoaderFeederAtlas.Orig64, hScale, SpriteEffects.None, 0f);
            }
        }

        private void DrawLinkedAmmoBelt(SpriteBatch sb, Texture2D sprTex, float shellScale)
        {
            // A cinta longa entra pela fenda esquerda da calha, sai para fora da janela do minigame
            // e se curva sob o próprio peso até a borda inferior da tela, mostrando o volume real de munição!
            float breechTargetX = _chuteInnerRect.Right - S(22f);
            float startHeadX = _chuteInnerRect.X + S(16f);
            float fineNudge = _beltSeatProgress >= 0.99f
                ? (_pawlNorm - _pawlTargetNorm) * S(18f)
                : 0f;
            float headX = MathHelper.Lerp(startHeadX, breechTargetX, _beltSeatProgress) + fineNudge;
            float beltY = _chuteInnerRect.Center.Y;
            float entryX = _chuteInnerRect.X + S(6f);

            // Seta-guia ciano enquanto o jogador ainda precisa arrastar a cinta até a culatra.
            if (_stage == 1 && _beltSeatProgress < 0.99f)
            {
                float pulse = 0.50f + 0.50f * MathF.Sin(_animTime * 6f);
                Vector2 g0 = new Vector2(headX + S(12f), beltY);
                Vector2 g1 = new Vector2(breechTargetX - S(4f), beltY);
                if (g1.X > g0.X + S(8f))
                {
                    GUI.DrawLine(sb, g0, g1, VanillaUiTheme.CyanTelemetry * pulse, width: Math.Max(2f, S(2.2f)));
                    GUI.DrawLine(sb, g1, g1 + new Vector2(-S(5f), -S(4f)), VanillaUiTheme.CyanTelemetry * pulse, width: Math.Max(2f, S(2f)));
                    GUI.DrawLine(sb, g1, g1 + new Vector2(-S(5f), S(4f)), VanillaUiTheme.CyanTelemetry * pulse, width: Math.Max(2f, S(2f)));
                }
            }

            // Marca de referência da garra da culatra (mostra exatamente onde o cartucho da ponta precisa encaixar!).
            bool pawlAligned = _stage >= 2 || (_beltSeatProgress >= 0.99f && IsPawlAligned());
            Color clawCol = pawlAligned ? VanillaUiTheme.NominalGreen : VanillaUiTheme.AmberAlert;
            GUI.DrawRectangle(sb, new Rectangle((int)breechTargetX - 1, _chuteInnerRect.Y + 2, 2, Si(5f)), clawCol * 0.85f, isFilled: true);
            GUI.DrawRectangle(sb, new Rectangle((int)breechTargetX - 1, _chuteInnerRect.Bottom - Si(7f), 2, Si(5f)), clawCol * 0.85f, isFilled: true);

            // Amostragem exata por comprimento de arco (0 alocações):
            // segmento reto dentro da calha + queda curva pesada sob gravidade até o rodapé da tela.
            float spacing = S(21f);
            float linkScale = (spacing * 1.18f) / 64f;
            float straightLen = Math.Max(0f, headX - entryX);

            int screenH = Math.Max(480, GameMain.GraphicsHeight);
            float leftSpace = Math.Max(0f, entryX);
            float downSpace = Math.Max(S(160f), screenH - beltY);
            float widthRatio = Math.Clamp(leftSpace / Math.Max(1f, downSpace), 0.15f, 1.15f);
            float bendRadius = Math.Clamp(leftSpace * 0.34f, S(68f), S(168f)) * (1f + _beltPullTension * 0.15f);
            float maxPhi = MathHelper.Lerp(1.48f, 1.10f, Math.Clamp((widthRatio - 0.18f) / 0.55f, 0f, 1f));
            float swayBase = (MathF.Sin(_animTime * 1.45f) * 0.030f + Math.Clamp(GetJitter(0.28f).X * 0.008f, -0.055f, 0.055f))
                * (1f - _beltPullTension * 0.65f);

            Vector2 curPos = new Vector2(entryX, beltY);
            float curU = 0f;
            float maxSubStep = Math.Max(2.5f, S(6f));
            int roundCount = 0;

            for (int r = 0; r < MaxBeltRounds; r++)
            {
                float dist = r * spacing;
                if (dist <= straightLen)
                {
                    _beltPts[r] = new Vector2(headX - dist, beltY);
                    _beltRots[r] = 0f;
                    roundCount = r + 1;
                }
                else
                {
                    float uTarget = dist - straightLen;
                    float phiEnd = 0f;
                    while (curU < uTarget - 0.001f)
                    {
                        float step = Math.Min(maxSubStep, uTarget - curU);
                        float uMid = curU + step * 0.5f;
                        float tMid = uMid / Math.Max(1f, bendRadius);
                        float phiMid = Math.Clamp(maxPhi * MathF.Tanh(tMid * 0.90f) + swayBase * Math.Clamp(tMid * 0.55f, 0f, 1.35f), 0f, MathF.PI * 0.495f);
                        curPos.X -= MathF.Cos(phiMid) * step;
                        curPos.Y += MathF.Sin(phiMid) * step;
                        curU += step;
                        phiEnd = phiMid;
                    }

                    _beltPts[r] = curPos;
                    _beltRots[r] = -phiEnd;
                    roundCount = r + 1;

                    if (curPos.Y > screenH + S(75f) || curPos.X < -S(75f)) break;
                }
            }

            // 1. Elos metálicos escuros da cinta seguindo fielmente a tangente da curva.
            for (int r = roundCount - 2; r >= 0; r--)
            {
                Vector2 pA = _beltPts[r];
                Vector2 pB = _beltPts[r + 1];
                Vector2 mid = (pA + pB) * 0.5f;
                float linkRot = MathF.Atan2(pA.Y - pB.Y, pA.X - pB.X);
                Vector2 downNormal = new Vector2(-MathF.Sin(linkRot), MathF.Cos(linkRot));
                Vector2 linkPos = mid + downNormal * S(3f);

                bool outside = mid.X < _chamberRect.X;
                float depthShade = outside ? Math.Clamp((mid.Y - beltY) / Math.Max(1f, downSpace), 0f, 1f) : 0f;
                Color linkTint = Color.Lerp(Color.White, new Color(184, 192, 196, 255), depthShade * 0.55f);
                Vector2 shadowOff = outside ? new Vector2(S(4f), S(6f)) : new Vector2(S(1.5f), S(2f));

                sb.Draw(sprTex, linkPos + shadowOff, LoaderFeederAtlas.SrcBeltLink, Color.Black * (outside ? 0.52f : 0.36f), linkRot, LoaderFeederAtlas.Orig64, linkScale, SpriteEffects.None, 0f);
                sb.Draw(sprTex, linkPos, LoaderFeederAtlas.SrcBeltLink, linkTint, linkRot, LoaderFeederAtlas.Orig64, linkScale, SpriteEffects.None, 0f);
            }

            // 2. Cartuchos 3D paralelos ao longo de toda a cinta (do rodapé da tela até a culatra).
            for (int r = roundCount - 1; r >= 0; r--)
            {
                Vector2 pos = _beltPts[r];
                float rot = _beltRots[r];
                if (r == 0)
                {
                    pos.Y -= _chamberAdvance * S(7f);
                }

                bool outside = pos.X < _chamberRect.X;
                bool isGrabHead = r == 0 && _stage == 1 && _beltSeatProgress < 0.99f;
                if (isGrabHead)
                {
                    sb.Draw(sprTex, pos, LoaderFeederAtlas.SrcSoftDisc, VanillaUiTheme.CyanTelemetry * 0.45f, 0f, LoaderFeederAtlas.Orig64, S(34f) / 64f, SpriteEffects.None, 0f);
                }

                float depthShade = outside ? Math.Clamp((pos.Y - beltY) / Math.Max(1f, downSpace), 0f, 1f) : 0f;
                Color shellTint = Color.Lerp(Color.White, new Color(192, 196, 200, 255), depthShade * 0.50f);
                Vector2 shadowOff = outside ? new Vector2(S(4.5f), S(6.5f)) : new Vector2(S(2f), S(2.5f));

                sb.Draw(sprTex, pos + shadowOff, LoaderFeederAtlas.SrcLiveShell, Color.Black * (outside ? 0.62f : 0.48f), rot, LoaderFeederAtlas.OrigShell, shellScale, SpriteEffects.None, 0f);
                sb.Draw(sprTex, pos, LoaderFeederAtlas.SrcLiveShell, shellTint, rot, LoaderFeederAtlas.OrigShell, shellScale, SpriteEffects.None, 0f);
            }

            // 3. Presilhas metálicas da fenda lateral de alimentação na borda esquerda da carcaça.
            int lipW = Math.Max(5, Si(7f));
            int lipH = Math.Max(4, Si(6f));
            var topLip = new Rectangle(_chamberRect.X - 1, _chuteInnerRect.Y - lipH / 2, lipW, lipH);
            var botLip = new Rectangle(_chamberRect.X - 1, _chuteInnerRect.Bottom - lipH / 2, lipW, lipH);
            Color lipMetal = new Color(72, 80, 78, 255);
            GUI.DrawRectangle(sb, topLip, lipMetal, isFilled: true);
            GUI.DrawRectangle(sb, topLip, Color.Black * 0.85f, isFilled: false);
            GUI.DrawRectangle(sb, botLip, lipMetal, isFilled: true);
            GUI.DrawRectangle(sb, botLip, Color.Black * 0.85f, isFilled: false);
        }

        private void DrawPawlIndexerWheel(SpriteBatch sb, Texture2D sprTex, Vector2 mousePos)
        {
            // Roda serrilhada de ajuste da catraca + escala vernier gravada na base da carcaça.
            bool activeStage = _stage == 1 && _beltSeatProgress >= 0.99f;
            bool done = _stage >= 2;
            bool hovered = activeStage && _pawlWheelRect.Contains((int)mousePos.X, (int)mousePos.Y);

            int scaleLeft = _chamberRect.X + Si(16f);
            int scaleRight = _pawlWheelRect.Left - Si(10f);
            int scaleY = _pawlWheelRect.Center.Y;
            int scaleW = Math.Max(40, scaleRight - scaleLeft);

            // Escala mecânica com entalhe alvo verde e agulha indicadora acompanhando a roda da catraca.
            var groove = new Rectangle(scaleLeft, scaleY - Si(3f), scaleW, Si(6f));
            GUI.DrawRectangle(sb, groove, new Color(10, 13, 13, 255), isFilled: true);
            int zL = scaleLeft + (int)MathF.Round((_pawlTargetNorm - _pawlTolerance) * scaleW);
            int zW = Math.Max(8, (int)MathF.Round(_pawlTolerance * 2f * scaleW));
            GUI.DrawRectangle(sb, new Rectangle(zL, groove.Y, zW, groove.Height), (done ? VanillaUiTheme.NominalGreen : VanillaUiTheme.NominalGreen * 0.60f), isFilled: true);
            GUI.DrawRectangle(sb, groove, VanillaUiTheme.BorderSteel, isFilled: false);

            int curX = scaleLeft + (int)MathF.Round(_pawlNorm * scaleW);
            Color needleCol = done || IsPawlAligned() ? VanillaUiTheme.NominalGreen : (activeStage ? VanillaUiTheme.AmberAlert : VanillaUiTheme.TextDim);
            GUI.DrawRectangle(sb, new Rectangle(curX - 1, groove.Y - Si(3f), 3, groove.Height + Si(6f)), needleCol, isFilled: true);

            // Roda serrilhada girando conforme o ajuste.
            float wheelAng = (_pawlNorm - 0.5f) * 3.8f;
            float wheelScale = _pawlWheelRect.Width / 56f;
            Color wheelTint = done
                ? new Color(148, 206, 162, 255)
                : (_draggingPawl || hovered ? new Color(245, 222, 162, 255) : (activeStage ? Color.White : new Color(128, 136, 134, 210)));

            sb.Draw(sprTex, _pawlWheelRect.Center.ToVector2() + new Vector2(S(1.5f), S(2f)), LoaderFeederAtlas.SrcPawlWheel, Color.Black * 0.50f, wheelAng, LoaderFeederAtlas.Orig64, wheelScale, SpriteEffects.None, 0f);
            sb.Draw(sprTex, _pawlWheelRect.Center.ToVector2(), LoaderFeederAtlas.SrcPawlWheel, wheelTint, wheelAng, LoaderFeederAtlas.Orig64, wheelScale, SpriteEffects.None, 0f);
        }

        private void DrawRightControlBay(SpriteBatch sb, Vector2 mousePos)
        {
            bool ready = _stage >= 3;

            MinigameRenderHelpers.DrawPowerButtonModule(
                sb,
                _confirmModuleRect,
                _txtPowerBtn,
                mousePos,
                Scale,
                indicatorLit: ready,
                out _confirmHitRect,
                indicatorStyleName: "IndicatorLightGreen",
                enabled: !IsEndingTransition,
                alignRight: false,
                autoFitWidth: true);

            MinigameRenderHelpers.DrawVanillaDivider(
                sb,
                new Rectangle(_rightBayRect.X + Si(4f), _hRightDivY, Math.Max(20, _rightBayRect.Width - Si(8f)), 2),
                vertical: false);

            int ledSz = Math.Max(8, Si(10f));
            int x = _rightBayRect.X + Si(6f);
            int y0 = _hRightDivY + Si(12f);
            int stepY = Si(15f);

            DrawStepLedRow(sb, x, y0, ledSz, _stage >= 1, _stage == 0, T("rte.ui.ldr_feed.step_1", "1. UNJAM"));
            DrawStepLedRow(sb, x, y0 + stepY, ledSz, _stage >= 2, _stage == 1, T("rte.ui.ldr_feed.step_2", "2. BELT"));
            DrawStepLedRow(sb, x, y0 + stepY * 2, ledSz, _stage >= 3, _stage == 2, T("rte.ui.ldr_feed.step_3", "3. CYCLE"));
        }

        private void DrawStepLedRow(SpriteBatch sb, int x, int centerY, int ledSz, bool done, bool current, string label)
        {
            var ledRect = new Rectangle(x, centerY - ledSz / 2, ledSz, ledSz);
            MinigameRenderHelpers.DrawStyleSpriteFit(
                sb,
                "IndicatorLightGreen",
                ledRect,
                done ? GUIComponent.ComponentState.Selected : GUIComponent.ComponentState.None);

            Color col = done
                ? VanillaUiTheme.NominalGreen
                : (current ? VanillaUiTheme.AmberAlert : VanillaUiTheme.TextDim);
            float maxW = Math.Max(30f, _rightBayRect.Width - ledSz - Si(12f));
            Vector2 sz = VanillaUiTheme.MeasureText(label, UiFontRole.Caption, Scale * 0.84f, maxW);
            VanillaUiTheme.DrawLeftText(sb, label, new Vector2(ledRect.Right + S(4f), centerY - sz.Y * 0.5f), col, UiFontRole.Caption, Scale * 0.84f, maxW);
        }

        private Vector2 GetJammedShellPos(int i)
        {
            ref JammedShell sh = ref _jammed[i];
            Vector2 basePos = new Vector2(
                _chamberRect.X + sh.BaseNorm.X * _chamberRect.Width,
                _chamberRect.Y + sh.BaseNorm.Y * _chamberRect.Height);
            return basePos + sh.PullDir * (sh.PullProgress * S(26f));
        }

        private string GetTacticalHint(out Color color)
        {
            if (_stage == 0)
            {
                color = VanillaUiTheme.AmberAlert;
                return T("rte.ui.ldr_feed.hint_extract", "PULL JAMMED SHELLS ALONG ARROWS");
            }
            if (_stage == 1)
            {
                color = VanillaUiTheme.CyanTelemetry;
                return _beltSeatProgress < 0.99f
                    ? T("rte.ui.ldr_feed.hint_belt", "DRAG NEW BELT INTO BREECH")
                    : T("rte.ui.ldr_feed.hint_pawl", "TURN PAWL WHEEL TO GREEN NOTCH");
            }
            if (_stage == 2)
            {
                color = VanillaUiTheme.AmberAlert;
                return T("rte.ui.ldr_feed.hint_bolt", "PULL CHARGING HANDLE TO REAR STOP");
            }
            color = VanillaUiTheme.NominalGreen;
            return T("rte.ui.ldr_feed.hint_ready", "BREECH CYCLED — PRESS POWER");
        }

        private void ComputeLayout(Rectangle canvasRect)
        {
            int rightW = Math.Max(VanillaUiTheme.PowerModuleWidth(Scale) + Si(10f), (int)MathF.Round(canvasRect.Width * 0.29f));
            int divGap = Si(6f);
            int leftW = Math.Max(140, canvasRect.Width - rightW - divGap);

            _leftBayRect = new Rectangle(canvasRect.X, canvasRect.Y, leftW, canvasRect.Height);
            _vDividerX = _leftBayRect.Right + divGap / 2 - 1;
            _rightBayRect = new Rectangle(_leftBayRect.Right + divGap, canvasRect.Y, rightW, canvasRect.Height);

            _chamberRect = new Rectangle(
                _leftBayRect.X + Si(3f),
                _leftBayRect.Y + Si(3f),
                Math.Max(110, _leftBayRect.Width - Si(6f)),
                Math.Max(90, _leftBayRect.Height - Si(20f)));

            // Calha interna sincronizada exatamente com BakeReceiverHousing (chuteTop=28%, chuteBot=77%).
            int chutePadX = Math.Max(6, (int)MathF.Round(_chamberRect.Width * (14f / LoaderFeederAtlas.ReceiverW)));
            int chuteTop = _chamberRect.Y + (int)MathF.Round(_chamberRect.Height * 0.28f);
            int chuteBot = _chamberRect.Y + (int)MathF.Round(_chamberRect.Height * 0.77f);
            _chuteInnerRect = new Rectangle(_chamberRect.X + chutePadX, chuteTop, Math.Max(40, _chamberRect.Width - chutePadX * 2), Math.Max(30, chuteBot - chuteTop));

            // Trilho superior da alavanca recartilhada do ferrolho.
            int trackH = Math.Max(Si(9f), 9);
            _boltTrackRect = new Rectangle(_chamberRect.X + Si(18f), _chamberRect.Y + Si(12f), Math.Max(60, _chamberRect.Width - Si(36f)), trackH);
            int handleSz = Math.Max(Si(18f), 16);
            int handleX = _boltTrackRect.X + (int)MathF.Round(_boltPullNorm * Math.Max(10, _boltTrackRect.Width - handleSz));
            _boltHandleRect = new Rectangle(handleX, _boltTrackRect.Center.Y - handleSz / 2, handleSz, handleSz);

            // Hitbox da ponta da cinta de munição.
            float headX = MathHelper.Lerp(_chuteInnerRect.X + S(16f), _chuteInnerRect.Right - S(22f), _beltSeatProgress);
            _beltHeadRect = new Rectangle((int)headX - Si(14f), _chuteInnerRect.Center.Y - Si(22f), Si(28f), Si(44f));

            // Roda serrilhada da catraca no canto inferior direito da carcaça.
            int wheelSz = Math.Max(Si(22f), 20);
            int lowerMidY = (chuteBot + _chamberRect.Bottom) / 2;
            _pawlWheelRect = new Rectangle(_chamberRect.Right - Si(16f) - wheelSz, lowerMidY - wheelSz / 2, wheelSz, wheelSz);

            int modH = VanillaUiTheme.PowerModuleHeight(Scale);
            int modW = Math.Min(_rightBayRect.Width - Si(4f), Math.Max(VanillaUiTheme.PowerModuleWidth(Scale), _rightBayRect.Width - Si(6f)));
            _confirmModuleRect = new Rectangle(_rightBayRect.Center.X - modW / 2, _rightBayRect.Y + Si(4f), modW, modH);
            _hRightDivY = _confirmModuleRect.Bottom + Si(8f);
        }

        private void UpdateStatusReadout()
        {
            if (IsEndingTransition) return;
            StatusReadout = _stage switch
            {
                0 => Tf("rte.ui.ldr_feed.st_unjam", "UNJAM: {0}/{1}", CountExtracted(), JammedCount),
                1 => _beltSeatProgress < 0.99f
                    ? T("rte.ui.ldr_feed.st_belt", "SEAT AMMO BELT")
                    : T("rte.ui.ldr_feed.st_pawl", "INDEX FEED PAWL"),
                2 => T("rte.ui.ldr_feed.st_bolt", "CYCLE CHARGING HANDLE"),
                _ => T("rte.ui.ldr_feed.st_ready", "BREECH READY")
            };
        }
    }
}
#endif
