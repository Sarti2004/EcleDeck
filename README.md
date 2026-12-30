<a href="https://macro-deck.app/store/com.sarti2004.ecledeck"><img alt="Open in the Macro Deck Store" src="https://assets.macro-deck.app/branding/Open%20in%20the%20Macro%20Deck%20Store%20Badge%20Dark.png" align="right" height="56"></a>

# EcleDeck

An unofficial Macro Deck 3 plugin for the [ECLECTIC](https://www.orchestraltools.com/eclectic) DAW with ready-to-use tracks and articulation profiles. 

## Actions

| | |
|---|---|
| **Run command** | Runs any command palette command. |
| **Open last project** |  |
| **Set output device** | Switches ECLECTIC's audio output device. Fill in **Switch back to** to toggle between two devices. |
| **Show tracks** | Switches the deck to the **ECLECTIC** profile, showing a button per track in the track's color. A tap selects the track; a long press opens its articulations. |
| **Show articulations** | Switches the deck to the **ECLECTIC** profile, showing a button per articulation of the selected track. A tap switches the instrument to it, as a click in the track inspector does. (Needs an [articulation map](https://api.orchestral.tools/eclectic-helpdesk/#/midi-editing/articulations/articulation-maps)) |

## Eclectic Transport widget 

Start, stop, play, record and loop, buttons plus **Tracks** and **Articulations**, which switch the deck it's on to that view of the ECLECTIC profile.

## Events

**Eclectic event** - Add it as an event trigger and pick any of Eclectic's [events](https://api.orchestral.tools/docs/eclectic-http-api/#events) by name. The event's arguments are available to the actions it runs, e.g. `{{ event.event_name }}`. 
Use it to switch profile/folder or run actions when a specific event occurs in Eclectic (e.g., when recording starts/stops).

## Variables

`eclectic_active_track` - The selected track's name, empty when none is selected. 

`eclectic_active_articulation` - The articulation the selected track plays, empty when it has none. 

`eclectic_playing`, `eclectic_recording`, `eclectic_loop` - The transport and cycle state. 

Note: Due to Api limitation tracks hidden or inside a collapsed folder can't be reached.

## Settings

**Show folders** (on by default) - Off, the tracks view lists every track on one page, without folder buttons.

## License

MIT License. See [LICENSE](LICENSE).

## Disclaimer

This project is an independent third-party plugin and is not affiliated with, endorsed by, sponsored by, or otherwise associated with Orchestral Tools GmbH.

Eclectic and Orchestral Tools are trademarks of Orchestral Tools GmbH. All product names, trademarks, and registered trademarks are the property of their respective owners.
