using System.Text.Json;
using MacroDeck.Localization;
using MacroDeck.Sdk.Actions;
using MacroDeck.Sdk.ConfigFlow;

namespace MyPlugin.Integration;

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
		var greeting = Text(input, PluginSettings.Keys.Greeting);
		if (string.IsNullOrEmpty(greeting))
		{
			var message = Strings.ConfigFlow.Errors.NoGreeting();
			return Task.FromResult(ConfigFlowResult.Error(
				BuildSettingsStep(current),
				message,
				new Dictionary<string, LocalizedText> { [PluginSettings.Keys.Greeting] = message }));
		}

		// Completing makes the host re-initialize the integration, which reads these values.
		var settings = current with { Greeting = greeting };
		return Task.FromResult(ConfigFlowResult.Complete(
			PluginSettings.Keys.EntryTitle,
			settings.ToStrings().ToDictionary(pair => pair.Key, pair => ConfigFlowValue.Plain(pair.Value))));
	}

	private static ConfigFlowStep BuildSettingsStep(PluginSettings settings) => new()
	{
		StepId = SettingsStepId,
		Title = Strings.ConfigFlow.StepTitle(),
		Description = Strings.ConfigFlow.StepDescription(),
		Fields =
		[
			ActionParameter.Text(
				PluginSettings.Keys.Greeting,
				label: Strings.ConfigFlow.Greeting.Label(),
				description: Strings.ConfigFlow.Greeting.Description(),
				placeholder: PluginSettings.DefaultGreeting,
				defaultValue: settings.Greeting),
		],
	};

	private static string? Text(IReadOnlyDictionary<string, object?> input, string key) =>
		input.TryGetValue(key, out var value)
			? (value is JsonElement { ValueKind: JsonValueKind.String } text ? text.GetString() : value?.ToString())?.Trim()
			: null;
}
