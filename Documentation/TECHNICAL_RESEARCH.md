# Pesquisa técnica e mapa de investigação

## Estado desta pesquisa

Esta é uma referência inicial de navegação pelos repositórios oficiais, não uma auditoria completa de todas as APIs. Os caminhos abaixo foram localizados no snapshot dos repositórios registrado em `SOURCES.md`. Antes de implementar, confirme novamente o conteúdo na referência compatível com a versão alvo.

## 1. Barotrauma

Repositório: https://github.com/FakeFishGames/Barotrauma

### Reparo

- `Barotrauma/BarotraumaShared/SharedSource/Items/Components/Repairable.cs`
- `Barotrauma/BarotraumaClient/ClientSource/Items/Components/Repairable.cs`
- `Barotrauma/BarotraumaServer/ServerSource/Items/Components/Repairable.cs`

Investigar em conjunto:

- Ciclo de vida de `Repairable`.
- `StartRepairing`, `RepairBoost`, `Update` e métodos relacionados, confirmando as assinaturas na revisão alvo.
- `ServerEventRead`, `ServerEventWrite`, `ClientEventRead` e `ClientEventWrite`.
- `CurrentFixer`, `CurrentFixerAction`, `RequiredSkills`, `HasRequiredItems` e limiares de reparo, se presentes na versão alvo.
- Cálculo de duração, condição recuperada, deterioração e efeitos associados ao sucesso/falha.
- Diferenças entre código compartilhado, cliente e servidor.

Não assumir que nomes ou assinaturas encontrados na branch atual existiam na versão 1.6.18.1.

### Habilidades

- `Barotrauma/BarotraumaShared/SharedSource/Characters/Jobs/Skill.cs`
- `Barotrauma/BarotraumaShared/SharedSource/Characters/SkillSettings.cs`
- `Barotrauma/BarotraumaShared/SharedSource/Items/Components/ItemComponent.cs`

Verificar como o jogo representa nível, limites, ganho de XP, habilidades exigidas por componentes e modificadores. O projeto quer usar habilidade para alterar parâmetros de minigame, mas não deve substituir ou duplicar a progressão nativa sem necessidade.

### Física e movimento do submarino

- `Barotrauma/BarotraumaShared/SharedSource/Map/SubmarineBody.cs`
- `Barotrauma/BarotraumaClient/ClientSource/Map/Submarine.cs`
- `Barotrauma/BarotraumaShared/SharedSource/Map/Submarine.cs`

O caminho `SubmarineBody.cs` contém `Velocity` associado a `Body.LinearVelocity` no snapshot consultado. Isso é evidência de velocidade linear, não prova que a velocidade constante deva afetar a dificuldade do minigame. A decisão aprovada é não penalizar significativamente movimento constante. Investigue aceleração, impactos, deslocamento vertical e oscilação apenas quando houver variáveis físicas reais e mensuráveis na versão alvo. Não usar nomes inventados nem inferir propriedades por conveniência.

### Eletricidade, dano e efeitos

- `Barotrauma/BarotraumaShared/SharedSource/Items/Components/ElectricalDischarger.cs`
- `Barotrauma/BarotraumaShared/SharedSource/StatusEffects/StatusEffect.cs`
- `Barotrauma/BarotraumaShared/SharedSource/Characters/Health/CharacterHealth.cs`
- `Barotrauma/BarotraumaShared/SharedSource/Characters/Health/Afflictions/`

Investigar como o jogo determina energia, aplica dano/ataques, processa efeitos de status e sincroniza consequências. O requisito aprovado é usar o comportamento nativo de choque quando houver falha em equipamento realmente energizado. Não tratar a aplicação direta de uma aflição pelo mod como equivalente ao choque nativo sem prova.

### Rede e integração

Pesquisar no repositório os mecanismos reais de eventos de entidade, leitura/escrita de mensagens, autoridade do servidor, validação de cliente e sincronização de condição. Confirmar o comportamento da versão alvo e revisar tanto o lado servidor quanto o cliente.

## 2. Neurotrauma C# (NTCS)

Repositório: https://github.com/LukakoE00/Neurotrauma-CS

O README consultado descreve NTCS como uma reescrita majoritariamente em C#, com uma parte em Lua, e apresenta projetos separados `ClientProject`, `ServerProject`, `SharedProject` e `Assets`.

Arquivos/pastas localizados:

- `README.md`
- `SharedProject/SharedSource/Components/Afflictions/AfflictionData.cs`
- `SharedProject/SharedSource/HarmonyPatches/OnDamaged.cs`
- `ClientProject/`
- `ServerProject/`
- `SharedProject/`
- `Assets/Content/XML/Afflictions/`

`OnDamaged.cs` no snapshot consultado declara pontos de extensão como `ModifyingOnDamagedHooks` e `OnDamagedHooks`, além de métodos relacionados ao processamento de dano. Isso não autoriza o mod a chamar esses membros diretamente sem verificar acessibilidade, estabilidade e compatibilidade com a versão instalada.

A ponte `NeurotraumaBridge` do Repair Tasks Evolved deve:

- Funcionar sem carregar ou referenciar obrigatoriamente assemblies do NTCS.
- Detectar a presença do mod de modo seguro.
- Evitar referências estáticas a tipos que não existem quando NTCS está ausente.
- Verificar identificadores de aflições na versão instalada, sem presumir que nomes usados por versões antigas continuam válidos.
- Não duplicar dano, choque, aflições, efeitos ou tratamentos nativos.
- Tratar falha de detecção como ausência de integração, não como falha fatal do mod.

## 3. NTCS Addons

Repositório: https://github.com/LukakoE00/NTCS-Addons

O README consultado descreve o repositório como uma lista de addons ajustados para NTCS e diferencia addons ajustados, em trabalho e candidatos a ajuste. O repositório inclui conteúdo em C#, Lua e XML, dependendo do addon.

Uso permitido nesta pesquisa:

- Procurar exemplos reais de integração de addons.
- Entender quais partes são implementadas em Lua, C# ou XML.
- Identificar alterações necessárias em addons específicos.

Não usar o código de um addon como prova de API estável do NTCS ou do Barotrauma. Confirmar qualquer API no repositório principal correspondente.

## 4. Perguntas que continuam abertas

- Qual tag/commit do Barotrauma corresponde exatamente à versão 1.6.18.1 declarada pelo mod?
- Qual release/commit do NTCS deve ser suportada na primeira versão pública?
- Quais efeitos nativos do `Repairable` são executados em falha elétrica na versão alvo?
- Quais sinais físicos reais são acessíveis para detectar impactos e aceleração do submarino?
- Como preservar XP, conquistas, efeitos de ferramentas e deterioração sem duplicar os mecanismos vanilla?
- Qual é a estratégia de integração com NTCS que evita referência obrigatória a assemblies externos?

Essas perguntas devem permanecer pendentes até que exista evidência no código e/ou teste reproduzível.