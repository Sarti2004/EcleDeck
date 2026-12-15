using EcleDeck.Decks;
using MacroDeck.Localization;
using MacroDeck.Sdk;
using MacroDeck.Sdk.Actions;

namespace EcleDeck.Actions;

internal sealed class ShowTracksAction(DeckController deck) : IActionDefinition
{
	public string Id => "show-tracks";

	public LocalizedText Name => Strings.Actions.ShowTracks.Name();

	public LocalizedText Description => Strings.Actions.ShowTracks.Description();

	public MacroDeckPlatform Platforms => MacroDeckPlatform.Windows | MacroDeckPlatform.MacOs;

	public IReadOnlyList<ActionParameter> Parameters => [];

	public IActionExecutor CreateExecutor() => new Executor(deck);

	private sealed class Executor(DeckController deck) : IActionExecutor
	{
		public async Task<ActionResult> ExecuteAsync(ActionExecutionContext context) =>
			await deck.OpenAsync(DeckView.Tracks, context.OriginClientId).ConfigureAwait(false)
				? ActionResult.Success()
				: ActionResult.Failed("unavailable", Strings.Actions.ShowTracks.Unavailable());
	}
}
