# Barotrauma Poker Plugin

This repository builds off of a base template used by most Barotrauma plugins. (https://github.com/FakeFishGames/BaseBaroPlugin/tree/master)

This mod adds a fully functional poker table to shops around Europa! Buy a table, place it (right click+e), and gather the crew for a game of Texas Hold'em.

### Code Layout

This is for my sanity, but these are the files and purposes in the mod

- ClientProject->ClientSource == Code used only by clients in multiplayer games
    - Audio
        - PokerTableSounds.cs == Handlers for playing card sounds on a client during games
    - UI
        - PokerCardSprites.cs == Helper functions for building card sprite images
        - PokerCardView.cs == Animation and image building functions for cards
        - PokerSeatView.cs == Helper functions for building/updating seats at a table
    - PluginClient.cs == Handlers for messages received by clients from the server
    - PokerTable.Client.cs == Functions called by client network handlers to update UI/client state when events happen during a game
- ContentPackageBuilder->Content == Static assets used by mod
- ServerProject->ServerSource == Code used only by the server in multiplayer games
    - PluginServer.cs == Handlers for messages received by the server from clients
- SharedProject->SharedSource == Code that is used by both the client and server
    - Poker == Class/Object definitions for cards,decks,seats,tables,network messages, etc
    - Plugin.cs == Entry point and loading function for mod
    - PokerTable.cs == Game logic split into parts depending on if the process is a client or server

### Credits & Asset Licenses

Unless otherwise noted, the original Poker mod source code in this repository is governed by the repository's `LICENSE` file. Third-party and generated assets/code below remain subject to their respective terms:

* **Plugin Template & Build Scaffolding**: Based on [FakeFishGames/BaseBaroPlugin](https://github.com/FakeFishGames/BaseBaroPlugin) by FakeFish / Undertow Games.
* **Sound Effects** (`ContentPackageBuilder/Content/audio/deal.ogg`, `fold.ogg`, `reveal.ogg`): Sourced from [Pixabay](https://pixabay.com/sound-effects/search/card/) under the [Pixabay Content License](https://pixabay.com/service/license-summary/) (royalty-free). These files are bundled solely as in-game assets for this mod and are **not** re-licensed under this repository's code license.
* **Image Assets** (`ContentPackageBuilder/Content/images/cards_atlas.png`, `table.png`, `table_ui.png`): Generated using Google Gemini during development.
* **Barotrauma**: Barotrauma is © FakeFish / Undertow Games, published by Daedalic Entertainment. This is an unofficial mod and is not affiliated with or endorsed by the game's developers or publisher.