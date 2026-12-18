using EcleDeck;
using EcleDeck.Eclectic;
using MacroDeck.Plugin.Hosting;
using MacroDeck.Plugin.Serilog;
using Microsoft.Extensions.DependencyInjection;

var builder = MacroDeckPlugin.CreatePlugin(args);

builder.Services.AddSingleton<EclecticApi>();
builder.Services.AddSingleton<EclecticEvents>();
builder.Services.AddSingleton<EclecticState>();

var plugin = builder
	.UseMacroDeckLogging()
	.UseLocalization(Strings.LocalizationCatalog)
	.RegisterIntegration<PluginIntegration>()
	.Build();

await plugin.RunAsync();
