using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using LauncherApp.App.Services;
using LauncherApp.App.ViewModels;
using LauncherApp.Core.Library;
using LauncherApp.Core.Models;

namespace LauncherApp.App.Views.Dialogs;

/// <summary>Cria ou muda uma coleção automática: a regra, o tipo de item e o nome.</summary>
public static class RuleDialog
{
    private static readonly int[] Months = [1, 3, 6, 12, 24];
    private static readonly int[] Gigabytes = [1, 5, 10, 20, 50, 100];

    /// <param name="collection">A coleção a mudar; null cria uma.</param>
    public static async Task ShowAsync(CollectionViewModel? collection = null)
    {
        var store = LibraryStore.Instance;
        var current = collection?.Rule ?? new CollectionRule(CollectionRuleKind.UnusedFor, 6);

        var kindBox = Combo("RuleKind", "Rule_Kind");
        foreach (var kind in Enum.GetValues<CollectionRuleKind>())
        {
            Add(kindBox, LocalizationService.Get("RuleOption_" + kind), kind, kind == current.Kind);
        }

        var valueBox = Combo("RuleValue", "Rule_Value");
        var onlyBox = Combo("RuleOnly", "Col_Kind");
        foreach (var (key, only) in new (string, AppKind?)[] { ("Rule_Both", null), ("Nav_Games", AppKind.Game), ("Nav_Apps", AppKind.App) })
        {
            Add(onlyBox, LocalizationService.Get(key), only, only == current.Only);
        }

        var nameBox = new Wpf.Ui.Controls.TextBox { Name = "RuleName" };
        AutomationProperties.SetName(nameBox, LocalizationService.Get("Collection_NameLabel"));
        var valueLabel = Label("Rule_Value");
        var preview = new TextBlock { Name = "RulePreview", Margin = new Thickness(0, 16, 0, 0), TextWrapping = TextWrapping.Wrap };
        preview.SetResourceReference(TextBlock.ForegroundProperty, "Theme.Ink2");

        // O nome acompanha a regra enquanto o usuário não escrever outro.
        var suggested = collection is null ? "" : RuleTexts.Describe(current);
        nameBox.Text = collection?.Name ?? "";
        ListValues(current.Value);
        Update();

        kindBox.SelectionChanged += (_, _) =>
        {
            ListValues(null);
            Update();
        };
        valueBox.SelectionChanged += (_, _) => Update();
        onlyBox.SelectionChanged += (_, _) => Update();

        var body = new StackPanel
        {
            Children = { Label("Rule_Kind", first: true), kindBox, valueLabel, valueBox, Label("Col_Kind"), onlyBox, Label("Collection_NameLabel"), nameBox, preview },
        };
        var ok = DialogWindow.Show(
            LocalizationService.Get(collection is null ? "Rule_NewTitle" : "Rule_EditTitle"),
            body,
            LocalizationService.Get("Dialog_Save"),
            canConfirm: () => !string.IsNullOrWhiteSpace(nameBox.Text));
        if (ok)
        {
            await (collection is null ? store.CreateCollectionAsync(nameBox.Text, Chosen()) : store.UpdateCollectionAsync(collection.Id, nameBox.Text, Chosen()));
        }

        CollectionRule Chosen()
        {
            var kind = (CollectionRuleKind)TagOf(kindBox)!;
            return new CollectionRule(kind, kind == CollectionRuleKind.NeverUsed ? 0 : TagOf(valueBox) as int? ?? 0, TagOf(onlyBox) as AppKind?);
        }

        // Meses ou GB, conforme a regra.
        void ListValues(int? chosen)
        {
            var kind = (CollectionRuleKind)TagOf(kindBox)!;
            valueBox.Items.Clear();
            var usesValue = kind != CollectionRuleKind.NeverUsed;
            valueBox.Visibility = valueLabel.Visibility = usesValue ? Visibility.Visible : Visibility.Collapsed;
            if (!usesValue)
            {
                return;
            }

            var selected = chosen is > 0 ? chosen.Value : kind == CollectionRuleKind.LargerThan ? 20 : kind == CollectionRuleKind.UnusedFor ? 6 : 1;
            foreach (var value in (kind == CollectionRuleKind.LargerThan ? Gigabytes : Months).Append(selected).Distinct().Order())
            {
                Add(valueBox, RuleTexts.ValueText(kind, value), value, value == selected);
            }
        }

        void Update()
        {
            if (kindBox.SelectedItem is null || onlyBox.SelectedItem is null || (valueBox.SelectedItem is null && valueBox.Visibility == Visibility.Visible))
            {
                return; // no meio da troca dos valores
            }

            var rule = Chosen();
            var text = RuleTexts.Describe(rule);
            if (string.IsNullOrWhiteSpace(nameBox.Text) || nameBox.Text == suggested)
            {
                nameBox.Text = text;
            }

            suggested = text;
            var count = rule.Apply(store.Items.Select(i => i.Item), DateTimeOffset.Now).Count;
            preview.Text = LocalizationService.Format("Rule_Preview", count) + " " + LocalizationService.Get("Rule_UseNote");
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
