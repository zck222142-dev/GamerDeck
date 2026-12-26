# GamerDeck

A gaming buddy for Windows. It will watch your game, listen, take notes and talk back.

## Works now (v0.5)

- Push to talk (F8 by default): your speech is turned into text on your PC by Gemma 4 E2B

- Chat with a free model on your PC or with Claude, with replies read aloud in a Windows voice
- **Look at my game:** sends one picture from your capture card with your message
- Notes saved per game, compressed
- Web search
- Inputs with level bars, mutes and keybinds
- Installer and one-press updates

## Set up the brain

**Free, on your PC (the default)**

1. On the **SETUP** tab press **Install Ollama** (skip this if you already have it).
2. Pick a model and press **Download model**.

**Claude (paid)**

Get an API key at <https://platform.claude.com>, paste it into **SETUP** and press **Save key**.

To talk, hold **F8**, speak and let go. Change the key or mic on the **SETUP** tab.

## Not built yet

- Writing down what the game says
- Watching all the time and pausing in cutscenes

## What leaves your PC

With the on-PC brain, your chat, notes and pictures stay on your PC. It cannot search the web.

With Claude, your chat, notes for the current game and any picture you include go to Anthropic.

The app asks GitHub for updates. Push-to-talk audio goes only to Ollama on your PC and is not saved.

## Install

1. Open the [latest release](https://github.com/zck222142-dev/GamerDeck/releases/latest).
2. Download **GamerDeck-Setup.exe** and run it.
3. To update later, press **Update now** inside the app.

Settings are kept in `%APPDATA%\GamerDeck`.

Copyright © 2026 Referee_Kenobi
