# Catálogo de logos

- `logos.txt`: nomes dos arquivos do projeto [Dashboard Icons](https://github.com/homarr-labs/dashboard-icons)
  (licença Apache-2.0), um por linha. Fica só a lista de nomes: as imagens são baixadas quando um card precisa.
  Nomes genéricos (`files`, `video`), curtos demais e variantes de cor ficam de fora.
- `aliases.txt`: nomes de programas do Windows que não são iguais ao nome no catálogo.
- `launcher-covers.txt`: endereço da arte oficial de launchers que não têm capa em loja nenhuma (Battle.net e Riot
  Client). O app baixa a imagem quando precisa e usa o meio dela como capa. Se o endereço sair do ar, o card volta a
  mostrar a logo e o nome.

As logos são marcas dos seus donos e servem aqui para identificar cada aplicativo.

Para atualizar a lista: `python tools/update-logos.py`.
