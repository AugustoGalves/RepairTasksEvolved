#if CLIENT
using System;
using System.Collections.Generic;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using RepairTasksEvolved.Client.UI;

namespace RepairTasksEvolved.Client.Minigames.Implementations.SmallPump
{
    public sealed class SmallPumpPipeGrid3x3Minigame : RepairMinigameBase
    {
        private const int PortN = 1, PortE = 2, PortS = 4, PortW = 8;

        private readonly int[,] _baseMask = new int[3, 3];
        private readonly int[,] _rotation = new int[3, 3];
        private readonly bool[,] _locked = new bool[3, 3];
        private readonly bool[,] _waterFilled = new bool[3, 3];

        protected override void OnInitialize()
        {
            GenerateSolvableGrid();
            RecomputeWaterFlow();
            StatusReadout = T("rte.ui.spump_g.status", "SUCTION -> DISCHARGE");
        }

        private void GenerateSolvableGrid()
        {
            int[][,] templates =
            {
                new int[,]
                {
                    { PortE | PortS, PortW | PortS, 0 },
                    { PortW | PortN, PortN | PortE, PortW | PortE },
                    { 0, 0, 0 }
                },
                new int[,]
                {
                    { 0, PortE | PortS, PortW | PortS },
                    { PortW | PortE, PortW | PortN, PortN | PortE },
                    { 0, 0, 0 }
                },
                new int[,]
                {
                    { 0, 0, 0 },
                    { PortW | PortS, PortE | PortS, PortW | PortE },
                    { PortN | PortE, PortW | PortN, 0 }
                },
                new int[,]
                {
                    { PortE | PortS, PortW | PortE, PortW | PortS },
                    { PortW | PortN, 0, PortN | PortE },
                    { 0, 0, 0 }
                }
            };

            int[,] chosen = templates[Rng.Next(templates.Length)];
            int[] decoys = { 0, 0, PortN | PortS, PortE | PortW, PortN | PortE, PortE | PortS, PortS | PortW, PortW | PortN };

            var pathCoords = new List<(int r, int c)>();
            for (int r = 0; r < 3; r++)
            {
                for (int c = 0; c < 3; c++)
                {
                    _locked[r, c] = false;
                    if (chosen[r, c] != 0)
                    {
                        _baseMask[r, c] = chosen[r, c];
                        pathCoords.Add((r, c));
                        _rotation[r, c] = Rng.Next(1, 4);
                    }
                    else
                    {
                        _baseMask[r, c] = decoys[Rng.Next(decoys.Length)];
                        _rotation[r, c] = Rng.Next(0, 4);
                    }
                }
            }

            int preAlignedCount = Context.EffectiveSkillFactor >= 0.70f ? 2 : (Context.EffectiveSkillFactor >= 0.45f ? 1 : 0);
            for (int i = 0; i < preAlignedCount && pathCoords.Count > 0; i++)
            {
                int idx = Rng.Next(pathCoords.Count);
                var (pr, pc) = pathCoords[idx];
                pathCoords.RemoveAt(idx);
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

        private bool RecomputeWaterFlow()
        {
            Array.Clear(_waterFilled, 0, 9);

            int startMask = GetRotatedMask(1, 0);
            if ((startMask & PortW) == 0)
                return false;

            var queue = new Queue<(int r, int c)>();
            _waterFilled[1, 0] = true;
            queue.Enqueue((1, 0));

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

                if ((mask & PortS) != 0 && r < 2 && (GetRotatedMask(r + 1, c) & PortN) != 0 && !_waterFilled[r + 1, c])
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
                    if (r == 1 && c == 2)
                    {
                        reachedOutlet = true;
                    }
                    else if (c < 2 && (GetRotatedMask(r, c + 1) & PortW) != 0 && !_waterFilled[r, c + 1])
                    {
                        _waterFilled[r, c + 1] = true;
                        queue.Enqueue((r, c + 1));
                    }
                }
            }

            return reachedOutlet;
        }

        public override void Update(float deltaTime, Rectangle canvasRect, Vector2 mousePos) { }

        public override void OnMouseDown(MinigameMouseButton button, Vector2 mousePos, Rectangle canvasRect)
        {
            if (button != MinigameMouseButton.Left) return;

            GetLayout(canvasRect, out Rectangle[,] cellRects, out Rectangle testBtn);

            if (testBtn.Contains(mousePos))
            {
                TriggerFlowTest();
                return;
            }

            for (int r = 0; r < 3; r++)
            {
                for (int c = 0; c < 3; c++)
                {
                    if (!_locked[r, c] && cellRects[r, c].Contains(mousePos))
                    {
                        _rotation[r, c] = (_rotation[r, c] + 1) & 3;
                        RecomputeWaterFlow();
                        Context.Audio.PlayTorqueClick();
                        return;
                    }
                }
            }
        }

        public override void OnKeyDown(Keys key)
        {
            if (key == Keys.Space) TriggerFlowTest();
        }

        private void TriggerFlowTest()
        {
            if (RecomputeWaterFlow()) CompleteSuccess();
            else CompleteFailure();
        }

        public override void Draw(SpriteBatch sb, Rectangle canvasRect, Vector2 mousePos)
        {
            GetLayout(canvasRect, out Rectangle[,] cellRects, out Rectangle testBtn);

            Vector2 jitter = Context.SubmarineInstability > 0.5f
                ? Context.MotionTracker.MechanicalJitterPixels * 0.45f
                : Vector2.Zero;

            Rectangle midLeft = cellRects[1, 0];
            Rectangle midRight = cellRects[1, 2];
            MinigameRenderHelpers.DrawLeftText(sb, "IN>", new Vector2(midLeft.X - S(23) + jitter.X, midLeft.Center.Y - S(6) + jitter.Y), MinigameRenderHelpers.CyanTelemetry, 0.68f * Scale);
            MinigameRenderHelpers.DrawLeftText(sb, ">OUT", new Vector2(midRight.Right + S(3) + jitter.X, midRight.Center.Y - S(6) + jitter.Y), MinigameRenderHelpers.NominalGreen, 0.68f * Scale);

            for (int r = 0; r < 3; r++)
            {
                for (int c = 0; c < 3; c++)
                {
                    Rectangle rawR = cellRects[r, c];
                    var cellR = new Rectangle(rawR.X + (int)jitter.X, rawR.Y + (int)jitter.Y, rawR.Width, rawR.Height);
                    bool hovered = !_locked[r, c] && cellR.Contains(mousePos);

                    Color border = _locked[r, c]
                        ? MinigameRenderHelpers.NominalGreen
                        : (hovered ? MinigameRenderHelpers.CyanTelemetry : MinigameRenderHelpers.BorderSteel);

                    MinigameRenderHelpers.DrawPanelBox(sb, cellR, MinigameRenderHelpers.ChassisHeader, border, 1);

                    int mask = GetRotatedMask(r, c);
                    Color pipeCol = _waterFilled[r, c] ? MinigameRenderHelpers.CyanTelemetry : MinigameRenderHelpers.TextMuted;
                    Vector2 center = cellR.Center.ToVector2();
                    int pipeThickness = Math.Max(4, Si(6));

                    if ((mask & PortN) != 0) GUI.DrawLine(sb, center, new Vector2(center.X, cellR.Top + 2), pipeCol, pipeThickness);
                    if ((mask & PortS) != 0) GUI.DrawLine(sb, center, new Vector2(center.X, cellR.Bottom - 2), pipeCol, pipeThickness);
                    if ((mask & PortW) != 0) GUI.DrawLine(sb, center, new Vector2(cellR.Left + 2, center.Y), pipeCol, pipeThickness);
                    if ((mask & PortE) != 0) GUI.DrawLine(sb, center, new Vector2(cellR.Right - 2, center.Y), pipeCol, pipeThickness);

                    if (mask != 0)
                    {
                        GUI.DrawRectangle(sb, new Rectangle((int)center.X - pipeThickness / 2, (int)center.Y - pipeThickness / 2, pipeThickness, pipeThickness), pipeCol, isFilled: true);
                    }
                }
            }

            MinigameRenderHelpers.DrawActionButton(sb, testBtn, T("rte.ui.spump_g.test", "TEST FLOW [SPACE]"), mousePos, MinigameRenderHelpers.NominalGreen);
        }

        private void GetLayout(Rectangle canvas, out Rectangle[,] cellRects, out Rectangle testBtn)
        {
            cellRects = new Rectangle[3, 3];
            int cellSize = Si(42);
            int gap = Si(3);
            int totalW = cellSize * 3 + gap * 2;
            int startX = canvas.Center.X - totalW / 2;
            int startY = canvas.Y + Si(8);

            for (int r = 0; r < 3; r++)
            {
                for (int c = 0; c < 3; c++)
                {
                    cellRects[r, c] = new Rectangle(startX + c * (cellSize + gap), startY + r * (cellSize + gap), cellSize, cellSize);
                }
            }

            testBtn = new Rectangle(canvas.X + Si(20), canvas.Bottom - Si(25), canvas.Width - Si(40), Si(20));
        }
    }
}
#endif