#if CLIENT
using System;
using System.Collections.Generic;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using RepairTasksEvolved.Client.UI;

namespace RepairTasksEvolved.Client.Minigames.Implementations.LargePump
{
    public sealed class LargePumpPipeGrid4x4Minigame : RepairMinigameBase
    {
        private const int GridSize = 4;
        private const int PortN = 1, PortE = 2, PortS = 4, PortW = 8;

        private const int InletRow = 1;
        private const int InletCol = 0;
        private const int OutletRow = 2;
        private const int OutletCol = 3;

        private readonly int[,] _baseMask = new int[GridSize, GridSize];
        private readonly int[,] _rotation = new int[GridSize, GridSize];
        private readonly bool[,] _locked = new bool[GridSize, GridSize];
        private readonly bool[,] _waterFilled = new bool[GridSize, GridSize];

        private bool _isConnected;
        private float _completeDelayTimer;
        private bool _completedTriggered;

        protected override void OnInitialize()
        {
            _isConnected = false;
            _completeDelayTimer = 0f;
            _completedTriggered = false;

            GenerateSolvable4x4Grid();
            _isConnected = RecomputeHydraulicState();
            UpdateStatusReadout();
        }

        private void GenerateSolvable4x4Grid()
        {
            List<(int r, int c)> path = BuildRandomSimplePath();
            var onPath = new HashSet<(int r, int c)>(path);

            for (int r = 0; r < GridSize; r++)
            {
                for (int c = 0; c < GridSize; c++)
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
                _baseMask[r, c] = inDir | outDir;
                _rotation[r, c] = Rng.Next(1, 4);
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

            for (int r = 0; r < GridSize; r++)
            {
                for (int c = 0; c < GridSize; c++)
                {
                    if (!onPath.Contains((r, c)))
                    {
                        _baseMask[r, c] = decoys[Rng.Next(decoys.Length)];
                        _rotation[r, c] = Rng.Next(0, 4);
                    }
                }
            }

            int preAlign = Context.EffectiveSkillFactor >= 0.70f ? 3 : (Context.EffectiveSkillFactor >= 0.45f ? 2 : 1);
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
                        if (!RecomputeHydraulicState())
                        {
                            break;
                        }
                    }
                }
            }
        }

        private List<(int r, int c)> BuildRandomSimplePath()
        {
            int targetMinLen = 6;
            int targetMaxLen = 10;

            for (int attempt = 0; attempt < 40; attempt++)
            {
                var visited = new bool[GridSize, GridSize];
                var currentPath = new List<(int r, int c)>(12);
                int desiredLen = Rng.Next(targetMinLen, targetMaxLen + 1);

                if (SearchPath(InletRow, InletCol, desiredLen, visited, currentPath))
                {
                    return currentPath;
                }
            }

            return new List<(int r, int c)>
            {
                (1, 0), (0, 0), (0, 1), (1, 1), (1, 2), (2, 2), (2, 3)
            };
        }

        private bool SearchPath(int r, int c, int desiredLen, bool[,] visited, List<(int r, int c)> path)
        {
            visited[r, c] = true;
            path.Add((r, c));

            if (r == OutletRow && c == OutletCol)
            {
                if (path.Count >= 6)
                {
                    return true;
                }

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
                    if (nr >= 0 && nr < GridSize && nc >= 0 && nc < GridSize && !visited[nr, nc])
                    {
                        if (SearchPath(nr, nc, desiredLen, visited, path))
                        {
                            return true;
                        }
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
            int mask = _baseMask[r, c];
            int turns = _rotation[r, c] & 3;
            for (int t = 0; t < turns; t++)
            {
                int next = 0;
                if ((mask & PortN) != 0) next |= PortE;
                if ((mask & PortE) != 0) next |= PortS;
                if ((mask & PortS) != 0) next |= PortW;
                if ((mask & PortW) != 0) next |= PortN;
                mask = next;
            }
            return mask;
        }

        private bool RecomputeHydraulicState()
        {
            Array.Clear(_waterFilled, 0, GridSize * GridSize);

            if ((GetRotatedMask(InletRow, InletCol) & PortW) == 0)
            {
                return false;
            }

            var queue = new Queue<(int r, int c)>(GridSize * GridSize);
            _waterFilled[InletRow, InletCol] = true;
            queue.Enqueue((InletRow, InletCol));
            bool reachedOutlet = false;

            while (queue.Count > 0)
            {
                var (r, c) = queue.Dequeue();
                int mask = GetRotatedMask(r, c);

                if ((mask & PortN) != 0 && r > 0 && (GetRotatedMask(r - 1, c) & PortS) != 0 && !_waterFilled[r - 1, c])
                {
                    _waterFilled[r - 1, c] = true;
                    queue.Enqueue((r - 1, c));
                }

                if ((mask & PortS) != 0 && r < GridSize - 1 && (GetRotatedMask(r + 1, c) & PortN) != 0 && !_waterFilled[r + 1, c])
                {
                    _waterFilled[r + 1, c] = true;
                    queue.Enqueue((r + 1, c));
                }

                if ((mask & PortW) != 0 && c > 0 && (GetRotatedMask(r, c - 1) & PortE) != 0 && !_waterFilled[r, c - 1])
                {
                    _waterFilled[r, c - 1] = true;
                    queue.Enqueue((r, c - 1));
                }

                if ((mask & PortE) != 0)
                {
                    if (r == OutletRow && c == OutletCol)
                    {
                        reachedOutlet = true;
                    }
                    else if (c < GridSize - 1 && (GetRotatedMask(r, c + 1) & PortW) != 0 && !_waterFilled[r, c + 1])
                    {
                        _waterFilled[r, c + 1] = true;
                        queue.Enqueue((r, c + 1));
                    }
                }
            }

            return reachedOutlet;
        }

        public override void Update(float deltaTime, Rectangle canvasRect, Vector2 mousePos)
        {
            if (_completedTriggered)
            {
                return;
            }

            if (_isConnected)
            {
                _completeDelayTimer += deltaTime;
                if (_completeDelayTimer >= 0.40f)
                {
                    _completedTriggered = true;
                    CompleteSuccess();
                }
            }
        }

        public override void OnMouseDown(MinigameMouseButton button, Vector2 mousePos, Rectangle canvasRect)
        {
            if (_completedTriggered || _isConnected || button != MinigameMouseButton.Left)
            {
                return;
            }

            TryRotateCellAt(mousePos, canvasRect, step: 1);
        }

        public override void OnMouseScroll(int scrollDelta, Vector2 mousePos, Rectangle canvasRect)
        {
            if (_completedTriggered || _isConnected || scrollDelta == 0)
            {
                return;
            }

            int step = scrollDelta > 0 ? 3 : 1;
            TryRotateCellAt(mousePos, canvasRect, step);
        }

        private void TryRotateCellAt(Vector2 mousePos, Rectangle canvasRect, int step)
        {
            Vector2 jitter = GetJitterOffset();
            GetLayout(canvasRect, out Rectangle[,] cells, out _);

            for (int r = 0; r < GridSize; r++)
            {
                for (int c = 0; c < GridSize; c++)
                {
                    if (_locked[r, c]) continue;

                    Rectangle raw = cells[r, c];
                    var hitRect = new Rectangle(raw.X + (int)jitter.X, raw.Y + (int)jitter.Y, raw.Width, raw.Height);
                    if (hitRect.Contains(mousePos))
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
            GetLayout(canvasRect, out Rectangle[,] cells, out Rectangle gridBounds);
            Vector2 jitter = GetJitterOffset();

            var frameRect = new Rectangle(
                gridBounds.X - Si(3) + (int)jitter.X,
                gridBounds.Y - Si(3) + (int)jitter.Y,
                gridBounds.Width + Si(6),
                gridBounds.Height + Si(6));
            MinigameRenderHelpers.DrawPanelBox(sb, frameRect, MinigameRenderHelpers.RecessBg, MinigameRenderHelpers.BorderSteel, 1);

            int pipeThick = Math.Max(6, Si(8));
            int casingThick = pipeThick + Math.Max(2, Si(2));
            int coreThick = Math.Max(2, pipeThick - Math.Max(2, Si(4)));
            Color casingColor = new Color(11, 16, 20, 255);

            // Bocal de entrada (IN) conectado à esquerda da célula [1, 0]
            Rectangle inletCell = OffsetRect(cells[InletRow, InletCol], jitter);
            int stubLen = Si(14);
            Color inColor = _isConnected ? MinigameRenderHelpers.NominalGreen : MinigameRenderHelpers.CyanTelemetry;
            DrawHorizontalStub(sb, inletCell.Left - stubLen, inletCell.Left + 1, inletCell.Center.Y, casingThick, casingColor);
            DrawHorizontalStub(sb, inletCell.Left - stubLen, inletCell.Left + 1, inletCell.Center.Y, pipeThick, inColor);
            MinigameRenderHelpers.DrawCenteredText(
                sb,
                "IN",
                new Vector2(inletCell.Left - Si(14), inletCell.Top + Si(7)),
                inColor,
                0.62f * Scale);

            // Bocal de saída (OUT) conectado à direita da célula [2, 3]
            Rectangle outletCell = OffsetRect(cells[OutletRow, OutletCol], jitter);
            Color outColor = _isConnected ? MinigameRenderHelpers.NominalGreen : new Color(90, 108, 118, 255);
            DrawHorizontalStub(sb, outletCell.Right - 1, outletCell.Right + stubLen, outletCell.Center.Y, casingThick, casingColor);
            DrawHorizontalStub(sb, outletCell.Right - 1, outletCell.Right + stubLen, outletCell.Center.Y, pipeThick, outColor);
            MinigameRenderHelpers.DrawCenteredText(
                sb,
                "OUT",
                new Vector2(outletCell.Right + Si(15), outletCell.Top + Si(7)),
                _isConnected ? MinigameRenderHelpers.NominalGreen : MinigameRenderHelpers.AmberAlert,
                0.60f * Scale);

            // Desenho das 16 células 4x4
            Color dryPipeColor = new Color(86, 104, 114, 255);
            Color waterPipeColor = _isConnected ? MinigameRenderHelpers.NominalGreen : MinigameRenderHelpers.CyanTelemetry;
            Color waterHighlight = new Color(215, 250, 255, 200);

            for (int r = 0; r < GridSize; r++)
            {
                for (int c = 0; c < GridSize; c++)
                {
                    Rectangle rect = OffsetRect(cells[r, c], jitter);
                    bool locked = _locked[r, c];
                    bool filled = _waterFilled[r, c];
                    bool hovered = !locked && !_isConnected && rect.Contains(mousePos);

                    Color border = _isConnected && filled
                        ? MinigameRenderHelpers.NominalGreen
                        : (hovered
                            ? MinigameRenderHelpers.CyanTelemetry
                            : (locked ? new Color(85, 130, 110, 255) : MinigameRenderHelpers.BorderSteel));

                    Color bg = hovered ? new Color(26, 38, 44, 255) : MinigameRenderHelpers.ChassisHeader;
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
        }

        private static void DrawHorizontalStub(SpriteBatch sb, int xStart, int xEnd, int centerY, int thickness, Color color)
        {
            int half = thickness / 2;
            int width = Math.Max(1, xEnd - xStart);
            GUI.DrawRectangle(sb, new Rectangle(xStart, centerY - half, width, thickness), color, isFilled: true);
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

        private static Rectangle OffsetRect(Rectangle rect, Vector2 offset)
        {
            return new Rectangle(rect.X + (int)offset.X, rect.Y + (int)offset.Y, rect.Width, rect.Height);
        }

        private void UpdateStatusReadout()
        {
            if (_isConnected)
            {
                StatusReadout = T("rte.ui.lpump_g.connected", "FLOW: CONNECTED");
            }
            else
            {
                StatusReadout = T("rte.ui.lpump_g.connect", "CONNECT: IN -> OUT");
            }
        }

        private void GetLayout(Rectangle canvas, out Rectangle[,] cells, out Rectangle gridBounds)
        {
            cells = new Rectangle[GridSize, GridSize];

            int sideMargin = Si(58);
            int vertMargin = Si(12);
            int availW = Math.Max(Si(92), canvas.Width - sideMargin);
            int availH = Math.Max(Si(92), canvas.Height - vertMargin);

            int maxGridSide = Math.Min(availW, availH);
            int gap = Math.Max(1, Si(2));
            int cellSize = Math.Max(Si(20), (maxGridSide - gap * (GridSize - 1)) / GridSize);

            int totalSide = cellSize * GridSize + gap * (GridSize - 1);
            int startX = canvas.Center.X - totalSide / 2;
            int startY = canvas.Center.Y - totalSide / 2;

            gridBounds = new Rectangle(startX, startY, totalSide, totalSide);

            for (int r = 0; r < GridSize; r++)
            {
                for (int c = 0; c < GridSize; c++)
                {
                    cells[r, c] = new Rectangle(
                        startX + c * (cellSize + gap),
                        startY + r * (cellSize + gap),
                        cellSize,
                        cellSize);
                }
            }
        }
    }
}
#endif