using System.Text.Json;
using MacroDeck.Sdk.Profiles;

namespace EcleDeck.Decks;

internal sealed record DeckLabels(string ProfileName, string Back, string More, string Exit);

internal static class DeckLayout
{
	public const string ProfileId = "eclectic";

	private const string ActionButton = "ActionButton";
	private const string TileColor = "#1a1a1a";
	private const string SelectedBorderColor = "#ffffff";

	private const int HeadingY = 10;
	private const int NameY = 76;

	// Same as in Midi Router
	private static readonly (int Columns, int Rows)[] Grids = [(6, 4), (7, 5), (8, 6)];

	public static (int Columns, int Rows) Fit(int buttons)
	{
		var grid = Array.Find(Grids, g => buttons <= g.Columns * g.Rows);
		return grid == default ? Grids[^1] : grid;
	}

	public static Dictionary<string, object> Label(string label) => new() { ["label"] = label };

	public static Dictionary<string, object> Tile(string label, string labelColor)
	{
		var data = Label(label);
		data["backgroundColor"] = TileColor;
		data["labelColor"] = labelColor;
		return data;
	}

	public static Dictionary<string, object> Colored(this Dictionary<string, object> data, int rgb)
	{
		data["backgroundColor"] = Hex(rgb);
		data["labelColor"] = IsLight(rgb) ? "#000000" : "#ffffff";
		return data;
	}

	public static Dictionary<string, object> Selected(this Dictionary<string, object> data)
	{
		data["border"] = new { style = "static", color = SelectedBorderColor };
		return data;
	}

	public static Dictionary<string, object> Headed(string heading, string headingColor, int headingSize, string? name, string nameColor, int nameSize)
	{
		var data = Tile(heading, headingColor);
		data["fontSize"] = headingSize;
		if (name is not null)
		{
			data["labelY"] = HeadingY;
			data["extraLabels"] = new[] { new { label = name, labelColor = nameColor, fontSize = nameSize, labelX = 50, labelY = NameY } };
		}

		return data;
	}

	public static VirtualWidgetDescriptor Button(string key, (int Columns, int Rows) grid, int cell, Dictionary<string, object> data) =>
		new(key, ActionButton, cell % grid.Columns, cell / grid.Columns, 1, 1, JsonSerializer.Serialize(data));

	public static VirtualProfileDescriptor Profile(string name, (int Columns, int Rows) grid, string folderName, IReadOnlyList<VirtualWidgetDescriptor> widgets) =>
		new(ProfileId, name, ProfileLayout.Grid(grid.Rows, grid.Columns), [new VirtualFolderDescriptor("main", folderName, widgets)]);

	public static string Hex(int rgb) => $"#{rgb & 0xFFFFFF:x6}";

	private static bool IsLight(int rgb) => (((rgb >> 16) & 0xFF) * 299) + (((rgb >> 8) & 0xFF) * 587) + ((rgb & 0xFF) * 114) > 150_000;
}
