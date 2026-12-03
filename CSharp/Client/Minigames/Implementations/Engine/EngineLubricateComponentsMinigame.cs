#if CLIENT
using System;
using System.Linq;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using RepairTasksEvolved.Client.UI;

namespace RepairTasksEvolved.Client.Minigames.Implementations.Engine
{
    public sealed class EngineLubricateComponentsMinigame : RepairMinigameBase
    {
        private static readonly int[] IsoGrades = { 32, 68, 150 };

        private sealed class BearingLine
        {
            public float AirPercent = 100f;
            public float PressureBar = 0f;
            public bool PurgeOpen = false;
            public bool Completed = false;
        }

        private int _engineRpm;
        private int _operatingTempC;
        private int _requiredIsoGrade;
        private int _selectedIsoGrade = 68;
        private readonly BearingLine[] _lines = new BearingLine[3];

        private readonly Rectangle[] _isoBtns = new Rectangle[3];
        private readonly Rectangle[] _purgeBtns = new Rectangle[3];
        private readonly Rectangle[] _pumpBtns = new Rectangle[3];

        protected override void OnInitialize()
        {
            int regime = Rng.Next(0, 3);
            switch (regime)
            {
                case 0:
                    _engineRpm = 3400;
                    _operatingTempC = 48;
                    _requiredIsoGrade = 32;
                    break;
                case 1:
                    _engineRpm = 1750;
                    _operatingTempC = 72;
                    _requiredIsoGrade = 68;
                    break;
                default:
                    _engineRpm = 480;
                    _operatingTempC = 92;
                    _requiredIsoGrade = 150;
                    break;
            }

            _selectedIsoGrade = IsoGrades[(regime + 1) % 3];
            for (int i = 0; i < 3; i++)
            {
                _lines[i] = new BearingLine();
            }

            StatusReadout = $"{_engineRpm}RPM / {_operatingTempC}°C";
        }

        public override void Update(float deltaTime, Rectangle canvasRect, Vector2 mousePos) { }

        public override void OnMouseDown(MinigameMouseButton button, Vector2 mousePos, Rectangle canvasRect)
        {
            if (button != MinigameMouseButton.Left) return;

            UpdateLayout(canvasRect);

            for (int g = 0; g < IsoGrades.Length; g++)
            {
                if (_isoBtns[g].Contains(mousePos))
                {
                    _selectedIsoGrade = IsoGrades[g];
                    Context.Audio.PlayDialTick();
                    return;
                }
            }

            for (int i = 0; i < 3; i++)
            {
                BearingLine line = _lines[i];
                if (line.Completed) continue;

                if (_purgeBtns[i].Contains(mousePos))
                {
                    line.PurgeOpen = !line.PurgeOpen;
                    if (line.PurgeOpen) line.PressureBar = 0f;
                    Context.Audio.PlaySwitchToggle();
                    return;
                }

                if (_pumpBtns[i].Contains(mousePos))
                {
                    PumpBearingLine(line);
                    return;
                }
            }
        }

        private void PumpBearingLine(BearingLine line)
        {
            if (_selectedIsoGrade != _requiredIsoGrade)
            {
                CompleteFailure();
                return;
            }

            Context.Audio.PlayLiquidOrAir();

            if (line.PurgeOpen)
            {
                float purgeStep = MathHelper.Lerp(34f, 50f, Context.EffectiveSkillFactor);
                line.AirPercent = Math.Max(0f, line.AirPercent - purgeStep);
                return;
            }

            if (line.AirPercent > 5f)
            {
                CompleteFailure();
                return;
            }

            // Guaranteed to always land inside [4.0, 5.4] regardless of skill level
            float barStep = MathHelper.Lerp(1.15f, 0.95f, Context.EffectiveSkillFactor);
            line.PressureBar += barStep;

            if (line.PressureBar > 6.5f)
            {
                CompleteFailure();
                return;
            }

            if (line.PressureBar >= 4.0f && line.PressureBar <= 5.4f)
            {
                line.Completed = true;
                Context.Audio.PlayBeepSuccess();

                if (_lines.All(l => l.Completed))
                    CompleteSuccess();
            }
        }

        public override void Draw(SpriteBatch sb, Rectangle canvasRect, Vector2 mousePos)
        {
            UpdateLayout(canvasRect);

            MinigameRenderHelpers.DrawLeftText(sb,
                Tf("rte.ui.eng_lub.regime", "REGIME: {0}RPM {1}°C", _engineRpm, _operatingTempC),
                new Vector2(canvasRect.X + S(6), canvasRect.Y + S(4)),
                MinigameRenderHelpers.AmberAlert, 0.68f * Scale);

            MinigameRenderHelpers.DrawLeftText(sb,
                ">2500:VG32 | 1k-2.5k:VG68 | <1k:VG150",
                new Vector2(canvasRect.X + S(6), canvasRect.Y + S(16)),
                MinigameRenderHelpers.TextMuted, 0.60f * Scale);

            for (int g = 0; g < IsoGrades.Length; g++)
            {
                bool sel = IsoGrades[g] == _selectedIsoGrade;
                MinigameRenderHelpers.DrawActionButton(
                    sb, _isoBtns[g], $"ISO VG {IsoGrades[g]}", mousePos,
                    sel ? MinigameRenderHelpers.NominalGreen : MinigameRenderHelpers.CyanTelemetry);
            }

            for (int i = 0; i < 3; i++)
            {
                BearingLine line = _lines[i];
                int y = _purgeBtns[i].Y;

                string status = line.Completed
                    ? Tf("rte.ui.eng_lub.line_ok", "B{0}: {1:0.0}bar OK", i + 1, line.PressureBar)
                    : (line.AirPercent > 0f ? Tf("rte.ui.eng_lub.line_air", "B{0}: AIR {1:0}%", i + 1, line.AirPercent) : Tf("rte.ui.eng_lub.line_press", "B{0}: {1:0.0}/4.5b", i + 1, line.PressureBar));

                Color stCol = line.Completed
                    ? MinigameRenderHelpers.NominalGreen
                    : (line.AirPercent > 0f ? MinigameRenderHelpers.AmberAlert : MinigameRenderHelpers.CyanTelemetry);

                MinigameRenderHelpers.DrawLeftText(sb, status, new Vector2(canvasRect.X + S(6), y + S(3)), stCol, 0.66f * Scale);

                MinigameRenderHelpers.DrawActionButton(
                    sb, _purgeBtns[i], line.PurgeOpen ? T("rte.ui.eng_lub.purge_open", "PURGE:OP") : T("rte.ui.eng_lub.purge_closed", "PURGE:CL"), mousePos,
                    line.PurgeOpen ? MinigameRenderHelpers.AmberAlert : MinigameRenderHelpers.BorderHighlight,
                    enabled: !line.Completed);

                MinigameRenderHelpers.DrawActionButton(
                    sb, _pumpBtns[i], T("rte.ui.eng_lub.pump", "PUMP"), mousePos,
                    MinigameRenderHelpers.NominalGreen,
                    enabled: !line.Completed);
            }
        }

        private void UpdateLayout(Rectangle canvas)
        {
            int gap = Si(5);
            int btnW = (canvas.Width - gap * 4) / 3;
            int isoY = canvas.Y + Si(30);
            for (int g = 0; g < 3; g++)
            {
                _isoBtns[g] = new Rectangle(canvas.X + gap + g * (btnW + gap), isoY, btnW, Si(19));
            }

            int startY = canvas.Y + Si(56);
            int rowStep = Si(32);

            for (int i = 0; i < 3; i++)
            {
                int y = startY + i * rowStep;
                _purgeBtns[i] = new Rectangle(canvas.Right - Si(122), y, Si(56), Si(22));
                _pumpBtns[i] = new Rectangle(canvas.Right - Si(62), y, Si(56), Si(22));
            }
        }
    }
}
#endif
