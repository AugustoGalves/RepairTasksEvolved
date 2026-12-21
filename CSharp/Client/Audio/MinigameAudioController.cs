#if CLIENT
using System;
using System.Collections.Generic;
using Barotrauma;
using RepairTasksEvolved.Core;

namespace RepairTasksEvolved.Client.Audio
{
    public sealed class MinigameAudioController
    {
        private readonly Dictionary<string, long> _lastPlayedTickMs = new Dictionary<string, long>(StringComparer.Ordinal);
        private bool _audioErrorLogged;

        public void PlayDialTick() => PlayNativeUi("dial_tick", 45, GUISoundType.Increase);
        public void PlaySwitchToggle() => PlayNativeUi("switch_toggle", 50, GUISoundType.TickBox);
        public void PlayWireSnap() => PlayNativeUi("wire_snap", 60, GUISoundType.PickItem);
        public void PlayTorqueClick() => PlayNativeUi("torque_click", 55, GUISoundType.Select);
        public void PlayLiquidOrAir() => PlayNativeUi("liquid_air", 350, GUISoundType.Decrease);
        public void PlayWeldPulse() => PlayNativeUi("weld_pulse", 300, GUISoundType.Select);
        public void PlayBeepSuccess() => PlayNativeUi("beep_ok", 120, GUISoundType.ConfirmTransaction);
        public void PlayBuzzError() => PlayNativeUi("buzz_err", 140, GUISoundType.PickItemFail);
        public void PlayScrapeTick() => PlayNativeUi("scrape_tick", 65, GUISoundType.Decrease);

        private void PlayNativeUi(string key, long minIntervalMs, GUISoundType soundType)
        {
            long nowMs = Environment.TickCount64;
            if (_lastPlayedTickMs.TryGetValue(key, out long lastMs) && (nowMs - lastMs) < minIntervalMs)
            {
                return;
            }

            _lastPlayedTickMs[key] = nowMs;
            try
            {
                SoundPlayer.PlayUISound(soundType);
            }
            catch (Exception ex)
            {
                if (!_audioErrorLogged)
                {
                    _audioErrorLogged = true;
                    ModLog.Warn($"Failed to play native UI sound '{soundType}': {ex.Message}");
                }
            }
        }
    }
}
#endif