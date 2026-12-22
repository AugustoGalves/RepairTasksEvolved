using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Xml.Linq;
using RepairTasksEvolved.Core;
using RepairTasksEvolved.Minigames;

namespace RepairTasksEvolved.Config
{
    public enum UnmoddedClientPolicy : byte
    {
        AllowVanilla = 0,
        BlockRepair = 1,
        KickClient = 2
    }

    /// <summary>
    /// Carrega e salva as configurações persistentes do mod em LocalApplicationData.
    /// Fonte única dos valores padrão e limites de validação.
    /// </summary>
    public sealed class ModSettings
    {
        public const UnmoddedClientPolicy DefaultUnmoddedPolicy = UnmoddedClientPolicy.KickClient;
        public const bool DefaultEnableHighSkillBypass = true;
        public const float DefaultBypassMinConditionFraction = 0.40f;
        public const float DefaultBypassMinSkillSurplus = 30f;
        public const float DefaultSubmarineMotionMultiplier = 1.0f;
        public const bool DefaultEnableElectricalShockOnFailure = true;
        public const float DefaultHandshakeTimeoutSeconds = 45f;

        // Parâmetros ajustáveis por server owners (prontos para menu in-game)
        public const float DefaultGlobalDifficultyMultiplier = 1.0f;
        public const float DefaultSkillReliefMultiplier = 1.0f;
        public const int DefaultFailurePenaltyMultiplier = 2;
        public const float DefaultSessionTimeoutSeconds = 180f;
        public const float DefaultMinCompletionTimeMultiplier = 1.0f;
        public const float DefaultRepairSkillGainMultiplier = 1.0f;
        public const float DefaultOverlayScaleMultiplier = 1.0f;

        public const float MinBypassConditionFraction = 0.05f;
        public const float MaxBypassConditionFraction = 0.95f;
        public const float MinBypassSkillSurplus = 5f;
        public const float MaxBypassSkillSurplus = 100f;
        public const float MinSubmarineMotionMultiplier = 0f;
        public const float MaxSubmarineMotionMultiplier = 2f;
        public const float MinHandshakeTimeoutSeconds = 3f;
        public const float MaxHandshakeTimeoutSeconds = 60f;

        public const float MinGlobalDifficultyMultiplier = 0.50f;
        public const float MaxGlobalDifficultyMultiplier = 2.00f;
        public const float MinSkillReliefMultiplier = 0.00f;
        public const float MaxSkillReliefMultiplier = 2.00f;
        public const int MinFailurePenaltyMultiplier = 0;
        public const int MaxFailurePenaltyMultiplier = 4;
        public const float MinSessionTimeoutSeconds = 30f;
        public const float MaxSessionTimeoutSeconds = 600f;
        public const float MinCompletionTimeMultiplierFloor = 0.00f;
        public const float MaxCompletionTimeMultiplierCeiling = 2.00f;
        public const float MinRepairSkillGainMultiplier = 0.00f;
        public const float MaxRepairSkillGainMultiplier = 3.00f;
        public const float MinOverlayScaleMultiplier = 0.75f;
        public const float MaxOverlayScaleMultiplier = 1.40f;

        public static ModSettings Current { get; private set; } = new ModSettings();

        public UnmoddedClientPolicy UnmoddedPolicy { get; set; } = DefaultUnmoddedPolicy;
        public bool EnableHighSkillBypass { get; set; } = DefaultEnableHighSkillBypass;
        public float BypassMinConditionFraction { get; set; } = DefaultBypassMinConditionFraction;
        public float BypassMinSkillSurplus { get; set; } = DefaultBypassMinSkillSurplus;
        public float SubmarineMotionMultiplier { get; set; } = DefaultSubmarineMotionMultiplier;
        public bool EnableElectricalShockOnFailure { get; set; } = DefaultEnableElectricalShockOnFailure;
        public float HandshakeTimeoutSeconds { get; set; } = DefaultHandshakeTimeoutSeconds;

        public float GlobalDifficultyMultiplier { get; set; } = DefaultGlobalDifficultyMultiplier;
        public float SkillReliefMultiplier { get; set; } = DefaultSkillReliefMultiplier;
        public int FailurePenaltyMultiplier { get; set; } = DefaultFailurePenaltyMultiplier;
        public float SessionTimeoutSeconds { get; set; } = DefaultSessionTimeoutSeconds;
        public float MinCompletionTimeMultiplier { get; set; } = DefaultMinCompletionTimeMultiplier;
        public float RepairSkillGainMultiplier { get; set; } = DefaultRepairSkillGainMultiplier;
        public float OverlayScaleMultiplier { get; set; } = DefaultOverlayScaleMultiplier;
        public ulong DisabledMinigamesMask { get; set; }

        public bool IsMinigameEnabled(MinigameId id)
        {
            int bit = (int)id;
            if (bit <= 0 || bit >= 63) return true;
            return (DisabledMinigamesMask & (1UL << bit)) == 0UL;
        }

        public void SetMinigameEnabled(MinigameId id, bool enabled)
        {
            int bit = (int)id;
            if (bit <= 0 || bit >= 63) return;
            if (enabled)
            {
                DisabledMinigamesMask &= ~(1UL << bit);
            }
            else
            {
                DisabledMinigamesMask |= (1UL << bit);
            }
        }

        public void ResetToDefaults()
        {
            UnmoddedPolicy = DefaultUnmoddedPolicy;
            EnableHighSkillBypass = DefaultEnableHighSkillBypass;
            BypassMinConditionFraction = DefaultBypassMinConditionFraction;
            BypassMinSkillSurplus = DefaultBypassMinSkillSurplus;
            SubmarineMotionMultiplier = DefaultSubmarineMotionMultiplier;
            EnableElectricalShockOnFailure = DefaultEnableElectricalShockOnFailure;
            HandshakeTimeoutSeconds = DefaultHandshakeTimeoutSeconds;
            GlobalDifficultyMultiplier = DefaultGlobalDifficultyMultiplier;
            SkillReliefMultiplier = DefaultSkillReliefMultiplier;
            FailurePenaltyMultiplier = DefaultFailurePenaltyMultiplier;
            SessionTimeoutSeconds = DefaultSessionTimeoutSeconds;
            MinCompletionTimeMultiplier = DefaultMinCompletionTimeMultiplier;
            RepairSkillGainMultiplier = DefaultRepairSkillGainMultiplier;
            OverlayScaleMultiplier = DefaultOverlayScaleMultiplier;
            DisabledMinigamesMask = 0UL;
        }

        public void ClampAll()
        {
            BypassMinConditionFraction = ClampFinite(BypassMinConditionFraction, MinBypassConditionFraction, MaxBypassConditionFraction, DefaultBypassMinConditionFraction);
            BypassMinSkillSurplus = ClampFinite(BypassMinSkillSurplus, MinBypassSkillSurplus, MaxBypassSkillSurplus, DefaultBypassMinSkillSurplus);
            SubmarineMotionMultiplier = ClampFinite(SubmarineMotionMultiplier, MinSubmarineMotionMultiplier, MaxSubmarineMotionMultiplier, DefaultSubmarineMotionMultiplier);
            HandshakeTimeoutSeconds = ClampFinite(HandshakeTimeoutSeconds, MinHandshakeTimeoutSeconds, MaxHandshakeTimeoutSeconds, DefaultHandshakeTimeoutSeconds);
            GlobalDifficultyMultiplier = ClampFinite(GlobalDifficultyMultiplier, MinGlobalDifficultyMultiplier, MaxGlobalDifficultyMultiplier, DefaultGlobalDifficultyMultiplier);
            SkillReliefMultiplier = ClampFinite(SkillReliefMultiplier, MinSkillReliefMultiplier, MaxSkillReliefMultiplier, DefaultSkillReliefMultiplier);
            FailurePenaltyMultiplier = Math.Clamp(FailurePenaltyMultiplier, MinFailurePenaltyMultiplier, MaxFailurePenaltyMultiplier);
            SessionTimeoutSeconds = ClampFinite(SessionTimeoutSeconds, MinSessionTimeoutSeconds, MaxSessionTimeoutSeconds, DefaultSessionTimeoutSeconds);
            MinCompletionTimeMultiplier = ClampFinite(MinCompletionTimeMultiplier, MinCompletionTimeMultiplierFloor, MaxCompletionTimeMultiplierCeiling, DefaultMinCompletionTimeMultiplier);
            RepairSkillGainMultiplier = ClampFinite(RepairSkillGainMultiplier, MinRepairSkillGainMultiplier, MaxRepairSkillGainMultiplier, DefaultRepairSkillGainMultiplier);
            OverlayScaleMultiplier = ClampFinite(OverlayScaleMultiplier, MinOverlayScaleMultiplier, MaxOverlayScaleMultiplier, DefaultOverlayScaleMultiplier);
        }

        public void CopyFrom(ModSettings other)
        {
            if (other == null) return;
            UnmoddedPolicy = other.UnmoddedPolicy;
            EnableHighSkillBypass = other.EnableHighSkillBypass;
            BypassMinConditionFraction = other.BypassMinConditionFraction;
            BypassMinSkillSurplus = other.BypassMinSkillSurplus;
            SubmarineMotionMultiplier = other.SubmarineMotionMultiplier;
            EnableElectricalShockOnFailure = other.EnableElectricalShockOnFailure;
            HandshakeTimeoutSeconds = other.HandshakeTimeoutSeconds;
            GlobalDifficultyMultiplier = other.GlobalDifficultyMultiplier;
            SkillReliefMultiplier = other.SkillReliefMultiplier;
            FailurePenaltyMultiplier = other.FailurePenaltyMultiplier;
            SessionTimeoutSeconds = other.SessionTimeoutSeconds;
            MinCompletionTimeMultiplier = other.MinCompletionTimeMultiplier;
            RepairSkillGainMultiplier = other.RepairSkillGainMultiplier;
            OverlayScaleMultiplier = other.OverlayScaleMultiplier;
            DisabledMinigamesMask = other.DisabledMinigamesMask;
            ClampAll();
        }

        private static float ClampFinite(float value, float min, float max, float fallback)
            => float.IsFinite(value) ? Math.Clamp(value, min, max) : fallback;

        private static string GetPackageDefaultsPath()
            => Path.Combine(PluginEntry.GetModRootDirectory(), ModConstants.SettingsFileName);

        private static string GetSettingsFilePath()
        {
            string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (!string.IsNullOrEmpty(localAppData))
            {
                return Path.Combine(localAppData, ModConstants.SettingsDirectoryName, ModConstants.SettingsFileName);
            }

            return GetPackageDefaultsPath();
        }

        public static void Load()
        {
            try
            {
                string path = GetSettingsFilePath();
                if (!File.Exists(path))
                {
                    string defaultPath = GetPackageDefaultsPath();
                    if (File.Exists(defaultPath))
                    {
                        LoadFromPath(defaultPath);
                        Save();
                        return;
                    }

                    Current = new ModSettings();
                    Save();
                    return;
                }

                LoadFromPath(path);
            }
            catch (Exception ex)
            {
                ModLog.Error($"Failed to load {ModConstants.SettingsFileName}", ex);
                Current = new ModSettings();
            }
        }

        private static void LoadFromPath(string path)
        {
            XDocument doc = XDocument.Load(path);
            XElement? root = doc.Root;
            if (root == null) return;

            var settings = new ModSettings();

            if (Enum.TryParse(root.Attribute("UnmoddedPolicy")?.Value, true, out UnmoddedClientPolicy policy))
                settings.UnmoddedPolicy = policy;

            if (bool.TryParse(root.Attribute("EnableHighSkillBypass")?.Value, out bool bypass))
                settings.EnableHighSkillBypass = bypass;

            if (float.TryParse(root.Attribute("BypassMinConditionFraction")?.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out float minCond))
                settings.BypassMinConditionFraction = Math.Clamp(minCond, MinBypassConditionFraction, MaxBypassConditionFraction);

            if (float.TryParse(root.Attribute("BypassMinSkillSurplus")?.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out float skillSurplus))
                settings.BypassMinSkillSurplus = Math.Clamp(skillSurplus, MinBypassSkillSurplus, MaxBypassSkillSurplus);

            if (float.TryParse(root.Attribute("SubmarineMotionMultiplier")?.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out float motionMult))
                settings.SubmarineMotionMultiplier = Math.Clamp(motionMult, MinSubmarineMotionMultiplier, MaxSubmarineMotionMultiplier);

            if (bool.TryParse(root.Attribute("EnableElectricalShockOnFailure")?.Value, out bool shock))
                settings.EnableElectricalShockOnFailure = shock;

            if (float.TryParse(root.Attribute("HandshakeTimeoutSeconds")?.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out float timeout))
                settings.HandshakeTimeoutSeconds = timeout;

            if (float.TryParse(root.Attribute("GlobalDifficultyMultiplier")?.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out float globalDiff))
                settings.GlobalDifficultyMultiplier = globalDiff;

            if (float.TryParse(root.Attribute("SkillReliefMultiplier")?.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out float skillRelief))
                settings.SkillReliefMultiplier = skillRelief;

            if (int.TryParse(root.Attribute("FailurePenaltyMultiplier")?.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int failMult))
                settings.FailurePenaltyMultiplier = failMult;

            if (float.TryParse(root.Attribute("SessionTimeoutSeconds")?.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out float sessionTimeout))
                settings.SessionTimeoutSeconds = sessionTimeout;

            if (float.TryParse(root.Attribute("MinCompletionTimeMultiplier")?.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out float minCompMult))
                settings.MinCompletionTimeMultiplier = minCompMult;

            if (float.TryParse(root.Attribute("RepairSkillGainMultiplier")?.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out float skillGainMult))
                settings.RepairSkillGainMultiplier = skillGainMult;

            if (float.TryParse(root.Attribute("OverlayScaleMultiplier")?.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out float overlayScale))
                settings.OverlayScaleMultiplier = overlayScale;

            string? disabledRaw = root.Attribute("DisabledMinigames")?.Value;
            if (!string.IsNullOrWhiteSpace(disabledRaw))
            {
                string[] parts = disabledRaw.Split(',', StringSplitOptions.RemoveEmptyEntries);
                for (int i = 0; i < parts.Length; i++)
                {
                    if (Enum.TryParse(parts[i].Trim(), ignoreCase: true, out MinigameId id) && id != MinigameId.None)
                    {
                        settings.SetMinigameEnabled(id, false);
                    }
                }
            }

            settings.ClampAll();
            Current = settings;
        }

        public static void Save()
        {
            try
            {
                string path = GetSettingsFilePath();
                string? dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                }

                var doc = new XDocument(
                    new XDeclaration("1.0", "utf-8", null),
                    new XElement("RepairTasksEvolvedSettings",
                        new XAttribute("UnmoddedPolicy", Current.UnmoddedPolicy.ToString()),
                        new XAttribute("EnableHighSkillBypass", Current.EnableHighSkillBypass.ToString().ToLowerInvariant()),
                        new XAttribute("BypassMinConditionFraction", Current.BypassMinConditionFraction.ToString("F2", CultureInfo.InvariantCulture)),
                        new XAttribute("BypassMinSkillSurplus", Current.BypassMinSkillSurplus.ToString("F0", CultureInfo.InvariantCulture)),
                        new XAttribute("SubmarineMotionMultiplier", Current.SubmarineMotionMultiplier.ToString("F2", CultureInfo.InvariantCulture)),
                        new XAttribute("EnableElectricalShockOnFailure", Current.EnableElectricalShockOnFailure.ToString().ToLowerInvariant()),
                        new XAttribute("HandshakeTimeoutSeconds", Current.HandshakeTimeoutSeconds.ToString("F0", CultureInfo.InvariantCulture)),
                        new XAttribute("GlobalDifficultyMultiplier", Current.GlobalDifficultyMultiplier.ToString("F2", CultureInfo.InvariantCulture)),
                        new XAttribute("SkillReliefMultiplier", Current.SkillReliefMultiplier.ToString("F2", CultureInfo.InvariantCulture)),
                        new XAttribute("FailurePenaltyMultiplier", Current.FailurePenaltyMultiplier.ToString(CultureInfo.InvariantCulture)),
                        new XAttribute("SessionTimeoutSeconds", Current.SessionTimeoutSeconds.ToString("F0", CultureInfo.InvariantCulture)),
                        new XAttribute("MinCompletionTimeMultiplier", Current.MinCompletionTimeMultiplier.ToString("F2", CultureInfo.InvariantCulture)),
                        new XAttribute("RepairSkillGainMultiplier", Current.RepairSkillGainMultiplier.ToString("F2", CultureInfo.InvariantCulture)),
                        new XAttribute("OverlayScaleMultiplier", Current.OverlayScaleMultiplier.ToString("F2", CultureInfo.InvariantCulture)),
                        new XAttribute("DisabledMinigames", FormatDisabledMinigames(Current.DisabledMinigamesMask))
                    )
                );

                doc.Save(path);
            }
            catch (Exception ex)
            {
                ModLog.Error($"Failed to save {ModConstants.SettingsFileName}", ex);
            }
        }

        private static string FormatDisabledMinigames(ulong mask)
        {
            if (mask == 0UL) return string.Empty;

            var disabled = new List<string>();
            foreach (MinigameId id in Enum.GetValues(typeof(MinigameId)))
            {
                int bit = (int)id;
                if (bit > 0 && bit < 63 && (mask & (1UL << bit)) != 0UL)
                {
                    disabled.Add(id.ToString());
                }
            }

            return string.Join(",", disabled);
        }
    }

    /// <summary>
    /// Fonte única de verdade para os valores padrão de balanceamento de gameplay do mod.
    /// Permite ajustar dificuldade, tolerâncias, tempos, física e parâmetros de cada minigame
    /// junto às configurações expostas a server owners em <see cref="ModSettings"/>.
    /// </summary>
    public static class ModBalanceConfig
    {
        public static class Difficulty
        {
            public const float DefaultRequiredSkillLevel = 30f;
            public const float BaseSkillFactor = 0.50f;
            public const float SkillSurplusScale = 60f;
            public const float MinEffectiveSkillFactor = 0.15f;
            public const float MaxEffectiveSkillFactor = 1.00f;

            public const float MaxAccelerationReference = 2.4f;
            public const float BaseDifficulty = 0.45f;
            public const float SkillReliefWeight = 0.35f;
            public const float MotionStressWeight = 0.30f;
            public const float MinFinalDifficulty = 0.12f;
            public const float MaxFinalDifficulty = 0.95f;
            public const float DefaultMotionSensitivity = 0.70f;
        }

        public static class Session
        {
            public const float ValidationIntervalSeconds = 0.15f;
            public const double MinCompletionGraceMultiplier = 0.75;
            public const float StatusEffectStepDelta = 0.25f;
            public const float DefaultLowSkillDuration = 20f;
            public const float DefaultHighSkillDuration = 5f;
            public const float MinSimulatedRepairDuration = 1.0f;
            public const float MaxSimulatedRepairDuration = 25.0f;
            public const float RepairSkillGainPerConditionPoint = 0.04f;
            public const float FallbackInteractDistance = 120f;
        }

        public static class Motion
        {
            public const float ImpactDeltaSpeedThreshold = 0.30f;
            public const float ImpactDeltaSpeedMax = 2.40f;
            public const float ImpactDecayPerSecond = 0.85f;
            public const float InstabilitySmoothRate = 9.5f;
            public const float InstabilityDecayRate = 5.0f;
            public const float MinActiveInstability = 0.015f;
            public const float MaxJitterAmplitudePx = 14.0f;
            public const float MaxInertialSwayPx = 11.0f;
            public const float MaxImpactKickPx = 18.0f;
            public const float MaxTotalCursorOffsetPx = 28.0f;
            public const float CameraShakeThreshold = 0.5f;
            public const float CameraShakeMaxReference = 18.0f;
        }

        public static class SelectionWeights
        {
            public const float CriticalConditionThreshold = 0.25f;
            public const float StructuralDamageWeightMultiplier = 1.45f;
            public const float CalibrationWeightMultiplier = 1.35f;
        }

        public static class Minigames
        {
            public static class MonitorCalibrate
            {
                public const int TotalStages = 2;
                public const int AmpSteps = 5;
                public const int FreqSteps = 5;
                public const int PhaseSteps = 6;
            }

            public static class MonitorCables
            {
                public const int PinCount = 4;
                public const float SnapRadiusMinPx = 16f;
                public const float SnapRadiusMaxPx = 24f;
            }

            public static class NavGyroscope
            {
                public const float AngleToleranceLowSkillDeg = 1.2f;
                public const float AngleToleranceHighSkillDeg = 2.4f;
                public const float DriftToleranceLowSkillDegPerMin = 0.32f;
                public const float DriftToleranceHighSkillDegPerMin = 0.60f;
            }

            public static class NavCoordinates
            {
                public const float RangeMatchToleranceMeters = 15f;
                public const float PingCycleSeconds = 2.6f;
                public const float GrabBandLowSkillPx = 11f;
                public const float GrabBandHighSkillPx = 15f;
                public const float CaptureRadiusLowSkillPx = 14f;
                public const float CaptureRadiusHighSkillPx = 22f;
            }

            public static class NavComponents
            {
                public const float EutecticMinC = 183f;
                public const float EutecticMaxC = 228f;
            }

            public static class DistWires
            {
                public const int WireCount = 5;
            }

            public static class DistTerminals
            {
                public const float TightenDurationLowSkillSec = 0.95f;
                public const float TightenDurationHighSkillSec = 0.62f;
            }

            public static class EngineShaft
            {
                public const int RequiredLocks = 5;
                public const float StageSpeedMultiplierStep = 0.12f;
            }

            public static class LargePumpFilter
            {
                public const float TargetCleanRatio = 0.95f;
                public const float BrushRadiusEasyTex = 27f;
                public const float BrushRadiusHardTex = 18f;
            }

            public static class BatteryCells
            {
                public const int CellCount = 4;
                public const float NominalVoltage = 24.0f;
                public const float MinVoltage = 20.0f;
                public const float MaxVoltage = 28.0f;
            }

            public static class O2Mix
            {
                public const float O2ToleranceLowSkill = 0.8f;
                public const float O2ToleranceHighSkill = 1.4f;
            }

            public static class O2Seal
            {
                public const int ChunkCount = 12;
                public const float GaugeMaxBar = 25.0f;
                public const float TargetMinBar = 18.5f;
                public const float TargetMaxBar = 22.5f;
                public const float ReliefTriggerBar = 23.0f;
                public const float HoldDurationSec = 1.5f;
            }

            public static class ReactorMinesweeper
            {
                public const int GridSize = 7;
                public const float MinMines = 6f;
                public const float MaxMines = 9f;
            }

            public static class DoorWeld
            {
                public const int SeamSamples = 64;
                public const float IdealSpeedNormPerSec = 0.145f;
                public const float ArcDriftPerSec = 0.115f;
                public const float HeatRiseBasePerSec = 0.36f;
                public const float CoolRatePerSec = 0.30f;
                public const float RequiredCoverage = 0.90f;
                public const float RequiredQuality = 0.80f;
            }

            public static class EngineOil
            {
                public const float StartLevelMin = 0.14f;
                public const float StartLevelMax = 0.32f;
                public const float TargetMinLevel = 0.72f;
                public const float TargetMaxLevel = 0.88f;
                public const float MaxPourRatePerSec = 0.34f;
                public const float FinePourScale = 0.38f;
            }

            public static class CabinetLockpick
            {
                public const int MinPins = 4;
                public const int MaxPins = 5;
                public const int MaxPickStrikes = 3;
                public const float BaseShearTolerance = 0.085f;
                public const float LiftSpeedPerSec = 0.72f;
                public const float FineLiftScale = 0.38f;
            }

            public static class TurretLoader
            {
                public const int FeedGuideCount = 3;
                public const float BaseAlignTolerance = 0.095f;
                public const float BaseCalibTolerance = 0.085f;
            }

            public static class TurretGears
            {
                public const int LooseGearCount = 6;
            }
        }
    }
}
