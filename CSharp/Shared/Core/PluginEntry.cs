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
using RepairTasksEvolved.Client.Minigames.Implementations.LargePump;
using RepairTasksEvolved.Client.Minigames.Implementations.NavigationTerminal;
using RepairTasksEvolved.Client.Minigames.Implementations.OxygenGenerator;
using RepairTasksEvolved.Client.Minigames.Implementations.PowerDistributor;
using RepairTasksEvolved.Client.Minigames.Implementations.Reactor;
using RepairTasksEvolved.Client.Minigames.Implementations.StatusMonitor;
using RepairTasksEvolved.Client.UI;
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
        private readonly ModConsoleCommands _commands = new ModConsoleCommands();

        public void Initialize()
        {
            Instance = this;
            _cachedModRootDir = null;

            ModSettings.Load();

            ApplyHarmonyPatches();
            _commands.Register();
            Network.RegisterReceivers();

#if CLIENT
            ClientController.Initialize();
#endif

            ModLog.Info("Initialized (Engineering Minigames Ready).");
        }

        public void OnLoadCompleted()
        {
            _cachedModRootDir = null;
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
            ClientController.Dispose();
            CompactOverlayFrame.ResetStaticCaches();
            CableRenderHelpers.DisposeCachedTextures();
            MinigameRenderHelpers.DisposeCachedTextures();
            BatteryBalanceCellsMinigame.ResetStaticCaches();
            DistTightenTerminalsMinigame.ResetStaticCaches();
            LargePumpCleanFilterMinigame.DisposeStaticTextures();
            MonitorCalibrateSensorsMinigame.ResetStaticCaches();
            NavAlignCoordinatesMinigame.DisposeStaticTextures();
            NavCalibrateGyroscopeMinigame.DisposeStaticTextures();
            NavReconnectComponentsMinigame.DisposeStaticTextures();
            O2SealLeaksMinigame.DisposeStaticTextures();
            ReactorMinesweeperMinigame.DisposeStaticTextures();
            SharedTextureCache.DisposeAll();
#endif
            Network.UnregisterReceivers();
            _commands.Unregister();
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
            if (!string.IsNullOrEmpty(_cachedModRootDir))
            {
                return _cachedModRootDir;
            }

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
#if CLIENT
        private const int MaxFastHelloRetries = 5;
        private const int MaxTotalHelloRetries = 8;
        private const float SlowHelloRetryIntervalSeconds = 10.0f;

        private static object? _lastClientInstance;
        private static float _helloRetryTimer;
        private static int _helloRetryCount;
#endif

        internal static void ResetState()
        {
            _lastTickTimestamp = 0;
#if CLIENT
            _lastClientInstance = null;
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

#if CLIENT
            PluginEntry? plugin = PluginEntry.Instance;
            if (!ReferenceEquals(GameMain.Client, _lastClientInstance))
            {
                _lastClientInstance = GameMain.Client;
                _helloRetryTimer = 0f;
                _helloRetryCount = 0;
                plugin?.Network.ResetHandshakeState();
                if (GameMain.Client != null)
                {
                    plugin?.Network.SendClientHello();
                }
            }
            else if (GameMain.Client != null &&
                     plugin != null &&
                     !plugin.Network.IsClientHandshakeAcknowledged &&
                     _helloRetryCount < MaxTotalHelloRetries)
            {
                _helloRetryTimer += dt;
                float interval = _helloRetryCount < MaxFastHelloRetries
                    ? ModConstants.ClientHelloRetryIntervalSeconds
                    : SlowHelloRetryIntervalSeconds;
                if (_helloRetryTimer >= interval)
                {
                    _helloRetryTimer = 0f;
                    _helloRetryCount++;
                    plugin.Network.SendClientHello();
                }
            }

            if (GameMain.Instance?.Paused == true)
            {
                return;
            }
#endif

            PluginEntry.Instance?.OnGameTick(dt);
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
            if (plugin == null)
            {
                return;
            }

            plugin.Sessions.Clear();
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
            if (plugin == null)
            {
                return;
            }

            plugin.Sessions.Clear();
            plugin.HandshakeGuard.Reset();
#if CLIENT
            plugin.ClientController.ResetForRound();
#endif
        }
    }
}