# Atualização automática

Ao abrir e de hora em hora enquanto está aberto, inclusive na bandeja, o app consulta a última release deste repositório no
GitHub. Se houver uma versão nova, ele avisa e pergunta antes de baixar. Depois do seu sim, baixa o instalador mostrando o
andamento, confere o arquivo, atualiza e abre de novo. A consulta pode ser desligada em Configurações.

## O tamanho do download

Quase todo o instalador é o .NET, que muda pouco. Por isso cada release traz dois arquivos:

- `LauncherAPP-x.y.z-setup.exe`, o instalador completo. É o que você baixa para instalar.
- `LauncherAPP-x.y.z-update-<código>.exe`, só com os arquivos do LauncherAPP, com cerca de 5 MB. O código identifica o .NET
  que ele espera encontrar.

O app baixa o pequeno quando o código é o mesmo do .NET instalado (arquivo `base.id`, na pasta do app). Se for outro, ou se
o download falhar, ele baixa o completo. O pequeno se recusa a instalar em cima de um .NET diferente. Isso vale nas
atualizações feitas a partir da 1.7.0.

## O que é conferido

- O instalador e o arquivo `.sha256` precisam ser das releases de `JohnG-404/LauncherAPP`, por `https`.
- O `.sha256` precisa ter o mesmo nome do instalador. Uma release sem ele não é oferecida.
- As mesmas regras valem para os dois instaladores.
- O SHA-256 do arquivo baixado precisa ser igual ao publicado. Se não for, o arquivo é apagado e nada é executado.

## O que isso protege

- Download incompleto ou corrompido.
- Arquivo diferente do publicado, por exemplo se só o instalador for trocado.
- Um endereço que aponte para outro site ou para outro projeto do GitHub.

## O que isso não protege

O instalador e o SHA-256 ficam no mesmo lugar. Quem tomar o controle da conta ou do repositório no GitHub pode trocar os
dois, e a conferência passa. A conferência também não prova quem fez o arquivo, e o Windows continua sem reconhecer o autor.

Uma assinatura digital de código cobriria melhor esses casos, desde que a chave ficasse fora do GitHub e o app conferisse a
assinatura. O LauncherAPP ainda não tem uma.

As versões até a 1.3.3 não fazem a conferência de SHA-256. Ela passa a valer nas atualizações feitas a partir da 1.3.4.

## Conferir o instalador à mão

Na pasta do download, rode no PowerShell, trocando o número da versão:

```powershell
Get-FileHash .\LauncherAPP-1.3.4-setup.exe -Algorithm SHA256
```

O resultado precisa ser igual ao código do arquivo `.sha256` da mesma release. Maiúsculas e minúsculas não importam.
