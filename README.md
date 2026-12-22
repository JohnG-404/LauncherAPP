# LauncherAPP

Launcher e organizador de aplicativos e jogos para Windows. Encontra sozinho o que está instalado
(registro do Windows, Steam, Epic Games, GOG, Microsoft Store, Ubisoft Connect, EA app, Battle.net, Riot, Adobe…) e reúne tudo numa biblioteca única,
com ações para abrir, desinstalar, abrir a pasta e abrir no launcher de origem.

## Stack

- C# com .NET 10 e WPF, visual Fluent pela biblioteca [WPF-UI](https://github.com/lepoco/wpfui)
- SQLite (Microsoft.Data.Sqlite + Dapper) para a biblioteca local
- xUnit para testes, GitHub Actions para CI

## Estrutura

| Projeto | Papel |
| --- | --- |
| `src/LauncherApp.App` | Interface WPF (janela, telas, tema, idiomas) |
| `src/LauncherApp.Core` | Modelos, a interface `IAppSource`, a junção de duplicatas e o `ScanService` |
| `src/LauncherApp.Detection` | Regras de cada origem, sem depender do Windows: VDF/Steam, manifestos da Epic, registro, GOG, atalhos |
| `src/LauncherApp.Detection.Windows` | O que só roda no Windows: leitura do registro, Menu Iniciar, Microsoft Store e ícones |
| `src/LauncherApp.Data` | Biblioteca em SQLite (`%LocalAppData%\LauncherAPP\library.db`) |
| `tools/LauncherApp.ScanCli` | Diagnóstico: mostra no terminal o que cada origem encontrou |
| `tests/LauncherApp.Tests` | Testes automatizados |

## Como rodar

Precisa do Windows 10 ou 11 e do [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0).

```powershell
dotnet run --project src/LauncherApp.App
```

Ou abra `LauncherAPP.sln` no Visual Studio 2022 (17.14+) ou 2026 e rode o projeto `LauncherApp.App`.

Diagnóstico da detecção (sem abrir a janela):

```powershell
dotnet run --project tools/LauncherApp.ScanCli
dotnet run --project tools/LauncherApp.ScanCli -- --json relatorio.json
```

Instalador (Windows, precisa do [Inno Setup 6](https://jrsoftware.org/isinfo.php)):

```powershell
dotnet publish src/LauncherApp.App -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o publish
iscc installer\LauncherAPP.iss
```

O instalador sai em `dist\`. Pelo GitHub, o workflow **Release** gera o mesmo arquivo ao criar uma tag `v1.0.0`
ou ao rodá-lo manualmente em Actions; o `.exe` fica nos artefatos da execução.
Instala só para o usuário atual, sem pedir administrador.

Testes:

```powershell
dotnet test
```

## Idiomas

A interface está em português (Brasil) e inglês. O idioma inicial segue o do Windows e pode ser trocado
em Configurações. Os textos ficam em `src/LauncherApp.App/Resources/Strings.<idioma>.xaml`.

## Usando

- **Estante:** vitrine com o item selecionado (Jogar/Abrir, Abrir pasta, Abrir no launcher, menu ···) e estantes de capas
  (Favoritos, Jogos, Aplicativos). Clique seleciona, duplo clique abre, botão direito mostra todas as ações. Ctrl+F busca.
- **Desinstalar** sempre chama o desinstalador oficial do programa (ou o launcher de origem, como a Epic) depois de uma
  confirmação que mostra o comando. O LauncherAPP nunca apaga pastas sozinho.
- **Coleções**, **favoritos**, **esconder** e **adicionar manualmente** (um .exe ou atalho, com argumentos opcionais).
- **Personalizar um item** (botão direito > Personalizar): renomear, trocar o ícone, escolher ou buscar a capa,
  executar como administrador. Também: criar atalho na área de trabalho.
- **Capas reais:** jogos da Steam usam a capa que a Steam já baixou (ou a do site da Steam). Outros launchers usam o
  SteamGridDB, com uma chave grátis informada em Configurações, ou uma imagem escolhida por você.
- **Tempo de uso e recentes:** o app mede quanto tempo cada jogo aberto por ele ficou rodando (procura o processo dentro
  da pasta do jogo, inclusive para jogos abertos por steam:// e afins) e mostra a estante "Jogados recentemente".
- **Bandeja e atalho global:** fechar a janela deixa o app na bandeja, com os recentes no menu. Ctrl+Alt+L (ou o atalho
  escolhido) mostra a janela de qualquer lugar. Opcional: iniciar com o Windows, direto na bandeja.
- **Atualização automática:** ao abrir, o app confere a última release no GitHub; se houver uma nova, baixa o instalador,
  atualiza em modo silencioso e abre de novo. Uma tag `v1.2.3` gera a release pelo workflow Release,
  com o instalador e o arquivo `.sha256` dele; o app só instala se o SHA-256 do arquivo baixado bater.
- **Configurações:** idioma, origens ligadas/desligadas, capas, bandeja, atalho, iniciar com o Windows, atualizações,
  itens escondidos e a pasta de dados.

## Temas

Seis temas: Sem tema, Locadora, Fliperama, Terminal, Nave e Caderno (o claro). Cada um muda a capa, a vitrine,
o topo, os títulos das estantes e o fundo, não só as cores.

- `src/LauncherApp.Core/Themes/ThemeCatalog.cs`: a paleta de cada tema e como a cor de destaque do usuário entra nela,
  mais o aviso de contraste (menos de 3:1)
- `src/LauncherApp.App/Themes/<Tema>.xaml`: fontes, raios e o modelo de capa (`Theme.CoverTemplate`)
- `ThemeManager` junta os dois e aplica por região (`Lateral`, `Topo`, `Vitrine`, `Estantes`)
- As telas só usam recursos `Theme.*`, então um tema novo não mexe nelas
- Fontes embutidas em `src/LauncherApp.App/Fonts`, com as licenças (OFL; Permanent Marker é Apache 2.0)

A tela **Personalizar** escolhe o tema principal, a cor de destaque (original, uma para todos ou uma por tema)
e o tema de cada parte do app, com prévia. Tudo vale na hora e fica salvo em `settings.json`.

A aba **Detalhes** troca a cor de cada peça de um tema: fundo, barra lateral (fundo, faixa, logo, item ativo),
topo e busca, filtros, botões (normal e principal), campos e listas, vitrine (véu, moldura, etiqueta, botão Jogar e
secundários), estantes, capas, painéis fixos, avisos e menu do botão direito. São 71 cores por tema
(`ThemeTokens` no Core); cada peça segue uma cor básica até ser trocada, então mudar o Destaque muda tudo o que
segue o destaque. Aceita transparência (`#AARRGGBB`), e as cores de um tema podem ser copiadas e coladas em outro.

## Meu tema e Wallpaper Engine

- **Meu tema:** uma imagem própria para o fundo das estantes e outra para a vitrine (PNG, JPG, WEBP, BMP ou GIF animado),
  cada uma com o seu escurecimento. A imagem é copiada para `%LocalAppData%\LauncherAPP\media`. "Usar só as minhas
  imagens" deixa tudo no Neutro.
- **Wallpaper Engine:** lê os papéis de parede da Oficina (`steamapps/workshop/content/431960`) e os projetos próprios
  (`wallpaper_engine/projects/myprojects`). Vídeo e Web animam dentro do app (MediaElement e WebView2); Cena e
  Aplicativo só rodam no Wallpaper Engine, então aparece a prévia. Nada é copiado nem enviado: o app só lê do disco.
- Tudo pausa com a janela minimizada, com um jogo aberto pelo app ou quando o Windows pede menos animações.
  Opcional: pausar o Wallpaper Engine da área de trabalho durante o jogo e trocar junto com a área de trabalho
  (`wallpaper64.exe -control`).
- Código: `Detection/Wallpapers/WallpaperLibrary.cs` (leitura, testada), `App/Services/MediaService.cs`
  (o que mostrar e quando pausar) e `App/Views/MediaLayer.cs` (a camada atrás do conteúdo).

## Roadmap

- **Fase 0 — Fundação:** solução, janela com navegação, tema, idiomas, CI
- **Fase 1 — Detecção e biblioteca:** registro, Menu Iniciar, Steam, Epic, GOG, Microsoft Store; SQLite; grade e lista
- **Fase 2 — Ações e organização (1.0):** abrir, desinstalar, abrir pasta, abrir no launcher, favoritos, coleções, esconder, adicionar manualmente, layout v2 (vitrine e estantes), instalador
- **Fase 3 — Cinco temas e cores:** Locadora, Fliperama, Terminal, Nave e Caderno; cor de destaque; tema por parte do app; tela Personalizar
- **Fase 4 — Meu tema e Wallpaper Engine (1.2):** imagens próprias de fundo e vitrine, papéis de parede do Wallpaper Engine
- **Fase 5 — Além do MVP (1.3):** Ubisoft, EA, Battle.net e Riot; renomear, trocar ícone, executar como administrador, atalho na área de trabalho; capas reais, tempo de uso e recentes; bandeja, atalho global, iniciar com o Windows e atualização automática
