using EcleDeck.Eclectic;
using EcleDeck.Projects;
using MacroDeck.Localization;
using MacroDeck.Sdk;
using MacroDeck.Sdk.Actions;

namespace EcleDeck.Actions;

internal sealed class OpenLastProjectAction(LastProject lastProject) : IActionDefinition
{
	public string Id => "open-last-project";

	public LocalizedText Name => Strings.Actions.OpenLastProject.Name();

	public LocalizedText Description => Strings.Actions.OpenLastProject.Description();

	public MacroDeckPlatform Platforms => MacroDeckPlatform.Windows | MacroDeckPlatform.MacOs;

	public IReadOnlyList<ActionParameter> Parameters => [];

	public IActionExecutor CreateExecutor() => new Executor(lastProject);

	private sealed class Executor(LastProject lastProject) : IActionExecutor
	{
		public Task<ActionResult> ExecuteAsync(ActionExecutionContext context)
		{
			try
			{
				lastProject.Open();
				return Task.FromResult(ActionResult.Success());
			}
			catch (EclecticException ex)
			{
				return Task.FromResult(ActionResult.Failed("eclectic", LocalizedText.FromLiteral(ex.Message)));
			}
		}
	}
}
