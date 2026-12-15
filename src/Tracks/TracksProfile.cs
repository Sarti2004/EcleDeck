using EcleDeck.Decks;
using EcleDeck.Eclectic;
using MacroDeck.Sdk.Profiles;

namespace EcleDeck.Tracks;

internal sealed record TrackTap(int? Select = null, string? Open = null, bool Exit = false, bool Articulations = false);

internal sealed record TracksProfileLabels(string Title, string Articulations, DeckLabels Deck);

internal sealed class TracksProfile
{
	public const string RootPageId = "root";

	private const int LinkHeadingSize = 13;
	private const int LinkNameSize = 10;

	// The "server" icon of Macro Deck's built-in Included icon pack.
	private const string FolderIconId = "d7cee2a6-41f5-5e74-b1f8-b6c52f7f5f07";

	// Automation lanes (Volume, Pan, Modulation, sends) are listed as tracks under the track they automate.
	private static readonly HashSet<string> ExcludedTrackTypes = ["Guide", "Tempo", "Marker", "Auxiliary", "Automation"];

	private readonly Dictionary<string, Page> _pages = [];
	private readonly Dictionary<(string Page, string Widget), TrackTap> _taps = [];
	private readonly TracksProfileLabels _labels;

	// Without folders every track is on the root page, in project order, and folder tracks have no button.
	private TracksProfile(IReadOnlyList<EclecticTrack> tracks, EclecticSelection? selection, bool showFolders, TracksProfileLabels labels)
	{
		Tracks = tracks;
		Selection = selection;
		ShowFolders = showFolders;
		_labels = labels;
		AddFolder(RootPageId, labels.Title, null, showFolders ? Entries(null, RootPageId) : FlatEntries());
	}

	public IReadOnlyList<EclecticTrack> Tracks { get; }

	public EclecticSelection? Selection { get; }

	public bool ShowFolders { get; }

	public TracksProfileLabels Labels => _labels;

	public static TracksProfile Build(IReadOnlyList<EclecticTrack> tracks, EclecticSelection? selection, bool showFolders, TracksProfileLabels labels) =>
		new(tracks, selection, showFolders, labels);

	public bool HasPage(string pageId) => _pages.ContainsKey(pageId);

	public VirtualProfileDescriptor Describe(string pageId)
	{
		var page = _pages.GetValueOrDefault(pageId) ?? _pages[RootPageId];
		return DeckLayout.Profile(_labels.Deck.ProfileName, page.Grid, page.Name, page.Widgets);
	}

	public TrackTap? Tap(string pageId, string widgetId) => _taps.GetValueOrDefault((pageId, widgetId));

	public string? PageOf(int handle) => _taps.FirstOrDefault(tap => tap.Value.Select == handle).Key.Page;

	private sealed record Page(string Name, (int Columns, int Rows) Grid, IReadOnlyList<VirtualWidgetDescriptor> Widgets);

	private sealed record Entry(string Key, string Label, int? Color, TrackTap Tap, string? IconId = null);

	private List<Entry> Entries(EclecticTrack? folder, string pageId)
	{
		var entries = new List<Entry>();
		if (folder is not null)
		{
			entries.Add(new Entry("self", folder.Name, folder.Color, new TrackTap(Select: folder.Handle)));
		}

		foreach (var track in Children(folder).Where(IsShown))
		{
			if (!track.IsFolder)
			{
				entries.Add(new Entry($"track-{track.Handle}", track.Name, track.Color, new TrackTap(Select: track.Handle)));
				continue;
			}

			var folderPage = $"folder-{track.Handle}";
			AddFolder(folderPage, track.Name, pageId, Entries(track, folderPage));
			entries.Add(new Entry($"folder-{track.Handle}", track.Name, track.Color, new TrackTap(Open: folderPage), FolderIconId));
		}

		return entries;
	}

	private List<Entry> FlatEntries() =>
		[.. Tracks.Where(track => !track.IsFolder && IsShown(track))
			.Select(track => new Entry($"track-{track.Handle}", track.Name, track.Color, new TrackTap(Select: track.Handle)))];

	private IEnumerable<EclecticTrack> Children(EclecticTrack? folder) =>
		Tracks.Where(track => track.ParentHandle == (folder?.Handle ?? 0));

	private bool IsShown(EclecticTrack track) =>
		!ExcludedTrackTypes.Contains(track.Type) && (!track.IsFolder || Children(track).Any(IsShown));

	private void AddFolder(string id, string name, string? parentId, List<Entry> entries)
	{
		var fixedButtons = parentId is null ? 2 : 3;
		var grid = DeckLayout.Fit(fixedButtons + entries.Count);

		var cells = grid.Columns * grid.Rows;
		var pageId = id;
		var pageParent = parentId;
		var number = 1;
		IEnumerable<Entry> rest = entries;

		while (true)
		{
			var widgets = new List<VirtualWidgetDescriptor>();
			widgets.Add(Button(pageId, grid, "exit", widgets.Count, DeckLayout.Label(_labels.Deck.Exit), new TrackTap(Exit: true)));
			if (pageParent is not null)
			{
				widgets.Add(Button(pageId, grid, "back", widgets.Count, DeckLayout.Label(_labels.Deck.Back), new TrackTap(Open: pageParent)));
			}

			widgets.Add(Button(pageId, grid, "articulations", widgets.Count, ArticulationsLink(), new TrackTap(Articulations: true)));

			var left = rest.Count();
			var fits = left <= cells - widgets.Count ? left : cells - widgets.Count - 1;
			foreach (var entry in rest.Take(fits))
			{
				widgets.Add(Button(pageId, grid, entry.Key, widgets.Count, Track(entry), entry.Tap));
				if (entry.Tap.Open is { } child && pageId != id)
				{
					_taps[(child, "back")] = new TrackTap(Open: pageId);
				}
			}

			rest = rest.Skip(fits).ToList();
			var nextId = $"{id}-p{number + 1}";
			if (rest.Any())
			{
				widgets.Add(Button(pageId, grid, "more", widgets.Count, DeckLayout.Label(_labels.Deck.More), new TrackTap(Open: nextId)));
			}

			_pages[pageId] = new Page(number == 1 ? name : $"{name} ({number})", grid, widgets);
			if (!rest.Any())
			{
				return;
			}

			pageParent = pageId;
			pageId = nextId;
			number++;
		}
	}

	private VirtualWidgetDescriptor Button(string pageId, (int Columns, int Rows) grid, string key, int cell, Dictionary<string, object> data, TrackTap tap)
	{
		_taps[(pageId, key)] = tap;
		return DeckLayout.Button(key, grid, cell, data);
	}

	private Dictionary<string, object> Track(Entry entry)
	{
		var data = DeckLayout.Label(entry.Label);
		if (entry.IconId is { } iconId)
		{
			data["icon"] = new { type = "icon-pack", reference = iconId };
			data["iconDisplay"] = new { zoom = 55, offsetY = -15 };
			data["labelPosition"] = "bottom";
		}

		if (entry.Color is { } rgb)
		{
			data.Colored(rgb);
		}

		return entry.Tap.Select is { } handle && handle == Selection?.Handle ? data.Selected() : data;
	}

	private Dictionary<string, object> ArticulationsLink()
	{
		var color = Selection is { } selection ? Tracks.FirstOrDefault(track => track.Handle == selection.Handle)?.Color : null;
		return DeckLayout.Headed(_labels.Articulations, "#ffffff", LinkHeadingSize, Selection?.Name, color is { } rgb ? DeckLayout.Hex(rgb) : "#ffffff", LinkNameSize);
	}
}
