# Temas, Meu tema e Wallpaper Engine

## Tela principal

No alto da tela **Personalizar** dá para escolher como a biblioteca aparece. Vale com qualquer tema, e a troca é na hora:

- **Prateleira** (padrão): capas em pé sobre prateleiras, com a vitrine do escolhido no alto.
- **Palco**: a arte do escolhido enche a janela, com uma fileira embaixo. A navegação passa da lateral para o alto.
- **Painel**: capas pequenas, aplicativos em linhas e os detalhes do escolhido sempre à direita.

Jogos aparecem como a capa inteira. Aplicativos têm um card próprio, com o ícone e o nome.

## Temas

Sete temas: Sem tema, Claro, Locadora, Fliperama, Terminal, Nave e Caderno. Cada um muda o desenho dos cards, a vitrine,
o topo, os títulos das estantes e o fundo, não só as cores.

| Tema | Jogos | Aplicativos |
| --- | --- | --- |
| Sem tema e Claro | Capa sobre uma prateleira lisa | Ícone sobre a cor dele |
| Locadora | Caixa de fita com lombada, em prateleira de madeira | Fita cassete |
| Fliperama | Gabinete com letreiro e botões | Cartucho |
| Terminal | Capa em âmbar; a escolhida aparece colorida | Linha de texto |
| Nave | Módulo de cantos cortados | Hexágono |
| Caderno | Foto colada com fita | Adesivo |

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
  cores dos painéis, botões e destaques saem dele. A vitrine da Prateleira mostra a arte do item escolhido, por cima dele.
- Lê os papéis de parede da Oficina (`steamapps/workshop/content/431960`) e os projetos próprios
  (`wallpaper_engine/projects/myprojects`). O app só lê esses arquivos do disco.
- O tema se ajusta a cada papel de parede, e cada escolha pode ser trocada à mão em Personalizar > Wallpaper Engine:
  - **Cores:** a base dos painéis, o destaque e uma segunda cor saem da imagem. A cor-tema do autor só vale quando ela
    aparece na imagem ou quando a imagem quase não tem cor.
  - **Painéis escuros ou claros:** uma imagem clara pede painéis claros.
  - **Estilo:** o desenho dos cards e as letras de Locadora, Fliperama, Terminal, Nave, Caderno ou o de vidro, pelas
    etiquetas da Oficina, pelo título ou pela própria imagem.
  - **Escurecimento e cobertura dos painéis:** o mínimo que deixa o texto com contraste de 4,5:1 na parte mais clara e na
    mais escura da imagem.
- Segue a área de trabalho: ao trocar o papel de parede no Wallpaper Engine, o app troca junto. Numa playlist, a troca
  chega em até 20 segundos. Com mais de um monitor, dá para escolher de qual copiar. Clicar em um papel de parede da lista para de seguir.
- Vídeo e Web animam dentro do app. Cena não anima fora do Wallpaper Engine: aparece parada, montada com as camadas dela em
  resolução total ou, quando não dá para montar, a maior imagem da cena ou a prévia. Efeitos e partículas ficam de fora.
- Tudo pausa com a janela minimizada, com um jogo aberto pelo app ou quando o Windows pede menos animações.
- Opcional: pausar o Wallpaper Engine da área de trabalho durante o jogo.

## No código

- `src/LauncherApp.Core/Themes/ThemeCatalog.cs`: a paleta de cada tema, como a cor de destaque entra nela e o aviso de
  contraste (menos de 3:1)
- `src/LauncherApp.Core/Themes/ThemeTokens.cs`: as cores que a aba Detalhes permite trocar
- `src/LauncherApp.Core/Themes/WallpaperTheme.cs`: as cores tiradas do papel de parede e o ajuste automático (contas em `Oklch.cs`)
- `src/LauncherApp.Core/Themes/WallpaperStyle.cs`: o estilo que combina com cada papel de parede
- `src/LauncherApp.App/Themes/<Tema>.xaml`: fontes, raios e os cards de jogo (`Theme.CoverTemplate`) e de aplicativo (`Theme.AppTemplate`)
- `ThemeManager` junta tudo e aplica por região (`Lateral`, `Topo`, `Vitrine`, `Estantes`)
- `src/LauncherApp.App/Views/LibraryPage.xaml`: as três telas principais (`LibraryLayout`)
- As telas só usam recursos `Theme.*`, então um tema novo não mexe nelas
- `src/LauncherApp.Detection/Wallpapers/WallpaperLibrary.cs`: leitura dos papéis de parede
- `src/LauncherApp.Detection/Wallpapers/SceneComposer.cs`: monta a cena com as camadas (`SceneArt.cs` lê os arquivos)
- `src/LauncherApp.Detection/Wallpapers/WallpaperConfig.cs`: o que está em cada monitor, pelo config.json do Wallpaper Engine
- `src/LauncherApp.Detection.Windows/WallpaperEngine.cs`: os comandos para o Wallpaper Engine aberto, que responde no console
- `src/LauncherApp.App/Services/MediaService.cs`: o que mostrar e quando pausar
- `src/LauncherApp.App/Views/MediaLayer.cs`: a camada atrás do conteúdo
