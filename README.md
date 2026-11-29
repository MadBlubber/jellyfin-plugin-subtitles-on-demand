<p align="center">
  <img src="logo.png" width="220" alt="Subtitles On Demand">
</p>

# Subtitles On Demand

**Download subtitles for what you watch, not everything you own.**

Subtitles On Demand is a native Jellyfin plugin that
automatically downloads missing subtitles when you start
watching a movie or TV episode.

Designed for large media libraries and streaming-based
collections, it avoids unnecessary background downloads
and helps preserve subtitle provider quotas.

## Features

- Automatic on-demand subtitle downloads
- Multiple preferred subtitle languages
- Support for multiple subtitle providers
- Individual daily provider budgets
- Automatic provider fallback
- Permanent subtitle storage
- Duplicate download prevention
- Configurable retry cooldown
- Live download statistics
- Playback preparation screen on compatible clients

## Supported providers

| Provider | Required integration |
|---|---|
| OpenSubtitles.com | Official Open Subtitles plugin |
| SubDL | Subbuzz |
| SubSource | Subbuzz |
| YIFY Subtitles | Subbuzz |

Provider accounts and API keys are managed through
their respective Jellyfin plugins.

## Development status

This project is currently under active development.

The plugin is being tested on Jellyfin 12.4 running
in Docker on Linux, with Jellyfin Web and Android TV.

Public installation packages are not yet available.

## Planned features

- Automatic audio-based subtitle synchronization
- Adaptive audio sampling
- Persistent audio analysis cache
- Intelligent subtitle release matching
- Automatic season prefetching
- Configurable language priority
- Dynamic playback preparation screen
- Provider quota notifications
- Built-in provider setup guide
- Cross-platform support

## Known limitations

- Playback preparation requires a compatible client
  with cinema mode enabled.
- Resumed playback may bypass the preparation screen.
- Download statistics represent local plugin budgets,
  not live provider account balances.
- Manually downloaded subtitles are not included
  in the plugin's download statistics.

## Credits

Built for the Jellyfin community.

This project is independent and is not officially
affiliated with Jellyfin.

## License

Copyright (c) 2026 MadBlubber

Subtitles On Demand is licensed under the
GNU General Public License v3.0 (GPL-3.0-only).

See the [LICENSE](LICENSE) file for details.
