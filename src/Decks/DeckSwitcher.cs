using System.Collections.Concurrent;
using System.Diagnostics;
using System.Threading.Channels;
using MacroDeck.Sdk.Decks;
using Serilog;

namespace EcleDeck.Decks;

internal sealed class DeckSwitcher(ILogger logger)
{
	private const string PluginId = "com.sarti2004.ecledeck";

	// Again, same as  in MIDI Router
	private static readonly TimeSpan ProfileLoadWait = TimeSpan.FromSeconds(0.5);
	private static readonly TimeSpan FolderSettleWait = TimeSpan.FromSeconds(1.1);
	private const int FolderRetries = 3;

	private readonly ILogger _logger = logger.ForContext<DeckSwitcher>();
	private readonly ConcurrentDictionary<string, (string Profile, string Folder)> _origins = new();

	private IDeckNavigator? _deck;

	private static bool IsOwnProfile(string? profileId) =>
		profileId is not null
		&& (profileId == DeckLayout.ProfileId || profileId.EndsWith("::" + DeckLayout.ProfileId, StringComparison.Ordinal));

	public void Attach(IDeckNavigator deck)
	{
		Detach();
		_deck = deck;
		try
		{
			foreach (var client in deck.GetClients())
			{
				Remember(client.ClientId, client.ProfileId, client.FolderId);
			}

			deck.ClientChanged += OnClientChanged;
		}
		catch (Exception ex)
		{
			_logger.Warning(ex, "NO Deck to exit");
		}
	}

	public void Detach()
	{
		if (Interlocked.Exchange(ref _deck, null) is { } deck)
		{
			deck.ClientChanged -= OnClientChanged;
		}
	}

	public async Task<bool> OpenAsync(string? clientId)
	{
		if (_deck is not { } deck)
		{
			return false;
		}

		var clients = deck.GetClients().Where(client => clientId is null || client.ClientId == clientId).ToList();
		var profileId = deck.GetProfiles().FirstOrDefault(profile => IsOwnProfile(profile.Id))?.Id ?? $"{PluginId}::{DeckLayout.ProfileId}";
		foreach (var client in clients)
		{
			Remember(client.ClientId, client.ProfileId, client.FolderId);
			await deck.ChangeProfileAsync(profileId, client.ClientId, CancellationToken.None).ConfigureAwait(false);
		}

		return clients.Count > 0;
	}

	public async Task<bool> LeaveAsync()
	{
		if (_deck is not { } deck)
		{
			_logger.Information("Exit pressed before the decks could be followed.");
			return false;
		}

		try
		{
			var clients = deck.GetClients();
			var onProfile = clients.Where(client => IsOwnProfile(client.ProfileId)).ToList();
			var moves = new List<Task>();
			foreach (var client in onProfile.Count > 0 ? onProfile : clients)
			{
				if (Origin(client) is not { } origin)
				{
					_logger.Warning("Deck {Deck} has no place to go back to.", client.ClientId);
					continue;
				}

				moves.Add(MoveAsync(deck, client.ClientId, origin.Profile, origin.Folder));
			}

			await Task.WhenAll(moves).ConfigureAwait(false);
			return true;
		}
		catch (Exception ex)
		{
			_logger.Warning(ex, "Exit from the plugin's profile failed.");
			return false;
		}
	}

	private static async Task MoveAsync(IDeckNavigator deck, string clientId, string profileId, string folderId)
	{
		using var reports = new ClientReports(deck, clientId);
		await deck.ChangeProfileAsync(profileId, clientId, CancellationToken.None).ConfigureAwait(false);
		await reports.NextAsync(ProfileLoadWait).ConfigureAwait(false);
		if (string.IsNullOrEmpty(folderId))
		{
			return;
		}

		await deck.ChangeFolderAsync(folderId, clientId, CancellationToken.None).ConfigureAwait(false);
		var settle = Stopwatch.StartNew();
		for (var retries = 0; retries < FolderRetries && settle.Elapsed < FolderSettleWait;)
		{
			if (await reports.NextAsync(FolderSettleWait - settle.Elapsed).ConfigureAwait(false) is not { } report)
			{
				return;
			}

			if (report.FolderId != folderId && report.ProfileId == profileId)
			{
				retries++;
				await deck.ChangeFolderAsync(folderId, clientId, CancellationToken.None).ConfigureAwait(false);
			}
		}
	}

	private (string Profile, string Folder)? Origin(DeckClient client) =>
		!string.IsNullOrEmpty(client.ProfileId) && !IsOwnProfile(client.ProfileId)
			? (client.ProfileId, client.FolderId ?? string.Empty)
			: _origins.TryGetValue(client.ClientId, out var origin) ? origin : null;

	private void OnClientChanged(object? sender, DeckClientChangedEventArgs e)
	{
		if (!Remember(e.Client.ClientId, e.Client.ProfileId, e.Client.FolderId))
		{
			Remember(e.Client.ClientId, e.PreviousProfileId, e.PreviousFolderId);
		}
	}

	private bool Remember(string? clientId, string? profileId, string? folderId)
	{
		if (string.IsNullOrEmpty(clientId) || string.IsNullOrEmpty(profileId) || IsOwnProfile(profileId))
		{
			return false;
		}

		_origins[clientId] = (profileId, folderId ?? string.Empty);
		return true;
	}

	private sealed class ClientReports : IDisposable
	{
		private readonly IDeckNavigator _deck;
		private readonly string _clientId;
		private readonly Channel<DeckClient> _reports = Channel.CreateUnbounded<DeckClient>();

		public ClientReports(IDeckNavigator deck, string clientId)
		{
			_deck = deck;
			_clientId = clientId;
			_deck.ClientChanged += OnClientChanged;
		}

		public async Task<DeckClient?> NextAsync(TimeSpan wait)
		{
			if (wait <= TimeSpan.Zero)
			{
				return null;
			}

			using var timeout = new CancellationTokenSource(wait);
			try
			{
				return await _reports.Reader.ReadAsync(timeout.Token).ConfigureAwait(false);
			}
			catch (OperationCanceledException)
			{
				return null;
			}
		}

		public void Dispose() => _deck.ClientChanged -= OnClientChanged;

		private void OnClientChanged(object? sender, DeckClientChangedEventArgs e)
		{
			if (e.Client.ClientId == _clientId)
			{
				_reports.Writer.TryWrite(e.Client);
			}
		}
	}
}
