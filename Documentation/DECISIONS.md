# Registro de decisões

Este documento separa decisões de design aprovadas anteriormente pelo responsável do projeto de comportamentos observados no pacote XML. Uma decisão aprovada não deve ser considerada implementada sem comprovação no código e testes.

## 1. Decisões de design previamente aprovadas

| ID | Decisão | Estado na captura XML |
|---|---|---|
| D-001 | Um minigame por tentativa, sem sequência | Implementado no código (`MinigameId` único por `RepairSession`); validar em jogo |
| D-002 | Seleção ocorre uma vez por tentativa e não muda durante a atividade | Implementado no código (`SessionManager` + `RepairSession`); validar em jogo |
| D-003 | Minigames representam manutenção do equipamento | Implementado nas 16 atividades concretas; revisar equilíbrio em jogo |
| D-004 | Sucesso recupera condição até o máximo | Implementado em `ServerSessionController.ApplySuccessOutcome` |
| D-005 | Falha aplica o dobro das penalidades nativas | Implementado em `FailurePenaltyService` |
| D-006 | Choque em falha somente se equipamento estiver energizado | Implementado em `ElectricalStateInspector`; validar limiares em jogo |
| D-007 | Choque em falha elétrica aplica `ActionType.OnFailure` do `Repairable` quando presente e utiliza fallback nativo (`electricshock` + `stun`) via `FailurePenaltyService` quando o prefab não define efeito `OnFailure` | Aprovada e implementada em `FailurePenaltyService`; validar em execução na versão 1.6.18.1 |
| D-008 | Habilidade altera parâmetros de dificuldade, com limites | Implementado em `DifficultyCalculator` (`0.15f` a `1.00f`) e consumido nos minigames |
| D-009 | Movimento constante não deve gerar penalidade relevante | Implementada em `DifficultyCalculator.ComputeRawSubmarineInstability` (peso de velocidade constante removido; usa apenas aceleração linear e picos de impacto) |
| D-010 | Acelerações e impactos elevam dificuldade tornando cursor erratico | Implementada em `SubmarineMotionTracker` (aceleração linear + detecção de picos de impulso/impacto com decaimento) |
| D-011 | Habilidade alta ajuda a compensar condições adversas sem trivializar | Implementado em `DifficultyCalculator.ComputeFinalDifficulty`; validar equilíbrio em jogo |
| D-012 | Cancelamento mantém o mesmo minigame para o mesmo jogador/equipamento | Implementada em `SessionManager` (`_persistedSelections` por `(CharacterId, ItemId)`) e `ServerSessionController`; limpa apenas em sucesso, falha ou remoção do item |
| D-013 | Seleção considera estado do equipamento quando há indicadores confiáveis | Implementado em `MinigameCatalog.SelectWeightedMinigame` (ponderação por `conditionFraction < 0.25f`) |
| D-014 | Sem indicador elegível, usar pool completa da categoria | Implementado em `MinigameCatalog.GetForCategory` |
| D-015 | Gravidade do dano influencia dificuldade e pesos | Implementado via `InitialCondition` e pesos em `MinigameCatalog` |
| D-016 | Sucesso concede XP e conquistas originais | XP concedido em `ApplySuccessOutcome`; gancho `SteamAchievementManager.OnItemRepaired` invocado via reflexão segura (pendente validação em jogo) |
| D-017 | Ferramentas preservam efeitos e desgaste originais | `HasRequiredItems` e `ApplyStatusEffects(ActionType.OnSuccess)` implementados; confirmar desgaste em execução |
| D-018 | Reparo concluído reinicia deterioração equivalente a `ResetDeterioration()` | Implementada em `ServerSessionController.ApplySuccessOutcome` via `repairable.ResetDeterioration()` (pendente compilação/teste em 1.6.18.1) |
| D-019 | Bypass convencional cresce com habilidade e severidade, nunca chegando a 100% | Implementado em `DifficultyCalculator.ShouldBypassMinigame`; revisar curva com o responsável se necessário |
| D-020 | Compatibilidade com Neurotrauma é obrigatória, sem dependência obrigatória | Implementado em `NeurotraumaBridge` sem referência estática a assemblies NTCS |
| D-021 | Distância de cancelamento usa distância original de interação | Implementada em `ServerSessionController.IsWithinReach` usando `item.InteractDistance` sem multiplicador extra |
| D-022 | Host pode definir política para clientes sem mod | Implementado em `ModSettings`, `ClientHandshakeGuard` e `ServerLobbySettingsPatch` (`AllowVanilla`, `BlockRepair`, `KickClient`) |

## 2. Quantidade de minigames por categoria (Catálogo Consolidado)

| Categoria (`EquipmentCategory`) | Implementações Ativas | Minigames |
|---|---:|---|
| Monitor de status (`StatusMonitor`) | 2 | `Monitor_CalibrateSensors`, `Monitor_ReconnectCables` |
| Terminal de navegação (`NavigationTerminal`) | 3 | `Nav_CalibrateGyroscope`, `Nav_AlignCoordinates`, `Nav_ReconnectComponents` |
| Distribuição elétrica / caixa de junção (`PowerDistributor`) | 2 | `Dist_ReconnectWires`, `Dist_TightenTerminals` |
| Motor (`Engine`) | 1 | `Engine_ShaftSkillCheck` |
| Bomba pequena (`SmallPump`) | 1 | `SmallPump_PipeGrid5x5` |
| Bombas de lastro / grandes (`LargePump`) | 2 | `LargePump_PipeGrid5x5`, `LargePump_CleanFilter` |
| Baterias (`Battery`) | 1 | `Battery_BalanceCells` |
| Gerador de oxigênio (`OxygenGenerator`) | 2 | `O2_CalibrateMix`, `O2_SealLeaks` |
| Reator nuclear (`NuclearReactor`) | 2 | `Reactor_Minesweeper`, `Reactor_PipeGrid7x7` |
| **Total** | **16** | **16 minigames ativos em 9 categorias** |

**Aprovada:** O catálogo consolidado em `MinigameCatalog.cs` e `MinigameRegistrar.cs` registra exatamente os **16 minigames concretos** efetivamente implementados e localizados (incluindo `Reactor_Minesweeper` 9×9 lógico e `Reactor_PipeGrid7x7` no Reator Nuclear, e a reativação dos 3 minigames de `NavigationTerminal`), eliminando entradas fantasma sem implementação no cliente.

## 3. Valores configurados

- Condição após sucesso: `item.MaxCondition`.
- Condição após falha: `0f`.
- Bypass de habilidade: habilitado por padrão no XML (`BypassMinConditionFraction = 0.40`, `BypassMinSkillSurplus = 30`).
- Multiplicador de movimento: `1.0`.
- Choque elétrico em falha: habilitado por padrão.
- Política de cliente sem mod: `AllowVanilla`.
- Timeout de handshake: 12 segundos.
- Timeout máximo de sessão no controlador: 180 segundos.
- Distância máxima de sessão: `item.InteractDistance > 0f ? item.InteractDistance : 120f`.
- Fator de habilidade: limitado entre `0.15f` e `1.00f`.
- Instabilidade: aceleração linear normalizada e picos de impacto (`Math.Max(accelNorm, impactNorm)`), sem penalidade por velocidade constante.

## 4. Processo para novas decisões

Toda nova decisão deve registrar:

- ID sequencial.
- Data.
- Contexto e problema.
- Opções consideradas.
- Decisão aprovada.
- Justificativa.
- Arquivos afetados.
- Testes necessários.
- Estado: proposta, aprovada, implementada ou validada.

Não substitua uma decisão aprovada sem registrar a alteração e seu motivo.