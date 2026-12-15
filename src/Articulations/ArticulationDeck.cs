using EcleDeck.Decks;
using EcleDeck.Eclectic;
using MacroDeck.Sdk.Profiles;
using Serilog;

namespace EcleDeck.Articulations;

internal sealed class ArticulationDeck : IDisposable
{
	private readonly EclecticApi _api;
	private readonly EclecticState _state;
	private readonly Func<ArticulationsProfileLabels> _labels;
	private readonly ILogger _logger;
	private readonly Lock _sync = new();

	private volatile ArticulationsProfile? _profile;
	private volatile string _page = ArticulationsProfile.RootPageId;

	private (int Track, int Index, DateTime Until)? _held;

	private static readonly TimeSpan HoldWait = TimeSpan.FromSeconds(2);

	public ArticulationDeck(EclecticApi api, EclecticState state, Func<ArticulationsProfileLabels> labels, ILogger logger)
	{
		_api = api;
		_state = state;
		_labels = labels;
		_logger = logger.ForContext<ArticulationDeck>();
		_state.Changed += OnStateChanged;
	}

	public event Action<bool>? Changed;

	public IReadOnlyList<VirtualProfileDescriptor> Profiles => _profile is { } profile ? [profile.Describe(_page)] : [];

	public void Dispose() => _state.Changed -= OnStateChanged;

	public async Task<DeckRequest> PressAsync(string widgetId, WidgetInteraction interaction)
	{
		if (!DeckPress.IsPress(interaction) || _profile is not { } profile || profile.Tap(_page, widgetId) is not { } tap)
		{
			return DeckRequest.None;
		}

		if (tap.Select is { } name && profile.Source.Track is { } track)
		{
			var held = Hold(track.Handle, tap.Index);
			try
			{
				await _api.SetPlaybackArticulationAsync(track.Handle, name).ConfigureAwait(false);
			}
			catch (EclecticException ex)
			{
				_logger.Warning("Articulation {Name} not set on track {Handle}: {Message}", name, track.Handle, ex.Message);
				Release(held);
			}
		}
		else if (tap.Open is { } page)
		{
			_page = page;
			Changed?.Invoke(true);
		}

		return tap.Tracks ? DeckRequest.ShowTracks : tap.Exit ? DeckRequest.Exit : DeckRequest.None;
	}

	public void Reset() => _page = ArticulationsProfile.RootPageId;

	private (int Track, int Index, DateTime Until) Hold(int track, int index)
	{
		var held = (track, index, DateTime.UtcNow + HoldWait);
		lock (_sync)
		{
			_held = held;
		}

		Update(_state.Snapshot, immediate: true);
		_ = Task.Delay(HoldWait).ContinueWith(_ => Release(held), TaskScheduler.Default);
		return held;
	}

	private void Release((int Track, int Index, DateTime Until) held)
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

	private EclecticArticulations? Shown(EclecticArticulations? reported)
	{
		if (_held is not { } held)
		{
			return reported;
		}

		if (reported?.TrackHandle != held.Track || reported.ActiveIndex == held.Index || DateTime.UtcNow >= held.Until)
		{
			_held = null;
			return reported;
		}

		return reported with { ActiveIndex = held.Index };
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
				var track = snapshot.Selection;
				var color = track is null ? null : snapshot.Tracks.FirstOrDefault(listed => listed.Handle == track.Handle)?.Color;
				var articulations = Shown(snapshot.Articulations?.TrackHandle == track?.Handle ? snapshot.Articulations : null);
				var source = new ArticulationsSource(track, color, articulations);
				var labels = _labels();
				if (_profile is { } current && current.Source == source && current.Labels == labels)
				{
					return;
				}

				if (_profile?.Source.Track?.Handle != track?.Handle)
				{
					_page = ArticulationsProfile.RootPageId;
				}

				_profile = ArticulationsProfile.Build(source, labels);
				if (!_profile.HasPage(_page))
				{
					_page = ArticulationsProfile.RootPageId;
				}
			}
		}

		Changed?.Invoke(immediate);
	}
}
