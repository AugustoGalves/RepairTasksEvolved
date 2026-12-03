# Tarefas e estado do projeto

## Legenda

- **Pendente:** ainda precisa ser executado.
- **Em revisão:** há código, mas falta auditoria ou validação.
- **Implementado no código:** existe implementação identificável na captura, sem implicar teste bem-sucedido.
- **Validado:** exige evidência de teste reproduzível.

## 1. Auditoria técnica imediata

| ID | Tarefa | Estado |
|---|---|---|
| T-001 | Obter o repositório original completo, incluindo `.csproj`, `.sln`, referências e dependências | Pendente |
| T-002 | Confirmar build contra Barotrauma 1.6.18.1 | Pendente |
| T-003 | Revisar todas as APIs Harmony e assinaturas usadas contra o código-fonte da versão alvo | Pendente |
| T-004 | Compilar cliente e servidor e registrar erros/avisos | Pendente |
| T-005 | Executar smoke test de carregamento do plugin | Pendente |
| T-006 | Criar matriz de testes singleplayer, host, cliente e servidor dedicado | Pendente |

## 2. Reconciliar decisões e implementação

| ID | Tarefa | Estado |
|---|---|---|
| T-010 | Resolver escopo final por categoria e quantidade de minigames | Pendente |
| T-011 | Revisar contribuição da velocidade constante na dificuldade | Em revisão |
| T-012 | Definir e implementar a influência de impactos, se tecnicamente viável | Pendente |
| T-013 | Implementar ou comprovar persistência da seleção após cancelamento | Pendente |
| T-014 | Confirmar seleção condicionada ao estado e gravidade do dano | Em revisão |
| T-015 | Comparar a curva de bypass com a regra aprovada e garantir que nunca alcance 100% | Em revisão |
| T-016 | Revisar distância de cancelamento contra a distância original de interação | Em revisão |
| T-017 | Comprovar concessão de conquistas originais | Pendente |
| T-018 | Comprovar desgaste e efeitos originais das ferramentas | Pendente |
| T-019 | Implementar e testar reset de deterioração equivalente a `ResetDeterioration()` | Pendente |

## 3. Falha elétrica e Neurotrauma

| ID | Tarefa | Estado |
|---|---|---|
| T-020 | Auditar `ElectricalStateInspector` contra os componentes elétricos reais | Em revisão |
| T-021 | Substituir ou validar o fallback de aflições para cumprir a decisão de choque nativo | Pendente |
| T-022 | Testar falha em equipamento energizado e desenergizado | Pendente |
| T-023 | Testar integração com Neurotrauma instalado e ausente | Pendente |
| T-024 | Confirmar identificadores e semântica das aflições usadas para destreza manual | Pendente |
| T-025 | Verificar ausência de efeitos duplicados ou aflições duplicadas | Pendente |

## 4. Multiplayer e segurança

| ID | Tarefa | Estado |
|---|---|---|
| T-030 | Testar duas pessoas tentando reparar o mesmo item | Pendente |
| T-031 | Testar um jogador tentando abrir duas sessões | Pendente |
| T-032 | Testar pacotes duplicados, atrasados e fora de ordem | Pendente |
| T-033 | Revisar validação de remetente, personagem, sessão e entidade | Em revisão |
| T-034 | Testar desconexão, morte, inconsciência, perda de alcance e perda de ferramenta | Pendente |
| T-035 | Confirmar comportamento real de `KickClient` | Pendente |
| T-036 | Testar clientes sem mod para cada política | Pendente |

## 5. Interface e minigames

| ID | Tarefa | Estado |
|---|---|---|
| T-040 | Testar overlay em resoluções e proporções diferentes | Pendente |
| T-041 | Testar mouse, teclado, cancelamento e foco da interface | Pendente |
| T-042 | Revisar todas as 28 implementações quanto a sucesso, falha e estados extremos | Pendente |
| T-043 | Confirmar registro de todos os IDs no `ClientMinigameFactory` | Em revisão |
| T-044 | Verificar textos e chaves de localização em inglês e PT-BR | Pendente |
| T-045 | Testar sons em ambientes sem assets correspondentes | Pendente |

## 6. Documentação e distribuição

| ID | Tarefa | Estado |
|---|---|---|
| T-050 | Atualizar README com dependências e instalação validadas | Pendente |
| T-051 | Documentar processo de build e empacotamento | Pendente |
| T-052 | Criar changelog de versões | Pendente |
| T-053 | Criar testes automatizados para lógica independente do jogo, quando viável | Pendente |
| T-054 | Criar checklist de release | Pendente |

## 7. Implementações identificadas na captura

As seguintes partes possuem código identificável, mas ainda exigem testes:

- Inicialização do plugin e ciclo de vida.
- Patches Harmony para início e atualização do reparo.
- Classificação de equipamentos.
- Catálogo e descritores de minigame.
- Registradores Stage4 a Stage7.
- Fábrica de minigames do cliente.
- Sessões e bloqueio por item/personagem.
- Cálculo de habilidade e movimento.
- Controlador de sessão do servidor.
- Handshake e mensagens de rede.
- Penalidade de falha e inspeção elétrica.
- Overlay, áudio e localizações.

**Regra:** não converter um item para “Validado” apenas porque o arquivo existe ou porque o código parece plausível.


## 8. Pesquisa das fontes oficiais

| ID | Tarefa | Estado |
|---|---|---|
| SRC-001 | Identificar tag/commit do Barotrauma correspondente a 1.6.18.1 | Pendente |
| SRC-002 | Confirmar as assinaturas de `Repairable` nas partes Shared, Client e Server da versão alvo | Pendente |
| SRC-003 | Confirmar as APIs reais de choque, dano e energia da versão alvo | Pendente |
| SRC-004 | Confirmar os dados físicos reais disponíveis para aceleração e impactos | Pendente |
| SRC-005 | Definir release/commit do NTCS suportado | Pendente |
| SRC-006 | Auditar a ponte opcional contra a versão do NTCS escolhida | Pendente |
| SRC-007 | Usar NTCS Addons apenas como referência de exemplos, confirmando APIs no NTCS principal | Pendente |
| SRC-008 | Registrar caminhos, símbolos e commits para cada API utilizada | Pendente |

Consulte `SOURCES.md` e `TECHNICAL_RESEARCH.md`. A pesquisa de branches atuais já foi iniciada, mas a correspondência exata entre o commit atual de `master` e Barotrauma 1.6.18.1 ainda não foi confirmada.