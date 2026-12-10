#if CLIENT
using System;
using System.Collections.Generic;
using Barotrauma;

namespace RepairTasksEvolved.Client.Audio
{
    public sealed class MinigameAudioController
    {
        private readonly Dictionary<string, DateTime> _lastPlayedUtc = new Dictionary<string, DateTime>(StringComparer.Ordinal);

        public void PlayDialTick() => PlayNativeUi("dial_tick", 0.045, GUISoundType.Increase);
        public void PlaySwitchToggle() => PlayNativeUi("switch_toggle", 0.050, GUISoundType.TickBox);
        public void PlayWireSnap() => PlayNativeUi("wire_snap", 0.060, GUISoundType.PickItem);
        public void PlayTorqueClick() => PlayNativeUi("torque_click", 0.055, GUISoundType.Select);
        public void PlayLiquidOrAir() => PlayNativeUi("liquid_air", 0.350, GUISoundType.Decrease);
        public void PlayWeldPulse() => PlayNativeUi("weld_pulse", 0.300, GUISoundType.Select);
        public void PlayBeepSuccess() => PlayNativeUi("beep_ok", 0.120, GUISoundType.ConfirmTransaction);
        public void PlayBuzzError() => PlayNativeUi("buzz_err", 0.140, GUISoundType.PickItemFail);
        public void PlayScrapeTick() => PlayNativeUi("scrape_tick", 0.065, GUISoundType.Decrease);
        public void PlayNotification() => PlayNativeUi("ui_msg", 0.150, GUISoundType.UIMessage);

        private void PlayNativeUi(string key, double minIntervalSeconds, GUISoundType soundType)
        {
            DateTime now = DateTime.UtcNow;
            if (_lastPlayedUtc.TryGetValue(key, out DateTime last) &&
                (now - last).TotalSeconds < minIntervalSeconds)
            {
                return;
            }

            _lastPlayedUtc[key] = now;
            try
            {
                SoundPlayer.PlayUISound(soundType);
            }
            catch
            {
            }
        }
    }
}
#endif