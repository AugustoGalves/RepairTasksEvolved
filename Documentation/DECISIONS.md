# Registro de decisões

Este documento separa decisões de design aprovadas anteriormente pelo responsável do projeto de comportamentos observados no pacote XML. Uma decisão aprovada não deve ser considerada implementada sem comprovação no código e testes.

## 1. Decisões de design previamente aprovadas

| ID | Decisão | Estado na captura XML |
|---|---|---|
| D-001 | Um minigame por tentativa, sem sequência | Compatível com o fluxo de um `MinigameId` por `RepairSession`; validar em jogo |
| D-002 | Seleção ocorre uma vez por tentativa e não muda durante a atividade | O ID é armazenado na sessão; persistência após cancelamento não está demonstrada |
| D-003 | Minigames representam manutenção do equipamento | Intenção de design; revisar coerência e realismo de cada implementação |
| D-004 | Sucesso recupera condição até o máximo | Implementado em `ApplySuccessOutcome` |
| D-005 | Falha leva condição do equipamento a 0% | Implementado em `FailurePenaltyService` |
| D-006 | Choque em falha somente se equipamento estiver energizado | Há `ElectricalStateInspector`; limiares e cobertura precisam validação |
| D-007 | Choque em falha elétrica aplica `ActionType.OnFailure` do `Repairable` quando presente e utiliza fallback nativo (`electricshock` + `stun`) via `FailurePenaltyService` quando o prefab não define efeito `OnFailure` | Aprovada e implementada em `FailurePenaltyService`; validar em execução na versão 1.6.18.1 |
| D-008 | Habilidade altera parâmetros de dificuldade, com limites | Há fator de habilidade e usos em minigames; revisar se todos os minigames o utilizam adequadamente |
| D-009 | Movimento constante não deve gerar penalidade relevante | Implementada em `DifficultyCalculator.ComputeRawSubmarineInstability` (peso de velocidade constante removido; usa apenas aceleração linear e picos de impacto) |
| D-010 | Acelerações e impactos elevam dificuldade | Implementada em `SubmarineMotionTracker` (aceleração linear + detecção de picos de impulso/impacto com decaimento) |
| D-011 | Habilidade alta ajuda a compensar condições adversas sem trivializar | Fórmula limita fatores; equilíbrio precisa teste |
| D-012 | Cancelamento mantém o mesmo minigame para o mesmo jogador/equipamento | Implementada em `SessionManager` (`_persistedSelections` por `(CharacterId, ItemId)`) e `ServerSessionController`; limpa apenas em sucesso, falha ou remoção do item |
| D-013 | Seleção considera estado do equipamento quando há indicadores confiáveis | A seleção ponderada existe; correspondência completa entre indicadores e estados não está comprovada |
| D-014 | Sem indicador elegível, usar pool completa da categoria | Deve ser validado no catálogo completo |
| D-015 | Gravidade do dano influencia dificuldade e pesos | A sessão armazena condição inicial e catálogo tem pesos; uso completo da severidade requer auditoria |
| D-016 | Sucesso concede XP e conquistas originais | XP concedido em `ApplySuccessOutcome`; gancho `SteamAchievementManager.OnItemRepaired` invocado via reflexão segura (pendente validação em jogo) |
| D-017 | Ferramentas preservam efeitos e desgaste originais | Verificação pendente; o código verifica ferramentas e aplica `OnSuccess`, mas desgaste precisa comprovação |
| D-018 | Reparo concluído reinicia deterioração equivalente a `ResetDeterioration()` | Implementada em `ServerSessionController.ApplySuccessOutcome` via `repairable.ResetDeterioration()` (pendente compilação/teste em 1.6.18.1) |
| D-019 | Bypass convencional cresce com habilidade e severidade, nunca chegando a 100% | Há `ShouldBypassMinigame`; fórmula e curva precisam comparação com a decisão aprovada |
| D-020 | Compatibilidade com Neurotrauma é obrigatória, sem dependência obrigatória | Há ponte opcional; compatibilidade real precisa testes com e sem o mod |
| D-021 | Distância de cancelamento usa distância original de interação | Implementada em `ServerSessionController.IsWithinReach` usando `item.InteractDistance` sem multiplicador extra |
| D-022 | Host pode definir política para clientes sem mod | Existem `AllowVanilla`, `BlockRepair`, `KickClient`; implementação efetiva de kick precisa auditoria |

## 2. Quantidade de minigames por categoria


| Categoria  | Catálogo XML |
|---|---:|
| Monitor de status | 2 |
| Terminal de navegação | 3 |
| Distribuição elétrica / caixa de junção | 3 em uma categoria combinada |
| Motor | 3 |
| Bomba pequena | 4 |
| Bombas de lastro A/B | 3 |
| Baterias | 3 |
| Gerador de oxigênio | 3 |
| Reator nuclear | 4 |
| **Total** | **28** |

**Aprovada:** A distribuição atual de 28 minigames distribuídos nas 9 categorias acima (incluindo combinação de Distribuidor/Junction Box, adição de Gerador de Oxigênio, 3 em Bombas de Lastro, 3 em Baterias e 4 em Reator) é a especificação oficial vigente do catálogo (`MinigameCatalog`).

## 3. Valores configurados

- Condição após sucesso: `item.MaxCondition`.
- Condição após falha: `0f`.
- Bypass de habilidade: habilitado por padrão no XML.
- Multiplicador de movimento: `1.0`.
- Choque elétrico em falha: habilitado por padrão.
- Política de cliente sem mod: `AllowVanilla`.
- Timeout de handshake: 12 segundos.
- Timeout máximo de sessão no controlador: 180 segundos.
- Distância máxima de sessão: `Math.Max(item.InteractDistance, 120f) * 1.45f`.
- Fator de habilidade: limitado entre 0.15 e 1.00.
- Instabilidade: velocidade e aceleração linear combinadas, com 35% e 65%, respectivamente.

Esses valores são fatos da captura, não necessariamente decisões finais de balanceamento.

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