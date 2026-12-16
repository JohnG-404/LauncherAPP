# Logo do LauncherAPP

- `logo.svg`: desenho original (grade de 256). Um "L" com o triângulo de "jogar" no canto: biblioteca + abrir.
- `LauncherAPP.ico`: ícone do .exe, do instalador, da janela e da bandeja (16, 20, 24, 32, 40, 48, 64, 96, 128 e 256 px).
- `logo-256.png`: imagem da barra de título.

Na lateral do app o logo é desenhado em vetor (`AppLogoMark` em `Themes/Shared.xaml`) e segue as cores do tema
(`Theme.RailLogoBg` e `Theme.RailLogoInk`). Ao mudar o desenho, mude os dois e gere o .ico de novo:

    pip install cairosvg pillow
    python tools/make-icon.py src/LauncherApp.App/Assets/logo.svg src/LauncherApp.App/Assets/LauncherAPP.ico
