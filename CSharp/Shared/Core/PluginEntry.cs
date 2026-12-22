using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Barotrauma;
using HarmonyLib;
using RepairTasksEvolved.Config;
using RepairTasksEvolved.Networking;
using RepairTasksEvolved.Server;
#if CLIENT
using RepairTasksEvolved.Client;
using RepairTasksEvolved.Client.Minigames.Implementations.Battery;
using RepairTasksEvolved.Client.Minigames.Implementations.Cabinet;
using RepairTasksEvolved.Client.Minigames.Implementations.Door;
using RepairTasksEvolved.Client.Minigames.Implementations.Engine;
using RepairTasksEvolved.Client.Minigames.Implementations.LargePump;
using RepairTasksEvolved.Client.Minigames.Implementations.NavigationTerminal;
using RepairTasksEvolved.Client.Minigames.Implementations.OxygenGenerator;
using RepairTasksEvolved.Client.Minigames.Implementations.PowerDistributor;
using RepairTasksEvolved.Client.Minigames.Implementations.Reactor;
using RepairTasksEvolved.Client.Minigames.Implementations.StatusMonitor;
using RepairTasksEvolved.Client.Minigames.Implementations.Turret;
using RepairTasksEvolved.Client.Minigames.Implementations.TurretLoader;
using RepairTasksEvolved.Client.UI;
using RepairTasksEvolved.UI;
#endif

namespace RepairTasksEvolved.Core
{
    /// <summary>
    /// Ponto de entrada principal do mod (Cliente e Servidor).
    /// Gerencia ciclo de vida, patches Harmony, rede, comandos e controladores de sessão.
    /// </summary>
    public sealed class PluginEntry : IAssemblyPlugin
    {
        public const string HarmonyId = ModConstants.HarmonyId;

        public static PluginEntry? Instance { get; private set; }

        public SessionManager Sessions { get; } = new SessionManager();
        public ModNetworkHandler Network { get; } = new ModNetworkHandler();
        public ServerSessionController ServerController { get; } = new ServerSessionController();
        public ClientHandshakeGuard HandshakeGuard { get; } = new ClientHandshakeGuard();

#if CLIENT
        public ClientSessionController ClientController { get; } = new ClientSessionController();
#endif

        private static string? _cachedModRootDir;
        private Harmony? _harmony;
        private ModConsoleCommands? _commands;

        public void Initialize()
        {
            Instance = this;
            _cachedModRootDir = null;

            try
            {
                ModSettings.Load();

                ApplyHarmonyPatches();
                _commands = new ModConsoleCommands();
                _commands.Register();
                Network.EnsureReceiversRegistered();

#if CLIENT
                ClientController.Initialize();
#endif

                ModLog.Info("Initialized (Engineering Minigames Ready).");
            }
            catch (MemberAccessException ex)
            {
                ModLog.Error(
                    "Initialization blocked by MemberAccessException (commonly caused by another C# mod declaring a public IgnoresAccessChecksToAttribute shim; place Repair Tasks Evolved ABOVE conflicting C# mods in the load order)",
                    ex);
            }
            catch (Exception ex)
            {
                ModLog.Error("Unexpected error during plugin initialization", ex);
            }
        }

        public void OnLoadCompleted()
        {
            _cachedModRootDir = null;
            Network.EnsureReceiversRegistered();
#if CLIENT
            Network.SendClientHello();
#endif
        }

        public void PreInitPatching()
        {
        }

        public void Dispose()
        {
#if CLIENT
            ModSettingsMenu.Close();
            ClientController.Dispose();
            CompactOverlayFrame.ResetStaticCaches();
            ServerLobbySettingsPatch.ResetStaticCaches();
            CableRenderHelpers.DisposeCachedTextures();
            MinigameRenderHelpers.DisposeCachedTextures();
            BatteryBalanceCellsMinigame.ResetStaticCaches();
            CabinetLockpickMinigame.DisposeStaticTextures();
            DistTightenTerminalsMinigame.ResetStaticCaches();
            LargePumpCleanFilterMinigame.DisposeStaticTextures();
            MonitorCalibrateSensorsMinigame.ResetStaticCaches();
            NavAlignCoordinatesMinigame.DisposeStaticTextures();
            NavCalibrateGyroscopeMinigame.DisposeStaticTextures();
            NavReconnectComponentsMinigame.DisposeStaticTextures();
            O2SealLeaksMinigame.DisposeStaticTextures();
            ReactorMinesweeperMinigame.DisposeStaticTextures();
            DoorRenderAtlas.DisposeStaticTextures();
            EngineRefillOilMinigame.DisposeStaticTextures();
            LoaderAlignFeederMinigame.DisposeStaticTextures();
            LoaderCalibrateTimingMinigame.DisposeStaticTextures();
            TurretGearAtlas.DisposeStaticTextures();
            SharedTextureCache.DisposeAll();
#endif
            Network.UnregisterReceivers();
            _commands?.Unregister();
            _commands = null;
            UnpatchHarmony();
            Sessions.Clear();
            HandshakeGuard.Reset();
            GameMainUpdatePatch.ResetState();
            _cachedModRootDir = null;
            Instance = null;
        }

        internal void OnGameTick(float deltaTime)
        {
            ServerController.Update(deltaTime);
            HandshakeGuard.Update(deltaTime);
#if CLIENT
            ClientController.Update(deltaTime);
#endif
        }

        /// <summary>
        /// Resolve o diretório raiz do pacote do mod no Workshop ou em LocalMods.
        /// Faz cache somente quando o pacote real é localizado em EnabledPackages.
        /// </summary>
        public static string GetModRootDirectory()
        {
            if (!string.IsNullOrEmpty(_cachedModRootDir)) return _cachedModRootDir;

            ContentPackage? pkg = ContentPackageManager.EnabledPackages.All.FirstOrDefault(p =>
                p != null &&
                !string.IsNullOrEmpty(p.Name) &&
                (p.Name.Equals(ModConstants.ModName, StringComparison.OrdinalIgnoreCase) ||
                 p.Name.Contains(ModConstants.ModDirectoryFallback, StringComparison.OrdinalIgnoreCase)));

            if (pkg != null && !string.IsNullOrEmpty(pkg.Dir))
            {
                _cachedModRootDir = pkg.Dir;
                return pkg.Dir;
            }

            return Path.Combine("LocalMods", ModConstants.ModDirectoryFallback);
        }

        private void ApplyHarmonyPatches()
        {
            try
            {
                _harmony = new Harmony(HarmonyId);
                _harmony.PatchAll(typeof(PluginEntry).Assembly);
            }
            catch (Exception ex)
            {
                ModLog.Error("Harmony patching error", ex);
            }
        }

        private void UnpatchHarmony()
        {
            try
            {
                _harmony?.UnpatchSelf();
                _harmony = null;
            }
            catch (Exception ex)
            {
                ModLog.Error("Harmony unpatch error", ex);
            }
        }
    }

    /// <summary>
    /// Patch dinâmico do loop principal do jogo (FixedUpdate do GameMain ou Update herdado de Game).
    /// </summary>
    [HarmonyPatch]
    internal static class GameMainUpdatePatch
    {
        private static long _lastTickTimestamp;
#if SERVER
        private static object? _lastServerInstance;
#endif
#if CLIENT
        private const int MaxFastHelloRetries = 5;
        private const float SlowHelloRetryIntervalSeconds = 10.0f;

        private static object? _lastClientInstance;
        private static bool _wasClientReadyForHello;
        private static float _helloRetryTimer;
        private static int _helloRetryCount;
#endif

        internal static void ResetState()
        {
            _lastTickTimestamp = 0;
#if SERVER
            _lastServerInstance = null;
#endif
#if CLIENT
            _lastClientInstance = null;
            _wasClientReadyForHello = false;
            _helloRetryTimer = 0f;
            _helloRetryCount = 0;
#endif
        }

        [HarmonyTargetMethod]
        private static MethodBase? TargetMethod()
        {
            MethodInfo? fixedUpdate = AccessTools.Method(typeof(GameMain), "FixedUpdate");
            if (fixedUpdate != null)
            {
                return fixedUpdate;
            }

#if CLIENT
            MethodInfo? gameUpdate = typeof(Microsoft.Xna.Framework.Game).GetMethod(
                "Update",
                BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            if (gameUpdate == null)
            {
                ModLog.Warn("Could not resolve GameMain.FixedUpdate or Game.Update for tick patch.");
            }

            return gameUpdate;
#else
            MethodInfo? serverUpdate = AccessTools.Method(typeof(GameMain), "Update");
            if (serverUpdate == null)
            {
                ModLog.Warn("Could not resolve GameMain.FixedUpdate or GameMain.Update for tick patch.");
            }

            return serverUpdate;
#endif
        }

        [HarmonyPostfix]
        private static void Postfix()
        {
            float dt = MonotonicClock.ComputeClampedDelta(
                ref _lastTickTimestamp,
                ModConstants.MinFrameDeltaSeconds,
                ModConstants.MaxFrameDeltaSeconds);

            PluginEntry? plugin = PluginEntry.Instance;
#if SERVER
            if (!ReferenceEquals(GameMain.Server, _lastServerInstance))
            {
                _lastServerInstance = GameMain.Server;
                if (plugin != null)
                {
                    plugin.Sessions.Clear();
                    plugin.HandshakeGuard.Reset();
                    plugin.Network.ResetServerRateLimits();
                    if (GameMain.Server != null)
                    {
                        plugin.Network.EnsureReceiversRegistered();
                    }
                }
            }
#endif
#if CLIENT
            if (!ReferenceEquals(GameMain.Client, _lastClientInstance))
            {
                _lastClientInstance = GameMain.Client;
                _wasClientReadyForHello = false;
                _helloRetryTimer = 0f;
                _helloRetryCount = 0;
                plugin?.Network.ResetHandshakeState();
                if (GameMain.Client != null)
                {
                    plugin?.Network.EnsureReceiversRegistered();
                }
            }

            if (GameMain.Client != null && plugin != null)
            {
                bool clientReady = Screen.Selected == GameMain.NetLobbyScreen || Screen.Selected == GameMain.GameScreen;
                if (clientReady && !_wasClientReadyForHello)
                {
                    _wasClientReadyForHello = true;
                    _helloRetryTimer = 0f;
                    _helloRetryCount = 0;
                    plugin.Network.EnsureReceiversRegistered();
                    plugin.Network.SendClientHello();
                }
                else if (clientReady && !plugin.Network.IsClientHandshakeAcknowledged)
                {
                    _helloRetryTimer += dt;
                    float interval = _helloRetryCount < MaxFastHelloRetries
                        ? ModConstants.ClientHelloRetryIntervalSeconds
                        : SlowHelloRetryIntervalSeconds;
                    if (_helloRetryTimer >= interval)
                    {
                        _helloRetryTimer = 0f;
                        if (_helloRetryCount < MaxFastHelloRetries) _helloRetryCount++;
                        plugin.Network.EnsureReceiversRegistered();
                        plugin.Network.SendClientHello();
                    }
                }
            }

            if (GameMain.Instance?.Paused == true)
            {
                return;
            }
#endif

            plugin?.OnGameTick(dt);
        }
    }

    /// <summary>
    /// Limpa sessões ativas e reenvia handshake no início de cada rodada.
    /// </summary>
    [HarmonyPatch]
    internal static class RoundStartCleanupPatch
    {
        [HarmonyTargetMethods]
        private static IEnumerable<MethodBase> TargetMethods()
        {
            return typeof(GameSession)
                .GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                .Where(m => m.Name == nameof(GameSession.StartRound));
        }

        [HarmonyPostfix]
        private static void Postfix()
        {
            PluginEntry? plugin = PluginEntry.Instance;
            if (plugin == null) return;

            plugin.Sessions.Clear();
            plugin.Network.EnsureReceiversRegistered();
#if CLIENT
            plugin.ClientController.ResetForRound();
            plugin.Network.SendClientHello();
#endif
        }
    }

    /// <summary>
    /// Limpa sessões ativas e overlays ao encerrar uma rodada (retorno ao lobby/menu).
    /// </summary>
    [HarmonyPatch]
    internal static class RoundEndCleanupPatch
    {
        [HarmonyTargetMethods]
        private static IEnumerable<MethodBase> TargetMethods()
        {
            return typeof(GameSession)
                .GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                .Where(m => m.Name == nameof(GameSession.EndRound));
        }

        [HarmonyPostfix]
        private static void Postfix()
        {
            PluginEntry? plugin = PluginEntry.Instance;
            if (plugin == null) return;

            // Não reseta HandshakeGuard no fim do round: clientes continuam conectados no lobby
            // e clientes desconectados já são removidos automaticamente em ClientHandshakeGuard.Update.
            plugin.Sessions.Clear();
#if CLIENT
            plugin.ClientController.ResetForRound();
#endif
        }
    }
}
