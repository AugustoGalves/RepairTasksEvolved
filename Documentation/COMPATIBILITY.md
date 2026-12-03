# Compatibilidade com Neurotrauma C#

## Requisito

Repair Tasks Evolved deve funcionar com e sem Neurotrauma C# (NTCS). NTCS é uma integração opcional, nunca uma dependência obrigatória para carregar, reparar equipamentos ou executar minigames.

## Regras

1. O mod deve carregar normalmente quando NTCS não estiver instalado.
2. A ausência de NTCS não pode causar exceções por tipos, assemblies, namespaces ou métodos inexistentes.
3. Não adicionar referência obrigatória a assemblies NTCS sem autorização expressa e justificativa técnica.
4. Qualquer detecção por nome de pacote, assembly ou aflição deve ser verificada contra a versão real do NTCS.
5. Não aplicar efeitos médicos diretamente quando o jogo ou NTCS já aplicar o mesmo efeito pelo caminho nativo.
6. Não duplicar aflições, dano, stun, queimadura, choque ou alterações de condição.
7. A compatibilidade deve ser testada em servidor e cliente, com NTCS presente e ausente.

## Limites das fontes

- Barotrauma define o comportamento base de dano, choque, efeitos e personagens.
- NTCS define seu próprio sistema médico e pontos de integração.
- NTCS Addons serve como exemplo de addons ajustados, não como especificação da API central.

O snapshot consultado de NTCS contém `SharedProject/SharedSource/HarmonyPatches/OnDamaged.cs`, que expõe listas de hooks de modificação e pós-processamento de dano. A existência desses membros não prova que sejam uma API pública estável ou adequada para este projeto. Verificar acessibilidade e compatibilidade na release suportada antes de usar.

## Matriz mínima

| Barotrauma | NTCS | Resultado esperado |
|---|---|---|
| Singleplayer | Ausente | Mod carrega e minigames funcionam com mecânicas vanilla. |
| Multiplayer | Ausente | Servidor mantém autoridade e não exige NTCS. |
| Singleplayer | Presente | Integração médica não duplica consequências. |
| Multiplayer | Presente | Cliente e servidor mantêm comportamento consistente, sem duplicação. |
| Presente, versão diferente | Presente | Falha de integração isolada e segura, com aviso diagnóstico quando necessário. |

## Critérios de aprovação

- Inicialização sem NTCS.
- Inicialização com NTCS.
- Falha elétrica em equipamento energizado e desenergizado.
- Nenhuma aflição ou consequência duplicada.
- Nenhuma dependência de NTCS para compilar ou carregar a versão base do mod, salvo decisão futura expressa.
- Logs identificam a integração ativa e a versão detectada, sem spam por tick.