using Serilog;

namespace EcleDeck.Eclectic;

internal sealed record EclecticSnapshot(
	bool Connected,
	EclecticSelection? Selection,
	EclecticTransport Transport,
	IReadOnlyList<EclecticTrack> Tracks,
	EclecticArticulations? Articulations,
	string? ProjectPath)
{
	public static EclecticSnapshot Disconnected { get; } = new(false, null, new EclecticTransport(false, false, false), [], null, null);
}

internal sealed class EclecticState : IDisposable
{
	[Flags]
	private enum Parts
	{
		None = 0,
		Selection = 1,
		Transport = 2,
		Tracks = 4,
		Articulations = 8,
		Project = 16,
		All = Selection | Transport | Tracks | Articulations | Project,
	}

	private readonly EclecticApi _api;
	private readonly EclecticEvents _events;
	private readonly ILogger _logger;
	private readonly Lock _lock = new();

	private EclecticSnapshot _snapshot = EclecticSnapshot.Disconnected;
	private volatile bool _connected;
	private int _pending;
	private int _refreshing;

	public EclecticState(EclecticApi api, EclecticEvents events, ILogger logger)
	{
		_api = api;
		_logger = logger.ForContext<EclecticState>();
		_events = events;
		_events.Connected += OnConnected;
		_events.Disconnected += OnDisconnected;
		_events.Received += OnReceived;
	}

	public event Action<EclecticSnapshot>? Changed;

	public EclecticSnapshot Snapshot
	{
		get
		{
			lock (_lock)
			{
				return _snapshot;
			}
		}
	}

	public void Start() => _events.Start();

	public async Task WaitForSelectionAsync(int handle, TimeSpan wait)
	{
		bool Shows(EclecticSnapshot snapshot) => snapshot.Selection?.Handle == handle && snapshot.Articulations?.TrackHandle == handle;

		var shown = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		void OnChanged(EclecticSnapshot snapshot)
		{
			if (Shows(snapshot))
			{
				shown.TrySetResult();
			}
		}

		Changed += OnChanged;
		try
		{
			if (!Shows(Snapshot))
			{
				await shown.Task.WaitAsync(wait).ConfigureAwait(false);
			}
		}
		catch (TimeoutException)
		{
		}
		finally
		{
			Changed -= OnChanged;
		}
	}

	public void Dispose()
	{
		_events.Connected -= OnConnected;
		_events.Disconnected -= OnDisconnected;
		_events.Received -= OnReceived;
	}

	private void OnConnected()
	{
		_connected = true;
		Queue(Parts.All);
	}

	private void OnDisconnected()
	{
		_connected = false;
		Publish(EclecticSnapshot.Disconnected);
	}

	private void OnReceived(EclecticEvent received)
	{
		var name = received.Name;
		var parts = name switch
		{
			// some mess, as it doesn't report transport changes, migth be improved later
			"transportBeatChanged" => Snapshot.Transport.IsPlaying ? Parts.None : Parts.Transport,
			"selectedTracksChanged" => Parts.Selection,
			"projectSaved" => Parts.Project,
			"activeArticulationChanged" or "pluginArticulationsChanged" or "articulationMapApplied"
				or "trackInstrumentLoaded" or "trackInstrumentReplaced" or "trackInstrumentUnloaded" =>
				AboutSelection(received) ? Parts.Articulations : Parts.None,
			_ when name.StartsWith("transport", StringComparison.Ordinal) => Parts.Transport,
			_ when name.StartsWith("track", StringComparison.Ordinal) => Parts.Tracks | Parts.Selection,
			_ => Parts.All,
		};

		if (parts != Parts.None)
		{
			Queue(parts);
		}
	}

	private bool AboutSelection(EclecticEvent received) =>
		received.TrackHandle is not { } handle || handle == Snapshot.Selection?.Handle || Volatile.Read(ref _refreshing) != 0;

	private void Queue(Parts parts)
	{
		Interlocked.Or(ref _pending, (int)parts);
		if (Interlocked.Exchange(ref _refreshing, 1) == 0)
		{
			_ = Task.Run(DrainAsync);
		}
	}

	private async Task DrainAsync()
	{
		while (true)
		{
			var parts = (Parts)Interlocked.Exchange(ref _pending, 0);
			if (parts != Parts.None)
			{
				await RefreshAsync(parts).ConfigureAwait(false);
				continue;
			}

			Volatile.Write(ref _refreshing, 0);
			if (Volatile.Read(ref _pending) == 0 || Interlocked.Exchange(ref _refreshing, 1) != 0)
			{
				return;
			}
		}
	}

	private async Task RefreshAsync(Parts parts)
	{
		if (!_connected)
		{
			return;
		}

		var current = Snapshot;
		var next = current with { Connected = true };
		try
		{
			if (parts.HasFlag(Parts.Selection))
			{
				next = next with { Selection = await _api.GetSelectedTrackAsync().ConfigureAwait(false) };
			}

			if (parts.HasFlag(Parts.Transport))
			{
				next = next with { Transport = await _api.GetTransportAsync().ConfigureAwait(false) };
			}

			if (parts.HasFlag(Parts.Tracks))
			{
				var tracks = await _api.GetTracksAsync().ConfigureAwait(false);
				next = next with { Tracks = tracks.SequenceEqual(current.Tracks) ? current.Tracks : tracks };
			}

			if (parts.HasFlag(Parts.Articulations) || next.Selection?.Handle != next.Articulations?.TrackHandle)
			{
				next = next with { Articulations = await ReadArticulationsAsync(next.Selection, current.Articulations).ConfigureAwait(false) };
			}

			if (parts.HasFlag(Parts.Project))
			{
				next = next with { ProjectPath = await _api.GetProjectPathAsync().ConfigureAwait(false) };
			}
		}
		catch (EclecticException ex)
		{
			_logger.Debug(ex, "Failed to read Eclectic state.");
			return;
		}

		if (_connected)
		{
			Publish(next);
		}
	}

	private async Task<EclecticArticulations?> ReadArticulationsAsync(EclecticSelection? selection, EclecticArticulations? current)
	{
		if (selection is null)
		{
			return null;
		}

		var read = await _api.GetArticulationsAsync(selection.Handle).ConfigureAwait(false);
		return current is not null && current.TrackHandle == read.TrackHandle && current.Names.SequenceEqual(read.Names)
			? read with { Names = current.Names }
			: read;
	}

	private void Publish(EclecticSnapshot next)
	{
		lock (_lock)
		{
			if (next == _snapshot)
			{
				return;
			}

			_snapshot = next;
		}

		try
		{
			Changed?.Invoke(next);
		}
		catch (Exception ex)
		{
			_logger.Error(ex, "Failed to apply eclectic state.");
		}
	}
}
