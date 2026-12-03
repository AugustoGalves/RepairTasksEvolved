using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using Barotrauma;

namespace RepairTasksEvolved.Config
{
    public enum UnmoddedClientPolicy : byte
    {
        AllowVanilla = 0,
        BlockRepair = 1,
        KickClient = 2
    }

    public sealed class ModSettings
    {
        public static ModSettings Current { get; private set; } = new ModSettings();

        public UnmoddedClientPolicy UnmoddedPolicy { get; set; } = UnmoddedClientPolicy.AllowVanilla;
        public bool EnableHighSkillBypass { get; set; } = true;
        public float BypassMinConditionFraction { get; set; } = 0.40f;
        public float BypassMinSkillSurplus { get; set; } = 30f;
        public float SubmarineMotionMultiplier { get; set; } = 1.0f;
        public bool EnableElectricalShockOnFailure { get; set; } = true;
        public float HandshakeTimeoutSeconds { get; set; } = 12f;

        private static string GetPackageDefaultsPath()
        {
            ContentPackage? pkg = ContentPackageManager.EnabledPackages.All
                .FirstOrDefault(p => p.Name.Equals("Repair Tasks Evolved", StringComparison.OrdinalIgnoreCase));

            string baseDir = pkg != null && !string.IsNullOrEmpty(pkg.Dir)
                ? pkg.Dir
                : Path.Combine("LocalMods", "RepairTasksEvolved");

            return Path.Combine(baseDir, "ModSettings.xml");
        }

        private static string GetSettingsFilePath()
        {
            string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (!string.IsNullOrEmpty(localAppData))
            {
                return Path.Combine(localAppData, "RepairTasksEvolved", "ModSettings.xml");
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
                DebugConsole.ThrowError($"[RepairTasksEvolved] Failed to load ModSettings.xml: {ex.Message}");
                Current = new ModSettings();
            }
        }

        private static void LoadFromPath(string path)
        {
            XDocument doc = XDocument.Load(path);
            XElement? root = doc.Root;
            if (root == null)
            {
                return;
            }

            var settings = new ModSettings();

            if (Enum.TryParse(root.Attribute("UnmoddedPolicy")?.Value, true, out UnmoddedClientPolicy policy))
                settings.UnmoddedPolicy = policy;

            if (bool.TryParse(root.Attribute("EnableHighSkillBypass")?.Value, out bool bypass))
                settings.EnableHighSkillBypass = bypass;

            if (float.TryParse(root.Attribute("BypassMinConditionFraction")?.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out float minCond))
                settings.BypassMinConditionFraction = Math.Clamp(minCond, 0.05f, 0.95f);

            if (float.TryParse(root.Attribute("BypassMinSkillSurplus")?.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out float skillSurplus))
                settings.BypassMinSkillSurplus = Math.Clamp(skillSurplus, 5f, 100f);

            if (float.TryParse(root.Attribute("SubmarineMotionMultiplier")?.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out float motionMult))
                settings.SubmarineMotionMultiplier = Math.Clamp(motionMult, 0f, 2f);

            if (bool.TryParse(root.Attribute("EnableElectricalShockOnFailure")?.Value, out bool shock))
                settings.EnableElectricalShockOnFailure = shock;

            if (float.TryParse(root.Attribute("HandshakeTimeoutSeconds")?.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out float timeout))
                settings.HandshakeTimeoutSeconds = Math.Clamp(timeout, 3f, 60f);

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
                        new XAttribute("HandshakeTimeoutSeconds", Current.HandshakeTimeoutSeconds.ToString("F0", CultureInfo.InvariantCulture))
                    )
                );

                doc.Save(path);
            }
            catch (Exception ex)
            {
                DebugConsole.ThrowError($"[RepairTasksEvolved] Failed to save ModSettings.xml: {ex.Message}");
            }
        }
    }
}
