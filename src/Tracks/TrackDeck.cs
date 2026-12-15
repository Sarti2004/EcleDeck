using EcleDeck.Decks;
using EcleDeck.Eclectic;
using MacroDeck.Sdk.Profiles;
using Serilog;

namespace EcleDeck.Tracks;

internal sealed class TrackDeck : IDisposable
{
	private static readonly TimeSpan SelectionWait = TimeSpan.FromSeconds(1);

	private static readonly TimeSpan HoldWait = TimeSpan.FromSeconds(3);

	private readonly EclecticApi _api;
	private readonly EclecticState _state;
	private readonly Func<TracksProfileLabels> _labels;
	private readonly Func<bool> _showFolders;
	private readonly ILogger _logger;
	private readonly Lock _sync = new();

	private volatile TracksProfile? _profile;
	private volatile string _page = TracksProfile.RootPageId;

	private (int Handle, DateTime Until)? _held;

	public TrackDeck(EclecticApi api, EclecticState state, Func<TracksProfileLabels> labels, Func<bool> showFolders, ILogger logger)
	{
		_api = api;
		_state = state;
		_labels = labels;
		_showFolders = showFolders;
		_logger = logger.ForContext<TrackDeck>();
		_state.Changed += OnStateChanged;
	}

	// Yes, you already saw this before, but it needs to be here (different deck).
	public event Action<bool>? Changed;

	public IReadOnlyList<VirtualProfileDescriptor> Profiles => _profile is { } profile ? [profile.Describe(_page)] : [];

	public void Dispose() => _state.Changed -= OnStateChanged;

	// A tap selects a track; a long press also opens its articulations. Other buttons take either.
	public async Task<DeckRequest> PressAsync(string widgetId, WidgetInteraction interaction)
	{
		if (!DeckPress.IsPress(interaction) || _profile?.Tap(_page, widgetId) is not { } tap)
		{
			return DeckRequest.None;
		}

		if (tap.Select is { } handle)
		{
			var held = Hold(handle);
			try
			{
				await _api.SelectTrackAsync(handle).ConfigureAwait(false);
			}
			catch (EclecticException ex)
			{
				_logger.Warning("Track {Handle} not selected: {Message}", handle, ex.Message);
				Release(held);
				return DeckRequest.None;
			}

			if (!DeckPress.IsLong(interaction))
			{
				return DeckRequest.None;
			}

			await _state.WaitForSelectionAsync(handle, SelectionWait).ConfigureAwait(false);
			return DeckRequest.ShowArticulations;
		}

		if (tap.Open is { } page)
		{
			_page = page;
			Changed?.Invoke(true);
			return DeckRequest.None;
		}

		return tap.Articulations ? DeckRequest.ShowArticulations : tap.Exit ? DeckRequest.Exit : DeckRequest.None;
	}

	// Turns to the page with the track's button, when it has one.
	public void ShowTrack(int? handle)
	{
		if (handle is { } track && _profile?.PageOf(track) is { } page)
		{
			_page = page;
		}
	}

	public void Reset() => _page = TracksProfile.RootPageId;

	// Builds the pages again, for when the settings changed.
	public void Refresh() => OnStateChanged(_state.Snapshot);

	private (int Handle, DateTime Until) Hold(int handle)
	{
		var held = (handle, DateTime.UtcNow + HoldWait);
		lock (_sync)
		{
			_held = held;
		}

		Update(_state.Snapshot, immediate: true);
		_ = Task.Delay(HoldWait).ContinueWith(_ => Release(held), TaskScheduler.Default);
		return held;
	}

	private void Release((int Handle, DateTime Until) held)
	{
		lock (_sync)
		{
			if (_held != held)
			{
				return;
			}

			_held = null;
		}

		Update(_state.Snapshot, immediate: true);
	}

	private EclecticSelection? ShownSelection(EclecticSnapshot snapshot)
	{
		if (_held is not { } held)
		{
			return snapshot.Selection;
		}

		if (snapshot.Selection?.Handle == held.Handle || DateTime.UtcNow >= held.Until)
		{
			_held = null;
			return snapshot.Selection;
		}

		var name = snapshot.Tracks.FirstOrDefault(track => track.Handle == held.Handle)?.Name ?? string.Empty;
		return new EclecticSelection(held.Handle, name);
	}

	private void OnStateChanged(EclecticSnapshot snapshot) => Update(snapshot, immediate: false);

	private void Update(EclecticSnapshot snapshot, bool immediate)
	{
		lock (_sync)
		{
			if (!snapshot.Connected)
			{
				if (_profile is null)
				{
					return;
				}

				_profile = null;
			}
			else
			{
				var labels = _labels();
				var showFolders = _showFolders();
				var selection = ShownSelection(snapshot);
				if (_profile is { } current
					&& ReferenceEquals(current.Tracks, snapshot.Tracks)
					&& current.Selection == selection
					&& current.ShowFolders == showFolders
					&& current.Labels == labels)
				{
					return;
				}

				_profile = TracksProfile.Build(snapshot.Tracks, selection, showFolders, labels);
				if (!_profile.HasPage(_page))
				{
					_page = TracksProfile.RootPageId;
				}
			}
		}

		Changed?.Invoke(immediate);
	}
}
