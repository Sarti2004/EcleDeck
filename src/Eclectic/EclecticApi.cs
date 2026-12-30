using System.Net;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace EcleDeck.Eclectic;

internal sealed class EclecticException(string message, Exception? inner = null, bool unsupported = false) : Exception(message, inner)
{
	// Compatibility flag as ther are new functions in new Eclectic version
	public bool Unsupported => unsupported;
}

internal sealed record EclecticTransport(bool IsPlaying, bool IsRecording, bool CycleEnabled);

internal sealed record EclecticTrack(int Handle, string Name, string Type, int Color, int ParentHandle)
{
	public bool IsFolder => Type == "Folder";
}

internal sealed record EclecticSelection(int Handle, string Name);

internal sealed record EclecticArticulations(int TrackHandle, IReadOnlyList<string> Names, int ActiveIndex)
{
	public string? Active => ActiveIndex >= 0 && ActiveIndex < Names.Count ? Names[ActiveIndex] : null;
}

internal sealed record EclecticAudioOutputs(IReadOnlyList<string> Names, string Current);

internal sealed record EclecticEventInfo(string Name, IReadOnlyList<string> Args);

internal sealed class EclecticApi : IDisposable
{
	public const int Port = 17525;

	private static readonly Uri EventCatalog = new($"http://127.0.0.1:{Port}/events");

	private static readonly JsonSerializerOptions RequestJson = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

	private const string SelectNextTrackCommand = "Select Next Track";
	private const string SelectPreviousTrackCommand = "Select Previous Track";

	private volatile bool _stepToTracks;

	private readonly HttpClient _http = new()
	{
		BaseAddress = new Uri($"http://127.0.0.1:{Port}/api/"),
		Timeout = TimeSpan.FromSeconds(5),
	};

	public Task RunCommandAsync(string name, CancellationToken cancellationToken = default) =>
		CallAsync("run_command", new { name }, cancellationToken);

	public async Task<IReadOnlyList<string>> SearchCommandsAsync(string query, CancellationToken cancellationToken = default)
	{
		var result = await CallAsync("search_commands", new { query }, cancellationToken).ConfigureAwait(false);
		return result is { ValueKind: JsonValueKind.Array } names
			? [.. names.EnumerateArray().Where(name => name.ValueKind == JsonValueKind.String).Select(name => name.GetString()!)]
			: [];
	}

	public async Task<EclecticAudioOutputs> GetAudioOutputsAsync(CancellationToken cancellationToken = default)
	{
		var result = await CallAsync("list_audio_devices", null, cancellationToken).ConfigureAwait(false);
		if (result is not { ValueKind: JsonValueKind.Object } devices)
		{
			return new EclecticAudioOutputs([], string.Empty);
		}

		IReadOnlyList<string> names = devices.TryGetProperty("outputs", out var outputs) && outputs.ValueKind == JsonValueKind.Array
			? [.. outputs.EnumerateArray().Select(output => GetString(output, "name")).Where(name => name.Length > 0).Distinct(StringComparer.Ordinal)]
			: [];
		return new EclecticAudioOutputs(names, GetString(devices, "current_output"));
	}

	public Task SetAudioOutputAsync(string name, CancellationToken cancellationToken = default) =>
		CallAsync("set_setting", new { key = "audio_output_device", value = name }, cancellationToken);

	public async Task<EclecticSelection?> GetSelectedTrackAsync(CancellationToken cancellationToken = default)
	{
		var result = await CallAsync("get_selected_tracks", null, cancellationToken).ConfigureAwait(false);
		return result is { ValueKind: JsonValueKind.Array } tracks && tracks.GetArrayLength() > 0
			? new EclecticSelection(GetInt(tracks[0], "handle"), GetString(tracks[0], "name"))
			: null;
	}

	public async Task<string?> GetProjectPathAsync(CancellationToken cancellationToken = default)
	{
		var result = await CallAsync("get_workspaces", null, cancellationToken).ConfigureAwait(false);
		if (result is not { ValueKind: JsonValueKind.Array } workspaces)
		{
			return null;
		}

		var path = workspaces.EnumerateArray()
			.Where(workspace => workspace.ValueKind == JsonValueKind.Object && GetBool(workspace, "is_active"))
			.Select(workspace => GetString(workspace, "file_name"))
			.FirstOrDefault();
		return string.IsNullOrEmpty(path) ? null : path;
	}

	public async Task<EclecticTransport> GetTransportAsync(CancellationToken cancellationToken = default)
	{
		var result = await CallAsync("get_transport_state", null, cancellationToken).ConfigureAwait(false);
		return result is { ValueKind: JsonValueKind.Object } state
			? new EclecticTransport(GetBool(state, "is_playing"), GetBool(state, "is_recording"), GetBool(state, "cycle_enabled"))
			: new EclecticTransport(false, false, false);
	}

	// A track without an articulation set, such as a folder, has no names.
	public async Task<EclecticArticulations> GetArticulationsAsync(int trackHandle, CancellationToken cancellationToken = default)
	{
		var result = await CallAsync("get_track_articulations", new { track_handle = trackHandle }, cancellationToken).ConfigureAwait(false);
		if (result is not { ValueKind: JsonValueKind.Object } set)
		{
			return new EclecticArticulations(trackHandle, [], -1);
		}

		IReadOnlyList<string> names = set.TryGetProperty("patches", out var patches) && patches.ValueKind == JsonValueKind.Array
			? [.. patches.EnumerateArray().Select(patch => GetString(patch, "name"))]
			: [];
		var active = set.TryGetProperty("active_index", out var index) && index.ValueKind == JsonValueKind.Number && index.TryGetInt32(out var number)
			? number
			: -1;
		return new EclecticArticulations(trackHandle, names, active);
	}

	public Task SetPlaybackArticulationAsync(int trackHandle, string name, CancellationToken cancellationToken = default) =>
		CallAsync("set_playback_articulation", new { track_handle = trackHandle, name }, cancellationToken);

	public async Task<IReadOnlyList<EclecticTrack>> GetTracksAsync(CancellationToken cancellationToken = default)
	{
		var tree = await CallAsync("get_track_tree", null, cancellationToken).ConfigureAwait(false);
		var list = await CallAsync("get_tracks", null, cancellationToken).ConfigureAwait(false);
		if (tree is not { ValueKind: JsonValueKind.Array } rows)
		{
			return [];
		}

		var colors = list is { ValueKind: JsonValueKind.Array } tracks
			? tracks.EnumerateArray().ToDictionary(track => GetInt(track, "handle"), GetColor)
			: [];

		return [.. rows.EnumerateArray().Select(row =>
		{
			var handle = GetInt(row, "handle");
			return new EclecticTrack(
				handle,
				GetString(row, "name"),
				GetString(row, "type"),
				colors.GetValueOrDefault(handle),
				GetInt(row, "parent_handle"));
		})];
	}

	public async Task SelectTrackAsync(int handle, CancellationToken cancellationToken = default)
	{
		if (!_stepToTracks)
		{
			try
			{
				await CallAsync("select_track", new { track_handle = handle }, cancellationToken).ConfigureAwait(false);
				return;
			}
			catch (EclecticException ex) when (ex.Unsupported)
			{
				_stepToTracks = true;
			}
		}

		await StepToTrackAsync(handle, cancellationToken).ConfigureAwait(false);
	}

	private async Task StepToTrackAsync(int handle, CancellationToken cancellationToken)
	{
		var order = (await GetTracksAsync(cancellationToken).ConfigureAwait(false)).Select(track => track.Handle).ToList();
		var target = order.IndexOf(handle);
		if (target < 0)
		{
			throw new EclecticException("The track no longer exists.");
		}

		var current = (await GetSelectedTrackAsync(cancellationToken).ConfigureAwait(false))?.Handle;
		bool? forward = null;
		for (var step = 0; step <= order.Count; step++)
		{
			if (current == handle)
			{
				return;
			}

			var next = (current is { } selected ? order.IndexOf(selected) : -1) < target;
			if (forward is { } direction && direction != next)
			{
				break;
			}

			forward = next;
			await RunCommandAsync(next ? SelectNextTrackCommand : SelectPreviousTrackCommand, cancellationToken).ConfigureAwait(false);

			var moved = (await GetSelectedTrackAsync(cancellationToken).ConfigureAwait(false))?.Handle;
			if (moved == current)
			{
				break;
			}

			current = moved;
		}

		throw new EclecticException("The track can't be reached.");
	}

	public async Task<IReadOnlyList<EclecticEventInfo>> GetEventCatalogAsync(CancellationToken cancellationToken = default)
	{
		try
		{
			using var response = await _http.GetAsync(EventCatalog, cancellationToken).ConfigureAwait(false);
			response.EnsureSuccessStatusCode();
			await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
			using var body = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken).ConfigureAwait(false);

			return body.RootElement.ValueKind == JsonValueKind.Object
				&& body.RootElement.TryGetProperty("events", out var events)
				&& events.ValueKind == JsonValueKind.Array
					? [.. events.EnumerateArray()
						.Where(entry => entry.ValueKind == JsonValueKind.Object)
						.Select(entry => new EclecticEventInfo(GetString(entry, "event"), GetStrings(entry, "args")))
						.Where(entry => entry.Name.Length > 0)]
					: [];
		}
		catch (HttpRequestException ex)
		{
			throw new EclecticException($"Eclectic is not reachable on port {Port}.", ex);
		}
		catch (TaskCanceledException ex) when (!cancellationToken.IsCancellationRequested)
		{
			throw new EclecticException("Eclectic did not list its events in time.", ex);
		}
		catch (JsonException ex)
		{
			throw new EclecticException("Eclectic sent an unreadable event list.", ex);
		}
	}

	public void Dispose() => _http.Dispose();

	private async Task<JsonElement?> CallAsync(string function, object? arguments, CancellationToken cancellationToken)
	{
		using var content = new StringContent(JsonSerializer.Serialize(arguments ?? new { }, RequestJson), Encoding.UTF8, "application/json");

		HttpResponseMessage response;
		try
		{
			response = await _http.PostAsync(function, content, cancellationToken).ConfigureAwait(false);
		}
		catch (HttpRequestException ex)
		{
			throw new EclecticException($"Eclectic is not reachable on port {Port}.", ex);
		}
		catch (TaskCanceledException ex) when (!cancellationToken.IsCancellationRequested)
		{
			throw new EclecticException($"Eclectic did not answer {function} in time.", ex);
		}

		using (response)
		{
			if (response.StatusCode == HttpStatusCode.NotFound)
			{
				throw new EclecticException($"Eclectic does not support {function}.", unsupported: true);
			}

			await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
			using var body = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken).ConfigureAwait(false);
			var root = body.RootElement;

			if (root.ValueKind == JsonValueKind.Object && root.TryGetProperty("error", out var error))
			{
				throw new EclecticException(error.ValueKind == JsonValueKind.String ? error.GetString()! : error.ToString());
			}

			if (!response.IsSuccessStatusCode)
			{
				throw new EclecticException($"Eclectic answered {function} with HTTP {(int)response.StatusCode}.");
			}

			return root.ValueKind == JsonValueKind.Object && root.TryGetProperty("returned", out var returned) ? returned.Clone() : null;
		}
	}

	private static int GetColor(JsonElement track) =>
		track.TryGetProperty("color", out var color) && color.ValueKind == JsonValueKind.Object
			? (GetInt(color, "r") << 16) | (GetInt(color, "g") << 8) | GetInt(color, "b")
			: 0;

	private static string GetString(JsonElement element, string name) =>
		element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString()! : string.Empty;

	private static IReadOnlyList<string> GetStrings(JsonElement element, string name) =>
		element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Array
			? [.. value.EnumerateArray().Where(item => item.ValueKind == JsonValueKind.String).Select(item => item.GetString()!)]
			: [];

	private static int GetInt(JsonElement element, string name) =>
		element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number) ? number : 0;

	private static bool GetBool(JsonElement element, string name) =>
		element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.True;
}
