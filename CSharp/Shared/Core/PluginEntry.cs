using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Barotrauma;
using HarmonyLib;
using RepairTasksEvolved.Compatibility;
using RepairTasksEvolved.Config;
using RepairTasksEvolved.Networking;
using RepairTasksEvolved.Patches;
using RepairTasksEvolved.Server;

namespace RepairTasksEvolved.Core
{
    public sealed partial class PluginEntry : IAssemblyPlugin
    {
        public static PluginEntry? Instance { get; private set; }

        public SessionManager Sessions { get; } = new SessionManager();
        public ModNetworkHandler Network { get; } = new ModNetworkHandler();
        public ServerSessionController ServerController { get; } = new ServerSessionController();
        public ClientHandshakeGuard HandshakeGuard { get; } = new ClientHandshakeGuard();

        private readonly HarmonyBootstrap _harmony = new HarmonyBootstrap();
        private readonly ModConsoleCommands _commands = new ModConsoleCommands();

        public void Initialize()
        {
            Instance = this;
            ModSettings.Load();
            NeurotraumaBridge.DetectLoadedPackages();

            _harmony.ApplyAll();
            _commands.Register();
            Network.RegisterReceivers();

            InitializeShared();
#if SERVER
            InitializeServer();
#endif
#if CLIENT
            InitializeClient();
#endif
            DebugConsole.NewMessage("[RepairTasksEvolved] Initialized (16 Engineering Minigames Ready).", Microsoft.Xna.Framework.Color.Cyan);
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
            DisposeClient();
#endif
#if SERVER
            DisposeServer();
#endif
            DisposeShared();
            Network.UnregisterReceivers();
            _commands.Unregister();
            _harmony.UnpatchAll();
            Sessions.Clear();
            HandshakeGuard.Reset();
            Instance = null;
        }

        internal void OnGameTick(float deltaTime)
        {
            ServerController.Update(deltaTime);
            HandshakeGuard.Update(deltaTime);
#if CLIENT
            UpdateClient(deltaTime);
#endif
        }

        partial void InitializeShared();
        partial void DisposeShared();

#if SERVER
        partial void InitializeServer();
        partial void DisposeServer();
#endif

#if CLIENT
        partial void InitializeClient();
        partial void UpdateClient(float deltaTime);
        partial void DisposeClient();
#endif
    }

    [HarmonyPatch(typeof(GameMain), nameof(GameMain.Update))]
    internal static class GameMainUpdatePatch
    {
        private static DateTime _lastTickUtc = DateTime.UtcNow;
#if CLIENT
        private static object? _lastClientInstance;
        private static float _helloRetryTimer;
#endif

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