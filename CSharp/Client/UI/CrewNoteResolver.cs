#if CLIENT
using System;
using System.Collections.Generic;
using System.IO;
using System.Xml.Linq;
using Barotrauma;
using RepairTasksEvolved.Core;
using RepairTasksEvolved.Minigames;

namespace RepairTasksEvolved.Client.UI
{
    internal readonly struct RepairHelpNoteContent
    {
        public readonly string Header;
        public readonly string Intro;
        public readonly string[] Steps;
        public readonly string FooterNote;

        public RepairHelpNoteContent(string header, string intro, string[] steps, string footerNote)
        {
            Header = header;
            Intro = intro;
            Steps = steps;
            FooterNote = footerNote;
        }
    }

    /// <summary>
    /// Resolve o conteúdo localizado do post-it de ajuda e substitui tokens dinâmicos
    /// ({mechanic}, {engineer}, {captain}, {medic}, {security}, {assistant}, {player}, {sub})
    /// usando os tripulantes mais antigos/experientes da partida atual.
    /// </summary>
    internal static class CrewNoteResolver
    {
        private static readonly Identifier JobMechanic = "mechanic".ToIdentifier();
        private static readonly Identifier JobEngineer = "engineer".ToIdentifier();
        private static readonly Identifier JobCaptain = "captain".ToIdentifier();
        private static readonly Identifier JobMedic = "medicaldoctor".ToIdentifier();
        private static readonly Identifier JobSecurity = "securityofficer".ToIdentifier();
        private static readonly Identifier JobAssistant = "assistant".ToIdentifier();

        private static LanguageIdentifier _cachedXmlLang = LanguageIdentifier.None;
        private static Dictionary<string, string>? _cachedLocalHelpStrings;

        public static void ResetCache()
        {
            _cachedXmlLang = LanguageIdentifier.None;
            _cachedLocalHelpStrings = null;
        }

        public static string GetTooltipText() => GetLoc("rte.help.tooltip", "Repair Guide");

        /// <summary>
        /// Busca localizada com fallback direto nos XMLs do mod (garante tradução imediata
        /// mesmo quando TextManager ainda está com cache antigo após hot-reload).
        /// </summary>
        public static string GetLocalized(string key, string fallback) => GetLoc(key, fallback);

        public static RepairHelpNoteContent BuildForSession(RepairSession session, MinigameDescriptor descriptor)
        {
            string slug = GetSlug(descriptor.Id);
            string header = GetLoc("rte.help.header", "FIELD NOTE").ToUpperInvariant();

            string rawIntro = GetOptionalLoc($"rte.help.{slug}.intro");
            string rawSteps = GetLoc($"rte.help.{slug}.steps", GetDefaultStepsFallback(descriptor.Id));
            string rawFooter = GetOptionalLoc($"rte.help.{slug}.note");

            var tokens = ResolveCrewTokens(session.Character);

            string intro = ApplyTokens(rawIntro, tokens);
            string footer = ApplyTokens(rawFooter, tokens);

            string formattedSteps = ApplyTokens(rawSteps, tokens);
            string[] split = formattedSteps.Split(new[] { '|', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            var cleanSteps = new List<string>(split.Length);
            for (int i = 0; i < split.Length; i++)
            {
                string line = split[i].Trim();
                if (!string.IsNullOrEmpty(line))
                {
                    cleanSteps.Add(line);
                }
            }

            return new RepairHelpNoteContent(header, intro, cleanSteps.ToArray(), footer);
        }

        private readonly struct CrewTokens
        {
            public readonly string Mechanic;
            public readonly string Engineer;
            public readonly string Captain;
            public readonly string Medic;
            public readonly string Security;
            public readonly string Assistant;
            public readonly string Player;
            public readonly string Submarine;

            public CrewTokens(
                string mechanic,
                string engineer,
                string captain,
                string medic,
                string security,
                string assistant,
                string player,
                string submarine)
            {
                Mechanic = mechanic;
                Engineer = engineer;
                Captain = captain;
                Medic = medic;
                Security = security;
                Assistant = assistant;
                Player = player;
                Submarine = submarine;
            }
        }

        private static CrewTokens ResolveCrewTokens(Character? repairer)
        {
            var crew = new List<CharacterInfo>(16);
            var seen = new HashSet<CharacterInfo>();

            try
            {
                CrewManager? crewManager = GameMain.GameSession?.CrewManager;
                if (crewManager != null)
                {
                    foreach (CharacterInfo? info in crewManager.GetCharacterInfos(includeReserveBench: false))
                    {
                        if (info != null && seen.Add(info))
                        {
                            crew.Add(info);
                        }
                    }
                }
            }
            catch (Exception)
            {
                // Ignora caso CrewManager não esteja inicializado na cena atual.
            }

            try
            {
                CharacterTeamType team = repairer != null ? repairer.TeamID : CharacterTeamType.Team1;
                foreach (Character c in Character.CharacterList)
                {
                    if (c == null || c.Removed || !c.IsHuman || c.TeamID != team || c.Info == null) continue;
                    if (seen.Add(c.Info))
                    {
                        crew.Add(c.Info);
                    }
                }
            }
            catch (Exception)
            {
                // Ignora falhas transitórias de lista durante transição de round.
            }

            string mechanic = FindCrewNameByJob(crew, JobMechanic, pickJunior: false)
                ?? GetLoc("rte.help.fallback.mechanic", "mechanic");
            string engineer = FindCrewNameByJob(crew, JobEngineer, pickJunior: false)
                ?? GetLoc("rte.help.fallback.engineer", "engineer");
            string captain = FindCrewNameByJob(crew, JobCaptain, pickJunior: false)
                ?? GetLoc("rte.help.fallback.captain", "the Captain");
            string medic = FindCrewNameByJob(crew, JobMedic, pickJunior: false)
                ?? GetLoc("rte.help.fallback.medic", "the Medic");
            string security = FindCrewNameByJob(crew, JobSecurity, pickJunior: false)
                ?? GetLoc("rte.help.fallback.security", "Security");
            string assistant = FindCrewNameByJob(crew, JobAssistant, pickJunior: true)
                ?? FindLowestExpCrewName(crew, repairer?.Info)
                ?? GetLoc("rte.help.fallback.assistant", "the rookie");

            string player = (!string.IsNullOrWhiteSpace(repairer?.Info?.DisplayName)
                ? repairer!.Info!.DisplayName
                : repairer?.Name)
                ?? GetLoc("rte.help.fallback.player", "crewman");

            string subName = repairer?.Submarine?.Info?.Name
                ?? GameMain.GameSession?.SubmarineInfo?.Name
                ?? GetLoc("rte.help.fallback.sub", "this sub");

            return new CrewTokens(mechanic, engineer, captain, medic, security, assistant, player, subName);
        }

        private static string? FindCrewNameByJob(List<CharacterInfo> crew, Identifier jobId, bool pickJunior)
        {
            CharacterInfo? best = null;
            int bestIndex = -1;

            for (int i = 0; i < crew.Count; i++)
            {
                CharacterInfo info = crew[i];
                Identifier? infoJobId = info.Job?.Prefab?.Identifier;
                if (!infoJobId.HasValue || infoJobId.Value != jobId) continue;
                if (string.IsNullOrWhiteSpace(info.DisplayName)) continue;

                if (best == null)
                {
                    best = info;
                    bestIndex = i;
                    continue;
                }

                if (pickJunior)
                {
                    if (info.ExperiencePoints < best.ExperiencePoints ||
                        (info.ExperiencePoints == best.ExperiencePoints && i > bestIndex))
                    {
                        best = info;
                        bestIndex = i;
                    }
                }
                else
                {
                    // Em campanha, maior XP e menor índice na lista representam o tripulante mais antigo.
                    if (info.ExperiencePoints > best.ExperiencePoints ||
                        (info.ExperiencePoints == best.ExperiencePoints && i < bestIndex))
                    {
                        best = info;
                        bestIndex = i;
                    }
                }
            }

            return best?.DisplayName;
        }

        private static string? FindLowestExpCrewName(List<CharacterInfo> crew, CharacterInfo? excludeSelf)
        {
            CharacterInfo? junior = null;
            for (int i = 0; i < crew.Count; i++)
            {
                CharacterInfo info = crew[i];
                if (info == excludeSelf || string.IsNullOrWhiteSpace(info.DisplayName)) continue;
                if (junior == null || info.ExperiencePoints < junior.ExperiencePoints)
                {
                    junior = info;
                }
            }
            return junior?.DisplayName;
        }

        private static string ApplyTokens(string text, in CrewTokens tokens)
        {
            if (string.IsNullOrEmpty(text) || text.IndexOf('{') < 0) return text;

            string result = ReplaceTokenIgnoreCase(text, "{mechanic}", tokens.Mechanic);
            result = ReplaceTokenIgnoreCase(result, "{engineer}", tokens.Engineer);
            result = ReplaceTokenIgnoreCase(result, "{captain}", tokens.Captain);
            result = ReplaceTokenIgnoreCase(result, "{medic}", tokens.Medic);
            result = ReplaceTokenIgnoreCase(result, "{security}", tokens.Security);
            result = ReplaceTokenIgnoreCase(result, "{assistant}", tokens.Assistant);
            result = ReplaceTokenIgnoreCase(result, "{player}", tokens.Player);
            result = ReplaceTokenIgnoreCase(result, "{sub}", tokens.Submarine);
            return result;
        }

        private static string ReplaceTokenIgnoreCase(string input, string token, string replacement)
        {
            if (input.IndexOf(token, StringComparison.OrdinalIgnoreCase) < 0) return input;
            return input.Replace(token, replacement, StringComparison.OrdinalIgnoreCase);
        }

        private static string GetLoc(string key, string fallback)
        {
            if (key.StartsWith("rte.", StringComparison.OrdinalIgnoreCase) &&
                TryGetFromModXml(key, out string xmlVal))
            {
                return xmlVal;
            }

            LocalizedString loc = TextManager.Get(key);
            if (loc.Loaded && !string.IsNullOrWhiteSpace(loc.Value))
            {
                return loc.Value;
            }

            if (TryGetFromModXml(key, out string xmlFallback))
            {
                return xmlFallback;
            }

            return fallback;
        }

        private static string GetOptionalLoc(string key)
        {
            if (key.StartsWith("rte.", StringComparison.OrdinalIgnoreCase) &&
                TryGetFromModXml(key, out string xmlVal))
            {
                return xmlVal.Trim();
            }

            LocalizedString loc = TextManager.Get(key);
            if (loc.Loaded && !string.IsNullOrWhiteSpace(loc.Value))
            {
                return loc.Value.Trim();
            }

            if (TryGetFromModXml(key, out string xmlFallback))
            {
                return xmlFallback.Trim();
            }

            return string.Empty;
        }

        private static bool TryGetFromModXml(string key, out string value)
        {
            EnsureLocalHelpXmlLoaded();
            if (_cachedLocalHelpStrings != null &&
                _cachedLocalHelpStrings.TryGetValue(key, out string? found) &&
                !string.IsNullOrWhiteSpace(found))
            {
                value = found;
                return true;
            }

            value = string.Empty;
            return false;
        }

        private static void EnsureLocalHelpXmlLoaded()
        {
            LanguageIdentifier currentLang = GameSettings.CurrentConfig.Language;
            if (_cachedLocalHelpStrings != null && _cachedXmlLang == currentLang) return;

            _cachedXmlLang = currentLang;
            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            try
            {
                string modRoot = PluginEntry.GetModRootDirectory();
                string englishPath = Path.Combine(modRoot, "Localization", "English", "English.xml");
                LoadHelpKeysFromXml(englishPath, map);

                string langName = currentLang.Value.Value ?? string.Empty;
                string? localizedPath = null;
                if (langName.IndexOf("Portuguese", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    localizedPath = Path.Combine(modRoot, "Localization", "Portuguese", "PT-BR.xml");
                }
                else if (langName.IndexOf("Russian", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    localizedPath = Path.Combine(modRoot, "Localization", "Russian", "Russian.xml");
                }

                if (!string.IsNullOrEmpty(localizedPath))
                {
                    LoadHelpKeysFromXml(localizedPath, map);
                }
            }
            catch (Exception ex)
            {
                ModLog.Warn($"Failed to load fallback help localization XML: {ex.Message}");
            }

            _cachedLocalHelpStrings = map;
        }

        private static void LoadHelpKeysFromXml(string path, Dictionary<string, string> target)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return;

            XDocument doc = XDocument.Load(path);
            XElement? root = doc.Root;
            if (root == null) return;

            foreach (XElement elem in root.Elements())
            {
                string key = elem.Name.LocalName;
                if (key.StartsWith("rte.", StringComparison.OrdinalIgnoreCase))
                {
                    target[key] = elem.Value;
                }
            }
        }

        private static string GetSlug(MinigameId id)
        {
            return id switch
            {
                MinigameId.Monitor_CalibrateSensors => "monitor_calibrate",
                MinigameId.Monitor_ReconnectCables => "monitor_cables",
                MinigameId.Nav_CalibrateGyroscope => "nav_gyroscope",
                MinigameId.Nav_AlignCoordinates => "nav_coordinates",
                MinigameId.Nav_ReconnectComponents => "nav_components",
                MinigameId.Dist_ReconnectWires => "dist_wires",
                MinigameId.Dist_TightenTerminals => "dist_terminals",
                MinigameId.Engine_ShaftSkillCheck => "engine_shaft_check",
                MinigameId.Engine_RefillOil => "engine_oil",
                MinigameId.SmallPump_PipeGrid5x5 => "spump_grid",
                MinigameId.LargePump_PipeGrid5x5 => "lpump_grid",
                MinigameId.LargePump_CleanFilter => "lpump_filter",
                MinigameId.Battery_BalanceCells => "bat_cells",
                MinigameId.O2_CalibrateMix => "o2_mix",
                MinigameId.O2_SealLeaks => "o2_seals",
                MinigameId.Reactor_Minesweeper => "rx_minesweeper",
                MinigameId.Reactor_PipeGrid7x7 => "rx_pipe",
                MinigameId.Door_WeldBreaches => "door_weld",
                MinigameId.Cabinet_Lockpick => "cab_lockpick",
                MinigameId.Loader_AlignFeeder => "ldr_feed",
                MinigameId.Loader_CalibrateTiming => "ldr_cal",
                MinigameId.Turret_InstallGears => "tur_gear",
                _ => "generic"
            };
        }

        private static string GetDefaultStepsFallback(MinigameId id)
        {
            return id switch
            {
                MinigameId.Engine_ShaftSkillCheck =>
                    "Press SPACE or click the red button when the cursor hits the green zone.|Repeat 5 times in a row to finish.",
                MinigameId.Engine_RefillOil =>
                    "Hold LMB or SPACE to tilt the jug and pour oil (hold SHIFT for slow pour).|Stop inside the MIN-MAX triangles on the sight glass and press the red button.",
                MinigameId.Reactor_PipeGrid7x7 =>
                    "Connect the IN tank to the OUT tank.|Left/right-click pipes to rotate (pinned tiles are fixed).",
                MinigameId.Reactor_Minesweeper =>
                    "Left-click to inspect cells; right-click to flag radiation hazards.|Clear every safe cell to complete the scan.",
                MinigameId.SmallPump_PipeGrid5x5 or MinigameId.LargePump_PipeGrid5x5 =>
                    "Rotate pipes (click or scroll) to link IN to OUT.|Press the red button once the flow connects.",
                MinigameId.LargePump_CleanFilter =>
                    "Hold LMB to spray and wash off at least 95% of the grime.|Press the red button to reseat the filter.",
                MinigameId.Battery_BalanceCells =>
                    "Use + and - to balance all 4 cells at 24.0V between the red arrows.|Click a bar to pause it; press the red button when all 4 LEDs are green.",
                MinigameId.O2_CalibrateMix =>
                    "Adjust both dials (drag/scroll; Shift for fine tune) until O2 is green and H2 < 4%.|Toggle the H2 Recombiner if needed, then press the red button.",
                MinigameId.O2_SealLeaks =>
                    "1) Scrape old gasket; 2) Spray off oil; 3) Seat new PTFE ring.|4) Torque all 4 bolts in an X pattern (opposite pairs); 5) Hold valve to 20 bar and release in green.",
                MinigameId.Nav_CalibrateGyroscope =>
                    "Zero out Torque, Pitch, and Roll with the dials (click the horizon to damp).|When all 3 LEDs turn green, press the red button.",
                MinigameId.Nav_AlignCoordinates =>
                    "Match both beacon ranges (B1/B2) using the scopes or +/- buttons.|Click where both arcs intersect on the radar, then press the red button.",
                MinigameId.Nav_ReconnectComponents =>
                    "Drag each chip into its matching socket.|Hold the iron to solder inside 183-228C (Shift = slower) and release before overheating.",
                MinigameId.Monitor_CalibrateSensors =>
                    "Match Amplitude, Frequency, and Phase sliders to the reference wave.|Press the red button to lock both calibration stages.",
                MinigameId.Monitor_ReconnectCables =>
                    "Drag each colored cable to its matching terminal.|Set the 120 Ohm switch if the signal rings, then press the red button.",
                MinigameId.Dist_ReconnectWires =>
                    "Connect every wire on the left to its matching terminal on the right.|Avoid short-circuiting mismatched terminals.",
                MinigameId.Dist_TightenTerminals =>
                    "Hold LMB on each terminal bolt in the highlighted order until full torque.|Keep the cursor steady so the screwdriver does not slip.",
                MinigameId.Door_WeldBreaches =>
                    "Hold LMB and weld along the crack to 90% Fill with at least 80% average Quality.|Use Scroll (or W/S) to keep the rod in the green zone and release to cool before the plate warps.",
                MinigameId.Cabinet_Lockpick =>
                    "Feel which pin lifts slowly with friction (loose pins spring up fast); hold LMB/W to lift it to the shear line and release.|Once all pins are set, click the cylinder tension wrench on the right to turn and open.",
                MinigameId.Loader_AlignFeeder =>
                    "1) Pull all 3 jammed shells out along their arrows; 2) Drag the new belt into the breech and index the pawl to green.|3) Pull the top charging handle to the rear stop, then press the red button.",
                MinigameId.Loader_CalibrateTiming =>
                    "Adjust Pulse and Timing dials (drag or scroll; SHIFT = fine) until both the Impulse meter and Sync bar sit in their target zones.|Press the red button once both LEDs turn green.",
                MinigameId.Turret_InstallGears =>
                    "Pick the right path (top = CW; bottom = CCW) and fit matching gears onto those shafts without collisions.|Do not bridge both paths at once; once the turret spins in the target direction, press the red button.",
                _ => "Follow the panel indicators to complete the repair."
            };
        }
    }
}
#endif
