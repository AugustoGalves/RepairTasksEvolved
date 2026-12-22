#if CLIENT
using System;
using System.Collections.Generic;
using System.Reflection;
using Barotrauma;
using Barotrauma.Networking;
using HarmonyLib;
using Microsoft.Xna.Framework;
using RepairTasksEvolved.Client.UI;
using RepairTasksEvolved.Config;
using RepairTasksEvolved.Core;
using RepairTasksEvolved.Networking;

namespace RepairTasksEvolved.UI
{
    [HarmonyPatch(typeof(ServerSettings))]
    public static class ServerLobbySettingsPatch
    {
        private const string LobbyRowTag = "rte.lobby.settings_row";

        private static bool _listBoxReflectionResolved;
        private static FieldInfo? _cachedListBoxField;
        private static PropertyInfo? _cachedListBoxProp;
        private static FieldInfo? _cachedComponentField;

        private static bool _syncEventSubscribed;
        private static bool _applyingSyncedUi;
        private static WeakReference<GUIDropDown>? _activePolicyDropdown;
        private static WeakReference<GUITickBox>? _activeBypassTickBox;

        internal static void ResetStaticCaches()
        {
            if (_syncEventSubscribed)
            {
                ModNetworkHandler.OnClientSettingsSynced -= HandleClientSettingsSynced;
                _syncEventSubscribed = false;
            }

            _applyingSyncedUi = false;
            _activePolicyDropdown = null;
            _activeBypassTickBox = null;
            _listBoxReflectionResolved = false;
            _cachedListBoxField = null;
            _cachedListBoxProp = null;
            _cachedComponentField = null;
        }

        private static void HandleClientSettingsSynced()
        {
            if (_applyingSyncedUi) return;

            _applyingSyncedUi = true;
            try
            {
                if (_activePolicyDropdown != null && _activePolicyDropdown.TryGetTarget(out GUIDropDown? dropdown))
                {
                    dropdown.SelectItem(ModSettings.Current.UnmoddedPolicy);
                }

                if (_activeBypassTickBox != null && _activeBypassTickBox.TryGetTarget(out GUITickBox? tickBox))
                {
                    tickBox.Selected = ModSettings.Current.EnableHighSkillBypass;
                }
            }
            catch (Exception ex)
            {
                ModLog.Warn($"Failed to refresh lobby settings controls after sync: {ex.Message}");
            }
            finally
            {
                _applyingSyncedUi = false;
            }
        }

        [HarmonyPostfix]
        [HarmonyPatch(nameof(ServerSettings.CreateSettingsFrame))]
        public static void CreateSettingsFramePostfix(ServerSettings __instance)
        {
            if (__instance == null || GameMain.Client == null) return;

            try
            {
                GUIListBox? listBox = FindSettingsListBox(__instance);
                if (listBox?.Content?.RectTransform == null) return;

                RemoveExistingRows(listBox.Content);

                bool canManage = GameMain.Client.HasPermission(ClientPermissions.ManageSettings);

                var container = new GUIFrame(new RectTransform(new Vector2(1.0f, 0.14f), listBox.Content.RectTransform), style: "GUIFrameListBox")
                {
                    CanBeFocused = false,
                    UserData = LobbyRowTag
                };

                var layout = new GUILayoutGroup(new RectTransform(new Vector2(0.96f, 0.90f), container.RectTransform, Anchor.Center), isHorizontal: true)
                {
                    Stretch = true,
                    RelativeSpacing = 0.02f
                };

                new GUITextBlock(new RectTransform(new Vector2(0.35f, 1.0f), layout.RectTransform),
                    CrewNoteResolver.GetLocalized("rte.lobby.unmodded_label", "Repair Tasks Evolved - Unmodded Clients:"),
                    font: GUIStyle.SmallFont,
                    textAlignment: Alignment.CenterLeft)
                {
                    AutoScaleHorizontal = true
                };

                var policyDropdown = new GUIDropDown(new RectTransform(new Vector2(0.27f, 0.85f), layout.RectTransform))
                {
                    Enabled = canManage
                };
                policyDropdown.Button.TextBlock.AutoScaleHorizontal = true;
                policyDropdown.AddItem(CrewNoteResolver.GetLocalized("rte.lobby.policy_allow", "Allow Vanilla Repair"), UnmoddedClientPolicy.AllowVanilla);
                policyDropdown.AddItem(CrewNoteResolver.GetLocalized("rte.lobby.policy_block", "Block Repair"), UnmoddedClientPolicy.BlockRepair);
                policyDropdown.AddItem(CrewNoteResolver.GetLocalized("rte.lobby.policy_kick", "Kick Unmodded Client"), UnmoddedClientPolicy.KickClient);
                policyDropdown.SelectItem(ModSettings.Current.UnmoddedPolicy);

                policyDropdown.OnSelected = (selected, userData) =>
                {
                    if (_applyingSyncedUi) return true;
                    var network = PluginEntry.Instance?.Network;
                    if (!canManage || network == null) return false;

                    if (userData is UnmoddedClientPolicy chosen)
                    {
                        network.SendUpdateSettings(chosen, ModSettings.Current.EnableHighSkillBypass);
                        return true;
                    }
                    return false;
                };

                var bypassTickBox = new GUITickBox(new RectTransform(new Vector2(0.22f, 0.85f), layout.RectTransform),
                    CrewNoteResolver.GetLocalized("rte.lobby.skill_bypass", "Skill Bypass (>=40% / +30)"))
                {
                    Enabled = canManage,
                    Selected = ModSettings.Current.EnableHighSkillBypass,
                    OnSelected = (box) =>
                    {
                        if (_applyingSyncedUi) return true;
                        var network = PluginEntry.Instance?.Network;
                        if (!canManage || network == null)
                        {
                            box.Selected = ModSettings.Current.EnableHighSkillBypass;
                            return false;
                        }

                        network.SendUpdateSettings(ModSettings.Current.UnmoddedPolicy, box.Selected);
                        return true;
                    }
                };
                bypassTickBox.TextBlock.AutoScaleHorizontal = true;

                var openMenuButton = new GUIButton(
                    new RectTransform(new Vector2(0.14f, 0.85f), layout.RectTransform),
                    CrewNoteResolver.GetLocalized("rte.menu.open_btn", "RTE Menu"),
                    style: "GUIButtonSmall")
                {
                    OnClicked = (_, __) =>
                    {
                        ModSettingsMenu.Open();
                        return true;
                    }
                };
                openMenuButton.TextBlock.AutoScaleHorizontal = true;

                _activePolicyDropdown = new WeakReference<GUIDropDown>(policyDropdown);
                _activeBypassTickBox = new WeakReference<GUITickBox>(bypassTickBox);
                if (!_syncEventSubscribed)
                {
                    ModNetworkHandler.OnClientSettingsSynced += HandleClientSettingsSynced;
                    _syncEventSubscribed = true;
                }
            }
            catch (Exception ex)
            {
                ModLog.Error("Failed to inject Repair Tasks Evolved settings into ServerSettings frame", ex);
            }
        }

        private static void RemoveExistingRows(GUIComponent content)
        {
            List<GUIComponent>? toRemove = null;
            foreach (GUIComponent child in content.Children)
            {
                if (child?.UserData as string == LobbyRowTag)
                {
                    toRemove ??= new List<GUIComponent>();
                    toRemove.Add(child);
                }
            }

            if (toRemove == null) return;

            for (int i = 0; i < toRemove.Count; i++)
            {
                content.RemoveChild(toRemove[i]);
            }
        }

        private static GUIListBox? FindSettingsListBox(ServerSettings instance)
        {
            if (!_listBoxReflectionResolved)
            {
                const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
                Type type = instance.GetType();

                foreach (FieldInfo field in type.GetFields(flags))
                {
                    if (typeof(GUIListBox).IsAssignableFrom(field.FieldType))
                    {
                        _cachedListBoxField = field;
                        break;
                    }
                }

                if (_cachedListBoxField == null)
                {
                    foreach (PropertyInfo prop in type.GetProperties(flags))
                    {
                        if (prop.GetIndexParameters().Length == 0 &&
                            typeof(GUIListBox).IsAssignableFrom(prop.PropertyType))
                        {
                            _cachedListBoxProp = prop;
                            break;
                        }
                    }
                }

                if (_cachedListBoxField == null && _cachedListBoxProp == null)
                {
                    foreach (FieldInfo field in type.GetFields(flags))
                    {
                        if (typeof(GUIComponent).IsAssignableFrom(field.FieldType) &&
                            field.GetValue(instance) is GUIComponent comp &&
                            comp.GetAnyChild<GUIListBox>() != null)
                        {
                            _cachedComponentField = field;
                            break;
                        }
                    }
                }

                _listBoxReflectionResolved = true;
            }

            if (_cachedListBoxField?.GetValue(instance) is GUIListBox fieldListBox) return fieldListBox;

            if (_cachedListBoxProp?.GetValue(instance) is GUIListBox propListBox) return propListBox;

            if (_cachedComponentField?.GetValue(instance) is GUIComponent compContainer)
            {
                return compContainer.GetAnyChild<GUIListBox>();
            }

            return null;
        }
    }
}
#endif
