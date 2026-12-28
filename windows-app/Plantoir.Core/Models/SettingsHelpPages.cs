namespace Plantoir.Core.Models;

/// <summary>
/// Which page of Help the Help button of each pane of Settings opens (#886,
/// ruling 274.2), by the outline's own lines, as <see cref="DialogHelpPages"/>
/// is for the dialogs. <c>SettingsHelpPagesTests</c> holds the two to each other.
/// </summary>
public static class SettingsHelpPages
{
    // MARK: - Stored properties

    public static readonly DialogHelpPage General = new("tips", "settings: the tips switch (#851)");
    public static readonly DialogHelpPage Assistant = new("local-assistant", "settings: Settings > Assistant pane");
    public static readonly DialogHelpPage Preview = new("preview", "settings: Settings > Preview pane");
    public static readonly DialogHelpPage Obsidian = new("obsidian-addons", "settings: Settings > Obsidian pane");
    public static readonly DialogHelpPage Deploying = new("deploy-tokens", "settings: Settings > Deploying pane (after #696)");
    public static readonly DialogHelpPage Backups = new("backups", "settings: Settings > Backups pane");
    public static readonly DialogHelpPage OtherAssistants = new("set-up-assistant", "settings: the assistants pane (#855)");

    // MARK: - Functions

    /// <summary>
    /// The page for a pane, by the name <c>AppSettings.LastSettingsSection</c>
    /// keeps; null for a name that is no pane's.
    /// </summary>
    public static DialogHelpPage? For(string pane) => pane switch
    {
        "general" => General,
        "assistant" => Assistant,
        "preview" => Preview,
        "obsidian" => Obsidian,
        "deploying" => Deploying,
        "backups" => Backups,
        "otherAssistants" => OtherAssistants,
        _ => null,
    };
}
