# Repair Tasks Evolved

Mod C# para Barotrauma que introduz minigames de manutenção como alternativa ao reparo convencional de equipamentos compatíveis.

## Instalação do mod no Barotrauma

1. Habilite C# Scripting no ambiente Barotrauma.
2. Instale Lua For Barotrauma, conforme indicado pelo README original.
3. Extraia a pasta do mod em `LocalMods/RepairTasksEvolved`.
4. Ative o mod no menu de mods.

## Fontes oficiais obrigatórias para desenvolvimento

- [Código fonte oficial do Barotrauma](https://github.com/FakeFishGames/Barotrauma)
- [Código fonte oficial do Neurotrauma C# (NTCS)](https://github.com/LukakoE00/Neurotrauma-CS)
- [Código fonte oficial do Neurotrauma Addons](https://github.com/LukakoE00/NTCS-Addons)

Antes de implementar APIs ou comportamentos, a IA deve consultar `Documentation/SOURCES.md` e `Documentation/TECHNICAL_RESEARCH.md`. 
A branch principal do Barotrauma não deve ser presumida compatível com a versão `1.6.18.1` declarada no `filelist.xml`; confirme tag ou commit correspondente. 
O mod DEVE ser compatível com NTCS, porém ele é opcional e não pode se tornar dependência obrigatória.

## Visão geral

O código analisado contém:

- Entrada do plugin C# por `PluginEntry`.
- Interceptação de operações de reparo por patches Harmony em `Repairable`.
- Classificação de equipamentos em nove categorias.
- Catálogo de 28 identificadores de minigame.
- Controladores separados para cliente e servidor.
- Sessões de reparo identificadas por GUID.
- Comunicação de rede para início, resultado e encerramento de sessões.
- Cálculo de fator de habilidade e instabilidade do submarino.
- Penalidade de falha e inspeção de estado elétrico.
- Ponte de compatibilidade com estados de personagem e aflições.
- Interface compacta, áudio e localização em inglês e português brasileiro.

## Requisitos e ambiente

O `filelist.xml` declara `gameversion="1.6.18.1"` e versão do mod `1.0.0`.

O `README.md` original recomenda Lua For Barotrauma e C# Scripting habilitado. O `RunConfig.xml` registra scripts compartilhados no servidor e scripts compartilhados e de cliente no cliente.

Atenção: o pacote XML não inclui um `.csproj`, `.sln`, arquivos de dependências ou artefatos compilados. Portanto, esta documentação não confirma o procedimento completo de build nem todas as dependências necessárias.

## Configurações

O arquivo `ModSettings.xml` contém:

| Atributo | Valor padrão no XML | Função |
|---|---:|---|
| `UnmoddedPolicy` | `AllowVanilla` | Política para clientes sem o mod |
| `EnableHighSkillBypass` | `true` | Habilita bypass por habilidade |
| `BypassMinConditionFraction` | `0.40` | Limite de condição usado pelo bypass |
| `BypassMinSkillSurplus` | `30` | Excedente de habilidade exigido |
| `SubmarineMotionMultiplier` | `1.0` | Multiplicador de instabilidade |
| `EnableElectricalShockOnFailure` | `true` | Habilita a penalidade elétrica configurada |
| `HandshakeTimeoutSeconds` | `12` | Prazo do handshake |

Os comandos documentados:

- `rte_policy [AllowVanilla|BlockRepair|KickClient]`
- `rte_bypass [true|false]`
- `rte_motion [0.0 - 2.0]`
- `rte_shock [true|false]`

A presença de `KickClient` na enumeração e na sintaxe do comando não comprova, por si só, que a desconexão esteja implementada. Verifique `ClientHandshakeGuard` e `ModConsoleCommands` antes de anunciar esse comportamento.

## Estrutura do código

- `CSharp/Shared/Core`: inicialização, classificação, sessões e dificuldade.
- `CSharp/Shared/Minigames`: catálogo e descritores.
- `CSharp/Shared/Networking`: pacotes e transporte.
- `CSharp/Shared/Patches`: integração Harmony.
- `CSharp/Shared/Server`: autoridade, validação e penalidades.
- `CSharp/Shared/Compatibility`: ponte de compatibilidade.
- `CSharp/Client`: interface, áudio, minigames e rastreamento de movimento.
- `Localization`: inglês e português brasileiro.

## Limitações conhecidas da captura

1. A implementação de choque alternativo deve ser revisada: o código procura prefabs `electricshock` ou `burn` e `stun`, e aplica aflições diretamente quando não encontra efeitos nativos de falha. Isso não deve ser descrito como uso exclusivamente de mecânica nativa sem validação no código do Barotrauma.
2. O sistema de movimento usa velocidade e aceleração linear; não há evidência, nesta captura, de uso de impactos ou movimento vertical/oscilações como entradas independentes.

## Documentos do projeto

- `Documentation/PROJECT.md`: objetivo e escopo.
- `Documentation/ARCHITECTURE.md`: arquitetura observada.
- `Documentation/DECISIONS.md`: decisões anteriores e divergências com o código.
- `Documentation/TASKS.md`: pendências e verificações.
- `Documentation/SOURCES.md`: fontes oficiais e regras de evidência.
- `Documentation/TECHNICAL_RESEARCH.md`: mapa de pesquisa técnica.
- `Documentation/COMPATIBILITY.md`: compatibilidade com Neurotrauma.
- `Documentation/TEST_PLAN.md`: plano de testes.
- `Documentation/CHANGELOG.md`: histórico documental.
- `AGENTS.md`: regras gerais para agentes de IA.
- `GEMINI.md`: instruções específicas para Gemini.

## Regra de manutenção

Ao alterar o código, atualize os documentos afetados. Registre decisões aprovadas em `Documentation/DECISIONS.md`, tarefas em `Documentation/TASKS.md` e mudanças relevantes em `README.md` ou `Documentation/ARCHITECTURE.md`. Não marque uma funcionalidade como concluída sem evidência de implementação e validação.