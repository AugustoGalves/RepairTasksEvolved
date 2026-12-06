#if CLIENT
using System;
using Barotrauma;
using HarmonyLib;
using Microsoft.Xna.Framework.Graphics;
using RepairTasksEvolved.Client.Audio;
using RepairTasksEvolved.Client.Minigames;
using RepairTasksEvolved.Client.Physics;
using RepairTasksEvolved.Client.UI;
using RepairTasksEvolved.Core;
using RepairTasksEvolved.Minigames;
using RepairTasksEvolved.Networking;

namespace RepairTasksEvolved.Client
{
    public sealed class ClientSessionController
    {
        public SubmarineMotionTracker MotionTracker { get; } = new SubmarineMotionTracker();
        public MinigameAudioController Audio { get; } = new MinigameAudioController();

        private CompactOverlayFrame? _activeOverlay;
        private bool _outcomeSubmitted;
        private bool _controlsLockedByMod;

        public bool HasActiveOverlay => _activeOverlay != null;

        public void Initialize()
        {
            Stage4MinigameRegistrar.RegisterAll();
            Stage5MinigameRegistrar.RegisterAll();
            Stage6MinigameRegistrar.RegisterAll();
            Stage7MinigameRegistrar.RegisterAll();

            ModNetworkHandler.OnClientStartMinigame += HandleStartMinigame;
            ModNetworkHandler.OnClientEndMinigame += HandleEndMinigame;
        }

        public void Dispose()
        {
            ModNetworkHandler.OnClientStartMinigame -= HandleStartMinigame;
            ModNetworkHandler.OnClientEndMinigame -= HandleEndMinigame;
            CloseOverlay();
        }

        public void ResetForRound()
        {
            CloseOverlay();
        }

        private void CloseOverlay()
        {
            if (_activeOverlay != null)
            {
                PluginEntry.Instance?.Sessions.Remove(_activeOverlay.Session.SessionId, out _);
                _activeOverlay.Dispose();
                _activeOverlay = null;
            }

            _outcomeSubmitted = false;
            MotionTracker.Reset();
            GUI.PreventPauseMenuToggle = false;

            if (_controlsLockedByMod)
            {
                Character.DisableControls = false;
                _controlsLockedByMod = false;
            }
        }

        private void HandleStartMinigame(RepairSession session)
        {
            if (!MinigameCatalog.TryGet(session.MinigameId, out MinigameDescriptor descriptor))
            {
                PluginEntry.Instance?.Sessions.Remove(session.SessionId, out _);
                PluginEntry.Instance?.Network.SendSubmitResult(session.SessionId, RepairSessionOutcome.Cancelled);
                return;
            }

            CloseOverlay();
            _activeOverlay = new CompactOverlayFrame(session, descriptor, MotionTracker, Audio);
            Audio.PlaySwitchToggle();
        }

        private void HandleEndMinigame(Guid sessionId, RepairSessionOutcome outcome)
        {
            PluginEntry.Instance?.Sessions.Remove(sessionId, out _);

            if (_activeOverlay != null && _activeOverlay.Session.SessionId == sessionId)
            {
                if (outcome == RepairSessionOutcome.Success)
                {
                    Audio.PlayBeepSuccess();
                }
                else if (outcome == RepairSessionOutcome.Failed)
                {
                    Audio.PlayBuzzError();
                }

                CloseOverlay();
            }
        }

        public void Update(float deltaTime)
        {
            if (_activeOverlay == null)
            {
                if (_controlsLockedByMod)
                {
                    Character.DisableControls = false;
                    _controlsLockedByMod = false;
                }
                return;
            }

            if (Screen.Selected != GameMain.GameScreen || Level.Loaded == null)
            {
                CloseOverlay();
                return;
            }

            if (Character.Controlled != null)
            {
                Character.DisableControls = true;
                _controlsLockedByMod = true;
            }

            RepairSession session = _activeOverlay.Session;
            MotionTracker.Update(deltaTime, session.Item, session.Character);
            _activeOverlay.Update(deltaTime);

            if (_activeOverlay.ResolvedOutcome.HasValue && !_outcomeSubmitted)
            {
                _outcomeSubmitted = true;
                RepairSessionOutcome finalOutcome = _activeOverlay.ResolvedOutcome.Value;
                PluginEntry.Instance?.Network.SendSubmitResult(session.SessionId, finalOutcome);

                if (!GameMain.IsSingleplayer)
                {
                    if (finalOutcome == RepairSessionOutcome.Success)
                    {
                        Audio.PlayBeepSuccess();
                    }
                    else if (finalOutcome == RepairSessionOutcome.Failed)
                    {
                        Audio.PlayBuzzError();
                    }

                    CloseOverlay();
                }
            }
        }

        public void Draw(SpriteBatch spriteBatch)
        {
            if (_activeOverlay != null && Screen.Selected == GameMain.GameScreen)
            {
                _activeOverlay.Draw(spriteBatch);
            }
        }
    }

    [HarmonyPatch(typeof(GUI), nameof(GUI.Draw))]
    internal static class ClientOverlayDrawPatch
    {
        [HarmonyPostfix]
        private static void Postfix(SpriteBatch spriteBatch)
        {
            PluginEntry.Instance?.ClientController.Draw(spriteBatch);
        }
    }
}
#endif