using System.Globalization;
using LauncherApp.App.Services;
using LauncherApp.Core.Library;
using LauncherApp.Core.Models;

namespace LauncherApp.App.ViewModels;

/// <summary>Como a regra de uma coleção automática aparece escrita: "Sem uso há 6 meses (jogos)".</summary>
public static class RuleTexts
{
    public static string Describe(CollectionRule rule)
    {
        if (rule is { Kind: CollectionRuleKind.NeverUsed, Only: AppKind.Game })
        {
            return LocalizationService.Get("Rule_NeverPlayed");
        }

        var text = LocalizationService.Format("Rule_" + rule.Kind, ValueText(rule.Kind, rule.Value));
        return rule.Only is { } only ? $"{text} ({LocalizationService.Get(only == AppKind.Game ? "Nav_Games" : "Nav_Apps").ToLower(CultureInfo.CurrentCulture)})" : text;
    }

    public static string ValueText(CollectionRuleKind kind, int value) => kind switch
    {
        CollectionRuleKind.NeverUsed => "",
        CollectionRuleKind.LargerThan => value + " GB",
        _ => value switch
        {
            1 => LocalizationService.Get("Time_Month"),
            12 => LocalizationService.Get("Time_Year"),
            _ when value % 12 == 0 => LocalizationService.Format("Time_Years", value / 12),
            _ => LocalizationService.Format("Time_Months", value),
        },
    };
}
