#if CLIENT
using System;
using System.Collections.Generic;
using System.IO;
using Barotrauma;
using Barotrauma.Sounds;
using Microsoft.Xna.Framework;

namespace RepairTasksEvolved.Client.Audio
{
    public sealed class MinigameAudioController
    {
        private sealed class ChannelSpec
        {
            public readonly string Key;
            public readonly double MinIntervalSeconds;
            public readonly float BaseVolume;
            public readonly float VolumeJitter;
            public readonly float BasePitch;
            public readonly float PitchJitter;
            public readonly bool AllowOverlap;
            public readonly GUISoundType? UiFallback;
            public readonly string[] PreferredRelativePaths;
            public readonly string[] ExactSoundNames;

            public ChannelSpec(
                string key,
                double minIntervalSeconds,
                float baseVolume,
                float volumeJitter,
                float basePitch,
                float pitchJitter,
                bool allowOverlap,
                GUISoundType? uiFallback,
                string[] preferredRelativePaths,
                string[] exactSoundNames)
            {
                Key = key;
                MinIntervalSeconds = minIntervalSeconds;
                BaseVolume = baseVolume;
                VolumeJitter = volumeJitter;
                BasePitch = basePitch;
                PitchJitter = pitchJitter;
                AllowOverlap = allowOverlap;
                UiFallback = uiFallback;
                PreferredRelativePaths = preferredRelativePaths;
                ExactSoundNames = exactSoundNames;
            }
        }

        // Cada canal trava em UM único som canônico (sem alternar entre efeitos diferentes)
        private static readonly ChannelSpec DialTickSpec = new ChannelSpec(
            key: "dial_tick",
            minIntervalSeconds: 0.045,
            baseVolume: 0.36f,
            volumeJitter: 0.02f,
            basePitch: 1.12f,
            pitchJitter: 0.025f,
            allowOverlap: true,
            uiFallback: GUISoundType.Increase,
            preferredRelativePaths: new[]
            {
                "Content/Sounds/UI/Tick1.ogg",
                "Content/Sounds/UI/Click1.ogg"
            },
            exactSoundNames: new[] { "Tick1", "UIClick1", "Click1" });

        private static readonly ChannelSpec SwitchToggleSpec = new ChannelSpec(
            key: "switch_toggle",
            minIntervalSeconds: 0.05,
            baseVolume: 0.54f,
            volumeJitter: 0.02f,
            basePitch: 1.00f,
            pitchJitter: 0.02f,
            allowOverlap: true,
            uiFallback: GUISoundType.TickBox,
            preferredRelativePaths: new[]
            {
                "Content/Sounds/UI/Switch1.ogg",
                "Content/Sounds/UI/Button1.ogg"
            },
            exactSoundNames: new[] { "Switch1", "UIToggleButtonClick1", "Button1" });

        private static readonly ChannelSpec WireSnapSpec = new ChannelSpec(
            key: "wire_snap",
            minIntervalSeconds: 0.06,
            baseVolume: 0.54f,
            volumeJitter: 0.02f,
            basePitch: 1.06f,
            pitchJitter: 0.025f,
            allowOverlap: true,
            uiFallback: GUISoundType.PickItem,
            preferredRelativePaths: new[]
            {
                "Content/Sounds/UI/PutItem1.ogg",
                "Content/Sounds/UI/PickItem1.ogg"
            },
            exactSoundNames: new[] { "PutItem1", "PickItem1" });

        private static readonly ChannelSpec TorqueClickSpec = new ChannelSpec(
            key: "torque_click",
            minIntervalSeconds: 0.055,
            baseVolume: 0.50f,
            volumeJitter: 0.02f,
            basePitch: 1.08f,
            pitchJitter: 0.03f,
            allowOverlap: true,
            uiFallback: GUISoundType.Select,
            preferredRelativePaths: new[]
            {
                "Content/Items/Tools/Screwdriver1.ogg",
                "Content/Items/Tools/Wrench1.ogg"
            },
            exactSoundNames: new[] { "Screwdriver1", "Wrench1" });

        private static readonly ChannelSpec LiquidOrAirSpec = new ChannelSpec(
            key: "liquid_air",
            minIntervalSeconds: 0.38,
            baseVolume: 0.34f,
            volumeJitter: 0.02f,
            basePitch: 1.00f,
            pitchJitter: 0.03f,
            allowOverlap: false,
            uiFallback: null,
            preferredRelativePaths: new[]
            {
                "Content/Items/Tools/Extinguisher.ogg",
                "Content/Sounds/Water/Splash1.ogg"
            },
            exactSoundNames: new[] { "Extinguisher", "Splash1" });

        private static readonly ChannelSpec WeldPulseSpec = new ChannelSpec(
            key: "weld_pulse",
            minIntervalSeconds: 0.32,
            baseVolume: 0.36f,
            volumeJitter: 0.02f,
            basePitch: 1.02f,
            pitchJitter: 0.035f,
            allowOverlap: false,
            uiFallback: null,
            preferredRelativePaths: new[]
            {
                "Content/Sounds/Damage/Spark1.ogg"
            },
            exactSoundNames: new[] { "Spark1" });

        private static readonly ChannelSpec BeepSuccessSpec = new ChannelSpec(
            key: "beep_ok",
            minIntervalSeconds: 0.12,
            baseVolume: 0.58f,
            volumeJitter: 0.0f,
            basePitch: 1.00f,
            pitchJitter: 0.0f,
            allowOverlap: true,
            uiFallback: GUISoundType.ConfirmTransaction,
            preferredRelativePaths: new[]
            {
                "Content/Sounds/UI/ConfirmTransaction.ogg"
            },
            exactSoundNames: new[] { "ConfirmTransaction" });

        private static readonly ChannelSpec BuzzErrorSpec = new ChannelSpec(
            key: "buzz_err",
            minIntervalSeconds: 0.14,
            baseVolume: 0.58f,
            volumeJitter: 0.0f,
            basePitch: 1.00f,
            pitchJitter: 0.0f,
            allowOverlap: true,
            uiFallback: GUISoundType.PickItemFail,
            preferredRelativePaths: new[]
            {
                "Content/Sounds/UI/PickItemFail.ogg"
            },
            exactSoundNames: new[] { "PickItemFail" });

        private static readonly ChannelSpec ScrapeTickSpec = new ChannelSpec(
            key: "scrape_tick",
            minIntervalSeconds: 0.065,
            baseVolume: 0.40f,
            volumeJitter: 0.02f,
            basePitch: 1.05f,
            pitchJitter: 0.03f,
            allowOverlap: true,
            uiFallback: GUISoundType.Decrease,
            preferredRelativePaths: new[]
            {
                "Content/Items/Tools/Screwdriver2.ogg",
                "Content/Sounds/UI/Tick2.ogg"
            },
            exactSoundNames: new[] { "Screwdriver2", "Tick2" });

        private readonly Dictionary<string, DateTime> _lastPlayedUtc = new Dictionary<string, DateTime>();
        private readonly Dictionary<string, Sound?> _resolvedSounds = new Dictionary<string, Sound?>();
        private readonly Random _rng = new Random();
        private int _cachedLoadedSoundsCount = -1;

        public void PlayDialTick() => PlayChannel(DialTickSpec);

        public void PlaySwitchToggle() => PlayChannel(SwitchToggleSpec);

        public void PlayWireSnap() => PlayChannel(WireSnapSpec);

        public void PlayTorqueClick() => PlayChannel(TorqueClickSpec);

        public void PlayLiquidOrAir() => PlayChannel(LiquidOrAirSpec);

        public void PlayWeldPulse() => PlayChannel(WeldPulseSpec);

        public void PlayBeepSuccess() => PlayChannel(BeepSuccessSpec);

        public void PlayBuzzError() => PlayChannel(BuzzErrorSpec);

        public void PlayScrapeTick() => PlayChannel(ScrapeTickSpec);

        private void PlayChannel(ChannelSpec spec)
        {
            if (GameMain.SoundManager == null)
            {
                return;
            }

            DateTime now = DateTime.UtcNow;
            if (_lastPlayedUtc.TryGetValue(spec.Key, out DateTime last) &&
                (now - last).TotalSeconds < spec.MinIntervalSeconds)
            {
                return;
            }

            _lastPlayedUtc[spec.Key] = now;

            try
            {
                Sound? canonicalSound = GetOrResolveSingleSound(spec);
                if (canonicalSound != null)
                {
                    if (!spec.AllowOverlap && canonicalSound.IsPlaying())
                    {
                        return;
                    }

                    float volume = Math.Clamp(
                        spec.BaseVolume + NextSignedFloat() * spec.VolumeJitter,
                        0.05f,
                        1.0f);
                    float pitch = Math.Clamp(
                        spec.BasePitch + NextSignedFloat() * spec.PitchJitter,
                        0.50f,
                        1.80f);

                    canonicalSound.Play((Vector3?)null, volume, pitch);
                }
                else if (spec.UiFallback.HasValue)
                {
                    SoundPlayer.PlayUISound(spec.UiFallback.Value);
                }
            }
            catch
            {
            }
        }

        private Sound? GetOrResolveSingleSound(ChannelSpec spec)
        {
            var loaded = GameMain.SoundManager?.LoadedSounds;
            if (loaded == null)
            {
                return null;
            }

            if (loaded.Count != _cachedLoadedSoundsCount)
            {
                _resolvedSounds.Clear();
                _cachedLoadedSoundsCount = loaded.Count;
            }

            if (_resolvedSounds.TryGetValue(spec.Key, out Sound? cached))
            {
                return cached;
            }

            Sound? resolved = null;

            // 1. Tenta carregar o arquivo canônico exato em disco (ou já carregado no mesmo caminho)
            for (int i = 0; i < spec.PreferredRelativePaths.Length; i++)
            {
                resolved = TryResolveOrLoadVanillaSound(loaded, spec.PreferredRelativePaths[i]);
                if (resolved != null)
                {
                    break;
                }
            }

            // 2. Se não encontrou pelo caminho completo, busca pelo nome exato do arquivo (sem substring)
            if (resolved == null)
            {
                resolved = FindByExactBaseName(loaded, spec.ExactSoundNames);
            }

            _resolvedSounds[spec.Key] = resolved;
            return resolved;
        }

        private static Sound? TryResolveOrLoadVanillaSound(
            IReadOnlyCollection<Sound> loadedSounds,
            string relativePath)
        {
            string normalizedTarget = relativePath.Replace('\\', '/');

            foreach (Sound s in loadedSounds)
            {
                if (s == null || string.IsNullOrEmpty(s.Filename))
                {
                    continue;
                }

                string normalizedLoaded = s.Filename.Replace('\\', '/');
                if (normalizedLoaded.EndsWith(normalizedTarget, StringComparison.OrdinalIgnoreCase))
                {
                    return s;
                }
            }

            try
            {
                string fullPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, relativePath);
                if (!File.Exists(fullPath))
                {
                    fullPath = relativePath;
                }

                if (File.Exists(fullPath) && GameMain.SoundManager != null)
                {
                    return GameMain.SoundManager.LoadSound(fullPath, stream: false);
                }
            }
            catch
            {
            }

            return null;
        }

        private static Sound? FindByExactBaseName(
            IReadOnlyCollection<Sound> loadedSounds,
            string[] exactSoundNames)
        {
            for (int i = 0; i < exactSoundNames.Length; i++)
            {
                string targetName = exactSoundNames[i];
                foreach (Sound s in loadedSounds)
                {
                    if (s == null || string.IsNullOrEmpty(s.Filename))
                    {
                        continue;
                    }

                    string baseName = Path.GetFileNameWithoutExtension(s.Filename);
                    if (string.Equals(baseName, targetName, StringComparison.OrdinalIgnoreCase))
                    {
                        return s;
                    }
                }
            }

            return null;
        }

        private float NextSignedFloat()
        {
            return (float)(_rng.NextDouble() * 2.0 - 1.0);
        }
    }
}
#endif