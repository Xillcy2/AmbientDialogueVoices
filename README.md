# Ambient Dialogue Voices for Meitou

[Install from Steam Workshop](https://steamcommunity.com/sharedfiles/filedetails/?id=3854042799)

Nearby NPC and squad speech bubbles can play a matching voice clip. The first English pack covers 16 lines found in the game’s dialogue log. It includes a male and a female rendition of each line. The game plays local WAV files.

Requires the newest Meitou. Built for 0.27.1-nightly.20261210.2.

Play as usual. In a town, keep the camera near street level. Nearby NPCs and squadmates speak automatically whenever they say one of the included lines. If no natural voice has played, an available nearby character can greet you once after about six seconds of unpaused play. The greeting waits during conversations and nearby combat.

**Settings → Mods → Ambient Dialogue Voices** lets you change volume, range and automatic playback. The first pass uses a 18-metre radius around the camera focus. A voice gets quieter toward that radius, and Meitou pans it at the character. Only one ambient voice plays at a time, spaced at least 4.5 seconds apart. A speaker waits 12 seconds before another line and a phrase waits 28 seconds before repeating. The mod yields to conversations and pauses. It checks for changes to the speech-bubble list, with a character scan only when a new matching line can play.

## Adding voice packs

Put WAVs anywhere inside the mod folder and add a file under `packs/` with the same JSON structure as `voices.json`. Each entry maps a whole rendered phrase to one or more clips. Paths are relative to the mod folder, and each clip records its duration in seconds. Supply 16-bit PCM WAV files. The English prototype recognizes the same phrase with differences in case or final punctuation. For a localized voice pack, add rows using phrases as rendered in that game language. Packs loaded later override matching phrases.

The prototype uses Piper to prerender the LJSpeech and Norman voices. Both use public-domain training sources and are listed as public domain in Piper’s licensing guide. Audio was rendered as mono 22,050 Hz 16-bit PCM WAV with a short fade-in. [Voice licenses and credits](https://github.com/OHF-Voice/piper1-gpl/blob/main/docs/COMMERCIAL_USE.md)


## Listen to a few clips

- [Good day! · Norman](https://raw.githubusercontent.com/Xillcy2/AmbientDialogueVoices/main/voices/norman/good-day.wav)
- [Thank you. · LJSpeech](https://raw.githubusercontent.com/Xillcy2/AmbientDialogueVoices/main/voices/ljspeech/thank-you.wav)
- [What a nice breeze. · LJSpeech](https://raw.githubusercontent.com/Xillcy2/AmbientDialogueVoices/main/voices/ljspeech/nice-breeze.wav)

These are the actual WAV assets used by the mod. Meitou applies the in-game spatial mix.

## Build

Use the .NET 11 SDK and the newest Meitou install. Run `dotnet build -c Release -p:GameDir=<Meitou-directory>`. Package `AmbientDialogueVoices.dll` with the included `.mod`, `meitou.json`, `voices.json`, and `voices/`. The clips are already built. To re-render them, put the two Piper voice models and JSON configs in `models/`, install `piper-tts`, ensure FFmpeg is on PATH, then run `python render.py`.

## Developer diagnostics

When testing a voice pack, **F10 → Ambient voices: audition** plays a sample, and **Ambient voices: status** reports matches, queued plays, and peak scan time. Match count includes lines skipped by the playback rules.
