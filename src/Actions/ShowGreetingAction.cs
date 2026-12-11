using MacroDeck.Localization;
using MacroDeck.Sdk;
using MacroDeck.Sdk.Actions;
using MacroDeck.Sdk.Notifications;

namespace MyPlugin.Actions;

/// <summary>An example action: shows the configured greeting as a notification, a number of times.</summary>
internal sealed class ShowGreetingAction(Func<PluginSettings> settings, Func<INotificationService?> notifications, Action executed) :
	IActionDefinition
{
	private const string RepeatParameter = "repeat";

	internal Func<PluginSettings> Settings { get; } = settings;

	internal Func<INotificationService?> Notifications { get; } = notifications;

	internal Action Executed { get; } = executed;

	public string Id => "show-greeting";

	public LocalizedText Name => Strings.Actions.ShowGreeting.Name();

	public LocalizedText Description => Strings.Actions.ShowGreeting.Description();

	public IReadOnlyList<ActionParameter> Parameters { get; } =
	[
		ActionParameter.Number(
			RepeatParameter,
			label: Strings.Actions.ShowGreeting.Repeat(),
			min: 1,
			max: 5,
			step: 1,
			defaultValue: 1),
	];

	public MacroDeckPlatform Platforms => MacroDeckPlatform.Windows | MacroDeckPlatform.MacOs;

	public IActionExecutor CreateExecutor() => new Executor(this);

	private sealed class Executor(ShowGreetingAction action) : IActionExecutor
	{
		public async Task<ActionResult> ExecuteAsync(ActionExecutionContext context)
		{
			var repeat = ActionParameters.ReadNumber(context.Parameters, RepeatParameter, 1, 5, 1);
			var greeting = action.Settings().Greeting;
			for (var i = 0; i < repeat; i++)
			{
				await NotifyAsync(LocalizedText.FromLiteral(greeting), context.CancellationToken).ConfigureAwait(false);
			}

			action.Executed();
			return ActionResult.Success();
		}

		// Toasts are best effort.
		private async Task NotifyAsync(LocalizedText title, CancellationToken cancellationToken)
		{
			if (action.Notifications() is not { } service)
			{
				return;
			}

			try
			{
				await service.ShowAsync(new NotificationOptions { Title = title, Severity = NotificationSeverity.Info }, cancellationToken).ConfigureAwait(false);
			}
			catch (NotificationException)
			{
			}
		}
	}
}
