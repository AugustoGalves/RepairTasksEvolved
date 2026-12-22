#if CLIENT
using System;
using System.Collections.Generic;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using RepairTasksEvolved.Client.UI;
using RepairTasksEvolved.Core;

namespace RepairTasksEvolved.Client.Minigames.Implementations
{
    public abstract class PipeGridMinigameBase : RepairMinigameBase
    {
        protected const int PortN = 1, PortE = 2, PortS = 4, PortW = 8;

        private const string DefaultConnectedKey = "rte.ui.spump_g.connected";
        private const string DefaultConnectKey = "rte.ui.spump_g.connect";
        private const string TestButtonStyleName = "GUIButton";

        private static readonly (int r, int c)[] Default5x5FallbackPath =
        {
            (2, 0), (1, 0), (1, 1), (1, 2), (2, 2), (3, 2), (3, 3), (3, 4), (2, 4)
        };

        private int[,] _baseMask = null!;
        private int[,] _rotation = null!;
        private bool[,] _locked = null!;
        private bool[,] _waterFilled = null!;
        private bool[,] _pathVisited = null!;
        private List<(int r, int c)> _pathScratch = null!;
        private Queue<(int r, int c)> _bfsQueue = null!;

        private Rectangle[,] _cachedCells = null!;
        private Rectangle _cachedGridBounds = Rectangle.Empty;
        private Rectangle _cachedTestBtn = Rectangle.Empty;
        private Rectangle _lastLayoutCanvas = Rectangle.Empty;
        private float _lastLayoutScale = -1f;
        private int _lastLayoutGridSize = -1;

        private string _txtIn = "IN";
        private string _txtOut = "OUT";
        private string _txtTestBtn = "TEST / PRESSURIZE";
        private string _txtTestFailed = "PRESSURE LOSS - OPEN CIRCUIT";
        private string _txtConnected = "FLOW: CONNECTED";
        private string _txtConnect = "CONNECT: IN -> OUT";

        private bool _isConnected;
        private float _animTime;
        private float _outletFillLevel;
        private float _completeDelayTimer;
        private bool _completedTriggered;
        private bool _testSucceeded;

        public override RepairSessionOutcome? OverlayFeedbackOutcome => _completedTriggered
            ? (_testSucceeded ? RepairSessionOutcome.Success : RepairSessionOutcome.Failed)
            : base.OverlayFeedbackOutcome;

        public override float OverlayFeedbackProgress => _completedTriggered
            ? Math.Clamp(_completeDelayTimer / (_testSucceeded ? 0.52f : 0.44f), 0f, 1f)
            : base.OverlayFeedbackProgress;

        protected virtual int GridSize => 5;
        protected virtual int InletRow => 2;
        protected virtual int InletCol => 0;
        protected virtual int OutletRow => 2;
        protected virtual int OutletCol => 4;
        protected virtual int MinPathLength => 9;
        protected virtual int MaxPathLength => 15;
        protected virtual int BasePipeThickness => 6;
        protected virtual int BaseMinCellSize => 18;
        protected virtual string ConnectedLocalizationKey => DefaultConnectedKey;
        protected virtual string ConnectLocalizationKey => DefaultConnectKey;
        protected virtual IReadOnlyList<(int r, int c)> FallbackPath => Default5x5FallbackPath;

        protected virtual int GetPreAlignedCount()
        {
            return Context.EffectiveSkillFactor >= 0.70f ? 2 : (Context.EffectiveSkillFactor >= 0.45f ? 1 : 0);
        }

        protected override void OnInitialize()
        {
            int size = GridSize;
            _baseMask = new int[size, size];
            _rotation = new int[size, size];
            _locked = new bool[size, size];
            _waterFilled = new bool[size, size];
            _pathVisited = new bool[size, size];
            _pathScratch = new List<(int r, int c)>(size * size);
            _bfsQueue = new Queue<(int r, int c)>(size * size);

            _cachedCells = new Rectangle[size, size];
            _cachedGridBounds = Rectangle.Empty;
            _cachedTestBtn = Rectangle.Empty;
            _lastLayoutCanvas = Rectangle.Empty;
            _lastLayoutScale = -1f;
            _lastLayoutGridSize = size;

            _txtIn = T("rte.ui.pipe.in", "IN");
            _txtOut = T("rte.ui.pipe.out", "OUT");
            _txtTestBtn = T("rte.ui.pipe.test_btn", "TEST / PRESSURIZE");
            _txtTestFailed = T("rte.ui.pipe.test_failed", "PRESSURE LOSS - OPEN CIRCUIT");
            _txtConnected = ResolveWithDefaultKey(ConnectedLocalizationKey, DefaultConnectedKey, "FLOW: CONNECTED");
            _txtConnect = ResolveWithDefaultKey(ConnectLocalizationKey, DefaultConnectKey, "CONNECT: IN -> OUT");

            _isConnected = false;
            _animTime = 0f;
            _outletFillLevel = 0.14f;
            _completeDelayTimer = 0f;
            _completedTriggered = false;
            _testSucceeded = false;

            GenerateSolvableGrid();
            _isConnected = RecomputeHydraulicState();
            UpdateStatusReadout();
        }

        private static string ResolveWithDefaultKey(string preferredKey, string defaultKey, string fallback)
        {
            LocalizedString loc = TextManager.Get(preferredKey);
            if (loc.Loaded) return loc.Value;

            if (!string.Equals(preferredKey, defaultKey, StringComparison.Ordinal))
            {
                loc = TextManager.Get(defaultKey);
                if (loc.Loaded) return loc.Value;
            }

            return fallback;
        }

        private void GenerateSolvableGrid()
        {
            int size = GridSize;
            IReadOnlyList<(int r, int c)> path = BuildRandomSimplePath();
            var onPath = new HashSet<(int r, int c)>(path);

            for (int r = 0; r < size; r++)
            {
                for (int c = 0; c < size; c++)
                {
                    _baseMask[r, c] = 0;
                    _rotation[r, c] = 0;
                    _locked[r, c] = false;
                }
            }

            for (int i = 0; i < path.Count; i++)
            {
                var (r, c) = path[i];
                int inDir = i == 0 ? PortW : GetDirectionBit(path[i], path[i - 1]);
                int outDir = i == path.Count - 1 ? PortE : GetDirectionBit(path[i], path[i + 1]);
                int mask = inDir | outDir;
                _baseMask[r, c] = mask;

                bool isStraight = mask == (PortN | PortS) || mask == (PortE | PortW);
                _rotation[r, c] = isStraight ? (Rng.Next(0, 2) == 0 ? 1 : 3) : Rng.Next(1, 4);
            }

            int[] decoys =
            {
                PortN | PortS,
                PortE | PortW,
                PortN | PortE,
                PortE | PortS,
                PortS | PortW,
                PortW | PortN
            };

            for (int r = 0; r < size; r++)
            {
                for (int c = 0; c < size; c++)
                {
                    if (!onPath.Contains((r, c)))
                    {
                        _baseMask[r, c] = decoys[Rng.Next(decoys.Length)];
                        _rotation[r, c] = Rng.Next(0, 4);
                    }
                }
            }

            int preAlign = GetPreAlignedCount();
            var candidates = new List<(int r, int c)>(path);
            for (int i = 0; i < preAlign && candidates.Count > 2; i++)
            {
                int pick = Rng.Next(candidates.Count);
                var (pr, pc) = candidates[pick];
                candidates.RemoveAt(pick);
                _rotation[pr, pc] = 0;
                _locked[pr, pc] = true;
            }

            if (RecomputeHydraulicState())
            {
                for (int i = 0; i < path.Count; i++)
                {
                    var (r, c) = path[i];
                    if (!_locked[r, c])
                    {
                        _rotation[r, c] = (_rotation[r, c] + 1) & 3;
                        if (!RecomputeHydraulicState()) break;
                    }
                }
            }
        }

        private IReadOnlyList<(int r, int c)> BuildRandomSimplePath()
        {
            for (int attempt = 0; attempt < 40; attempt++)
            {
                Array.Clear(_pathVisited, 0, _pathVisited.Length);
                _pathScratch.Clear();
                int desiredLen = Rng.Next(MinPathLength, MaxPathLength + 1);

                if (SearchPath(InletRow, InletCol, desiredLen, _pathVisited, _pathScratch)) return _pathScratch;
            }

            return FallbackPath;
        }

        private bool SearchPath(int r, int c, int desiredLen, bool[,] visited, List<(int r, int c)> path)
        {
            int size = GridSize;
            visited[r, c] = true;
            path.Add((r, c));

            if (r == OutletRow && c == OutletCol)
            {
                if (path.Count >= MinPathLength) return true;

                visited[r, c] = false;
                path.RemoveAt(path.Count - 1);
                return false;
            }

            if (path.Count < desiredLen)
            {
                Span<(int dr, int dc)> dirs = stackalloc (int, int)[] { (-1, 0), (0, 1), (1, 0), (0, -1) };
                for (int i = dirs.Length - 1; i > 0; i--)
                {
                    int j = Rng.Next(i + 1);
                    (dirs[i], dirs[j]) = (dirs[j], dirs[i]);
                }

                for (int i = 0; i < dirs.Length; i++)
                {
                    int nr = r + dirs[i].dr;
                    int nc = c + dirs[i].dc;
                    if (nr >= 0 && nr < size && nc >= 0 && nc < size && !visited[nr, nc])
                    {
                        if (SearchPath(nr, nc, desiredLen, visited, path)) return true;
                    }
                }
            }

            visited[r, c] = false;
            path.RemoveAt(path.Count - 1);
            return false;
        }

        private static int GetDirectionBit((int r, int c) from, (int r, int c) to)
        {
            if (to.r < from.r) return PortN;
            if (to.r > from.r) return PortS;
            if (to.c > from.c) return PortE;
            return PortW;
        }

        private int GetRotatedMask(int r, int c)
        {
            int mask = _baseMask[r, c] & 0xF;
            int turns = _rotation[r, c] & 3;
            return turns == 0 ? mask : ((mask << turns) | (mask >> (4 - turns))) & 0xF;
        }

        private bool RecomputeHydraulicState()
        {
            int size = GridSize;
            Array.Clear(_waterFilled, 0, size * size);
            _bfsQueue.Clear();

            if ((GetRotatedMask(InletRow, InletCol) & PortW) == 0) return false;

            _waterFilled[InletRow, InletCol] = true;
            _bfsQueue.Enqueue((InletRow, InletCol));
            bool reachedOutlet = false;

            while (_bfsQueue.Count > 0)
            {
                var (r, c) = _bfsQueue.Dequeue();
                int mask = GetRotatedMask(r, c);

                if ((mask & PortN) != 0 && r > 0 && (GetRotatedMask(r - 1, c) & PortS) != 0 && !_waterFilled[r - 1, c])
                {
                    _waterFilled[r - 1, c] = true;
                    _bfsQueue.Enqueue((r - 1, c));
                }

                if ((mask & PortS) != 0 && r < size - 1 && (GetRotatedMask(r + 1, c) & PortN) != 0 && !_waterFilled[r + 1, c])
                {
                    _waterFilled[r + 1, c] = true;
                    _bfsQueue.Enqueue((r + 1, c));
                }

                if ((mask & PortW) != 0 && c > 0 && (GetRotatedMask(r, c - 1) & PortE) != 0 && !_waterFilled[r, c - 1])
                {
                    _waterFilled[r, c - 1] = true;
                    _bfsQueue.Enqueue((r, c - 1));
                }

                if ((mask & PortE) != 0)
                {
                    if (r == OutletRow && c == OutletCol)
                    {
                        reachedOutlet = true;
                    }
                    else if (c < size - 1 && (GetRotatedMask(r, c + 1) & PortW) != 0 && !_waterFilled[r, c + 1])
                    {
                        _waterFilled[r, c + 1] = true;
                        _bfsQueue.Enqueue((r, c + 1));
                    }
                }
            }

            return reachedOutlet;
        }

        private void TriggerPressureTest()
        {
            if (_completedTriggered) return;

            _isConnected = RecomputeHydraulicState();
            _completedTriggered = true;
            _completeDelayTimer = 0f;
            _testSucceeded = _isConnected;

            if (_testSucceeded)
            {
                Context.Audio.PlayBeepSuccess();
            }
            else
            {
                Context.Audio.PlayBuzzError();
            }

            UpdateStatusReadout();
        }

        public override void Update(float deltaTime, Rectangle canvasRect, Vector2 mousePos)
        {
            float dt = Math.Clamp(deltaTime, 0f, 0.1f);
            _animTime += dt;

            float targetOutFill = _isConnected ? 0.86f : 0.14f;
            _outletFillLevel += (targetOutFill - _outletFillLevel) * (1f - MathF.Exp(-7.5f * dt));

            if (!_completedTriggered) return;

            _completeDelayTimer += deltaTime;
            float delay = _testSucceeded ? 0.52f : 0.44f;
            if (_completeDelayTimer >= delay)
            {
                if (_testSucceeded)
                {
                    CompleteSuccess();
                }
                else
                {
                    CompleteFailure();
                }
            }
        }

        public override void OnMouseDown(MinigameMouseButton button, Vector2 mousePos, Rectangle canvasRect)
        {
            if (_completedTriggered || button != MinigameMouseButton.Left || canvasRect == Rectangle.Empty) return;

            EnsureLayout(canvasRect);
            if (UiGeometry.ContainsPoint(_cachedTestBtn, mousePos))
            {
                TriggerPressureTest();
                return;
            }

            TryRotateCellAt(mousePos, step: 1);
        }

        public override void OnMouseScroll(int scrollDelta, Vector2 mousePos, Rectangle canvasRect)
        {
            if (_completedTriggered || scrollDelta == 0 || canvasRect == Rectangle.Empty) return;

            EnsureLayout(canvasRect);
            int step = scrollDelta > 0 ? 3 : 1;
            TryRotateCellAt(mousePos, step);
        }

        private void TryRotateCellAt(Vector2 mousePos, int step)
        {
            Vector2 jitter = GetJitterOffset();
            int size = GridSize;
            for (int r = 0; r < size; r++)
            {
                for (int c = 0; c < size; c++)
                {
                    if (_locked[r, c]) continue;

                    Rectangle hitRect = UiGeometry.OffsetRect(_cachedCells[r, c], jitter);
                    if (UiGeometry.ContainsPoint(hitRect, mousePos))
                    {
                        _rotation[r, c] = (_rotation[r, c] + step) & 3;
                        _isConnected = RecomputeHydraulicState();
                        UpdateStatusReadout();
                        Context.Audio.PlayTorqueClick();
                        return;
                    }
                }
            }
        }

        public override void Draw(SpriteBatch sb, Rectangle canvasRect, Vector2 mousePos)
        {
            if (canvasRect == Rectangle.Empty) return;

            EnsureLayout(canvasRect);
            Vector2 jitter = GetJitterOffset();

            Color frameBorder = (_completedTriggered && !_testSucceeded)
                ? MinigameRenderHelpers.CriticalRed
                : MinigameRenderHelpers.BorderSteel;

            var frameRect = new Rectangle(
                _cachedGridBounds.X - Si(3) + (int)jitter.X,
                _cachedGridBounds.Y - Si(3) + (int)jitter.Y,
                _cachedGridBounds.Width + Si(6),
                _cachedGridBounds.Height + Si(6));
            MinigameRenderHelpers.DrawPanelBox(sb, frameRect, VanillaUiTheme.RecessSurface, frameBorder, 1);

            int pipeThick = Math.Max(6, Si(BasePipeThickness));
            int casingThick = pipeThick + Math.Max(2, Si(2));
            int coreThick = Math.Max(2, pipeThick - Math.Max(2, Si(4)));
            Color casingColor = new Color(11, 16, 20, 255);

            Rectangle inletCell = UiGeometry.OffsetRect(_cachedCells[InletRow, InletCol], jitter);
            Rectangle outletCell = UiGeometry.OffsetRect(_cachedCells[OutletRow, OutletCol], jitter);
            int tankW = Math.Max(14, Si(20));
            int nozzleGap = Math.Max(4, Si(6));
            int tankH = Math.Clamp((int)MathF.Round(inletCell.Height * 2.35f), Si(46), Math.Max(Si(50), frameRect.Height - Si(16)));
            int minTankTop = frameRect.Top + Si(12);
            int maxTankTop = Math.Max(minTankTop, frameRect.Bottom - tankH - Si(2));

            int inTankY = Math.Clamp(inletCell.Center.Y - tankH / 2, minTankTop, maxTankTop);
            var inTankRect = new Rectangle(frameRect.Left - nozzleGap - tankW, inTankY, tankW, tankH);
            Color inFluidCol = _isConnected ? new Color(92, 162, 114, 245) : new Color(76, 136, 154, 240);
            Color inLabelCol = _isConnected ? VanillaUiTheme.NominalGreen : VanillaUiTheme.CyanTelemetry;
            MinigameRenderHelpers.DrawIndustrialFluidTank(
                sb, inTankRect, inletCell.Center.Y, inletCell.Left + 1, pipeThick,
                isInlet: true, fillFraction: 0.86f, inFluidCol, inLabelCol, _txtIn, _animTime, Scale);

            int outTankY = Math.Clamp(outletCell.Center.Y - tankH / 2, minTankTop, maxTankTop);
            var outTankRect = new Rectangle(frameRect.Right + nozzleGap, outTankY, tankW, tankH);
            Color outFluidCol = _isConnected ? new Color(92, 162, 114, 245) : new Color(70, 112, 126, 220);
            Color outLabelCol = _isConnected ? VanillaUiTheme.NominalGreen : VanillaUiTheme.AmberAlert;
            MinigameRenderHelpers.DrawIndustrialFluidTank(
                sb, outTankRect, outletCell.Center.Y, outletCell.Right - 1, pipeThick,
                isInlet: false, fillFraction: _outletFillLevel, outFluidCol, outLabelCol, _txtOut, _animTime, Scale);

            Color dryPipeColor = new Color(86, 104, 114, 255);
            Color waterPipeColor = _isConnected ? VanillaUiTheme.NominalGreen : VanillaUiTheme.CyanTelemetry;
            Color waterHighlight = new Color(215, 250, 255, 200);

            int size = GridSize;
            for (int r = 0; r < size; r++)
            {
                for (int c = 0; c < size; c++)
                {
                    Rectangle rect = UiGeometry.OffsetRect(_cachedCells[r, c], jitter);
                    bool locked = _locked[r, c];
                    bool filled = _waterFilled[r, c];
                    bool hovered = !locked && !_completedTriggered && UiGeometry.ContainsPoint(rect, mousePos);

                    Color border = _isConnected && filled
                        ? VanillaUiTheme.NominalGreen
                        : (hovered
                            ? VanillaUiTheme.CyanTelemetry
                            : (locked ? new Color(85, 130, 110, 255) : VanillaUiTheme.BorderSteel));

                    Color bg = hovered ? VanillaUiTheme.SlotHoverSurface : VanillaUiTheme.SlotSurface;
                    MinigameRenderHelpers.DrawPanelBox(sb, rect, bg, border, 1);

                    if (locked)
                    {
                        int rOff = Si(3);
                        int rSz = Math.Max(2, Si(2));
                        Color rivet = new Color(110, 165, 135, 220);
                        GUI.DrawRectangle(sb, new Rectangle(rect.X + rOff, rect.Y + rOff, rSz, rSz), rivet, isFilled: true);
                        GUI.DrawRectangle(sb, new Rectangle(rect.Right - rOff - rSz, rect.Y + rOff, rSz, rSz), rivet, isFilled: true);
                        GUI.DrawRectangle(sb, new Rectangle(rect.X + rOff, rect.Bottom - rOff - rSz, rSz, rSz), rivet, isFilled: true);
                        GUI.DrawRectangle(sb, new Rectangle(rect.Right - rOff - rSz, rect.Bottom - rOff - rSz, rSz, rSz), rivet, isFilled: true);
                    }

                    int mask = GetRotatedMask(r, c);
                    if (mask == 0) continue;

                    Color pipeCol = filled ? waterPipeColor : dryPipeColor;

                    DrawPipeMaskRects(sb, rect, mask, casingColor, casingThick);
                    DrawPipeMaskRects(sb, rect, mask, pipeCol, pipeThick);
                    if (filled)
                    {
                        DrawPipeMaskRects(sb, rect, mask, waterHighlight, coreThick);
                    }
                }
            }

            // Layout paisagem padronizado: grade 5x5 à esquerda | VerticalLine | módulo TESTAR no topo superior direito + status abaixo.
            int divX = _cachedTestBtn.Left - Si(7);
            MinigameRenderHelpers.DrawVanillaDivider(sb, new Rectangle(divX, canvasRect.Y + Si(6), 2, Math.Max(24, canvasRect.Height - Si(12))), vertical: true);

            MinigameRenderHelpers.DrawPowerButtonModule(
                sb,
                _cachedTestBtn,
                _txtTestBtn,
                mousePos,
                Scale,
                indicatorLit: _isConnected,
                out _,
                indicatorStyleName: "IndicatorLightGreen",
                enabled: !_completedTriggered,
                alignRight: false,
                autoFitWidth: true);

            int sideCenterX = _cachedTestBtn.Center.X;
            int hDivY = _cachedTestBtn.Bottom + Si(8);
            MinigameRenderHelpers.DrawVanillaDivider(sb, new Rectangle(_cachedTestBtn.Left + Si(4), hDivY, Math.Max(16, _cachedTestBtn.Width - Si(8)), 2), vertical: false);
            string flowLabel = _isConnected ? "OK" : $"{_txtIn} -> {_txtOut}";
            VanillaUiTheme.DrawCenteredText(
                sb,
                flowLabel,
                new Vector2(sideCenterX, hDivY + Si(16)),
                _isConnected ? VanillaUiTheme.NominalGreen : VanillaUiTheme.TextDim,
                UiFontRole.Body,
                Scale,
                _cachedTestBtn.Width,
                shadow: true);
        }

        private static void DrawPipeMaskRects(SpriteBatch sb, Rectangle rect, int mask, Color color, int thickness)
        {
            int cx = rect.Center.X;
            int cy = rect.Center.Y;
            int half = thickness / 2;
            int rem = thickness - half;

            int innerTop = rect.Top + 1;
            int innerBottom = rect.Bottom - 1;
            int innerLeft = rect.Left + 1;
            int innerRight = rect.Right - 1;

            if ((mask & PortN) != 0)
            {
                int y1 = cy + rem;
                GUI.DrawRectangle(sb, new Rectangle(cx - half, innerTop, thickness, Math.Max(1, y1 - innerTop)), color, isFilled: true);
            }
            if ((mask & PortS) != 0)
            {
                int y0 = cy - half;
                GUI.DrawRectangle(sb, new Rectangle(cx - half, y0, thickness, Math.Max(1, innerBottom - y0)), color, isFilled: true);
            }
            if ((mask & PortW) != 0)
            {
                int x1 = cx + rem;
                GUI.DrawRectangle(sb, new Rectangle(innerLeft, cy - half, Math.Max(1, x1 - innerLeft), thickness), color, isFilled: true);
            }
            if ((mask & PortE) != 0)
            {
                int x0 = cx - half;
                GUI.DrawRectangle(sb, new Rectangle(x0, cy - half, Math.Max(1, innerRight - x0), thickness), color, isFilled: true);
            }

            GUI.DrawRectangle(sb, new Rectangle(cx - half, cy - half, thickness, thickness), color, isFilled: true);
        }

        private Vector2 GetJitterOffset()
        {
            return Context.SubmarineInstability > 0.5f
                ? Context.MotionTracker.MechanicalJitterPixels * 0.35f
                : Vector2.Zero;
        }

        private void UpdateStatusReadout()
        {
            if (_completedTriggered && !_testSucceeded)
            {
                StatusReadout = _txtTestFailed;
                return;
            }

            StatusReadout = _isConnected ? _txtConnected : _txtConnect;
        }

        private void EnsureLayout(Rectangle canvas)
        {
            int size = GridSize;
            float scale = Scale;

            if (_cachedCells != null &&
                _lastLayoutGridSize == size &&
                _lastLayoutCanvas == canvas &&
                MathF.Abs(_lastLayoutScale - scale) < 0.0001f)
            {
                return;
            }

            if (_cachedCells == null || _lastLayoutGridSize != size)
            {
                _cachedCells = new Rectangle[size, size];
            }

            _lastLayoutCanvas = canvas;
            _lastLayoutScale = scale;
            _lastLayoutGridSize = size;

            int padX = Si(6);
            int padY = Si(6);
            int btnW = VanillaUiTheme.PowerModuleWidth(Scale);
            int btnH = VanillaUiTheme.PowerModuleHeight(Scale);
            int sideGap = Si(12);
            int stubMargin = Si(32);

            // Área esquerda para grade 5x5 + conexões ENT/SAÍ; coluna direita fixa para módulo TESTAR.
            int leftZoneW = Math.Max(Si(100), canvas.Width - padX * 2 - btnW - sideGap);
            int availGridW = Math.Max(Si(80), leftZoneW - stubMargin * 2);
            int availGridH = Math.Max(Si(80), canvas.Height - padY * 2);

            int maxGridSide = Math.Min(availGridW, availGridH);
            int gap = Math.Max(1, Si(2));
            int cellSize = Math.Max(Si(BaseMinCellSize), (maxGridSide - gap * (size - 1)) / size);

            int totalSide = cellSize * size + gap * (size - 1);
            int startX = canvas.X + padX + stubMargin + Math.Max(0, (availGridW - totalSide) / 2);
            int startY = canvas.Y + padY + Math.Max(0, (availGridH - totalSide) / 2);

            _cachedGridBounds = new Rectangle(startX, startY, totalSide, totalSide);

            for (int r = 0; r < size; r++)
            {
                int y = startY + r * (cellSize + gap);
                for (int c = 0; c < size; c++)
                {
                    _cachedCells[r, c] = new Rectangle(startX + c * (cellSize + gap), y, cellSize, cellSize);
                }
            }

            // Padrão paisagem: módulo PowerButton ancorado no topo superior direito (igual ao ENERGIA do Reator vanilla).
            _cachedTestBtn = new Rectangle(
                canvas.Right - padX - btnW,
                canvas.Y + Si(6),
                btnW,
                btnH);
        }
    }
}

namespace RepairTasksEvolved.Client.Minigames.Implementations.SmallPump
{
    public sealed class SmallPumpPipeGrid5x5Minigame : PipeGridMinigameBase
    {
    }
}

namespace RepairTasksEvolved.Client.Minigames.Implementations.LargePump
{
    public sealed class LargePumpPipeGrid5x5Minigame : PipeGridMinigameBase
    {
        protected override int BasePipeThickness => 8;
        protected override string ConnectedLocalizationKey => "rte.ui.lpump_g.connected";
        protected override string ConnectLocalizationKey => "rte.ui.lpump_g.connect";
    }
}
#endif
