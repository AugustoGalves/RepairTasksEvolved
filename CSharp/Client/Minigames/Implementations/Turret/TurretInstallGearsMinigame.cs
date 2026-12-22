#if CLIENT
using System;
using System.Collections.Generic;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using RepairTasksEvolved.Client.UI;
using RepairTasksEvolved.Config;
using RepairTasksEvolved.Core;

namespace RepairTasksEvolved.Client.Minigames.Implementations.Turret
{
    /// <summary>
    /// Minigame de Torretas Externas (EVA): Montagem de Caixa de Redução Ramificada.
    /// - Caixa de transmissão industrial com textura fundida/oleosa e 5 eixos vazios em formato de diamante:
    ///   * Ramo Superior (3 eixos intermediários): gira o canhão no MESMO sentido da motriz (HORÁRIO / CW).
    ///   * Ramo Inferior (2 eixos intermediários): inverte o sentido no canhão (ANTI-HORÁRIO / CCW).
    /// - O jogador precisa escolher o ramo certo para o sentido alvo do canhão E encaixar visualmente as
    ///   engrenagens corretas da bandeja (sem colisão e sem indicação numérica fácil!).
    /// </summary>
    public sealed class TurretInstallGearsMinigame : RepairMinigameBase
    {
        private struct ShaftNode
        {
            public bool IsFixed;
            public int FixedSizeIdx;
            public int InstalledGearId;
            public Vector2 NormPos;
            public Vector2 ScreenPos;
            public float Angle;
            public float AngularVel;
            public bool IsDriven;
            public bool IsJammed;
        }

        private struct LooseGear
        {
            public int SizeIdx;
            public int MountedShaftIdx;
            public Vector2 TrayPos;
        }

        private struct JamSpark
        {
            public bool Active;
            public Vector2 Pos;
            public Vector2 Vel;
            public float Age;
            public float Life;
        }

        // Índices dos 7 eixos: 0 = Motriz, 1..3 = Ramo Superior (U1, U2, U3 -> CW), 4..5 = Ramo Inferior (L1, L2 -> CCW), 6 = Canhão.
        private const int TotalShaftCount = 7;
        private const int DriveIdx = 0;
        private const int OutputIdx = 6;
        private const int LooseGearCount = ModBalanceConfig.Minigames.TurretGears.LooseGearCount;
        private const int MaxSparks = 24;

        private readonly ShaftNode[] _shafts = new ShaftNode[TotalShaftCount];
        private readonly LooseGear[] _gears = new LooseGear[LooseGearCount];
        private readonly JamSpark[] _sparks = new JamSpark[MaxSparks];
        private readonly Queue<int> _bfsQueue = new Queue<int>(TotalShaftCount);

        private int _draggedGearId = -1;
        private Vector2 _dragPos;
        private float _unitScale = 1f;
        private int _requiredOutDir = 1; // +1 = Horário (CW, ramo superior 3 eixos), -1 = Anti-horário (CCW, ramo inferior 2 eixos)
        private bool _hasCollision;
        private bool _outputDriven;
        private bool _outputDirMatches;
        private float _sparkTimer;

        private Rectangle _leftBayRect;
        private Rectangle _rightBayRect;
        private Rectangle _gearboxRect;
        private Rectangle _trayRect;
        private Rectangle _confirmModuleRect;
        private Rectangle _confirmHitRect;
        private int _vDividerX;
        private int _hRightDivY;

        private string _txtCoupleBtn = string.Empty;

        protected override void OnInitialize()
        {
            // Escolhe aleatoriamente o sentido exigido pelo canhão (+1 = CW via ramo superior, -1 = CCW via ramo inferior).
            _requiredOutDir = Rng.Next(2) == 0 ? 1 : -1;

            // 1. Monta geometria exata do ramo inferior (2 eixos: Drive -> L1 -> L2 -> Output) e do ramo superior (3 eixos: Drive -> U1 -> U2 -> U3 -> Output).
            int driveSize = Rng.Next(0, 2); // 8T ou 11T
            int outSize = Rng.Next(1, 3);   // 11T ou 14T
            int sL1 = Rng.Next(1, 4);       // 11T, 14T ou 17T
            int sL2 = Rng.Next(1, 4);       // 11T, 14T ou 17T
            if (sL1 == 3 && sL2 == 3) sL2 = 2;

            float rD = TurretGearAtlas.PitchRadiiUnits[driveSize];
            float rT = TurretGearAtlas.PitchRadiiUnits[outSize];
            float rL1 = TurretGearAtlas.PitchRadiiUnits[sL1];
            float rL2 = TurretGearAtlas.PitchRadiiUnits[sL2];

            Vector2 pDrive = Vector2.Zero;
            Vector2 pL1 = pDrive + new Vector2(MathF.Cos(0.56f), MathF.Sin(0.56f)) * (rD + rL1);
            Vector2 pL2 = pL1 + new Vector2(MathF.Cos(-0.04f), MathF.Sin(-0.04f)) * (rL1 + rL2);
            Vector2 pOut = pL2 + new Vector2(MathF.Cos(-0.52f), MathF.Sin(-0.52f)) * (rL2 + rT);

            // Ramo superior (3 eixos: U1, U2, U3) calculado por interseção exata de círculos para engrenamento perfeito!
            int sU1 = 0, sU2 = 1, sU3 = 0;
            Vector2 pU1 = Vector2.Zero, pU2 = Vector2.Zero, pU3 = Vector2.Zero;
            bool upperBuilt = false;

            for (int attempt = 0; attempt < 24 && !upperBuilt; attempt++)
            {
                int cand1 = Rng.Next(0, 3);
                int cand3 = Rng.Next(0, 3);
                float r1 = TurretGearAtlas.PitchRadiiUnits[cand1];
                float r3 = TurretGearAtlas.PitchRadiiUnits[cand3];

                Vector2 c1 = pDrive + new Vector2(MathF.Cos(-0.84f), MathF.Sin(-0.84f)) * (rD + r1);
                Vector2 c3 = pOut + new Vector2(-MathF.Cos(0.84f), -MathF.Sin(0.84f)) * (rT + r3);
                float gap = Vector2.Distance(c1, c3);

                // Tenta achar um tamanho de engrenagem central U2 que engrene exatamente em U1 e U3 acima do arco!
                for (int cand2 = 0; cand2 < TurretGearAtlas.GearSizeCount; cand2++)
                {
                    float r2 = TurretGearAtlas.PitchRadiiUnits[cand2];
                    float a = r1 + r2;
                    float b = r3 + r2;
                    if (gap <= MathF.Abs(a - b) + 3f || gap >= a + b - 3f) continue;

                    float xMid = (a * a - b * b + gap * gap) / (2f * gap);
                    float hSq = a * a - xMid * xMid;
                    if (hSq < 36f) continue;

                    Vector2 dir = (c3 - c1) / gap;
                    Vector2 perpUp = new Vector2(dir.Y, -dir.X);
                    if (perpUp.Y > 0f) perpUp = -perpUp;
                    Vector2 c2 = c1 + dir * xMid + perpUp * MathF.Sqrt(hSq);

                    // Garante folga segura entre ramo superior e ramo inferior.
                    if (Vector2.Distance(c1, pL1) > r1 + rL1 + 6f &&
                        Vector2.Distance(c3, pL2) > r3 + rL2 + 6f &&
                        Vector2.Distance(c2, pL1) > r2 + rL1 + 6f &&
                        Vector2.Distance(c2, pL2) > r2 + rL2 + 6f)
                    {
                        sU1 = cand1; sU2 = cand2; sU3 = cand3;
                        pU1 = c1; pU2 = c2; pU3 = c3;
                        upperBuilt = true;
                        break;
                    }
                }
            }

            if (!upperBuilt)
            {
                // Fallback determinístico garantidamente solucionável.
                sU1 = 1; sU2 = 1; sU3 = 1;
                float r1 = TurretGearAtlas.PitchRadiiUnits[1];
                pU1 = pDrive + new Vector2(MathF.Cos(-0.84f), MathF.Sin(-0.84f)) * (rD + r1);
                pU3 = pOut + new Vector2(-MathF.Cos(0.84f), -MathF.Sin(0.84f)) * (rT + r1);
                float gap = Math.Max(10f, Vector2.Distance(pU1, pU3));
                float a = r1 * 2f;
                float h = MathF.Sqrt(Math.Max(25f, a * a - (gap * 0.5f) * (gap * 0.5f)));
                Vector2 dir = (pU3 - pU1) / gap;
                Vector2 up = new Vector2(dir.Y, -dir.X);
                if (up.Y > 0f) up = -up;
                pU2 = (pU1 + pU3) * 0.5f + up * h;
            }

            Vector2[] positions = { pDrive, pU1, pU2, pU3, pL1, pL2, pOut };
            for (int i = 0; i < TotalShaftCount; i++)
            {
                bool isFixed = i == DriveIdx || i == OutputIdx;
                _shafts[i] = new ShaftNode
                {
                    IsFixed = isFixed,
                    FixedSizeIdx = i == DriveIdx ? driveSize : (i == OutputIdx ? outSize : -1),
                    InstalledGearId = -1,
                    NormPos = positions[i],
                    Angle = 0f,
                    AngularVel = 0f,
                    IsDriven = i == DriveIdx,
                    IsJammed = false
                };
            }

            // Bandeja com 6 engrenagens soltas: todas as do ramo correto + peças distratoras (incluindo do ramo errado!).
            int[] traySizes = new int[LooseGearCount];
            if (_requiredOutDir > 0)
            {
                traySizes[0] = sU1;
                traySizes[1] = sU2;
                traySizes[2] = sU3;
                traySizes[3] = sL1;
                traySizes[4] = sL2;
                traySizes[5] = (sU2 + 1 + Rng.Next(2)) % TurretGearAtlas.GearSizeCount;
            }
            else
            {
                traySizes[0] = sL1;
                traySizes[1] = sL2;
                traySizes[2] = sU1;
                traySizes[3] = sU2;
                traySizes[4] = sU3;
                traySizes[5] = (sL1 + 1 + Rng.Next(2)) % TurretGearAtlas.GearSizeCount;
            }

            for (int i = LooseGearCount - 1; i > 0; i--)
            {
                int j = Rng.Next(i + 1);
                (traySizes[i], traySizes[j]) = (traySizes[j], traySizes[i]);
            }
            for (int i = 0; i < LooseGearCount; i++)
            {
                _gears[i] = new LooseGear { SizeIdx = traySizes[i], MountedShaftIdx = -1 };
            }
            for (int i = 0; i < MaxSparks; i++) _sparks[i].Active = false;

            _draggedGearId = -1;
            _hasCollision = false;
            _outputDriven = false;
            _outputDirMatches = false;
            _sparkTimer = 0f;
            _txtCoupleBtn = T("rte.ui.tur_gear.confirm", "ENGAGE");

            RecomputeGearTrainState();
            UpdateStatusReadout();
        }

        private int GetShaftGearSize(int shaftIdx)
        {
            if (_shafts[shaftIdx].IsFixed) return _shafts[shaftIdx].FixedSizeIdx;
            int gid = _shafts[shaftIdx].InstalledGearId;
            return gid >= 0 ? _gears[gid].SizeIdx : -1;
        }

        private void RecomputeGearTrainState()
        {
            _hasCollision = false;
            _outputDriven = false;
            _outputDirMatches = false;

            for (int i = 0; i < TotalShaftCount; i++)
            {
                _shafts[i].IsJammed = false;
                _shafts[i].IsDriven = false;
                _shafts[i].AngularVel = 0f;
            }

            // 1. Verifica colisões físicas entre quaisquer duas engrenagens instaladas.
            for (int i = 0; i < TotalShaftCount; i++)
            {
                int sA = GetShaftGearSize(i);
                if (sA < 0) continue;
                float rA = TurretGearAtlas.PitchRadiiUnits[sA];

                for (int j = i + 1; j < TotalShaftCount; j++)
                {
                    int sB = GetShaftGearSize(j);
                    if (sB < 0) continue;
                    float rB = TurretGearAtlas.PitchRadiiUnits[sB];
                    float dist = Vector2.Distance(_shafts[i].NormPos, _shafts[j].NormPos);

                    if (rA + rB > dist + 1.8f)
                    {
                        _shafts[i].IsJammed = true;
                        _shafts[j].IsJammed = true;
                        _hasCollision = true;
                    }
                }
            }

            // 2. Propaga torque por BFS no grafo a partir da Motriz (0), detectando também conflito de sentido se os 2 ramos fecharem juntos!
            if (!_hasCollision)
            {
                _bfsQueue.Clear();
                _shafts[DriveIdx].IsDriven = true;
                _shafts[DriveIdx].AngularVel = 1.65f; // Motriz sempre gira no sentido horário (+1)
                _bfsQueue.Enqueue(DriveIdx);

                while (_bfsQueue.Count > 0 && !_hasCollision)
                {
                    int cur = _bfsQueue.Dequeue();
                    int sA = GetShaftGearSize(cur);
                    if (sA < 0) continue;
                    float rA = TurretGearAtlas.PitchRadiiUnits[sA];

                    for (int nxt = 0; nxt < TotalShaftCount; nxt++)
                    {
                        if (nxt == cur) continue;
                        int sB = GetShaftGearSize(nxt);
                        if (sB < 0) continue;
                        float rB = TurretGearAtlas.PitchRadiiUnits[sB];
                        float dist = Vector2.Distance(_shafts[cur].NormPos, _shafts[nxt].NormPos);

                        if (MathF.Abs((rA + rB) - dist) <= 1.9f)
                        {
                            float ratio = TurretGearAtlas.TeethCounts[sA] / (float)TurretGearAtlas.TeethCounts[sB];
                            float expectedVel = -_shafts[cur].AngularVel * ratio;

                            if (!_shafts[nxt].IsDriven)
                            {
                                _shafts[nxt].IsDriven = true;
                                _shafts[nxt].AngularVel = expectedVel;
                                _bfsQueue.Enqueue(nxt);
                            }
                            else if (MathF.Sign(_shafts[nxt].AngularVel) != MathF.Sign(expectedVel))
                            {
                                // Conflito de sentido de rotação (ramo superior + inferior fechados ao mesmo tempo = caixa travada!).
                                _shafts[cur].IsJammed = true;
                                _shafts[nxt].IsJammed = true;
                                _hasCollision = true;
                                break;
                            }
                        }
                    }
                }
            }

            if (_hasCollision)
            {
                for (int i = 0; i < TotalShaftCount; i++)
                {
                    _shafts[i].IsDriven = false;
                    _shafts[i].AngularVel = 0f;
                }
            }

            _outputDriven = !_hasCollision && _shafts[OutputIdx].IsDriven;
            _outputDirMatches = _outputDriven && MathF.Sign(_shafts[OutputIdx].AngularVel) == _requiredOutDir;
        }

        public override void OnMouseDown(MinigameMouseButton button, Vector2 mousePos, Rectangle canvasRect)
        {
            base.OnMouseDown(button, mousePos, canvasRect);
            if (IsEndingTransition || button != MinigameMouseButton.Left) return;

            ComputeLayout(canvasRect);
            if (_confirmHitRect.Contains((int)mousePos.X, (int)mousePos.Y))
            {
                TryEngageMechanism();
                return;
            }

            for (int i = 1; i < OutputIdx; i++)
            {
                int gid = _shafts[i].InstalledGearId;
                if (gid < 0) continue;
                float hitR = Math.Max(S(11f), TurretGearAtlas.PitchRadiiUnits[_gears[gid].SizeIdx] * _unitScale + S(2f));
                if (Vector2.Distance(mousePos, _shafts[i].ScreenPos) <= hitR)
                {
                    _shafts[i].InstalledGearId = -1;
                    _gears[gid].MountedShaftIdx = -1;
                    _draggedGearId = gid;
                    _dragPos = mousePos;
                    RecomputeGearTrainState();
                    Context.Audio.PlayWireSnap();
                    return;
                }
            }

            for (int i = 0; i < LooseGearCount; i++)
            {
                if (_gears[i].MountedShaftIdx >= 0) continue;
                if (Vector2.Distance(mousePos, _gears[i].TrayPos) <= S(16f))
                {
                    _draggedGearId = i;
                    _dragPos = mousePos;
                    Context.Audio.PlayWireSnap();
                    return;
                }
            }
        }

        public override void OnMouseUp(MinigameMouseButton button, Vector2 mousePos, Rectangle canvasRect)
        {
            base.OnMouseUp(button, mousePos, canvasRect);
            if (button != MinigameMouseButton.Left || _draggedGearId < 0) return;

            ComputeLayout(canvasRect);
            int bestShaft = -1;
            float bestDist = S(22f);

            for (int i = 1; i < OutputIdx; i++)
            {
                float d = Vector2.Distance(mousePos, _shafts[i].ScreenPos);
                if (d < bestDist)
                {
                    bestDist = d;
                    bestShaft = i;
                }
            }

            if (bestShaft >= 0)
            {
                int prevGid = _shafts[bestShaft].InstalledGearId;
                if (prevGid >= 0 && prevGid != _draggedGearId)
                {
                    _gears[prevGid].MountedShaftIdx = -1;
                }

                _shafts[bestShaft].InstalledGearId = _draggedGearId;
                _gears[_draggedGearId].MountedShaftIdx = bestShaft;
                RecomputeGearTrainState();

                if (_hasCollision) Context.Audio.PlayScrapeTick();
                else Context.Audio.PlayTorqueClick();
            }
            else
            {
                _gears[_draggedGearId].MountedShaftIdx = -1;
                RecomputeGearTrainState();
                Context.Audio.PlayDialTick();
            }

            _draggedGearId = -1;
            UpdateStatusReadout();
        }

        public override void OnKeyDown(Keys key)
        {
            if (IsEndingTransition) return;
            if (key == Keys.Enter)
            {
                TryEngageMechanism();
                return;
            }
            base.OnKeyDown(key);
        }

        private void TryEngageMechanism()
        {
            if (_outputDirMatches && !_hasCollision)
            {
                Context.Audio.PlayDoorLatch();
                string okMsg = T("rte.ui.tur_gear.outcome_ok", "GEARBOX COUPLED");
                OutcomeBannerText = okMsg;
                StatusReadout = okMsg;
                TriggerSuccessTransition(duration: 1.15f);
            }
            else
            {
                string failMsg = _hasCollision
                    ? T("rte.ui.tur_gear.outcome_jam", "GEARS JAMMED")
                    : (_outputDriven
                        ? T("rte.ui.tur_gear.outcome_dir", "WRONG SPIN DIRECTION")
                        : T("rte.ui.tur_gear.outcome_slip", "NO TORQUE TRANSFER"));
                OutcomeBannerText = failMsg;
                StatusReadout = failMsg;
                TriggerFailureTransition(duration: 1.25f);
            }
        }

        public override void Update(float deltaTime, Rectangle canvasRect, Vector2 mousePos)
        {
            ComputeLayout(canvasRect);

            if (_draggedGearId >= 0)
            {
                if (!IsPrimaryMouseDown())
                {
                    OnMouseUp(MinigameMouseButton.Left, mousePos, canvasRect);
                }
                else
                {
                    _dragPos = mousePos;
                }
            }

            float speedMul = (IsEndingTransition && ActiveTransitionOutcome == RepairSessionOutcome.Success) ? 2.4f : 1.0f;
            for (int i = 0; i < TotalShaftCount; i++)
            {
                if (_shafts[i].IsDriven && !_hasCollision)
                {
                    _shafts[i].Angle += _shafts[i].AngularVel * speedMul * deltaTime;
                }
            }

            // Emite faíscas metálicas quando há engrenagens colidindo/travadas.
            if (_hasCollision && !IsEndingTransition)
            {
                _sparkTimer -= deltaTime;
                if (_sparkTimer <= 0f)
                {
                    _sparkTimer = 0.08f;
                    for (int i = 0; i < TotalShaftCount; i++)
                    {
                        if (_shafts[i].IsJammed)
                        {
                            SpawnJamSpark(_shafts[i].ScreenPos);
                            break;
                        }
                    }
                }
            }

            UpdateSparks(deltaTime);
            UpdateStatusReadout();
        }

        public override void Draw(SpriteBatch sb, Rectangle canvasRect, Vector2 mousePos)
        {
            TurretGearAtlas.EnsureAtlas(sb.GraphicsDevice);
            ComputeLayout(canvasRect);

            MinigameRenderHelpers.DrawVanillaDivider(
                sb,
                new Rectangle(_vDividerX, canvasRect.Y + Si(4f), 2, Math.Max(20, canvasRect.Height - Si(8f))),
                vertical: true);

            DrawGearboxAndTrayBay(sb, mousePos);
            DrawRightControlBay(sb, mousePos);
        }

        private void DrawGearboxAndTrayBay(SpriteBatch sb, Vector2 mousePos)
        {
            Texture2D? atlas = TurretGearAtlas.AtlasTexture;
            Texture2D? boxTex = TurretGearAtlas.GearboxTexture;
            Texture2D? trayTex = TurretGearAtlas.TrayTexture;
            Texture2D? partsTex = TurretGearAtlas.PartsTexture;

            // 1. Carcaça de aço fundido oleosa de alta resolução (576×320).
            if (boxTex != null && !boxTex.IsDisposed)
            {
                sb.Draw(boxTex, _gearboxRect, Color.White);
            }
            else
            {
                GUI.DrawRectangle(sb, _gearboxRect, new Color(18, 22, 22, 242), isFilled: true);
            }

            if (_hasCollision)
            {
                GUI.DrawRectangle(sb, _gearboxRect, VanillaUiTheme.CriticalRed * 0.72f, isFilled: false);
            }

            // Canais fresados no fundo da carcaça ligando o ramo superior (CW) e inferior (CCW).
            DrawMachinedChannelGroove(sb, _shafts[0].ScreenPos, _shafts[1].ScreenPos);
            DrawMachinedChannelGroove(sb, _shafts[1].ScreenPos, _shafts[2].ScreenPos);
            DrawMachinedChannelGroove(sb, _shafts[2].ScreenPos, _shafts[3].ScreenPos);
            DrawMachinedChannelGroove(sb, _shafts[3].ScreenPos, _shafts[6].ScreenPos);
            DrawMachinedChannelGroove(sb, _shafts[0].ScreenPos, _shafts[4].ScreenPos);
            DrawMachinedChannelGroove(sb, _shafts[4].ScreenPos, _shafts[5].ScreenPos);
            DrawMachinedChannelGroove(sb, _shafts[5].ScreenPos, _shafts[6].ScreenPos);

            // 2. Desenha todos os 7 mancais, eixos 3D, engrenagens de alta resolução e porcas centrais.
            float bossScale = Math.Max(S(16f), 14f) / 64f;
            float shaftScale = Math.Max(S(14f), 12f) / 64f;
            float nutScale = Math.Max(S(13f), 11f) / 64f;

            for (int i = 0; i < TotalShaftCount; i++)
            {
                ref ShaftNode sh = ref _shafts[i];
                int sizeIdx = GetShaftGearSize(i);

                // Mancal circular rebaixado fundido na parede traseira da caixa.
                if (partsTex != null && !partsTex.IsDisposed)
                {
                    sb.Draw(partsTex, sh.ScreenPos, TurretGearAtlas.SrcBearingBoss, Color.White, 0f, TurretGearAtlas.PartOrigin, bossScale, SpriteEffects.None, 0f);
                }

                if (sizeIdx >= 0 && atlas != null && !atlas.IsDisposed)
                {
                    float drawScale = (TurretGearAtlas.PitchRadiiUnits[sizeIdx] * _unitScale) / TurretGearAtlas.TilePitchPx[sizeIdx];
                    bool hoveredInstalled = !sh.IsFixed && _draggedGearId < 0
                        && Vector2.Distance(mousePos, sh.ScreenPos) <= Math.Max(S(11f), TurretGearAtlas.PitchRadiiUnits[sizeIdx] * _unitScale);

                    Color tint = sh.IsJammed
                        ? new Color(235, 86, 76, 255)
                        : (i == DriveIdx
                            ? new Color(216, 178, 108, 255)
                            : (i == OutputIdx
                                ? (_outputDirMatches
                                    ? new Color(152, 214, 168, 255)
                                    : (_outputDriven ? new Color(224, 170, 78, 255) : new Color(150, 166, 162, 255)))
                                : (hoveredInstalled
                                    ? new Color(236, 244, 240, 255)
                                    : (sh.IsDriven ? new Color(196, 212, 206, 255) : new Color(162, 170, 168, 255)))));

                    sb.Draw(atlas, sh.ScreenPos + new Vector2(S(2.5f), S(3.5f)), TurretGearAtlas.GetSourceRect(sizeIdx), Color.Black * 0.56f, sh.Angle, TurretGearAtlas.TileOrigin, drawScale, SpriteEffects.None, 0f);
                    sb.Draw(atlas, sh.ScreenPos, TurretGearAtlas.GetSourceRect(sizeIdx), tint, sh.Angle, TurretGearAtlas.TileOrigin, drawScale, SpriteEffects.None, 0f);

                    // Porca sextavada de travamento girando junto com o cubo da engrenagem.
                    if (partsTex != null && !partsTex.IsDisposed)
                    {
                        sb.Draw(partsTex, sh.ScreenPos + new Vector2(S(1f), S(1.5f)), TurretGearAtlas.SrcShaftLockNut, Color.Black * 0.45f, sh.Angle, TurretGearAtlas.PartOrigin, nutScale, SpriteEffects.None, 0f);
                        sb.Draw(partsTex, sh.ScreenPos, TurretGearAtlas.SrcShaftLockNut, Color.White, sh.Angle, TurretGearAtlas.PartOrigin, nutScale, SpriteEffects.None, 0f);
                    }
                }
                else if (partsTex != null && !partsTex.IsDisposed)
                {
                    // Eixo vazio 3D torneado com bucha de bronze e chaveta superior.
                    bool highlightEmpty = !sh.IsFixed && _draggedGearId >= 0 && Vector2.Distance(_dragPos, sh.ScreenPos) <= S(22f);
                    if (highlightEmpty)
                    {
                        sb.Draw(partsTex, sh.ScreenPos, TurretGearAtlas.SrcSoftHalo, VanillaUiTheme.CyanTelemetry * 0.55f, 0f, TurretGearAtlas.PartOrigin, S(28f) / 64f, SpriteEffects.None, 0f);
                    }

                    Color shaftTint = highlightEmpty ? new Color(186, 246, 255, 255) : Color.White;
                    sb.Draw(partsTex, sh.ScreenPos + new Vector2(S(1.5f), S(2f)), TurretGearAtlas.SrcEmptyShaft, Color.Black * 0.50f, 0f, TurretGearAtlas.PartOrigin, shaftScale, SpriteEffects.None, 0f);
                    sb.Draw(partsTex, sh.ScreenPos, TurretGearAtlas.SrcEmptyShaft, shaftTint, 0f, TurretGearAtlas.PartOrigin, shaftScale, SpriteEffects.None, 0f);
                }
            }

            // Arco sutil na MOTRIZ mostrando rotação fixa no sentido horário (CW ↻).
            DrawRotationDirectionArc(
                sb,
                _shafts[DriveIdx].ScreenPos,
                TurretGearAtlas.PitchRadiiUnits[_shafts[DriveIdx].FixedSizeIdx] * _unitScale + S(5.5f),
                dirSign: 1,
                new Color(214, 178, 108, 195),
                leftSide: true);

            // Arco de sentido alvo desenhado junto à engrenagem do CANHÃO (CW ↻ ou CCW ↺).
            DrawRotationDirectionArc(
                sb,
                _shafts[OutputIdx].ScreenPos,
                TurretGearAtlas.PitchRadiiUnits[_shafts[OutputIdx].FixedSizeIdx] * _unitScale + S(6f),
                _requiredOutDir,
                _outputDirMatches ? VanillaUiTheme.NominalGreen : VanillaUiTheme.AmberAlert,
                leftSide: false);

            // Faíscas de colisão.
            DrawSparks(sb);

            // Rótulos MOTRIZ e CANHÃO alinhados na faixa superior da carcaça.
            VanillaUiTheme.DrawLeftText(sb, T("rte.ui.tur_gear.drive_lbl", "DRIVE"), new Vector2(_gearboxRect.X + S(8f), _gearboxRect.Y + S(5f)), new Color(216, 182, 114, 240), UiFontRole.Caption, Scale * 0.78f, _gearboxRect.Width * 0.40f);
            string dirBadge = _requiredOutDir > 0
                ? T("rte.ui.tur_gear.dir_cw", "CW ↻")
                : T("rte.ui.tur_gear.dir_ccw", "CCW ↺");
            VanillaUiTheme.DrawRightText(
                sb,
                $"{T("rte.ui.tur_gear.out_lbl", "TURRET")} ({dirBadge})",
                new Vector2(_gearboxRect.Right - S(8f), _gearboxRect.Y + S(5f)),
                _outputDirMatches ? VanillaUiTheme.NominalGreen : VanillaUiTheme.AmberAlert,
                UiFontRole.Caption,
                Scale * 0.78f,
                _gearboxRect.Width * 0.54f);

            // 3. Bandeja inferior industrial de alta resolução com 6 compartimentos emborrachados.
            if (trayTex != null && !trayTex.IsDisposed)
            {
                sb.Draw(trayTex, _trayRect, Color.White);
            }
            else
            {
                GUI.DrawRectangle(sb, _trayRect, new Color(20, 24, 24, 240), isFilled: true);
                GUI.DrawRectangle(sb, _trayRect, VanillaUiTheme.BorderSteel, isFilled: false);
            }

            float slotW = _trayRect.Width / (float)LooseGearCount;
            for (int i = 0; i < LooseGearCount; i++)
            {
                if (_gears[i].MountedShaftIdx >= 0 || i == _draggedGearId) continue;
                int sizeIdx = _gears[i].SizeIdx;
                bool hovered = _draggedGearId < 0 && Vector2.Distance(mousePos, _gears[i].TrayPos) <= S(16f);

                if (atlas != null && !atlas.IsDisposed)
                {
                    float maxTrayR = Math.Min(_trayRect.Height * 0.36f, slotW * 0.39f);
                    float propR = maxTrayR * (TurretGearAtlas.PitchRadiiUnits[sizeIdx] / TurretGearAtlas.PitchRadiiUnits[TurretGearAtlas.GearSizeCount - 1]);
                    float drawScale = Math.Max(S(6.5f), propR) / TurretGearAtlas.TilePitchPx[sizeIdx];

                    if (hovered && partsTex != null && !partsTex.IsDisposed)
                    {
                        sb.Draw(partsTex, _gears[i].TrayPos, TurretGearAtlas.SrcSoftHalo, VanillaUiTheme.CyanTelemetry * 0.30f, 0f, TurretGearAtlas.PartOrigin, (propR * 2.5f) / 64f, SpriteEffects.None, 0f);
                    }

                    Color tint = hovered ? Color.White : new Color(188, 196, 192, 248);
                    sb.Draw(atlas, _gears[i].TrayPos + new Vector2(S(2f), S(2.5f)), TurretGearAtlas.GetSourceRect(sizeIdx), Color.Black * 0.56f, 0f, TurretGearAtlas.TileOrigin, drawScale, SpriteEffects.None, 0f);
                    sb.Draw(atlas, _gears[i].TrayPos, TurretGearAtlas.GetSourceRect(sizeIdx), tint, 0f, TurretGearAtlas.TileOrigin, drawScale, SpriteEffects.None, 0f);
                }
            }

            // 4. Engrenagem sendo arrastada em escala 1:1 com a caixa de redução!
            if (_draggedGearId >= 0 && atlas != null && !atlas.IsDisposed)
            {
                int sizeIdx = _gears[_draggedGearId].SizeIdx;
                float drawScale = (TurretGearAtlas.PitchRadiiUnits[sizeIdx] * _unitScale) / TurretGearAtlas.TilePitchPx[sizeIdx];
                sb.Draw(atlas, _dragPos + new Vector2(S(4f), S(5.5f)), TurretGearAtlas.GetSourceRect(sizeIdx), Color.Black * 0.58f, 0f, TurretGearAtlas.TileOrigin, drawScale, SpriteEffects.None, 0f);
                sb.Draw(atlas, _dragPos, TurretGearAtlas.GetSourceRect(sizeIdx), new Color(246, 250, 248, 246), 0f, TurretGearAtlas.TileOrigin, drawScale, SpriteEffects.None, 0f);
            }

            // 5. Dica tática na base da baia esquerda.
            string hint = _hasCollision
                ? T("rte.ui.tur_gear.hint_jam", "COLLISION OR LOCKED LOOP!")
                : (_outputDirMatches
                    ? T("rte.ui.tur_gear.hint_ready", "DRIVE COUPLED — PRESS ENGAGE")
                    : (_outputDriven
                        ? T("rte.ui.tur_gear.hint_wrong_dir", "WRONG SPIN DIRECTION — TRY OTHER PATH")
                        : T("rte.ui.tur_gear.hint_drag", "MATCH SIZES & SPIN DIRECTION")));
            Color hintCol = _hasCollision
                ? VanillaUiTheme.CriticalRed
                : (_outputDirMatches ? VanillaUiTheme.NominalGreen : (_outputDriven ? VanillaUiTheme.AmberAlert : VanillaUiTheme.TextDim));

            VanillaUiTheme.DrawCenteredText(
                sb,
                hint,
                new Vector2(_leftBayRect.Center.X, _leftBayRect.Bottom - Si(6f)),
                hintCol,
                UiFontRole.Caption,
                Scale * 0.86f,
                _leftBayRect.Width);
        }

        private void DrawMachinedChannelGroove(SpriteBatch sb, Vector2 a, Vector2 b)
        {
            float w = Math.Max(2.2f, S(2.8f));
            GUI.DrawLine(sb, a + new Vector2(0f, S(1.0f)), b + new Vector2(0f, S(1.0f)), new Color(78, 90, 86, 65), width: w * 0.8f);
            GUI.DrawLine(sb, a, b, new Color(12, 16, 16, 175), width: w);
        }

        private void DrawRotationDirectionArc(SpriteBatch sb, Vector2 center, float radius, int dirSign, Color color, bool leftSide)
        {
            float baseCenter = leftSide ? MathF.PI : 0f;
            float halfSpan = leftSide ? 0.72f : 0.86f;
            float startAng = baseCenter - halfSpan;
            float endAng = baseCenter + halfSpan;
            const int segs = 18;
            float lineW = Math.Max(1.8f, S(2.0f));

            Vector2 prev = center + new Vector2(MathF.Cos(startAng), MathF.Sin(startAng)) * radius;
            for (int i = 1; i <= segs; i++)
            {
                float a = MathHelper.Lerp(startAng, endAng, i / (float)segs);
                Vector2 cur = center + new Vector2(MathF.Cos(a), MathF.Sin(a)) * radius;
                GUI.DrawLine(sb, prev + new Vector2(1f, 1f), cur + new Vector2(1f, 1f), Color.Black * 0.45f, width: lineW + 0.6f);
                GUI.DrawLine(sb, prev, cur, color * 0.90f, width: lineW);
                prev = cur;
            }

            float tipAng = dirSign > 0 ? endAng : startAng;
            Vector2 tipPos = center + new Vector2(MathF.Cos(tipAng), MathF.Sin(tipAng)) * radius;
            Vector2 tangent = new Vector2(-MathF.Sin(tipAng), MathF.Cos(tipAng)) * dirSign;
            Vector2 radial = new Vector2(MathF.Cos(tipAng), MathF.Sin(tipAng));
            GUI.DrawLine(sb, tipPos, tipPos - tangent * S(5f) + radial * S(3.2f), color, width: lineW);
            GUI.DrawLine(sb, tipPos, tipPos - tangent * S(5f) - radial * S(3.2f), color, width: lineW);
        }

        private void DrawRightControlBay(SpriteBatch sb, Vector2 mousePos)
        {
            bool ready = _outputDirMatches && !_hasCollision;

            MinigameRenderHelpers.DrawPowerButtonModule(
                sb,
                _confirmModuleRect,
                _txtCoupleBtn,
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

            string targetLbl = T("rte.ui.tur_gear.target_dir_lbl", "TARGET");
            string dirStr = _requiredOutDir > 0
                ? T("rte.ui.tur_gear.dir_cw", "CW ↻")
                : T("rte.ui.tur_gear.dir_ccw", "CCW ↺");
            VanillaUiTheme.DrawCenteredText(sb, targetLbl, new Vector2(_rightBayRect.Center.X, _hRightDivY + Si(11f)), VanillaUiTheme.TextDim, UiFontRole.Caption, Scale * 0.84f, _rightBayRect.Width);
            VanillaUiTheme.DrawCenteredText(sb, dirStr, new Vector2(_rightBayRect.Center.X, _hRightDivY + Si(24f)), ready ? VanillaUiTheme.NominalGreen : VanillaUiTheme.AmberAlert, UiFontRole.Body, Scale * 0.96f, _rightBayRect.Width);

            string torqueLbl = _hasCollision
                ? T("rte.ui.tur_gear.state_jam", "JAMMED")
                : (_outputDirMatches
                    ? T("rte.ui.tur_gear.state_ok", "TORQUE OK")
                    : (_outputDriven ? T("rte.ui.tur_gear.state_rev", "REVERSED") : T("rte.ui.tur_gear.state_open", "NO DRIVE")));
            Color torqueCol = _hasCollision
                ? VanillaUiTheme.CriticalRed
                : (_outputDirMatches ? VanillaUiTheme.NominalGreen : VanillaUiTheme.AmberAlert);
            VanillaUiTheme.DrawCenteredText(sb, torqueLbl, new Vector2(_rightBayRect.Center.X, _hRightDivY + Si(42f)), torqueCol, UiFontRole.Caption, Scale * 0.84f, _rightBayRect.Width);
        }

        private void SpawnJamSpark(Vector2 origin)
        {
            for (int i = 0; i < MaxSparks; i++)
            {
                if (_sparks[i].Active) continue;
                float ang = (float)(Rng.NextDouble() * MathHelper.TwoPi);
                float spd = S(35f + (float)Rng.NextDouble() * 65f);
                _sparks[i] = new JamSpark
                {
                    Active = true,
                    Pos = origin,
                    Vel = new Vector2(MathF.Cos(ang) * spd, MathF.Sin(ang) * spd),
                    Age = 0f,
                    Life = 0.22f + (float)Rng.NextDouble() * 0.16f
                };
                return;
            }
        }

        private void UpdateSparks(float dt)
        {
            for (int i = 0; i < MaxSparks; i++)
            {
                if (!_sparks[i].Active) continue;
                _sparks[i].Age += dt;
                if (_sparks[i].Age >= _sparks[i].Life) { _sparks[i].Active = false; continue; }
                _sparks[i].Vel.Y += S(180f) * dt;
                _sparks[i].Pos += _sparks[i].Vel * dt;
            }
        }

        private void DrawSparks(SpriteBatch sb)
        {
            for (int i = 0; i < MaxSparks; i++)
            {
                if (!_sparks[i].Active) continue;
                float t = 1f - (_sparks[i].Age / _sparks[i].Life);
                Color col = Color.Lerp(new Color(255, 108, 32, 255), new Color(255, 240, 172, 255), t) * t;
                int sz = Math.Max(2, Si(2.5f));
                GUI.DrawRectangle(sb, new Rectangle((int)_sparks[i].Pos.X - sz / 2, (int)_sparks[i].Pos.Y - sz / 2, sz, sz), col, isFilled: true);
            }
        }

        private void ComputeLayout(Rectangle canvasRect)
        {
            int rightW = Math.Max(VanillaUiTheme.PowerModuleWidth(Scale) + Si(10f), (int)MathF.Round(canvasRect.Width * 0.28f));
            int divGap = Si(6f);
            int leftW = Math.Max(140, canvasRect.Width - rightW - divGap);

            _leftBayRect = new Rectangle(canvasRect.X, canvasRect.Y, leftW, canvasRect.Height);
            _vDividerX = _leftBayRect.Right + divGap / 2 - 1;
            _rightBayRect = new Rectangle(_leftBayRect.Right + divGap, canvasRect.Y, rightW, canvasRect.Height);

            int hintMargin = Si(14f);
            int trayH = Math.Max(Si(38f), (int)MathF.Round(_leftBayRect.Height * 0.23f));
            int boxH = Math.Max(Si(86f), _leftBayRect.Height - trayH - hintMargin - Si(6f));

            _gearboxRect = new Rectangle(_leftBayRect.X + Si(2f), _leftBayRect.Y + Si(2f), Math.Max(100, _leftBayRect.Width - Si(4f)), boxH);
            _trayRect = new Rectangle(_gearboxRect.X, _gearboxRect.Bottom + Si(4f), _gearboxRect.Width, trayH);

            float minX = float.MaxValue, maxX = float.MinValue, minY = float.MaxValue, maxY = float.MinValue;
            for (int i = 0; i < TotalShaftCount; i++)
            {
                float padR = i == DriveIdx || i == OutputIdx
                    ? TurretGearAtlas.PitchRadiiUnits[_shafts[i].FixedSizeIdx] + 10f
                    : 40f;
                Vector2 p = _shafts[i].NormPos;
                if (p.X - padR < minX) minX = p.X - padR;
                if (p.X + padR > maxX) maxX = p.X + padR;
                if (p.Y - padR < minY) minY = p.Y - padR;
                if (p.Y + padR > maxY) maxY = p.Y + padR;
            }

            float spanX = Math.Max(20f, maxX - minX);
            float spanY = Math.Max(20f, maxY - minY);
            float availW = Math.Max(40f, _gearboxRect.Width - Si(22f));
            float availH = Math.Max(40f, _gearboxRect.Height - Si(32f));
            _unitScale = Math.Min(availW / spanX, availH / spanY);

            Vector2 normCenter = new Vector2((minX + maxX) * 0.5f, (minY + maxY) * 0.5f);
            Vector2 boxCenter = new Vector2(_gearboxRect.Center.X, _gearboxRect.Center.Y + Si(6f));
            for (int i = 0; i < TotalShaftCount; i++)
            {
                _shafts[i].ScreenPos = boxCenter + (_shafts[i].NormPos - normCenter) * _unitScale;
            }

            float slotW = _trayRect.Width / (float)LooseGearCount;
            float trayCy = _trayRect.Center.Y;
            for (int i = 0; i < LooseGearCount; i++)
            {
                _gears[i].TrayPos = new Vector2(_trayRect.X + slotW * (i + 0.5f), trayCy);
            }

            int modH = VanillaUiTheme.PowerModuleHeight(Scale);
            int modW = Math.Min(_rightBayRect.Width - Si(4f), Math.Max(VanillaUiTheme.PowerModuleWidth(Scale), _rightBayRect.Width - Si(6f)));
            _confirmModuleRect = new Rectangle(_rightBayRect.Center.X - modW / 2, _rightBayRect.Y + Si(4f), modW, modH);
            _hRightDivY = _confirmModuleRect.Bottom + Si(8f);
        }

        private void UpdateStatusReadout()
        {
            if (IsEndingTransition) return;
            string dirStr = _requiredOutDir > 0
                ? T("rte.ui.tur_gear.dir_cw", "CW ↻")
                : T("rte.ui.tur_gear.dir_ccw", "CCW ↺");
            string st = _hasCollision
                ? T("rte.ui.tur_gear.state_jam", "JAMMED")
                : (_outputDirMatches
                    ? T("rte.ui.tur_gear.state_ok", "TORQUE OK")
                    : (_outputDriven ? T("rte.ui.tur_gear.state_rev", "REVERSED") : T("rte.ui.tur_gear.state_open", "NO DRIVE")));
            StatusReadout = Tf("rte.ui.tur_gear.status", "TARGET: {0} | {1}", dirStr, st);
        }
    }
}
#endif
