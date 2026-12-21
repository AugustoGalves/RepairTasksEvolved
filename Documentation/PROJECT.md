# Projeto: Repair Tasks Evolved

## 1. Propósito

Desenvolver um mod C# para Barotrauma que substitua, para equipamentos elegíveis, o fluxo tradicional de reparo por uma atividade interativa de manutenção representada por minigame.

O projeto pretende oferecer atividades contextualizadas ao equipamento, influência da habilidade do personagem e das condições físicas do submarino, penalidades de falha, suporte multiplayer e compatibilidade com Neurotrauma sem exigir sua instalação.

## 2. Problema que o projeto procura resolver

O reparo convencional de Barotrauma é descrito pelo projeto como uma interação baseada em manter o comando de reparo até completar uma barra de progresso. O mod propõe transformar esse processo em tarefas interativas de manutenção.

## 3. Objetivos

- Interceptar o início do reparo de equipamentos suportados.
- Selecionar uma atividade compatível com a categoria do equipamento.
- Exibir uma interface compacta no cliente.
- Considerar habilidade relevante do personagem na dificuldade.
- Considerar aceleração e colisões do submarino na dificuldade.
- Processar sucesso, falha e cancelamento.
- Manter o servidor como autoridade para alterações de condição e penalidades em multiplayer.
- Funcionar com e sem Neurotrauma.
- Preservar requisitos de ferramentas e efeitos aplicáveis do sistema de reparo original, conforme validação técnica.

## 4. Escopo observado no pacote

O catálogo declara nove categorias e **16 minigames ativos** (alinhados com `MinigameCatalog.cs` e os arquivos de localização `English.xml`, `PT-BR.xml` e `Russian.xml`):

1. **Monitor de status (2):** `monitor_calibrate`, `monitor_cables`.
2. **Terminal de navegação (3):** `nav_gyroscope`, `nav_coordinates`, `nav_components`.
3. **Distribuidor de energia / Caixa de junção (2):** `dist_wires`, `dist_terminals`.
4. **Motor (1):** `engine_shaft_check`.
5. **Bomba pequena (1):** `spump_grid`.
6. **Bomba grande ou de lastro (2):** `lpump_grid`, `lpump_filter`.
7. **Baterias (1):** `bat_cells`.
8. **Gerador de oxigênio (2):** `o2_mix`, `o2_seals`.
9. **Reator nuclear (2):** `rx_minesweeper`, `rx_pipe`.

Padrões vigentes de configuração do pacote (`ModSettings.xml` e `ModSettings.cs`): `UnmoddedPolicy="KickClient"` e `HandshakeTimeoutSeconds="45"`.

## 5. Regras de design previamente aprovadas

As decisões registradas em conversas anteriores incluem:

- Um minigame por tentativa, sem sequência de minigames.
- Seleção do minigame uma única vez por tentativa.
- Atividades devem representar manutenção associada ao equipamento.
- Sucesso deve recuperar a condição até o máximo.
- Falha deve gerar 2x a penalidade de falha nativo do jogo.
- Choque elétrico deve respeitar o estado elétrico real do equipamento e utilizar o comportamento nativo do jogo, sem efeitos visuais simulados.
- Habilidade deve modificar parâmetros reais de dificuldade, com limites para evitar trivialidade.
- Movimento constante não deve gerar penalidade relevante; acelerações e impactos devem aumentar a dificuldade.
- Alta habilidade deve ajudar a compensar condições adversas.
- Cancelamento deve preservar a seleção do minigame para o mesmo jogador e equipamento.
- A seleção deve considerar o estado do equipamento quando houver indicadores confiáveis.
- Quando não houver indicador elegível, utilizar a pool completa da categoria.
- A gravidade do dano deve influenciar a dificuldade e os pesos de seleção.
- Sucesso deve conceder XP e conquistas originais do Barotrauma.
- Ferramentas devem preservar seus efeitos e desgaste originais.
- Reparo concluído deve reiniciar a deterioração espontânea por comportamento equivalente a `ResetDeterioration()`.
- Deve existir uma chance progressiva de reparo convencional conforme habilidade e gravidade do dano, sem chegar a 100%.
- A compatibilidade com Neurotrauma é obrigatória, mas Neurotrauma não pode ser dependência.

Esses pontos são decisões de design anteriores, não uma afirmação de que todos estejam implementados na captura atual.

## 6. Fora de escopo ou não confirmado

A captura não permite confirmar:

- Build reproduzível ou pipeline de compilação.
- Testes em singleplayer e multiplayer.
- Compatibilidade validada com uma versão específica de Neurotrauma.
- Uso correto de APIs oficiais para todas as consequências.
- Cobertura de todas as categorias e prefabs reais do jogo.
- Implementação de todas as decisões listadas na seção 5.

## 7. Critérios de sucesso do projeto

- Compila no ambiente alvo.
- Instala e carrega no Barotrauma sem erros.
- Intercepta apenas reparos elegíveis.
- Mantém reparos não suportados no fluxo original.
- Não permite reparos simultâneos conflitantes.
- Aplica resultados uma única vez e com autoridade do servidor.
- Valida sessão, jogador, equipamento, alcance, ferramentas e estado antes de aceitar o resultado.
- Funciona com e sem Neurotrauma.
- Apresenta comportamento correto em cancelamento, desconexão, morte, inconsciência e timeout.
- As regras de gameplay aprovadas correspondem ao comportamento real.

## 8. Fonte de verdade

A ordem de autoridade recomendada é:

1. Código e documentação oficial da versão do Barotrauma utilizada, para fatos sobre APIs do jogo.
2. Código atual do projeto, para comportamento efetivamente implementado.
3. Decisões recentes e explícitas do responsável pelo projeto (partes de `DECISIONS.md` encontram-se desatualizadas e não prevalecem sobre essas definições).
4. Este documento, para escopo e objetivos.
5. Hipóteses e propostas de IA, sempre identificadas como propostas até aprovação.

Em caso de divergência, não altere silenciosamente uma decisão aprovada. Registre a divergência e solicite decisão do responsável pelo projeto.

## 9. Fontes técnicas obrigatórias

- Barotrauma: https://github.com/FakeFishGames/Barotrauma
- Neurotrauma C# (NTCS): https://github.com/LukakoE00/Neurotrauma-CS
- NTCS Addons: https://github.com/LukakoE00/NTCS-Addons

A primeira fonte é autoridade para APIs e comportamentos do jogo. NTCS é autoridade para sua própria integração opcional. NTCS Addons é referência de exemplos, não contrato de API. Consulte `SOURCES.md` para branches, commits e links fixados, e `TECHNICAL_RESEARCH.md` para os caminhos iniciais de pesquisa.

A captura do mod declara Barotrauma `1.6.18.1`. A branch `master` consultada não foi comprovada como equivalente a essa versão. Toda implementação deve confirmar a tag ou commit correspondente antes de usar APIs.

## 10. Estrutura documental

- `README.md`: apresentação e entrada do projeto.
- `AGENTS.md`: instruções gerais obrigatórias para agentes de IA.
- `GEMINI.md`: instruções complementares para Gemini.
- `Documentation/PROJECT.md`: escopo e objetivos.
- `Documentation/ARCHITECTURE.md`: arquitetura observada.
- `Documentation/DECISIONS.md`: decisões aprovadas e divergências (alguns trechos desatualizados).
- `Documentation/TASKS.md`: pendências e estado das tarefas.
- `Documentation/SOURCES.md`: fontes oficiais e política de evidências.
- `Documentation/TECHNICAL_RESEARCH.md`: mapa de pesquisa técnica.
- `Documentation/COMPATIBILITY.md`: requisitos de integração com NTCS.
- `Documentation/TEST_PLAN.md`: cenários de validação.
- `Documentation/CHANGELOG.md`: histórico das alterações documentais.