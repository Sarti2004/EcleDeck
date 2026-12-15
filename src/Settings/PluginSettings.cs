namespace EcleDeck.Settings;

internal sealed record PluginSettings(bool ShowFolders)
{
	public static PluginSettings Default { get; } = new(ShowFolders: true);

	public static class Keys
	{
		public const string EntryTitle = "Settings";
		public const string ShowFolders = "showFolders";
		public const string ShowFoldersText = "showFoldersText";

		public static IReadOnlyList<string> All { get; } = [ShowFoldersText, ShowFolders];
	}

	public static PluginSettings FromStrings(Func<string, string?> read) =>
		new(bool.TryParse(read(Keys.ShowFoldersText) ?? read(Keys.ShowFolders), out var showFolders) ? showFolders : Default.ShowFolders);

	public IReadOnlyDictionary<string, string> ToStrings() =>
		new Dictionary<string, string>(StringComparer.Ordinal) { [Keys.ShowFoldersText] = ShowFolders ? "true" : "false" };
}
