using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using LauncherApp.App.Services;
using LauncherApp.App.ViewModels;
using LauncherApp.Core.Library;

namespace LauncherApp.App.Views.Dialogs;

/// <summary>Em que pé o jogo está, a nota e as anotações do usuário.</summary>
public static class ReviewDialog
{
    public static async Task ShowAsync(AppItemViewModel item)
    {
        var current = item.Item;
        var statusBox = Combo("ReviewStatus", "Status_Menu");
        Add(statusBox, LocalizationService.Get("Status_None"), null, current.Status is null);
        foreach (var status in Enum.GetValues<GameStatus>())
        {
            Add(statusBox, LocalizationService.Get("Status_" + status), status, status == current.Status);
        }

        var ratingBox = Combo("ReviewRating", "Review_Rating");
        Add(ratingBox, LocalizationService.Get("Review_NoRating"), null, current.Rating is null);
        for (var rating = 1; rating <= LibraryItem.MaxRating; rating++)
        {
            Add(ratingBox, LocalizationService.Format("Review_RatingValue", rating, LibraryItem.MaxRating), rating, rating == current.Rating);
        }

        var notesBox = new Wpf.Ui.Controls.TextBox
        {
            Name = "ReviewNotes",
            Text = current.Notes ?? "",
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            Height = 150,
            VerticalContentAlignment = VerticalAlignment.Top,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        };
        AutomationProperties.SetName(notesBox, LocalizationService.Get("Review_Notes"));

        var body = new StackPanel { Children = { Label("Status_Menu", first: true), statusBox, Label("Review_Rating"), ratingBox, Label("Review_Notes"), notesBox } };
        if (DialogWindow.Show(item.Name, body, LocalizationService.Get("Dialog_Save")))
        {
            await LibraryStore.Instance.SetReviewAsync(item.Key, TagOf(statusBox) as GameStatus?, TagOf(ratingBox) as int?, notesBox.Text);
        }
    }

    private static object? TagOf(ComboBox box) => (box.SelectedItem as ComboBoxItem)?.Tag;

    private static ComboBox Combo(string id, string label)
    {
        var box = new ComboBox { Name = id, Width = 280, HorizontalAlignment = HorizontalAlignment.Left };
        AutomationProperties.SetName(box, LocalizationService.Get(label));
        return box;
    }

    private static void Add(ComboBox box, string text, object? tag, bool selected) =>
        box.Items.Add(new ComboBoxItem { Content = text, Tag = tag, IsSelected = selected });

    private static TextBlock Label(string key, bool first = false)
    {
        var label = new TextBlock { Text = LocalizationService.Get(key), Margin = new Thickness(0, first ? 0 : 14, 0, 6) };
        label.SetResourceReference(TextBlock.ForegroundProperty, "Theme.Ink2");
        return label;
    }
}
