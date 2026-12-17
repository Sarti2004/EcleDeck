using EcleDeck.Decks;
using EcleDeck.Eclectic;
using EcleDeck.Projects;
using MacroDeck.Localization;
using MacroDeck.Sdk.Ui;
using MacroDeck.Sdk.Widgets;
using MacroDeck.Ui.Dsl;
using MacroDeck.Ui.Model.Events;
using MacroDeck.Ui.Model.Nodes;
using MacroDeck.Ui.Model.Patches;
using MacroDeck.Ui.Model.Surfaces;
using MacroDeck.Ui.Runtime;
using MacroDeck.Ui.Widgets;
using Serilog;

namespace EcleDeck.Transport;

internal sealed class TransportWidget : IDisposable
{
	public const string TypeId = "transport";

	private const string StartCommand = "Playhead: Move to Project Start";
	private const string StopCommand = "Stop";
	private const string PlayCommand = "Play";
	private const string RecordCommand = "Record";
	private const string LoopCommand = "Toggle: Loop";

	private readonly EclecticApi _api;
	private readonly EclecticState _state;
	private readonly LastProject _lastProject;
	private readonly DeckController _deck;
	private readonly ILogger _logger;
	private readonly Lock _lock = new();
	private readonly UiState<TransportView> _view;

	public TransportWidget(EclecticApi api, EclecticState state, LastProject lastProject, DeckController deck, ILogger logger)
	{
		_api = api;
		_state = state;
		_lastProject = lastProject;
		_deck = deck;
		_logger = logger.ForContext<TransportWidget>();
		_view = new UiState<TransportView>(Read());
		_state.Changed += OnStateChanged;
		_lastProject.Changed += Refresh;
	}

	public static WidgetTypeDescriptor Descriptor { get; } =
		new(TypeId, Strings.Transport.Name(), Strings.Transport.Description());

	public void Dispose()
	{
		_state.Changed -= OnStateChanged;
		_lastProject.Changed -= Refresh;
	}

	public IUiSession Open(UiSurface surface) => new Session(this, surface);

	private TransportView Read()
	{
		var snapshot = _state.Snapshot;
		if (!snapshot.Connected)
		{
			return TransportView.Disconnected with { LastProject = _lastProject.Name, Opening = _lastProject.Opening };
		}

		var track = snapshot.Selection;
		var color = track is null ? null : snapshot.Tracks.FirstOrDefault(listed => listed.Handle == track.Handle)?.Color;
		var articulations = snapshot.Articulations?.TrackHandle == track?.Handle ? snapshot.Articulations : null;
		return new TransportView(
			true,
			snapshot.Transport.IsPlaying,
			snapshot.Transport.IsRecording,
			snapshot.Transport.CycleEnabled,
			track?.Name,
			color is { } rgb ? DeckLayout.Hex(rgb) : null,
			articulations?.Active);
	}

	private void OnStateChanged(EclecticSnapshot snapshot) => Refresh();

	private void Refresh()
	{
		lock (_lock)
		{
			var next = Read();
			if (next != _view.Peek())
			{
				_view.Value = next;
			}
		}
	}

	private async Task PressAsync(TransportButton button, IUiEventOrigin? origin)
	{
		try
		{
			switch (button)
			{
				case TransportButton.Tracks:
					await _deck.OpenAsync(DeckView.Tracks, origin?.ClientId).ConfigureAwait(false);
					break;
				case TransportButton.Articulations:
					await _deck.OpenAsync(DeckView.Articulations, origin?.ClientId).ConfigureAwait(false);
					break;
				case TransportButton.OpenLastProject:
					_lastProject.Open();
					break;
				default:
					await _api.RunCommandAsync(Command(button)).ConfigureAwait(false);
					break;
			}
		}
		catch (EclecticException ex)
		{
			_logger.Warning("Transport {Button} failed: {Message}", button, ex.Message);
			if (origin is not null)
			{
				await origin.ReportFailureAsync(LocalizedText.FromLiteral(ex.Message)).ConfigureAwait(false);
			}
		}
	}

	private static string Command(TransportButton button) => button switch
	{
		TransportButton.Start => StartCommand,
		TransportButton.Stop => StopCommand,
		TransportButton.Play => PlayCommand,
		TransportButton.Record => RecordCommand,
		TransportButton.Loop => LoopCommand,
		_ => throw new ArgumentOutOfRangeException(nameof(button), button, null),
	};

	private sealed class Session : IUiSession
	{
		private readonly TransportWidget _widget;
		private readonly UiView _view;
		private IUiEventOrigin? _origin;

		public Session(TransportWidget widget, UiSurface surface)
		{
			_widget = widget;
			_view = new UiView(surface, TransportWidgetView.Build(widget._view, Press, UiWidgetSafeArea.For(surface)));
			_view.Changed += (_, _) => Changed?.Invoke(this, EventArgs.Empty);
			_view.HandlerFaulted += (_, fault) => Faulted?.Invoke(this, new UiSessionFaultedEventArgs(fault.Exception.Message, fault.Exception));
		}

		public event EventHandler? Changed;

		public event EventHandler<UiSessionFaultedEventArgs>? Faulted;

		public UiTree BuildTree() => _view.Tree;

		public IReadOnlyList<UiPatch> DrainPatches() => _view.DrainPatches();

		public void Dispatch(UiEvent uiEvent) => _view.Dispatch(uiEvent);

		public void Dispatch(UiEvent uiEvent, IUiEventOrigin origin)
		{
			_origin = origin;
			try
			{
				_view.Dispatch(uiEvent);
			}
			finally
			{
				_origin = null;
			}
		}

		public ValueTask DisposeAsync()
		{
			_view.Dispose();
			return ValueTask.CompletedTask;
		}

		private void Press(TransportButton button)
		{
			var origin = _origin;
			_ = Task.Run(() => _widget.PressAsync(button, origin));
		}
	}
}
