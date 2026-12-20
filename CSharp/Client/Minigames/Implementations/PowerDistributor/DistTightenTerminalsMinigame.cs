#if CLIENT
using System;
using System.IO;
using System.Linq;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using RepairTasksEvolved.Client.UI;
using RepairTasksEvolved.Core;

namespace RepairTasksEvolved.Client.Minigames.Implementations.PowerDistributor
{
    /// <summary>
    /// Minigame SoftStarter Heatsink Installation: fixa o conjunto SSR + dissipador
    /// na placa traseira dentro do painel elétrico usando sequência cruzada 1 -> 3 -> 2 -> 4.
    /// </summary>
    public sealed class DistTightenTerminalsMinigame : RepairMinigameBase, IDisposable
    {
        private enum PendingVisualState : byte
        {
            None = 0,
            SuccessFlash = 1,
            FailureFlash = 2
        }

        // Numeração dos cantos no sentido horário:
        // 0 = Parafuso 1 (Sup-Esq)
        // 1 = Parafuso 2 (Sup-Dir)
        // 2 = Parafuso 3 (Inf-Dir)
        // 3 = Parafuso 4 (Inf-Esq)
        // Ordem cruzada em X: 1 -> 3 -> 2 -> 4
        private static readonly int[] CrossOrder = { 0, 2, 1, 3 };

        // Frações relativas ao retângulo do corpo do SsrHeatsinkAssembly.png (1136x848 em 1536x1024),
        // ajustadas horizontalmente para o centro exato dos 4 furos das orelhas.
        private static readonly Vector2[] NormalizedBoltOffsets =
        {
            new Vector2(0.0693f, 0.0943f), // #1 Sup-Esq
            new Vector2(0.9307f, 0.0943f), // #2 Sup-Dir
            new Vector2(0.9307f, 0.9340f), // #3 Inf-Dir
            new Vector2(0.0693f, 0.9340f), // #4 Inf-Esq
        };

        // Região normalizada do corpo do conjunto dentro do canvas completo do PNG
        private const float BodyNormX0 = 0.1302f;
        private const float BodyNormW = 0.7396f;
        private const float BodyNormY0 = 0.0918f;
        private const float BodyNormH = 0.8281f;
        private const float BodyAspect = 1136f / 848f;

        // Durações das animações
        private const float BoltFinishAnimDuration = 0.44f;
        private const float BoltAppearAnimDuration = 0.28f;
        private const float SeatingPulseDuration = 0.34f;
        private const float CrossTraceDuration = 0.55f;
        private const float ToolRecoilDuration = 0.18f;
        private const float SuccessFlashDuration = 0.55f;
        private const float FailureFlashDuration = 0.62f;
        private const int MaxSparks = 36;

        // Permite falhar ao clicar em uma orelha vazia fora da sequência cruzada.
        private const bool AllowOutOfOrderHoleFail = true;

        private static GraphicsDevice? _cachedDevice;
        private static bool _assetsAttempted;
        private static Texture2D? _cachedPanelTexture;
        private static Texture2D? _cachedHeatsinkTexture;
        private static Texture2D? _cachedScrewdriverTex1;
        private static Texture2D? _cachedScrewdriverTex2;
        private static Vector2 _screwdriverOrigin1;
        private static Vector2 _screwdriverOrigin2;
        private static Sprite? _cachedStyleScrewSprite;
        private static bool _fallbackScrewCreated;

        private readonly float[] _decorativeMaxTorqueNm = new float[4];
        private readonly float[] _boltProgress = new float[4];     // 0.0 (solto) -> 1.0 (torque nominal)
        private readonly bool[] _boltCompleted = new bool[4];
        private readonly float[] _boltSeatAnim = new float[4];     // Profundidade visual suavizada
        private readonly float[] _boltFinishTimer = new float[4];  // Contagem regressiva do lock-in
        private readonly float[] _boltAppearTimer = new float[4];  // Contagem regressiva do drop-in
        private readonly Vector2[] _boltCenters = new Vector2[4];
        private readonly CableRenderHelpers.SparkParticle[] _sparks = new CableRenderHelpers.SparkParticle[MaxSparks];

        // Cache simples para evitar alocações de string por frame
        private readonly string[] _cachedBoltLabels = new string[4];
        private readonly int[] _cachedBoltLabelKeys = new int[4];
        private string _cachedStatusText = string.Empty;
        private int _cachedStatusKey = int.MinValue;
        private string _cachedHeaderText = string.Empty;
        private int _cachedHeaderKey = int.MinValue;

        private PendingVisualState _visualState;
        private float _visualStateTimer;
        private int _failedBoltIndex = -1;
        private int _lastCompletedBolt = -1;

        private int _sequenceStep; // 0..3 apontando para CrossOrder[_sequenceStep]
        private int _activeBolt = -1;
        private bool _spaceHoldingBolt;
        private bool _spaceLockUntilRelease;

        private float _screwdriverTwistTime;
        private float _ratchetTickAccumulator;
        private float _toolRecoilTimer;
        private float _toolAnimPhase;
        private Vector2 _smoothedToolPos;
        private bool _toolPosInitialized;

        private float _seatingVisualProgress; // 0.0 (solto) -> 1.0 (assentado na placa)
        private float _seatingPulseTimer;
        private float _crossTraceTimer;
        private float _animTime;
        private bool _cursorHiddenByMinigame;

        protected override void OnInitialize()
        {
            EnsureAssetsLoaded();

            float[] nominalTorques = { 22.0f, 24.5f, 23.5f, 25.0f };
            int offset = Rng.Next(0, 4);

            for (int i = 0; i < 4; i++)
            {
                _decorativeMaxTorqueNm[i] = nominalTorques[(i + offset) % 4];
                _boltProgress[i] = 0f;
                _boltCompleted[i] = false;
                _boltSeatAnim[i] = 0f;
                _boltFinishTimer[i] = 0f;
                _boltAppearTimer[i] = 0f;
                _cachedBoltLabels[i] = string.Empty;
                _cachedBoltLabelKeys[i] = int.MinValue;
            }

            for (int i = 0; i < MaxSparks; i++)
            {
                _sparks[i].Life = 0f;
            }

            _visualState = PendingVisualState.None;
            _visualStateTimer = 0f;
            _failedBoltIndex = -1;
            _lastCompletedBolt = -1;

            _sequenceStep = 0;
            _activeBolt = -1;
            _spaceHoldingBolt = false;
            _spaceLockUntilRelease = false;

            _screwdriverTwistTime = 0f;
            _ratchetTickAccumulator = 0f;
            _toolRecoilTimer = 0f;
            _toolAnimPhase = 0f;
            _toolPosInitialized = false;

            _seatingVisualProgress = 0f;
            _seatingPulseTimer = 0f;
            _crossTraceTimer = 0f;
            _animTime = 0f;
            _cursorHiddenByMinigame = false;

            _cachedStatusKey = int.MinValue;
            _cachedHeaderKey = int.MinValue;

            // Primeiro parafuso entra suavemente ao abrir o painel
            _boltAppearTimer[CrossOrder[0]] = BoltAppearAnimDuration;

            UpdateStatusReadout();
        }

        public override bool ShouldHideDefaultCursor(Rectangle canvasRect, Vector2 mousePos)
        {
            bool hasTool = (_cachedScrewdriverTex1 != null && !_cachedScrewdriverTex1.IsDisposed) ||
                           (_cachedScrewdriverTex2 != null && !_cachedScrewdriverTex2.IsDisposed);
            return hasTool && PendingOutcome == null && canvasRect.Contains(mousePos);
        }

        private static void EnsureAssetsLoaded()
        {
            GraphicsDevice? gd = GameMain.Instance?.GraphicsDevice;
            if (gd != null && !gd.IsDisposed && !ReferenceEquals(_cachedDevice, gd))
            {
                // Se o GraphicsDevice mudou/resetou, invalida o cache para recarregar texturas válidas.
                _cachedDevice = gd;
                _assetsAttempted = false;
                _cachedPanelTexture = null;
                _cachedHeatsinkTexture = null;
                _cachedScrewdriverTex1 = null;
                _cachedScrewdriverTex2 = null;
            }

            if (!_assetsAttempted)
            {
                _assetsAttempted = true;
                string modRoot = ResolveModRootDirectory();

                string? panelPath = FindTextureFile(
                    modRoot,
                    "ElectricPanelOpenedCropped.png",
                    "ElectricPanelOpenedCropped.jpg",
                    "ElectricPanelOpened.png");
                if (!string.IsNullOrEmpty(panelPath) && File.Exists(panelPath))
                {
                    try
                    {
                        _cachedPanelTexture = TextureLoader.FromFile(panelPath, compress: false);
                    }
                    catch (Exception ex)
                    {
                        DebugConsole.ThrowError($"[RepairTasksEvolved] Failed to load panel texture '{panelPath}': {ex.Message}");
                    }
                }

                string? heatsinkPath = FindTextureFile(modRoot, "SsrHeatsinkAssembly.png");
                if (!string.IsNullOrEmpty(heatsinkPath) && File.Exists(heatsinkPath))
                {
                    _cachedHeatsinkTexture = LoadAndCleanHeatsinkTexture(heatsinkPath);
                }

                string? screwPath1 = FindTextureFile(modRoot, "Screwdriver.png", "Screwdriver_2.png");
                string? screwPath2 = FindTextureFile(modRoot, "Screwdriver2.png", "Screwdriver2_2.png");

                if (gd != null && !gd.IsDisposed)
                {
                    _cachedScrewdriverTex1 = LoadCursorSpriteWithTipOrigin(gd, screwPath1, out _screwdriverOrigin1);
                    _cachedScrewdriverTex2 = LoadCursorSpriteWithTipOrigin(gd, screwPath2, out _screwdriverOrigin2);
                }
            }

            if (_cachedStyleScrewSprite == null)
            {
                _cachedStyleScrewSprite = ResolveScrewSpriteFromStyleXml();
            }
        }

        private static string ResolveModRootDirectory()
        {
            string primary = PluginEntry.GetModRootDirectory();
            if (!string.IsNullOrEmpty(primary) &&
                File.Exists(Path.Combine(primary, "Sprites", "PowerDistributor", "SsrHeatsinkAssembly.png")))
            {
                return primary;
            }

            try
            {
                foreach (ContentPackage pkg in ContentPackageManager.EnabledPackages.All)
                {
                    if (pkg == null) continue;
                    string? dir = !string.IsNullOrEmpty(pkg.Dir)
                        ? pkg.Dir
                        : (!string.IsNullOrEmpty(pkg.Path) ? Path.GetDirectoryName(Path.GetFullPath(pkg.Path)) : null);

                    if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) continue;

                    if (File.Exists(Path.Combine(dir, "Sprites", "PowerDistributor", "SsrHeatsinkAssembly.png")) ||
                        File.Exists(Path.Combine(dir, "CSharp", "Client", "Minigames", "Implementations", "PowerDistributor", "DistTightenTerminalsMinigame.cs")))
                    {
                        return dir;
                    }
                }
            }
            catch
            {
            }

            return primary;
        }

        private static string? FindTextureFile(string modRoot, params string[] fileNames)
        {
            if (string.IsNullOrEmpty(modRoot) || !Directory.Exists(modRoot))
            {
                return null;
            }

            string[] preferredFolders =
            {
                Path.Combine("Sprites", "PowerDistributor"),
                Path.Combine("Sprites", "Items"),
                Path.Combine("Sprites", "Cursors"),
                Path.Combine("Sprites", "Tools"),
                Path.Combine("Sprites", "UI"),
                Path.Combine("Sprites", "Common"),
                "Sprites"
            };

            foreach (string fileName in fileNames)
            {
                foreach (string folder in preferredFolders)
                {
                    string candidate = Path.Combine(modRoot, folder, fileName);
                    if (File.Exists(candidate))
                    {
                        return candidate;
                    }
                }
            }

            string spritesDir = Path.Combine(modRoot, "Sprites");
            if (Directory.Exists(spritesDir))
            {
                try
                {
                    foreach (string fullPath in Directory.EnumerateFiles(spritesDir, "*", SearchOption.AllDirectories))
                    {
                        string name = Path.GetFileName(fullPath);
                        for (int i = 0; i < fileNames.Length; i++)
                        {
                            if (name.Equals(fileNames[i], StringComparison.OrdinalIgnoreCase))
                            {
                                return fullPath;
                            }
                        }
                    }
                }
                catch
                {
                }
            }

            return null;
        }

        /// <summary>
        /// Carrega o SsrHeatsinkAssembly.png e remove o fundo preto levemente transparente
        /// conectado às bordas e a névoa de baixa opacidade, preservando o corpo opaco do SSR e dissipador.
        /// </summary>
        private static Texture2D? LoadAndCleanHeatsinkTexture(string path)
        {
            try
            {
                Texture2D tex = TextureLoader.FromFile(path, compress: false);
                if (tex == null || tex.IsDisposed || tex.Format != SurfaceFormat.Color)
                {
                    return tex;
                }

                int width = tex.Width;
                int height = tex.Height;
                int total = width * height;
                if (total <= 0)
                {
                    return tex;
                }

                var pixels = new Color[total];
                tex.GetData(pixels);

                bool modified = false;

                // Passo 1: remove névoa quase invisível em qualquer região (incluindo furos internos)
                for (int i = 0; i < total; i++)
                {
                    if (pixels[i].A > 0 && pixels[i].A <= 24)
                    {
                        pixels[i] = Color.Transparent;
                        modified = true;
                    }
                }

                // Passo 2: BFS 4-vizinhos partindo das bordas para eliminar fundo preto semi-transparente
                var visited = new bool[total];
                var queue = new int[total];
                int head = 0;
                int tail = 0;

                static bool IsEdgeBackgroundCandidate(Color c)
                {
                    if (c.A == 0) return true;
                    int maxRgb = Math.Max(c.R, Math.Max(c.G, c.B));
                    return (c.A < 245 && maxRgb <= 55) || (c.A <= 64 && maxRgb <= 95);
                }

                for (int x = 0; x < width; x++)
                {
                    int top = x;
                    if (!visited[top] && IsEdgeBackgroundCandidate(pixels[top]))
                    {
                        visited[top] = true;
                        queue[tail++] = top;
                    }

                    int bottom = (height - 1) * width + x;
                    if (!visited[bottom] && IsEdgeBackgroundCandidate(pixels[bottom]))
                    {
                        visited[bottom] = true;
                        queue[tail++] = bottom;
                    }
                }

                for (int y = 1; y < height - 1; y++)
                {
                    int left = y * width;
                    if (!visited[left] && IsEdgeBackgroundCandidate(pixels[left]))
                    {
                        visited[left] = true;
                        queue[tail++] = left;
                    }

                    int right = left + (width - 1);
                    if (!visited[right] && IsEdgeBackgroundCandidate(pixels[right]))
                    {
                        visited[right] = true;
                        queue[tail++] = right;
                    }
                }

                while (head < tail)
                {
                    int idx = queue[head++];
                    if (pixels[idx].A != 0)
                    {
                        pixels[idx] = Color.Transparent;
                        modified = true;
                    }

                    int x = idx % width;
                    int y = idx / width;

                    if (x > 0)
                    {
                        int n = idx - 1;
                        if (!visited[n] && IsEdgeBackgroundCandidate(pixels[n]))
                        {
                            visited[n] = true;
                            queue[tail++] = n;
                        }
                    }
                    if (x < width - 1)
                    {
                        int n = idx + 1;
                        if (!visited[n] && IsEdgeBackgroundCandidate(pixels[n]))
                        {
                            visited[n] = true;
                            queue[tail++] = n;
                        }
                    }
                    if (y > 0)
                    {
                        int n = idx - width;
                        if (!visited[n] && IsEdgeBackgroundCandidate(pixels[n]))
                        {
                            visited[n] = true;
                            queue[tail++] = n;
                        }
                    }
                    if (y < height - 1)
                    {
                        int n = idx + width;
                        if (!visited[n] && IsEdgeBackgroundCandidate(pixels[n]))
                        {
                            visited[n] = true;
                            queue[tail++] = n;
                        }
                    }
                }

                // Passo 3: limpa resíduos escuros semi-transparentes isolados (ex.: furos das orelhas)
                for (int i = 0; i < total; i++)
                {
                    Color c = pixels[i];
                    if (c.A > 0 && c.A < 145)
                    {
                        int maxRgb = Math.Max(c.R, Math.Max(c.G, c.B));
                        if (maxRgb <= 28)
                        {
                            pixels[i] = Color.Transparent;
                            modified = true;
                        }
                    }
                }

                // Passo 4: atenua halos escuros finos diretamente adjacentes à transparência (premultiplied-safe)
                for (int y = 1; y < height - 1; y++)
                {
                    int row = y * width;
                    for (int x = 1; x < width - 1; x++)
                    {
                        int idx = row + x;
                        Color c = pixels[idx];
                        if (c.A == 0 || c.A >= 220) continue;

                        int maxRgb = Math.Max(c.R, Math.Max(c.G, c.B));
                        if (maxRgb > 45) continue;

                        bool touchesTransparent =
                            pixels[idx - 1].A == 0 ||
                            pixels[idx + 1].A == 0 ||
                            pixels[idx - width].A == 0 ||
                            pixels[idx + width].A == 0;

                        if (!touchesTransparent) continue;

                        if (c.A < 85)
                        {
                            pixels[idx] = Color.Transparent;
                        }
                        else
                        {
                            const float fade = 0.55f;
                            pixels[idx] = new Color(
                                (byte)MathF.Round(c.R * fade),
                                (byte)MathF.Round(c.G * fade),
                                (byte)MathF.Round(c.B * fade),
                                (byte)MathF.Round(c.A * fade));
                        }
                        modified = true;
                    }
                }

                if (modified)
                {
                    tex.SetData(pixels);
                }

                return tex;
            }
            catch (Exception ex)
            {
                DebugConsole.ThrowError($"[RepairTasksEvolved] Failed to load heatsink texture '{path}': {ex.Message}");
                return null;
            }
        }

        private static Texture2D? LoadCursorSpriteWithTipOrigin(GraphicsDevice gd, string? path, out Vector2 topLeftTipOrigin)
        {
            topLeftTipOrigin = Vector2.Zero;
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
            {
                return null;
            }

            try
            {
                using FileStream fs = File.OpenRead(path);
                Texture2D tex = Texture2D.FromStream(gd, fs);

                int width = tex.Width;
                int height = tex.Height;
                int pixelCount = width * height;
                var pixels = new Color[pixelCount];
                tex.GetData(pixels);

                bool alreadyHasAlpha = false;
                for (int i = 0; i < pixelCount; i++)
                {
                    if (pixels[i].A < 250)
                    {
                        alreadyHasAlpha = true;
                        break;
                    }
                }

                // Se o sprite vier com fundo branco opaco, remove com borda suave
                if (!alreadyHasAlpha)
                {
                    for (int i = 0; i < pixelCount; i++)
                    {
                        Color c = pixels[i];
                        int minChannel = Math.Min(c.R, Math.Min(c.G, c.B));
                        if (minChannel >= 244)
                        {
                            pixels[i] = Color.Transparent;
                        }
                        else if (minChannel >= 224)
                        {
                            float alpha = 1f - ((minChannel - 224f) / 20f);
                            pixels[i] = new Color(
                                (byte)MathF.Round(c.R * alpha),
                                (byte)MathF.Round(c.G * alpha),
                                (byte)MathF.Round(c.B * alpha),
                                (byte)MathF.Round(alpha * 255f));
                        }
                    }
                    tex.SetData(pixels);
                }

                // Detecta automaticamente a ponta metálica superior esquerda
                int minDiag = int.MaxValue;
                for (int y = 0; y < height; y++)
                {
                    int row = y * width;
                    for (int x = 0; x < width; x++)
                    {
                        if (pixels[row + x].A > 90)
                        {
                            int diag = x + y;
                            if (diag < minDiag) minDiag = diag;
                        }
                    }
                }

                if (minDiag < int.MaxValue)
                {
                    double sumX = 0.0;
                    double sumY = 0.0;
                    int count = 0;

                    for (int y = 0; y < height; y++)
                    {
                        int row = y * width;
                        for (int x = 0; x < width; x++)
                        {
                            if (pixels[row + x].A > 90 && (x + y) <= minDiag + 3)
                            {
                                sumX += x;
                                sumY += y;
                                count++;
                            }
                        }
                    }

                    topLeftTipOrigin = count > 0
                        ? new Vector2((float)(sumX / count), (float)(sumY / count))
                        : new Vector2(width * 0.112f, height * 0.175f);
                }
                else
                {
                    topLeftTipOrigin = new Vector2(width * 0.112f, height * 0.175f);
                }

                return tex;
            }
            catch (Exception ex)
            {
                DebugConsole.ThrowError($"[RepairTasksEvolved] Failed to load cursor sprite '{path}': {ex.Message}");
                return null;
            }
        }

        private static Sprite? ResolveScrewSpriteFromStyleXml()
        {
            GUIComponentStyle? style = GUIStyle.GetComponentStyle("ConnectionPanelScrew".ToIdentifier());
            if (style != null)
            {
                Sprite? defaultSprite = style.GetDefaultSprite();
                if (defaultSprite != null)
                {
                    return defaultSprite;
                }

                if (style.Sprites != null)
                {
                    foreach (var pair in style.Sprites)
                    {
                        UISprite? candidate = pair.Value?.FirstOrDefault(s => s?.Sprite != null);
                        if (candidate?.Sprite != null)
                        {
                            return candidate.Sprite;
                        }
                    }
                }
            }

            if (!_fallbackScrewCreated)
            {
                _fallbackScrewCreated = true;
                try
                {
                    return new Sprite("Content/UI/UIAtlasDevices.png", new Rectangle(88, 92, 45, 45), new Vector2(0.5f, 0.5f));
                }
                catch
                {
                }
            }

            return null;
        }

        private int ExpectedBoltIndex => _sequenceStep < 4 ? CrossOrder[_sequenceStep] : -1;

        private bool IsBoltScrewVisible(int boltIndex)
        {
            return _boltCompleted[boltIndex] || boltIndex == ExpectedBoltIndex;
        }

        public override void Update(float deltaTime, Rectangle canvasRect, Vector2 mousePos)
        {
            float dt = Math.Clamp(deltaTime, 0f, 0.05f);
            _animTime += dt;

            CableRenderHelpers.UpdateSparks(_sparks, dt);

            if (_seatingPulseTimer > 0f)
            {
                _seatingPulseTimer = Math.Max(0f, _seatingPulseTimer - dt);
            }
            if (_crossTraceTimer > 0f)
            {
                _crossTraceTimer = Math.Max(0f, _crossTraceTimer - dt);
            }
            if (_toolRecoilTimer > 0f)
            {
                _toolRecoilTimer = Math.Max(0f, _toolRecoilTimer - dt);
            }

            for (int i = 0; i < 4; i++)
            {
                if (_boltFinishTimer[i] > 0f)
                {
                    _boltFinishTimer[i] = Math.Max(0f, _boltFinishTimer[i] - dt);
                }
                if (_boltAppearTimer[i] > 0f)
                {
                    _boltAppearTimer[i] = Math.Max(0f, _boltAppearTimer[i] - dt);
                }

                float targetSeat = _boltCompleted[i] ? 1f : _boltProgress[i] * 0.80f;
                float seatLerp = 1f - MathF.Exp(-16f * dt);
                _boltSeatAnim[i] = MathHelper.Lerp(_boltSeatAnim[i], targetSeat, seatLerp);
            }

            float targetSeating = _visualState == PendingVisualState.FailureFlash
                ? Math.Max(0f, (_sequenceStep / 4f) - 0.14f)
                : Math.Clamp(_sequenceStep / 4f, 0f, 1f);
            _seatingVisualProgress = MathHelper.Lerp(_seatingVisualProgress, targetSeating, 1f - MathF.Exp(-11f * dt));

            // Gerencia animações finais antes de encerrar o minigame
            if (_visualState != PendingVisualState.None)
            {
                _visualStateTimer -= dt;
                UpdateCursorVisibility(canvasRect, mousePos);

                if (_visualStateTimer <= 0f)
                {
                    PendingVisualState finalState = _visualState;
                    _visualState = PendingVisualState.None;
                    RestoreGameCursor();

                    if (finalState == PendingVisualState.SuccessFlash)
                    {
                        CompleteSuccess();
                    }
                    else
                    {
                        CompleteFailure();
                    }
                }
                return;
            }

            bool primaryDown = IsPrimaryMouseDown();
            bool mouseHeld = _activeBolt >= 0 && primaryDown;

            bool spaceRawDown = PlayerInput.KeyDown(Keys.Space) &&
                                (GameMain.Instance == null || GameMain.Instance.IsActive);
            if (!spaceRawDown)
            {
                _spaceLockUntilRelease = false;
            }

            int expected = ExpectedBoltIndex;
            bool spaceHeld = spaceRawDown &&
                             !_spaceLockUntilRelease &&
                             expected >= 0 &&
                             !_boltCompleted[expected];

            _spaceHoldingBolt = spaceHeld && !mouseHeld;
            int holdingBolt = mouseHeld ? _activeBolt : (_spaceHoldingBolt ? expected : -1);

            if (holdingBolt >= 0)
            {
                if (holdingBolt != expected)
                {
                    UpdateLayout(canvasRect, out Rectangle baseAssemblyRect, out _);
                    Rectangle animatedRect = ComputeAnimatedAssemblyRect(baseAssemblyRect);
                    UpdateBoltCentersForRect(animatedRect);
                    TriggerFailureSequence(holdingBolt);
                    return;
                }

                float tightenDuration = MathHelper.Lerp(0.95f, 0.62f, Context.EffectiveSkillFactor);
                float p = _boltProgress[holdingBolt];

                // Resistência mecânica suave nos últimos 30% (aperto contra a arruela de pressão)
                float resistance = p > 0.70f ? MathHelper.Lerp(1.0f, 0.72f, (p - 0.70f) / 0.30f) : 1.0f;
                float rate = (1f / Math.Max(0.28f, tightenDuration)) * resistance;

                _boltProgress[holdingBolt] = Math.Min(1f, p + rate * dt);
                _screwdriverTwistTime += dt;
                _toolAnimPhase += dt * (p > 0.70f ? 11.5f : 14.5f);
                _ratchetTickAccumulator += dt;

                float tickInterval = p > 0.70f ? 0.135f : 0.165f;
                if (_ratchetTickAccumulator >= tickInterval)
                {
                    _ratchetTickAccumulator = 0f;
                    Context.Audio.PlayDialTick();
                }

                if (_boltProgress[holdingBolt] >= 1f)
                {
                    UpdateLayout(canvasRect, out Rectangle baseAssemblyRect, out _);
                    Rectangle animatedRect = ComputeAnimatedAssemblyRect(baseAssemblyRect);
                    UpdateBoltCentersForRect(animatedRect);
                    FinishBolt(holdingBolt);
                    UpdateCursorVisibility(canvasRect, mousePos);
                    return;
                }

                UpdateStatusReadout();
            }
            else
            {
                if (_activeBolt >= 0 && !primaryDown)
                {
                    _activeBolt = -1;
                }
                _ratchetTickAccumulator = 0f;
            }

            UpdateCursorVisibility(canvasRect, mousePos);
        }

        private void FinishBolt(int boltIndex)
        {
            if (boltIndex < 0 || boltIndex >= 4 || _boltCompleted[boltIndex])
            {
                return;
            }

            _boltProgress[boltIndex] = 1f;
            _boltCompleted[boltIndex] = true;
            _boltFinishTimer[boltIndex] = BoltFinishAnimDuration;
            _boltAppearTimer[boltIndex] = 0f;
            _lastCompletedBolt = boltIndex;

            _activeBolt = -1;
            _spaceHoldingBolt = false;
            _spaceLockUntilRelease = true;
            _ratchetTickAccumulator = 0f;
            _toolRecoilTimer = ToolRecoilDuration;
            _seatingPulseTimer = SeatingPulseDuration;
            _crossTraceTimer = CrossTraceDuration;

            _sequenceStep++;

            CableRenderHelpers.SpawnSparks(_sparks, Rng, _boltCenters[boltIndex], MinigameRenderHelpers.NominalGreen, 8, Scale * 0.85f);
            Context.Audio.PlayTorqueClick();
            Context.Audio.PlayBeepSuccess();

            if (_sequenceStep >= 4)
            {
                // Mantém a animação do 4º parafuso e assentamento final visíveis antes de concluir
                _visualState = PendingVisualState.SuccessFlash;
                _visualStateTimer = SuccessFlashDuration;
                UpdateStatusReadout();
                return;
            }

            int nextBolt = ExpectedBoltIndex;
            if (nextBolt >= 0)
            {
                _boltAppearTimer[nextBolt] = BoltAppearAnimDuration;
            }

            UpdateStatusReadout();
        }

        private void TriggerFailureSequence(int wrongBoltIndex)
        {
            if (_visualState != PendingVisualState.None)
            {
                return;
            }

            _visualState = PendingVisualState.FailureFlash;
            _visualStateTimer = FailureFlashDuration;
            _failedBoltIndex = wrongBoltIndex;
            _activeBolt = -1;
            _spaceHoldingBolt = false;
            _spaceLockUntilRelease = true;
            _ratchetTickAccumulator = 0f;
            _toolRecoilTimer = 0.28f;

            Vector2 origin = (wrongBoltIndex >= 0 && wrongBoltIndex < 4)
                ? _boltCenters[wrongBoltIndex]
                : (_boltCenters[Math.Max(0, ExpectedBoltIndex)]);

            CableRenderHelpers.SpawnSparks(_sparks, Rng, origin, MinigameRenderHelpers.AmberAlert, 16, Scale * 1.05f);
            CableRenderHelpers.SpawnSparks(_sparks, Rng, origin, MinigameRenderHelpers.CriticalRed, 10, Scale * 0.90f);

            Context.Audio.PlayBuzzError();
            Context.Audio.PlayScrapeTick();
            UpdateStatusReadout();
        }

        public override void OnMouseDown(MinigameMouseButton button, Vector2 mousePos, Rectangle canvasRect)
        {
            if (button != MinigameMouseButton.Left || _visualState != PendingVisualState.None)
            {
                return;
            }

            UpdateLayout(canvasRect, out Rectangle baseAssemblyRect, out float boltRadius);
            Rectangle animatedAssemblyRect = ComputeAnimatedAssemblyRect(baseAssemblyRect);
            UpdateBoltCentersForRect(animatedAssemblyRect);

            float hitRadius = boltRadius + S(6.5f);
            float hitRadiusSq = hitRadius * hitRadius;

            for (int i = 0; i < 4; i++)
            {
                if (Vector2.DistanceSquared(mousePos, _boltCenters[i]) > hitRadiusSq)
                {
                    continue;
                }

                if (_boltCompleted[i])
                {
                    Context.Audio.PlayDialTick();
                    return;
                }

                if (i == ExpectedBoltIndex)
                {
                    _activeBolt = i;
                    _ratchetTickAccumulator = 0f;
                    UpdateStatusReadout();
                    return;
                }

                if (AllowOutOfOrderHoleFail)
                {
                    TriggerFailureSequence(i);
                }
                else
                {
                    Context.Audio.PlayDialTick();
                }
                return;
            }

            if (animatedAssemblyRect.Contains(mousePos))
            {
                Context.Audio.PlayDialTick();
            }
        }

        public override void OnMouseUp(MinigameMouseButton button, Vector2 mousePos, Rectangle canvasRect)
        {
            if (button == MinigameMouseButton.Left && _activeBolt >= 0)
            {
                _activeBolt = -1;
                _ratchetTickAccumulator = 0f;
            }
        }

        protected override void OnConfirmShortcut()
        {
            // Espaço é tratado continuamente em Update() para preservar a animação e o torque progressivo.
        }

        private void UpdateStatusReadout()
        {
            int nextBolt = ExpectedBoltIndex;
            if (_visualState == PendingVisualState.FailureFlash)
            {
                int key = -100 - Math.Max(0, nextBolt);
                if (_cachedStatusKey != key)
                {
                    _cachedStatusKey = key;
                    _cachedStatusText = Tf(
                        "rte.ui.dist_term.cross_fail",
                        "SEQ ERR · EXPECTED #{0}",
                        nextBolt >= 0 ? nextBolt + 1 : 0);
                }
                StatusReadout = _cachedStatusText;
                return;
            }

            if (nextBolt < 0)
            {
                if (_cachedStatusKey != -1)
                {
                    _cachedStatusKey = -1;
                    _cachedStatusText = T("rte.ui.dist_term.complete", "CROSS ORDER: 1 > 3 > 2 > 4 (COMPLETE)");
                }
                StatusReadout = _cachedStatusText;
                return;
            }

            int pct = (int)MathF.Round(_boltProgress[nextBolt] * 100f);
            int statusKey = (nextBolt << 12) | (_sequenceStep << 8) | pct;
            if (_cachedStatusKey != statusKey)
            {
                _cachedStatusKey = statusKey;
                _cachedStatusText = Tf(
                    "rte.ui.dist_term.cross_status",
                    "CROSS 1>3>2>4 · #{0} ({1}/4) {2}%",
                    nextBolt + 1,
                    _sequenceStep + 1,
                    pct);
            }
            StatusReadout = _cachedStatusText;
        }

        public override void Draw(SpriteBatch sb, Rectangle canvasRect, Vector2 mousePos)
        {
            EnsureAssetsLoaded();
            UpdateLayout(canvasRect, out Rectangle baseAssemblyRect, out float boltRadius);

            // 1. Painel elétrico aberto
            var enclosureRect = new Rectangle(
                canvasRect.X + Si(4),
                canvasRect.Y + Si(15),
                canvasRect.Width - Si(8),
                canvasRect.Height - Si(19));

            if (_cachedPanelTexture != null && !_cachedPanelTexture.IsDisposed)
            {
                sb.Draw(_cachedPanelTexture, enclosureRect, Color.White);
            }
            else
            {
                MinigameRenderHelpers.DrawPanelBox(sb, enclosureRect, MinigameRenderHelpers.ChassisHeader, MinigameRenderHelpers.BorderSteel, 2);
            }

            // Pulso sutil de erro ou confirmação nas bordas internas do painel
            if (_visualState == PendingVisualState.FailureFlash)
            {
                float u = Math.Clamp(_visualStateTimer / FailureFlashDuration, 0f, 1f);
                float pulse = u * (0.55f + 0.45f * MathF.Sin(_animTime * 36f));
                GUI.DrawRectangle(sb, enclosureRect, MinigameRenderHelpers.CriticalRed * (0.14f * pulse), isFilled: true);
                GUI.DrawRectangle(sb, enclosureRect, MinigameRenderHelpers.CriticalRed * (0.55f * pulse), isFilled: false, thickness: 2);
            }
            else if (_visualState == PendingVisualState.SuccessFlash)
            {
                float u = Math.Clamp(_visualStateTimer / SuccessFlashDuration, 0f, 1f);
                GUI.DrawRectangle(sb, enclosureRect, MinigameRenderHelpers.NominalGreen * (0.09f * u), isFilled: true);
                GUI.DrawRectangle(sb, enclosureRect, MinigameRenderHelpers.NominalGreen * (0.45f * u), isFilled: false, thickness: 1);
            }

            // 2. Conjunto SSR + dissipador com perspectiva, cinch suave e sombra de silhueta (sem caixa preta!)
            Rectangle animatedAssemblyRect = ComputeAnimatedAssemblyRect(baseAssemblyRect);
            Rectangle fullTextureRect = ComputeFullTextureRect(animatedAssemblyRect);
            float unseatedAmount = Math.Clamp(1f - _seatingVisualProgress, 0f, 1f);

            if (_cachedHeatsinkTexture != null && !_cachedHeatsinkTexture.IsDisposed)
            {
                if (unseatedAmount > 0.03f)
                {
                    int shadowDx = (int)MathF.Round(S(2.2f) * unseatedAmount);
                    int shadowDy = (int)MathF.Round(S(3.2f) * unseatedAmount);
                    var shadowRect = new Rectangle(
                        fullTextureRect.X + shadowDx,
                        fullTextureRect.Y + shadowDy,
                        fullTextureRect.Width,
                        fullTextureRect.Height);
                    sb.Draw(_cachedHeatsinkTexture, shadowRect, Color.Black * (0.48f * unseatedAmount));
                }

                Color assemblyTint = Color.White;
                if (_visualState == PendingVisualState.FailureFlash)
                {
                    float u = Math.Clamp(_visualStateTimer / FailureFlashDuration, 0f, 1f);
                    assemblyTint = Color.Lerp(Color.White, MinigameRenderHelpers.CriticalRed, 0.14f * u);
                }

                sb.Draw(_cachedHeatsinkTexture, fullTextureRect, assemblyTint);
            }
            else
            {
                MinigameRenderHelpers.DrawPanelBox(sb, animatedAssemblyRect, MinigameRenderHelpers.RecessBg, MinigameRenderHelpers.BorderHighlight, 2);
            }

            UpdateBoltCentersForRect(animatedAssemblyRect);

            // Guia cruzada sutil (após concluir um parafuso ou na confirmação final)
            int expectedBolt = ExpectedBoltIndex;
            DrawCrossSequenceGuides(sb, expectedBolt);

            // Cabeçalho com estado da ordem cruzada 1 > 3 > 2 > 4
            DrawHeader(sb, canvasRect, expectedBolt);

            // 3. Furos das orelhas (sutis quando vazios), parafusos visíveis e animações de lock/falha
            for (int i = 0; i < 4; i++)
            {
                Vector2 c = _boltCenters[i];
                bool done = _boltCompleted[i];
                bool visibleScrew = IsBoltScrewVisible(i);
                bool active = (_activeBolt == i || (_spaceHoldingBolt && i == expectedBolt)) && _visualState == PendingVisualState.None;
                bool nextInSeq = !done && i == expectedBolt;
                bool isFailedHole = _visualState == PendingVisualState.FailureFlash && i == _failedBoltIndex;
                bool hovered = _visualState == PendingVisualState.None && Vector2.DistanceSquared(mousePos, c) <= (boltRadius + S(6.5f)) * (boltRadius + S(6.5f));

                if (!visibleScrew)
                {
                    DrawPendingHoleHint(sb, c, boltRadius, isFailedHole, hovered);
                    continue;
                }

                float appearT = _boltAppearTimer[i] > 0f
                    ? 1f - (_boltAppearTimer[i] / BoltAppearAnimDuration)
                    : 1f;
                float appearEase = EaseOutCubic(Math.Clamp(appearT, 0f, 1f));

                float finishT = _boltFinishTimer[i] > 0f
                    ? 1f - (_boltFinishTimer[i] / BoltFinishAnimDuration)
                    : -1f;

                DrawBoltProgressArc(sb, c, boltRadius, _boltProgress[i], done, active, nextInSeq, appearEase);
                DrawStyleXmlScrew(sb, c, boltRadius, _boltProgress[i], _boltSeatAnim[i], done, active, nextInSeq, appearEase, finishT, hovered);
                DrawBoltLockFeedback(sb, c, boltRadius, finishT);

                if (_visualState == PendingVisualState.FailureFlash && nextInSeq)
                {
                    float pulse = 0.5f + 0.5f * MathF.Sin(_animTime * 28f);
                    MinigameRenderHelpers.DrawCircleOutline(sb, c, boltRadius * (1.35f + 0.25f * pulse), MinigameRenderHelpers.AmberAlert * (0.80f * pulse), 20, 2);
                }

                Color accentCol = done
                    ? MinigameRenderHelpers.NominalGreen
                    : (active
                        ? MinigameRenderHelpers.CyanTelemetry
                        : (nextInSeq
                            ? MinigameRenderHelpers.AmberAlert
                            : (hovered ? MinigameRenderHelpers.CyanTelemetry : MinigameRenderHelpers.TextPrimary)));

                float decorativeTorque = done
                    ? _decorativeMaxTorqueNm[i]
                    : MathHelper.Lerp(0f, _decorativeMaxTorqueNm[i], _boltProgress[i]);

                string topLabel = GetCachedBoltLabel(i, decorativeTorque, done);
                bool isTopRow = (i == 0 || i == 1);
                float labelY = isTopRow
                    ? (c.Y - boltRadius - S(8.5f))
                    : (c.Y + boltRadius + S(8.5f));

                DrawCrispCenteredText(sb, topLabel, new Vector2(c.X, labelY), accentCol * appearEase, 0.52f);
            }

            // Marca X vermelha no furo clicado fora de ordem
            if (_visualState == PendingVisualState.FailureFlash && _failedBoltIndex >= 0 && _failedBoltIndex < 4)
            {
                DrawFailureX(sb, _boltCenters[_failedBoltIndex], boltRadius);
            }

            // 4. Faíscas metálicas / elétricas
            CableRenderHelpers.DrawSparks(sb, _sparks, Scale);

            // 5. Chave Phillips animada (2 frames) por cima de tudo
            DrawScrewdriverCursor(sb, canvasRect, mousePos, expectedBolt);
        }

        private void DrawHeader(SpriteBatch sb, Rectangle canvasRect, int expectedBolt)
        {
            int key;
            Color color;

            if (_visualState == PendingVisualState.FailureFlash)
            {
                key = -200 - Math.Max(0, expectedBolt);
                if (_cachedHeaderKey != key)
                {
                    _cachedHeaderKey = key;
                    _cachedHeaderText = Tf(
                        "rte.ui.dist_term.cross_fail",
                        "WRONG ORDER · NEXT: #{0}",
                        expectedBolt >= 0 ? expectedBolt + 1 : 0);
                }
                float blink = 0.65f + 0.35f * MathF.Sin(_animTime * 30f);
                color = MinigameRenderHelpers.CriticalRed * blink;
            }
            else if (expectedBolt < 0)
            {
                key = -1;
                if (_cachedHeaderKey != key)
                {
                    _cachedHeaderKey = key;
                    _cachedHeaderText = T("rte.ui.dist_term.complete", "CROSS ORDER: 1 > 3 > 2 > 4 (COMPLETE)");
                }
                color = MinigameRenderHelpers.NominalGreen;
            }
            else
            {
                key = expectedBolt;
                if (_cachedHeaderKey != key)
                {
                    _cachedHeaderKey = key;
                    _cachedHeaderText = Tf(
                        "rte.ui.dist_term.cross_header",
                        "CROSS ORDER: 1 > 3 > 2 > 4  (NEXT: #{0})",
                        expectedBolt + 1);
                }
                color = MinigameRenderHelpers.AmberAlert;
            }

            DrawCrispCenteredText(
                sb,
                _cachedHeaderText,
                new Vector2(canvasRect.Center.X, canvasRect.Y + S(8f)),
                color,
                0.58f);
        }

        private void DrawCrossSequenceGuides(SpriteBatch sb, int expectedBolt)
        {
            if (_visualState == PendingVisualState.SuccessFlash)
            {
                float u = Math.Clamp(_visualStateTimer / SuccessFlashDuration, 0f, 1f);
                Color lineCol = MinigameRenderHelpers.NominalGreen * (0.48f * u);
                for (int s = 0; s < 3; s++)
                {
                    MinigameRenderHelpers.DrawDashedLine(sb, _boltCenters[CrossOrder[s]], _boltCenters[CrossOrder[s + 1]], lineCol, S(4f), S(3f), 1);
                }
                return;
            }

            if (_crossTraceTimer > 0f && _lastCompletedBolt >= 0 && expectedBolt >= 0)
            {
                float u = Math.Clamp(_crossTraceTimer / CrossTraceDuration, 0f, 1f);
                Color traceCol = MinigameRenderHelpers.AmberAlert * (0.42f * EaseOutCubic(u));
                MinigameRenderHelpers.DrawDashedLine(sb, _boltCenters[_lastCompletedBolt], _boltCenters[expectedBolt], traceCol, S(4f), S(3.5f), 1);
            }
        }

        private void DrawPendingHoleHint(SpriteBatch sb, Vector2 center, float radius, bool isFailedHole, bool hovered)
        {
            if (isFailedHole)
            {
                float u = Math.Clamp(_visualStateTimer / FailureFlashDuration, 0f, 1f);
                float expand = MathHelper.Lerp(1.0f, 2.25f, 1f - u);
                MinigameRenderHelpers.DrawCircleOutline(sb, center, radius * expand, MinigameRenderHelpers.CriticalRed * (0.85f * u), 24, 2);
                MinigameRenderHelpers.DrawCircleOutline(sb, center, radius * 0.88f, MinigameRenderHelpers.CriticalRed * 0.65f, 18, 1);
                return;
            }

            float ringAlpha = hovered ? 0.42f : 0.20f;
            Color ringColor = (hovered ? MinigameRenderHelpers.TextPrimary : MinigameRenderHelpers.TextMuted) * ringAlpha;
            MinigameRenderHelpers.DrawCircleOutline(sb, center, radius * 0.82f, ringColor, 18, 1);
        }

        private void DrawFailureX(SpriteBatch sb, Vector2 center, float radius)
        {
            float u = Math.Clamp(_visualStateTimer / FailureFlashDuration, 0f, 1f);
            float pop = 1f + 0.22f * MathF.Sin(Math.Clamp((1f - u) * 3.5f, 0f, MathF.PI));
            float half = radius * 1.12f * pop;
            Color xCol = MinigameRenderHelpers.CriticalRed * Math.Clamp(u * 1.6f, 0f, 1f);

            GUI.DrawLine(sb, center + new Vector2(-half, -half), center + new Vector2(half, half), xCol, width: 2);
            GUI.DrawLine(sb, center + new Vector2(half, -half), center + new Vector2(-half, half), xCol, width: 2);
        }

        private void DrawBoltProgressArc(
            SpriteBatch sb,
            Vector2 center,
            float radius,
            float progress,
            bool isCompleted,
            bool isActive,
            bool isNextInSeq,
            float appearEase)
        {
            if (isCompleted || (!isNextInSeq && !isActive))
            {
                return;
            }

            float arcRadius = radius * 1.38f;
            const int totalSegments = 22;

            // Trilha de fundo discreta
            if (appearEase > 0.2f)
            {
                MinigameRenderHelpers.DrawCircleOutline(sb, center, arcRadius, MinigameRenderHelpers.TextMuted * (0.28f * appearEase), totalSegments, 1);
            }

            if (progress <= 0.01f)
            {
                return;
            }

            Color arcColor = isActive
                ? Color.Lerp(MinigameRenderHelpers.AmberAlert, MinigameRenderHelpers.CyanTelemetry, Math.Clamp(progress * 1.2f, 0f, 1f))
                : MinigameRenderHelpers.AmberAlert * 0.72f;

            float sweep = Math.Clamp(progress, 0f, 1f) * MathHelper.TwoPi;
            int drawSegments = Math.Max(1, (int)MathF.Ceiling(totalSegments * progress));

            float startAngle = -MathHelper.PiOver2;
            Vector2 prev = center + new Vector2(MathF.Cos(startAngle), MathF.Sin(startAngle)) * arcRadius;

            for (int i = 1; i <= drawSegments; i++)
            {
                float frac = i / (float)drawSegments;
                float angle = startAngle + sweep * frac;
                Vector2 next = center + new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * arcRadius;
                GUI.DrawLine(sb, prev, next, arcColor, width: 2);
                prev = next;
            }
        }

        private void DrawStyleXmlScrew(
            SpriteBatch sb,
            Vector2 center,
            float radius,
            float progress,
            float seatProgress,
            bool isCompleted,
            bool isActive,
            bool isNextInSeq,
            float appearEase,
            float finishT,
            bool hovered)
        {
            if (_cachedStyleScrewSprite == null)
            {
                return;
            }

            // Rotação com leve pulso de catraca ao girar
            float ratchetMicro = isActive
                ? MathF.Sin(_toolAnimPhase) * 0.06f * (progress > 0.70f ? 0.6f : 1.0f)
                : 0f;
            float rotation = progress * MathHelper.TwoPi * 2.75f + ratchetMicro;

            // Escala de profundidade: entra de cima e comprime contra a orelha ao travar
            float depthScaleFactor = MathHelper.Lerp(1.18f, 0.90f, seatProgress);
            if (appearEase < 1f)
            {
                depthScaleFactor *= MathHelper.Lerp(1.22f, 1.0f, appearEase);
                center += new Vector2(0f, -S(5.5f) * (1f - appearEase));
            }

            // Efeito elástico sutil de lock-in ao terminar de parafusar
            if (finishT >= 0f && finishT <= 1f)
            {
                float bounce = MathF.Sin(finishT * MathF.PI) * (1f - finishT * 0.55f);
                depthScaleFactor *= (1f - 0.09f * bounce);
            }

            float maxDim = Math.Max(1f, Math.Max(_cachedStyleScrewSprite.size.X, _cachedStyleScrewSprite.size.Y));
            float spriteScale = ((radius * 2.22f) / maxDim) * depthScaleFactor;
            Vector2 origin = _cachedStyleScrewSprite.size * 0.5f;

            // Sombra de altura que fecha em direção ao furo conforme aperta
            float unseated = Math.Clamp(1f - seatProgress, 0f, 1f);
            if (unseated > 0.04f)
            {
                Vector2 shadowOffset = new Vector2(S(2.0f), S(2.8f)) * unseated;
                _cachedStyleScrewSprite.Draw(
                    sb,
                    center + shadowOffset,
                    Color.Black * (0.58f * unseated * appearEase),
                    origin,
                    rotation,
                    spriteScale);
            }

            // Glow premultiplicado suave apenas para o parafuso da vez ou ativo
            if ((isNextInSeq || isActive) && _visualState == PendingVisualState.None)
            {
                float pulse = isActive
                    ? 1.14f
                    : (1.10f + 0.05f * MathF.Sin(_animTime * 6f));
                Color glowColor = isActive
                    ? MinigameRenderHelpers.CyanTelemetry * 0.34f
                    : MinigameRenderHelpers.AmberAlert * ((hovered ? 0.42f : 0.30f) * appearEase);

                _cachedStyleScrewSprite.Draw(
                    sb,
                    center,
                    glowColor,
                    origin,
                    rotation,
                    spriteScale * pulse);
            }

            // Flash suave no lock-in do parafuso recém-concluído
            Color tint = isCompleted
                ? Color.Lerp(Color.White, MinigameRenderHelpers.NominalGreen, 0.24f)
                : (isActive ? Color.Lerp(Color.White, MinigameRenderHelpers.CyanTelemetry, 0.16f) : Color.White);

            if (finishT >= 0f && finishT < 0.45f)
            {
                float flash = 1f - (finishT / 0.45f);
                tint = Color.Lerp(tint, MinigameRenderHelpers.NominalGreen, flash * 0.42f);
            }

            _cachedStyleScrewSprite.Draw(
                sb,
                center,
                tint * appearEase,
                origin,
                rotation,
                spriteScale);
        }

        private void DrawBoltLockFeedback(SpriteBatch sb, Vector2 center, float radius, float finishT)
        {
            if (finishT < 0f || finishT > 1f)
            {
                return;
            }

            float eased = EaseOutCubic(finishT);
            float inv = 1f - finishT;

            // Anel verde dessaturado expandindo como confirmação tátil do torque
            float ringR = radius * MathHelper.Lerp(1.02f, 2.20f, eased);
            MinigameRenderHelpers.DrawCircleOutline(sb, center, ringR, MinigameRenderHelpers.NominalGreen * (0.85f * inv), 24, 2);

            // Texto curto "CLICK!" / "ESTALO!" subindo e esmaecendo
            string clickLabel = T("rte.ui.dist_term.click", "CLICK!");
            Vector2 badgePos = center + new Vector2(0f, -radius * 1.45f - S(8f) * eased);
            DrawCrispCenteredText(sb, clickLabel, badgePos, MinigameRenderHelpers.NominalGreen * Math.Clamp(inv * 1.4f, 0f, 1f), 0.46f);
        }

        private void DrawScrewdriverCursor(SpriteBatch sb, Rectangle canvasRect, Vector2 mousePos, int expectedBolt)
        {
            bool hasAnyTool = (_cachedScrewdriverTex1 != null && !_cachedScrewdriverTex1.IsDisposed) ||
                              (_cachedScrewdriverTex2 != null && !_cachedScrewdriverTex2.IsDisposed);
            if (!hasAnyTool)
            {
                return;
            }

            bool isHolding = (_activeBolt >= 0 || (_spaceHoldingBolt && expectedBolt >= 0)) && _visualState == PendingVisualState.None;
            bool insideCanvas = canvasRect.Contains(mousePos);

            if (!insideCanvas && !isHolding && _visualState == PendingVisualState.None)
            {
                _toolPosInitialized = false;
                return;
            }

            Vector2 targetPos;
            if (_visualState == PendingVisualState.FailureFlash && _failedBoltIndex >= 0 && _failedBoltIndex < 4)
            {
                targetPos = _boltCenters[_failedBoltIndex];
            }
            else if (isHolding)
            {
                int targetIdx = _activeBolt >= 0 ? _activeBolt : expectedBolt;
                targetPos = (targetIdx >= 0 && targetIdx < 4) ? _boltCenters[targetIdx] : mousePos;
            }
            else
            {
                targetPos = mousePos;
            }

            if (!_toolPosInitialized)
            {
                _smoothedToolPos = targetPos;
                _toolPosInitialized = true;
            }
            else
            {
                float followRate = isHolding ? 0.42f : 0.65f;
                _smoothedToolPos = Vector2.Lerp(_smoothedToolPos, targetPos, followRate);
            }

            // Alterna entre Screwdriver.png e Screwdriver2.png sincronizado com o giro
            bool useSecondFrame = isHolding && (((int)(_screwdriverTwistTime / 0.068f)) % 2 == 1);
            Texture2D? tex = useSecondFrame
                ? (_cachedScrewdriverTex2 ?? _cachedScrewdriverTex1)
                : (_cachedScrewdriverTex1 ?? _cachedScrewdriverTex2);

            if (tex == null || tex.IsDisposed)
            {
                return;
            }

            Vector2 origin = (useSecondFrame && _cachedScrewdriverTex2 != null)
                ? _screwdriverOrigin2
                : _screwdriverOrigin1;

            // Eixo aproximado do cabo da chave diagonal (ponta top-left -> cabo bottom-right)
            Vector2 shaftBackDir = new Vector2(0.76f, 0.65f);
            Vector2 animOffset = Vector2.Zero;
            float animRot = 0f;
            float shadowLift = S(3.2f);
            Color tint = Color.White;

            if (_visualState == PendingVisualState.FailureFlash)
            {
                // Escapada/cam-out da ponta no parafuso errado
                float u = Math.Clamp(_visualStateTimer / FailureFlashDuration, 0f, 1f);
                float slip = EaseOutCubic(1f - u);
                animOffset = shaftBackDir * (S(11f) * slip) + new Vector2(MathF.Sin(_animTime * 55f) * S(2.0f) * u, 0f);
                animRot = -0.22f * slip + MathF.Sin(_animTime * 48f) * 0.09f * u;
                shadowLift = S(5.2f);
                tint = Color.Lerp(Color.White, MinigameRenderHelpers.CriticalRed, 0.25f * u);
            }
            else if (_toolRecoilTimer > 0f)
            {
                float u = _toolRecoilTimer / ToolRecoilDuration;
                float kick = MathF.Sin(u * MathF.PI);
                animOffset = shaftBackDir * (S(5.2f) * kick);
                animRot = -0.07f * kick;
                shadowLift = S(4.2f);
            }
            else if (isHolding)
            {
                // Pressão firme dentro da fenda Phillips com leve oscilação de torque
                float push = useSecondFrame ? -S(1.1f) : S(0.9f);
                animOffset = shaftBackDir * push;
                animRot = MathF.Sin(_screwdriverTwistTime * 24f) * 0.14f;
                shadowLift = S(1.6f);
            }

            float targetWidthPx = S(50f);
            float scale = targetWidthPx / Math.Max(1f, Math.Max(tex.Width, tex.Height));

            sb.Draw(
                tex,
                _smoothedToolPos + animOffset + new Vector2(shadowLift * 0.65f, shadowLift),
                null,
                Color.Black * 0.44f,
                animRot,
                origin,
                scale,
                SpriteEffects.None,
                0f);

            sb.Draw(
                tex,
                _smoothedToolPos + animOffset,
                null,
                tint,
                animRot,
                origin,
                scale,
                SpriteEffects.None,
                0f);
        }

        private void UpdateCursorVisibility(Rectangle canvasRect, Vector2 mousePos)
        {
            bool shouldHide = ShouldHideDefaultCursor(canvasRect, mousePos) && GUIContextMenu.CurrentContextMenu == null;
            if (shouldHide)
            {
                GUI.HideCursor = true;
                _cursorHiddenByMinigame = true;
            }
            else if (_cursorHiddenByMinigame)
            {
                RestoreGameCursor();
            }
        }

        private void RestoreGameCursor()
        {
            if (_cursorHiddenByMinigame)
            {
                GUI.HideCursor = false;
                _cursorHiddenByMinigame = false;
            }
        }

        private string GetCachedBoltLabel(int boltIndex, float torqueNm, bool isDone)
        {
            int tenths = (int)MathF.Round(torqueNm * 10f);
            int key = (isDone ? 1 : 0) | (tenths << 1);
            if (_cachedBoltLabelKeys[boltIndex] != key)
            {
                _cachedBoltLabelKeys[boltIndex] = key;
                _cachedBoltLabels[boltIndex] = $"#{boltIndex + 1} · {torqueNm:0.0} N·m";
            }
            return _cachedBoltLabels[boltIndex];
        }

        private Rectangle ComputeAnimatedAssemblyRect(Rectangle baseAssemblyRect)
        {
            float unseatedAmount = Math.Clamp(1f - _seatingVisualProgress, 0f, 1f);

            // Perspectiva física: quanto mais assentado na placa traseira, levemente menor
            float scaleFactor = 1f + unseatedAmount * 0.024f;
            int w = (int)MathF.Round(baseAssemblyRect.Width * scaleFactor);
            int h = (int)MathF.Round(baseAssemblyRect.Height * scaleFactor);

            // Pulso amortecido para baixo (aperto/cinch suave, sem degrau seco)
            float cinchOffsetY = 0f;
            if (_seatingPulseTimer > 0f)
            {
                float t = 1f - Math.Clamp(_seatingPulseTimer / SeatingPulseDuration, 0f, 1f);
                cinchOffsetY = S(2.0f) * MathF.Sin(t * MathF.PI) * (1f - t * 0.45f);
            }

            // Vibração amortecida durante a animação de falha
            float shakeX = 0f;
            float shakeY = 0f;
            if (_visualState == PendingVisualState.FailureFlash)
            {
                float u = Math.Clamp(_visualStateTimer / FailureFlashDuration, 0f, 1f);
                float amp = S(4.2f) * u * u;
                shakeX = MathF.Sin(_animTime * 74f) * amp;
                shakeY = MathF.Cos(_animTime * 61f) * amp * 0.55f;
            }

            int liftOffsetY = (int)MathF.Round(-unseatedAmount * S(4.2f) + cinchOffsetY + shakeY);
            int x = baseAssemblyRect.Center.X - w / 2 + (int)MathF.Round(shakeX);
            int y = baseAssemblyRect.Center.Y - h / 2 + liftOffsetY;

            return new Rectangle(x, y, w, h);
        }

        private static Rectangle ComputeFullTextureRect(Rectangle animatedAssemblyRect)
        {
            float fullW = animatedAssemblyRect.Width / BodyNormW;
            float fullH = animatedAssemblyRect.Height / BodyNormH;
            float fullX = animatedAssemblyRect.X - BodyNormX0 * fullW;
            float fullY = animatedAssemblyRect.Y - BodyNormY0 * fullH;

            return new Rectangle(
                (int)MathF.Round(fullX),
                (int)MathF.Round(fullY),
                (int)MathF.Round(fullW),
                (int)MathF.Round(fullH));
        }

        private void UpdateBoltCentersForRect(Rectangle rect)
        {
            for (int i = 0; i < 4; i++)
            {
                Vector2 norm = NormalizedBoltOffsets[i];
                _boltCenters[i] = new Vector2(
                    rect.X + rect.Width * norm.X,
                    rect.Y + rect.Height * norm.Y);
            }
        }

        private void UpdateLayout(Rectangle canvas, out Rectangle assemblyRect, out float boltRadius)
        {
            int enclosureX = canvas.X + Si(4);
            int enclosureY = canvas.Y + Si(15);
            int enclosureW = canvas.Width - Si(8);
            int enclosureH = canvas.Height - Si(19);

            int cavityX = enclosureX + (int)MathF.Round(enclosureW * 0.0332f);
            int cavityY = enclosureY + (int)MathF.Round(enclosureH * 0.0410f);
            int cavityW = (int)MathF.Round(enclosureW * 0.8097f);
            int cavityH = (int)MathF.Round(enclosureH * 0.7768f);

            int cavityCenterX = cavityX + cavityW / 2;
            int cavityCenterY = cavityY + cavityH / 2;

            int asmW = Math.Min((int)MathF.Round(cavityW * 0.54f), Si(126));
            int asmH = (int)MathF.Round(asmW / BodyAspect);

            int maxAsmH = (int)MathF.Round(cavityH * 0.68f);
            if (asmH > maxAsmH)
            {
                asmH = maxAsmH;
                asmW = (int)MathF.Round(asmH * BodyAspect);
            }

            int asmX = cavityCenterX - asmW / 2;
            int asmY = cavityCenterY - asmH / 2;

            assemblyRect = new Rectangle(asmX, asmY, asmW, asmH);
            boltRadius = S(5.6f);
        }

        private static float EaseOutCubic(float t)
        {
            float inv = 1f - Math.Clamp(t, 0f, 1f);
            return 1f - inv * inv * inv;
        }

        public void Dispose()
        {
            RestoreGameCursor();
            GUI.HideCursor = false;
        }
    }
}
#endif