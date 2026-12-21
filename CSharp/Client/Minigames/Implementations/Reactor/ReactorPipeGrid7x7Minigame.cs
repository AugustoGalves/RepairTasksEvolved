#if CLIENT
using System;
using System.Globalization;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using RepairTasksEvolved.Client.UI;

namespace RepairTasksEvolved.Client.Minigames.Implementations.Reactor
{
    public sealed class ReactorPipeGrid7x7Minigame : RepairMinigameBase
    {
        private const int GridSize = 7;
        private const int TotalCells = GridSize * GridSize;

        // Bitmask de conexões cardeais de cada segmento de tubo
        private const byte DirUp = 1;
        private const byte DirRight = 2;
        private const byte DirDown = 4;
        private const byte DirLeft = 8;

        private const string BadgeFlowLock = "FLOW: LOCK";

        private static Texture2D? _pixelTex;
        private static Texture2D? _circleTex;

        private readonly byte[] _pipeMasks = new byte[TotalCells];
        private readonly bool[] _isLocked = new bool[TotalCells];
        private readonly bool[] _isPressurized = new bool[TotalCells];
        private readonly int[] _flowDepth = new int[TotalCells];
        private readonly float[] _visualAngleOffset = new float[TotalCells];
        private readonly Rectangle[] _cellRects = new Rectangle[TotalCells];

        private int _inletRow;
        private int _outletRow;
        private int _pressurizedCount;
        private int _rotationsUsed;
        private bool _isCircuitConnected;
        private float _completionDelayTimer;
        private float _animTime;

        // Caches de layout
        private Rectangle _lastLayoutCanvas = Rectangle.Empty;
        private float _lastLayoutScale = -1f;
        private Rectangle _housingRect = Rectangle.Empty;
        private Rectangle _gridRect = Rectangle.Empty;

        // Caches de localização e texto
        private string _txtHeader = "COOLANT PIPE MATRIX";
        private string _txtStateOnline = "ONLINE";
        private string _txtStateOpen = "OPEN";
        private string _txtStatusPattern = "COOLANT: {0} | SEGMENTS: {1} | MOVES: {2}";
        private bool _statusFormatInvalid;

        private bool _lastStatusConnected;
        private int _lastStatusPressurized = -1;
        private int _lastStatusMoves = -1;

        private bool _lastBadgeConnected;
        private int _lastBadgePressurized = -1;
        private string _cachedBadgeText = "SEG:00";

        protected override void OnInitialize()
        {
            _txtHeader = T("rte.ui.rx_pipe.header", "COOLANT PIPE MATRIX");
            _txtStateOnline = T("rte.ui.rx_pipe.state_online", "ONLINE");
            _txtStateOpen = T("rte.ui.rx_pipe.state_open", "OPEN");
            _txtStatusPattern = T("rte.ui.rx_pipe.status", "COOLANT: {0} | SEGMENTS: {1} | MOVES: {2}");
            _statusFormatInvalid = false;

            _rotationsUsed = 0;
            _isCircuitConnected = false;
            _completionDelayTimer = 0f;
            _animTime = 0f;

            _lastLayoutCanvas = Rectangle.Empty;
            _lastLayoutScale = -1f;
            _lastStatusPressurized = -1;
            _lastStatusMoves = -1;
            _lastBadgePressurized = -1;

            EnsureRenderTextures();
            GeneratePipePuzzle();
            RecalculateCoolantFlow();
            UpdateBadgeCache(force: true);
            UpdateStatusReadout(force: true);
        }

        private void GeneratePipePuzzle()
        {
            float skill = Context.EffectiveSkillFactor;
            float diff = Context.FinalDifficulty;

            // Define comprimento mínimo do caminho conforme dificuldade/perícia (11 a 15 segmentos)
            float complexity = Math.Clamp(diff * 0.65f + (1f - skill) * 0.35f, 0f, 1f);
            int minPathLen = (int)MathF.Round(MathHelper.Lerp(11f, 15f, complexity));

            Span<int> path = stackalloc int[TotalCells];
            int pathLen = 0;

            for (int attempt = 0; attempt < 80; attempt++)
            {
                _inletRow = Rng.Next(1, GridSize - 1);
                _outletRow = Rng.Next(1, GridSize - 1);

                int startIdx = _inletRow * GridSize;
                int endIdx = _outletRow * GridSize + (GridSize - 1);

                if (TryBuildWindingPath(startIdx, endIdx, minPathLen, path, out pathLen))
                {
                    break;
                }
            }

            // Fallback determinístico em escada caso raríssimo de falha no gerador aleatório
            if (pathLen < 2)
            {
                _inletRow = 2;
                _outletRow = 4;
                pathLen = 0;
                int r = _inletRow;
                int c = 0;
                path[pathLen++] = r * GridSize + c;
                while (c < GridSize - 1)
                {
                    if (c == 2 && r != _outletRow)
                    {
                        r += r < _outletRow ? 1 : -1;
                    }
                    else
                    {
                        c++;
                    }
                    path[pathLen++] = r * GridSize + c;
                }
            }

            Array.Clear(_pipeMasks, 0, TotalCells);
            Array.Clear(_isLocked, 0, TotalCells);
            Array.Clear(_visualAngleOffset, 0, TotalCells);

            Span<bool> onSolutionPath = stackalloc bool[TotalCells];

            // 1. Constrói os tubos exatos ao longo do caminho solução
            for (int i = 0; i < pathLen; i++)
            {
                int curr = path[i];
                onSolutionPath[curr] = true;

                byte dirFromPrev = i == 0
                    ? DirLeft
                    : GetDirectionBetween(curr, path[i - 1]);

                byte dirToNext = i == pathLen - 1
                    ? DirRight
                    : GetDirectionBetween(curr, path[i + 1]);

                byte mask = (byte)(dirFromPrev | dirToNext);

                // Em dificuldades mais altas, converte 1 ou 2 trechos intermediários em junções T
                if (i > 1 && i < pathLen - 2 && complexity > 0.45f && Rng.NextDouble() < 0.22)
                {
                    byte extraDir = (byte)(1 << Rng.Next(0, 4));
                    mask |= extraDir;
                }

                _pipeMasks[curr] = mask;
            }

            // 2. Preenche as células fora do caminho com tubulações distratoras
            for (int idx = 0; idx < TotalCells; idx++)
            {
                if (onSolutionPath[idx])
                {
                    continue;
                }

                int shapeRoll = Rng.Next(0, 100);
                if (shapeRoll < 52)
                {
                    // Cotovelo (90°)
                    int baseDir = Rng.Next(0, 4);
                    byte d1 = (byte)(1 << baseDir);
                    byte d2 = (byte)(1 << ((baseDir + 1) % 4));
                    _pipeMasks[idx] = (byte)(d1 | d2);
                }
                else if (shapeRoll < 82)
                {
                    // Reto
                    _pipeMasks[idx] = Rng.Next(0, 2) == 0
                        ? (byte)(DirUp | DirDown)
                        : (byte)(DirLeft | DirRight);
                }
                else
                {
                    // Junção T
                    int missingDir = Rng.Next(0, 4);
                    _pipeMasks[idx] = (byte)(0xF & ~(1 << missingDir));
                }
            }

            // 3. Fixa 1 a 2 peças intermediárias do caminho como âncoras travadas (referências visuais)
            int anchorTarget = pathLen >= 10 ? 2 : 1;
            int anchorsPlaced = 0;
            for (int guard = 0; guard < 30 && anchorsPlaced < anchorTarget; guard++)
            {
                int pathPos = Rng.Next(2, Math.Max(3, pathLen - 2));
                int cellIdx = path[pathPos];
                if (!_isLocked[cellIdx])
                {
                    _isLocked[cellIdx] = true;
                    anchorsPlaced++;
                }
            }

            // 4. Embaralha todas as peças não travadas
            for (int idx = 0; idx < TotalCells; idx++)
            {
                if (_isLocked[idx])
                {
                    continue;
                }

                byte original = _pipeMasks[idx];
                bool isStraight = original == (DirUp | DirDown) || original == (DirLeft | DirRight);

                int turns = isStraight
                    ? (Rng.Next(0, 2) == 0 ? 1 : 3)
                    : Rng.Next(1, 4);

                for (int t = 0; t < turns; t++)
                {
                    _pipeMasks[idx] = RotateClockwise(_pipeMasks[idx]);
                }
            }

            // Garante que o circuito não comece resolvido por acaso
            RecalculateCoolantFlow();
            if (_isCircuitConnected)
            {
                for (int i = 0; i < pathLen; i++)
                {
                    int idx = path[i];
                    if (!_isLocked[idx])
                    {
                        _pipeMasks[idx] = RotateClockwise(_pipeMasks[idx]);
                        break;
                    }
                }
            }
        }

        private bool TryBuildWindingPath(
            int startIdx,
            int endIdx,
            int minLength,
            Span<int> outPath,
            out int outLength)
        {
            Span<bool> visited = stackalloc bool[TotalCells];
            Span<int> stack = stackalloc int[TotalCells];
            Span<int> dirOrderIdx = stackalloc int[TotalCells];
            Span<int> packedDirs = stackalloc int[TotalCells];

            int top = 0;
            stack[0] = startIdx;
            visited[startIdx] = true;
            dirOrderIdx[0] = 0;
            packedDirs[0] = CreateShuffledDirOrder(startIdx, endIdx);

            int iterations = 0;
            while (top >= 0 && iterations < 1200)
            {
                iterations++;
                int curr = stack[top];

                if (curr == endIdx)
                {
                    int len = top + 1;
                    if (len >= minLength)
                    {
                        for (int i = 0; i < len; i++)
                        {
                            outPath[i] = stack[i];
                        }
                        outLength = len;
                        return true;
                    }

                    // Caminho curto demais: retrocede para buscar uma rota mais longa
                    visited[curr] = false;
                    top--;
                    continue;
                }

                int step = dirOrderIdx[top];
                if (step >= 4)
                {
                    visited[curr] = false;
                    top--;
                    continue;
                }

                int dirCode = (packedDirs[top] >> (step * 2)) & 0x3;
                dirOrderIdx[top] = step + 1;

                int r = curr / GridSize;
                int c = curr % GridSize;
                int nr = r;
                int nc = c;

                switch (dirCode)
                {
                    case 0: nr--; break;
                    case 1: nc++; break;
                    case 2: nr++; break;
                    default: nc--; break;
                }

                if (nr < 0 || nr >= GridSize || nc < 0 || nc >= GridSize)
                {
                    continue;
                }

                int nextIdx = nr * GridSize + nc;
                if (visited[nextIdx])
                {
                    continue;
                }

                // Evita tocar a saída antes de atingir o comprimento mínimo
                if (nextIdx == endIdx && (top + 2) < minLength)
                {
                    continue;
                }

                top++;
                stack[top] = nextIdx;
                visited[nextIdx] = true;
                dirOrderIdx[top] = 0;
                packedDirs[top] = CreateShuffledDirOrder(nextIdx, endIdx);
            }

            outLength = 0;
            return false;
        }

        private int CreateShuffledDirOrder(int currIdx, int endIdx)
        {
            Span<int> dirs = stackalloc int[4] { 0, 1, 2, 3 };

            // Embaralha com leve preferência por movimento vertical para criar curvas interessantes
            for (int i = 3; i > 0; i--)
            {
                int j = Rng.Next(0, i + 1);
                (dirs[i], dirs[j]) = (dirs[j], dirs[i]);
            }

            // Empurra a direção direta para a saída um pouco mais para frente nas primeiras colunas
            int c = currIdx % GridSize;
            int endC = endIdx % GridSize;
            if (c < endC - 2 && dirs[0] == 1 && Rng.NextDouble() < 0.65)
            {
                (dirs[0], dirs[2]) = (dirs[2], dirs[0]);
            }

            return dirs[0] | (dirs[1] << 2) | (dirs[2] << 4) | (dirs[3] << 6);
        }

        private static byte GetDirectionBetween(int fromIdx, int toIdx)
        {
            int fr = fromIdx / GridSize;
            int fc = fromIdx % GridSize;
            int tr = toIdx / GridSize;
            int tc = toIdx % GridSize;

            if (tr < fr) return DirUp;
            if (tc > fc) return DirRight;
            if (tr > fr) return DirDown;
            return DirLeft;
        }

        private static byte RotateClockwise(byte mask)
            => (byte)(((mask << 1) | (mask >> 3)) & 0xF);

        private static byte RotateCounterClockwise(byte mask)
            => (byte)(((mask >> 1) | (mask << 3)) & 0xF);

        private static byte GetOppositeDirection(byte dir)
            => (byte)(((dir << 2) | (dir >> 2)) & 0xF);

        private void RecalculateCoolantFlow()
        {
            Array.Clear(_isPressurized, 0, TotalCells);
            Array.Fill(_flowDepth, -1);

            _pressurizedCount = 0;
            _isCircuitConnected = false;

            int inletIdx = _inletRow * GridSize;
            if ((_pipeMasks[inletIdx] & DirLeft) == 0)
            {
                return;
            }

            Span<int> queue = stackalloc int[TotalCells];
            int head = 0;
            int tail = 0;

            _isPressurized[inletIdx] = true;
            _flowDepth[inletIdx] = 0;
            _pressurizedCount = 1;
            queue[tail++] = inletIdx;

            int outletIdx = _outletRow * GridSize + (GridSize - 1);

            while (head < tail)
            {
                int curr = queue[head++];
                byte currMask = _pipeMasks[curr];
                int currDepth = _flowDepth[curr];

                if (curr == outletIdx && (currMask & DirRight) != 0)
                {
                    _isCircuitConnected = true;
                }

                int r = curr / GridSize;
                int c = curr % GridSize;

                for (int d = 0; d < 4; d++)
                {
                    byte dir = (byte)(1 << d);
                    if ((currMask & dir) == 0)
                    {
                        continue;
                    }

                    int nr = r;
                    int nc = c;
                    switch (dir)
                    {
                        case DirUp: nr--; break;
                        case DirRight: nc++; break;
                        case DirDown: nr++; break;
                        case DirLeft: nc--; break;
                    }

                    if (nr < 0 || nr >= GridSize || nc < 0 || nc >= GridSize)
                    {
                        continue;
                    }

                    int nextIdx = nr * GridSize + nc;
                    if (_isPressurized[nextIdx])
                    {
                        continue;
                    }

                    byte opposite = GetOppositeDirection(dir);
                    if ((_pipeMasks[nextIdx] & opposite) != 0)
                    {
                        _isPressurized[nextIdx] = true;
                        _flowDepth[nextIdx] = currDepth + 1;
                        _pressurizedCount++;
                        queue[tail++] = nextIdx;
                    }
                }
            }
        }

        public override void Update(float deltaTime, Rectangle canvasRect, Vector2 mousePos)
        {
            if (PendingOutcome.HasValue)
            {
                return;
            }

            float dt = Math.Clamp(deltaTime, 0f, 0.1f);
            _animTime += dt;

            // Suaviza a rotação visual de cada segmento após clique
            float decay = Math.Clamp(dt * 18f, 0f, 1f);
            for (int i = 0; i < TotalCells; i++)
            {
                float offset = _visualAngleOffset[i];
                if (MathF.Abs(offset) > 0.001f)
                {
                    offset = MathHelper.Lerp(offset, 0f, decay);
                    _visualAngleOffset[i] = MathF.Abs(offset) < 0.01f ? 0f : offset;
                }
            }

            if (_isCircuitConnected)
            {
                _completionDelayTimer -= dt;
                if (_completionDelayTimer <= 0f)
                {
                    CompleteSuccess();
                    return;
                }
            }

            UpdateBadgeCache();
            UpdateStatusReadout();
        }

        public override bool ShouldCloseOnRightClick(Rectangle windowRect, Rectangle canvasRect, Vector2 mousePos)
        {
            return !windowRect.Contains(mousePos);
        }

        public override void OnMouseDown(MinigameMouseButton button, Vector2 mousePos, Rectangle canvasRect)
        {
            if (_isCircuitConnected || PendingOutcome.HasValue)
            {
                return;
            }

            if (button != MinigameMouseButton.Left && button != MinigameMouseButton.Right)
            {
                return;
            }

            EnsureLayout(canvasRect);

            int clickedIdx = -1;
            for (int i = 0; i < TotalCells; i++)
            {
                if (UiGeometry.ContainsPoint(_cellRects[i], mousePos))
                {
                    clickedIdx = i;
                    break;
                }
            }

            if (clickedIdx < 0)
            {
                return;
            }

            if (_isLocked[clickedIdx])
            {
                Context.Audio.PlayBuzzError();
                return;
            }

            if (button == MinigameMouseButton.Left)
            {
                _pipeMasks[clickedIdx] = RotateClockwise(_pipeMasks[clickedIdx]);
                _visualAngleOffset[clickedIdx] -= MathHelper.PiOver2;
            }
            else
            {
                _pipeMasks[clickedIdx] = RotateCounterClockwise(_pipeMasks[clickedIdx]);
                _visualAngleOffset[clickedIdx] += MathHelper.PiOver2;
            }

            _rotationsUsed++;
            Context.Audio.PlaySwitchToggle();

            RecalculateCoolantFlow();
            UpdateBadgeCache();
            UpdateStatusReadout();

            if (_isCircuitConnected)
            {
                _completionDelayTimer = 0.42f;
                Context.Audio.PlayTorqueClick();
            }
        }

        private void UpdateBadgeCache(bool force = false)
        {
            if (!force &&
                _lastBadgeConnected == _isCircuitConnected &&
                _lastBadgePressurized == _pressurizedCount)
            {
                return;
            }

            _lastBadgeConnected = _isCircuitConnected;
            _lastBadgePressurized = _pressurizedCount;
            _cachedBadgeText = _isCircuitConnected
                ? BadgeFlowLock
                : "SEG:" + _pressurizedCount.ToString("00", CultureInfo.InvariantCulture);
        }

        private void UpdateStatusReadout(bool force = false)
        {
            if (!force &&
                _lastStatusConnected == _isCircuitConnected &&
                _lastStatusPressurized == _pressurizedCount &&
                _lastStatusMoves == _rotationsUsed)
            {
                return;
            }

            _lastStatusConnected = _isCircuitConnected;
            _lastStatusPressurized = _pressurizedCount;
            _lastStatusMoves = _rotationsUsed;

            string flowState = _isCircuitConnected ? _txtStateOnline : _txtStateOpen;
            if (!_statusFormatInvalid)
            {
                try
                {
                    StatusReadout = string.Format(
                        CultureInfo.InvariantCulture,
                        _txtStatusPattern,
                        flowState,
                        _pressurizedCount,
                        _rotationsUsed);
                    return;
                }
                catch (FormatException)
                {
                    _statusFormatInvalid = true;
                }
            }

            StatusReadout = string.Format(
                CultureInfo.InvariantCulture,
                "COOLANT: {0} | SEGMENTS: {1} | MOVES: {2}",
                flowState,
                _pressurizedCount,
                _rotationsUsed);
        }

        public override void Draw(SpriteBatch sb, Rectangle canvasRect, Vector2 mousePos)
        {
            EnsureRenderTextures();
            EnsureLayout(canvasRect);

            // 1. Cabeçalho superior de telemetria
            var topStrip = new Rectangle(
                canvasRect.X + Si(8),
                canvasRect.Y + Si(4),
                Math.Max(0, canvasRect.Width - Si(16)),
                Si(19));

            MinigameRenderHelpers.DrawPanelBox(
                sb,
                topStrip,
                MinigameRenderHelpers.ChassisHeader,
                MinigameRenderHelpers.BorderSteel,
                1);

            Color headerLedCol = _isCircuitConnected
                ? MinigameRenderHelpers.NominalGreen
                : (_pressurizedCount > 0 ? MinigameRenderHelpers.CyanTelemetry : MinigameRenderHelpers.AmberAlert);

            MinigameRenderHelpers.DrawStatusLed(
                sb,
                new Vector2(topStrip.X + S(8), topStrip.Center.Y),
                S(2.3f),
                headerLedCol,
                true);

            MinigameRenderHelpers.DrawLeftText(
                sb,
                _txtHeader,
                new Vector2(topStrip.X + S(15), topStrip.Y + S(3.5f)),
                MinigameRenderHelpers.TextPrimary,
                0.56f * Scale);

            MinigameRenderHelpers.DrawRightText(
                sb,
                _cachedBadgeText,
                new Vector2(topStrip.Right - S(8), topStrip.Y + S(4f)),
                headerLedCol,
                0.50f * Scale);

            // 2. Carcaça principal da matriz 7x7
            Vector2 jitter = GetJitter(0.25f);
            var jitteredHousing = new Rectangle(
                _housingRect.X + (int)MathF.Round(jitter.X),
                _housingRect.Y + (int)MathF.Round(jitter.Y),
                _housingRect.Width,
                _housingRect.Height);

            Color housingBorder = _isCircuitConnected
                ? MinigameRenderHelpers.NominalGreen
                : MinigameRenderHelpers.BorderSteel;

            MinigameRenderHelpers.DrawPanelBox(sb, jitteredHousing, MinigameRenderHelpers.RecessBg, housingBorder, 1);
            CableRenderHelpers.DrawSimpleCornerBolts(sb, jitteredHousing, Si(5), S(1.9f));

            // Moldura da grade 7x7
            var gridFrame = new Rectangle(_gridRect.X - 2, _gridRect.Y - 2, _gridRect.Width + 4, _gridRect.Height + 4);
            MinigameRenderHelpers.DrawPanelBox(sb, gridFrame, new Color(8, 12, 16, 255), new Color(46, 60, 70, 255), 1);

            // 3. Flanges externos de Entrada (IN) e Saída do Reator (OUT)
            DrawInletOutletManifolds(sb, _gridRect);

            // 4. Renderiza cada célula 7x7 e sua tubulação
            for (int i = 0; i < TotalCells; i++)
            {
                DrawPipeTile(sb, i, mousePos);
            }
        }

        private void DrawInletOutletManifolds(SpriteBatch sb, Rectangle gridRect)
        {
            int inletIdx = _inletRow * GridSize;
            int outletIdx = _outletRow * GridSize + (GridSize - 1);

            Rectangle inletCell = _cellRects[inletIdx];
            Rectangle outletCell = _cellRects[outletIdx];

            int flangeW = Math.Max(Si(12), Si(16));
            int flangeH = Math.Max(Si(12), (int)(inletCell.Height * 0.72f));

            // Coletor de Entrada (Esquerda -> sempre pressurizado em ciano/verde)
            var inRect = new Rectangle(
                gridRect.X - flangeW - 2,
                inletCell.Center.Y - flangeH / 2,
                flangeW,
                flangeH);

            Color activeCoolant = _isCircuitConnected
                ? MinigameRenderHelpers.NominalGreen
                : MinigameRenderHelpers.CyanTelemetry;

            MinigameRenderHelpers.DrawPanelBox(sb, inRect, new Color(18, 36, 44, 255), activeCoolant, 1);

            // Duto de conexão da flange IN até a borda da grade
            int ductH = Math.Max(4, (int)(inletCell.Height * 0.34f));
            GUI.DrawRectangle(
                sb,
                new Rectangle(inRect.Right - 1, inletCell.Center.Y - ductH / 2, 4, ductH),
                activeCoolant,
                isFilled: true);

            MinigameRenderHelpers.DrawCenteredText(
                sb,
                "IN",
                inRect.Center.ToVector2(),
                Color.White,
                0.46f * Scale);

            // Coletor de Saída do Núcleo (Direita)
            var outRect = new Rectangle(
                gridRect.Right + 2,
                outletCell.Center.Y - flangeH / 2,
                flangeW,
                flangeH);

            Color outBorder = _isCircuitConnected
                ? MinigameRenderHelpers.NominalGreen
                : MinigameRenderHelpers.AmberAlert;
            Color outFill = _isCircuitConnected
                ? new Color(20, 56, 38, 255)
                : new Color(36, 26, 20, 255);

            MinigameRenderHelpers.DrawPanelBox(sb, outRect, outFill, outBorder, 1);

            GUI.DrawRectangle(
                sb,
                new Rectangle(outRect.X - 3, outletCell.Center.Y - ductH / 2, 4, ductH),
                _isCircuitConnected ? MinigameRenderHelpers.NominalGreen : new Color(56, 70, 80, 255),
                isFilled: true);

            MinigameRenderHelpers.DrawCenteredText(
                sb,
                "OUT",
                outRect.Center.ToVector2(),
                outBorder,
                0.42f * Scale);
        }

        private void DrawPipeTile(SpriteBatch sb, int index, Vector2 mousePos)
        {
            Rectangle cell = _cellRects[index];
            bool locked = _isLocked[index];
            bool pressurized = _isPressurized[index];
            bool hovered = !locked && !_isCircuitConnected && UiGeometry.ContainsPoint(cell, mousePos);

            // Fundo recuado da célula
            Color bgCol = locked
                ? new Color(17, 22, 27, 255)
                : (hovered ? new Color(20, 30, 38, 255) : new Color(11, 16, 21, 255));
            Color borderCol = hovered
                ? MinigameRenderHelpers.CyanTelemetry * 0.75f
                : new Color(28, 38, 46, 255);

            GUI.DrawRectangle(sb, cell, bgCol, isFilled: true);
            GUI.DrawRectangle(sb, cell, borderCol, isFilled: false);

            // Parafusos de travamento nos 4 cantos se for uma peça-âncora fixa
            if (locked && _circleTex != null)
            {
                Color clampCol = new Color(152, 118, 68, 220);
                float r = S(1.3f);
                DrawFilledCircle(sb, _circleTex, new Vector2(cell.Left + 3, cell.Top + 3), r, clampCol);
                DrawFilledCircle(sb, _circleTex, new Vector2(cell.Right - 3, cell.Top + 3), r, clampCol);
                DrawFilledCircle(sb, _circleTex, new Vector2(cell.Left + 3, cell.Bottom - 3), r, clampCol);
                DrawFilledCircle(sb, _circleTex, new Vector2(cell.Right - 3, cell.Bottom - 3), r, clampCol);
            }

            byte mask = _pipeMasks[index];
            if (mask == 0 || _pixelTex == null)
            {
                return;
            }

            Vector2 center = cell.Center.ToVector2();
            float halfSpan = cell.Width * 0.5f;
            float rotOffset = _visualAngleOffset[index];
            bool isRotated = MathF.Abs(rotOffset) > 0.0001f;

            float outerThick = Math.Max(6f, cell.Width * 0.44f);
            float innerThick = Math.Max(3f, outerThick * 0.50f);
            float flangeThick = outerThick + S(2.4f);
            float flangeLen = Math.Max(2f, S(2.4f));

            Color casingColor = locked
                ? new Color(118, 98, 68, 255)
                : (hovered ? new Color(96, 116, 132, 255) : new Color(72, 88, 102, 255));
            Color casingHighlight = Color.Lerp(casingColor, Color.White, 0.28f);

            Color coolantBase = _isCircuitConnected
                ? MinigameRenderHelpers.NominalGreen
                : MinigameRenderHelpers.CyanTelemetry;

            // Pulso animado viajando ao longo do fluxo pressurizado
            float flowWave = 0.78f + 0.22f * MathF.Sin(_animTime * 7.5f - _flowDepth[index] * 0.75f);
            Color boreColor = pressurized
                ? coolantBase * flowWave
                : new Color(16, 22, 28, 255);

            float flangeOffset = Math.Max(1f, halfSpan - flangeLen);

            for (int d = 0; d < 4; d++)
            {
                byte dir = (byte)(1 << d);
                if ((mask & dir) == 0)
                {
                    continue;
                }

                float baseAngle;
                Vector2 dirVec;
                switch (d)
                {
                    case 0:
                        baseAngle = -MathHelper.PiOver2;
                        dirVec = isRotated ? default : new Vector2(0f, -1f);
                        break;
                    case 1:
                        baseAngle = 0f;
                        dirVec = isRotated ? default : new Vector2(1f, 0f);
                        break;
                    case 2:
                        baseAngle = MathHelper.PiOver2;
                        dirVec = isRotated ? default : new Vector2(0f, 1f);
                        break;
                    default:
                        baseAngle = MathHelper.Pi;
                        dirVec = isRotated ? default : new Vector2(-1f, 0f);
                        break;
                }

                float angle = baseAngle + rotOffset;
                if (isRotated)
                {
                    dirVec = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
                }

                // Carcaça metálica do braço
                DrawRotatedSegment(sb, center, angle, halfSpan, outerThick, casingColor);
                DrawRotatedSegment(sb, center, angle, halfSpan, outerThick * 0.76f, casingHighlight * 0.35f);

                // Flange na borda do segmento
                Vector2 flangePos = center + dirVec * flangeOffset;
                DrawRotatedSegment(sb, flangePos, angle, flangeLen, flangeThick, casingHighlight);

                // Canal interno (fluido refrigerante ou vazio)
                DrawRotatedSegment(sb, center, angle, halfSpan, innerThick, boreColor);
            }

            // Hub central da junção
            if (_circleTex != null)
            {
                DrawFilledCircle(sb, _circleTex, center, outerThick * 0.54f, casingColor);
                DrawFilledCircle(sb, _circleTex, center, innerThick * 0.56f, boreColor);

                // Rebite central metálico
                float rivetR = Math.Max(1.2f, innerThick * 0.22f);
                DrawFilledCircle(
                    sb,
                    _circleTex,
                    center,
                    rivetR,
                    pressurized ? Color.White * 0.85f : new Color(46, 58, 68, 255));
            }
        }

        private static void DrawRotatedSegment(
            SpriteBatch sb,
            Vector2 start,
            float angle,
            float length,
            float thickness,
            Color color)
        {
            if (_pixelTex == null || length <= 0.1f || thickness <= 0.1f)
            {
                return;
            }

            sb.Draw(
                _pixelTex,
                start,
                null,
                color,
                angle,
                new Vector2(0f, 0.5f),
                new Vector2(length, thickness),
                SpriteEffects.None,
                0f);
        }

        private static void DrawFilledCircle(SpriteBatch sb, Texture2D circle, Vector2 center, float radius, Color color)
        {
            if (radius <= 0.1f)
            {
                return;
            }

            float scale = (radius * 2f) / circle.Width;
            sb.Draw(
                circle,
                center,
                null,
                color,
                0f,
                new Vector2(circle.Width * 0.5f, circle.Height * 0.5f),
                scale,
                SpriteEffects.None,
                0f);
        }

        private static void EnsureRenderTextures()
        {
            _pixelTex = SharedTextureCache.GetPixelTexture();
            _circleTex = SharedTextureCache.GetCircleTexture(premultiplied: false);
        }

        private void EnsureLayout(Rectangle canvas)
        {
            float currentScale = Scale;
            if (canvas == _lastLayoutCanvas && MathF.Abs(currentScale - _lastLayoutScale) < 0.0001f)
            {
                return;
            }

            _lastLayoutCanvas = canvas;
            _lastLayoutScale = currentScale;

            int padX = Si(8);
            int topOffset = Si(26);
            int bottomPad = Si(5);

            _housingRect = new Rectangle(
                canvas.X + padX,
                canvas.Y + topOffset,
                Math.Max(0, canvas.Width - padX * 2),
                Math.Max(Si(90), canvas.Height - topOffset - bottomPad));

            // Reserva espaço lateral para os coletores IN (esquerda) e OUT (direita)
            int flangeReserve = Si(24) * 2;
            int availW = Math.Max(Si(70), _housingRect.Width - flangeReserve);
            int availH = Math.Max(Si(70), _housingRect.Height - Si(8));

            int cellSize = Math.Max(Si(12), Math.Min(availW / GridSize, availH / GridSize));
            int gridW = cellSize * GridSize;
            int gridH = cellSize * GridSize;

            int gridX = _housingRect.Center.X - gridW / 2;
            int gridY = _housingRect.Center.Y - gridH / 2;
            _gridRect = new Rectangle(gridX, gridY, gridW, gridH);

            for (int r = 0; r < GridSize; r++)
            {
                for (int c = 0; c < GridSize; c++)
                {
                    int idx = r * GridSize + c;
                    _cellRects[idx] = new Rectangle(
                        gridX + c * cellSize,
                        gridY + r * cellSize,
                        cellSize,
                        cellSize);
                }
            }
        }
    }
}
#endif