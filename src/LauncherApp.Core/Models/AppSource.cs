namespace LauncherApp.Core.Models;

/// <summary>De onde um item da biblioteca foi detectado.</summary>
public enum AppSource
{
    Registry,
    StartMenu,
    Steam,
    Epic,
    Gog,
    MicrosoftStore,
    Adobe,
    Manual,
    Ubisoft,
    EA,
    BattleNet,
    Riot,

    /// <summary>Uma pasta escolhida pelo usuário, com jogos portáteis (sem instalador).</summary>
    Folder,
}
