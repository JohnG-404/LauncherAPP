# LauncherAPP

Launcher e organizador de aplicativos e jogos para Windows. Encontra sozinho o que está instalado
(registro do Windows, Steam, Epic Games, GOG, Microsoft Store, Adobe…) e reúne tudo numa biblioteca única,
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

Testes:

```powershell
dotnet test
```

## Idiomas

A interface está em português (Brasil) e inglês. O idioma inicial segue o do Windows e pode ser trocado
em Configurações. Os textos ficam em `src/LauncherApp.App/Resources/Strings.<idioma>.xaml`.

## Roadmap

- **Fase 0 — Fundação:** solução, janela com navegação, tema, idiomas, CI
- **Fase 1 — Detecção e biblioteca:** registro, Menu Iniciar, Steam, Epic, GOG, Microsoft Store; SQLite; grade e lista
- **Fase 2 — Ações e organização:** abrir, desinstalar, abrir pasta, abrir no launcher, favoritos, coleções, instalador 1.0
- **Fase 3 — Além do MVP:** mais launchers, capas, tempo de uso, bandeja e atalho global
