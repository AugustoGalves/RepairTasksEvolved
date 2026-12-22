#if CLIENT
using System;
using System.Collections.Generic;
using System.Globalization;
using Barotrauma;
using Barotrauma.Networking;
using HarmonyLib;
using Microsoft.Xna.Framework;
using RepairTasksEvolved.Config;
using RepairTasksEvolved.Core;
using RepairTasksEvolved.Minigames;
using RepairTasksEvolved.Networking;

namespace RepairTasksEvolved.Client.UI
{
    /// <summary>
    /// Menu de configurações in-game do Repair Tasks Evolved no estilo nativo do SettingsMenu do Barotrauma.
    /// Aba 1: Jogabilidade e Dificuldade | Aba 2: Minigames | Aba 3: Interface e Miscelânea.
    /// </summary>
    public static class ModSettingsMenu
    {
        private static readonly Color HeaderTitleColor = new Color(224, 211, 182, 255);
        private static readonly Color ControlLabelColor = new Color(214, 206, 184, 255);
        private static readonly Color ControlValueColor = new Color(208, 218, 212, 255);
        private static readonly Color SectionHeaderColor = new Color(156, 174, 166, 255);
        private static readonly Color DisabledLabelColor = new Color(132, 140, 136, 180);

        private static readonly EquipmentCategory[] LeftMinigameCategories =
        {
            EquipmentCategory.NuclearReactor,
            EquipmentCategory.OxygenGenerator,
            EquipmentCategory.Engine,
            EquipmentCategory.LargePump,
            EquipmentCategory.SmallPump,
            EquipmentCategory.TurretLoader
        };

        private static readonly EquipmentCategory[] RightMinigameCategories =
        {
            EquipmentCategory.NavigationTerminal,
            EquipmentCategory.StatusMonitor,
            EquipmentCategory.PowerDistributor,
            EquipmentCategory.Battery,
            EquipmentCategory.Door,
            EquipmentCategory.SecureCabinet,
            EquipmentCategory.Turret
        };

        private sealed class SliderBinding
        {
            public readonly GUITextBlock TitleLabel;
            public readonly GUIScrollBar Slider;
            public readonly GUITextBlock ValueLabel;
            public readonly Func<ModSettings, float> Getter;
            public readonly Action<ModSettings, float> Setter;
            public readonly Func<float, string> Formatter;
            public readonly bool IsClientLocal;
            public readonly Func<ModSettings, bool>? EnabledPredicate;

            public SliderBinding(
                GUITextBlock titleLabel,
                GUIScrollBar slider,
                GUITextBlock valueLabel,
                Func<ModSettings, float> getter,
                Action<ModSettings, float> setter,
                Func<float, string> formatter,
                bool isClientLocal,
                Func<ModSettings, bool>? enabledPredicate = null)
            {
                TitleLabel = titleLabel;
                Slider = slider;
                ValueLabel = valueLabel;
                Getter = getter;
                Setter = setter;
                Formatter = formatter;
                IsClientLocal = isClientLocal;
                EnabledPredicate = enabledPredicate;
            }
        }

        private sealed class ToggleBinding
        {
            public readonly GUITickBox TickBox;
            public readonly Func<ModSettings, bool> Getter;
            public readonly Action<ModSettings, bool> Setter;
            public readonly bool IsClientLocal;

            public ToggleBinding(
                GUITickBox tickBox,
                Func<ModSettings, bool> getter,
                Action<ModSettings, bool> setter,
                bool isClientLocal)
            {
                TickBox = tickBox;
                Getter = getter;
                Setter = setter;
                IsClientLocal = isClientLocal;
            }
        }

        private static GUIMessageBox? _activeBox;
        private static ModSettings _draft = new ModSettings();
        private static bool _syncSubscribed;
        private static bool _suppressEvents;
        private static bool _hidPauseMenu;
        private static int _activeTabIndex;

        private static readonly List<GUIButton> TabButtons = new List<GUIButton>(3);
        private static readonly List<GUIComponent> TabPages = new List<GUIComponent>(3);
        private static readonly List<SliderBinding> SliderBindings = new List<SliderBinding>(12);
        private static readonly List<ToggleBinding> ToggleBindings = new List<ToggleBinding>(20);
        private static GUIDropDown? _policyDropdown;
        private static GUITextBlock? _policyTitleLabel;
        private static GUIButton? _enableAllMinigamesBtn;
        private static GUIButton? _disableAllMinigamesBtn;

        public static bool IsOpen => _activeBox != null && !_activeBox.Closed && GUIMessageBox.MessageBoxes.Contains(_activeBox);

        public static bool CanEditServerSettings =>
            GameMain.IsSingleplayer ||
            GameMain.Client == null ||
            GameMain.Client.HasPermission(ClientPermissions.ManageSettings);

        public static void Open()
        {
            Close();

            // Oculta visualmente o PauseMenu mantendo PauseMenuOpen = true (igual ao SettingsMenu vanilla),
            // para evitar que o menu de pausa cubra a janela e manter o jogo pausado em Singleplayer.
            if (GUI.PauseMenuOpen && GUI.PauseMenu != null && GUI.PauseMenu.Visible)
            {
                GUI.PauseMenu.Visible = false;
                _hidPauseMenu = true;
            }

            _draft = new ModSettings();
            _draft.CopyFrom(ModSettings.Current);
            _activeTabIndex = 0;

            bool canEditServer = CanEditServerSettings;
            bool isMultiplayer = !GameMain.IsSingleplayer && GameMain.Client != null;

            _activeBox = new GUIMessageBox(
                headerText: string.Empty,
                text: string.Empty,
                buttons: Array.Empty<LocalizedString>(),
                relativeSize: new Vector2(0.62f, 0.78f),
                minSize: new Point(780, 580),
                tag: "rte.settings_menu",
                hideCloseButton: true)
            {
                DrawOnTop = true
            };

            if (_activeBox.Header != null)
            {
                _activeBox.Header.Visible = false;
                _activeBox.Header.IgnoreLayoutGroups = true;
            }
            if (_activeBox.Text != null)
            {
                _activeBox.Text.Visible = false;
                _activeBox.Text.IgnoreLayoutGroups = true;
            }

            GUILayoutGroup root = _activeBox.Content;
            root.AbsoluteSpacing = Math.Max(6, (int)MathF.Round(8f * GUI.Scale));
            root.Stretch = true;

            // 1. Cabeçalho superior no estilo vanilla.
            BuildHeader(root, isMultiplayer, canEditServer);

            // 2. Abas nativas GUITabButton coladas sobre o painel InnerFrameDark.
            var mainBody = new GUILayoutGroup(
                new RectTransform(new Vector2(1.0f, 0.80f), root.RectTransform),
                isHorizontal: false)
            {
                Stretch = true,
                AbsoluteSpacing = 0
            };

            int tabHeight = Math.Max(30, (int)MathF.Round(34f * GUI.Scale));
            var tabBar = new GUILayoutGroup(
                new RectTransform(new Vector2(1.0f, 0.0f), mainBody.RectTransform)
                {
                    MinSize = new Point(0, tabHeight),
                    MaxSize = new Point(int.MaxValue, tabHeight)
                },
                isHorizontal: true)
            {
                Stretch = true,
                AbsoluteSpacing = Math.Max(4, (int)MathF.Round(5f * GUI.Scale))
            };

            AddTabButton(tabBar, 0, T("rte.menu.tab.gameplay", "Gameplay & Difficulty"));
            AddTabButton(tabBar, 1, T("rte.menu.tab.minigames", "Minigames"));
            AddTabButton(tabBar, 2, T("rte.menu.tab.interface_misc", "Interface & Misc"));

            // 3. Painel escuro recuado nativo (InnerFrameDark).
            var darkPanel = new GUIFrame(
                new RectTransform(new Vector2(1.0f, 0.90f), mainBody.RectTransform),
                style: "InnerFrameDark")
            {
                CanBeFocused = false
            };

            BuildGameplayTab(darkPanel, canEditServer);
            BuildMinigamesTab(darkPanel, canEditServer);
            BuildInterfaceMiscTab(darkPanel, canEditServer);

            // 4. Rodapé simétrico idêntico ao SettingsMenu vanilla: [ FECHAR ]  [ APLICAR ]
            int footerH = Math.Max(34, (int)MathF.Round(38f * GUI.Scale));
            var footer = new GUILayoutGroup(
                new RectTransform(new Vector2(1.0f, 0.0f), root.RectTransform)
                {
                    MinSize = new Point(0, footerH),
                    MaxSize = new Point(int.MaxValue, footerH)
                },
                isHorizontal: true)
            {
                Stretch = true,
                AbsoluteSpacing = Math.Max(8, (int)MathF.Round(10f * GUI.Scale))
            };

            var closeBtn = new GUIButton(
                new RectTransform(new Vector2(0.50f, 1.0f), footer.RectTransform),
                T("rte.menu.btn.cancel", "Close"),
                style: "GUIButton")
            {
                ForceUpperCase = ForceUpperCase.Yes,
                OnClicked = (_, __) =>
                {
                    Close();
                    return true;
                }
            };
            closeBtn.TextBlock.AutoScaleHorizontal = true;

            var applyBtn = new GUIButton(
                new RectTransform(new Vector2(0.50f, 1.0f), footer.RectTransform),
                T("rte.menu.btn.apply", "Apply"),
                style: "GUIButton")
            {
                ForceUpperCase = ForceUpperCase.Yes,
                OnClicked = (_, __) =>
                {
                    ApplyAndSave(canEditServer);
                    SoundPlayer.PlayUISound(GUISoundType.Increase);
                    Close();
                    return true;
                }
            };
            applyBtn.TextBlock.AutoScaleHorizontal = true;

            SelectTab(0);
            RefreshControlsFromDraft(canEditServer);

            if (!_syncSubscribed)
            {
                ModNetworkHandler.OnClientSettingsSynced += HandleServerSettingsSynced;
                _syncSubscribed = true;
            }
        }

        public static void Close()
        {
            if (_syncSubscribed)
            {
                ModNetworkHandler.OnClientSettingsSynced -= HandleServerSettingsSynced;
                _syncSubscribed = false;
            }

            if (_activeBox != null)
            {
                if (!_activeBox.Closed)
                {
                    _activeBox.Close();
                }
                _activeBox = null;
            }

            if (_hidPauseMenu)
            {
                _hidPauseMenu = false;
                if (GUI.PauseMenuOpen && GUI.PauseMenu != null)
                {
                    GUI.PauseMenu.Visible = true;
                }
            }

            TabButtons.Clear();
            TabPages.Clear();
            SliderBindings.Clear();
            ToggleBindings.Clear();
            _policyDropdown = null;
            _policyTitleLabel = null;
            _enableAllMinigamesBtn = null;
            _disableAllMinigamesBtn = null;
        }

        private static void BuildHeader(GUILayoutGroup root, bool isMultiplayer, bool canEditServer)
        {
            int headerH = Math.Max(36, (int)MathF.Round(42f * GUI.Scale));
            var headerRow = new GUILayoutGroup(
                new RectTransform(new Vector2(1.0f, 0.0f), root.RectTransform)
                {
                    MinSize = new Point(0, headerH),
                    MaxSize = new Point(int.MaxValue, headerH)
                },
                isHorizontal: true,
                childAnchor: Anchor.CenterLeft)
            {
                Stretch = true,
                AbsoluteSpacing = Math.Max(8, (int)MathF.Round(10f * GUI.Scale))
            };

            var titleColumn = new GUILayoutGroup(
                new RectTransform(new Vector2(0.74f, 1.0f), headerRow.RectTransform),
                isHorizontal: false)
            {
                Stretch = true,
                AbsoluteSpacing = 1
            };

            new GUITextBlock(
                new RectTransform(new Vector2(1.0f, 0.62f), titleColumn.RectTransform),
                T("rte.menu.title", "REPAIR TASKS EVOLVED"),
                textColor: HeaderTitleColor,
                font: GUIStyle.LargeFont ?? GUIStyle.SubHeadingFont,
                textAlignment: Alignment.CenterLeft)
            {
                ForceUpperCase = ForceUpperCase.Yes,
                AutoScaleHorizontal = true,
                CanBeFocused = false
            };

            string bannerText;
            Color bannerColor;
            if (!isMultiplayer)
            {
                bannerText = T("rte.menu.banner.sp", "Singleplayer: changes are saved locally to ModSettings.xml.");
                bannerColor = VanillaUiTheme.TextDim;
            }
            else if (canEditServer)
            {
                bannerText = T("rte.menu.banner.mp_admin", "Multiplayer (Admin): gameplay changes sync live to all players.");
                bannerColor = VanillaUiTheme.NominalGreen;
            }
            else
            {
                bannerText = T("rte.menu.banner.mp_readonly", "Only server admins can change gameplay rules. Overlay scale is local.");
                bannerColor = VanillaUiTheme.AmberAlert;
            }

            new GUITextBlock(
                new RectTransform(new Vector2(1.0f, 0.38f), titleColumn.RectTransform),
                bannerText,
                textColor: bannerColor,
                font: GUIStyle.SmallFont,
                textAlignment: Alignment.CenterLeft)
            {
                AutoScaleHorizontal = true,
                CanBeFocused = false
            };

            var resetHolder = new GUIFrame(
                new RectTransform(new Vector2(0.26f, 1.0f), headerRow.RectTransform),
                style: null)
            {
                Color = Color.Transparent,
                CanBeFocused = false
            };

            int resetH = Math.Max(24, (int)MathF.Round(26f * GUI.Scale));
            var resetBtn = new GUIButton(
                new RectTransform(new Vector2(1.0f, 0.0f), resetHolder.RectTransform, Anchor.CenterRight)
                {
                    MinSize = new Point(0, resetH),
                    MaxSize = new Point(int.MaxValue, resetH)
                },
                T("rte.menu.btn.reset", "Reset Defaults"),
                style: "GUIButtonSmall")
            {
                ToolTip = T("rte.menu.btn.reset_tip", "Restore default values (only local scale if non-admin)."),
                OnClicked = (_, __) =>
                {
                    ResetDraftToDefaults(canEditServer);
                    RefreshControlsFromDraft(canEditServer);
                    SoundPlayer.PlayUISound(GUISoundType.UISwitch);
                    return true;
                }
            };
            resetBtn.TextBlock.AutoScaleHorizontal = true;
            resetBtn.TextBlock.Padding = new Vector4(8f, 0f, 8f, 0f);
        }

        private static GUIComponent CreateTwoColumnPage(GUIFrame darkPanel, out GUILayoutGroup leftCol, out GUILayoutGroup rightCol)
        {
            var page = new GUILayoutGroup(
                new RectTransform(new Vector2(0.94f, 0.92f), darkPanel.RectTransform, Anchor.Center),
                isHorizontal: true,
                childAnchor: Anchor.TopLeft)
            {
                Stretch = true,
                AbsoluteSpacing = Math.Max(14, (int)MathF.Round(18f * GUI.Scale)),
                Visible = false
            };

            int colSpacing = Math.Max(8, (int)MathF.Round(10f * GUI.Scale));
            leftCol = new GUILayoutGroup(
                new RectTransform(new Vector2(0.49f, 1.0f), page.RectTransform),
                isHorizontal: false)
            {
                Stretch = false,
                AbsoluteSpacing = colSpacing
            };

            new GUIFrame(
                new RectTransform(new Vector2(0.0f, 0.96f), page.RectTransform, Anchor.Center)
                {
                    MinSize = new Point(2, 0),
                    MaxSize = new Point(2, int.MaxValue)
                },
                style: "VerticalLine")
            {
                CanBeFocused = false
            };

            rightCol = new GUILayoutGroup(
                new RectTransform(new Vector2(0.49f, 1.0f), page.RectTransform),
                isHorizontal: false)
            {
                Stretch = false,
                AbsoluteSpacing = colSpacing
            };

            TabPages.Add(page);
            return page;
        }

        // ABA 1: Jogabilidade, Dificuldade, Física, Bypass e Penalidades.
        private static void BuildGameplayTab(GUIFrame darkPanel, bool canEditServer)
        {
            CreateTwoColumnPage(darkPanel, out GUILayoutGroup leftCol, out GUILayoutGroup rightCol);

            AddSectionHeader(leftCol, T("rte.menu.sec.balance", "Difficulty & Submarine Physics"));
            AddSliderControl(
                leftCol,
                label: T("rte.menu.opt.global_diff", "Global Minigame Difficulty"),
                tooltip: T("rte.menu.tip.global_diff", "Scales tolerances, speed, and puzzle complexity across all minigames."),
                min: ModSettings.MinGlobalDifficultyMultiplier,
                max: ModSettings.MaxGlobalDifficultyMultiplier,
                step: 0.05f,
                getter: s => s.GlobalDifficultyMultiplier,
                setter: (s, v) => s.GlobalDifficultyMultiplier = MathF.Round(v * 20f) / 20f,
                formatter: v => string.Format(CultureInfo.InvariantCulture, "{0:0.00}x", v),
                isClientLocal: false,
                canEditServer: canEditServer);

            AddSliderControl(
                leftCol,
                label: T("rte.menu.opt.skill_relief", "Skill Relief Factor"),
                tooltip: T("rte.menu.tip.skill_relief", "How much high character skill softens minigame difficulty."),
                min: ModSettings.MinSkillReliefMultiplier,
                max: ModSettings.MaxSkillReliefMultiplier,
                step: 0.05f,
                getter: s => s.SkillReliefMultiplier,
                setter: (s, v) => s.SkillReliefMultiplier = MathF.Round(v * 20f) / 20f,
                formatter: v => string.Format(CultureInfo.InvariantCulture, "{0:0.00}x", v),
                isClientLocal: false,
                canEditServer: canEditServer);

            AddSliderControl(
                leftCol,
                label: T("rte.menu.opt.sub_motion", "Submarine Motion & Impact Shake"),
                tooltip: T("rte.menu.tip.sub_motion", "Strength of cursor sway and jolts caused by submarine acceleration and hull impacts. Set to 0.0x to disable."),
                min: ModSettings.MinSubmarineMotionMultiplier,
                max: ModSettings.MaxSubmarineMotionMultiplier,
                step: 0.10f,
                getter: s => s.SubmarineMotionMultiplier,
                setter: (s, v) => s.SubmarineMotionMultiplier = MathF.Round(v * 10f) / 10f,
                formatter: v => string.Format(CultureInfo.InvariantCulture, "{0:0.0}x", v),
                isClientLocal: false,
                canEditServer: canEditServer);

            AddSubtleDivider(leftCol);

            AddSectionHeader(leftCol, T("rte.menu.sec.progression", "Progression"));
            AddSliderControl(
                leftCol,
                label: T("rte.menu.opt.skill_gain", "Repair Skill Gain Multiplier"),
                tooltip: T("rte.menu.tip.skill_gain", "Multiplies mechanical/electrical skill XP earned when completing a repair minigame."),
                min: ModSettings.MinRepairSkillGainMultiplier,
                max: ModSettings.MaxRepairSkillGainMultiplier,
                step: 0.10f,
                getter: s => s.RepairSkillGainMultiplier,
                setter: (s, v) => s.RepairSkillGainMultiplier = MathF.Round(v * 10f) / 10f,
                formatter: v => string.Format(CultureInfo.InvariantCulture, "{0:0.0}x", v),
                isClientLocal: false,
                canEditServer: canEditServer);

            AddSectionHeader(rightCol, T("rte.menu.sec.bypass", "High-Skill Bypass"));
            AddToggleControl(
                rightCol,
                label: T("rte.menu.opt.enable_bypass", "Enable High-Skill Vanilla Bypass"),
                tooltip: T("rte.menu.tip.enable_bypass", "Allows skilled crew to skip minigames and use vanilla repair when item condition and skill surplus meet the thresholds below."),
                getter: s => s.EnableHighSkillBypass,
                setter: (s, v) => s.EnableHighSkillBypass = v,
                isClientLocal: false,
                canEditServer: canEditServer);

            AddSliderControl(
                rightCol,
                label: T("rte.menu.opt.bypass_cond", "Bypass Min. Condition"),
                tooltip: T("rte.menu.tip.bypass_cond", "Minimum item condition required to bypass the minigame."),
                min: ModSettings.MinBypassConditionFraction,
                max: ModSettings.MaxBypassConditionFraction,
                step: 0.05f,
                getter: s => s.BypassMinConditionFraction,
                setter: (s, v) => s.BypassMinConditionFraction = MathF.Round(v * 20f) / 20f,
                formatter: v => string.Format(CultureInfo.InvariantCulture, "{0:0}%", v * 100f),
                isClientLocal: false,
                canEditServer: canEditServer,
                enabledPredicate: s => s.EnableHighSkillBypass);

            AddSliderControl(
                rightCol,
                label: T("rte.menu.opt.bypass_skill", "Bypass Skill Surplus"),
                tooltip: T("rte.menu.tip.bypass_skill", "Skill points above the device requirement needed to trigger high-skill bypass."),
                min: ModSettings.MinBypassSkillSurplus,
                max: ModSettings.MaxBypassSkillSurplus,
                step: 5f,
                getter: s => s.BypassMinSkillSurplus,
                setter: (s, v) => s.BypassMinSkillSurplus = MathF.Round(v / 5f) * 5f,
                formatter: v => string.Format(CultureInfo.InvariantCulture, "+{0:0}", v),
                isClientLocal: false,
                canEditServer: canEditServer,
                enabledPredicate: s => s.EnableHighSkillBypass);

            AddSubtleDivider(rightCol);

            AddSectionHeader(rightCol, T("rte.menu.sec.penalties", "Failure Consequences"));
            AddToggleControl(
                rightCol,
                label: T("rte.menu.opt.elec_shock", "Electrical Shock on Failure"),
                tooltip: T("rte.menu.tip.elec_shock", "Applies vanilla electrical shock when failing a minigame on an energized electrical device."),
                getter: s => s.EnableElectricalShockOnFailure,
                setter: (s, v) => s.EnableElectricalShockOnFailure = v,
                isClientLocal: false,
                canEditServer: canEditServer);

            AddSliderControl(
                rightCol,
                label: T("rte.menu.opt.fail_penalty", "Failure Penalty Multiplier"),
                tooltip: T("rte.menu.tip.fail_penalty", "Number of times vanilla OnFailure effects apply when a repair minigame fails (0 = no physical penalty)."),
                min: ModSettings.MinFailurePenaltyMultiplier,
                max: ModSettings.MaxFailurePenaltyMultiplier,
                step: 1f,
                getter: s => s.FailurePenaltyMultiplier,
                setter: (s, v) => s.FailurePenaltyMultiplier = Math.Clamp((int)MathF.Round(v), ModSettings.MinFailurePenaltyMultiplier, ModSettings.MaxFailurePenaltyMultiplier),
                formatter: v => string.Format(CultureInfo.InvariantCulture, "{0:0}x", MathF.Round(v)),
                isClientLocal: false,
                canEditServer: canEditServer);
        }

        // ABA 2: Habilitar / Desabilitar minigames específicos agrupados por equipamento.
        private static void BuildMinigamesTab(GUIFrame darkPanel, bool canEditServer)
        {
            var page = new GUILayoutGroup(
                new RectTransform(new Vector2(0.94f, 0.92f), darkPanel.RectTransform, Anchor.Center),
                isHorizontal: false)
            {
                Stretch = true,
                AbsoluteSpacing = Math.Max(6, (int)MathF.Round(8f * GUI.Scale)),
                Visible = false
            };

            // Barra superior da aba: nota explicativa + Ativar Todos / Desativar Todos.
            int toolbarH = Math.Max(24, (int)MathF.Round(26f * GUI.Scale));
            var toolbar = new GUILayoutGroup(
                new RectTransform(new Vector2(1.0f, 0.0f), page.RectTransform)
                {
                    MinSize = new Point(0, toolbarH),
                    MaxSize = new Point(int.MaxValue, toolbarH)
                },
                isHorizontal: true,
                childAnchor: Anchor.CenterLeft)
            {
                Stretch = true,
                AbsoluteSpacing = Math.Max(6, (int)MathF.Round(8f * GUI.Scale))
            };

            new GUITextBlock(
                new RectTransform(new Vector2(0.62f, 1.0f), toolbar.RectTransform),
                T("rte.menu.mg.hint", "Disabling all minigames for a device restores vanilla repair for that device."),
                textColor: VanillaUiTheme.TextDim,
                font: GUIStyle.SmallFont,
                textAlignment: Alignment.CenterLeft)
            {
                AutoScaleHorizontal = true,
                CanBeFocused = false
            };

            _enableAllMinigamesBtn = new GUIButton(
                new RectTransform(new Vector2(0.19f, 1.0f), toolbar.RectTransform),
                T("rte.menu.mg.enable_all", "Enable All"),
                style: "GUIButtonSmall")
            {
                Enabled = canEditServer,
                OnClicked = (_, __) =>
                {
                    _draft.DisabledMinigamesMask = 0UL;
                    RefreshControlsFromDraft(CanEditServerSettings);
                    SoundPlayer.PlayUISound(GUISoundType.UISwitch);
                    return true;
                }
            };
            _enableAllMinigamesBtn.TextBlock.AutoScaleHorizontal = true;

            _disableAllMinigamesBtn = new GUIButton(
                new RectTransform(new Vector2(0.19f, 1.0f), toolbar.RectTransform),
                T("rte.menu.mg.disable_all", "Disable All"),
                style: "GUIButtonSmall")
            {
                Enabled = canEditServer,
                OnClicked = (_, __) =>
                {
                    IReadOnlyList<MinigameDescriptor> all = MinigameCatalog.AllDescriptors;
                    for (int i = 0; i < all.Count; i++)
                    {
                        _draft.SetMinigameEnabled(all[i].Id, false);
                    }
                    RefreshControlsFromDraft(CanEditServerSettings);
                    SoundPlayer.PlayUISound(GUISoundType.UISwitch);
                    return true;
                }
            };
            _disableAllMinigamesBtn.TextBlock.AutoScaleHorizontal = true;

            // Linha horizontal fina separando a toolbar da grade de minigames.
            new GUIFrame(
                new RectTransform(new Vector2(1.0f, 0.0f), page.RectTransform)
                {
                    MinSize = new Point(0, 2),
                    MaxSize = new Point(int.MaxValue, 2)
                },
                style: "HorizontalLine")
            {
                Color = new Color(180, 195, 188, 95),
                CanBeFocused = false
            };

            // Duas colunas equilibradas (8 minigames à esquerda, 8 à direita) com scroll automático se necessário.
            var columns = new GUILayoutGroup(
                new RectTransform(new Vector2(1.0f, 0.88f), page.RectTransform),
                isHorizontal: true,
                childAnchor: Anchor.TopLeft)
            {
                Stretch = true,
                AbsoluteSpacing = Math.Max(14, (int)MathF.Round(18f * GUI.Scale))
            };

            GUIListBox leftList = CreateMinigameColumnList(columns);
            PopulateMinigameColumn(leftList, LeftMinigameCategories, canEditServer);

            new GUIFrame(
                new RectTransform(new Vector2(0.0f, 0.96f), columns.RectTransform, Anchor.Center)
                {
                    MinSize = new Point(2, 0),
                    MaxSize = new Point(2, int.MaxValue)
                },
                style: "VerticalLine")
            {
                CanBeFocused = false
            };

            GUIListBox rightList = CreateMinigameColumnList(columns);
            PopulateMinigameColumn(rightList, RightMinigameCategories, canEditServer);

            TabPages.Add(page);
        }

        private static GUIListBox CreateMinigameColumnList(GUILayoutGroup parent)
        {
            return new GUIListBox(new RectTransform(new Vector2(0.49f, 1.0f), parent.RectTransform), style: null)
            {
                Spacing = Math.Max(3, (int)MathF.Round(4f * GUI.Scale)),
                AutoHideScrollBar = true,
                KeepSpaceForScrollBar = false
            };
        }

        private static void PopulateMinigameColumn(GUIListBox list, EquipmentCategory[] categories, bool canEditServer)
        {
            int headerH = Math.Max(18, (int)MathF.Round(20f * GUI.Scale));
            int itemH = Math.Max(22, (int)MathF.Round(24f * GUI.Scale));

            for (int c = 0; c < categories.Length; c++)
            {
                EquipmentCategory cat = categories[c];
                IReadOnlyList<MinigameDescriptor> descriptors = MinigameCatalog.GetForCategory(cat);
                if (descriptors.Count == 0) continue;

                if (c > 0)
                {
                    new GUIFrame(
                        new RectTransform(new Vector2(1.0f, 0.0f), list.Content.RectTransform)
                        {
                            MinSize = new Point(0, Math.Max(4, (int)MathF.Round(5f * GUI.Scale))),
                            MaxSize = new Point(int.MaxValue, Math.Max(4, (int)MathF.Round(5f * GUI.Scale)))
                        },
                        style: null)
                    {
                        Color = Color.Transparent,
                        CanBeFocused = false
                    };
                }

                new GUITextBlock(
                    new RectTransform(new Vector2(1.0f, 0.0f), list.Content.RectTransform)
                    {
                        MinSize = new Point(0, headerH),
                        MaxSize = new Point(int.MaxValue, headerH)
                    },
                    GetCategoryLabel(cat),
                    textColor: SectionHeaderColor,
                    font: GUIStyle.SmallFont,
                    textAlignment: Alignment.BottomLeft)
                {
                    ForceUpperCase = ForceUpperCase.Yes,
                    AutoScaleHorizontal = true,
                    CanBeFocused = false
                };

                for (int i = 0; i < descriptors.Count; i++)
                {
                    MinigameDescriptor desc = descriptors[i];
                    MinigameId mgId = desc.Id;
                    string label = T(desc.TitleLocalizationKey, desc.Id.ToString());

                    var tickBox = new GUITickBox(
                        new RectTransform(new Vector2(1.0f, 0.0f), list.Content.RectTransform)
                        {
                            MinSize = new Point(0, itemH),
                            MaxSize = new Point(int.MaxValue, itemH)
                        },
                        label,
                        font: GUIStyle.SmallFont)
                    {
                        Enabled = canEditServer
                    };
                    tickBox.TextBlock.AutoScaleHorizontal = true;

                    ToggleBindings.Add(new ToggleBinding(
                        tickBox,
                        s => s.IsMinigameEnabled(mgId),
                        (s, v) => s.SetMinigameEnabled(mgId, v),
                        isClientLocal: false));

                    tickBox.OnSelected = box =>
                    {
                        if (_suppressEvents) return true;
                        _draft.SetMinigameEnabled(mgId, box.Selected);
                        return true;
                    };
                }
            }
        }

        // ABA 3: Interface, Gráficos e Miscelâneas (Multiplayer, Sessão e Anti-Cheat).
        private static void BuildInterfaceMiscTab(GUIFrame darkPanel, bool canEditServer)
        {
            CreateTwoColumnPage(darkPanel, out GUILayoutGroup leftCol, out GUILayoutGroup rightCol);

            AddSectionHeader(leftCol, T("rte.menu.sec.client", "Interface & Graphics (Local)"));
            AddSliderControl(
                leftCol,
                label: T("rte.menu.opt.overlay_scale", "Minigame Overlay Scale [LOCAL]"),
                tooltip: T("rte.menu.tip.overlay_scale", "Adjusts the size of minigame windows on your screen without affecting other players."),
                min: ModSettings.MinOverlayScaleMultiplier,
                max: ModSettings.MaxOverlayScaleMultiplier,
                step: 0.05f,
                getter: s => s.OverlayScaleMultiplier,
                setter: (s, v) => s.OverlayScaleMultiplier = MathF.Round(v * 20f) / 20f,
                formatter: v => string.Format(CultureInfo.InvariantCulture, "{0:0.00}x", v),
                isClientLocal: true,
                canEditServer: canEditServer);

            new GUITextBlock(
                new RectTransform(new Vector2(1.0f, 0.0f), leftCol.RectTransform)
                {
                    MinSize = new Point(0, Math.Max(34, (int)MathF.Round(38f * GUI.Scale)))
                },
                T("rte.menu.ui.local_note", "Local visual preferences apply only to your screen and work even on multiplayer servers where you are not an admin."),
                textColor: VanillaUiTheme.TextDim,
                font: GUIStyle.SmallFont,
                textAlignment: Alignment.TopLeft,
                wrap: true)
            {
                CanBeFocused = false
            };

            AddSectionHeader(rightCol, T("rte.menu.sec.mp_policy", "Unmodded Clients"));
            AddPolicyControl(rightCol, canEditServer);

            AddSliderControl(
                rightCol,
                label: T("rte.menu.opt.handshake_timeout", "Client Handshake Timeout"),
                tooltip: T("rte.menu.tip.handshake_timeout", "Seconds to wait for a joining client to confirm Repair Tasks Evolved before enforcing Unmodded Policy."),
                min: ModSettings.MinHandshakeTimeoutSeconds,
                max: ModSettings.MaxHandshakeTimeoutSeconds,
                step: 1f,
                getter: s => s.HandshakeTimeoutSeconds,
                setter: (s, v) => s.HandshakeTimeoutSeconds = MathF.Round(v),
                formatter: v => string.Format(CultureInfo.InvariantCulture, "{0:0}s", MathF.Round(v)),
                isClientLocal: false,
                canEditServer: canEditServer);

            AddSubtleDivider(rightCol);

            AddSectionHeader(rightCol, T("rte.menu.sec.session", "Session & Anti-Cheat"));
            AddSliderControl(
                rightCol,
                label: T("rte.menu.opt.session_timeout", "Max Repair Session Duration"),
                tooltip: T("rte.menu.tip.session_timeout", "Maximum seconds an open repair minigame locks an item before auto-cancelling."),
                min: ModSettings.MinSessionTimeoutSeconds,
                max: ModSettings.MaxSessionTimeoutSeconds,
                step: 15f,
                getter: s => s.SessionTimeoutSeconds,
                setter: (s, v) => s.SessionTimeoutSeconds = MathF.Round(v / 15f) * 15f,
                formatter: v => string.Format(CultureInfo.InvariantCulture, "{0:0}s", MathF.Round(v)),
                isClientLocal: false,
                canEditServer: canEditServer);

            AddSliderControl(
                rightCol,
                label: T("rte.menu.opt.min_completion", "Minimum Completion Time Guard"),
                tooltip: T("rte.menu.tip.min_completion", "Anti-cheat multiplier for minimum plausible completion time (0.0x disables speed check)."),
                min: ModSettings.MinCompletionTimeMultiplierFloor,
                max: ModSettings.MaxCompletionTimeMultiplierCeiling,
                step: 0.10f,
                getter: s => s.MinCompletionTimeMultiplier,
                setter: (s, v) => s.MinCompletionTimeMultiplier = MathF.Round(v * 10f) / 10f,
                formatter: v => string.Format(CultureInfo.InvariantCulture, "{0:0.0}x", v),
                isClientLocal: false,
                canEditServer: canEditServer);
        }

        private static string GetCategoryLabel(EquipmentCategory category)
        {
            return category switch
            {
                EquipmentCategory.NuclearReactor => T("rte.menu.cat.reactor", "Nuclear Reactor"),
                EquipmentCategory.OxygenGenerator => T("rte.menu.cat.o2", "Oxygen Generator"),
                EquipmentCategory.Engine => T("rte.menu.cat.engine", "Engine"),
                EquipmentCategory.LargePump => T("rte.menu.cat.large_pump", "Ballast / Large Pump"),
                EquipmentCategory.SmallPump => T("rte.menu.cat.small_pump", "Small Pump"),
                EquipmentCategory.NavigationTerminal => T("rte.menu.cat.nav", "Navigation Terminal"),
                EquipmentCategory.StatusMonitor => T("rte.menu.cat.monitor", "Status Monitor"),
                EquipmentCategory.PowerDistributor => T("rte.menu.cat.distributor", "Junction Box / Power"),
                EquipmentCategory.Battery => T("rte.menu.cat.battery", "Battery / Supercapacitor"),
                EquipmentCategory.Door => T("rte.menu.cat.door", "Doors & Hatches"),
                EquipmentCategory.SecureCabinet => T("rte.menu.cat.cabinet", "Secure Cabinets"),
                EquipmentCategory.TurretLoader => T("rte.menu.cat.turret_loader", "Turret Loaders"),
                EquipmentCategory.Turret => T("rte.menu.cat.turret", "Exterior Turrets"),
                _ => category.ToString()
            };
        }

        private static void AddTabButton(GUILayoutGroup tabBar, int index, string label)
        {
            var btn = new GUIButton(
                new RectTransform(new Vector2(0.33f, 1.0f), tabBar.RectTransform),
                label,
                style: "GUITabButton")
            {
                ForceUpperCase = ForceUpperCase.Yes,
                OnClicked = (_, __) =>
                {
                    SelectTab(index);
                    return true;
                }
            };
            btn.TextBlock.AutoScaleHorizontal = true;
            TabButtons.Add(btn);
        }

        private static void SelectTab(int index)
        {
            _activeTabIndex = Math.Clamp(index, 0, Math.Max(0, TabPages.Count - 1));
            for (int i = 0; i < TabPages.Count; i++)
            {
                TabPages[i].Visible = i == _activeTabIndex;
            }
            for (int i = 0; i < TabButtons.Count; i++)
            {
                TabButtons[i].Selected = i == _activeTabIndex;
            }
        }

        private static void AddSectionHeader(GUILayoutGroup column, string title)
        {
            int h = Math.Max(18, (int)MathF.Round(20f * GUI.Scale));
            new GUITextBlock(
                new RectTransform(new Vector2(1.0f, 0.0f), column.RectTransform)
                {
                    MinSize = new Point(0, h),
                    MaxSize = new Point(int.MaxValue, h)
                },
                title,
                textColor: SectionHeaderColor,
                font: GUIStyle.SmallFont,
                textAlignment: Alignment.BottomLeft)
            {
                ForceUpperCase = ForceUpperCase.Yes,
                AutoScaleHorizontal = true,
                CanBeFocused = false
            };
        }

        private static void AddSubtleDivider(GUILayoutGroup column)
        {
            new GUIFrame(
                new RectTransform(new Vector2(1.0f, 0.0f), column.RectTransform)
                {
                    MinSize = new Point(0, 2),
                    MaxSize = new Point(int.MaxValue, 2)
                },
                style: "HorizontalLine")
            {
                Color = new Color(180, 195, 188, 95),
                CanBeFocused = false
            };
        }

        private static void AddSliderControl(
            GUILayoutGroup column,
            string label,
            string tooltip,
            float min,
            float max,
            float step,
            Func<ModSettings, float> getter,
            Action<ModSettings, float> setter,
            Func<float, string> formatter,
            bool isClientLocal,
            bool canEditServer,
            Func<ModSettings, bool>? enabledPredicate = null)
        {
            int labelH = Math.Max(17, (int)MathF.Round(19f * GUI.Scale));
            int sliderRowH = Math.Max(20, (int)MathF.Round(23f * GUI.Scale));
            int blockH = labelH + sliderRowH + 3;

            var block = new GUILayoutGroup(
                new RectTransform(new Vector2(1.0f, 0.0f), column.RectTransform)
                {
                    MinSize = new Point(0, blockH),
                    MaxSize = new Point(int.MaxValue, blockH)
                },
                isHorizontal: false)
            {
                Stretch = false,
                AbsoluteSpacing = 2
            };

            var titleLabel = new GUITextBlock(
                new RectTransform(new Vector2(1.0f, 0.0f), block.RectTransform)
                {
                    MinSize = new Point(0, labelH),
                    MaxSize = new Point(int.MaxValue, labelH)
                },
                label,
                textColor: ControlLabelColor,
                font: GUIStyle.Font ?? GUIStyle.SubHeadingFont,
                textAlignment: Alignment.BottomLeft)
            {
                ForceUpperCase = ForceUpperCase.Yes,
                AutoScaleHorizontal = true,
                ToolTip = tooltip
            };

            var sliderRow = new GUILayoutGroup(
                new RectTransform(new Vector2(1.0f, 0.0f), block.RectTransform)
                {
                    MinSize = new Point(0, sliderRowH),
                    MaxSize = new Point(int.MaxValue, sliderRowH)
                },
                isHorizontal: true,
                childAnchor: Anchor.CenterLeft)
            {
                Stretch = true,
                RelativeSpacing = 0.03f
            };

            var slider = new GUIScrollBar(
                new RectTransform(new Vector2(0.80f, 0.82f), sliderRow.RectTransform, Anchor.Center),
                barSize: 0.10f,
                style: "GUISlider",
                isHorizontal: true)
            {
                Range = new Vector2(min, max),
                StepValue = step,
                ToolTip = tooltip
            };

            var valueLabel = new GUITextBlock(
                new RectTransform(new Vector2(0.17f, 1.0f), sliderRow.RectTransform),
                string.Empty,
                textColor: ControlValueColor,
                font: GUIStyle.SmallFont,
                textAlignment: Alignment.CenterRight)
            {
                AutoScaleHorizontal = true,
                ToolTip = tooltip
            };

            var binding = new SliderBinding(titleLabel, slider, valueLabel, getter, setter, formatter, isClientLocal, enabledPredicate);
            SliderBindings.Add(binding);

            slider.OnMoved = (bar, _) =>
            {
                if (_suppressEvents) return true;
                float val = bar.BarScrollValue;
                setter(_draft, val);
                _draft.ClampAll();
                float clamped = getter(_draft);
                valueLabel.Text = formatter(clamped);
                return true;
            };

            slider.Enabled = isClientLocal || canEditServer;
        }

        private static void AddToggleControl(
            GUILayoutGroup column,
            string label,
            string tooltip,
            Func<ModSettings, bool> getter,
            Action<ModSettings, bool> setter,
            bool isClientLocal,
            bool canEditServer)
        {
            int h = Math.Max(24, (int)MathF.Round(26f * GUI.Scale));
            var tickBox = new GUITickBox(
                new RectTransform(new Vector2(1.0f, 0.0f), column.RectTransform)
                {
                    MinSize = new Point(0, h),
                    MaxSize = new Point(int.MaxValue, h)
                },
                label,
                font: GUIStyle.SmallFont)
            {
                ToolTip = tooltip,
                Enabled = isClientLocal || canEditServer
            };
            tickBox.TextBlock.AutoScaleHorizontal = true;

            var binding = new ToggleBinding(tickBox, getter, setter, isClientLocal);
            ToggleBindings.Add(binding);

            tickBox.OnSelected = box =>
            {
                if (_suppressEvents) return true;
                setter(_draft, box.Selected);
                RefreshControlsFromDraft(CanEditServerSettings);
                return true;
            };
        }

        private static void AddPolicyControl(GUILayoutGroup column, bool canEditServer)
        {
            string tooltip = T("rte.menu.tip.unmodded_policy", "What happens when a player without Repair Tasks Evolved connects or tries to repair.");
            int labelH = Math.Max(17, (int)MathF.Round(19f * GUI.Scale));
            int dropH = Math.Max(28, (int)MathF.Round(30f * GUI.Scale));
            int blockH = labelH + dropH + 5;

            var block = new GUILayoutGroup(
                new RectTransform(new Vector2(1.0f, 0.0f), column.RectTransform)
                {
                    MinSize = new Point(0, blockH),
                    MaxSize = new Point(int.MaxValue, blockH)
                },
                isHorizontal: false)
            {
                Stretch = false,
                AbsoluteSpacing = 3
            };

            _policyTitleLabel = new GUITextBlock(
                new RectTransform(new Vector2(1.0f, 0.0f), block.RectTransform)
                {
                    MinSize = new Point(0, labelH),
                    MaxSize = new Point(int.MaxValue, labelH)
                },
                T("rte.menu.opt.unmodded_policy", "Unmodded Client Policy"),
                textColor: ControlLabelColor,
                font: GUIStyle.Font ?? GUIStyle.SubHeadingFont,
                textAlignment: Alignment.BottomLeft)
            {
                ForceUpperCase = ForceUpperCase.Yes,
                AutoScaleHorizontal = true,
                ToolTip = tooltip
            };

            var dropdown = new GUIDropDown(
                new RectTransform(new Vector2(1.0f, 0.0f), block.RectTransform)
                {
                    MinSize = new Point(0, dropH),
                    MaxSize = new Point(int.MaxValue, dropH)
                })
            {
                Enabled = canEditServer,
                ToolTip = tooltip
            };
            dropdown.Button.TextBlock.AutoScaleHorizontal = true;

            dropdown.AddItem(T("rte.lobby.policy_allow", "Allow Vanilla Repair"), UnmoddedClientPolicy.AllowVanilla);
            dropdown.AddItem(T("rte.lobby.policy_block", "Block Repair"), UnmoddedClientPolicy.BlockRepair);
            dropdown.AddItem(T("rte.lobby.policy_kick", "Kick Unmodded Client"), UnmoddedClientPolicy.KickClient);

            dropdown.OnSelected = (_, userData) =>
            {
                if (_suppressEvents) return true;
                if (userData is UnmoddedClientPolicy chosen)
                {
                    _draft.UnmoddedPolicy = chosen;
                    return true;
                }
                return false;
            };

            _policyDropdown = dropdown;
        }

        private static void HandleServerSettingsSynced()
        {
            if (!IsOpen)
            {
                Close();
                return;
            }

            float localScale = _draft.OverlayScaleMultiplier;
            _draft.CopyFrom(ModSettings.Current);
            _draft.OverlayScaleMultiplier = localScale;
            RefreshControlsFromDraft(CanEditServerSettings);
        }

        private static void ResetDraftToDefaults(bool canEditServer)
        {
            if (canEditServer)
            {
                _draft.ResetToDefaults();
            }
            else
            {
                _draft.OverlayScaleMultiplier = ModSettings.DefaultOverlayScaleMultiplier;
            }
            _draft.ClampAll();
        }

        private static void ApplyAndSave(bool canEditServer)
        {
            _draft.ClampAll();
            ModSettings.Current.OverlayScaleMultiplier = _draft.OverlayScaleMultiplier;

            if (!canEditServer)
            {
                ModSettings.Save();
                return;
            }

            ModNetworkHandler? network = PluginEntry.Instance?.Network;
            if (network != null)
            {
                network.SendUpdateSettings(_draft);
                if (!GameMain.IsSingleplayer && GameMain.Client != null)
                {
                    ModSettings.Save();
                }
            }
            else
            {
                ModSettings.Current.CopyFrom(_draft);
                ModSettings.Save();
            }
        }

        private static void RefreshControlsFromDraft(bool canEditServer)
        {
            _suppressEvents = true;
            try
            {
                for (int i = 0; i < ToggleBindings.Count; i++)
                {
                    ToggleBinding tb = ToggleBindings[i];
                    tb.TickBox.Selected = tb.Getter(_draft);
                    tb.TickBox.Enabled = tb.IsClientLocal || canEditServer;
                }

                for (int i = 0; i < SliderBindings.Count; i++)
                {
                    SliderBinding sb = SliderBindings[i];
                    float val = sb.Getter(_draft);
                    sb.Slider.BarScrollValue = val;
                    sb.ValueLabel.Text = sb.Formatter(val);

                    bool allowed = sb.IsClientLocal || canEditServer;
                    bool predicateOk = sb.EnabledPredicate == null || sb.EnabledPredicate(_draft);
                    bool enabled = allowed && predicateOk;
                    sb.Slider.Enabled = enabled;
                    sb.TitleLabel.TextColor = enabled ? ControlLabelColor : DisabledLabelColor;
                    sb.ValueLabel.TextColor = enabled ? ControlValueColor : DisabledLabelColor;
                }

                if (_policyDropdown != null)
                {
                    _policyDropdown.SelectItem(_draft.UnmoddedPolicy);
                    _policyDropdown.Enabled = canEditServer;
                }
                if (_policyTitleLabel != null)
                {
                    _policyTitleLabel.TextColor = canEditServer ? ControlLabelColor : DisabledLabelColor;
                }
                if (_enableAllMinigamesBtn != null)
                {
                    _enableAllMinigamesBtn.Enabled = canEditServer;
                }
                if (_disableAllMinigamesBtn != null)
                {
                    _disableAllMinigamesBtn.Enabled = canEditServer;
                }
            }
            finally
            {
                _suppressEvents = false;
            }
        }

        private static string T(string key, string fallback) => CrewNoteResolver.GetLocalized(key, fallback);
    }

    /// <summary>
    /// Injeta o botão "Repair Tasks Evolved" no menu de pausa nativo (ESC) seguindo o estilo vanilla
    /// e consome ESC para fechar o menu de configurações restaurando o menu de pausa (igual ao vanilla).
    /// </summary>
    [HarmonyPatch(typeof(GUI), nameof(GUI.TogglePauseMenu), new Type[0])]
    internal static class PauseMenuSettingsPatch
    {
        private const string PauseButtonTag = "rte.pause.settings_button";

        [HarmonyPrefix]
        private static bool Prefix()
        {
            if (ModSettingsMenu.IsOpen)
            {
                ModSettingsMenu.Close();
                return false;
            }
            return true;
        }

        [HarmonyPostfix]
        [HarmonyPriority(Priority.Low)]
        private static void Postfix()
        {
            if (!GUI.PauseMenuOpen || GUI.PauseMenu == null) return;

            try
            {
                // GUI.PauseMenu contém Child[0] = GUIBackgroundBlocker e Child[1] = innerFrame (com GUILayoutGroup).
                GUILayoutGroup? list = GUI.PauseMenu.GetAnyChild<GUILayoutGroup>();
                GUIFrame? innerFrame = list?.Parent as GUIFrame;
                if (innerFrame == null || list == null) return;

                foreach (GUIComponent child in list.Children)
                {
                    if (child?.UserData as string == PauseButtonTag) return;
                }

                int btnHeight = Math.Max(22, (int)MathF.Round(24f * GUI.Scale));
                int spacing = Math.Max(6, list.AbsoluteSpacing);
                int bottomBreath = Math.Max(10, (int)MathF.Round(12f * GUI.Scale));
                int extraHeight = btnHeight + spacing + bottomBreath;

                Point curMin = innerFrame.RectTransform.MinSize;
                int baseHeight = Math.Max(curMin.Y, innerFrame.Rect.Height);
                innerFrame.RectTransform.MinSize = new Point(curMin.X, baseHeight + extraHeight);

                var btn = new GUIButton(
                    new RectTransform(new Vector2(1.0f, 0.0f), list.RectTransform)
                    {
                        MinSize = new Point(0, btnHeight),
                        MaxSize = new Point(int.MaxValue, btnHeight)
                    },
                    CrewNoteResolver.GetLocalized("rte.menu.pause_btn", "Repair Tasks Evolved"),
                    style: "GUIButtonSmall")
                {
                    UserData = PauseButtonTag,
                    ForceUpperCase = ForceUpperCase.No,
                    OnClicked = (_, __) =>
                    {
                        ModSettingsMenu.Open();
                        return true;
                    }
                };
                btn.TextBlock.AutoScaleHorizontal = true;
                btn.TextBlock.Padding = new Vector4(8f, 0f, 8f, 0f);

                innerFrame.ForceLayoutRecalculation();
                list.Recalculate();
            }
            catch (Exception ex)
            {
                ModLog.Warn($"Failed to add Repair Tasks Evolved button to pause menu: {ex.Message}");
            }
        }
    }
}
#endif
