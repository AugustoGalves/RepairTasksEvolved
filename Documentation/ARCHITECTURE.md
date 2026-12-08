## 4. Classificação de equipamento

`EquipmentClassifier.Classify` verifica a existência de `Repairable`, componentes Barotrauma e identificadores/tags do prefab. A ordem de classificação observada é:

1. `NuclearReactor` (`Reactor`)
2. `NavigationTerminal` (`Steering`)
3. `StatusMonitor` (`StatusHUD`)
4. `Engine` (`Engine`)
5. `OxygenGenerator` (`OxygenGenerator`)
6. `Battery` (`PowerContainer`)
7. `LargePump` / `SmallPump` (`Pump`, diferenciados por tag/ID ou `Math.Abs(pump.MaxFlow) >= 120f`)
8. `PowerDistributor` (`PowerTransfer`)

A classificação retorna `Unsupported` quando não encontra correspondência.

## 5. Catálogo e seleção

`MinigameCatalog` mantém registros por `MinigameId` e `EquipmentCategory` para os **16 minigames ativos**. `MinigameDescriptor` armazena:

- ID e categoria.
- Chave de localização (`TitleLocalizationKey`).
- Identificador de habilidade principal (`PrimarySkillIdentifier`).
- Peso base (`BaseWeight`).
- Tempo mínimo de conclusão (`MinCompletionSeconds`).
- Sensibilidade ao movimento (`MotionSensitivity`).
- Dimensões do overlay (`OverlayWidth` e `OverlayHeight`).

A seleção ponderada (`SelectWeightedMinigame`) favorece tarefas estruturais quando `conditionFraction < 0.25f` e tarefas de calibração/diagnóstico quando o dano é moderado.

## 8. Cliente e minigames

`ClientSessionController` chama `MinigameRegistrar.RegisterAll()`, recebe início e fim de sessão, cria `CompactOverlayFrame`, atualiza movimento e interface, envia o resultado ao servidor e fecha o overlay.

`ClientMinigameFactory` mapeia os 16 `MinigameId` ativos para construtores de `IRepairMinigame`. Há uma implementação de fallback (`UnregisteredPlaceholderMinigame`) para IDs sem construtor registrado.

`IRepairMinigame` expõe `MinigameMouseButton` (`Left = 0`, `Middle = 1`, `Right = 2`). `CompactOverlayFrame` despacha `MinigameMouseButton.Right` dentro do `canvasRect` para os minigames do Reator (`Reactor_Minesweeper` e `Reactor_PipeGrid7x7`), enquanto cliques direitos fora do canvas ou a tecla `ESC` cancelam a sessão.

As implementações concretas ficam em `CSharp/Client/Minigames/Implementations`, agrupadas por categoria de equipamento. `RepairMinigameBase` fornece comportamento compartilhado.

## 12. Configuração e localização

- `ModSettings.xml`: valores padrão de configuração (persistidos em `LocalApplicationData/RepairTasksEvolved/ModSettings.xml`).
- `ModConsoleCommands.cs`: comandos de console (`rte_policy`, `rte_bypass`, `rte_motion`, `rte_shock`).
- `RunConfig.xml`: pastas de script para cliente (`CSharp/Shared`, `CSharp/Client`) e servidor (`CSharp/Shared`).
- `filelist.xml`: metadados do pacote, sprites, versão do mod (`1.0.0`) e versão de jogo declarada (`1.6.18.1`).
- `Localization/English/English.xml` (EN).
- `Localization/Portuguese/PT-BR.xml` (PT-BR).
- `Localization/Russian/Russian.xml` (RU).