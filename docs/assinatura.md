# Code signing policy

*Política de assinatura de código.*

**Situação:** o LauncherAPP ainda não é assinado. O projeto vai pedir a assinatura gratuita da SignPath Foundation, e até a
aprovação os instaladores saem sem assinatura. Se for aprovado, vale o que está abaixo.

> Free code signing provided by [SignPath.io](https://about.signpath.io), certificate by [SignPath Foundation](https://signpath.org).

## Papéis

- Committers and reviewers (autoria e revisão): [JohnG-404](https://github.com/JohnG-404)
- Approvers (aprovação de cada assinatura): [JohnG-404](https://github.com/JohnG-404)

## Privacidade

Privacy policy: [o que o app acessa na internet e como desligar](privacidade.md). O instalador mostra um resumo e deixa
desligar esses acessos.

## O que é assinado

Só o que é compilado deste repositório pelo GitHub Actions, a partir de uma tag: o app e os instaladores. Bibliotecas de
terceiros vão no pacote como os autores as publicaram. No Windows, o autor aparece como "SignPath Foundation".

## Para quem mantém o projeto

O workflow **Release** já tem as etapas de assinatura. Elas ficam desligadas enquanto a variável
`SIGNPATH_ORGANIZATION_ID` não existir no repositório. Depois da aprovação:

1. Ative a verificação em duas etapas no GitHub e no SignPath. Os termos exigem.
2. No SignPath, use `LauncherAPP` como nome (slug) do projeto e `release-signing` como o da política de assinatura, e ligue
   o GitHub como sistema de compilação confiável.
3. Crie as configurações de artefato `app` e `instalador` com o conteúdo de [`.signpath/app.xml`](../.signpath/app.xml) e
   [`.signpath/instalador.xml`](../.signpath/instalador.xml).
4. No GitHub, em Settings > Secrets and variables > Actions, crie a variável `SIGNPATH_ORGANIZATION_ID` e o segredo
   `SIGNPATH_API_TOKEN`.

Cada release passa a pedir **duas aprovações** no SignPath, primeiro a do app e depois a do instalador. Cada uma espera até
2 horas; sem ela, a release não é publicada e o workflow pode ser rodado de novo.

As [condições da SignPath Foundation](https://signpath.org/terms) valem para todas as versões assinadas.
