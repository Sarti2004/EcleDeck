# My Plugin

A starter template for Macro Deck 3 plugins. It builds and runs as-is, and includes one working example of each common feature:

| Feature | File |
|---|---|
| Entry point and DI setup | [src/Program.cs](src/Program.cs) |
| Integration (actions, variables, config flow) | [src/PluginIntegration.cs](src/PluginIntegration.cs) |
| Example action with a parameter | [src/Actions/ShowGreetingAction.cs](src/Actions/ShowGreetingAction.cs) |
| Settings page (config flow) | [src/Integration/SettingsConfigFlow.cs](src/Integration/SettingsConfigFlow.cs) |
| Stored settings model | [src/PluginSettings.cs](src/PluginSettings.cs) |
| Localized strings | [src/Localization/Strings.resx](src/Localization/Strings.resx) |
| Plugin identity and permissions | [src/manifest.json](src/manifest.json) |
| Packaging targets | [src/macrodeck-build.json](src/macrodeck-build.json) |

## Starting a new plugin

1. Rename the project, replacing `MyPlugin` everywhere:
   - `src/MyPlugin.csproj` (the file name, `RootNamespace` and `UserSecretsId`)
   - the `namespace` / `using` lines in `src/**/*.cs`
   - the `MyPlugin.csproj` arguments in `src/macrodeck-build.json`
   - the `executable` paths (`runtimes/<rid>/MyPlugin.dll`) in `src/manifest.json`
2. Edit `src/manifest.json`: `id` (reverse-DNS, e.g. `com.yourname.your-plugin`), `name`, `version`, `description`, `homepage`, `repository` and `publisher`.
3. Keep only the `permissions` you use. The template uses `host:variables` and `host:config`. Other features need others, e.g. `events:publish` and `host:event-bindings` for triggers, `host:messaging` for the plugin message channel.
4. Replace `src/Assets/icon.svg` and `src/Assets/icon.png`.
5. Update `LICENSE` and this README.
6. Delete the example action, variable and setting you don't need.

## Adding things

- **An action**: add a class implementing `IActionDefinition` under `src/Actions/`, then add it to the `_actions` list in `PluginIntegration`.
- **A variable**: add a `VariableDefinition` to `PluginVariables`, and handle its id in `ReadAsync` (and `SetValueAsync` if it is writable).
- **A setting**: add a key to `PluginSettings.Keys` (and to `Keys.All`), a property to the record, and a field in `SettingsConfigFlow.BuildSettingsStep`.
- **A string**: add a `<data>` entry to `Strings.resx`. A dotted key becomes a nested class: `Actions.ShowGreeting.Name` is `Strings.Actions.ShowGreeting.Name()`.
- **Assets shipped with the plugin**: add a `<Content … CopyToOutputDirectory="PreserveNewest" />` item in the `.csproj`, and list the file under `include` in `macrodeck-build.json`.
- **Other capabilities** (events, issues, folder views, widgets, custom UI): implement the matching provider interface from `MacroDeck.Sdk` (`IEventProvider`, `IIntegrationIssueProvider`, `IFolderViewProvider`, `IWidgetTypeProvider`, `IUiProvider`, `IUiConfigFlowProvider`, …) on `PluginIntegration`.

## Building and running

```sh
dotnet tool restore
dotnet build src/MyPlugin.csproj
```

To debug against a running Macro Deck, start the **Macro Deck - Real Host** launch profile ([src/Properties/launchSettings.json](src/Properties/launchSettings.json)). The plugin registers itself with the host at `http://127.0.0.1:8193`, and the credentials it receives are stored in `src/.macrodeck-dev-state/`, which is git-ignored.

## Building against a local SDK build

Every Macro Deck package version comes from `MacroDeckSdkVersion` in [Directory.Packages.props](Directory.Packages.props). To build against SDK packages you packed locally, put them in `local-feed/` (git-ignored) as a NuGet source and run:

```sh
dotnet build src/MyPlugin.csproj -p:MacroDeckSdkVersion=<version>
```

## Releasing

Publishing a GitHub release runs [.github/workflows/release.yml](.github/workflows/release.yml), which builds the targets in `src/macrodeck-build.json` and publishes the plugin using the release tag as the version and the release notes as the changelog.

## License

MIT License. See [LICENSE](LICENSE).
