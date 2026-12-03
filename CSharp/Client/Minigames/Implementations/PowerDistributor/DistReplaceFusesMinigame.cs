#if CLIENT
using System;
using System.Linq;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using RepairTasksEvolved.Client.UI;

namespace RepairTasksEvolved.Client.Minigames.Implementations.PowerDistributor
{
    public sealed class DistReplaceFusesMinigame : RepairMinigameBase
    {
        private static readonly int[] AvailableRatings = { 15, 30, 50, 80 };

        private sealed class FuseSlot
        {
            public int VoltageV;
            public int PowerW;
            public int ExpectedRatingA;
            public int? InstalledRatingA;
            public bool IsBlown;
            public float LoadAnim;
        }

        private readonly FuseSlot[] _slots = new FuseSlot[4];
        private int _selectedTrayRating = 30;
        private bool _breakerClosed;
        private bool _testingLoad;
        private float _testProgress;

        protected override void OnInitialize()
        {
            (int V, int W, int Rating)[] templates =
            {
                (100, 1200, 15),
                (100, 2600, 30),
                (100, 4400, 50),
                (200, 13000, 80),
                (200, 2400, 15),
                (200, 5200, 30),
                (100, 6800, 80)
            };

            var chosen = templates.OrderBy(_ => Rng.Next()).Take(4).ToArray();
            int blownCount = Rng.Next(1, 3);
            var blownIndices = Enumerable.Range(0, 4).OrderBy(_ => Rng.Next()).Take(blownCount).ToHashSet();
            int undersizedIdx = Enumerable.Range(0, 4).FirstOrDefault(i => !blownIndices.Contains(i) && chosen[i].Rating > 15);

            for (int i = 0; i < 4; i++)
            {
                bool isBlown = blownIndices.Contains(i);
                int installed = chosen[i].Rating;
                if (!isBlown && i == undersizedIdx && installed > 15)
                {
                    installed = 15; // Undersized fuse overheating/at risk
                }

                _slots[i] = new FuseSlot
                {
                    VoltageV = chosen[i].V,
                    PowerW = chosen[i].W,
                    ExpectedRatingA = chosen[i].Rating,
                    InstalledRatingA = installed,
                    IsBlown = isBlown,
                    LoadAnim = 0f
                };
            }

            _selectedTrayRating = 30;
            _breakerClosed = true; // Must isolate panel before touching fuse holders
            _testingLoad = false;
            _testProgress = 0f;

            StatusReadout = T("rte.ui.dist_fuses.status_isolate", "1. ISOLATE BREAKER | I >= P/V");
        }

        public override void Update(float deltaTime, Rectangle canvasRect, Vector2 mousePos)
        {
            if (!_testingLoad)
            {
                return;
            }

            _testProgress = Math.Min(1.0f, _testProgress + deltaTime * 1.1f);
            for (int i = 0; i < 4; i++)
            {
                _slots[i].LoadAnim = _testProgress;
            }

            if (_testProgress >= 1.0f)
            {
                EvaluateEnergizeResult();
            }
        }

        public override void OnMouseDown(MinigameMouseButton button, Vector2 mousePos, Rectangle canvasRect)
        {
            if (button != MinigameMouseButton.Left || _testingLoad) return;

            GetLayout(canvasRect, out Rectangle breakerBtn, out Rectangle[] slotRects, out Rectangle[] trayRects, out Rectangle energizeBtn);

            if (breakerBtn.Contains(mousePos))
            {
                _breakerClosed = !_breakerClosed;
                Context.Audio.PlaySwitchToggle();
                StatusReadout = _breakerClosed
                    ? T("rte.ui.dist_fuses.status_live", "BUS LIVE — ISOLATE TO SERVICE")
                    : T("rte.ui.dist_fuses.status_safe", "BUS ISOLATED — REPLACE FUSES");
                return;
            }

            for (int t = 0; t < AvailableRatings.Length; t++)
            {
                if (trayRects[t].Contains(mousePos))
                {
                    _selectedTrayRating = AvailableRatings[t];
                    Context.Audio.PlayDialTick();
                    return;
                }
            }

            for (int i = 0; i < 4; i++)
            {
                if (slotRects[i].Contains(mousePos))
                {
                    if (_breakerClosed)
                    {
                        // Touching live fuse holder causes an arc fault
                        CompleteFailure();
                        return;
                    }

                    FuseSlot slot = _slots[i];
                    if (slot.InstalledRatingA.HasValue)
                    {
                        slot.InstalledRatingA = null;
                        slot.IsBlown = false;
                        Context.Audio.PlayWireSnap();
                    }
                    else
                    {
                        slot.InstalledRatingA = _selectedTrayRating;
                        slot.IsBlown = false;
                        Context.Audio.PlayWireSnap();
                    }
                    return;
                }
            }

            if (energizeBtn.Contains(mousePos))
            {
                _breakerClosed = true;
                _testingLoad = true;
                _testProgress = 0f;
                Context.Audio.PlaySwitchToggle();
                StatusReadout = T("rte.ui.dist_fuses.status_testing", "ENERGIZING CIRCUITS...");
            }
        }

        private void EvaluateEnergizeResult()
        {
            _testingLoad = false;

            for (int i = 0; i < 4; i++)
            {
                FuseSlot slot = _slots[i];
                if (!slot.InstalledRatingA.HasValue || slot.IsBlown)
                {
                    CompleteFailure();
                    return;
                }

                float loadCurrentA = slot.PowerW / (float)slot.VoltageV;
                int installedA = slot.InstalledRatingA.Value;

                if (installedA < loadCurrentA || installedA != slot.ExpectedRatingA)
                {
                    slot.IsBlown = true;
                    CompleteFailure();
                    return;
                }
            }

            CompleteSuccess();
        }

        public override void Draw(SpriteBatch sb, Rectangle canvasRect, Vector2 mousePos)
        {
            GetLayout(canvasRect, out Rectangle breakerBtn, out Rectangle[] slotRects, out Rectangle[] trayRects, out Rectangle energizeBtn);

            // Top busbar & main isolator
            var busBar = new Rectangle(canvasRect.X + Si(6), canvasRect.Y + Si(4), canvasRect.Width - Si(12), Si(22));
            Color busCol = _breakerClosed ? MinigameRenderHelpers.CriticalRed : MinigameRenderHelpers.NominalGreen;
            MinigameRenderHelpers.DrawPanelBox(sb, busBar, MinigameRenderHelpers.ChassisHeader, busCol, 1);

            MinigameRenderHelpers.DrawActionButton(
                sb,
                breakerBtn,
                _breakerClosed
                    ? T("rte.ui.dist_fuses.breaker_live", "BUS: LIVE [ISOLATE]")
                    : T("rte.ui.dist_fuses.breaker_safe", "BUS: ISOLATED [SAFE]"),
                mousePos,
                busCol,
                enabled: !_testingLoad);

            for (int i = 0; i < 4; i++)
            {
                FuseSlot slot = _slots[i];
                Rectangle r = slotRects[i];
                bool hovered = !_testingLoad && r.Contains(mousePos);

                float loadA = slot.PowerW / (float)slot.VoltageV;
                bool isUndersized = slot.InstalledRatingA.HasValue && !slot.IsBlown && slot.InstalledRatingA.Value < loadA;
                Color slotBorder = slot.IsBlown || !slot.InstalledRatingA.HasValue
                    ? MinigameRenderHelpers.CriticalRed
                    : (isUndersized ? MinigameRenderHelpers.AmberAlert : (hovered ? MinigameRenderHelpers.CyanTelemetry : MinigameRenderHelpers.BorderSteel));

                MinigameRenderHelpers.DrawPanelBox(sb, r, MinigameRenderHelpers.ChassisHeader, slotBorder, hovered ? 2 : 1);

                // Status LED
                Color ledCol = slot.IsBlown || !slot.InstalledRatingA.HasValue
                    ? MinigameRenderHelpers.CriticalRed
                    : (isUndersized ? MinigameRenderHelpers.AmberAlert : MinigameRenderHelpers.NominalGreen);
                MinigameRenderHelpers.DrawStatusLed(sb, new Vector2(r.Right - S(8), r.Y + S(8)), S(3.2f), ledCol, true);

                MinigameRenderHelpers.DrawCenteredText(sb, $"C{i + 1}: {slot.VoltageV}V", new Vector2(r.Center.X - S(4), r.Y + S(9)), MinigameRenderHelpers.TextMuted, 0.58f * Scale);
                MinigameRenderHelpers.DrawCenteredText(sb, $"{slot.PowerW}W", new Vector2(r.Center.X, r.Y + S(19)), MinigameRenderHelpers.CyanTelemetry, 0.64f * Scale);

                // Cartridge fuse body
                var holderRect = new Rectangle(r.X + Si(9), r.Y + Si(27), r.Width - Si(18), Si(42));
                if (slot.InstalledRatingA.HasValue)
                {
                    Color glassFill = slot.IsBlown
                        ? new Color(42, 20, 18, 250)
                        : (isUndersized ? new Color(44, 34, 16, 250) : new Color(18, 36, 40, 250));
                    MinigameRenderHelpers.DrawPanelBox(sb, holderRect, glassFill, MinigameRenderHelpers.BorderSteel, 1);

                    // Metallic end caps
                    int capH = Si(6);
                    GUI.DrawRectangle(sb, new Rectangle(holderRect.X + 1, holderRect.Y + 1, holderRect.Width - 2, capH), new Color(160, 170, 178, 255), isFilled: true);
                    GUI.DrawRectangle(sb, new Rectangle(holderRect.X + 1, holderRect.Bottom - capH - 1, holderRect.Width - 2, capH), new Color(160, 170, 178, 255), isFilled: true);

                    int cx = holderRect.Center.X;
                    if (slot.IsBlown)
                    {
                        GUI.DrawLine(sb, new Vector2(cx, holderRect.Y + capH + 2), new Vector2(cx - S(4), holderRect.Center.Y - S(3)), MinigameRenderHelpers.CriticalRed, 2);
                        GUI.DrawLine(sb, new Vector2(cx + S(4), holderRect.Center.Y + S(3)), new Vector2(cx, holderRect.Bottom - capH - 2), MinigameRenderHelpers.CriticalRed, 2);
                    }
                    else
                    {
                        Color filCol = isUndersized ? MinigameRenderHelpers.AmberAlert : (_testingLoad ? MinigameRenderHelpers.NominalGreen : MinigameRenderHelpers.AmberAlert);
                        GUI.DrawLine(sb, new Vector2(cx, holderRect.Y + capH + 2), new Vector2(cx, holderRect.Bottom - capH - 2), filCol, 2);
                    }

                    MinigameRenderHelpers.DrawCenteredText(
                        sb,
                        $"{slot.InstalledRatingA.Value}A",
                        new Vector2(r.Center.X, holderRect.Bottom + S(8)),
                        ledCol,
                        0.66f * Scale);
                }
                else
                {
                    MinigameRenderHelpers.DrawPanelBox(sb, holderRect, MinigameRenderHelpers.RecessBg, MinigameRenderHelpers.AmberAlert, 1);
                    MinigameRenderHelpers.DrawCenteredText(sb, T("rte.ui.dist_fuses.empty", "EMPTY"), holderRect.Center.ToVector2(), MinigameRenderHelpers.AmberAlert, 0.58f * Scale);
                }
            }

            for (int t = 0; t < AvailableRatings.Length; t++)
            {
                int rating = AvailableRatings[t];
                bool selected = rating == _selectedTrayRating;
                MinigameRenderHelpers.DrawActionButton(
                    sb,
                    trayRects[t],
                    $"{rating}A",
                    mousePos,
                    selected ? MinigameRenderHelpers.NominalGreen : MinigameRenderHelpers.CyanTelemetry,
                    enabled: !_testingLoad);

                if (selected)
                {
                    GUI.DrawRectangle(sb, trayRects[t], MinigameRenderHelpers.NominalGreen, isFilled: false);
                }
            }

            MinigameRenderHelpers.DrawActionButton(
                sb,
                energizeBtn,
                _testingLoad
                    ? T("rte.ui.dist_fuses.testing_btn", "TESTING LOAD...")
                    : T("rte.ui.dist_fuses.energize", "ENERGIZE PANEL"),
                mousePos,
                MinigameRenderHelpers.NominalGreen,
                enabled: !_testingLoad);
        }

        private void GetLayout(Rectangle canvas, out Rectangle breakerBtn, out Rectangle[] slotRects, out Rectangle[] trayRects, out Rectangle energizeBtn)
        {
            breakerBtn = new Rectangle(canvas.X + Si(8), canvas.Y + Si(5), canvas.Width - Si(16), Si(20));

            slotRects = new Rectangle[4];
            int gap = Si(5);
            int slotW = (canvas.Width - gap * 5) / 4;
            for (int i = 0; i < 4; i++)
            {
                slotRects[i] = new Rectangle(canvas.X + gap + i * (slotW + gap), canvas.Y + Si(30), slotW, Si(84));
            }

            trayRects = new Rectangle[4];
            int trayY = canvas.Y + Si(119);
            for (int t = 0; t < 4; t++)
            {
                trayRects[t] = new Rectangle(canvas.X + gap + t * (slotW + gap), trayY, slotW, Si(19));
            }

            energizeBtn = new Rectangle(canvas.X + Si(20), canvas.Bottom - Si(24), canvas.Width - Si(40), Si(19));
        }
    }
}
#endif
