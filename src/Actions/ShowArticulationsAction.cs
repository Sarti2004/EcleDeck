using EcleDeck.Decks;
using MacroDeck.Localization;
using MacroDeck.Sdk;
using MacroDeck.Sdk.Actions;

namespace EcleDeck.Actions;

internal sealed class ShowArticulationsAction(DeckController deck) : IActionDefinition
{
	public string Id => "show-articulations";

	public LocalizedText Name => Strings.Actions.ShowArticulations.Name();

	public LocalizedText Description => Strings.Actions.ShowArticulations.Description();

	public MacroDeckPlatform Platforms => MacroDeckPlatform.Windows | MacroDeckPlatform.MacOs;

	public IReadOnlyList<ActionParameter> Parameters => [];

	public IActionExecutor CreateExecutor() => new Executor(deck);

	private sealed class Executor(DeckController deck) : IActionExecutor
	{
		public async Task<ActionResult> ExecuteAsync(ActionExecutionContext context) =>
			await deck.OpenAsync(DeckView.Articulations, context.OriginClientId).ConfigureAwait(false)
				? ActionResult.Success()
				: ActionResult.Failed("unavailable", Strings.Actions.ShowArticulations.Unavailable());
	}
}
