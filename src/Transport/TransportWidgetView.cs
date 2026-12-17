using MacroDeck.Localization;
using MacroDeck.Ui.Components;
using MacroDeck.Ui.Dsl;
using MacroDeck.Ui.Runtime;

namespace EcleDeck.Transport;

internal enum TransportButton
{
	Start,
	Stop,
	Play,
	Record,
	Loop,
	Tracks,
	Articulations,
	OpenLastProject,
}

internal sealed record TransportView(
	bool Connected,
	bool Playing,
	bool Recording,
	bool Loop,
	string? Track,
	string? TrackColor,
	string? Articulation,
	string? LastProject = null,
	bool Opening = false)
{
	public static TransportView Disconnected { get; } = new(false, false, false, false, null, null, null);

	public bool CanReopen => !Connected && LastProject is not null;
}

internal static class TransportWidgetView
{
	private const string Surface = "#1c1c1e";
	private const string Key = "#2c2c2e";
	private const string Glyph = "#e5e5ea";
	private const string Muted = "#8e8e93";
	private const string RecordRed = "#ff453a";

	private const double Gap = 0.05;

	private sealed record Lit(string Background, string Border);

	private static readonly Lit Playing = new("#1f5130", "#34c759");
	private static readonly Lit Recording = new("#5a1f1f", RecordRed);
	private static readonly Lit Looping = new("#5c4a14", "#ffd60a");
	private static readonly Lit Reopening = new("#15324f", "#0a84ff");

	private static readonly UiSize GlyphSize = UiSize.Capped(0.26, 31);
	private static readonly UiSize LabelGlyphSize = UiSize.Capped(0.16, 19);
	private static readonly UiLength StopSize = UiLength.Capped(0.19, 23);
	private static readonly UiLength RecordSize = UiLength.Capped(0.22, 26);
	private static readonly UiSize LabelSize = UiSize.Capped(0.11, 13);
	private static readonly UiSize TrackSize = UiSize.Capped(0.13, 24);
	private static readonly UiSize ArticulationSize = UiSize.Capped(0.1, 17);
	private static readonly UiSize ReopenHeight = UiSize.Capped(0.3, 44);
	private static readonly UiSize ReopenInset = UiSize.Capped(0.06, 12);

	public static UiElement Build(UiState<TransportView> view, Action<TransportButton> press, UiSize safeArea) =>
		new UiResponsive
		{
			Key = "transport",
			Default = Narrow() with { Background = Surface, Padding = safeArea },
			Variants =
			[
				new UiResponsiveVariant { MinWidth = 2, MinHeight = 2, Content = Tall(view, press) with { Background = Surface, Padding = safeArea } },
				new UiResponsiveVariant { MinWidth = 3, Content = Row(view, press) with { Background = Surface, Padding = safeArea } },
				new UiResponsiveVariant { MinWidth = 2, Content = TwoRows(view, press) with { Background = Surface, Padding = safeArea } },
			],
		};

	private static UiStack Narrow() =>
		new UiStack
		{
			Key = "narrow",
			Justify = UiComponentJustify.Center,
			Align = UiComponentAlignments.Center,
			Gap = Gap,
			Children =
			[
				new UiIcon { Key = "icon", Icon = "arrow-right", Size = GlyphSize, Color = Muted },
				new UiTextRun { Key = "hint", Text = Strings.Transport.Widen(), Size = LabelSize, Color = Muted, Align = UiComponentAlignments.Center, MaxLines = 2, Wrap = true },
			],
		};

	private static UiStack Tall(UiState<TransportView> view, Action<TransportButton> press) =>
		Column("tall", fill: false, children:
		[
			new UiStack
			{
				Key = "header",
				Justify = UiComponentJustify.Center,
				Align = UiComponentAlignments.Center,
				Children =
				[
					WhenConnected(view, new UiTextRun
					{
						Key = "track",
						Text = UiText.Optional(() => view.Value.Track is { } track ? UiText.Of(track) : Strings.Transport.NoTrack()),
						Color = UiValue.From(() => view.Value.TrackColor ?? Muted),
						Size = TrackSize,
						Weight = UiComponentTextWeights.SemiBold,
						MaxLines = 1,
					}),
					WhenConnected(view, new UiTextRun
					{
						Key = "articulation",
						Text = UiText.From(() => view.Value.Articulation ?? string.Empty),
						Color = Muted,
						Size = ArticulationSize,
						MaxLines = 1,
					}),
					Reopen(view, press),
				],
			},
			Transport(view, press),
			Navigation(view, press, labelled: true),
		]);

	private static UiWhen WhenConnected(UiState<TransportView> view, UiElement element) =>
		new() { Key = element.Key + "-when", Condition = () => view.Value.Connected, Content = () => element };

	private static UiWhen Reopen(UiState<TransportView> view, Action<TransportButton> press) =>
		new()
		{
			Key = "reopen-when",
			Condition = () => view.Value.CanReopen,
			Content = () => new UiStack
			{
				Key = "reopen-stack",
				Align = UiComponentAlignments.Stretch,
				Children =
				[
					new UiStack { Key = "reopen-inset", MainSize = Gap },
					ReopenButton(view, press),
				],
			},
		};

	private static UiButton ReopenButton(UiState<TransportView> view, Action<TransportButton> press) =>
		new()
		{
			Key = "reopen",
			MainSize = ReopenHeight,
			Direction = UiComponentDirections.Horizontal,
			Corner = UiComponentButtonCorners.Tile,
			Justify = UiComponentJustify.Start,
			Align = UiComponentAlignments.Center,
			Gap = 0.04,
			Background = Reopening.Background,
			BorderStyle = UiValue.From(() => view.Value.Opening ? UiComponentBorderStyles.Comet : UiComponentBorderStyles.Static),
			BorderColor = Reopening.Border,
			Events = [UiEventHandler.On(UiComponentEvents.Press, () => press(TransportButton.OpenLastProject))],
			Children =
			[
				new UiStack { Key = "inset", MainSize = ReopenInset },
				new UiIcon { Key = "icon", Icon = UiValue.From(() => view.Value.Opening ? "refresh" : "folder"), Size = LabelGlyphSize, Color = Glyph },
				new UiTextRun
				{
					Key = "label",
					Text = UiText.Optional(() => view.Value switch
					{
						{ LastProject: { } project, Opening: true } => Strings.Transport.Opening(LocalizedText.FromLiteral(project)),
						{ LastProject: { } project } => Strings.Transport.OpenProject(LocalizedText.FromLiteral(project)),
						_ => UiText.None(),
					}),
					Size = ArticulationSize,
					Weight = UiComponentTextWeights.SemiBold,
					Color = Glyph,
					MaxLines = 1,
				},
			],
		};

	private static UiStack Row(UiState<TransportView> view, Action<TransportButton> press) =>
		Line("row", fill: false, children: [.. TransportKeys(view, press), .. NavigationKeys(view, press, labelled: false)]);

	private static UiStack TwoRows(UiState<TransportView> view, Action<TransportButton> press) =>
		Column("rows", fill: false, children: [Transport(view, press), Navigation(view, press, labelled: true)]);

	private static UiStack Transport(UiState<TransportView> view, Action<TransportButton> press) => Line("keys", TransportKeys(view, press));

	private static UiStack Navigation(UiState<TransportView> view, Action<TransportButton> press, bool labelled) =>
		Line("navigation", NavigationKeys(view, press, labelled));

	private static IReadOnlyList<UiElement> TransportKeys(UiState<TransportView> view, Action<TransportButton> press) =>
	[
		Button(view, press, TransportButton.Start, null, new UiIcon { Key = "glyph", Icon = "arrow-left", Size = GlyphSize, Color = Ink(view, Glyph) }),
		Button(view, press, TransportButton.Stop, null, new UiModifier
		{
			Key = "glyph",
			Frame = new UiFrame { Width = StopSize, Height = StopSize },
			Child = new UiShape { Key = "square", Shape = UiComponentShapes.RoundedRectangle, CornerRadius = 0.03, Color = Ink(view, Glyph) },
		}),
		Button(view, press, TransportButton.Play, () => view.Value.Playing ? Playing : null, new UiIcon { Key = "glyph", Icon = "play", Size = GlyphSize, Color = Ink(view, Glyph) }),
		Button(view, press, TransportButton.Record, () => view.Value.Recording ? Recording : null, new UiModifier
		{
			Key = "glyph",
			Frame = new UiFrame { Width = RecordSize, Height = RecordSize },
			Child = new UiShape { Key = "dot", Shape = UiComponentShapes.Circle, Color = Ink(view, RecordRed) },
		}),
		Button(view, press, TransportButton.Loop, () => view.Value.Loop ? Looping : null, new UiIcon { Key = "glyph", Icon = "refresh", Size = GlyphSize, Color = Ink(view, Glyph) }),
	];

	private static IReadOnlyList<UiElement> NavigationKeys(UiState<TransportView> view, Action<TransportButton> press, bool labelled) =>
	[
		Button(view, press, TransportButton.Tracks, null, Glyphed(view, "layers", labelled ? Strings.Transport.Tracks() : null)),
		Button(view, press, TransportButton.Articulations, null, Glyphed(view, "music-note", labelled ? Strings.Transport.Articulations() : null)),
	];

	private static UiElement Glyphed(UiState<TransportView> view, string icon, LocalizedString? label) =>
		label is not { } text
			? new UiIcon { Key = "glyph", Icon = icon, Size = GlyphSize, Color = Ink(view, Glyph) }
			: new UiStack
			{
				Key = "glyph",
				Direction = UiComponentDirections.Horizontal,
				Justify = UiComponentJustify.Center,
				Align = UiComponentAlignments.Center,
				Gap = 0.03,
				Children =
				[
					new UiIcon { Key = "icon", Icon = icon, Size = LabelGlyphSize, Color = Ink(view, Glyph) },
					new UiTextRun { Key = "label", Text = text, Size = LabelSize, Color = Ink(view, Glyph), MaxLines = 1 },
				],
			};

	private static UiValue<string> Ink(UiState<TransportView> view, string color) => UiValue.From(() => view.Value.Connected ? color : Muted);

	private static UiButton Button(UiState<TransportView> view, Action<TransportButton> press, TransportButton button, Func<Lit?>? lit, UiElement glyph) =>
		new()
		{
			Key = button.ToString().ToLowerInvariant(),
			Fill = true,
			Corner = UiComponentButtonCorners.Tile,
			Justify = UiComponentJustify.Center,
			Align = UiComponentAlignments.Center,
			Background = UiValue.From(() => lit?.Invoke()?.Background ?? Key),
			BorderStyle = UiValue.Optional(() => lit?.Invoke() is null ? UiValue.None<string>() : UiValue.Of(UiComponentBorderStyles.Static)),
			BorderColor = UiValue.Optional(() => lit?.Invoke() is { } on ? UiValue.Of(on.Border) : UiValue.None<string>()),
			Events = [UiEventHandler.On(UiComponentEvents.Press, () => press(button))],
			Children = [glyph],
		};

	private static UiStack Line(string key, IReadOnlyList<UiElement> children, bool fill = true) =>
		Stack(key, UiComponentDirections.Horizontal, children, fill);

	private static UiStack Column(string key, IReadOnlyList<UiElement> children, bool fill = true) =>
		Stack(key, UiComponentDirections.Vertical, children, fill);

	private static UiStack Stack(string key, string direction, IReadOnlyList<UiElement> children, bool fill)
	{
		var stack = new UiStack { Key = key, Direction = direction, Gap = Gap, Children = children };
		return fill ? stack with { Fill = true } : stack;
	}
}
