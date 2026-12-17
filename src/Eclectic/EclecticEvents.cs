using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using Serilog;

namespace EcleDeck.Eclectic;

internal sealed record EclecticEvent(string Name, int? TrackHandle);

internal sealed class EclecticEvents(ILogger logger) : IDisposable
{
	public const string Dropped = "dropped";

	private static readonly Uri Address = new($"ws://127.0.0.1:{EclecticApi.Port}/events");
	private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(2);

	private static readonly string[] Subscriptions =
	[
		"transportStarted",
		"transportStopped",
		"transportBeatChanged",
		"transportRecordStarted",
		"transportRecordStopped",
		"transportCycleChanged",
		"selectedTracksChanged",
		"trackCreated",
		"trackDeleted",
		"trackDuplicated",
		"trackRenamed",
		"trackColorChanged",
		"trackMoved",
		"trackHierarchyChanged",
		"projectOpened",
		"projectClosed",
		"projectSaved",
		"workspaceTabChanged",
		"activeArticulationChanged",
		"pluginArticulationsChanged",
		"articulationMapApplied",
		"trackInstrumentLoaded",
		"trackInstrumentReplaced",
		"trackInstrumentUnloaded",
	];

	private readonly ILogger _logger = logger.ForContext<EclecticEvents>();
	private readonly CancellationTokenSource _stop = new();
	private int _started;

	public event Action? Connected;

	public event Action? Disconnected;

	public event Action<EclecticEvent>? Received;

	public void Start()
	{
		if (Interlocked.Exchange(ref _started, 1) == 0)
		{
			_ = Task.Run(() => RunAsync(_stop.Token));
		}
	}

	public void Dispose() => _stop.Cancel();

	private async Task RunAsync(CancellationToken cancellationToken)
	{
		while (!cancellationToken.IsCancellationRequested)
		{
			var connected = false;
			try
			{
				using var socket = new ClientWebSocket();
				await socket.ConnectAsync(Address, cancellationToken).ConfigureAwait(false);
				await SendAsync(socket, new { subscribe = Subscriptions }, cancellationToken).ConfigureAwait(false);

				connected = true;
				_logger.Information("Connected to Eclectic.");
				Connected?.Invoke();

				await ReceiveAsync(socket, cancellationToken).ConfigureAwait(false);
			}
			catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
			{
				return;
			}
			catch (Exception ex) when (ex is WebSocketException or HttpRequestException or IOException)
			{
				_logger.Debug(ex, "Eclectic event feed unavailable.");
			}

			if (connected)
			{
				_logger.Information("Disconnected from Eclectic.");
				Disconnected?.Invoke();
			}

			try
			{
				await Task.Delay(RetryDelay, cancellationToken).ConfigureAwait(false);
			}
			catch (OperationCanceledException)
			{
				return;
			}
		}
	}

	private async Task ReceiveAsync(ClientWebSocket socket, CancellationToken cancellationToken)
	{
		var buffer = new byte[16 * 1024];
		using var message = new MemoryStream();

		while (socket.State == WebSocketState.Open)
		{
			var result = await socket.ReceiveAsync(buffer, cancellationToken).ConfigureAwait(false);
			if (result.MessageType == WebSocketMessageType.Close)
			{
				return;
			}

			message.Write(buffer, 0, result.Count);
			if (result.EndOfMessage)
			{
				Dispatch(message.GetBuffer().AsMemory(0, (int)message.Length));
				message.SetLength(0);
			}
		}
	}

	private void Dispatch(ReadOnlyMemory<byte> utf8)
	{
		EclecticEvent? received;
		try
		{
			using var document = JsonDocument.Parse(utf8);
			received = Read(document.RootElement);
		}
		catch (JsonException ex)
		{
			_logger.Debug(ex, "Ignored a malformed Eclectic event.");
			return;
		}

		if (received is not null)
		{
			Received?.Invoke(received);
		}
	}

	private static EclecticEvent? Read(JsonElement message)
	{
		if (message.ValueKind != JsonValueKind.Object)
		{
			return null;
		}

		if (message.TryGetProperty("dropped", out _))
		{
			return new EclecticEvent(Dropped, null);
		}

		if (!message.TryGetProperty("event", out var name) || name.ValueKind != JsonValueKind.String)
		{
			return null;
		}

		var track = message.TryGetProperty("args", out var args)
			&& args.ValueKind == JsonValueKind.Object
			&& args.TryGetProperty("track_handle", out var handle)
			&& handle.ValueKind == JsonValueKind.Number
			&& handle.TryGetInt32(out var number)
				? number
				: (int?)null;
		return new EclecticEvent(name.GetString()!, track);
	}

	private static Task SendAsync(ClientWebSocket socket, object message, CancellationToken cancellationToken) =>
		socket.SendAsync(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(message)), WebSocketMessageType.Text, true, cancellationToken);
}
