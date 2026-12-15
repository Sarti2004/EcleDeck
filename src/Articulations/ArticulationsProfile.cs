using EcleDeck.Decks;
using EcleDeck.Eclectic;
using MacroDeck.Sdk.Profiles;

namespace EcleDeck.Articulations;

internal sealed record ArticulationTap(string? Select = null, int Index = -1, string? Open = null, bool Exit = false, bool Tracks = false);

internal sealed record ArticulationsProfileLabels(string NoTrack, string NoArticulations, string Tracks, DeckLabels Deck);

// The selected track and its articulations, as the profile shows them. Color is null when the track isn't listed.
internal sealed record ArticulationsSource(EclecticSelection? Track, int? Color, EclecticArticulations? Articulations);

internal sealed class ArticulationsProfile
{
	public const string RootPageId = "root";

	private const string MutedLabelColor = "#8a8a8a";
	private const int UnknownTrackColor = 0x808080;

	// The track tile names the track under a small link back to the tracks.
	private const int TrackHeadingSize = 10;
	private const int TrackNameSize = 12;

	// Articulation names run long ("Staccato straight mute"), so they are set smaller than the deck's default 14.
	private const int ArticulationFontSize = 12;

	// How much of the track color an articulation that isn't playing keeps.
	private const double InactiveShade = 0.33;

	private readonly Dictionary<string, Page> _pages = [];
	private readonly Dictionary<(string Page, string Widget), ArticulationTap> _taps = [];

	private ArticulationsProfile(ArticulationsSource source, ArticulationsProfileLabels labels)
	{
		Source = source;
		Labels = labels;
		AddPages(source.Articulations?.Names ?? []);
	}

	public ArticulationsSource Source { get; }

	public ArticulationsProfileLabels Labels { get; }

	private int TrackColor => Source.Color ?? UnknownTrackColor;

	public static ArticulationsProfile Build(ArticulationsSource source, ArticulationsProfileLabels labels) => new(source, labels);

	public bool HasPage(string pageId) => _pages.ContainsKey(pageId);

	public VirtualProfileDescriptor Describe(string pageId)
	{
		var page = _pages.GetValueOrDefault(pageId) ?? _pages[RootPageId];
		return DeckLayout.Profile(Labels.Deck.ProfileName, page.Grid, page.Name, page.Widgets);
	}

	public ArticulationTap? Tap(string pageId, string widgetId) => _taps.GetValueOrDefault((pageId, widgetId));

	private sealed record Page(string Name, (int Columns, int Rows) Grid, IReadOnlyList<VirtualWidgetDescriptor> Widgets);

	// Every page starts with Exit, then Back on later pages, then the track, which leads back to the tracks, as the tracks'
	// pages start with Exit, Back and their link here. Articulations that don't fit go on further pages, reached with More.
	private void AddPages(IReadOnlyList<string> names)
	{
		var title = Source.Track?.Name ?? Labels.NoTrack;
		var titleColor = Source.Track is null ? MutedLabelColor : DeckLayout.Hex(TrackColor);
		var grid = DeckLayout.Fit(2 + Math.Max(names.Count, 1));
		var cells = grid.Columns * grid.Rows;
		var pageId = RootPageId;
		string? previous = null;
		var number = 1;
		var shown = 0;

		while (true)
		{
			var widgets = new List<VirtualWidgetDescriptor>();
			void Add(string key, Dictionary<string, object> data, ArticulationTap? tap = null)
			{
				if (tap is not null)
				{
					_taps[(pageId, key)] = tap;
				}

				widgets.Add(DeckLayout.Button(key, grid, widgets.Count, data));
			}

			Add("exit", DeckLayout.Label(Labels.Deck.Exit), new ArticulationTap(Exit: true));
			if (previous is not null)
			{
				Add("back", DeckLayout.Label(Labels.Deck.Back), new ArticulationTap(Open: previous));
			}

			Add("track", DeckLayout.Headed(Labels.Tracks, MutedLabelColor, TrackHeadingSize, title, titleColor, TrackNameSize), new ArticulationTap(Tracks: true));

			if (Source.Track is not null && names.Count == 0)
			{
				Add("none", DeckLayout.Tile(Labels.NoArticulations, MutedLabelColor));
			}

			var room = cells - widgets.Count;
			var left = names.Count - shown;
			var fits = left <= room ? left : room - 1;
			for (var index = shown; index < shown + fits; index++)
			{
				Add($"articulation-{index}", Articulation(names[index], index), new ArticulationTap(Select: names[index], Index: index));
			}

			shown += fits;
			var nextId = $"{RootPageId}-p{number + 1}";
			if (shown < names.Count)
			{
				Add("more", DeckLayout.Label(Labels.Deck.More), new ArticulationTap(Open: nextId));
			}

			_pages[pageId] = new Page(number == 1 ? title : $"{title} ({number})", grid, widgets);
			if (shown >= names.Count)
			{
				return;
			}

			previous = pageId;
			pageId = nextId;
			number++;
		}
	}

	// The one that plays is lit in the track color and outlined; the others keep a shade of it.
	private Dictionary<string, object> Articulation(string name, int index)
	{
		var data = DeckLayout.Label(name);
		data["fontSize"] = ArticulationFontSize;
		if (index == Source.Articulations?.ActiveIndex)
		{
			data.Colored(TrackColor).Selected();
		}
		else
		{
			data["backgroundColor"] = DeckLayout.Hex(Shade(TrackColor));
			data["labelColor"] = "#ffffff";
		}

		return data;
	}

	private static int Shade(int rgb)
	{
		int Channel(int shift) => (int)(((rgb >> shift) & 0xFF) * InactiveShade) << shift;
		return Channel(16) | Channel(8) | Channel(0);
	}
}
