#if CLIENT
using System;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using RepairTasksEvolved.Client.UI;
using RepairTasksEvolved.Config;
using RepairTasksEvolved.Core;

namespace RepairTasksEvolved.Client.Minigames.Implementations.PowerDistributor
{
    /// <summary>
    /// Minigame SoftStarter Heatsink Installation: fixa o conjunto SSR + dissipador
    /// na placa traseira dentro do painel elétrico usando sequência cruzada 1 -> 3 -> 2 -> 4.
    /// </summary>
    public sealed partial class DistTightenTerminalsMinigame : RepairMinigameBase, IDisposable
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
        private static readonly float[] NominalTorques = { 22.0f, 24.5f, 23.5f, 25.0f };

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

        // WeakReference evita reter texturas em static caso SharedTextureCache.DisposeAll() seja chamado.
        private static WeakReference<Texture2D>? _cleanedHeatsinkRef;
        private static Vector2 _screwdriverOrigin1;
        private static Vector2 _screwdriverOrigin2;
        private static Sprite? _cachedStyleScrewSprite;

        private readonly float[] _decorativeMaxTorqueNm = new float[4];
        private readonly float[] _boltProgress = new float[4];     // 0.0 (solto) -> 1.0 (torque nominal)
        private readonly bool[] _boltCompleted = new bool[4];
        private readonly float[] _boltSeatAnim = new float[4];     // Profundidade visual suavizada
        private readonly float[] _boltFinishTimer = new float[4];  // Contagem regressiva do lock-in
        private readonly float[] _boltAppearTimer = new float[4];  // Contagem regressiva do drop-in
        private readonly Vector2[] _boltCenters = new Vector2[4];
        private readonly CableRenderHelpers.SparkParticle[] _sparks = new CableRenderHelpers.SparkParticle[MaxSparks];

        // Cache simples para evitar alocações de string e recálculos de layout por frame
        private readonly string[] _cachedBoltLabels = new string[4];
        private readonly int[] _cachedBoltLabelKeys = new int[4];
        private string _cachedStatusText = string.Empty;
        private int _cachedStatusKey = int.MinValue;
        private string _cachedHeaderText = string.Empty;
        private int _cachedHeaderKey = int.MinValue;
        private string _txtClick = "CLICK!";

        private Rectangle _lastLayoutCanvas = Rectangle.Empty;
        private float _lastLayoutScale = -1f;
        private Rectangle _cachedEnclosureRect = Rectangle.Empty;
        private Rectangle _cachedBaseAssemblyRect = Rectangle.Empty;
        private float _cachedBoltRadius;

        // Referências de textura cacheadas por instância (evita GetOrLoad + normalização de string por frame).
        private Texture2D? _cachedPanelTex;
        private Texture2D? _cachedHeatsinkTex;
        private Texture2D? _cachedScrewTex1;
        private Texture2D? _cachedScrewTex2;

        private PendingVisualState _visualState;
        private float _visualStateTimer;

        public override RepairSessionOutcome? OverlayFeedbackOutcome => _visualState switch
        {
            PendingVisualState.SuccessFlash => RepairSessionOutcome.Success,
            PendingVisualState.FailureFlash => RepairSessionOutcome.Failed,
            _ => base.OverlayFeedbackOutcome
        };

        public override float OverlayFeedbackProgress => _visualState switch
        {
            PendingVisualState.SuccessFlash => Math.Clamp(1f - _visualStateTimer / SuccessFlashDuration, 0f, 1f),
            PendingVisualState.FailureFlash => Math.Clamp(1f - _visualStateTimer / FailureFlashDuration, 0f, 1f),
            _ => base.OverlayFeedbackProgress
        };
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

        protected override void OnInitialize()
        {
            EnsureAssetsLoaded(out _, out _, out _, out _);

            int offset = Rng.Next(0, 4);
            for (int i = 0; i < 4; i++)
            {
                _decorativeMaxTorqueNm[i] = NominalTorques[(i + offset) % 4];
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

            _lastLayoutCanvas = Rectangle.Empty;
            _lastLayoutScale = -1f;
            _cachedStatusKey = int.MinValue;
            _cachedHeaderKey = int.MinValue;
            _txtClick = T("rte.ui.dist_term.click", "CLICK!");

            // Primeiro parafuso entra suavemente ao abrir o painel
            _boltAppearTimer[CrossOrder[0]] = BoltAppearAnimDuration;

            UpdateStatusReadout();
        }

        public override bool ShouldHideDefaultCursor(Rectangle canvasRect, Vector2 mousePos)
        {
            if (PendingOutcome != null || !UiGeometry.ContainsPoint(canvasRect, mousePos)) return false;

            if (!IsTextureUsable(_cachedScrewTex1) && !IsTextureUsable(_cachedScrewTex2))
            {
                EnsureAssetsLoaded(out _, out _, out _, out _);
            }
            return IsTextureUsable(_cachedScrewTex1) || IsTextureUsable(_cachedScrewTex2);
        }

        private static bool IsTextureUsable(Texture2D? tex) => tex != null && !tex.IsDisposed;

        private static bool MatchesWeakRef(WeakReference<Texture2D>? weakRef, Texture2D tex)
        {
            return weakRef != null &&
                   weakRef.TryGetTarget(out Texture2D? target) &&
                   ReferenceEquals(target, tex);
        }

        private void EnsureAssetsLoaded(
            out Texture2D? panelTex,
            out Texture2D? heatsinkTex,
            out Texture2D? screwTex1,
            out Texture2D? screwTex2)
        {
            if (!IsTextureUsable(_cachedPanelTex))
            {
                Texture2D? loaded = SharedTextureCache.GetOrLoad(AssetManifest.ElectricPanelOpenedCropped, premultiplyAlpha: false);
                _cachedPanelTex = IsTextureUsable(loaded) ? loaded : null;
            }
            panelTex = _cachedPanelTex;

            if (!IsTextureUsable(_cachedHeatsinkTex))
            {
                Texture2D? loaded = SharedTextureCache.GetOrLoad(AssetManifest.SsrHeatsinkAssembly, premultiplyAlpha: true);
                if (IsTextureUsable(loaded))
                {
                    if (!MatchesWeakRef(_cleanedHeatsinkRef, loaded!))
                    {
                        CleanHeatsinkTextureInPlace(loaded!);
                        _cleanedHeatsinkRef = new WeakReference<Texture2D>(loaded!);
                    }
                    _cachedHeatsinkTex = loaded;
                }
                else
                {
                    _cachedHeatsinkTex = null;
                }
            }
            heatsinkTex = _cachedHeatsinkTex;

            if (!IsTextureUsable(_cachedScrewTex1))
            {
                _cachedScrewTex1 = CableRenderHelpers.GetOrLoadScrewdriverFrame(AssetManifest.Screwdriver, out _screwdriverOrigin1);
            }
            if (!IsTextureUsable(_cachedScrewTex2))
            {
                _cachedScrewTex2 = CableRenderHelpers.GetOrLoadScrewdriverFrame(AssetManifest.Screwdriver2, out _screwdriverOrigin2);
            }
            screwTex1 = _cachedScrewTex1;
            screwTex2 = _cachedScrewTex2;

            if (_cachedStyleScrewSprite == null)
            {
                _cachedStyleScrewSprite = MinigameRenderHelpers.GetStyleSprite("ConnectionPanelScrew");
            }
        }

        /// <summary>
        /// Remove o fundo preto levemente transparente conectado às bordas e a névoa
        /// de baixa opacidade, preservando o corpo opaco do SSR e dissipador.
        /// Executado no máximo uma vez por instância de Texture2D em cache.
        /// </summary>
        private static void CleanHeatsinkTextureInPlace(Texture2D tex)
        {
            if (tex.Format != SurfaceFormat.Color) return;

            try
            {
                int width = tex.Width;
                int height = tex.Height;
                int total = width * height;
                if (total <= 0) return;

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
            }
            catch (Exception ex)
            {
                ModLog.Error($"Failed to clean heatsink texture '{AssetManifest.SsrHeatsinkAssembly}'", ex);
            }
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

                if (_visualStateTimer <= 0f)
                {
                    PendingVisualState finalState = _visualState;
                    _visualState = PendingVisualState.None;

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
                    EnsureLayout(canvasRect);
                    Rectangle animatedRect = ComputeAnimatedAssemblyRect(_cachedBaseAssemblyRect);
                    UpdateBoltCentersForRect(animatedRect);
                    TriggerFailureSequence(holdingBolt);
                    return;
                }

                float tightenDuration = MathHelper.Lerp(
                    ModBalanceConfig.Minigames.DistTerminals.TightenDurationLowSkillSec,
                    ModBalanceConfig.Minigames.DistTerminals.TightenDurationHighSkillSec,
                    Context.EffectiveSkillFactor);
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
                    EnsureLayout(canvasRect);
                    Rectangle animatedRect = ComputeAnimatedAssemblyRect(_cachedBaseAssemblyRect);
                    UpdateBoltCentersForRect(animatedRect);
                    FinishBolt(holdingBolt);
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
        }

        private void FinishBolt(int boltIndex)
        {
            if (boltIndex < 0 || boltIndex >= 4 || _boltCompleted[boltIndex]) return;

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
            if (_visualState != PendingVisualState.None) return;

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
                : _boltCenters[Math.Max(0, ExpectedBoltIndex)];

            CableRenderHelpers.SpawnSparks(_sparks, Rng, origin, MinigameRenderHelpers.AmberAlert, 16, Scale * 1.05f);
            CableRenderHelpers.SpawnSparks(_sparks, Rng, origin, MinigameRenderHelpers.CriticalRed, 10, Scale * 0.90f);

            Context.Audio.PlayBuzzError();
            Context.Audio.PlayScrapeTick();
            UpdateStatusReadout();
        }

        public override void OnMouseDown(MinigameMouseButton button, Vector2 mousePos, Rectangle canvasRect)
        {
            if (button != MinigameMouseButton.Left ||
                canvasRect == Rectangle.Empty ||
                _visualState != PendingVisualState.None)
            {
                return;
            }

            EnsureLayout(canvasRect);
            Rectangle animatedAssemblyRect = ComputeAnimatedAssemblyRect(_cachedBaseAssemblyRect);
            UpdateBoltCentersForRect(animatedAssemblyRect);

            float hitRadius = _cachedBoltRadius + S(6.5f);

            for (int i = 0; i < 4; i++)
            {
                if (!UiGeometry.IsPointInCircle(mousePos, _boltCenters[i], hitRadius)) continue;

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

                TriggerFailureSequence(i);
                return;
            }

            if (UiGeometry.ContainsPoint(animatedAssemblyRect, mousePos))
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
    }
}
#endif
