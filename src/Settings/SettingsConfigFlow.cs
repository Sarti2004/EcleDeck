using System.Text.Json;
using MacroDeck.Sdk.Actions;
using MacroDeck.Sdk.ConfigFlow;

namespace EcleDeck.Settings;

// A single-step settings page; the host draws the fields.
internal sealed class SettingsConfigFlow(PluginSettings current) : IConfigFlow
{
	private const string SettingsStepId = "settings";

	public Task<ConfigFlowResult> StartAsync(IConfigFlowContext context, CancellationToken cancellationToken) =>
		Task.FromResult(ConfigFlowResult.Step(BuildSettingsStep(current)));

	public Task<ConfigFlowResult> SubmitAsync(
		string stepId,
		IReadOnlyDictionary<string, object?> input,
		IConfigFlowContext context,
		CancellationToken cancellationToken)
	{
		var settings = current with { ShowFolders = Flag(input, PluginSettings.Keys.ShowFolders) ?? current.ShowFolders };
		return Task.FromResult(ConfigFlowResult.Complete(
			PluginSettings.Keys.EntryTitle,
			settings.ToStrings().ToDictionary(pair => pair.Key, pair => ConfigFlowValue.Plain(pair.Value))));
	}

	private static ConfigFlowStep BuildSettingsStep(PluginSettings settings) => new()
	{
		StepId = SettingsStepId,
		Title = Strings.Settings.StepTitle(),
		Description = Strings.Settings.StepDescription(),
		Fields =
		[
			ActionParameter.Toggle(
				PluginSettings.Keys.ShowFolders,
				label: Strings.Settings.ShowFolders.Label(),
				description: Strings.Settings.ShowFolders.Description(),
				defaultValue: settings.ShowFolders),
		],
	};

	private static bool? Flag(IReadOnlyDictionary<string, object?> input, string key) =>
		input.TryGetValue(key, out var value)
			? value switch
			{
				bool flag => flag,
				JsonElement { ValueKind: JsonValueKind.True } => true,
				JsonElement { ValueKind: JsonValueKind.False } => false,
				JsonElement { ValueKind: JsonValueKind.String } text when bool.TryParse(text.GetString(), out var parsed) => parsed,
				string text when bool.TryParse(text, out var parsed) => parsed,
				_ => null,
			}
			: null;
}
