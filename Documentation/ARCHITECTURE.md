# Arquitetura observada

## 1. Visão geral

A captura apresenta uma arquitetura dividida entre código compartilhado e código exclusivo do cliente. A lógica de autoridade de sessão fica no lado servidor/singleplayer; a interface e a execução visual dos minigames ficam no cliente.

```text
Barotrauma
  |
  +-- PluginEntry
  |     +-- ModSettings
  |     +-- HarmonyBootstrap
  |     +-- ModConsoleCommands
  |     +-- ModNetworkHandler
  |     +-- SessionManager
  |     +-- ServerSessionController
  |     +-- ClientSessionController [CLIENT]
  |
  +-- Harmony patches
  |     +-- Repairable.StartRepairing
  |     +-- Repairable.ServerEventRead [SERVER]
  |     +-- Repairable.Update
  |
  +-- Servidor / Singleplayer
  |     +-- EquipmentClassifier
  |     +-- DifficultyCalculator
  |     +-- MinigameCatalog
  |     +-- RepairSession
  |     +-- FailurePenaltyService
  |     +-- ElectricalStateInspector
  |     +-- ClientHandshakeGuard
  |
  +-- Cliente
        +-- ClientSessionController
        +-- SubmarineMotionTracker
        +-- CompactOverlayFrame
        +-- ClientMinigameFactory
        +-- Minigame implementations
        +-- MinigameAudioController
```

## 2. Inicialização e ciclo de vida

`PluginEntry` implementa `IAssemblyPlugin`. Na inicialização, define a instância global, carrega configurações, detecta pacotes Neurotrauma, aplica patches Harmony, registra comandos e receptores de rede e inicializa as partes compartilhada, servidor e cliente conforme os símbolos de compilação.

O patch de `GameMain.Update` chama o ciclo de atualização do plugin. O descarte remove receptores, comandos, patches e sessões.

## 3. Interceptação do reparo

`RepairablePatches` contém prefixos Harmony para:

- `Repairable.StartRepairing`: intercepta a ação de reparo quando o controlador é autoritativo.
- `Repairable.ServerEventRead`: intercepta eventos de reparo recebidos pelo servidor.
- `Repairable.Update`: impede o update vanilla enquanto o item está bloqueado por uma sessão.

A decisão de interceptar ou permitir o fluxo vanilla é delegada a `ServerSessionController.TryInterceptRepairStart`.

## 4. Classificação de equipamento

`EquipmentClassifier.Classify` verifica a existência de `Repairable`, componentes Barotrauma e identificadores/tags do prefab. A ordem de classificação observada é reator, navegação, monitor de status, motor, gerador de oxigênio, bateria, bombas e distribuidor de energia.

A classificação retorna `Unsupported` quando não encontra correspondência.

## 5. Catálogo e seleção

`MinigameCatalog` mantém registros por ID e categoria. `MinigameDescriptor` armazena:

- ID e categoria.
- Chave de localização.
- Identificador de habilidade principal.
- Peso base.
- Tempo mínimo de conclusão.
- Sensibilidade ao movimento.
- Dimensões do overlay.

A seleção é ponderada e inclui modificadores para determinadas condições/categorias, conforme o código do catálogo. Não presumir que a seleção condicionada a indicadores de dano esteja completa sem revisar toda a implementação e seus testes.

## 6. Sessões

`RepairSession` guarda GUID da sessão, IDs de entidade do item e personagem, categoria, ID do minigame, seed aleatória, fator efetivo de habilidade, condição inicial e instante de criação.

`SessionManager` indexa sessões por GUID, item e personagem. Impede que o mesmo item ou personagem participe de duas sessões simultâneas.

## 7. Dificuldade e movimento

`DifficultyCalculator` compara habilidade do personagem com habilidade exigida pelo `Repairable`, aplica uma penalidade derivada de aflições reconhecidas pela ponte Neurotrauma e limita o fator efetivo.

A instabilidade bruta usa velocidade linear e aceleração linear do submarino. A fórmula observada normaliza velocidade por 18 e aceleração por 12, combina 35% de velocidade e 65% de aceleração e aplica `SubmarineMotionMultiplier`.

`SubmarineMotionTracker` amostra `Submarine.Velocity`, deriva aceleração pela diferença entre amostras, suaviza a instabilidade e calcula jitter visual. O descritor fornece `MotionSensitivity`.

A fórmula e os valores são implementação atual, não validação de equilíbrio. A documentação de design aprovada anteriormente exclui penalidade significativa por velocidade constante e pede influência de acelerações e impactos. A contribuição de velocidade constante no código precisa ser reconciliada.

## 8. Cliente e minigames

`ClientSessionController` registra os minigames, recebe início e fim de sessão, cria `CompactOverlayFrame`, atualiza movimento e interface, envia o resultado ao servidor e fecha o overlay.

`ClientMinigameFactory` mapeia `MinigameId` para construtores de `IRepairMinigame`. Os registradores Stage4 a Stage7 distribuem o registro por grupos. Há uma implementação placeholder para IDs sem construtor registrado.

As implementações concretas ficam em `CSharp/Client/Minigames/Implementations`, agrupadas por categoria de equipamento. `RepairMinigameBase` fornece comportamento compartilhado.

## 9. Rede e autoridade

`ModNetworkHandler` define o protocolo de mensagens e os eventos de início/fim no cliente. `NetPacketType` declara `ClientHello`, `SyncSettings`, `StartMinigame`, `SubmitResult`, `EndMinigame` e `NotifyMessage`.

O servidor cria sessões e valida resultados. No código analisado, a validação inclui identidade do remetente/personagem, existência da sessão, validade do item e componente, estado do personagem, alcance, ferramentas necessárias e tempo mínimo decorrido para sucesso. O servidor também encerra sessões inválidas por desconexão, remoção, alcance, ferramenta, condição ou timeout.

A validação de resultado deve ser auditada quanto a repetição de pacotes, resultados duplicados, propriedade da sessão, janela temporal e condições mutáveis entre início e conclusão.

## 10. Resultado de sucesso e falha

Sucesso define a condição do item como `MaxCondition`, aplica `ActionType.OnSuccess` e concede XP com base na condição recuperada e na habilidade requerida.

Falha define a condição do item como zero. Se a opção estiver habilitada e o equipamento for considerado energizado, o serviço aplica efeitos de falha do `Repairable` quando disponíveis; caso contrário, tenta aplicar prefabs de aflição encontrados por identificador.

Esse fallback deve ser revisado contra o requisito aprovado de usar o mecanismo nativo de choque elétrico do Barotrauma. Não o documente como equivalente comprovado sem validação no código original do jogo.

## 11. Compatibilidade Neurotrauma

`NeurotraumaBridge` detecta pacotes cujo nome contém “Neurotrauma”. A implementação também verifica estados gerais do personagem e examina aflições por identificadores textuais para calcular penalidade de destreza manual.

A detecção do pacote e o uso de aflições não demonstram integração profunda com APIs próprias do Neurotrauma. É necessário validar os identificadores, semântica e efeitos contra a versão efetiva do mod.

## 12. Configuração e localização

- `ModSettings.xml`: valores padrão de configuração.
- `ModConsoleCommands.cs`: comandos de console.
- `RunConfig.xml`: pastas de script para cliente e servidor.
- `filelist.xml`: metadados do pacote, versão do mod e versão de jogo declarada.
- `Localization/English/English.xml`.
- `Localization/Portuguese/PT-BR.xml`.

## 13. Lacunas arquiteturais a resolver

- Documentar e validar o sistema de build e dependências.
- Confirmar os pontos de integração Harmony na versão alvo.
- Separar claramente dificuldade de gameplay, jitter visual e parâmetros de cada minigame.
- Formalizar protocolo, validações e comportamento contra mensagens repetidas.
- Comprovar a integração de choque nativo.
- Formalizar detecção de condição/dano e seleção contextual.
- Definir persistência da seleção após cancelamento, que não está evidente na estrutura de sessão mostrada.
- Confirmar XP, conquistas, desgaste de ferramentas e reset de deterioração.


## 14. Fontes oficiais para validar a arquitetura

A arquitetura observada no XML do mod não comprova que as chamadas usadas estejam corretas para a versão alvo. Consulte:

- Barotrauma `Repairable` compartilhado, cliente e servidor: `Documentation/SOURCES.md`.
- `Skill`, `SubmarineBody`, `ElectricalDischarger` e `StatusEffect`: `Documentation/TECHNICAL_RESEARCH.md`.
- NTCS `OnDamaged` e `AfflictionData`: `Documentation/TECHNICAL_RESEARCH.md`.

A classe `Repairable` possui código compartilhado e partes específicas de cliente e servidor no repositório consultado. Uma alteração no fluxo de reparo exige revisar as três partes relevantes, não apenas o arquivo de UI. O servidor deve continuar validando e aplicando resultados autoritativamente.

O `SubmarineBody` consultado expõe `Velocity` associada à velocidade linear do corpo físico. Isso não altera a decisão de design aprovada de não penalizar significativamente velocidade constante. Aceleração e impactos precisam de fontes físicas verificadas e testes próprios.

O NTCS consultado possui pontos de extensão de dano em `OnDamaged.cs`, mas a presença desses membros não comprova que sejam APIs públicas estáveis ou apropriadas para uso direto. Verificar versão, acessibilidade e efeitos antes de integrar.