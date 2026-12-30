using System.Globalization;
using EcleDeck.Actions;
using EcleDeck.Articulations;
using EcleDeck.Decks;
using EcleDeck.Eclectic;
using EcleDeck.Projects;
using EcleDeck.Settings;
using EcleDeck.Tracks;
using EcleDeck.Transport;
using EcleDeck.Triggers;
using MacroDeck.Localization;
using MacroDeck.Plugin.Hosting.Integrations.HostApis;
using MacroDeck.Plugin.Protocol.Handshake;
using MacroDeck.Sdk;
using MacroDeck.Sdk.Actions;
using MacroDeck.Sdk.ConfigFlow;
using MacroDeck.Sdk.Events;
using MacroDeck.Sdk.Profiles;
using MacroDeck.Sdk.Ui;
using MacroDeck.Sdk.Variables;
using MacroDeck.Sdk.Widgets;
using MacroDeck.Ui.Model.Surfaces;
using MacroDeck.Ui.Widgets;
using Serilog;

namespace EcleDeck;

internal sealed class PluginIntegration :
	IPluginIntegration,
	IVariableProvider,
	IProfileProvider,
	IWidgetTypeProvider,
	IUiProvider,
	IConfigFlowProvider,
	IEventProvider,
	IDynamicEventOptionsProvider,
	IDisposable
{
	private const string ActiveTrackId = "active-track";
	private const string PlayingId = "playing";
	private const string RecordingId = "recording";
	private const string LoopId = "loop";
	private const string ActiveArticulationId = "active-articulation";

	private static readonly TimeSpan VariableFallbackRefresh = TimeSpan.FromSeconds(5);
	private static readonly TimeSpan ProfilesDebounce = TimeSpan.FromMilliseconds(250);

	private static readonly string[] VariableIds = [ActiveTrackId, PlayingId, RecordingId, LoopId, ActiveArticulationId];

	private static readonly IReadOnlyList<VariableDefinition> PluginVariables =
	[
		VariableDefinition.Eager("eclectic_active_track", VariableType.Text, refreshInterval: VariableFallbackRefresh) with { Id = ActiveTrackId },
		VariableDefinition.Eager("eclectic_playing", VariableType.Boolean, refreshInterval: VariableFallbackRefresh) with { Id = PlayingId },
		VariableDefinition.Eager("eclectic_recording", VariableType.Boolean, refreshInterval: VariableFallbackRefresh) with { Id = RecordingId },
		VariableDefinition.Eager("eclectic_loop", VariableType.Boolean, refreshInterval: VariableFallbackRefresh) with { Id = LoopId },
		VariableDefinition.Eager("eclectic_active_articulation", VariableType.Text, refreshInterval: VariableFallbackRefresh) with { Id = ActiveArticulationId },
	];

	private readonly EclecticState _state;
	private readonly DeckSwitcher _switcher;
	private readonly TrackDeck _tracks;
	private readonly ArticulationDeck _articulations;
	private readonly DeckController _deck;
	private readonly LastProject _lastProject;
	private readonly TransportWidget _transport;
	private readonly EclecticEventTrigger _trigger;
	private readonly IPluginCatalogNotifier _catalogNotifier;
	private readonly ILogger _logger;

	private volatile IIntegrationContext? _context;
	private volatile IVariableSink? _sink;
	private EclecticSnapshot _published = EclecticSnapshot.Disconnected;
	private int _profilesRefreshing;
	private volatile string? _transportType;
	private volatile PluginSettings _settings = PluginSettings.Default;

	public PluginIntegration(EclecticApi api, EclecticState state, EclecticEvents events, IPluginCatalogNotifier catalogNotifier, ILogger logger)
	{
		_state = state;
		_catalogNotifier = catalogNotifier;
		_logger = logger.ForContext<PluginIntegration>();
		_switcher = new DeckSwitcher(logger);
		_tracks = new TrackDeck(api, state, TrackLabels, () => _settings.ShowFolders, logger);
		_articulations = new ArticulationDeck(api, state, ArticulationLabels, logger);
		_deck = new DeckController(state, _tracks, _articulations, _switcher);
		_lastProject = new LastProject(state, logger);
		_transport = new TransportWidget(api, state, _lastProject, _deck, logger);
		_trigger = new EclecticEventTrigger(
			api,
			events,
			() => catalogNotifier.CatalogChanged(CapabilityKinds.Events, "provider", "Eclectic event list read"),
			logger);
		Actions = [new RunCommandAction(api), new ShowTracksAction(_deck), new ShowArticulationsAction(_deck), new OpenLastProjectAction(_lastProject), new SetOutputDeviceAction(api)];

		_state.Changed += OnStateChanged;
		_deck.Changed += RefreshProfiles;
	}

	public IReadOnlyList<IActionDefinition> Actions { get; }

	public IReadOnlyList<VariableDefinition> Variables => PluginVariables;

	public IReadOnlyList<VariableDefinition> DeclaredVariables => PluginVariables;

	public string ProviderName => "ECLECTIC";

	public bool SupportsCatalog => false;

	public string CatalogName => "ECLECTIC";

	public bool SupportsSearch => false;

	public bool SupportsPush => true;

	public bool AllowsMultipleConfigurations => false;

	public bool RequiresConfiguration => false;

	public IReadOnlyList<UiSurfaceDeclaration> Surfaces { get; } =
	[
		new UiSurfaceDeclaration { Kind = UiSurfaceKinds.Widget, SessionMode = UiSessionModes.Shared },
		new UiSurfaceDeclaration { Kind = UiSurfaceKinds.Preview, SessionMode = UiSessionModes.Shared },
	];

	public async Task InitializeAsync(IIntegrationContext context)
	{
		_context = context;
		_settings = await ReadSettingsAsync(context).ConfigureAwait(false);
		await _lastProject.LoadAsync(context.Storage).ConfigureAwait(false);
		_tracks.Refresh();
		_switcher.Attach(context.Deck);
		_trigger.Attach(context.Events);
		_state.Start();
	}

	public IConfigFlow CreateConfigFlow() => new SettingsConfigFlow(_settings);

	public async Task InitializeAsync(IWidgetTypeProviderContext context, CancellationToken cancellationToken = default)
	{
		var registration = await context.RegisterWidgetTypeAsync(TransportWidget.Descriptor, cancellationToken).ConfigureAwait(false);
		_transportType = registration.WidgetTypeId;
	}

	public IReadOnlyList<WidgetTypeDescriptor> GetWidgetTypes() => [TransportWidget.Descriptor];

	public Task<IUiSession?> CreateSessionAsync(UiSessionRequest request, CancellationToken cancellationToken) =>
		Task.FromResult(_transportType is { } type && UiWidgetSurface.IsFor(request.Surface, type) ? _transport.Open(request.Surface) : null);

	public Task ShutdownAsync()
	{
		_switcher.Detach();
		_trigger.Detach();
		_context = null;
		_sink = null;
		return Task.CompletedTask;
	}

	public void Dispose()
	{
		_state.Changed -= OnStateChanged;
		_deck.Changed -= RefreshProfiles;
		_switcher.Detach();
		_transport.Dispose();
		_trigger.Dispose();
		_lastProject.Dispose();
		_deck.Dispose();
		_tracks.Dispose();
		_articulations.Dispose();
	}

	public IReadOnlyList<EventDefinition> EventDefinitions => _trigger.Definitions;

	public Task<DynamicOptionsResult> GetEventOptionsAsync(EventOptionsContext context, CancellationToken cancellationToken) =>
		_trigger.GetOptionsAsync(context, cancellationToken);

	public IReadOnlyList<VirtualProfileDescriptor> GetProfiles() => _deck.Profiles;

	public Task HandleWidgetInteractionAsync(string profileId, string folderId, string widgetId, WidgetInteraction interaction) =>
		_deck.PressAsync(widgetId, interaction);

	public ValueTask<VariableCatalogPage> DiscoverAsync(VariableCatalogQuery query, CancellationToken cancellationToken = default) =>
		ValueTask.FromResult(VariableCatalogPage.Empty);

	public ValueTask<VariableDefinition?> ResolveAsync(string localId, CancellationToken cancellationToken = default) =>
		ValueTask.FromResult(PluginVariables.FirstOrDefault(variable => variable.Id == localId));

	public ValueTask<IReadOnlyList<VariableValue>> SubscribeAsync(IReadOnlyCollection<string> localIds, CancellationToken cancellationToken = default) =>
		ValueTask.FromResult<IReadOnlyList<VariableValue>>([.. localIds.Select(id => VariableValue.Of(id, Read(_state.Snapshot, id)))]);

	public Task OnAttachedAsync(IVariableSink sink, CancellationToken cancellationToken = default)
	{
		_sink = sink;
		return Task.CompletedTask;
	}

	public ValueTask<VariableReading> ReadAsync(string localId, CancellationToken cancellationToken = default) =>
		ValueTask.FromResult(Read(_state.Snapshot, localId));

	public ValueTask<VariableWriteResult> SetValueAsync(string localId, object? value, CancellationToken cancellationToken = default) =>
		ValueTask.FromResult(VariableWriteResult.NotWritable());

	private static VariableReading Read(EclecticSnapshot snapshot, string localId)
	{
		if (!snapshot.Connected)
		{
			return VariableReading.Unavailable;
		}

		return localId switch
		{
			ActiveTrackId => VariableReading.Of(snapshot.Selection?.Name ?? string.Empty),
			PlayingId => VariableReading.Of(snapshot.Transport.IsPlaying),
			RecordingId => VariableReading.Of(snapshot.Transport.IsRecording),
			LoopId => VariableReading.Of(snapshot.Transport.CycleEnabled),
			ActiveArticulationId => VariableReading.Of(snapshot.Articulations?.Active ?? string.Empty),
			_ => VariableReading.Unavailable,
		};
	}

	private void OnStateChanged(EclecticSnapshot snapshot)
	{
		var previous = Interlocked.Exchange(ref _published, snapshot);
		var changed = VariableIds.Where(id => !Equals(Read(previous, id), Read(snapshot, id))).ToList();

		if (changed.Count > 0)
		{
			_ = PublishAsync(snapshot, changed);
		}
	}

	private async Task PublishAsync(EclecticSnapshot snapshot, IReadOnlyList<string> ids)
	{
		try
		{
			if (_sink is { } sink)
			{
				await sink.PublishAsync([.. ids.Select(id => VariableValue.Of(id, Read(snapshot, id)))]).ConfigureAwait(false);
			}
			else if (_context is { } context)
			{
				await context.Variables.RequestDefinitionRefreshAsync(ids).ConfigureAwait(false);
			}
		}
		catch (Exception ex) when (ex is not OperationCanceledException)
		{
			_logger.Debug(ex, "Failed to publish variables.");
		}
	}

	// Page turns and presses redraw at once; changes reported by Eclectic come in bursts and are debounced.
	private void RefreshProfiles(bool immediate)
	{
		if (immediate)
		{
			_catalogNotifier.CatalogChanged("virtual-profiles", "provider", "Page turned");
			return;
		}

		if (Interlocked.Exchange(ref _profilesRefreshing, 1) != 0)
		{
			return;
		}

		_ = Task.Run(async () =>
		{
			await Task.Delay(ProfilesDebounce).ConfigureAwait(false);
			Volatile.Write(ref _profilesRefreshing, 0);
			_catalogNotifier.CatalogChanged("virtual-profiles", "provider", "Tracks or articulations changed");
		});
	}

	private async Task<PluginSettings> ReadSettingsAsync(IIntegrationContext context)
	{
		try
		{
			var entries = await context.Config.GetEntriesAsync().ConfigureAwait(false);
			var entry = entries.FirstOrDefault(entry => entry.Title == PluginSettings.Keys.EntryTitle) ?? (entries.Count > 0 ? entries[0] : null);
			if (entry is null)
			{
				return PluginSettings.Default;
			}

			var values = new Dictionary<string, string?>(StringComparer.Ordinal);
			foreach (var key in PluginSettings.Keys.All)
			{
				values[key] = await context.Config.GetStringAsync(entry.Id, key).ConfigureAwait(false);
			}

			return PluginSettings.FromStrings(values.GetValueOrDefault);
		}
		catch (Exception ex) when (ex is not OperationCanceledException)
		{
			_logger.Warning(ex, "The settings can't be read; the defaults apply.");
			return PluginSettings.Default;
		}
	}

	private static TracksProfileLabels TrackLabels() =>
		new(Text(Strings.Tracks.Title()), Text(Strings.Tracks.Articulations()), SharedLabels());

	private static ArticulationsProfileLabels ArticulationLabels() =>
		new(
			Text(Strings.Articulations.NoTrack()),
			Text(Strings.Articulations.NoArticulations()),
			Text(Strings.Articulations.Tracks()),
			SharedLabels());

	private static DeckLabels SharedLabels() =>
		new(Text(Strings.Deck.ProfileName()), Text(Strings.Deck.Back()), Text(Strings.Deck.More()), Text(Strings.Deck.Exit()));

	// Profile descriptors take plain strings, so labels are resolved against the current culture here.
	private static string Text(LocalizedString text)
	{
		var catalog = Strings.LocalizationCatalog;
		return catalog.TryGetTemplate(CultureInfo.CurrentUICulture.Name, text.Key.Name, out var template)
			|| catalog.TryGetTemplate(catalog.DefaultCulture, text.Key.Name, out template)
				? template
				: text.Key.Name;
	}
}
