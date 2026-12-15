using System.Globalization;
using System.Text.Json;

namespace EcleDeck.Actions;

internal static class ActionParameters
{
	public static string GetString(IReadOnlyDictionary<string, object> parameters, string name)
	{
		if (!parameters.TryGetValue(name, out var value))
		{
			return string.Empty;
		}

		var text = value switch
		{
			JsonElement { ValueKind: JsonValueKind.String } element => element.GetString(),
			JsonElement { ValueKind: JsonValueKind.Null or JsonValueKind.Undefined } => null,
			_ => Convert.ToString(value, CultureInfo.InvariantCulture),
		};

		return text?.Trim() ?? string.Empty;
	}
}
