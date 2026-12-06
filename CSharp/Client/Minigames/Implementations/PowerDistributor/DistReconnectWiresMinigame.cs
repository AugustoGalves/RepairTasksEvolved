#if CLIENT
using System;
using System.Linq;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using RepairTasksEvolved.Client.UI;

namespace RepairTasksEvolved.Client.Minigames.Implementations.PowerDistributor
{
    public sealed class DistReconnectWiresMinigame : RepairMinigameBase
    {
        private static readonly string[] PhaseNames = { "L1 ▲", "L2 ■", "L3 ●" };
        private static readonly Color[] PhaseColors =
        {
            new Color(235, 152, 52, 255),
            new Color(72, 198, 235, 255),
            new Color(210, 218, 226, 255)
        };

        private int[] _lugPhaseOrder = new int[3];
        private readonly bool[] _connected = new bool[3];
        private readonly bool[] _latched = new bool[3];
        private readonly Rectangle[] _wireBaseRects = new Rectangle[3];
        private readonly Rectangle[] _lugRects = new Rectangle[3];
        private readonly Rectangle[] _latchRects = new Rectangle[3];

        private int _selectedPhase = -1;
        private bool _isDragging;

        protected override void OnInitialize()
        {
            _lugPhaseOrder = Enumerable.Range(0, 3).OrderBy(_ => Rng.Next()).ToArray();
            Array.Clear(_connected, 0, 3);
            Array.Clear(_latched, 0, 3);
            _selectedPhase = -1;
            _isDragging = false;

            StatusReadout = Tf("rte.ui.dist_wires.status", "PHASES LOCKED: {0}/3", 0);
        }

        public override void Update(float deltaTime, Rectangle canvasRect, Vector2 mousePos)
        {
            if (_isDragging && !IsPrimaryMouseDown())
            {
                _isDragging = false;
            }

            int count = _latched.Count(l => l);
            StatusReadout = Tf("rte.ui.dist_wires.status", "PHASES LOCKED: {0}/3", count);
        }

        public override void OnMouseDown(MinigameMouseButton button, Vector2 mousePos, Rectangle canvasRect)
        {
            if (button != MinigameMouseButton.Left) return;

            UpdateLayout(canvasRect);

            // 1. Fechar trava inferior após o fio estar conectado no borne
            for (int slot = 0; slot < 3; slot++)
            {
                int phase = _lugPhaseOrder[slot];
                if (_connected[phase] && !_latched[phase] && _latchRects[slot].Contains(mousePos))
                {
                    _latched[phase] = true;
                    Context.Audio.PlayTorqueClick();

                    if (_latched.All(l => l))
                    {
                        CompleteSuccess();
                    }
                    return;
                }
            }

            // 2. Modo clique-e-clique: conectar fase selecionada do topo no borne inferior
            if (_selectedPhase >= 0 && !_isDragging)
            {
                for (int slot = 0; slot < 3; slot++)
                {
                    if (_lugRects[slot].Contains(mousePos))
                    {
                        TryConnectWireToSlot(_selectedPhase, slot);
                        _selectedPhase = -1;
                        return;
                    }
                }
            }

            // 3. Selecionar/iniciar arrasto de um fio na parte superior
            for (int phase = 0; phase < 3; phase++)
            {
                if (!_connected[phase] && _wireBaseRects[phase].Contains(mousePos))
                {
                    _selectedPhase = phase;
                    _isDragging = true;
                    Context.Audio.PlayWireSnap();
                    return;
                }
            }

            _selectedPhase = -1;
        }

        public override void OnMouseUp(MinigameMouseButton button, Vector2 mousePos, Rectangle canvasRect)
        {
            if (button != MinigameMouseButton.Left || _selectedPhase < 0 || !_isDragging) return;

            _isDragging = false;
            UpdateLayout(canvasRect);

            Vector2 jitter = Context.MotionTracker.MechanicalJitterPixels * (1f - 0.55f * Context.EffectiveSkillFactor);
            Vector2 dropPos = mousePos + jitter;
            float snapRadius = MathHelper.Lerp(S(24f), S(32f), Context.EffectiveSkillFactor);

            for (int slot = 0; slot < 3; slot++)
            {
                if (_lugRects[slot].Contains(dropPos) ||
                    Vector2.Distance(dropPos, _lugRects[slot].Center.ToVector2()) <= snapRadius)
                {
                    TryConnectWireToSlot(_selectedPhase, slot);
                    _selectedPhase = -1;
                    return;
                }
            }
        }

        private void TryConnectWireToSlot(int phase, int slot)
        {
            int targetPhase = _lugPhaseOrder[slot];
            if (targetPhase == phase)
            {
                _connected[phase] = true;
                Context.Audio.PlayWireSnap();
            }
            else
            {
                CompleteFailure();
            }
        }

        public override void Draw(SpriteBatch sb, Rectangle canvasRect, Vector2 mousePos)
        {
            UpdateLayout(canvasRect);

            MinigameRenderHelpers.DrawLeftText(
                sb,
                T("rte.ui.dist_wires.hint", "CONNECT PHASE & CLOSE LATCH"),
                new Vector2(canvasRect.X + S(8), canvasRect.Y + S(5)),
                MinigameRenderHelpers.TextMuted,
                0.68f * Scale);

            // Desenha os bornes de destino e travas na parte inferior
            for (int slot = 0; slot < 3; slot++)
            {
                int phase = _lugPhaseOrder[slot];
                bool isConn = _connected[phase];
                bool isLocked = _latched[phase];

                Rectangle lugR = _lugRects[slot];
                bool lugHover = _selectedPhase >= 0 && lugR.Contains(mousePos);
                MinigameRenderHelpers.DrawPanelBox(sb, lugR, MinigameRenderHelpers.RecessBg, PhaseColors[phase], lugHover ? 3 : 2);
                MinigameRenderHelpers.DrawCenteredText(sb, PhaseNames[phase], lugR.Center.ToVector2(), PhaseColors[phase], 0.72f * Scale);

                Rectangle latchR = _latchRects[slot];
                Color latchCol = isLocked
                    ? MinigameRenderHelpers.NominalGreen
                    : (isConn ? MinigameRenderHelpers.AmberAlert : MinigameRenderHelpers.BorderSteel);

                MinigameRenderHelpers.DrawPanelBox(sb, latchR, MinigameRenderHelpers.ChassisHeader, latchCol, 1);
                MinigameRenderHelpers.DrawCenteredText(sb, isLocked ? "LOCK" : "OPEN", latchR.Center.ToVector2(), latchCol, 0.64f * Scale);
            }

            // Desenha os terminais de origem no topo e os fios descendo para baixo
            for (int phase = 0; phase < 3; phase++)
            {
                Rectangle baseR = _wireBaseRects[phase];
                bool isSel = _selectedPhase == phase;
                MinigameRenderHelpers.DrawPanelBox(sb, baseR, MinigameRenderHelpers.ChassisHeader, PhaseColors[phase], isSel ? 2 : 1);
                MinigameRenderHelpers.DrawCenteredText(sb, PhaseNames[phase], baseR.Center.ToVector2(), PhaseColors[phase], 0.72f * Scale);

                Vector2 start = new Vector2(baseR.Center.X, baseR.Bottom);
                if (isSel)
                {
                    Vector2 jitter = Context.MotionTracker.MechanicalJitterPixels * (1f - 0.55f * Context.EffectiveSkillFactor);
                    MinigameRenderHelpers.DrawSegmentedWire(sb, start, mousePos + jitter, PhaseColors[phase], 4);
                }
                else if (_connected[phase])
                {
                    int slot = Array.IndexOf(_lugPhaseOrder, phase);
                    Vector2 end = new Vector2(_lugRects[slot].Center.X, _lugRects[slot].Top);
                    MinigameRenderHelpers.DrawSegmentedWire(sb, start, end, PhaseColors[phase], 4);
                }
            }
        }

        private void UpdateLayout(Rectangle canvas)
        {
            float colW = canvas.Width / 3f;
            int boxW = Si(58);

            for (int i = 0; i < 3; i++)
            {
                int cx = (int)(canvas.X + colW * (i + 0.5f));
                _wireBaseRects[i] = new Rectangle(cx - boxW / 2, canvas.Y + Si(23), boxW, Si(25));
                _lugRects[i] = new Rectangle(cx - boxW / 2, canvas.Bottom - Si(53), boxW, Si(25));
                _latchRects[i] = new Rectangle(cx - boxW / 2, canvas.Bottom - Si(25), boxW, Si(19));
            }
        }
    }
}
#endif