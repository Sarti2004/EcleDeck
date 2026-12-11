using MacroDeck.Plugin.Hosting.Integrations.HostApis;
using MacroDeck.Sdk;
using MacroDeck.Sdk.Actions;
using MacroDeck.Sdk.ConfigFlow;
using MacroDeck.Sdk.Variables;
using MyPlugin.Actions;
using MyPlugin.Integration;
using Serilog;

namespace MyPlugin;

internal sealed class PluginIntegration :
	IPluginIntegration,
	IVariableProvider,
	IConfigFlowProvider,
	IDisposable
{
	private const string CounterVariableId = "counter";

	private static readonly TimeSpan VariableFallbackRefresh = TimeSpan.FromSeconds(5);

	private static readonly IReadOnlyList<VariableDefinition> PluginVariables =
	[
		VariableDefinition.Eager("my_plugin_counter", VariableType.Numeric, refreshInterval: VariableFallbackRefresh) with { Id = CounterVariableId },
	];

	private readonly ILogger _logger;
	private readonly IReadOnlyList<IActionDefinition> _actions;

	private volatile IIntegrationContext? _context;
	private volatile PluginSettings _settings = PluginSettings.Default;
	private int _counter;

	public PluginIntegration(ILogger logger)
	{
		_logger = logger.ForContext<PluginIntegration>();
		_actions =
		[
			new ShowGreetingAction(() => _settings, () => _context?.NotificationService, OnGreetingShown),
		];
	}

	public IReadOnlyList<IActionDefinition> Actions => _actions;

	public IReadOnlyList<VariableDefinition> Variables => PluginVariables;

	public IReadOnlyList<VariableDefinition> DeclaredVariables => Variables;

	public bool SupportsCatalog => false;

	public string CatalogName => "My Plugin";

	public bool SupportsSearch => false;

	public bool SupportsPush => false;

	public bool AllowsMultipleConfigurations => false;

	public bool RequiresConfiguration => false;

	public async Task InitializeAsync(IIntegrationContext context)
	{
		_context = context;
		_settings = await ReadSettingsAsync(context).ConfigureAwait(false);
		_logger.Information("Initialized with greeting {Greeting}.", _settings.Greeting);
	}

	public Task ShutdownAsync()
	{
		_context = null;
		return Task.CompletedTask;
	}

	public void Dispose()
	{
	}

	public IConfigFlow CreateConfigFlow() => new SettingsConfigFlow(_settings);

	public ValueTask<VariableCatalogPage> DiscoverAsync(VariableCatalogQuery query, CancellationToken cancellationToken = default) =>
		ValueTask.FromResult(VariableCatalogPage.Empty);

	public ValueTask<VariableDefinition?> ResolveAsync(string localId, CancellationToken cancellationToken = default) =>
		ValueTask.FromResult(PluginVariables.FirstOrDefault(variable => string.Equals(variable.Id, localId, StringComparison.Ordinal)));

	public async ValueTask<IReadOnlyList<VariableValue>> SubscribeAsync(IReadOnlyCollection<string> localIds, CancellationToken cancellationToken = default)
	{
		var values = new List<VariableValue>();
		foreach (var localId in localIds)
		{
			values.Add(VariableValue.Of(localId, await ReadAsync(localId, cancellationToken).ConfigureAwait(false)));
		}

		return values;
	}

	public Task OnAttachedAsync(IVariableSink sink, CancellationToken cancellationToken = default) => Task.CompletedTask;

	public ValueTask<VariableReading> ReadAsync(string localId, CancellationToken cancellationToken = default) =>
		ValueTask.FromResult(localId == CounterVariableId ? VariableReading.Of(Volatile.Read(ref _counter)) : VariableReading.Unavailable);

	public ValueTask<VariableWriteResult> SetValueAsync(string localId, object? value, CancellationToken cancellationToken = default) =>
		ValueTask.FromResult(VariableWriteResult.NotWritable());

	private static async Task<PluginSettings> ReadSettingsAsync(IIntegrationContext context)
	{
		var entries = await context.Config.GetEntriesAsync().ConfigureAwait(false);
		var entry = entries.FirstOrDefault(entry => string.Equals(entry.Title, PluginSettings.Keys.EntryTitle, StringComparison.Ordinal))
			?? (entries.Count > 0 ? entries[0] : null);
		if (entry is null)
		{
			return PluginSettings.Default;
		}

		var values = new Dictionary<string, string?>(StringComparer.Ordinal);
		foreach (var key in PluginSettings.Keys.All)
		{
			values[key] = await context.Config.GetStringAsync(entry.Id, key).ConfigureAwait(false);
		}

		return PluginSettings.FromStrings(key => values.GetValueOrDefault(key));
	}

	private void OnGreetingShown()
	{
		Interlocked.Increment(ref _counter);
		_ = RefreshVariablesAsync();
	}

	// Have the host read the variables again instead of waiting for the fallback refresh.
	private async Task RefreshVariablesAsync()
	{
		if (_context is not { } context)
		{
			return;
		}

		try
		{
			await context.Variables.RequestDefinitionRefreshAsync([CounterVariableId]).ConfigureAwait(false);
		}
		catch (Exception ex) when (ex is not OperationCanceledException)
		{
			_logger.Debug(ex, "The variables failed to refresh.");
		}
	}
}
