using System.ComponentModel;
using System.Diagnostics;
using EcleDeck.Eclectic;
using MacroDeck.Sdk.Storage;
using Serilog;

namespace EcleDeck.Projects;

internal sealed class LastProject : IDisposable
{
	private const string StorageKey = "last-project";
	private const string EclecticBundleId = "com.talwindaudio.klang";

	private static readonly TimeSpan OpeningTimeout = TimeSpan.FromSeconds(90);

	private readonly EclecticState _state;
	private readonly ILogger _logger;

	private volatile IIntegrationStorage? _storage;
	private volatile string? _path;
	private object? _opening;

	public LastProject(EclecticState state, ILogger logger)
	{
		_state = state;
		_logger = logger.ForContext<LastProject>();
		_state.Changed += OnStateChanged;
	}

	public event Action? Changed;

	public string? Name => _path is { } path ? Path.GetFileNameWithoutExtension(path) : null;

	public bool Opening => Volatile.Read(ref _opening) is not null;

	public async Task LoadAsync(IIntegrationStorage storage)
	{
		_storage = storage;
		try
		{
			var read = await storage.ReadAsync(StorageKey).ConfigureAwait(false);
			if (read is { Status: IntegrationStorageReadStatus.Found, Content.Length: > 0 } && _path is null)
			{
				_path = read.Content;
				Changed?.Invoke();
			}
		}
		catch (Exception ex) when (ex is not OperationCanceledException)
		{
			_logger.Warning(ex, "The last project can't be read.");
		}
	}

	public void Open()
	{
		if (_state.Snapshot.Connected)
		{
			throw new EclecticException("Eclectic is already running.");
		}

		if (_path is not { } path)
		{
			throw new EclecticException("No project has been opened yet.");
		}

		if (!File.Exists(path))
		{
			throw new EclecticException($"{Path.GetFileName(path)} no longer exists.");
		}

		var opening = new object();
		if (Interlocked.CompareExchange(ref _opening, opening, null) is not null)
		{
			return;
		}

		Changed?.Invoke();
		var start = OperatingSystem.IsMacOS()
			? new ProcessStartInfo("open", ["-b", EclecticBundleId, path])
			: new ProcessStartInfo(path) { UseShellExecute = true };
		try
		{
			Process.Start(start)?.Dispose();
		}
		catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
		{
			StopOpening(opening);
			throw new EclecticException($"{Path.GetFileName(path)} can't be opened: {ex.Message}", ex);
		}

		_ = Task.Delay(OpeningTimeout).ContinueWith(_ => StopOpening(opening), TaskScheduler.Default);
	}

	public void Dispose() => _state.Changed -= OnStateChanged;

	private void OnStateChanged(EclecticSnapshot snapshot)
	{
		var changed = snapshot.Connected && Interlocked.Exchange(ref _opening, null) is not null;
		if (snapshot.ProjectPath is { } path && path != _path)
		{
			_path = path;
			changed = true;
			_ = SaveAsync(path);
		}

		if (changed)
		{
			Changed?.Invoke();
		}
	}

	private void StopOpening(object opening)
	{
		if (Interlocked.CompareExchange(ref _opening, null, opening) == opening)
		{
			Changed?.Invoke();
		}
	}

	private async Task SaveAsync(string path)
	{
		if (_storage is not { } storage)
		{
			return;
		}

		try
		{
			await storage.WriteAsync(StorageKey, path).ConfigureAwait(false);
		}
		catch (Exception ex) when (ex is not OperationCanceledException)
		{
			_logger.Warning(ex, "The last project can't be saved.");
		}
	}
}
