namespace MyPlugin;

/// <summary>The values the config flow stores. Add a property, a key and a field in <see cref="Integration.SettingsConfigFlow"/>.</summary>
internal sealed record PluginSettings(string Greeting)
{
	public const string DefaultGreeting = "Hello from My Plugin!";

	public static PluginSettings Default { get; } = new(DefaultGreeting);

	public static class Keys
	{
		public const string EntryTitle = "Settings";
		public const string Greeting = "greeting";

		public static IReadOnlyList<string> All { get; } = [Greeting];
	}

	public static PluginSettings FromStrings(Func<string, string?> read) =>
		new(read(Keys.Greeting) is { Length: > 0 } greeting ? greeting : DefaultGreeting);

	public IReadOnlyDictionary<string, string> ToStrings() =>
		new Dictionary<string, string>(StringComparer.Ordinal) { [Keys.Greeting] = Greeting };
}
