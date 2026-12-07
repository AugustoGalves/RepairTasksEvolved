#if CLIENT
using System;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using RepairTasksEvolved.Client.UI;

namespace RepairTasksEvolved.Client.Minigames.Implementations.PowerDistributor
{
    /// <summary>
    /// Minigame Busbar Connection: conecta 5 condutores (L1, L2, L3, N, PE) arrastando
    /// com o mouse pressionado (cima -> baixo ou baixo -> cima) e fecha as travas.
    /// </summary>
    public sealed class DistReconnectWiresMinigame : RepairMinigameBase
    {
        private const int ConductorCount = 5;

        private static readonly string[] ConductorLabels = { "L1", "L2", "L3", "N", "PE" };

        // L1: Marrom | L2: Preto | L3: Cinza | N: Azul-claro | PE: Verde e amarelo
        private static readonly Color[] ConductorPrimaryColors =
        {
            new Color(148, 90, 48, 255),
            new Color(52, 58, 68, 255),
            new Color(156, 164, 172, 255),
            new Color(88, 196, 245, 255),
            new Color(62, 192, 92, 255)
        };

        private static readonly Color[] ConductorSecondaryColors =
        {
            new Color(184, 122, 74, 255),
            new Color(108, 118, 132, 255),
            new Color(196, 204, 212, 255),
            new Color(145, 224, 255, 255),
            new Color(238, 205, 54, 255)
        };

        private enum EndpointSide : byte
        {
            None = 0,
            Top = 1,
            Bottom = 2
        }

        private readonly int[] _topConductorAtSlot = new int[ConductorCount];
        private readonly int[] _bottomConductorAtSlot = new int[ConductorCount];
        private readonly bool[] _connected = new bool[ConductorCount];
        private readonly bool[] _latched = new bool[ConductorCount];

        private readonly Rectangle[] _topTerminalRects = new Rectangle[ConductorCount];
        private readonly Rectangle[] _bottomTerminalRects = new Rectangle[ConductorCount];
        private readonly Rectangle[] _latchRects = new Rectangle[ConductorCount];

        private int _draggingConductor = -1;
        private EndpointSide _dragOriginSide = EndpointSide.None;
        private bool _observedMouseHeldDuringDrag;
        private Vector2 _currentPointerPos;

        protected override void OnInitialize()
        {
            for (int i = 0; i < ConductorCount; i++)
            {
                _topConductorAtSlot[i] = i;
                _bottomConductorAtSlot[i] = i;
                _connected[i] = false;
                _latched[i] = false;
            }

            // Garante embaralhamento real sem alinhamento trivial
            for (int attempt = 0; attempt < 8; attempt++)
            {
                ShuffleArray(_topConductorAtSlot);
                ShuffleArray(_bottomConductorAtSlot);

                int aligned = 0;
                for (int i = 0; i < ConductorCount; i++)
                {
                    if (_topConductorAtSlot[i] == _bottomConductorAtSlot[i])
                    {
                        aligned++;
                    }
                }

                if (aligned <= 1)
                {
                    break;
                }
            }

            ClearDragState();
            _currentPointerPos = Vector2.Zero;

            StatusReadout = Tf("rte.ui.dist_wires.status", "BUSBAR LOCKED: {0}/5", 0);
        }

        private void ShuffleArray(int[] array)
        {
            for (int i = array.Length - 1; i > 0; i--)
            {
                int j = Rng.Next(0, i + 1);
                (array[i], array[j]) = (array[j], array[i]);
            }
        }

        public override void Update(float deltaTime, Rectangle canvasRect, Vector2 mousePos)
        {
            _currentPointerPos = mousePos;

            if (_draggingConductor >= 0)
            {
                if (IsPrimaryMouseDown())
                {
                    _observedMouseHeldDuringDrag = true;
                }
                else if (_observedMouseHeldDuringDrag)
                {
                    // Só avalia soltura via polling se o botão já foi observado pressionado antes
                    // (evita cancelar o arrasto no frame inicial caso o input do HUD atrase 1 tick)
                    EvaluateDrop(mousePos, canvasRect);
                }
            }

            StatusReadout = Tf("rte.ui.dist_wires.status", "BUSBAR LOCKED: {0}/5", CountTrue(_latched));
        }

        public override void OnMouseDown(MinigameMouseButton button, Vector2 mousePos, Rectangle canvasRect)
        {
            if (button != MinigameMouseButton.Left) return;

            _currentPointerPos = mousePos;
            UpdateLayout(canvasRect);

            int hitPad = Math.Max(1, Si(1.5f));

            // 1. Fechar travas nos bornes inferiores após conexão concluída
            for (int slot = 0; slot < ConductorCount; slot++)
            {
                int cond = _bottomConductorAtSlot[slot];
                Rectangle hitRect = ExpandRect(_latchRects[slot], hitPad);
                if (hitRect.Contains(mousePos))
                {
                    if (_connected[cond] && !_latched[cond])
                    {
                        _latched[cond] = true;
                        Context.Audio.PlayTorqueClick();

                        if (CountTrue(_latched) == ConductorCount)
                        {
                            CompleteSuccess();
                        }
                    }
                    else if (!_connected[cond])
                    {
                        Context.Audio.PlayDialTick();
                    }
                    return;
                }
            }

            // 2. Iniciar arrasto a partir de um borne SUPERIOR (cima -> baixo)
            for (int slot = 0; slot < ConductorCount; slot++)
            {
                int cond = _topConductorAtSlot[slot];
                Rectangle hitRect = ExpandRect(_topTerminalRects[slot], hitPad);
                if (!_connected[cond] && hitRect.Contains(mousePos))
                {
                    _draggingConductor = cond;
                    _dragOriginSide = EndpointSide.Top;
                    _observedMouseHeldDuringDrag = IsPrimaryMouseDown();
                    Context.Audio.PlayWireSnap();
                    return;
                }
            }

            // 3. Iniciar arrasto a partir de um borne INFERIOR (baixo -> cima)
            for (int slot = 0; slot < ConductorCount; slot++)
            {
                int cond = _bottomConductorAtSlot[slot];
                Rectangle hitRect = ExpandRect(_bottomTerminalRects[slot], hitPad);
                if (!_connected[cond] && hitRect.Contains(mousePos))
                {
                    _draggingConductor = cond;
                    _dragOriginSide = EndpointSide.Bottom;
                    _observedMouseHeldDuringDrag = IsPrimaryMouseDown();
                    Context.Audio.PlayWireSnap();
                    return;
                }
            }

            ClearDragState();
        }

        public override void OnMouseUp(MinigameMouseButton button, Vector2 mousePos, Rectangle canvasRect)
        {
            if (button != MinigameMouseButton.Left || _draggingConductor < 0) return;

            _currentPointerPos = mousePos;
            EvaluateDrop(mousePos, canvasRect);
        }

        private void EvaluateDrop(Vector2 mousePos, Rectangle canvasRect)
        {
            if (_draggingConductor < 0) return;

            UpdateLayout(canvasRect);
            int draggedCond = _draggingConductor;
            EndpointSide originSide = _dragOriginSide;
            ClearDragState();

            int targetSlot = FindTargetSlotForDrop(mousePos, canvasRect, originSide);
            if (targetSlot >= 0)
            {
                int targetConductor = originSide == EndpointSide.Top
                    ? _bottomConductorAtSlot[targetSlot]
                    : _topConductorAtSlot[targetSlot];

                TryConnect(draggedCond, targetConductor);
                return;
            }

            // Solto fora de qualquer borne: cancela o arrasto atual sem penalidade
            Context.Audio.PlayDialTick();
        }

        private int FindTargetSlotForDrop(Vector2 pointerPos, Rectangle canvasRect, EndpointSide originSide)
        {
            if (originSide == EndpointSide.None) return -1;

            Rectangle[] targetRects = originSide == EndpointSide.Top
                ? _bottomTerminalRects
                : _topTerminalRects;

            int[] targetConductors = originSide == EndpointSide.Top
                ? _bottomConductorAtSlot
                : _topConductorAtSlot;

            int hitPad = Si(4f);

            // 1. Prioridade máxima: cursor diretamente dentro do borne de destino
            for (int slot = 0; slot < ConductorCount; slot++)
            {
                if (_connected[targetConductors[slot]]) continue;

                if (ExpandRect(targetRects[slot], hitPad).Contains(pointerPos))
                {
                    return slot;
                }
            }

            // 2. Snap por proximidade ao borne MAIS PRÓXIMO, limitado para nunca invadir o vizinho
            float colW = canvasRect.Width / (float)ConductorCount;
            float maxSnap = Math.Min(colW * 0.44f, MathHelper.Lerp(S(16f), S(22f), Context.EffectiveSkillFactor));

            int bestSlot = -1;
            float bestDist = maxSnap;

            for (int slot = 0; slot < ConductorCount; slot++)
            {
                if (_connected[targetConductors[slot]]) continue;

                float dist = Vector2.Distance(pointerPos, targetRects[slot].Center.ToVector2());
                if (dist <= bestDist)
                {
                    bestDist = dist;
                    bestSlot = slot;
                }
            }

            return bestSlot;
        }

        private void TryConnect(int sourceConductor, int targetConductor)
        {
            if (sourceConductor == targetConductor)
            {
                _connected[sourceConductor] = true;
                Context.Audio.PlayWireSnap();
            }
            else
            {
                CompleteFailure();
            }
        }

        private void ClearDragState()
        {
            _draggingConductor = -1;
            _dragOriginSide = EndpointSide.None;
            _observedMouseHeldDuringDrag = false;
        }

        public override void Draw(SpriteBatch sb, Rectangle canvasRect, Vector2 mousePos)
        {
            _currentPointerPos = mousePos;
            UpdateLayout(canvasRect);

            MinigameRenderHelpers.DrawLeftText(
                sb,
                T("rte.ui.dist_wires.hint", "BUSBAR: HOLD & DRAG EITHER WAY, THEN LOCK"),
                new Vector2(canvasRect.X + S(6), canvasRect.Y + S(4)),
                MinigameRenderHelpers.TextMuted,
                0.62f * Scale);

            int snapPreviewSlot = _draggingConductor >= 0
                ? FindTargetSlotForDrop(mousePos, canvasRect, _dragOriginSide)
                : -1;

            // Desenha bornes superiores (L1, L2, L3, N, PE)
            for (int slot = 0; slot < ConductorCount; slot++)
            {
                int cond = _topConductorAtSlot[slot];
                Rectangle r = _topTerminalRects[slot];
                bool isDraggingFromHere = _draggingConductor == cond && _dragOriginSide == EndpointSide.Top;
                bool isSnapTarget = _draggingConductor >= 0 && _dragOriginSide == EndpointSide.Bottom && snapPreviewSlot == slot;
                bool isHoverIdle = _draggingConductor < 0 && !_connected[cond] && r.Contains(mousePos);

                DrawConductorBadge(sb, r, cond, isDraggingFromHere || isSnapTarget || isHoverIdle, isBottomTerminal: false);
            }

            // Desenha bornes inferiores e suas travas
            for (int slot = 0; slot < ConductorCount; slot++)
            {
                int cond = _bottomConductorAtSlot[slot];
                Rectangle r = _bottomTerminalRects[slot];
                bool isDraggingFromHere = _draggingConductor == cond && _dragOriginSide == EndpointSide.Bottom;
                bool isSnapTarget = _draggingConductor >= 0 && _dragOriginSide == EndpointSide.Top && snapPreviewSlot == slot;
                bool isHoverIdle = _draggingConductor < 0 && !_connected[cond] && r.Contains(mousePos);

                DrawConductorBadge(sb, r, cond, isDraggingFromHere || isSnapTarget || isHoverIdle, isBottomTerminal: true);

                Rectangle latchR = _latchRects[slot];
                bool isLocked = _latched[cond];
                bool isConn = _connected[cond];
                bool latchHover = isConn && !isLocked && latchR.Contains(mousePos);

                Color latchCol = isLocked
                    ? MinigameRenderHelpers.NominalGreen
                    : (isConn ? MinigameRenderHelpers.AmberAlert : MinigameRenderHelpers.BorderSteel);

                MinigameRenderHelpers.DrawPanelBox(
                    sb,
                    latchR,
                    MinigameRenderHelpers.ChassisHeader,
                    latchHover ? MinigameRenderHelpers.CyanTelemetry : latchCol,
                    latchHover ? 2 : 1);

                MinigameRenderHelpers.DrawCenteredText(
                    sb,
                    isLocked ? "LOCK" : "OPEN",
                    latchR.Center.ToVector2(),
                    latchCol,
                    0.58f * Scale);
            }

            // Desenha cabos já conectados
            for (int cond = 0; cond < ConductorCount; cond++)
            {
                if (!_connected[cond]) continue;

                int topSlot = FindSlot(_topConductorAtSlot, cond);
                int botSlot = FindSlot(_bottomConductorAtSlot, cond);
                if (topSlot < 0 || botSlot < 0) continue;

                Vector2 topAnchor = new Vector2(_topTerminalRects[topSlot].Center.X, _topTerminalRects[topSlot].Bottom);
                Vector2 botAnchor = new Vector2(_bottomTerminalRects[botSlot].Center.X, _bottomTerminalRects[botSlot].Top);
                DrawBicolorConductor(sb, topAnchor, botAnchor, cond, isDragging: false);
            }

            // Desenha o cabo em arrasto sempre que _draggingConductor >= 0
            if (_draggingConductor >= 0)
            {
                int cond = _draggingConductor;
                int slot = _dragOriginSide == EndpointSide.Top
                    ? FindSlot(_topConductorAtSlot, cond)
                    : FindSlot(_bottomConductorAtSlot, cond);

                if (slot >= 0)
                {
                    Vector2 origin = _dragOriginSide == EndpointSide.Top
                        ? new Vector2(_topTerminalRects[slot].Center.X, _topTerminalRects[slot].Bottom)
                        : new Vector2(_bottomTerminalRects[slot].Center.X, _bottomTerminalRects[slot].Top);

                    Vector2 tipPos = _currentPointerPos + GetJitter(0.65f);
                    if (snapPreviewSlot >= 0)
                    {
                        Rectangle targetRect = _dragOriginSide == EndpointSide.Top
                            ? _bottomTerminalRects[snapPreviewSlot]
                            : _topTerminalRects[snapPreviewSlot];
                        tipPos = _dragOriginSide == EndpointSide.Top
                            ? new Vector2(targetRect.Center.X, targetRect.Top)
                            : new Vector2(targetRect.Center.X, targetRect.Bottom);
                    }

                    DrawBicolorConductor(sb, origin, tipPos, cond, isDragging: true);

                    float tipRadius = Math.Max(4f, S(5f));
                    Color tipColor = snapPreviewSlot >= 0
                        ? MinigameRenderHelpers.NominalGreen
                        : MinigameRenderHelpers.CyanTelemetry;
                    MinigameRenderHelpers.DrawCircleOutline(sb, tipPos, tipRadius, tipColor, 12, 2);
                }
            }
        }

        private void DrawConductorBadge(SpriteBatch sb, Rectangle rect, int conductorIndex, bool highlight, bool isBottomTerminal)
        {
            Color primary = ConductorPrimaryColors[conductorIndex];
            Color secondary = ConductorSecondaryColors[conductorIndex];
            Color border = highlight ? MinigameRenderHelpers.CyanTelemetry : secondary;

            MinigameRenderHelpers.DrawPanelBox(sb, rect, MinigameRenderHelpers.RecessBg, border, highlight ? 2 : 1);

            int stripeH = Math.Max(3, Si(4f));
            var stripeRect = new Rectangle(rect.X + 2, rect.Y + 2, rect.Width - 4, stripeH);
            if (conductorIndex == 4) // PE: verde e amarelo
            {
                int halfW = stripeRect.Width / 2;
                GUI.DrawRectangle(sb, new Rectangle(stripeRect.X, stripeRect.Y, halfW, stripeRect.Height), primary, isFilled: true);
                GUI.DrawRectangle(sb, new Rectangle(stripeRect.X + halfW, stripeRect.Y, stripeRect.Width - halfW, stripeRect.Height), secondary, isFilled: true);
            }
            else
            {
                GUI.DrawRectangle(sb, stripeRect, primary, isFilled: true);
            }

            // Pino de engate na borda interna do borne
            int pinW = Math.Max(4, Si(6f));
            int pinH = Math.Max(2, Si(3f));
            int pinY = isBottomTerminal ? rect.Y - pinH : rect.Bottom;
            GUI.DrawRectangle(
                sb,
                new Rectangle(rect.Center.X - pinW / 2, pinY, pinW, pinH),
                highlight ? MinigameRenderHelpers.CyanTelemetry : MinigameRenderHelpers.BorderSteel,
                isFilled: true);

            Color textColor = conductorIndex == 1 ? MinigameRenderHelpers.TextPrimary : secondary;
            MinigameRenderHelpers.DrawCenteredText(
                sb,
                ConductorLabels[conductorIndex],
                new Vector2(rect.Center.X, rect.Center.Y + Si(2f)),
                textColor,
                0.62f * Scale);
        }

        private void DrawBicolorConductor(SpriteBatch sb, Vector2 start, Vector2 end, int conductorIndex, bool isDragging)
        {
            Color primary = ConductorPrimaryColors[conductorIndex];
            Color secondary = ConductorSecondaryColors[conductorIndex];

            const int segments = 14;
            float sag = Math.Min(S(14f), Math.Abs(end.X - start.X) * 0.08f + S(4f));
            Vector2 mid = (start + end) * 0.5f + new Vector2(0f, sag);

            int outerW = Math.Max(5, Si(6.5f));
            int innerW = Math.Max(3, Si(4.2f));
            int coreW = Math.Max(1, Si(1.6f));

            for (int i = 0; i < segments; i++)
            {
                float t0 = (float)i / segments;
                float t1 = (float)(i + 1) / segments;
                Vector2 p0 = EvalQuadBezier(start, mid, end, t0);
                Vector2 p1 = EvalQuadBezier(start, mid, end, t1);

                GUI.DrawLine(sb, p0, p1, new Color(16, 20, 24, 240), width: outerW);

                if (conductorIndex == 4) // PE: listras alternadas verde e amarelo
                {
                    Color segColor = ((i / 2) % 2 == 0) ? primary : secondary;
                    GUI.DrawLine(sb, p0, p1, segColor, width: innerW);
                }
                else
                {
                    GUI.DrawLine(sb, p0, p1, primary, width: innerW);
                    GUI.DrawLine(sb, p0, p1, secondary * (isDragging ? 0.85f : 0.6f), width: coreW);
                }
            }
        }

        private static Vector2 EvalQuadBezier(Vector2 p0, Vector2 p1, Vector2 p2, float t)
        {
            float u = 1f - t;
            return (u * u * p0) + (2f * u * t * p1) + (t * t * p2);
        }

        private static Rectangle ExpandRect(Rectangle rect, int pad)
        {
            return new Rectangle(rect.X - pad, rect.Y - pad, rect.Width + pad * 2, rect.Height + pad * 2);
        }

        private static int FindSlot(int[] slotArray, int conductorIndex)
        {
            for (int i = 0; i < slotArray.Length; i++)
            {
                if (slotArray[i] == conductorIndex)
                {
                    return i;
                }
            }
            return -1;
        }

        private void UpdateLayout(Rectangle canvas)
        {
            float colW = canvas.Width / (float)ConductorCount;
            int boxW = Math.Min(Si(44f), Math.Max(Si(28f), (int)MathF.Floor(colW) - Si(4f)));
            int termH = Si(22f);
            int latchH = Si(17f);

            for (int i = 0; i < ConductorCount; i++)
            {
                int cx = (int)MathF.Round(canvas.X + colW * (i + 0.5f));
                _topTerminalRects[i] = new Rectangle(cx - boxW / 2, canvas.Y + Si(19f), boxW, termH);
                _bottomTerminalRects[i] = new Rectangle(cx - boxW / 2, canvas.Bottom - Si(45f), boxW, termH);
                _latchRects[i] = new Rectangle(cx - boxW / 2, canvas.Bottom - Si(20f), boxW, latchH);
            }
        }
    }
}
#endif