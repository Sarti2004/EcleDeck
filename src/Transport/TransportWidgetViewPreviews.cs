using MacroDeck.Ui.Dsl;
using MacroDeck.Ui.Previews;
using MacroDeck.Ui.Runtime;
using MacroDeck.Ui.Widgets;

namespace EcleDeck.Transport;

internal static class TransportWidgetViewPreviews
{
	[UiPreview("Stopped", Profile = UiPreviewProfiles.Widget)]
	public static UiElement Stopped() => Build(new TransportView(true, false, false, false, "Viola (C2-D5)", "#8ee225", "Pizzicato"));

	[UiPreview("Playing in a loop", Profile = UiPreviewProfiles.Widget)]
	public static UiElement Playing() => Build(new TransportView(true, true, false, true, "Trumpet (G2-C5)", "#c0ff6e", "Staccato short"));

	[UiPreview("Recording", Profile = UiPreviewProfiles.Widget)]
	public static UiElement Recording() => Build(new TransportView(true, true, true, false, "Flute (C3-C6)", "#e57942", null));

	[UiPreview("ECLECTIC closed", Profile = UiPreviewProfiles.Widget)]
	public static UiElement Closed() => Build(TransportView.Disconnected);

	private static UiElement Build(TransportView view) =>
		TransportWidgetView.Build(new UiState<TransportView>(view), _ => { }, UiWidgetSafeArea.For(UiWidgetSafeArea.DefaultCornerRadius));
}
