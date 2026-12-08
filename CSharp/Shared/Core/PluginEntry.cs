using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Barotrauma;
using HarmonyLib;
using RepairTasksEvolved.Compatibility;
using RepairTasksEvolved.Config;
using RepairTasksEvolved.Networking;
using RepairTasksEvolved.Server;
#if CLIENT
using RepairTasksEvolved.Client;
#endif

namespace RepairTasksEvolved.Core
{
    /// <summary>
    /// Ponto de entrada principal do mod (Cliente e Servidor).
    /// Gerencia ciclo de vida, patches Harmony, rede, comandos e controladores de sessão.
    /// </summary>
    public sealed class PluginEntry : IAssemblyPlugin
    {
        public const string HarmonyId = "com.repairtasksevolved.mod";

        public static PluginEntry? Instance { get; private set; }

        public SessionManager Sessions { get; } = new SessionManager();
        public ModNetworkHandler Network { get; } = new ModNetworkHandler();
        public ServerSessionController ServerController { get; } = new ServerSessionController();
        public ClientHandshakeGuard HandshakeGuard { get; } = new ClientHandshakeGuard();

#if CLIENT
        public ClientSessionController ClientController { get; } = new ClientSessionController();
#endif

        private Harmony? _harmony;
        private readonly ModConsoleCommands _commands = new ModConsoleCommands();

        public void Initialize()
        {
            Instance = this;
            ModSettings.Load();
            NeurotraumaBridge.DetectLoadedPackages();

            ApplyHarmonyPatches();
            _commands.Register();
            Network.RegisterReceivers();

#if CLIENT
            ClientController.Initialize();
#endif

            DebugConsole.NewMessage(
                "[RepairTasksEvolved] Initialized (Engineering Minigames Ready).",
                Microsoft.Xna.Framework.Color.Cyan);
        }

        public void OnLoadCompleted()
        {
            NeurotraumaBridge.DetectLoadedPackages();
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
#endif
            Network.UnregisterReceivers();
            _commands.Unregister();
            UnpatchHarmony();
            Sessions.Clear();
            HandshakeGuard.Reset();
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
        /// </summary>
        public static string GetModRootDirectory()
        {
            ContentPackage? pkg = ContentPackageManager.EnabledPackages.All.FirstOrDefault(p =>
                p != null &&
                (p.Name.Equals("Repair Tasks Evolved", StringComparison.OrdinalIgnoreCase) ||
                 p.Name.Contains("RepairTasksEvolved", StringComparison.OrdinalIgnoreCase)));

            if (pkg != null && !string.IsNullOrEmpty(pkg.Dir))
            {
                return pkg.Dir;
            }

            return Path.Combine("LocalMods", "RepairTasksEvolved");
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
                DebugConsole.ThrowError($"[RepairTasksEvolved] Harmony patching error: {ex}");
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
                DebugConsole.ThrowError($"[RepairTasksEvolved] Harmony unpatch error: {ex}");
            }
        }
    }

    /// <summary>
    /// Patch dinâmico do loop principal do jogo (FixedUpdate do GameMain ou Update herdado de Game).
    /// </summary>
    [HarmonyPatch]
    internal static class GameMainUpdatePatch
    {
        private static DateTime _lastTickUtc = DateTime.UtcNow;
#if CLIENT
        private static object? _lastClientInstance;
        private static float _helloRetryTimer;
#endif

        [HarmonyTargetMethod]
        private static MethodBase? TargetMethod()
        {
            MethodInfo? fixedUpdate = AccessTools.Method(typeof(GameMain), "FixedUpdate");
            if (fixedUpdate != null)
            {
                return fixedUpdate;
            }

#if CLIENT
            return typeof(Microsoft.Xna.Framework.Game).GetMethod(
                "Update",
                BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
#else
            return AccessTools.Method(typeof(GameMain), "Update");
#endif
        }

        [HarmonyPostfix]
        private static void Postfix()
        {
            DateTime now = DateTime.UtcNow;
            float dt = (float)Math.Clamp((now - _lastTickUtc).TotalSeconds, 0.001, 0.25);
            _lastTickUtc = now;

#if CLIENT
            PluginEntry? plugin = PluginEntry.Instance;
            if (!ReferenceEquals(GameMain.Client, _lastClientInstance))
            {
                _lastClientInstance = GameMain.Client;
                _helloRetryTimer = 0f;
                plugin?.Network.ResetHandshakeState();
                if (GameMain.Client != null)
                {
                    plugin?.Network.SendClientHello();
                }
            }
            else if (GameMain.Client != null && plugin != null && !plugin.Network.IsClientHandshakeAcknowledged)
            {
                _helloRetryTimer += dt;
                if (_helloRetryTimer >= 1.5f)
                {
                    _helloRetryTimer = 0f;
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
            if (plugin == null) return;

            plugin.Sessions.Clear();
#if CLIENT
            plugin.ClientController.ResetForRound();
            plugin.Network.SendClientHello();
#endif
        }
    }
}