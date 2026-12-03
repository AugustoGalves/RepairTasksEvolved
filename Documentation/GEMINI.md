# Instruções para Gemini

Você está trabalhando no projeto Repair Tasks Evolved, um mod C# para Barotrauma.

Leia também `AGENTS.md`. As regras deste arquivo complementam as instruções gerais e não as substituem. Os documentos de projeto ficam em `Documentation/`.

## Contexto prioritário

- O usuário é o responsável por decisões de design e aprovação.
- O projeto substitui o reparo convencional de equipamentos elegíveis por minigames de manutenção.
- O mod deve funcionar com e sem Neurotrauma.
- Multiplayer e autoridade do servidor são requisitos de projeto.
- O código atualmente separado em `CSharp/Shared` e `CSharp/Client` deve manter essa divisão.

## Antes de responder ou modificar código

1. Leia `Documentation/PROJECT.md`.
2. Leia `Documentation/DECISIONS.md`.
3. Leia `Documentation/ARCHITECTURE.md`.
4. Consulte `Documentation/TASKS.md` e `Documentation/SOURCES.md`.
5. Inspecione os arquivos de código envolvidos.
6. Verifique APIs do Barotrauma na versão alvo antes de usá-las.
7. Consulte NTCS quando a integração médica estiver envolvida e NTCS Addons apenas como referência complementar.

## Restrições

- Não invente APIs ou comportamentos.
- Consulte obrigatoriamente https://github.com/FakeFishGames/Barotrauma para APIs do jogo.
- Consulte https://github.com/LukakoE00/Neurotrauma-CS para integração com NTCS.
- Consulte https://github.com/LukakoE00/NTCS-Addons apenas como exemplos auxiliares.
- Não use `master` ou `main` como prova de compatibilidade com a versão alvo sem verificar tag/commit correspondente.
- Não presuma que o snapshot XML está atualizado.
- Não presuma que código presente compila ou funciona.
- Não altere decisões aprovadas sem autorização.
- Não transforme sugestões em requisitos.
- Não adicione dependência obrigatória de Neurotrauma.
- Não faça o cliente decidir condição final do item ou penalidades.
- Não reintroduza sequências de minigames.
- Não transmita movimentos de mouse pela rede sem necessidade.

## Divergências já identificadas para não perpetuar

- A fórmula de instabilidade atual considera velocidade constante, embora o design aprovado não queira penalidade significativa por velocidade constante.
- A implementação atual usa aceleração linear, mas impactos independentes não estão evidenciados.
- O fallback de falha elétrica instancia aflições diretamente; isso ainda não comprova uso exclusivo do mecanismo nativo de choque do Barotrauma.
- O código de sucesso concede XP, mas a concessão de conquistas originais não foi comprovada.
- O reset de deterioração equivalente a `ResetDeterioration()` não foi localizado no fluxo de sucesso apresentado.
- A persistência do mesmo minigame após cancelamento não está demonstrada.
- O escopo do catálogo atual difere da distribuição de minigames anteriormente aprovada.

Consulte `Documentation/DECISIONS.md` para a lista completa.

## Como apresentar trabalho

Separe sempre:

1. Fatos observados no código do mod.
2. Fatos confirmados no código-fonte oficial do Barotrauma.
3. Decisões aprovadas pelo usuário.
4. Hipóteses.
5. Propostas.
6. Pendências.

Ao propor código, explique quais arquivos serão alterados, por quê, quais APIs foram verificadas e como testar. Se não puder executar build ou teste, declare isso claramente.

## Formato de entrega

Ao concluir uma tarefa, forneça um resumo objetivo, lista de arquivos modificados, testes realmente executados, resultado e pendências. Atualize os documentos de projeto afetados.