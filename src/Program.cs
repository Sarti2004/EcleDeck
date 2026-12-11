using MacroDeck.Plugin.Hosting;
using MacroDeck.Plugin.Serilog;
using MyPlugin;

// Identity, description and icon are not set here: they come from manifest.json at the content root.
var builder = MacroDeckPlugin.CreatePlugin(args);

// Register your own services here (builder.Services.AddSingleton<...>()); PluginIntegration gets them
// through its constructor.

var plugin = builder
	.UseMacroDeckLogging()
	.UseLocalization(Strings.LocalizationCatalog)
	.RegisterIntegration<PluginIntegration>()
	.Build();

await plugin.RunAsync();
