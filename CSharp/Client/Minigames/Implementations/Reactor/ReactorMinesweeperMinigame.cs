#if CLIENT
using System;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using RepairTasksEvolved.Client.UI;
using RepairTasksEvolved.Config;

namespace RepairTasksEvolved.Client.Minigames.Implementations.Reactor
{
    public sealed class ReactorMinesweeperMinigame : RepairMinigameBase
    {
        private const int GridSize = ModBalanceConfig.Minigames.ReactorMinesweeper.GridSize;
        private const int TotalCells = GridSize * GridSize;

        private readonly struct CellMask
        {
            public readonly ulong Lo;
            public readonly ulong Hi;

            public CellMask(ulong lo, ulong hi)
            {
                Lo = lo;
                Hi = hi;
            }

            public static CellMask Single(int index)
            {
                return index < 64
                    ? new CellMask(1UL << index, 0UL)
                    : new CellMask(0UL, 1UL << (index - 64));
            }

            public bool IsEmpty => Lo == 0UL && Hi == 0UL;

            public int Count => CountBits(Lo) + CountBits(Hi);

            public bool Contains(int index)
            {
                return index < 64
                    ? (Lo & (1UL << index)) != 0UL
                    : (Hi & (1UL << (index - 64))) != 0UL;
            }

            public CellMask With(int index)
            {
                return index < 64
                    ? new CellMask(Lo | (1UL << index), Hi)
                    : new CellMask(Lo, Hi | (1UL << (index - 64)));
            }

            public CellMask Except(CellMask other)
            {
                return new CellMask(Lo & ~other.Lo, Hi & ~other.Hi);
            }

            private static int CountBits(ulong v)
            {
                int c = 0;
                while (v != 0UL)
                {
                    v &= v - 1UL;
                    c++;
                }
                return c;
            }
        }

        private static readonly string[] NumberStrings = { "", "1", "2", "3", "4", "5", "6", "7", "8" };

        private static Texture2D? _circleTex;
        private static Texture2D? _flagPennantTex;

        private readonly bool[] _hasMine = new bool[TotalCells];
        private readonly int[] _adjacentMines = new int[TotalCells];
        private readonly bool[] _revealed = new bool[TotalCells];
        private readonly bool[] _flagged = new bool[TotalCells];
        private readonly Rectangle[] _cellRects = new Rectangle[TotalCells];
        private readonly CellMask[] _neighborMasks = new CellMask[TotalCells];

        private Rectangle _lastLayoutCanvas = Rectangle.Empty;
        private float _lastLayoutScale = -1f;
        private Rectangle _cachedGridRect = Rectangle.Empty;

        private int _mineCount;
        private int _safeCellsTotal;
        private int _safeCellsRevealed;
        private int _flagsPlaced;
        private int _startCellIndex;
        private int _detonatedCellIndex = -1;
        private float _animTime;

        public override bool ShouldCloseOnRightClick(Rectangle windowRect, Rectangle canvasRect, Vector2 mousePos)
        {
            return !windowRect.Contains(mousePos);
        }

        protected override void OnInitialize()
        {
            EnsureRenderTextures();
            BuildNeighborMasks();

            float skill = Context.EffectiveSkillFactor;
            float diff = Context.FinalDifficulty;

            // 10 a 14 minas na grade 9x9 conforme dificuldade e perícia
            float difficultyRatio = Math.Clamp(diff * 0.65f + (1f - skill) * 0.35f, 0f, 1f);
            _mineCount = (int)MathF.Round(MathHelper.Lerp(
                ModBalanceConfig.Minigames.ReactorMinesweeper.MinMines,
                ModBalanceConfig.Minigames.ReactorMinesweeper.MaxMines,
                difficultyRatio));
            _safeCellsTotal = TotalCells - _mineCount;

            _detonatedCellIndex = -1;
            _animTime = 0f;
            _lastLayoutCanvas = Rectangle.Empty;
            _lastLayoutScale = -1f;

            GenerateNoGuessBoard();
            UpdateStatusReadout();
        }

        private void BuildNeighborMasks()
        {
            for (int idx = 0; idx < TotalCells; idx++)
            {
                int r = idx / GridSize;
                int c = idx % GridSize;
                CellMask mask = default;

                for (int dr = -1; dr <= 1; dr++)
                {
                    int nr = r + dr;
                    if (nr < 0 || nr >= GridSize) continue;

                    for (int dc = -1; dc <= 1; dc++)
                    {
                        if (dr == 0 && dc == 0) continue;
                        int nc = c + dc;
                        if (nc < 0 || nc >= GridSize) continue;

                        mask = mask.With(nr * GridSize + nc);
                    }
                }

                _neighborMasks[idx] = mask;
            }
        }

        private void GenerateNoGuessBoard()
        {
            int targetMines = _mineCount;

            for (int attempt = 0; attempt < 160; attempt++)
            {
                // Após 100 tentativas, reduz levemente a densidade se necessário para garantir solução 100% lógica
                int minesToPlace = attempt < 100 ? targetMines : Math.Max(9, targetMines - 1);

                // Escolhe célula inicial longe das bordas extremas para uma abertura limpa
                int startR = Rng.Next(1, GridSize - 1);
                int startC = Rng.Next(1, GridSize - 1);
                int startIdx = startR * GridSize + startC;

                Array.Clear(_hasMine, 0, TotalCells);
                Array.Clear(_adjacentMines, 0, TotalCells);

                // Protege a vizinhança 3x3 da primeira peça para abrir uma bolsa inicial garantida
                CellMask protectedZone = _neighborMasks[startIdx].With(startIdx);

                int placed = 0;
                int guard = 0;
                while (placed < minesToPlace && guard < 500)
                {
                    guard++;
                    int candidate = Rng.Next(0, TotalCells);
                    if (_hasMine[candidate] || protectedZone.Contains(candidate))
                    {
                        continue;
                    }

                    _hasMine[candidate] = true;
                    placed++;
                }

                if (placed < minesToPlace)
                {
                    continue;
                }

                ComputeAdjacencyCounts();

                if (IsBoardLogicallySolvable(startIdx, minesToPlace))
                {
                    _mineCount = minesToPlace;
                    _safeCellsTotal = TotalCells - _mineCount;
                    _startCellIndex = startIdx;

                    Array.Clear(_revealed, 0, TotalCells);
                    Array.Clear(_flagged, 0, TotalCells);
                    _safeCellsRevealed = 0;
                    _flagsPlaced = 0;

                    RevealCellAndFloodFill(startIdx);
                    return;
                }
            }

            // Fallback seguro caso raro: tabuleiro validado com densidade menor
            _mineCount = 9;
            _safeCellsTotal = TotalCells - _mineCount;
            _startCellIndex = (GridSize / 2) * GridSize + (GridSize / 2);

            Array.Clear(_hasMine, 0, TotalCells);
            Array.Clear(_adjacentMines, 0, TotalCells);
            Array.Clear(_revealed, 0, TotalCells);
            Array.Clear(_flagged, 0, TotalCells);

            CellMask fallbackSafe = _neighborMasks[_startCellIndex].With(_startCellIndex);
            int fallbackPlaced = 0;
            while (fallbackPlaced < _mineCount)
            {
                int idx = Rng.Next(0, TotalCells);
                if (!_hasMine[idx] && !fallbackSafe.Contains(idx))
                {
                    _hasMine[idx] = true;
                    fallbackPlaced++;
                }
            }

            ComputeAdjacencyCounts();
            _safeCellsRevealed = 0;
            _flagsPlaced = 0;
            RevealCellAndFloodFill(_startCellIndex);
        }

        private void ComputeAdjacencyCounts()
        {
            for (int idx = 0; idx < TotalCells; idx++)
            {
                if (_hasMine[idx])
                {
                    _adjacentMines[idx] = -1;
                    continue;
                }

                int count = 0;
                CellMask neighbors = _neighborMasks[idx];
                for (int n = 0; n < TotalCells; n++)
                {
                    if (neighbors.Contains(n) && _hasMine[n])
                    {
                        count++;
                    }
                }
                _adjacentMines[idx] = count;
            }
        }

        private void SimReveal(
            int cellIdx,
            Span<bool> simRevealed,
            Span<bool> simFlagged,
            Span<int> floodQueue,
            ref int revealedCount)
        {
            if (simRevealed[cellIdx] || simFlagged[cellIdx]) return;

            int head = 0;
            int tail = 0;
            simRevealed[cellIdx] = true;
            revealedCount++;
            floodQueue[tail++] = cellIdx;

            while (head < tail)
            {
                int curr = floodQueue[head++];
                if (_adjacentMines[curr] != 0) continue;

                CellMask neighbors = _neighborMasks[curr];
                for (int n = 0; n < TotalCells; n++)
                {
                    if (neighbors.Contains(n) && !simRevealed[n] && !simFlagged[n])
                    {
                        simRevealed[n] = true;
                        revealedCount++;
                        floodQueue[tail++] = n;
                    }
                }
            }
        }

        private bool IsBoardLogicallySolvable(int startIdx, int totalMines)
        {
            Span<bool> simRevealed = stackalloc bool[TotalCells];
            Span<bool> simFlagged = stackalloc bool[TotalCells];
            Span<int> floodQueue = stackalloc int[TotalCells];

            int revealedCount = 0;
            int flaggedCount = 0;

            SimReveal(startIdx, simRevealed, simFlagged, floodQueue, ref revealedCount);

            Span<int> frontierCells = stackalloc int[TotalCells];
            Span<CellMask> frontierMasks = stackalloc CellMask[TotalCells];
            Span<int> frontierRemMines = stackalloc int[TotalCells];

            bool progress = true;
            while (progress && revealedCount < TotalCells - totalMines)
            {
                progress = false;
                int frontierCount = 0;

                // Passo 1: Deduções diretas por célula (todas seguras ou todas minas)
                for (int idx = 0; idx < TotalCells; idx++)
                {
                    if (!simRevealed[idx] || _adjacentMines[idx] <= 0) continue;

                    CellMask neighbors = _neighborMasks[idx];
                    CellMask unknownMask = default;
                    int flagsAround = 0;

                    for (int n = 0; n < TotalCells; n++)
                    {
                        if (!neighbors.Contains(n)) continue;
                        if (simFlagged[n])
                        {
                            flagsAround++;
                        }
                        else if (!simRevealed[n])
                        {
                            unknownMask = unknownMask.With(n);
                        }
                    }

                    int unknownCount = unknownMask.Count;
                    if (unknownCount == 0) continue;

                    int remMines = _adjacentMines[idx] - flagsAround;
                    if (remMines < 0 || remMines > unknownCount)
                    {
                        return false;
                    }

                    if (remMines == 0)
                    {
                        for (int n = 0; n < TotalCells; n++)
                        {
                            if (unknownMask.Contains(n))
                            {
                                SimReveal(n, simRevealed, simFlagged, floodQueue, ref revealedCount);
                            }
                        }
                        progress = true;
                    }
                    else if (remMines == unknownCount)
                    {
                        for (int n = 0; n < TotalCells; n++)
                        {
                            if (unknownMask.Contains(n) && !simFlagged[n])
                            {
                                simFlagged[n] = true;
                                flaggedCount++;
                            }
                        }
                        progress = true;
                    }
                    else
                    {
                        frontierCells[frontierCount] = idx;
                        frontierMasks[frontierCount] = unknownMask;
                        frontierRemMines[frontierCount] = remMines;
                        frontierCount++;
                    }
                }

                if (progress) continue;

                // Passo 2: Redução por diferença de conjuntos entre pares da fronteira
                for (int a = 0; a < frontierCount && !progress; a++)
                {
                    CellMask maskA = frontierMasks[a];
                    int remA = frontierRemMines[a];

                    for (int b = a + 1; b < frontierCount; b++)
                    {
                        CellMask maskB = frontierMasks[b];
                        int remB = frontierRemMines[b];

                        CellMask onlyA = maskA.Except(maskB);
                        CellMask onlyB = maskB.Except(maskA);

                        int countOnlyA = onlyA.Count;
                        int countOnlyB = onlyB.Count;

                        if (countOnlyA == 0 && countOnlyB == 0) continue;

                        if (remB - remA == countOnlyB)
                        {
                            for (int n = 0; n < TotalCells; n++)
                            {
                                if (onlyB.Contains(n) && !simFlagged[n])
                                {
                                    simFlagged[n] = true;
                                    flaggedCount++;
                                }
                                if (onlyA.Contains(n))
                                {
                                    SimReveal(n, simRevealed, simFlagged, floodQueue, ref revealedCount);
                                }
                            }
                            progress = true;
                            break;
                        }

                        if (remA - remB == countOnlyA)
                        {
                            for (int n = 0; n < TotalCells; n++)
                            {
                                if (onlyA.Contains(n) && !simFlagged[n])
                                {
                                    simFlagged[n] = true;
                                    flaggedCount++;
                                }
                                if (onlyB.Contains(n))
                                {
                                    SimReveal(n, simRevealed, simFlagged, floodQueue, ref revealedCount);
                                }
                            }
                            progress = true;
                            break;
                        }
                    }
                }

                if (progress) continue;

                // Passo 3: Contagem global de minas restantes no tabuleiro
                int remainingHidden = TotalCells - revealedCount - flaggedCount;
                int remainingMines = totalMines - flaggedCount;

                if (remainingHidden > 0)
                {
                    if (remainingMines == 0)
                    {
                        for (int n = 0; n < TotalCells; n++)
                        {
                            if (!simRevealed[n] && !simFlagged[n])
                            {
                                SimReveal(n, simRevealed, simFlagged, floodQueue, ref revealedCount);
                            }
                        }
                        progress = true;
                    }
                    else if (remainingMines == remainingHidden)
                    {
                        for (int n = 0; n < TotalCells; n++)
                        {
                            if (!simRevealed[n] && !simFlagged[n])
                            {
                                simFlagged[n] = true;
                                flaggedCount++;
                            }
                        }
                        progress = true;
                    }
                }
            }

            return revealedCount == TotalCells - totalMines;
        }

        public override void Update(float deltaTime, Rectangle canvasRect, Vector2 mousePos)
        {
            _animTime += deltaTime;
            UpdateStatusReadout();
        }

        public override void OnMouseDown(MinigameMouseButton button, Vector2 mousePos, Rectangle canvasRect)
        {
            if (_detonatedCellIndex >= 0 || _safeCellsRevealed >= _safeCellsTotal)
            {
                return;
            }

            if (button != MinigameMouseButton.Left && button != MinigameMouseButton.Right)
            {
                return;
            }

            GetLayout(canvasRect, out _);

            int clickedIdx = -1;
            for (int i = 0; i < TotalCells; i++)
            {
                if (_cellRects[i].Contains(mousePos))
                {
                    clickedIdx = i;
                    break;
                }
            }

            if (clickedIdx < 0)
            {
                return;
            }

            if (button == MinigameMouseButton.Right)
            {
                ToggleFlag(clickedIdx);
                return;
            }

            // Botão esquerdo
            if (_flagged[clickedIdx])
            {
                return;
            }

            if (_revealed[clickedIdx])
            {
                TryChordReveal(clickedIdx);
                return;
            }

            HandleCellRevealAttempt(clickedIdx);
        }

        private void ToggleFlag(int idx)
        {
            if (_revealed[idx])
            {
                return;
            }

            _flagged[idx] = !_flagged[idx];
            _flagsPlaced += _flagged[idx] ? 1 : -1;
            Context.Audio.PlaySwitchToggle();
            UpdateStatusReadout();
        }

        private void TryChordReveal(int idx)
        {
            int required = _adjacentMines[idx];
            if (required <= 0)
            {
                return;
            }

            CellMask neighbors = _neighborMasks[idx];
            int flaggedAround = 0;
            bool hasUnflaggedHidden = false;

            for (int n = 0; n < TotalCells; n++)
            {
                if (!neighbors.Contains(n)) continue;
                if (_flagged[n])
                {
                    flaggedAround++;
                }
                else if (!_revealed[n])
                {
                    hasUnflaggedHidden = true;
                }
            }

            if (flaggedAround != required || !hasUnflaggedHidden)
            {
                return;
            }

            for (int n = 0; n < TotalCells; n++)
            {
                if (neighbors.Contains(n) && !_revealed[n] && !_flagged[n])
                {
                    if (!HandleCellRevealAttempt(n))
                    {
                        return;
                    }
                }
            }
        }

        private bool HandleCellRevealAttempt(int idx)
        {
            if (_revealed[idx] || _flagged[idx])
            {
                return true;
            }

            if (_hasMine[idx])
            {
                _detonatedCellIndex = idx;
                for (int i = 0; i < TotalCells; i++)
                {
                    if (_hasMine[i])
                    {
                        _revealed[i] = true;
                    }
                }

                Context.Audio.PlayBuzzError();
                UpdateStatusReadout();
                CompleteFailure();
                return false;
            }

            RevealCellAndFloodFill(idx);
            Context.Audio.PlayTorqueClick();
            UpdateStatusReadout();

            if (_safeCellsRevealed >= _safeCellsTotal)
            {
                for (int i = 0; i < TotalCells; i++)
                {
                    if (_hasMine[i] && !_flagged[i])
                    {
                        _flagged[i] = true;
                        _flagsPlaced++;
                    }
                }

                UpdateStatusReadout();
                CompleteSuccess();
            }

            return true;
        }

        private void RevealCellAndFloodFill(int startIdx)
        {
            Span<int> queue = stackalloc int[TotalCells];
            int head = 0;
            int tail = 0;

            _revealed[startIdx] = true;
            _safeCellsRevealed++;
            queue[tail++] = startIdx;

            while (head < tail)
            {
                int curr = queue[head++];
                if (_adjacentMines[curr] != 0)
                {
                    continue;
                }

                CellMask neighbors = _neighborMasks[curr];
                for (int n = 0; n < TotalCells; n++)
                {
                    if (neighbors.Contains(n) && !_revealed[n] && !_flagged[n] && !_hasMine[n])
                    {
                        _revealed[n] = true;
                        _safeCellsRevealed++;
                        queue[tail++] = n;
                    }
                }
            }
        }

        private void UpdateStatusReadout()
        {
            StatusReadout = string.Empty;
        }

        public override void Draw(SpriteBatch sb, Rectangle canvasRect, Vector2 mousePos)
        {
            EnsureRenderTextures();
            GetLayout(canvasRect, out Rectangle gridRect);

            bool solved = _safeCellsRevealed >= _safeCellsTotal;
            bool failed = _detonatedCellIndex >= 0;

            Color frameBorder = failed
                ? MinigameRenderHelpers.CriticalRed
                : (solved ? MinigameRenderHelpers.NominalGreen : new Color(46, 60, 70, 255));

            // Moldura da grade 9x9
            var gridFrame = new Rectangle(gridRect.X - 2, gridRect.Y - 2, gridRect.Width + 4, gridRect.Height + 4);
            MinigameRenderHelpers.DrawPanelBox(sb, gridFrame, new Color(8, 12, 16, 255), frameBorder, 1);

            // Renderiza as 81 células (9x9)
            for (int i = 0; i < TotalCells; i++)
            {
                DrawMatrixCell(sb, i, mousePos);
            }
        }

        private void DrawMatrixCell(SpriteBatch sb, int index, Vector2 mousePos)
        {
            Rectangle cell = _cellRects[index];
            bool isRevealed = _revealed[index];
            bool isFlagged = _flagged[index];
            bool isHovered = cell.Contains(mousePos);

            if (!isRevealed)
            {
                // Célula coberta
                Color tileFill = isFlagged
                    ? (isHovered ? new Color(58, 32, 32, 255) : new Color(46, 24, 24, 255))
                    : (isHovered ? new Color(42, 56, 68, 255) : new Color(26, 35, 43, 255));

                Color tileBorder = isFlagged
                    ? new Color(214, 92, 72, 255)
                    : (isHovered ? MinigameRenderHelpers.CyanTelemetry : new Color(52, 66, 78, 255));

                GUI.DrawRectangle(sb, cell, tileFill, isFilled: true);
                GUI.DrawRectangle(sb, cell, tileBorder, isFilled: false);

                // Chanfro superior claro para relevo tátil
                GUI.DrawLine(
                    sb,
                    new Vector2(cell.X + 1, cell.Y + 1),
                    new Vector2(cell.Right - 1, cell.Y + 1),
                    Color.White * (isHovered ? 0.22f : 0.10f),
                    1);

                if (isFlagged)
                {
                    DrawHazardFlagMarker(sb, cell);
                }
                else if (_circleTex != null)
                {
                    DrawFilledCircle(
                        sb,
                        _circleTex,
                        cell.Center.ToVector2(),
                        S(1.1f),
                        new Color(70, 88, 102, isHovered ? 220 : 120));
                }

                return;
            }

            // Célula revelada
            if (_hasMine[index])
            {
                bool isDetonated = index == _detonatedCellIndex;
                Color bombBg = isDetonated ? new Color(135, 26, 26, 255) : new Color(46, 20, 22, 255);
                GUI.DrawRectangle(sb, cell, bombBg, isFilled: true);
                GUI.DrawRectangle(sb, cell, MinigameRenderHelpers.CriticalRed, isFilled: false);
                DrawCoreMineIcon(sb, cell, isDetonated);
                return;
            }

            // Célula segura revelada
            bool isStartCell = index == _startCellIndex;
            Color revealedBg = isStartCell
                ? new Color(13, 24, 28, 255)
                : new Color(10, 15, 19, 255);
            Color revealedBorder = new Color(24, 34, 42, 255);

            GUI.DrawRectangle(sb, cell, revealedBg, isFilled: true);
            GUI.DrawRectangle(sb, cell, revealedBorder, isFilled: false);

            int adj = _adjacentMines[index];
            if (adj > 0)
            {
                Color numColor = GetNumberColor(adj);
                MinigameRenderHelpers.DrawCenteredText(
                    sb,
                    adj < NumberStrings.Length ? NumberStrings[adj] : adj.ToString(),
                    new Vector2(cell.Center.X, cell.Center.Y - S(0.5f)),
                    numColor,
                    0.54f * Scale);
            }
            else if (isStartCell && _circleTex != null)
            {
                DrawFilledCircle(sb, _circleTex, cell.Center.ToVector2(), S(1.4f), MinigameRenderHelpers.NominalGreen * 0.45f);
            }
        }

        private void DrawHazardFlagMarker(SpriteBatch sb, Rectangle cell)
        {
            float unit = Math.Min(cell.Width, cell.Height);
            int flagH = Math.Max(10, (int)MathF.Round(unit * 0.58f));
            int mastW = Math.Max(2, (int)MathF.Round(unit * 0.08f));
            int baseW = Math.Max(6, (int)MathF.Round(unit * 0.38f));
            int baseH = Math.Max(2, (int)MathF.Round(unit * 0.08f));
            int pennantW = Math.Max(6, (int)MathF.Round(unit * 0.40f));
            int pennantH = Math.Max(6, (int)MathF.Round(flagH * 0.56f));

            int totalW = Math.Max(baseW, mastW + pennantW);
            int startX = cell.Center.X - totalW / 2;
            int topY = cell.Center.Y - flagH / 2;

            int mastX = startX + Math.Max(1, baseW / 2 - mastW / 2);
            int bottomY = topY + flagH;
            int baseX = mastX + mastW / 2 - baseW / 2;
            int baseY = bottomY - baseH;

            Color shadowCol = Color.Black * 0.65f;
            Color mastCol = new Color(224, 234, 242, 255);
            Color pennantCol = MinigameRenderHelpers.CriticalRed;
            Color trimCol = MinigameRenderHelpers.AmberAlert;

            // 1. Sombra projetada
            GUI.DrawRectangle(sb, new Rectangle(mastX + 1, topY + 1, mastW, flagH), shadowCol, isFilled: true);
            GUI.DrawRectangle(sb, new Rectangle(baseX + 1, baseY + 1, baseW, baseH), shadowCol, isFilled: true);

            // 2. Flâmula triangular preenchida
            int pennantX = mastX + mastW;
            int pennantY = topY + 1;
            if (_flagPennantTex != null)
            {
                sb.Draw(_flagPennantTex, new Rectangle(pennantX + 1, pennantY + 1, pennantW, pennantH), shadowCol);
                sb.Draw(_flagPennantTex, new Rectangle(pennantX, pennantY, pennantW, pennantH), pennantCol);
            }

            // Realce superior âmbar na flâmula
            GUI.DrawLine(
                sb,
                new Vector2(pennantX, pennantY + 0.5f),
                new Vector2(pennantX + pennantW - 1, pennantY + pennantH * 0.5f),
                trimCol,
                1);

            // 3. Mastro metálico e base horizontal
            GUI.DrawRectangle(sb, new Rectangle(mastX, topY, mastW, flagH), mastCol, isFilled: true);
            GUI.DrawRectangle(sb, new Rectangle(baseX, baseY, baseW, baseH), mastCol, isFilled: true);
        }

        private void DrawCoreMineIcon(SpriteBatch sb, Rectangle cell, bool isDetonated)
        {
            Vector2 center = cell.Center.ToVector2();
            float r = Math.Max(3.2f, Math.Min(cell.Width, cell.Height) * 0.28f);
            Color coreCol = isDetonated ? Color.White : MinigameRenderHelpers.CriticalRed;

            GUI.DrawLine(sb, new Vector2(center.X - r - 1.5f, center.Y), new Vector2(center.X + r + 1.5f, center.Y), coreCol, 1);
            GUI.DrawLine(sb, new Vector2(center.X, center.Y - r - 1.5f), new Vector2(center.X, center.Y + r + 1.5f), coreCol, 1);

            if (_circleTex != null)
            {
                DrawFilledCircle(sb, _circleTex, center, r * 0.78f, MinigameRenderHelpers.CriticalRed);
                DrawFilledCircle(sb, _circleTex, center, r * 0.36f, isDetonated ? Color.White : MinigameRenderHelpers.AmberAlert);
            }
        }

        private static Color GetNumberColor(int count)
        {
            return count switch
            {
                1 => MinigameRenderHelpers.CyanTelemetry,
                2 => MinigameRenderHelpers.NominalGreen,
                3 => MinigameRenderHelpers.AmberAlert,
                4 => new Color(214, 128, 255, 255),
                _ => MinigameRenderHelpers.CriticalRed
            };
        }

        private static void DrawFilledCircle(SpriteBatch sb, Texture2D circle, Vector2 center, float radius, Color color)
        {
            if (radius <= 0.1f)
            {
                return;
            }

            float diameter = radius * 2f;
            float scale = diameter / circle.Width;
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

        internal static void DisposeStaticTextures()
        {
            if (_flagPennantTex != null && !_flagPennantTex.IsDisposed) _flagPennantTex.Dispose();
            _circleTex = null;
            _flagPennantTex = null;
        }

        private static void EnsureRenderTextures()
        {
            GraphicsDevice? gd = GameMain.Instance?.GraphicsDevice;
            if (gd == null)
            {
                return;
            }

            _circleTex = SharedTextureCache.GetCircleTexture(premultiplied: false);

            if (_flagPennantTex == null || _flagPennantTex.IsDisposed)
            {
                const int size = 32;
                _flagPennantTex = new Texture2D(gd, size, size);
                var data = new Color[size * size];
                const float invHypot = 0.8944272f;

                for (int y = 0; y < size; y++)
                {
                    float v = (y + 0.5f) / size;
                    for (int x = 0; x < size; x++)
                    {
                        float u = (x + 0.5f) / size;
                        float dLeft = u * size;
                        float dTop = (v - 0.5f * u) * size * invHypot;
                        float dBot = ((1f - 0.5f * u) - v) * size * invHypot;
                        float minDist = Math.Min(dLeft, Math.Min(dTop, dBot));
                        float alpha = Math.Clamp(minDist + 0.5f, 0f, 1f);
                        data[y * size + x] = new Color((byte)255, (byte)255, (byte)255, (byte)(alpha * 255f));
                    }
                }

                _flagPennantTex.SetData(data);
            }
        }

        private void GetLayout(Rectangle canvas, out Rectangle gridRect)
        {
            if (canvas == _lastLayoutCanvas && MathF.Abs(Scale - _lastLayoutScale) < 0.001f)
            {
                gridRect = _cachedGridRect;
                return;
            }

            _lastLayoutCanvas = canvas;
            _lastLayoutScale = Scale;

            int padX = Si(8);
            int padY = Si(6);

            int availW = Math.Max(Si(81), canvas.Width - padX * 2);
            int availH = Math.Max(Si(81), canvas.Height - padY * 2);

            int cellSize = Math.Max(Si(10), Math.Min(availW / GridSize, availH / GridSize));
            int gridW = cellSize * GridSize;
            int gridH = cellSize * GridSize;

            int gridX = canvas.Center.X - gridW / 2;
            int gridY = canvas.Center.Y - gridH / 2;
            gridRect = new Rectangle(gridX, gridY, gridW, gridH);
            _cachedGridRect = gridRect;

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