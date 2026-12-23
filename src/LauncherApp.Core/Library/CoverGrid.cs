namespace LauncherApp.Core.Library;

public enum GridMove
{
    Left,
    Right,
    Up,
    Down,
    RowStart,
    RowEnd,
}

/// <summary>A tela principal, escolhida em Personalizar.</summary>
public enum LibraryLayout
{
    /// <summary>Vitrine no alto e capas em pé sobre prateleiras.</summary>
    Prateleira,

    /// <summary>A arte do item escolhido enche a janela, com uma fileira só embaixo.</summary>
    Palco,

    /// <summary>Capas pequenas e aplicativos em linhas, com os detalhes fixos à direita.</summary>
    Painel,
}

/// <summary>Contas da estante: quantas capas cabem numa fileira e para onde cada seta leva.</summary>
public static class CoverGrid
{
    public static int Columns(double width, double slot) => Math.Max(1, (int)Math.Floor((width + 0.01) / slot));

    /// <param name="rows">Quantas capas há em cada linha da tela; 0 é uma linha sem capas (vitrine, título de estante).</param>
    /// <returns>A nova posição, ou null quando não há capa para esse lado.</returns>
    public static (int Row, int Column)? Move(IReadOnlyList<int> rows, int row, int column, GridMove move)
    {
        switch (move)
        {
            case GridMove.RowStart:
                return (row, 0);
            case GridMove.RowEnd:
                return (row, rows[row] - 1);
            case GridMove.Left when column > 0:
                return (row, column - 1);
            case GridMove.Right when column < rows[row] - 1:
                return (row, column + 1);
        }

        var step = move is GridMove.Left or GridMove.Up ? -1 : 1;
        for (var r = row + step; r >= 0 && r < rows.Count; r += step)
        {
            if (rows[r] > 0)
            {
                // Esquerda e direita continuam na fileira vizinha; para cima e para baixo a coluna fica, se ela existir lá.
                return (r, move switch
                {
                    GridMove.Left => rows[r] - 1,
                    GridMove.Right => 0,
                    _ => Math.Min(column, rows[r] - 1),
                });
            }
        }

        return null;
    }
}
