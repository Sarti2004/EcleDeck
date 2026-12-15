using EcleDeck.Articulations;
using EcleDeck.Eclectic;
using EcleDeck.Tracks;
using MacroDeck.Sdk.Profiles;

namespace EcleDeck.Decks;

internal enum DeckView
{
	Tracks,
	Articulations,
}

internal enum DeckRequest
{
	None,
	Exit,
	ShowTracks,
	ShowArticulations,
}

internal static class DeckPress
{
	private const string ShortPress = "onShortPress";
	private const string LongPress = "onLongPress";

	public static bool IsPress(WidgetInteraction interaction) => interaction.TriggerType is ShortPress or LongPress;

	public static bool IsLong(WidgetInteraction interaction) => interaction.TriggerType == LongPress;
}

internal sealed class DeckController : IDisposable
{
	private readonly EclecticState _state;
	private readonly TrackDeck _tracks;
	private readonly ArticulationDeck _articulations;
	private readonly DeckSwitcher _switcher;

	private volatile DeckView _view = DeckView.Tracks;

	public DeckController(EclecticState state, TrackDeck tracks, ArticulationDeck articulations, DeckSwitcher switcher)
	{
		_state = state;
		_tracks = tracks;
		_articulations = articulations;
		_switcher = switcher;
		_tracks.Changed += OnTracksChanged;
		_articulations.Changed += OnArticulationsChanged;
	}

	public event Action<bool>? Changed;

	public IReadOnlyList<VirtualProfileDescriptor> Profiles => _view == DeckView.Tracks ? _tracks.Profiles : _articulations.Profiles;

	public void Dispose()
	{
		_tracks.Changed -= OnTracksChanged;
		_articulations.Changed -= OnArticulationsChanged;
	}

	public async Task PressAsync(string widgetId, WidgetInteraction interaction)
	{
		var request = _view == DeckView.Tracks
			? await _tracks.PressAsync(widgetId, interaction).ConfigureAwait(false)
			: await _articulations.PressAsync(widgetId, interaction).ConfigureAwait(false);

		switch (request)
		{
			case DeckRequest.ShowTracks:
				// Back from the articulations, the tracks open where the track is.
				_tracks.ShowTrack(_state.Snapshot.Selection?.Handle);
				Show(DeckView.Tracks);
				break;
			case DeckRequest.ShowArticulations:
				Show(DeckView.Articulations);
				break;
			case DeckRequest.Exit when await _switcher.LeaveAsync().ConfigureAwait(false):
				_tracks.Reset();
				_articulations.Reset();
				Show(DeckView.Tracks);
				break;
		}
	}

	public async Task<bool> OpenAsync(DeckView view, string? clientId)
	{
		if (_tracks.Profiles.Count == 0)
		{
			return false;
		}

		Show(view);
		return await _switcher.OpenAsync(clientId).ConfigureAwait(false);
	}

	private void Show(DeckView view)
	{
		if (view == DeckView.Articulations)
		{
			_articulations.Reset();
		}

		_view = view;
		Changed?.Invoke(true);
	}

	private void OnTracksChanged(bool pageTurned)
	{
		if (_view == DeckView.Tracks)
		{
			Changed?.Invoke(pageTurned);
		}
	}

	private void OnArticulationsChanged(bool pageTurned)
	{
		if (_view == DeckView.Articulations)
		{
			Changed?.Invoke(pageTurned);
		}
	}
}
