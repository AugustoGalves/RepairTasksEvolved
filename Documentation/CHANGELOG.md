# Changelog da documentação
## 2026-12-03 — Revisão e Correções Estruturais

### Código e Arquitetura
- **Sincronização de Lobby (`ServerLobbySettingsPatch.cs`, `ModNetworkHandler.cs`, `NetPacketType.cs`)**: Adicionado pacote `UpdateSettings = 7` com verificação de permissão (`OwnerConnection` ou `ClientPermissions.ManageSettings`) para aplicar, salvar e replicar alterações do lobby no servidor.
- **Persistência de Configurações (`ModSettings.cs`)**: `ModSettings.xml` passa a ser salvo em `LocalApplicationData/RepairTasksEvolved/ModSettings.xml`, usando o arquivo do pacote apenas como semente padrão.
- **Patch `Repairable.ServerEventRead` (`RepairablePatches.cs`)**: Removido o bloqueio de leitura antes do consumo de `IReadMessage`; interceptação mantida via `StartRepairingPrefix` com guarda defensiva em `ServerEventReadPostfix`.
- **UI e Input (`CompactOverlayFrame.cs`, `ClientSessionController.cs`, `MinigameRenderHelpers.cs`)**:
  - Supressão do menu de pausa ao pressionar `ESC` via `GUI.PreventPauseMenuToggle` (restaurado ao fechar/descartar).
  - Janela agora respeita `MinigameDescriptor.OverlayWidth` e `OverlayHeight`.
  - Fator `UiBoost` unificado com `MinigameContext.DefaultDisplayBoost` (`1.45f`).
- **Áudio (`MinigameAudioController.cs`)**: Cache de `Sound?` por canal para evitar varreduras repetidas em `LoadedSounds`.
- **Regras de Gameplay (`DifficultyCalculator.cs`, `SubmarineMotionTracker.cs`, `SessionManager.cs`, `ServerSessionController.cs`)**:
  - Removida penalidade por velocidade constante (D-009) e adicionada detecção de picos de impacto com decaimento (D-010).
  - Persistência de seleção de minigame após cancelamento por `(CharacterId, ItemId)` (D-012).
  - Chamada a `repairable.ResetDeterioration()` (D-018) e tentativa segura de notificação de conquista (D-016).
  - Distância de alcance alinhada a `item.InteractDistance` (D-021).
- **Localização (`RepairMinigameBase.cs`, 28 minigames, `English.xml`, `PT-BR.xml`)**: Extraídas 175 chaves de texto interno dos minigames e UI do lobby para `English.xml` e `PT-BR.xml`.

### Documentação
- `DECISIONS.md`: Atualizadas D-007 e distribuição do catálogo (28 minigames em 9 categorias) para refletir o comportamento aprovado; atualizado estado de D-009, D-010, D-012, D-016, D-018 e D-021.
- Nota: Compilação e testes em execução no Barotrauma `1.6.18.1` continuam pendentes.
