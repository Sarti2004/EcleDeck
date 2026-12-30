using EcleDeck.Eclectic;
using MacroDeck.Localization;
using MacroDeck.Sdk;
using MacroDeck.Sdk.Actions;

namespace EcleDeck.Actions;

internal sealed class SetOutputDeviceAction(EclecticApi api) : IDynamicOptionsActionDefinition
{
	public const string DeviceParameter = "device";
	public const string AlternateParameter = "alternate";

	public string Id => "set-output-device";

	public LocalizedText Name => Strings.Actions.SetOutputDevice.Name();

	public LocalizedText Description => Strings.Actions.SetOutputDevice.Description();

	public MacroDeckPlatform Platforms => MacroDeckPlatform.Windows | MacroDeckPlatform.MacOs;

	public IReadOnlyList<ActionParameter> Parameters { get; } =
	[
		ActionParameter.Autocomplete(
			DeviceParameter,
			label: Strings.Actions.SetOutputDevice.Device(),
			description: Strings.Actions.SetOutputDevice.DeviceDescription(),
			required: true),
		ActionParameter.Autocomplete(
			AlternateParameter,
			label: Strings.Actions.SetOutputDevice.Alternate(),
			description: Strings.Actions.SetOutputDevice.AlternateDescription()),
	];

	public async Task<DynamicOptionsResult> GetDynamicOptionsAsync(DynamicOptionsContext context, CancellationToken cancellationToken)
	{
		try
		{
			var filter = context.Filter?.Trim() ?? string.Empty;
			var outputs = await api.GetAudioOutputsAsync(cancellationToken).ConfigureAwait(false);
			return new DynamicOptionsResult
			{
				Options = [.. outputs.Names
					.Where(name => name.Contains(filter, StringComparison.OrdinalIgnoreCase))
					.Select(name => new ActionParameterOption { Value = name, Label = LocalizedText.FromLiteral(name) })],
				AllowsCustomValue = true,
			};
		}
		catch (EclecticException ex)
		{
			return new DynamicOptionsResult { Options = [], AllowsCustomValue = true, Error = LocalizedText.FromLiteral(ex.Message) };
		}
	}

	public IActionExecutor CreateExecutor() => new Executor(api);

	private sealed class Executor(EclecticApi api) : IActionExecutor
	{
		public async Task<ActionResult> ExecuteAsync(ActionExecutionContext context)
		{
			var device = ActionParameters.GetString(context.Parameters, DeviceParameter);
			var alternate = ActionParameters.GetString(context.Parameters, AlternateParameter);
			if (device.Length == 0)
			{
				return ActionResult.Failed("no-device", Strings.Actions.SetOutputDevice.NoDevice());
			}

			try
			{
				var current = (await api.GetAudioOutputsAsync(context.CancellationToken).ConfigureAwait(false)).Current;
				var target = alternate.Length > 0 && current == device ? alternate : device;

				// Setting the device reopens the audio, so a device already in use is left alone.
				if (target != current)
				{
					await api.SetAudioOutputAsync(target, context.CancellationToken).ConfigureAwait(false);
				}

				return ActionResult.Success();
			}
			catch (EclecticException ex)
			{
				return ActionResult.Failed("eclectic", LocalizedText.FromLiteral(ex.Message));
			}
		}
	}
}
