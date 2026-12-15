using EcleDeck.Eclectic;
using MacroDeck.Localization;
using MacroDeck.Sdk;
using MacroDeck.Sdk.Actions;

namespace EcleDeck.Actions;

internal sealed class RunCommandAction(EclecticApi api) : IDynamicOptionsActionDefinition
{
	public const string CommandParameter = "command";

	public string Id => "run-command";

	public LocalizedText Name => Strings.Actions.RunCommand.Name();

	public LocalizedText Description => Strings.Actions.RunCommand.Description();

	public MacroDeckPlatform Platforms => MacroDeckPlatform.Windows | MacroDeckPlatform.MacOs;

	public IReadOnlyList<ActionParameter> Parameters { get; } =
	[
		ActionParameter.Autocomplete(
			CommandParameter,
			label: Strings.Actions.RunCommand.Command(),
			description: Strings.Actions.RunCommand.CommandDescription(),
			placeholder: Strings.Actions.RunCommand.CommandPlaceholder(),
			required: true),
	];

	public async Task<DynamicOptionsResult> GetDynamicOptionsAsync(DynamicOptionsContext context, CancellationToken cancellationToken)
	{
		try
		{
			var names = await api.SearchCommandsAsync(context.Filter?.Trim() ?? string.Empty, cancellationToken).ConfigureAwait(false);
			return new DynamicOptionsResult
			{
				Options = [.. names.Select(name => new ActionParameterOption { Value = name, Label = LocalizedText.FromLiteral(name) })],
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
			var command = ActionParameters.GetString(context.Parameters, CommandParameter);
			if (command.Length == 0)
			{
				return ActionResult.Failed("no-command", Strings.Actions.RunCommand.NoCommand());
			}

			try
			{
				await api.RunCommandAsync(command, context.CancellationToken).ConfigureAwait(false);
				return ActionResult.Success();
			}
			catch (EclecticException ex)
			{
				return ActionResult.Failed("eclectic", LocalizedText.FromLiteral(ex.Message));
			}
		}
	}
}
