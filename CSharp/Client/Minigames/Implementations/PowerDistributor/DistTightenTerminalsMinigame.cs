#if CLIENT
using System;
using System.Linq;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using RepairTasksEvolved.Client.UI;

namespace RepairTasksEvolved.Client.Minigames.Implementations.PowerDistributor
{
    public sealed class DistTightenTerminalsMinigame : RepairMinigameBase
    {
        private const float MaxGaugeTorque = 40f;

        private readonly float[] _targetMinNm = new float[4];
        private readonly float[] _targetMaxNm = new float[4];
        private readonly float[] _boltTorqueNm = new float[4];
        private readonly bool[] _boltCompleted = new bool[4];
        private readonly Vector2[] _boltCenters = new Vector2[4];

        private float _shearLimitNm;
        private int _activeBolt = -1;
        private int _focusedBolt = 0;
        private bool _wasSpaceHolding;
        private bool _clickSoundPlayedForCurrentHold;
        private float _wrenchAnimAngle;

        protected override void OnInitialize()
        {
            float[] baseNominals = { 22f, 26f, 24f, 28f };
            float halfBand = MathHelper.Lerp(2.0f, 3.2f, Context.EffectiveSkillFactor);

            for (int i = 0; i < 4; i++)
            {
                float nom = baseNominals[(i + Rng.Next(0, 4)) % 4];
                _targetMinNm[i] = nom - halfBand;
                _targetMaxNm[i] = nom + halfBand;
                _boltTorqueNm[i] = Rng.Next(3, 8);
                _boltCompleted[i] = false;
            }

            _shearLimitNm = 35.5f;
            _activeBolt = -1;
            _focusedBolt = 0;
            _wasSpaceHolding = false;
            _clickSoundPlayedForCurrentHold = false;
            _wrenchAnimAngle = 0f;

            UpdateStatusReadout();
        }

        public override void Update(float deltaTime, Rectangle canvasRect, Vector2 mousePos)
        {
            bool primaryDown = IsPrimaryMouseDown();
            bool mouseHeld = _activeBolt >= 0 && primaryDown;
            bool spaceHeld = PlayerInput.KeyDown(Keys.Space) && !_boltCompleted[_focusedBolt];

            int holdingBolt = mouseHeld ? _activeBolt : (spaceHeld ? _focusedBolt : -1);

            if (holdingBolt >= 0)
            {
                if (!mouseHeld && spaceHeld && !_wasSpaceHolding)
                {
                    _clickSoundPlayedForCurrentHold = false;
                }

                float instabilityFactor = Context.SubmarineInstability * (1f - 0.5f * Context.EffectiveSkillFactor);
                float rate = 16.5f + instabilityFactor * 5.0f;

                _boltTorqueNm[holdingBolt] += rate * deltaTime;
                _wrenchAnimAngle += deltaTime * 5.5f;

                if (_boltTorqueNm[holdingBolt] >= _targetMinNm[holdingBolt] &&
                    _boltTorqueNm[holdingBolt] <= _targetMaxNm[holdingBolt] &&
                    !_clickSoundPlayedForCurrentHold)
                {
                    _clickSoundPlayedForCurrentHold = true;
                    Context.Audio.PlayTorqueClick();
                }

                if (_boltTorqueNm[holdingBolt] >= _shearLimitNm)
                {
                    CompleteFailure();
                    return;
                }

                UpdateStatusReadout();
            }
            else
            {
                if (_activeBolt >= 0 && !primaryDown)
                {
                    EvaluateBoltRelease(_activeBolt);
                    _activeBolt = -1;
                    _clickSoundPlayedForCurrentHold = false;
                }
                else if (_wasSpaceHolding && !spaceHeld)
                {
                    EvaluateBoltRelease(_focusedBolt);
                    _clickSoundPlayedForCurrentHold = false;
                }
            }

            _wasSpaceHolding = spaceHeld && !mouseHeld;
        }

        private void EvaluateBoltRelease(int boltIndex)
        {
            if (boltIndex < 0 || boltIndex >= 4 || _boltCompleted[boltIndex]) return;

            float torque = _boltTorqueNm[boltIndex];
            if (torque >= _targetMinNm[boltIndex] && torque <= _targetMaxNm[boltIndex])
            {
                _boltCompleted[boltIndex] = true;
                Context.Audio.PlayBeepSuccess();

                if (_boltCompleted.All(b => b))
                {
                    CompleteSuccess();
                    return;
                }

                for (int next = 0; next < 4; next++)
                {
                    if (!_boltCompleted[next])
                    {
                        _focusedBolt = next;
                        break;
                    }
                }
            }

            UpdateStatusReadout();
        }

        public override void OnMouseDown(MinigameMouseButton button, Vector2 mousePos, Rectangle canvasRect)
        {
            if (button != MinigameMouseButton.Left) return;

            UpdateLayout(canvasRect, out float boltRadius, out _);
            for (int i = 0; i < 4; i++)
            {
                if (!_boltCompleted[i] && Vector2.Distance(mousePos, _boltCenters[i]) <= boltRadius + S(6f))
                {
                    _activeBolt = i;
                    _focusedBolt = i;
                    _clickSoundPlayedForCurrentHold = false;
                    UpdateStatusReadout();
                    return;
                }
            }
        }

        public override void OnMouseUp(MinigameMouseButton button, Vector2 mousePos, Rectangle canvasRect)
        {
            if (button == MinigameMouseButton.Left && _activeBolt >= 0)
            {
                EvaluateBoltRelease(_activeBolt);
                _activeBolt = -1;
                _clickSoundPlayedForCurrentHold = false;
            }
        }

        public override void OnKeyDown(Keys key)
        {
            if (key == Keys.Tab || key == Keys.Right || key == Keys.D)
            {
                _focusedBolt = (_focusedBolt + 1) % 4;
                Context.Audio.PlayDialTick();
                UpdateStatusReadout();
            }
            else if (key == Keys.Left || key == Keys.A)
            {
                _focusedBolt = (_focusedBolt + 3) % 4;
                Context.Audio.PlayDialTick();
                UpdateStatusReadout();
            }
        }

        private void UpdateStatusReadout()
        {
            int done = _boltCompleted.Count(b => b);
            int idx = _activeBolt >= 0 ? _activeBolt : _focusedBolt;
            StatusReadout = Tf("rte.ui.dist_term.status", "LUGS:{0}/4 | T{1}: {2:0}-{3:0}N·m", done, idx + 1, _targetMinNm[idx], _targetMaxNm[idx]);
        }

        public override void Draw(SpriteBatch sb, Rectangle canvasRect, Vector2 mousePos)
        {
            UpdateLayout(canvasRect, out float boltRadius, out Vector2 dialCenter);

            var plateRect = new Rectangle(canvasRect.X + Si(8), canvasRect.Y + Si(18), canvasRect.Width - Si(16), canvasRect.Height - Si(24));
            MinigameRenderHelpers.DrawPanelBox(sb, plateRect, new Color(40, 28, 22, 245), new Color(176, 118, 66, 255), 2);

            int railH = Si(8);
            GUI.DrawRectangle(sb, new Rectangle(plateRect.X + Si(16), (int)_boltCenters[0].Y - railH / 2, plateRect.Width - Si(32), railH), new Color(168, 102, 54, 150), isFilled: true);
            GUI.DrawRectangle(sb, new Rectangle(plateRect.X + Si(16), (int)_boltCenters[2].Y - railH / 2, plateRect.Width - Si(32), railH), new Color(168, 102, 54, 150), isFilled: true);

            int refIdx = _activeBolt >= 0 ? _activeBolt : _focusedBolt;
            MinigameRenderHelpers.DrawCenteredText(
                sb,
                Tf("rte.ui.dist_term.target_lug", "T{0} TARGET: {1:0.0} - {2:0.0} N·m", refIdx + 1, _targetMinNm[refIdx], _targetMaxNm[refIdx]),
                new Vector2(canvasRect.Center.X, canvasRect.Y + S(9)),
                MinigameRenderHelpers.AmberAlert,
                0.68f * Scale);

            for (int i = 0; i < 4; i++)
            {
                Vector2 c = _boltCenters[i];
                bool done = _boltCompleted[i];
                bool active = _activeBolt == i || (_wasSpaceHolding && _focusedBolt == i);
                bool hovered = !done && Vector2.Distance(mousePos, c) <= boltRadius + S(6f);

                Color boltCol = done
                    ? MinigameRenderHelpers.NominalGreen
                    : (active ? MinigameRenderHelpers.CyanTelemetry : (hovered || _focusedBolt == i ? MinigameRenderHelpers.AmberAlert : MinigameRenderHelpers.BorderHighlight));

                MinigameRenderHelpers.DrawCircleOutline(sb, c, boltRadius, boltCol, 6, active ? 3 : 2);

                if (active)
                {
                    Vector2 arm = new Vector2(MathF.Cos(_wrenchAnimAngle), MathF.Sin(_wrenchAnimAngle)) * (boltRadius + S(10f));
                    GUI.DrawLine(sb, c, c + arm, MinigameRenderHelpers.CyanTelemetry, 3);
                }

                float rot = (_boltTorqueNm[i] / MaxGaugeTorque) * MathHelper.Pi * 1.5f;
                Vector2 slotDir = new Vector2(MathF.Cos(rot), MathF.Sin(rot)) * (boltRadius * 0.55f);
                GUI.DrawLine(sb, c - slotDir, c + slotDir, boltCol, 2);

                string label = done ? $"T{i + 1} OK" : $"T{i + 1}: {_boltTorqueNm[i]:0}Nm";
                MinigameRenderHelpers.DrawCenteredText(sb, label, new Vector2(c.X, c.Y + boltRadius + S(9)), boltCol, 0.62f * Scale);
            }

            float currentTorque = _boltTorqueNm[refIdx];
            bool inZone = currentTorque >= _targetMinNm[refIdx] && currentTorque <= _targetMaxNm[refIdx];
            bool overZone = currentTorque > _targetMaxNm[refIdx];
            Color needleCol = overZone
                ? MinigameRenderHelpers.CriticalRed
                : (inZone ? MinigameRenderHelpers.NominalGreen : MinigameRenderHelpers.CyanTelemetry);

            float dialR = S(24f);
            MinigameRenderHelpers.DrawRotaryDial(
                sb,
                dialCenter,
                dialR,
                currentTorque / MaxGaugeTorque,
                inZone ? T("rte.ui.dist_term.click", "CLICK!") : "N·m",
                $"{currentTorque:0.0} N·m",
                needleCol,
                _activeBolt >= 0 || _wasSpaceHolding);

            MinigameRenderHelpers.DrawStatusLed(sb, dialCenter + new Vector2(0f, -dialR - S(18f)), S(3.5f), MinigameRenderHelpers.NominalGreen, inZone);
        }

        private void UpdateLayout(Rectangle canvas, out float boltRadius, out Vector2 dialCenter)
        {
            boltRadius = S(13f);
            int leftX = canvas.X + Si(46);
            int rightX = canvas.Right - Si(46);
            int topY = canvas.Y + Si(46);
            int botY = canvas.Bottom - Si(36);

            _boltCenters[0] = new Vector2(leftX, topY);
            _boltCenters[1] = new Vector2(rightX, topY);
            _boltCenters[2] = new Vector2(leftX, botY);
            _boltCenters[3] = new Vector2(rightX, botY);

            dialCenter = new Vector2(canvas.Center.X, canvas.Center.Y + S(6f));
        }
    }
}
#endif