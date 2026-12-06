#if CLIENT
using System;
using System.Collections.Generic;
using System.Linq;
using Barotrauma;
using Barotrauma.Sounds;
using Microsoft.Xna.Framework;

namespace RepairTasksEvolved.Client.Audio
{
    public sealed class MinigameAudioController
    {
        private readonly Dictionary<string, DateTime> _lastPlayedUtc = new Dictionary<string, DateTime>();
        private readonly Dictionary<string, Sound?> _soundCache = new Dictionary<string, Sound?>();
        private int _cachedLoadedSoundsCount = -1;

        public void PlayDialTick()
            => PlayThrottled("dial_tick", 0.06, 0.45f, 1.15f, uiFallback: true, "ui_click", "click", "switch");

        public void PlaySwitchToggle()
            => PlayThrottled("switch_toggle", 0.06, 0.65f, 1.0f, uiFallback: true, "switch", "button", "lever");

        public void PlayWireSnap()
            => PlayThrottled("wire_snap", 0.08, 0.60f, 1.05f, uiFallback: true, "equip", "click", "metal");

        public void PlayTorqueClick()
            => PlayThrottled("torque_click", 0.10, 0.75f, 1.25f, uiFallback: true, "wrench", "repair", "metal");

        public void PlayLiquidOrAir()
            => PlayThrottled("liquid_air", 0.45, 0.42f, 1.0f, uiFallback: false, "pump", "extinguisher", "steam");

        public void PlayWeldPulse()
            => PlayThrottled("weld_pulse", 0.40, 0.45f, 1.0f, uiFallback: false, "welding", "spark");

        public void PlayBeepSuccess()
            => PlayThrottled("beep_ok", 0.10, 0.70f, 1.20f, uiFallback: true, "sonar", "ui_tick", "confirm");

        public void PlayBuzzError()
            => PlayThrottled("buzz_err", 0.15, 0.80f, 0.85f, uiFallback: false, "zap", "electric", "alarm");
        
        public void PlayScrapeTick()
            => PlayThrottled("scrape_tick", 0.08, 0.45f, 1.12f, uiFallback: true, "scrape", "brush", "repair", "ui_click");
        
        private void PlayThrottled(
            string channelKey,
            double minIntervalSeconds,
            float volume,
            float pitch,
            bool uiFallback,
            params string[] searchTags)
        {
            if (GameMain.SoundManager == null)
            {
                return;
            }

            DateTime now = DateTime.UtcNow;
            if (_lastPlayedUtc.TryGetValue(channelKey, out DateTime last) &&
                (now - last).TotalSeconds < minIntervalSeconds)
            {
                return;
            }

            _lastPlayedUtc[channelKey] = now;

            try
            {
                Sound? sound = GetCachedSound(channelKey, searchTags);
                if (sound != null)
                {
                    if (!sound.IsPlaying())
                    {
                        sound.Play((Vector3?)null, volume, pitch);
                    }
                }
                else if (uiFallback)
                {
                    SoundPlayer.PlayUISound(GUISoundType.Select);
                }
            }
            catch
            {
            }
        }

        private Sound? GetCachedSound(string channelKey, string[] tags)
        {
            var loaded = GameMain.SoundManager?.LoadedSounds;
            if (loaded == null)
            {
                return null;
            }

            if (loaded.Count != _cachedLoadedSoundsCount)
            {
                _soundCache.Clear();
                _cachedLoadedSoundsCount = loaded.Count;
            }

            if (_soundCache.TryGetValue(channelKey, out Sound? cached))
            {
                return cached;
            }

            Sound? found = FindLoadedSound(loaded, tags);
            _soundCache[channelKey] = found;
            return found;
        }

        private static Sound? FindLoadedSound(IReadOnlyCollection<Sound> loadedSounds, string[] tags)
        {
            foreach (string tag in tags)
            {
                Sound? match = loadedSounds.FirstOrDefault(s =>
                    s != null &&
                    !string.IsNullOrEmpty(s.Filename) &&
                    s.Filename.IndexOf(tag, StringComparison.OrdinalIgnoreCase) >= 0);

                if (match != null)
                {
                    return match;
                }
            }

            return null;
        }
    }
}
#endif
