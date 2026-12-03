# Plano de testes

## Como marcar resultados

- **Não executado:** teste ainda não realizado.
- **Falhou:** comportamento divergente do esperado.
- **Passou:** executado e reproduzido com resultado esperado.
- **Bloqueado:** depende de ambiente, build, versão ou decisão ainda indisponível.

Não marcar como aprovado apenas por inspeção estática do código.

## 1. Build e carregamento

| ID | Cenário | Resultado esperado | Estado |
|---|---|---|---|
| B-001 | Build do cliente na versão alvo | Compila sem erros | Não executado |
| B-002 | Build do servidor na versão alvo | Compila sem erros | Não executado |
| B-003 | Carregar mod em singleplayer | Plugin inicializa sem exceções | Não executado |
| B-004 | Carregar servidor dedicado | Componentes de servidor inicializam | Não executado |
| B-005 | Carregar sem NTCS | Mod funciona sem dependência | Não executado |
| B-006 | Carregar com NTCS suportado | Integração opcional inicializa | Não executado |

## 2. Fluxo de reparo

| ID | Cenário | Resultado esperado | Estado |
|---|---|---|---|
| R-001 | Iniciar reparo em equipamento elegível | Uma sessão e um minigame são selecionados | Não executado |
| R-002 | Equipamento não elegível | Fluxo vanilla permanece disponível | Não executado |
| R-003 | Item em condição máxima | Nenhuma sessão desnecessária | Não executado |
| R-004 | Falta de ferramenta | Reparo respeita requisitos originais | Não executado |
| R-005 | Sucesso | Condição recuperada até o máximo, efeitos aprovados preservados | Não executado |
| R-006 | Falha | Condição vai a zero uma única vez | Não executado |
| R-007 | Cancelamento e nova tentativa | Mesmo jogador e item mantêm a seleção conforme decisão aprovada | Não executado |
| R-008 | Interrupção por distância | Usa distância original de interação definida pelo requisito | Não executado |

## 3. Habilidade e dificuldade

- Testar habilidade baixa, média, alta e acima do limite normal quando permitido pelo jogo.
- Confirmar que a habilidade altera parâmetros do minigame, não apenas duração de barra.
- Confirmar limites inferior e superior e que alta habilidade não torna toda atividade trivial.
- Confirmar que a habilidade exigida vem do componente/equipamento real, sem inventar identificadores.
- Confirmar XP e conquistas por mecanismos nativos, sem duplicação.

Estado: não executado.

## 4. Movimento físico

- Submarino parado: dificuldade base estável.
- Velocidade constante: sem penalidade significativa.
- Aceleração e desaceleração: aumento limitado de dificuldade.
- Impacto físico: verificar se a fonte real está disponível e se afeta a dificuldade apenas quando detectado.
- Movimento vertical e oscilação: testar somente se forem medidos por dados físicos reais.
- Alta habilidade deve compensar parte da instabilidade, sem tornar a tarefa impossível.

Estado: não executado.

## 5. Eletricidade e penalidades

- Equipamento elétrico energizado, falha de minigame.
- Equipamento elétrico desenergizado, falha de minigame.
- Equipamento não elétrico, falha de minigame.
- Estado elétrico muda durante a sessão.
- Verificar que choque utiliza o mecanismo nativo confirmado na versão alvo.
- Verificar que a consequência médica não é aplicada duas vezes com NTCS.

Estado: não executado.

## 6. Multiplayer e segurança

- Dois jogadores tentam iniciar reparo no mesmo item.
- Um jogador tenta abrir mais de uma sessão simultânea.
- Resultado válido enviado uma vez.
- Resultado duplicado, atrasado, fora de ordem ou de sessão encerrada.
- Remetente diferente do dono da sessão.
- Personagem morto, inconsciente, desconectado ou fora de alcance.
- Item removido, reparado por outro caminho ou alterado durante a sessão.
- Ferramenta removida durante a sessão.
- Cliente sem mod para cada política do host.

Resultado final deve ser sempre validado e aplicado pelo servidor.

Estado: não executado.

## 7. Interface e minigames

- Resoluções e proporções de tela diferentes.
- Interface compacta sem ocultar excessivamente o ambiente.
- Mouse, teclado, foco, ESC e botão direito para cancelar.
- Todos os IDs registrados e sem placeholders não intencionais.
- Estados de sucesso, falha, cancelamento e timeout.
- Localização PT-BR e inglês.
- Áudio ausente ou indisponível sem quebrar a sessão.

Estado: não executado.

## 8. Evidência de teste

Para cada teste executado, registrar data, versão do Barotrauma, commit do mod, commit/release do NTCS (quando aplicável), modo de jogo, passos para reproduzir, resultado esperado, resultado observado, logs e evidências. Não registrar apenas “funciona”.