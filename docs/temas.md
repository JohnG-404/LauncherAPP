# Temas, Meu tema e Wallpaper Engine

## Temas

Seis temas: Sem tema, Locadora, Fliperama, Terminal, Nave e Caderno (o claro). Cada um muda a capa, a vitrine,
o topo, os títulos das estantes e o fundo, não só as cores.

A tela **Personalizar** escolhe o tema principal, a cor de destaque (original, uma para todos ou uma por tema)
e o tema de cada parte do app, com prévia. Tudo vale na hora e fica salvo em `settings.json`.

A aba **Detalhes** troca a cor de cada peça de um tema: fundo, barra lateral, topo e busca, filtros, botões, campos e
listas, vitrine, estantes, capas, painéis fixos, avisos e menu do botão direito. Cada peça segue uma cor básica até ser
trocada, então mudar o Destaque muda tudo o que segue o destaque. Aceita transparência (`#AARRGGBB`), e as cores de um
tema podem ser copiadas e coladas em outro.

## Meu tema

Uma imagem própria para o fundo das estantes e outra para a vitrine (PNG, JPG, WEBP, BMP ou GIF animado), cada uma com o
seu escurecimento. A imagem é copiada para `%LocalAppData%\LauncherAPP\media`. "Usar só as minhas imagens" deixa tudo no
tema neutro.

## Wallpaper Engine

- É um tema próprio, que substitui os outros enquanto está ligado: o papel de parede fica atrás da janela inteira, e as
  cores dos painéis, botões e destaques saem dele.
- Lê os papéis de parede da Oficina (`steamapps/workshop/content/431960`) e os projetos próprios
  (`wallpaper_engine/projects/myprojects`). O app só lê esses arquivos do disco.
- Vídeo e Web animam dentro do app. Cena não anima fora do Wallpaper Engine: aparece a arte em resolução total ou, quando
  não dá para ler a arte, a imagem de prévia.
- Tudo pausa com a janela minimizada, com um jogo aberto pelo app ou quando o Windows pede menos animações.
- Opcional: pausar o Wallpaper Engine da área de trabalho durante o jogo e trocar junto com a área de trabalho.

## No código

- `src/LauncherApp.Core/Themes/ThemeCatalog.cs`: a paleta de cada tema, como a cor de destaque entra nela e o aviso de
  contraste (menos de 3:1)
- `src/LauncherApp.Core/Themes/ThemeTokens.cs`: as cores que a aba Detalhes permite trocar
- `src/LauncherApp.Core/Themes/WallpaperTheme.cs`: as cores tiradas do papel de parede
- `src/LauncherApp.App/Themes/<Tema>.xaml`: fontes, raios e o modelo de capa (`Theme.CoverTemplate`)
- `ThemeManager` junta tudo e aplica por região (`Lateral`, `Topo`, `Vitrine`, `Estantes`)
- As telas só usam recursos `Theme.*`, então um tema novo não mexe nelas
- `src/LauncherApp.Detection/Wallpapers/WallpaperLibrary.cs`: leitura dos papéis de parede
- `src/LauncherApp.App/Services/MediaService.cs`: o que mostrar e quando pausar
- `src/LauncherApp.App/Views/MediaLayer.cs`: a camada atrás do conteúdo
