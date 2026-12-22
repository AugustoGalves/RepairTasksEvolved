#if CLIENT
using System;
using System.Collections.Generic;
using Barotrauma;
using Barotrauma.Sounds;
using RepairTasksEvolved.Core;

namespace RepairTasksEvolved.Client.Audio
{
    public sealed class MinigameAudioController : IDisposable
    {
        private const string NativeSprayerSoundPath = "Content/Items/Tools/Sprayer.ogg";
        private const string NativeWaterSplashLoopPath = "Content/Sounds/Water/SplashLoop.ogg";
        private const string NativeGasHissLoopPath = "Content/Items/Diving/ITEMS_divingSuitOxygenLeakLoop.ogg";

        private readonly Dictionary<string, long> _lastPlayedTickMs = new Dictionary<string, long>(StringComparer.Ordinal);
        private bool _audioErrorLogged;
        private long _lastOutcomeSoundTickMs;

        // Sons nativos do Barotrauma carregados sob demanda e mantidos em cache até Dispose().
        private Sound? _sprayerSound;
        private Sound? _waterSplashSound;
        private Sound? _gasHissSound;
        private bool _sprayerLoadFailed;
        private bool _waterSplashLoadFailed;
        private bool _gasHissLoadFailed;

        private SoundChannel? _sprayChannel;
        private SoundChannel? _splashChannel;
        private SoundChannel? _gasHissChannel;

        public void PlayDialTick() => PlayNativeUi("dial_tick", 45, GUISoundType.UISwitch);
        public void PlaySwitchToggle() => PlayNativeUi("switch_toggle", 50, GUISoundType.TickBox);
        public void PlayWireSnap() => PlayNativeUi("wire_snap", 60, GUISoundType.PickItem);
        public void PlayTorqueClick() => PlayNativeUi("torque_click", 55, GUISoundType.Select);
        public void PlayWeldPulse() => PlayNativeUi("weld_pulse", 300, GUISoundType.Select);
        public void PlayScrapeTick() => PlayNativeUi("scrape_tick", 65, GUISoundType.DropItem);
        public void PlayInvalidAction() => PlayNativeUi("invalid_act", 120, GUISoundType.Decrease);

        // Sucesso = GUISoundType.Increase (mesmo som nativo do QTE de Repairable no vanilla).
        // Falha = GUISoundType.PickItemFail (som nativo de erro audível em todos os minigames,
        // inclusive elétricos desenergizados onde Electrocution1.ogg não dispara pelo FailurePenaltyService).
        public void PlayBeepSuccess()
        {
            _lastOutcomeSoundTickMs = Environment.TickCount64;
            PlayNativeUi("beep_ok", 120, GUISoundType.Increase);
        }

        public void PlayBuzzError()
        {
            _lastOutcomeSoundTickMs = Environment.TickCount64;
            PlayNativeUi("buzz_err", 140, GUISoundType.PickItemFail);
        }

        public void PlayOutcomeIfNotRecent(RepairSessionOutcome outcome)
        {
            if (outcome != RepairSessionOutcome.Success && outcome != RepairSessionOutcome.Failed) return;

            long nowMs = Environment.TickCount64;
            if ((nowMs - _lastOutcomeSoundTickMs) < 900) return;

            if (outcome == RepairSessionOutcome.Success)
            {
                PlayBeepSuccess();
            }
            else
            {
                PlayBuzzError();
            }
        }

        public void PlayLiquidOrAir()
        {
            long nowMs = Environment.TickCount64;
            if (_lastPlayedTickMs.TryGetValue("liquid_air", out long lastMs) && (nowMs - lastMs) < 300) return;
            _lastPlayedTickMs["liquid_air"] = nowMs;

            try
            {
                if (GameMain.SoundManager == null || GameMain.SoundManager.Disabled) return;
                SoundPlayer.PlaySound("flow", 0.45f);
            }
            catch (Exception ex)
            {
                LogAudioErrorOnce("flow", ex);
            }
        }

        /// <summary>
        /// Controla o loop nativo de pulverização de água (Content/Items/Tools/Sprayer.ogg + SplashLoop.ogg).
        /// </summary>
        public void SetWaterSprayActive(bool active, bool hittingSurface = false)
        {
            if (!active)
            {
                StopChannel(ref _sprayChannel);
                StopChannel(ref _splashChannel);
                return;
            }

            if (GameMain.SoundManager == null || GameMain.SoundManager.Disabled) return;

            EnsureLoopChannel(
                ref _sprayerSound,
                ref _sprayerLoadFailed,
                NativeSprayerSoundPath,
                ref _sprayChannel,
                hittingSurface ? 0.58f : 0.40f);

            if (hittingSurface)
            {
                EnsureLoopChannel(
                    ref _waterSplashSound,
                    ref _waterSplashLoadFailed,
                    NativeWaterSplashLoopPath,
                    ref _splashChannel,
                    0.34f);
            }
            else
            {
                StopChannel(ref _splashChannel);
            }
        }

        /// <summary>
        /// Controla o loop nativo de fluxo/pressurização de oxigênio (ITEMS_divingSuitOxygenLeakLoop.ogg).
        /// </summary>
        public void SetGasHissActive(bool active, float gain = 0.44f)
        {
            if (!active)
            {
                StopChannel(ref _gasHissChannel);
                return;
            }

            if (GameMain.SoundManager == null || GameMain.SoundManager.Disabled) return;

            EnsureLoopChannel(
                ref _gasHissSound,
                ref _gasHissLoadFailed,
                NativeGasHissLoopPath,
                ref _gasHissChannel,
                Math.Clamp(gain, 0.05f, 1.0f));
        }

        public void StopContinuousLoops()
        {
            StopChannel(ref _sprayChannel);
            StopChannel(ref _splashChannel);
            StopChannel(ref _gasHissChannel);
        }

        public void Dispose()
        {
            StopContinuousLoops();
            DisposeCachedSound(ref _sprayerSound);
            DisposeCachedSound(ref _waterSplashSound);
            DisposeCachedSound(ref _gasHissSound);
            _sprayerLoadFailed = false;
            _waterSplashLoadFailed = false;
            _gasHissLoadFailed = false;
            _lastPlayedTickMs.Clear();
        }

        private void EnsureLoopChannel(
            ref Sound? cachedSound,
            ref bool loadFailed,
            string assetPath,
            ref SoundChannel? channel,
            float targetGain)
        {
            try
            {
                SoundManager? soundManager = GameMain.SoundManager;
                if (soundManager == null || soundManager.Disabled) return;

                if (cachedSound == null || cachedSound.Disposed)
                {
                    if (loadFailed) return;
                    cachedSound = soundManager.LoadSound(assetPath, stream: false);
                    if (cachedSound == null)
                    {
                        loadFailed = true;
                        return;
                    }
                }

                if (channel == null || !channel.IsPlaying)
                {
                    channel = cachedSound.Play(targetGain, SoundManager.SoundCategoryUi);
                    if (channel != null)
                    {
                        channel.Looping = true;
                    }
                }
                else
                {
                    channel.Gain = targetGain;
                }
            }
            catch (Exception ex)
            {
                loadFailed = true;
                StopChannel(ref channel);
                LogAudioErrorOnce(assetPath, ex);
            }
        }

        private static void StopChannel(ref SoundChannel? channel)
        {
            if (channel == null) return;
            try
            {
                if (channel.IsPlaying)
                {
                    channel.FadeOutAndDispose();
                }
                else
                {
                    channel.Dispose();
                }
            }
            catch (Exception)
            {
                // Ignora erros de dispositivo de áudio já descartado durante saída do jogo.
            }
            finally
            {
                channel = null;
            }
        }

        private static void DisposeCachedSound(ref Sound? sound)
        {
            if (sound == null) return;
            try
            {
                GameMain.SoundManager?.RemoveSound(sound);
                if (!sound.Disposed)
                {
                    sound.Dispose();
                }
            }
            catch (Exception)
            {
                // SoundManager pode já ter sido encerrado no shutdown.
            }
            finally
            {
                sound = null;
            }
        }

        private void PlayNativeUi(string key, long minIntervalMs, GUISoundType soundType)
        {
            long nowMs = Environment.TickCount64;
            if (_lastPlayedTickMs.TryGetValue(key, out long lastMs) && (nowMs - lastMs) < minIntervalMs) return;

            _lastPlayedTickMs[key] = nowMs;
            try
            {
                SoundPlayer.PlayUISound(soundType);
            }
            catch (Exception ex)
            {
                LogAudioErrorOnce(soundType.ToString(), ex);
            }
        }

        private void LogAudioErrorOnce(string soundId, Exception ex)
        {
            if (_audioErrorLogged) return;
            _audioErrorLogged = true;
            ModLog.Warn($"Failed to play native sound '{soundId}': {ex.Message}");
        }
    }
}
#endif
