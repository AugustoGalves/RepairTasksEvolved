# Fontes técnicas oficiais

Este documento define quais repositórios devem ser consultados por qualquer IA que pesquise, proponha, revise ou implemente código do Repair Tasks Evolved.

## 1. Repositórios primários

| Fonte | Repositório | Branch padrão verificada em 03/12/2026 | Uso |
|---|---|---|---|
| Barotrauma | https://github.com/FakeFishGames/Barotrauma | `master` | Fonte primária para APIs, classes, eventos, componentes, reparo, habilidades, física, efeitos, GUI e multiplayer do jogo. |
| Neurotrauma C# (NTCS) | https://github.com/LukakoE00/Neurotrauma-CS | `main` | Fonte primária para verificar a estrutura e os pontos de integração do Neurotrauma C# quando instalado. |
| Neurotrauma Addons | https://github.com/LukakoE00/NTCS-Addons | `main` | Exemplos de addons ajustados ao NTCS. Fonte complementar para padrões de integração, não substitui o código do NTCS nem o do Barotrauma. |

## 2. Snapshot consultado nesta revisão

Os SHAs abaixo registram o estado das branches consultadas durante a atualização desta documentação. Eles não significam que essas versões sejam compatíveis com a versão alvo do mod.

| Repositório | Branch | Commit consultado | Data do commit |
|---|---|---|---|
| Barotrauma | `master` | `f2e2ea89722f4a53345fa8354bdb3d28ffe3689b` | 02/12/2026 |
| Neurotrauma C# | `main` | `f8042a8bc74cee3497647fa234c2966cbbea9f9b` | 02/12/2026 |
| NTCS Addons | `main` | `ea53618f846a3fb88c975d8db2312a178213e2e5` | 03/12/2026 |

Links fixados para inspeção reproduzível:

- [Barotrauma, Repairable compartilhado](https://github.com/FakeFishGames/Barotrauma/blob/f2e2ea89722f4a53345fa8354bdb3d28ffe3689b/Barotrauma/BarotraumaShared/SharedSource/Items/Components/Repairable.cs)
- [Barotrauma, Repairable no servidor](https://github.com/FakeFishGames/Barotrauma/blob/f2e2ea89722f4a53345fa8354bdb3d28ffe3689b/Barotrauma/BarotraumaServer/ServerSource/Items/Components/Repairable.cs)
- [Barotrauma, Repairable no cliente](https://github.com/FakeFishGames/Barotrauma/blob/f2e2ea89722f4a53345fa8354bdb3d28ffe3689b/Barotrauma/BarotraumaClient/ClientSource/Items/Components/Repairable.cs)
- [Barotrauma, Skill](https://github.com/FakeFishGames/Barotrauma/blob/f2e2ea89722f4a53345fa8354bdb3d28ffe3689b/Barotrauma/BarotraumaShared/SharedSource/Characters/Jobs/Skill.cs)
- [Barotrauma, SubmarineBody](https://github.com/FakeFishGames/Barotrauma/blob/f2e2ea89722f4a53345fa8354bdb3d28ffe3689b/Barotrauma/BarotraumaShared/SharedSource/Map/SubmarineBody.cs)
- [Barotrauma, ElectricalDischarger](https://github.com/FakeFishGames/Barotrauma/blob/f2e2ea89722f4a53345fa8354bdb3d28ffe3689b/Barotrauma/BarotraumaShared/SharedSource/Items/Components/ElectricalDischarger.cs)
- [Barotrauma, StatusEffect](https://github.com/FakeFishGames/Barotrauma/blob/f2e2ea89722f4a53345fa8354bdb3d28ffe3689b/Barotrauma/BarotraumaShared/SharedSource/StatusEffects/StatusEffect.cs)
- [NTCS, README](https://github.com/LukakoE00/Neurotrauma-CS/blob/f8042a8bc74cee3497647fa234c2966cbbea9f9b/README.md)
- [NTCS, OnDamaged](https://github.com/LukakoE00/Neurotrauma-CS/blob/f8042a8bc74cee3497647fa234c2966cbbea9f9b/SharedProject/SharedSource/HarmonyPatches/OnDamaged.cs)
- [NTCS, AfflictionData](https://github.com/LukakoE00/Neurotrauma-CS/blob/f8042a8bc74cee3497647fa234c2966cbbea9f9b/SharedProject/SharedSource/Components/Afflictions/AfflictionData.cs)
- [NTCS Addons, README](https://github.com/LukakoE00/NTCS-Addons/blob/ea53618f846a3fb88c975d8db2312a178213e2e5/README.md)

## 3. Regra de compatibilidade de versão

A captura do Repair Tasks Evolved analisada nesta revisão declara `gameversion="1.6.18.1"` em `filelist.xml`. A branch `master` do Barotrauma consultada é uma branch móvel e o commit acima é de dezembro de 2026. Não foi comprovado nesta revisão que esse commit corresponda ao código da versão 1.6.18.1.

Antes de usar uma API:

1. Identifique a versão exata do Barotrauma que o mod pretende suportar.
2. Localize a tag, release ou commit correspondente no repositório oficial.
3. Consulte o código dessa referência, não apenas `master`.
4. Se não houver referência exata disponível, compare a versão mais próxima e marque explicitamente a incerteza.
5. Verifique se a assinatura e o comportamento são iguais nas partes Shared, Client e Server quando houver arquivos parciais.

A mesma regra vale para NTCS: identifique a release/commit realmente instalada e não presuma que `main` seja a versão do usuário.

## 4. Hierarquia de evidências

1. Código-fonte oficial da versão exata do Barotrauma para fatos sobre o jogo.
2. Código-fonte da versão efetivamente instalada do NTCS para integração opcional com Neurotrauma.
3. Código do próprio Repair Tasks Evolved para descrever a implementação atual.
4. NTCS Addons como exemplos auxiliares de integração, nunca como contrato de API.
5. Testes reproduzíveis para confirmar comportamento em execução.
6. Wiki, fóruns, exemplos externos e conhecimento do modelo apenas como pistas para localizar a implementação. Não substituem a confirmação no código.

## 5. Evidência mínima exigida

Toda afirmação técnica relevante deve registrar:

- Repositório e branch, tag ou commit.
- Caminho completo do arquivo.
- Classe, método, propriedade, evento ou identificador relevante.
- Trecho ou linhas consultadas, quando disponíveis.
- Versão do jogo/mod à qual a evidência se aplica.
- Estado: comprovado no código, observado no mod, testado em execução, hipótese ou pendente.

Uma assinatura encontrada no código comprova sua existência naquela revisão, mas não comprova que compila no projeto, que é acessível ao mod, nem que funciona como esperado em jogo.