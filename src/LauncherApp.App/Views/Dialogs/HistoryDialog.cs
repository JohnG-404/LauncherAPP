using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using LauncherApp.App.Services;
using LauncherApp.App.ViewModels;
using LauncherApp.Core.Library;

namespace LauncherApp.App.Views.Dialogs;

/// <summary>O histórico de partidas, de um jogo ou de todos: totais, um gráfico dos últimos dias e as partidas ou os jogos mais jogados.</summary>
public static class HistoryDialog
{
    private const int ChartDays = 14;
    private const int MaxRows = 8;
    private const double ChartHeight = 96;

    /// <param name="item">Null mostra todos os jogos.</param>
    public static async Task ShowAsync(AppItemViewModel? item = null)
    {
        var records = await LibraryStore.Instance.GetHistoryAsync(item?.Key);
        var today = DateOnly.FromDateTime(DateTime.Now);
        var month = PlayHistory.PerDay(records, today, 30);
        var body = new StackPanel();
        body.Children.Add(DialogWindow.KeyValues(
        [
            (LocalizationService.Get("History_Week"), Duration(Sum(month.TakeLast(7)))),
            (LocalizationService.Get("History_Month"), Duration(Sum(month))),
            (LocalizationService.Get("History_Total"), item is null ? null : item.PlayedText),
        ]));

        if (records.Count == 0)
        {
            body.Children.Add(Text(LocalizationService.Get("History_Empty"), "Theme.Ink2", new Thickness(0, 16, 0, 0)));
        }
        else
        {
            body.Children.Add(Heading(LocalizationService.Format("History_Days", ChartDays)));
            body.Children.Add(Chart([.. month.TakeLast(ChartDays)]));
            if (item is not null)
            {
                body.Children.Add(Heading(LocalizationService.Get("History_Sessions")));
                body.Children.Add(Rows(records.Take(MaxRows).Select(r => (r.StartedAt.LocalDateTime.ToString("g"), Duration(r.Duration)))));
            }
            else if (PlayHistory.PerGame(records.Where(r => r.StartedAt.LocalDateTime >= DateTime.Today.AddDays(-29))) is { Count: > 0 } games)
            {
                body.Children.Add(Heading(LocalizationService.Get("History_Most")));
                body.Children.Add(Rows(games.Take(MaxRows).Select(g => (g.Name, Duration(g.Time)))));
            }

            body.Children.Add(Text(LocalizationService.Get("History_Since"), "Theme.Ink2", new Thickness(0, 14, 0, 0)));
        }

        var title = item is null ? LocalizationService.Get("History_Title") : LocalizationService.Format("History_TitleOf", item.Name);

        // Tela baixa ou modo controle: o conteúdo rola, e o botão de fechar continua à vista.
        var scroll = new ScrollViewer
        {
            Content = body,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            MaxHeight = Math.Max(240, (SystemParameters.WorkArea.Height / ControllerMode.Scale) - 220),
        };
        DialogWindow.Show(title, scroll, primaryText: null, closeText: LocalizationService.Get("Dialog_Close"));
    }

    private static TimeSpan Sum(IEnumerable<(DateOnly Day, TimeSpan Time)> days) => days.Aggregate(TimeSpan.Zero, (sum, d) => sum + d.Time);

    private static string Duration(TimeSpan time) => time <= TimeSpan.Zero ? "—" : AppItemViewModel.FormatDuration(time);

    /// <summary>Uma barra por dia, com o dia do mês embaixo e o tempo do dia mais jogado em cima dela.</summary>
    private static Grid Chart(IReadOnlyList<(DateOnly Day, TimeSpan Time)> days)
    {
        var most = days.Max(d => d.Time);
        var chart = new Grid { Height = ChartHeight + 40 };
        AutomationProperties.SetAutomationId(chart, "HistoryChart");
        var labeled = false;
        for (var i = 0; i < days.Count; i++)
        {
            var (day, time) = days[i];
            chart.ColumnDefinitions.Add(new ColumnDefinition());
            var column = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom, Background = System.Windows.Media.Brushes.Transparent };
            column.ToolTip = day.ToString("d") + ": " + Duration(time);
            if (time == most && most > TimeSpan.Zero && !labeled)
            {
                labeled = true;
                column.Children.Add(Label(Short(time), "Theme.Ink"));
            }

            var bar = new Border
            {
                Height = most > TimeSpan.Zero && time > TimeSpan.Zero ? Math.Max(3, ChartHeight * (time / most)) : 1,
                Margin = new Thickness(5, 0, 5, 0),
                CornerRadius = new CornerRadius(3, 3, 0, 0),
            };
            bar.SetResourceReference(Border.BackgroundProperty, time > TimeSpan.Zero ? "Theme.Accent" : "Theme.PanelBorder");
            column.Children.Add(bar);
            var date = Label(day.Day.ToString(), "Theme.Ink2");
            AutomationProperties.SetName(date, (string)column.ToolTip); // é o que o leitor de tela lê
            column.Children.Add(date);
            Grid.SetColumn(column, i);
            chart.Children.Add(column);
        }

        return chart;
    }

    private static string Short(TimeSpan time) => time.TotalHours >= 1 ? $"{time.TotalHours:0.#} h" : $"{Math.Max(1, (int)time.TotalMinutes)} m";

    private static TextBlock Label(string text, string ink)
    {
        var label = Text(text, ink, new Thickness(0, 3, 0, 3));
        label.FontSize = 11;
        label.TextWrapping = TextWrapping.NoWrap;
        label.HorizontalAlignment = HorizontalAlignment.Center;
        return label;
    }

    private static Grid Rows(IEnumerable<(string Left, string Right)> rows)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        foreach (var (left, right) in rows)
        {
            var row = grid.RowDefinitions.Count;
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var name = Text(left, "Theme.Ink", new Thickness(0, 3, 12, 3));
            name.TextWrapping = TextWrapping.NoWrap;
            name.TextTrimming = TextTrimming.CharacterEllipsis;
            var time = Text(right, "Theme.Ink", new Thickness(0, 3, 0, 3));
            Grid.SetRow(name, row);
            Grid.SetRow(time, row);
            Grid.SetColumn(time, 1);
            grid.Children.Add(name);
            grid.Children.Add(time);
        }

        return grid;
    }

    private static TextBlock Heading(string text)
    {
        var heading = Text(text, "Theme.Ink2", new Thickness(0, 18, 0, 6));
        heading.FontWeight = FontWeights.SemiBold;
        return heading;
    }

    private static TextBlock Text(string text, string ink, Thickness margin)
    {
        var block = new TextBlock { Text = text, Margin = margin, TextWrapping = TextWrapping.Wrap };
        block.SetResourceReference(TextBlock.ForegroundProperty, ink);
        return block;
    }
}
