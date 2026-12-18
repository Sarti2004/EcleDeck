using System.Collections.Frozen;
using System.Text.Json;
using EcleDeck.Eclectic;
using MacroDeck.Localization;
using MacroDeck.Sdk.Actions;
using MacroDeck.Sdk.Events;
using Serilog;

namespace EcleDeck.Triggers;

internal sealed class EclecticEventTrigger : IDisposable
{
	public const string EventId = "eclectic-event";
	public const string EventNameKey = "event_name";

	private static readonly TimeSpan Throttle = TimeSpan.FromMilliseconds(EclecticEvents.ThrottleMilliseconds);

	private static readonly FrozenSet<string> Unavailable = FrozenSet.Create(StringComparer.Ordinal, "trackMeterLevels");

	private readonly EclecticApi _api;
	private readonly EclecticEvents _events;
	private readonly Action _catalogChanged;
	private readonly ILogger _logger;
	private readonly Dictionary<string, Gate> _gates = new(StringComparer.Ordinal);

	private volatile IEventPublisher? _publisher;
	private volatile IReadOnlyList<EclecticEventInfo> _catalog = [];
	private volatile IReadOnlyList<EventDefinition> _definitions;

	public EclecticEventTrigger(EclecticApi api, EclecticEvents events, Action catalogChanged, ILogger logger)
	{
		_api = api;
		_events = events;
		_catalogChanged = catalogChanged;
		_logger = logger.ForContext<EclecticEventTrigger>();
		_definitions = [Define([])];
		_events.Connected += OnConnected;
		_events.Forwarded += OnForwarded;
	}

	public IReadOnlyList<EventDefinition> Definitions => _definitions;

	public void Attach(IEventPublisher publisher)
	{
		Detach();
		_publisher = publisher;
		publisher.BindingsChanged += ApplyBindings;
		ApplyBindings();
	}

	public void Detach()
	{
		if (Interlocked.Exchange(ref _publisher, null) is { } publisher)
		{
			publisher.BindingsChanged -= ApplyBindings;
		}
	}

	public async Task<DynamicOptionsResult> GetOptionsAsync(EventOptionsContext context, CancellationToken cancellationToken)
	{
		if (context.ParameterName != EventNameKey)
		{
			return new DynamicOptionsResult { Options = [] };
		}

		var catalog = _catalog;
		if (catalog.Count == 0)
		{
			try
			{
				catalog = await LoadCatalogAsync(cancellationToken).ConfigureAwait(false);
			}
			catch (EclecticException)
			{
				return new DynamicOptionsResult { Options = [], AllowsCustomValue = true, Error = Strings.Events.EclecticEvent.NotRunning() };
			}
		}

		var filter = context.Filter?.Trim() ?? string.Empty;
		return new DynamicOptionsResult
		{
			Options = [.. catalog
				.Where(entry => entry.Name.Contains(filter, StringComparison.OrdinalIgnoreCase))
				.Select(entry => new ActionParameterOption { Value = entry.Name, Label = LocalizedText.FromLiteral(entry.Name) })],
			AllowsCustomValue = true,
		};
	}

	public void Dispose()
	{
		Detach();
		_events.Connected -= OnConnected;
		_events.Forwarded -= OnForwarded;
	}

	private static EventDefinition Define(IEnumerable<string> args) =>
		new()
		{
			Id = EventId,
			Name = Strings.Events.EclecticEvent.Name(),
			Description = Strings.Events.EclecticEvent.Description(),
			ConfigurationParameters =
			[
				ActionParameter.DynamicChoice(
					EventNameKey,
					label: Strings.Events.EclecticEvent.EventName(),
					description: Strings.Events.EclecticEvent.EventNameDescription(),
					placeholder: Strings.Events.EclecticEvent.EventNamePlaceholder(),
					required: true),
			],
			PayloadParameters =
			[
				ActionParameter.DynamicChoice(EventNameKey, label: Strings.Events.EclecticEvent.EventName()),
				.. args.Select(arg => ActionParameter.Text(arg, label: LocalizedText.FromLiteral(arg))),
			],
		};

	private async Task<IReadOnlyList<EclecticEventInfo>> LoadCatalogAsync(CancellationToken cancellationToken)
	{
		IReadOnlyList<EclecticEventInfo> catalog = [.. (await _api.GetEventCatalogAsync(cancellationToken).ConfigureAwait(false))
			.Where(entry => !Unavailable.Contains(entry.Name))];
		var before = ArgNames(_catalog);
		var args = ArgNames(catalog);
		_catalog = catalog;

		if (!before.SequenceEqual(args))
		{
			_definitions = [Define(args)];
			_catalogChanged();
		}

		return catalog;
	}

	private static List<string> ArgNames(IReadOnlyList<EclecticEventInfo> catalog) =>
		[.. catalog.SelectMany(entry => entry.Args).Where(arg => arg != EventNameKey).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];

	private void OnConnected() => _ = Task.Run(async () =>
	{
		try
		{
			await LoadCatalogAsync(CancellationToken.None).ConfigureAwait(false);
		}
		catch (EclecticException ex)
		{
			_logger.Debug(ex, "Failed to read the Eclectic event list.");
		}
	});

	private void ApplyBindings()
	{
		if (_publisher is not { } publisher)
		{
			return;
		}

		var names = publisher.GetBindings()
			.Where(binding => binding.EventId == EventId)
			.Select(binding => binding.Parameters.GetValueOrDefault(EventNameKey))
			.Where(value => value is { Operator: "==" })
			.Select(value => value!.ResolvedValue ?? value.Value)
			.Where(value => value is { ValueKind: JsonValueKind.String })
			.Select(value => value!.Value.GetString()!.Trim())
			.Where(name => name.Length > 0 && !name.Contains('*') && !Unavailable.Contains(name))
			.ToFrozenSet(StringComparer.Ordinal);
		_ = _events.ForwardAsync(names);
	}

	private void OnForwarded(EclecticEvent received)
	{
		TimeSpan wait;
		lock (_gates)
		{
			if (!_gates.TryGetValue(received.Name, out var gate))
			{
				gate = _gates[received.Name] = new Gate();
			}

			if (gate.Pending is not null)
			{
				gate.Pending = received;
				return;
			}

			var since = gate.Last is { } last ? TimeSpan.FromMilliseconds(Environment.TickCount64 - last) : Throttle;
			if (since >= Throttle)
			{
				gate.Last = Environment.TickCount64;
				wait = TimeSpan.Zero;
			}
			else
			{
				gate.Pending = received;
				wait = Throttle - since;
			}
		}

		if (wait == TimeSpan.Zero)
		{
			Publish(received);
		}
		else
		{
			_ = Task.Delay(wait).ContinueWith(_ => Flush(received.Name), TaskScheduler.Default);
		}
	}

	private void Flush(string name)
	{
		EclecticEvent? pending;
		lock (_gates)
		{
			var gate = _gates[name];
			pending = gate.Pending;
			gate.Pending = null;
			gate.Last = Environment.TickCount64;
		}

		if (pending is not null)
		{
			Publish(pending);
		}
	}

	private void Publish(EclecticEvent received)
	{
		var payload = new Dictionary<string, object?>(StringComparer.Ordinal) { [EventNameKey] = received.Name };
		if (received.Args.ValueKind == JsonValueKind.Object)
		{
			foreach (var arg in received.Args.EnumerateObject())
			{
				payload.TryAdd(arg.Name, Value(arg.Value));
			}
		}

		_publisher?.Publish(EventId, payload);
	}

	private static object? Value(JsonElement value) => value.ValueKind switch
	{
		JsonValueKind.String => value.GetString(),
		JsonValueKind.Number => value.TryGetInt64(out var whole) ? whole : (object)value.GetDouble(),
		JsonValueKind.True => true,
		JsonValueKind.False => false,
		JsonValueKind.Null or JsonValueKind.Undefined => null,
		_ => value.GetRawText(),
	};

	private sealed class Gate
	{
		public long? Last { get; set; }

		public EclecticEvent? Pending { get; set; }
	}
}
