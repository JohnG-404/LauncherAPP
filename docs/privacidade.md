# Privacidade

O LauncherAPP não tem conta, anúncios nem telemetria. Este documento descreve o que o código acessa na internet.

## O que o app acessa

| Serviço | Para quê | O que é enviado | Quando |
| --- | --- | --- | --- |
| GitHub (`api.github.com`, `github.com`) | Procurar e baixar atualizações | A versão do app | Ao abrir e, com o app aberto, no máximo uma vez por hora, se a opção estiver ligada, ou em "Procurar agora". O download só ocorre depois do seu sim |
| Steam (`store.steampowered.com` e servidores de imagem da Steam) | Capas de jogos | O número do jogo na Steam ou o nome do jogo, inclusive de jogos de outros launchers | Com "Baixar capas da internet" ligado, quando não há capa no computador |
| Microsoft Store (`displaycatalog.mp.microsoft.com` e `store-images.s-microsoft.com`) | Capas de jogos | O código do pacote, para jogos instalados pela Microsoft Store, ou o nome do jogo | Com "Baixar capas da internet" ligado, quando não há capa no computador nem na Steam |
| Blizzard e Riot Games (`blz-contentstack-images.akamaized.net` e `www.riotgames.com`) | Capas do Battle.net e do Riot Client | Nada além do pedido da imagem | Com "Baixar capas da internet" ligado, quando um desses launchers está em Jogos sem capa |
| SteamGridDB (`www.steamgriddb.com`) | Capas e ícones de jogos | O nome do jogo e a sua chave | Só se você informar uma chave |
| Catálogo de logos Dashboard Icons (`cdn.jsdelivr.net`) | Ícones de aplicativos | O nome da logo, como `discord`. A lista de nomes vem dentro do app, então só há acesso quando a logo existe no catálogo | Com a busca de ícones ligada, quando o ícone do computador falta ou é ruim |
| Wikipedia, Wikidata e Wikimedia Commons | Ícones de aplicativos e imagens de jogos | O nome do aplicativo, do jogo ou do fabricante | Com a busca de ícones ou de capas ligada, quando a imagem local falta ou é ruim |
| WinGet, o instalador do Windows (catálogo da Microsoft e, ao atualizar, o site de cada programa) | Procurar e instalar versões novas dos programas | O que o WinGet da Microsoft envia; o LauncherAPP só o chama. A comparação com os programas instalados é feita por ele no computador | Ao abrir a página Atualizações ou em "Procurar de novo". A instalação só ocorre depois do seu sim |
| Site oficial do aplicativo ou do fabricante | Ícone | Nada além da visita ao site | Quando as fontes acima não têm um ícone |

Como em qualquer acesso à internet, esses serviços também veem o seu endereço IP. Os pedidos levam a identificação
`LauncherAPP` com o número da versão. Baixar uma imagem ou o instalador pode levar a servidores de arquivos desses serviços.

Nas pastas extras, o nome do jogo é o da subpasta, e é ele que vai na busca da capa.

O app não envia a lista completa de programas de uma vez, mas faz uma busca para cada item que precisa de imagem.

## Como desligar

Em **Configurações**, desligue:

- "Baixar capas da internet"
- "Buscar ícones na internet quando o do PC é pequeno ou genérico"
- "Procurar atualizações ao abrir e de hora em hora"

Na primeira instalação, o instalador também mostra um resumo desta página e deixa desmarcar esses acessos.

As três opções vêm ligadas, e o primeiro escaneamento já pode fazer buscas. Com elas desligadas, o app só faz esses acessos
quando você pede, em "Procurar agora" ou "Buscar ícone na internet".

## Outros acessos

- **Papéis de parede do tipo Web:** são páginas feitas por outras pessoas, abertas dentro do app pelo WebView2 da Microsoft.
  Elas podem acessar a internet por conta própria.
- **Jogos, launchers e desinstaladores** abertos pelo app seguem as regras de cada um.
- **Links**, como "Pegar uma chave", abrem no navegador ou na Steam.

## O que fica no computador

Tudo fica em `%LocalAppData%\LauncherAPP`: a biblioteca, os favoritos, o tempo de uso e o histórico de partidas (`library.db`), as preferências
(`settings.json` e a cópia `settings.json.bak`), as imagens, os dados do WebView2 e o registro de erros (`crash.log`).
Nenhum desses arquivos é enviado.

Para contar o tempo dos jogos abertos por fora, o app olha a cada 10 segundos o caminho dos programas abertos e guarda só as
partidas dos jogos da biblioteca. Isso pode ser desligado em Configurações, em "Contar também o tempo dos jogos abertos fora
do LauncherAPP".

Para mostrar o último uso dos jogos, o app lê no computador os arquivos `localconfig.vdf` da Steam, de todas as contas que já
entraram nela aqui, e guarda só a data mais nova de cada jogo instalado.

Para saber há quanto tempo um programa está sem uso, o app lê o registro que o próprio Windows mantém do que é aberto pelo
Explorador de Arquivos e pelo Menu Iniciar (a chave `UserAssist`, da sua conta). Ele guarda só a data mais nova de cada item da
biblioteca; o que não está nela é ignorado. Nada é escrito nesse registro.

Para calcular o tamanho dos itens que não o informam, o app lê os nomes e os tamanhos dos arquivos na pasta deles, sem abrir
nenhum arquivo.

Para mostrar o FPS medido de cada jogo, o app lê o arquivo `partidas.json` do Otimizador, se esse programa estiver instalado, e
usa só o jogo, a data e o FPS de cada partida. Ele não altera nem guarda uma cópia desse arquivo.

O botão "Jogar com o Otimizador" só aparece se você ligar essa opção no Otimizador. O app lê a lista de jogos que ele aceita abrir e,
quando você clica, envia só o identificador do jogo ao Otimizador deste computador. Nada passa pela internet.

A página Abertos lê os programas em execução na sua conta, com a memória e as janelas de cada um, só enquanto está na tela.
Nada disso é guardado.

A situação, a nota e as anotações dos jogos ficam em `library.db` e entram no backup.

A lista do clique direito na barra de tarefas é guardada pelo Windows, com os nomes dos recentes e dos favoritos. Desligar
"Mostrar os usados recentemente" tira os recentes dela.

A chave do SteamGridDB é guardada em `settings.json` protegida pelo Windows: só a sua conta, neste computador, consegue
lê-la. Outros programas abertos na sua conta também conseguiriam. Até a versão 1.4 ela ficava em texto comum; a 1.5 a
protege na primeira abertura.

O **backup** é um arquivo `.zip` salvo onde você escolher, com a biblioteca, as preferências e as imagens em uso. Ele não é
criptografado e mostra os programas que você tem e as pastas deles, mas não leva a chave do SteamGridDB. Antes de restaurar
um backup, o app guarda a biblioteca atual na subpasta `backups`.

O app também faz sozinho um backup por dia nessa subpasta, sem as imagens. Ficam os 7 mais novos e um por semana das 4
semanas anteriores.
