#if CLIENT
using System;
using System.Collections.Generic;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using RepairTasksEvolved.Client.UI;

namespace RepairTasksEvolved.Client.Minigames.Implementations.LargePump
{
    public sealed class LargePumpPipeGrid4x4Minigame : RepairMinigameBase
    {
        private const int PortN = 1, PortE = 2, PortS = 4, PortW = 8;

        private readonly int[,] _baseMask = new int[4, 4];
        private readonly int[,] _rotation = new int[4, 4];
        private readonly bool[,] _locked = new bool[4, 4];
        private readonly bool[,] _waterFilled = new bool[4, 4];

        private int _nrvRow;
        private int _nrvCol;
        private int _nrvRequiredRotation;
        private bool _nrvFlowValid;

        protected override void OnInitialize()
        {
            GenerateSolvable4x4Grid();
            RecomputeHydraulicState();
            StatusReadout = T("rte.ui.lpump_g.status", "BALLAST 4x4 + NRV");
        }

        private void GenerateSolvable4x4Grid()
        {
            int[][,] templates =
            {
                new int[,]
                {
                    { PortE | PortS, PortW | PortS, 0, 0 },
                    { PortW | PortN, PortN | PortE, PortW | PortS, 0 },
                    { 0, 0, PortN | PortE, PortW | PortE },
                    { 0, 0, 0, 0 }
                },
                new int[,]
                {
                    { 0, 0, 0, 0 },
                    { PortW | PortS, PortE | PortS, PortW | PortE, PortW | PortS },
                    { PortN | PortE, PortW | PortN, 0, PortN | PortE },
                    { 0, 0, 0, 0 }
                },
                new int[,]
                {
                    { 0, PortE | PortS, PortW | PortE, PortW | PortS },
                    { PortW | PortE, PortW | PortN, 0, PortN | PortS },
                    { 0, 0, 0, PortN | PortE },
                    { 0, 0, 0, 0 }
                }
            };

            int templateIdx = Rng.Next(templates.Length);
            int[,] chosen = templates[templateIdx];

            if (templateIdx == 0)
            {
                _nrvRow = 2; _nrvCol = 3; _nrvRequiredRotation = 0;
            }
            else if (templateIdx == 1)
            {
                _nrvRow = 1; _nrvCol = 2; _nrvRequiredRotation = 0;
            }
            else
            {
                _nrvRow = 1; _nrvCol = 3; _nrvRequiredRotation = 0;
            }

            int[] decoys = { 0, 0, PortN | PortS, PortE | PortW, PortN | PortE, PortE | PortS, PortS | PortW, PortW | PortN };
            var pathCells = new List<(int r, int c)>();

            for (int r = 0; r < 4; r++)
            {
                for (int c = 0; c < 4; c++)
                {
                    _locked[r, c] = false;
                    if (chosen[r, c] != 0)
                    {
                        _baseMask[r, c] = chosen[r, c];
                        if (r == _nrvRow && c == _nrvCol)
                        {
                            _rotation[r, c] = 2;
                        }
                        else
                        {
                            pathCells.Add((r, c));
                            _rotation[r, c] = Rng.Next(1, 4);
                        }
                    }
                    else
                    {
                        _baseMask[r, c] = decoys[Rng.Next(decoys.Length)];
                        _rotation[r, c] = Rng.Next(0, 4);
                    }
                }
            }

            int preAlign = Context.EffectiveSkillFactor >= 0.70f ? 3 : (Context.EffectiveSkillFactor >= 0.45f ? 2 : 1);
            for (int i = 0; i < preAlign && pathCells.Count > 0; i++)
            {
                int pick = Rng.Next(pathCells.Count);
                var (pr, pc) = pathCells[pick];
                pathCells.RemoveAt(pick);
                _rotation[pr, pc] = 0;
                _locked[pr, pc] = true;
            }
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
            Array.Clear(_waterFilled, 0, 16);
            _nrvFlowValid = (_rotation[_nrvRow, _nrvCol] & 3) == _nrvRequiredRotation;

            if ((GetRotatedMask(1, 0) & PortW) == 0)
            {
                return false;
            }

            var queue = new Queue<(int r, int c)>();
            _waterFilled[1, 0] = true;
            queue.Enqueue((1, 0));
            bool reachedDischarge = false;

            while (queue.Count > 0)
            {
                var (r, c) = queue.Dequeue();

                if (r == _nrvRow && c == _nrvCol && !_nrvFlowValid)
                {
                    continue;
                }

                int mask = GetRotatedMask(r, c);

                if ((mask & PortN) != 0 && r > 0 && (GetRotatedMask(r - 1, c) & PortS) != 0 && !_waterFilled[r - 1, c])
                {
                    _waterFilled[r - 1, c] = true;
                    queue.Enqueue((r - 1, c));
                }

                if ((mask & PortS) != 0 && r < 3 && (GetRotatedMask(r + 1, c) & PortN) != 0 && !_waterFilled[r + 1, c])
                {
                    _waterFilled[r + 1, c] = true;
                    queue.Enqueue((r + 1, c));
                }

                if ((mask & PortW) != 0 && !(r == 1 && c == 0) && c > 0 && (GetRotatedMask(r, c - 1) & PortE) != 0 && !_waterFilled[r, c - 1])
                {
                    _waterFilled[r, c - 1] = true;
                    queue.Enqueue((r, c - 1));
                }

                if ((mask & PortE) != 0)
                {
                    if (r == 2 && c == 3)
                    {
                        reachedDischarge = true;
                    }
                    else if (c < 3 && (GetRotatedMask(r, c + 1) & PortW) != 0 && !_waterFilled[r, c + 1])
                    {
                        _waterFilled[r, c + 1] = true;
                        queue.Enqueue((r, c + 1));
                    }
                }
            }

            return reachedDischarge && _nrvFlowValid;
        }

        public override void Update(float deltaTime, Rectangle canvasRect, Vector2 mousePos) { }

        public override void OnMouseDown(MinigameMouseButton button, Vector2 mousePos, Rectangle canvasRect)
        {
            if (button != MinigameMouseButton.Left) return;

            GetLayout(canvasRect, out Rectangle[,] cells, out Rectangle testBtn);

            if (testBtn.Contains(mousePos))
            {
                if (RecomputeHydraulicState())
                    CompleteSuccess();
                else
                    CompleteFailure();
                return;
            }

            for (int r = 0; r < 4; r++)
            {
                for (int c = 0; c < 4; c++)
                {
                    if (!_locked[r, c] && cells[r, c].Contains(mousePos))
                    {
                        _rotation[r, c] = (_rotation[r, c] + 1) & 3;
                        RecomputeHydraulicState();
                        Context.Audio.PlayTorqueClick();
                        return;
                    }
                }
            }
        }

        public override void OnKeyDown(Keys key)
        {
            if (key == Keys.Space)
            {
                if (RecomputeHydraulicState()) CompleteSuccess();
                else CompleteFailure();
            }
        }

        public override void Draw(SpriteBatch sb, Rectangle canvasRect, Vector2 mousePos)
        {
            GetLayout(canvasRect, out Rectangle[,] cells, out Rectangle testBtn);

            Vector2 jitter = Context.SubmarineInstability > 0.5f
                ? Context.MotionTracker.MechanicalJitterPixels * 0.40f
                : Vector2.Zero;

            MinigameRenderHelpers.DrawLeftText(sb, "IN>",
                new Vector2(cells[1, 0].X - S(21) + jitter.X, cells[1, 0].Center.Y - S(6) + jitter.Y),
                MinigameRenderHelpers.CyanTelemetry, 0.65f * Scale);

            MinigameRenderHelpers.DrawLeftText(sb, ">OUT",
                new Vector2(cells[2, 3].Right + S(2) + jitter.X, cells[2, 3].Center.Y - S(6) + jitter.Y),
                MinigameRenderHelpers.NominalGreen, 0.65f * Scale);

            for (int r = 0; r < 4; r++)
            {
                for (int c = 0; c < 4; c++)
                {
                    Rectangle raw = cells[r, c];
                    var rect = new Rectangle(raw.X + (int)jitter.X, raw.Y + (int)jitter.Y, raw.Width, raw.Height);
                    bool isNrv = (r == _nrvRow && c == _nrvCol);
                    bool hovered = !_locked[r, c] && rect.Contains(mousePos);

                    Color border = isNrv
                        ? (_nrvFlowValid ? MinigameRenderHelpers.NominalGreen : MinigameRenderHelpers.AmberAlert)
                        : (_locked[r, c] ? MinigameRenderHelpers.NominalGreen : (hovered ? MinigameRenderHelpers.CyanTelemetry : MinigameRenderHelpers.BorderSteel));

                    MinigameRenderHelpers.DrawPanelBox(sb, rect, MinigameRenderHelpers.ChassisHeader, border, 1);

                    int mask = GetRotatedMask(r, c);
                    Color pipeCol = _waterFilled[r, c] ? MinigameRenderHelpers.CyanTelemetry : MinigameRenderHelpers.TextMuted;
                    Vector2 center = rect.Center.ToVector2();
                    int thick = Math.Max(3, Si(5));

                    if ((mask & PortN) != 0) GUI.DrawLine(sb, center, new Vector2(center.X, rect.Top + 2), pipeCol, thick);
                    if ((mask & PortS) != 0) GUI.DrawLine(sb, center, new Vector2(center.X, rect.Bottom - 2), pipeCol, thick);
                    if ((mask & PortW) != 0) GUI.DrawLine(sb, center, new Vector2(rect.Left + 2, center.Y), pipeCol, thick);
                    if ((mask & PortE) != 0) GUI.DrawLine(sb, center, new Vector2(rect.Right - 2, center.Y), pipeCol, thick);

                    if (isNrv)
                    {
                        string arrow = (_rotation[r, c] & 3) switch
                        {
                            0 => (mask == (PortN | PortS) ? "▼" : "▶"),
                            1 => (mask == (PortN | PortS) ? "▲" : "◀"),
                            2 => (mask == (PortN | PortS) ? "▲" : "◀"),
                            _ => (mask == (PortN | PortS) ? "▼" : "▶")
                        };
                        MinigameRenderHelpers.DrawCenteredText(sb, arrow, center,
                            _nrvFlowValid ? MinigameRenderHelpers.NominalGreen : MinigameRenderHelpers.CriticalRed, 0.72f * Scale);
                    }
                    else if (mask != 0)
                    {
                        GUI.DrawRectangle(sb, new Rectangle((int)center.X - thick / 2, (int)center.Y - thick / 2, thick, thick), pipeCol, isFilled: true);
                    }
                }
            }

            MinigameRenderHelpers.DrawActionButton(sb, testBtn, T("rte.ui.lpump_g.pressurize", "PRESSURIZE BALLAST [SPACE]"), mousePos, MinigameRenderHelpers.NominalGreen);
        }

        private void GetLayout(Rectangle canvas, out Rectangle[,] cells, out Rectangle testBtn)
        {
            cells = new Rectangle[4, 4];
            int cellSize = Si(33);
            int gap = Si(2);
            int totalW = cellSize * 4 + gap * 3;
            int startX = canvas.Center.X - totalW / 2;
            int startY = canvas.Y + Si(5);

            for (int r = 0; r < 4; r++)
            {
                for (int c = 0; c < 4; c++)
                {
                    cells[r, c] = new Rectangle(startX + c * (cellSize + gap), startY + r * (cellSize + gap), cellSize, cellSize);
                }
            }

            testBtn = new Rectangle(canvas.X + Si(16), canvas.Bottom - Si(24), canvas.Width - Si(32), Si(19));
        }
    }
}
#endif