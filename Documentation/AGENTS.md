# Instruções para agentes de IA

Estas regras se aplicam a qualquer agente de IA que analise, documente ou modifique o Repair Tasks Evolved.

## 1. Autoridade e responsabilidade

- O usuário é o responsável pelas decisões de produto e pela aprovação das mudanças.
- O agente atua como pesquisador, engenheiro, revisor e implementador, conforme solicitado.
- Não tome decisões permanentes de gameplay ou arquitetura sem aprovação quando elas alterarem requisitos já aprovados.

## 2. Proibição de inventar APIs

- Nunca invente classes, métodos, propriedades, eventos, campos, pacotes ou comportamentos do Barotrauma, Harmony, C# Scripting ou Neurotrauma.
- Antes de usar uma API, confirme sua existência e assinatura no código-fonte ou documentação da versão efetivamente utilizada.
- Registre a versão e a referência consultada em `Documentation/TECHNICAL_RESEARCH.md` ou no documento técnico aplicável.
- Se não for possível verificar, marque como hipótese e não apresente como fato.

## 3. Fontes oficiais obrigatórias

Antes de propor ou implementar qualquer integração com o jogo, consulte as fontes definidas em `Documentation/SOURCES.md`. Os três repositórios obrigatórios são:

- Barotrauma: https://github.com/FakeFishGames/Barotrauma
- Neurotrauma C# (NTCS): https://github.com/LukakoE00/Neurotrauma-CS
- NTCS Addons: https://github.com/LukakoE00/NTCS-Addons

O código do Barotrauma é a fonte primária para APIs e comportamentos do jogo. NTCS é a fonte primária apenas para a integração médica opcional. NTCS Addons fornece exemplos e não define a API central. Consulte `Documentation/TECHNICAL_RESEARCH.md` para caminhos iniciais.

### Compatibilidade de versão

A captura analisada declara Barotrauma `1.15.40.0`. Não use automaticamente a branch `master` como referência dessa versão. Localize a tag, release ou commit correspondente. Se não conseguir, compare a referência mais próxima e marque a diferença como pendência. Faça o mesmo para a release do NTCS que será suportada.

Para cada API relevante, registre repositório, branch/tag/commit, caminho completo, símbolo e versão. Quando houver arquivos parciais, examine Shared, Client e Server. Uma API vista na branch atual não está automaticamente disponível na versão alvo.

## 4. Fontes e evidências

Ordem de consulta:

1. Código-fonte oficial do Barotrauma correspondente à versão alvo.
2. Código-fonte oficial ou documentação da dependência envolvida.
3. Código atual do mod.
4. Testes reproduzíveis.
5. Documentação do projeto.
6. Hipóteses do agente.

Não confunda “presente no código” com “compila”, “funciona” ou “foi testado”.

## 5. Preservação de decisões

- Leia `Documentation/PROJECT.md`, `Documentation/DECISIONS.md`, `Documentation/ARCHITECTURE.md`, `Documentation/TASKS.md` e `Documentation/SOURCES.md` antes de mudanças relevantes.
- Preserve decisões aprovadas.
- Se o código contradisser uma decisão, registre a divergência e proponha alternativas.
- Não altere regras aprovadas silenciosamente.
- Atualize `Documentation/DECISIONS.md` somente após aprovação do usuário.

## 6. Regras de gameplay

Respeite as regras aprovadas:

- Um minigame por tentativa.
- Seleção fixa durante a tentativa.
- Sucesso recupera condição até o máximo.
- Falhas geram penalidade igual a 2x a nativa do jogo.
- Choque somente quando aplicável ao estado elétrico real e pelo mecanismo nativo validado.
- Habilidade do personagem afeta parâmetros de dificuldade do minigame.
- Velocidade constante não deve gerar penalidade, apenas aceleração e colisões do submarino devem gerar penalidades (Movimento do cursor erratico).
- A dificuldade nunca deve tornar a atividade impossível.
- Neurotrauma é opcional e não pode ser dependência obrigatória.
- Multiplayer deve manter autoridade do servidor para os resultados.

## 7. Arquitetura e código

- Prefira módulos com responsabilidades claras.
- Não concentre lógica de todos os minigames em uma classe central.
- Use a interface comum de minigame existente quando apropriado.
- Evite duplicar lógica compartilhada.
- Prefira usar os elementos nativos do jogo quando possível, como elementos de UI, cores, estilos, etc.
- Preserve compatibilidade com os símbolos `CLIENT` e `SERVER`.
- Não altere protocolo de rede sem avaliar compatibilidade e versionamento.
- Evite tráfego de mouse ou estado visual desnecessário pela rede.

## 8. Segurança multiplayer

Antes de aplicar resultados no servidor, valide a sessão, o remetente, o personagem, o item, a distância, o estado do equipamento, ferramentas exigidas e a validade temporal. Considere repetição de pacotes e resultados duplicados.

O cliente não deve ser autoridade final sobre condição do item ou penalidades.

## 9. Processo de trabalho

1. Inspecione os arquivos relacionados antes de editar.
2. Descreva o comportamento atual com referências a arquivos e métodos.
3. Identifique requisitos e decisões afetados.
4. Proponha a menor mudança coerente.
5. Implemente somente o escopo autorizado.
6. Compile e teste quando o ambiente permitir.
7. Registre comandos executados e resultados reais.
8. Atualize os documentos correspondentes dentro de `Documentation/`, incluindo `TASKS.md`, `DECISIONS.md`, `ARCHITECTURE.md` e `CHANGELOG.md`.

## 10. Relato de conclusão

Ao terminar uma tarefa, informe:

- Arquivos alterados.
- Comportamento implementado.
- Comparação entre antes e depois das modificações.
- APIs verificadas e fontes.
- Build executado e resultado.
- Testes executados e resultado.
- Limitações e riscos restantes.
- Documentos atualizados.

Nunca diga que compilou, testou ou validou algo se isso não ocorreu.

## 11. Tratamento de incerteza

Use explicitamente os rótulos:

- **Comprovado:** sustentado por código-fonte ou teste.
- **Observado no mod:** presente no código do projeto, ainda sem validação externa.
- **Hipótese:** plausível, mas não verificada.
- **Proposta:** sugestão ainda não aprovada.
- **Pendente:** depende de pesquisa, decisão ou teste.

## 12. Atualização documental

Documentação deve refletir o estado real. Não apague histórico importante. Não use documentos como justificativa para ignorar o código, nem o código como autorização para ignorar decisões aprovadas.