# LauncherAPP

Todos os jogos e aplicativos do seu computador em uma estante só, venham de onde vierem.

![Estante do LauncherAPP com um jogo na vitrine e a prateleira de favoritos](docs/imagens/estante.png)

*Os jogos das capturas são inventados.*

## Baixar

1. Abra a [página da versão mais recente](https://github.com/JohnG-404/LauncherAPP/releases/latest).
2. Baixe o arquivo `LauncherAPP-x.y.z-setup.exe` e execute.

A instalação vale só para o seu usuário e não pede administrador. O instalador ainda não tem assinatura digital,
então o Windows pode mostrar um aviso do SmartScreen. Baixe sempre por esta página.
[Como conferir o arquivo baixado](docs/atualizacao.md#conferir-o-instalador-à-mão) e
[Code signing policy](docs/assinatura.md).

## Requisitos

- Windows 10 (versão 1809 ou mais nova) ou Windows 11, de 64 bits
- Não precisa instalar o .NET
- Internet é opcional: serve para buscar capas, ícones e atualizações

## Recursos

- **Encontra o que está instalado:** programas do Windows, Steam, Epic Games, GOG, Microsoft Store, Ubisoft Connect,
  EA app, Battle.net, Riot e Adobe, com os jogos do Xbox e do Game Pass entre os jogos. Pastas de jogos portáteis também
  entram, e o que faltar pode ser adicionado à mão.
- **Tudo a um clique:** abrir, abrir a pasta, abrir no launcher de origem e desinstalar.
- **Desinstalação segura:** chama sempre o desinstalador oficial ou o launcher de origem, depois de uma confirmação que
  mostra o comando. O LauncherAPP nunca apaga pastas sozinho.
- **Organização:** favoritos, coleções que viram estantes, busca (Ctrl+F) também pelas iniciais ("rdr2"), filtros, drivers à parte em Componentes, itens escondidos e ordem por nome, último uso, tempo de
  jogo, data de instalação, tamanho ou nota.
- **Vários de uma vez:** Ctrl+clique ou Shift+clique marca itens para esconder, favoritar ou pôr numa coleção.
- **Coleções automáticas:** regras como "nunca jogados" ou "sem uso há 6 meses" montam a coleção sozinhas.
- **Cada jogo em que pé está:** jogando, zerado ou abandonado, com nota, anotações e filtro. Sem ideia do que jogar, Ctrl+J sorteia um.
- **Atualizações de programas:** mostra o que tem versão nova no WinGet e atualiza um ou todos, depois do seu sim.
- **Abertos agora:** o que da biblioteca está rodando, com o tempo, a memória e os botões de fechar e encerrar.
- **Espaço em disco:** o que mais ocupa cada disco, com o último uso ao lado e o botão de desinstalar.
- **Pelo teclado:** Ctrl+Alt+L, nome e Enter abre um item de qualquer lugar; setas andam pelas capas, Enter abre, Delete esconde, Alt+Enter mostra as propriedades e F5 reescaneia.
- **Com o controle:** Xbox ou PlayStation, na janela comum ou no [modo controle](docs/controle.md), em tela cheia (F11).
- **Sempre em dia:** percebe quando a Steam, a Epic ou a Microsoft Store instala ou remove algo, mesmo na bandeja.
- **Cada item do seu jeito:** nome, ícone, capa, argumentos de inicialização e executar como administrador.
- **Recentes** com o que você abre pelo app ou pela Steam, e tempo de uso dos jogos, com
  o histórico das partidas, mesmo quando o jogo é aberto por fora. Com o Otimizador instalado, também o FPS da última partida medida.
- **Jogar com o Otimizador:** numa versão do Otimizador que aceite pedidos do LauncherAPP, um botão aplica os ajustes do jogo antes de abrir.
- **Sempre à mão:** recentes e favoritos no clique direito da barra de tarefas, atalhos na área de trabalho, ícone na bandeja, atalho global (Ctrl+Alt+L) e opção de iniciar com o Windows.
- **Backup** automático todo dia, oferecido se a biblioteca for danificada, e em arquivo, para levar a outro computador.
- **Atualização automática**, com [conferência do arquivo baixado](docs/atualizacao.md).
- **Português e inglês.**

## Tela principal

Escolha em Personalizar: Prateleira, como na imagem do alto, Palco ou Painel.

| Palco | Painel |
| --- | --- |
| ![Tela Palco, com a arte do jogo na janela inteira](docs/imagens/palco.png) | ![Tela Painel, com os detalhes à direita](docs/imagens/painel.png) |

## Temas

São sete: Sem tema, Claro, Locadora, Fliperama, Terminal, Nave e Caderno. Dá para trocar a cor de destaque, misturar temas em
partes diferentes da janela, usar suas próprias imagens ou o tema do Wallpaper Engine, que muda de
cor, tom e estilo junto com o papel de parede da área de trabalho.
[Saiba mais sobre os temas](docs/temas.md).

| Locadora | Caderno |
| --- | --- |
| ![Estante no tema Locadora](docs/imagens/tema-locadora.png) | ![Estante no tema Caderno](docs/imagens/tema-caderno.png) |

| Personalizar | Meu tema |
| --- | --- |
| ![Tela Personalizar com os temas](docs/imagens/personalizar.png) | ![Aba Meu tema com imagens próprias](docs/imagens/meu-tema.png) |

## Privacidade

Não há conta nem telemetria, e a biblioteca fica no seu computador. Para buscar capas e ícones, o app envia nomes de
jogos, aplicativos e fabricantes a serviços como Steam e Wikipedia. Isso vem ligado e pode ser desligado em Configurações.
[Veja o que é acessado e quando](docs/privacidade.md).

---

## Para desenvolvedores

Feito em C# com .NET 10 e WPF, visual Fluent pela biblioteca [WPF-UI](https://github.com/lepoco/wpfui),
SQLite (Microsoft.Data.Sqlite e Dapper) para a biblioteca local, xUnit para testes e GitHub Actions para CI.

### Estrutura

| Projeto | Papel |
| --- | --- |
| `src/LauncherApp.App` | Interface WPF (janela, telas, tema, idiomas) |
| `src/LauncherApp.Core` | Modelos, a interface `IAppSource`, a junção de duplicatas e o `ScanService` |
| `src/LauncherApp.Detection` | Regras de cada origem, sem depender do Windows: VDF/Steam, manifestos da Epic, registro, GOG, atalhos |
| `src/LauncherApp.Detection.Windows` | O que só roda no Windows: leitura do registro, Menu Iniciar, Microsoft Store e ícones |
| `src/LauncherApp.Data` | Biblioteca em SQLite (`%LocalAppData%\LauncherAPP\library.db`) |
| `tools/LauncherApp.ScanCli` | Diagnóstico: mostra no terminal o que cada origem encontrou |
| `tests/LauncherApp.Tests` | Testes automatizados |
| `tests/LauncherApp.WindowsTests` | Testes que chamam a API do Windows |
| `tests/LauncherApp.UiTests` | Testes de tela, com [FlaUI](https://github.com/FlaUI/FlaUI): abrem o app e clicam nele |

Os textos da interface ficam em `src/LauncherApp.App/Resources/Strings.<idioma>.xaml`.

### Rodar e testar

Precisa do Windows 10 ou 11 e do [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0).

```powershell
dotnet run --project src/LauncherApp.App
dotnet test
```

Ou abra `LauncherAPP.sln` no Visual Studio 2022 (17.14+) ou 2026 e rode o projeto `LauncherApp.App`.

Os testes de tela rodam sozinhos no GitHub. No computador eles são pulados, porque abrem janelas; para rodar, defina
`LAUNCHERAPP_UI_TESTS=1`. Eles usam uma pasta de dados temporária (`LAUNCHERAPP_DATA_DIR`), nunca a sua biblioteca.

Diagnóstico da detecção, sem abrir a janela:

```powershell
dotnet run --project tools/LauncherApp.ScanCli
dotnet run --project tools/LauncherApp.ScanCli -- --json relatorio.json
```

### Gerar o instalador

Precisa do [Inno Setup 6](https://jrsoftware.org/isinfo.php) e do Python 3. O arquivo sai em `dist\`.

```powershell
dotnet publish src/LauncherApp.App -c Release -r win-x64 --self-contained -p:DebugType=none -o publish
python tools\split_publish.py publish
iscc installer\LauncherAPP.iss
```

No GitHub, o workflow **Release** gera o instalador em cada pull request, ao ser rodado manualmente ou ao criar uma tag
como `v1.3.4`. Só a tag publica uma release, com o instalador completo, o de atualização e os arquivos `.sha256`.

### Mais documentação

- [Temas, Meu tema e Wallpaper Engine](docs/temas.md)
- [Controle de videogame](docs/controle.md)
- [Atualização automática](docs/atualizacao.md)
- [Privacidade](docs/privacidade.md)
- [Code signing policy (assinatura de código)](docs/assinatura.md)
- [WinGet](docs/winget.md)
- [Notas da versão 1.11.0](docs/notas/v1.11.0.md)
- [Notas da versão 1.10.0](docs/notas/v1.10.0.md)
- [Notas da versão 1.9.1](docs/notas/v1.9.1.md)
- [Notas da versão 1.9.0](docs/notas/v1.9.0.md)
- [Notas da versão 1.8.1](docs/notas/v1.8.1.md)
- [Notas da versão 1.8.0](docs/notas/v1.8.0.md)
- [Notas da versão 1.7.2](docs/notas/v1.7.2.md)
- [Notas da versão 1.7.1](docs/notas/v1.7.1.md)
- [Notas da versão 1.7.0](docs/notas/v1.7.0.md)
- [Notas da versão 1.6.1](docs/notas/v1.6.1.md)
- [Notas da versão 1.6.0](docs/notas/v1.6.0.md)
- [Notas da versão 1.5.0](docs/notas/v1.5.0.md)
- [Notas da versão 1.4.0](docs/notas/v1.4.0.md)
- [Notas da versão 1.3.7](docs/notas/v1.3.7.md)
- [Notas da versão 1.3.6](docs/notas/v1.3.6.md)
- [Notas da versão 1.3.5](docs/notas/v1.3.5.md)
- [Notas da versão 1.3.4](docs/notas/v1.3.4.md)

## Licença

O código do LauncherAPP usa a [licença MIT](LICENSE). As fontes embutidas têm licenças próprias (OFL, e Apache 2.0 na Permanent Marker), incluídas em
[`src/LauncherApp.App/Fonts/Licenses`](src/LauncherApp.App/Fonts/Licenses).
