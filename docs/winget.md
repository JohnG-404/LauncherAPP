# WinGet

Os modelos dos manifestos ficam em [`winget/`](../winget). O pacote se chama `JohnG-404.LauncherAPP`.

A cada release, o workflow **WinGet** preenche os modelos com a versão e o SHA-256, valida, instala e desinstala com o
`winget` e guarda os arquivos prontos nos artefatos. Ele **não envia** nada: o envio é um pull request no repositório
público [microsoft/winget-pkgs](https://github.com/microsoft/winget-pkgs), feito em nome de quem mantém o projeto.

## Enviar uma versão

1. Baixe o artefato `winget-x.y.z` da execução do workflow Release e extraia.
2. Rode, trocando a versão. O comando abre o navegador para entrar no GitHub:

   ```powershell
   winget install wingetcreate
   wingetcreate submit .\manifests\j\JohnG-404\LauncherAPP\1.7.0
   ```

3. No primeiro envio, aceite o contrato de contribuição da Microsoft (CLA) quando o robô pedir no pull request.

Não troque os arquivos de uma release já enviada: o WinGet confere o SHA-256 e a instalação falharia.
Envie só a partir da versão seguinte à 1.6.0. Até ela, o instalador abre o app sozinho no fim de uma instalação silenciosa.
