#if CLIENT
using System;
using Barotrauma;
using HarmonyLib;
using Microsoft.Xna.Framework.Graphics;
using RepairTasksEvolved.Client.Audio;
using RepairTasksEvolved.Client.Minigames;
using RepairTasksEvolved.Client.Physics;
using RepairTasksEvolved.Client.UI;
using RepairTasksEvolved.Compatibility;
using RepairTasksEvolved.Core;
using RepairTasksEvolved.Minigames;
using RepairTasksEvolved.Networking;

namespace RepairTasksEvolved.Client
{
    /// <summary>
    /// Controlador principal do lado do cliente: gerencia o ciclo de vida do overlay,
    /// bloqueio de controles do personagem e envio de resultados ao servidor.
    /// </summary>
    public sealed class ClientSessionController
    {
        public SubmarineMotionTracker MotionTracker { get; } = new SubmarineMotionTracker();
        public MinigameAudioController Audio { get; } = new MinigameAudioController();

        private CompactOverlayFrame? _activeOverlay;
        private bool _outcomeSubmitted;
        private bool _controlsLockedByMod;
        private Guid _lastSubmittedSessionId;
        private RepairSessionOutcome _lastSubmittedOutcome;

        public bool HasActiveOverlay => _activeOverlay != null;

        public void Initialize()
        {
            MinigameRegistrar.RegisterAll();

            ModNetworkHandler.OnClientStartMinigame += HandleStartMinigame;
            ModNetworkHandler.OnClientEndMinigame += HandleEndMinigame;
        }

        public void Dispose()
        {
            ModNetworkHandler.OnClientStartMinigame -= HandleStartMinigame;
            ModNetworkHandler.OnClientEndMinigame -= HandleEndMinigame;
            _lastSubmittedSessionId = Guid.Empty;
            CloseOverlay();
        }

        public void ResetForRound()
        {
            _lastSubmittedSessionId = Guid.Empty;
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

        private void CancelAndCloseActiveSession()
        {
            CompactOverlayFrame? overlay = _activeOverlay;
            if (overlay == null)
            {
                return;
            }

            if (!_outcomeSubmitted)
            {
                _outcomeSubmitted = true;
                PluginEntry.Instance?.Network.SendSubmitResult(overlay.Session.SessionId, RepairSessionOutcome.Cancelled);
            }

            if (_activeOverlay == overlay)
            {
                CloseOverlay();
            }
        }

        private void PlayOutcomeSound(RepairSessionOutcome outcome)
        {
            if (outcome == RepairSessionOutcome.Success)
            {
                Audio.PlayBeepSuccess();
            }
            else if (outcome == RepairSessionOutcome.Failed)
            {
                Audio.PlayBuzzError();
            }
        }

        private void HandleStartMinigame(RepairSession session)
        {
            if (session == null)
            {
                return;
            }

            if (Screen.Selected != GameMain.GameScreen ||
                Level.Loaded == null ||
                !MinigameCatalog.TryGet(session.MinigameId, out MinigameDescriptor descriptor))
            {
                PluginEntry.Instance?.Sessions.Remove(session.SessionId, out _);
                PluginEntry.Instance?.Network.SendSubmitResult(session.SessionId, RepairSessionOutcome.Cancelled);
                return;
            }

            CloseOverlay();
            _lastSubmittedSessionId = Guid.Empty;
            _activeOverlay = new CompactOverlayFrame(session, descriptor, MotionTracker, Audio);
            Audio.PlaySwitchToggle();
        }

        private void HandleEndMinigame(Guid sessionId, RepairSessionOutcome outcome)
        {
            PluginEntry.Instance?.Sessions.Remove(sessionId, out _);

            if (_activeOverlay != null && _activeOverlay.Session.SessionId == sessionId)
            {
                _lastSubmittedSessionId = Guid.Empty;
                PlayOutcomeSound(outcome);
                CloseOverlay();
                return;
            }

            // Em multiplayer, se o servidor divergir do resultado fechado antecipadamente, corrige o feedback.
            if (!GameMain.IsSingleplayer && _lastSubmittedSessionId == sessionId)
            {
                RepairSessionOutcome predicted = _lastSubmittedOutcome;
                _lastSubmittedSessionId = Guid.Empty;
                if (predicted == RepairSessionOutcome.Success && outcome != RepairSessionOutcome.Success)
                {
                    if (outcome == RepairSessionOutcome.Failed)
                    {
                        Audio.PlayBuzzError();
                    }
                    else
                    {
                        ModLog.Info($"Server cancelled completed session {sessionId:N}.");
                    }
                }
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

            if (Level.Loaded == null)
            {
                CloseOverlay();
                return;
            }

            if (Screen.Selected != GameMain.GameScreen)
            {
                CancelAndCloseActiveSession();
                return;
            }

            CompactOverlayFrame overlay = _activeOverlay;
            RepairSession session = overlay.Session;
            Character? controlled = Character.Controlled;
            Character? sessionCharacter = session.Character;

            if (controlled == null ||
                controlled != sessionCharacter ||
                NeurotraumaBridge.IsCharacterUnableToRepair(controlled))
            {
                CancelAndCloseActiveSession();
                return;
            }

            Character.DisableControls = true;
            _controlsLockedByMod = true;

            try
            {
                MotionTracker.Update(deltaTime, session.Item, sessionCharacter);
                overlay.Update(deltaTime);
            }
            catch (Exception ex)
            {
                ModLog.Error($"Minigame update failed ({session.MinigameId})", ex);
                CancelAndCloseActiveSession();
                return;
            }

            if (overlay.ResolvedOutcome.HasValue && !_outcomeSubmitted)
            {
                _outcomeSubmitted = true;
                RepairSessionOutcome finalOutcome = overlay.ResolvedOutcome.Value;
                if (!GameMain.IsSingleplayer)
                {
                    _lastSubmittedSessionId = session.SessionId;
                    _lastSubmittedOutcome = finalOutcome;
                }
                PluginEntry.Instance?.Network.SendSubmitResult(session.SessionId, finalOutcome);

                // Em multiplayer fecha imediatamente; em singleplayer HandleEndMinigame já fechou o overlay.
                if (!GameMain.IsSingleplayer && _activeOverlay == overlay)
                {
                    PlayOutcomeSound(finalOutcome);
                    CloseOverlay();
                }
            }
        }

        public void Draw(SpriteBatch spriteBatch)
        {
            if (_activeOverlay == null || spriteBatch == null || Screen.Selected != GameMain.GameScreen)
            {
                return;
            }

            try
            {
                _activeOverlay.Draw(spriteBatch);
            }
            catch (Exception ex)
            {
                ModLog.Error($"Minigame draw failed ({_activeOverlay.Session.MinigameId})", ex);
                CancelAndCloseActiveSession();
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