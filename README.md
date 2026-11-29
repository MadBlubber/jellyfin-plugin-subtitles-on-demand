<p align="center">
  <img src="logo.png" width="220" alt="Subtitles On Demand">
</p>

# Subtitles On Demand

**Download subtitles for what you watch, not everything you own.**

![License](https://img.shields.io/github/license/MadBlubber/jellyfin-plugin-subtitles-on-demand)
![Release](https://img.shields.io/github/v/release/MadBlubber/jellyfin-plugin-subtitles-on-demand?include_prereleases)
![Build](https://github.com/MadBlubber/jellyfin-plugin-subtitles-on-demand/actions/workflows/build.yml/badge.svg)

Subtitles On Demand is a native Jellyfin plugin that
automatically downloads missing subtitles when you start
watching a movie or TV episode.

Designed for large media libraries and streaming-based
collections, it avoids unnecessary background downloads
and helps preserve subtitle provider quotas.

## Features

- Automatic on-demand subtitle downloads
- Support for movies and TV series
- Dynamic language selection using Jellyfin's language catalogue
- Configurable subtitle language priority
- Embedded and external subtitle detection
- Multiple subtitle providers
- Automatic provider detection and fallback
- Individual daily provider budgets
- Permanent subtitle storage
- Duplicate download prevention
- Configurable retry cooldown
- Subtitle candidate language metadata validation
- Live download statistics
- Built-in provider setup guides
- Playback preparation screen on compatible clients

## Requirements

- Jellyfin 12.4.0 or later, subject to API compatibility
- At least one supported subtitle provider
- Write access to media directories for permanent subtitle storage

Currently tested on Jellyfin running in Docker on Linux,
using Jellyfin Web and Android TV clients.

## Installation

1. Open the Jellyfin administration dashboard.
2. Navigate to Plugins and open Repositories.
3. Add a new repository.

Repository name:

    Subtitles On Demand

Repository URL:

    https://raw.githubusercontent.com/MadBlubber/jellyfin-plugin-subtitles-on-demand/main/manifest.json

4. Save the repository.
5. Open the plugin catalogue.
6. Find Subtitles On Demand in the Subtitles category.
7. Install the plugin.
8. Restart Jellyfin.

Future releases will be distributed through the same repository.

## Supported providers

| Provider | Required integration |
|---|---|
| OpenSubtitles.com | Official Open Subtitles plugin |
| SubDL | Subbuzz |
| SubSource | Subbuzz |
| YIFY Subtitles | Subbuzz |

Provider accounts and API keys are managed through
their respective Jellyfin plugins.

Subtitles On Demand detects supported provider
configurations automatically.

See the Setup & guides tab in the plugin settings
for detailed provider installation instructions.

## Getting started

After installing the plugin:

1. Open the Subtitles On Demand settings.
2. Install and configure your preferred subtitle providers.
3. Select your preferred subtitle languages.
4. Arrange the languages in your preferred priority order.
5. Review the daily provider budgets.
6. Enable automatic subtitle downloads.
7. Save your settings.

Automatic downloads are disabled by default on new installations.

For strictly on-demand downloading, disable Jellyfin's
scheduled missing subtitle download task and review
the automatic subtitle download settings of your media libraries.

Manual subtitle searches remain available.

## Configuration

### General

- Enable or disable automatic downloads.
- Enable downloads for movies and TV series independently.
- Add, remove and prioritize subtitle languages.
- View combined daily download statistics.

### Advanced

- Configure subtitle download behaviour.
- Enable or disable embedded subtitle detection.
- Configure playback preparation.
- Set individual provider budgets.
- Configure retry cooldown.
- Enable dry-run mode for testing.

### Setup & guides

- View detected subtitle providers.
- Review provider configuration status.
- Access provider installation and configuration instructions.

## How it works

When playback is requested or detected, the plugin checks
whether the selected subtitle languages are already available.

Missing languages are searched independently, in the
configured priority order, subject to provider budgets
and retry cooldowns.

Compatible movie playback clients can display a short
preparation screen while the plugin checks and downloads
missing subtitles.

Downloaded subtitles are stored permanently when enabled,
so they can be reused during future playback.

## Known limitations

- Playback preparation requires a compatible client
  with custom cinema intros enabled.
- Resumed playback and TV episodes may bypass the
  preparation screen.
- Subtitle downloads may finish after playback has started.
  Restarting playback may be necessary to access new subtitles.
- Download statistics represent local plugin budgets,
  not live provider account balances.
- Manually downloaded subtitles are not included
  in the plugin's download statistics.
- Failed download attempts may consume local budget.
- Provider configuration status does not guarantee
  that the provider is reachable or operational.
- Subtitle accuracy, translation quality, language metadata
  and synchronization depend on the original subtitle upload.
- Embedded subtitle detection depends on the availability
  of media stream information.
- Compatibility with other Jellyfin versions and
  operating systems has not been fully tested.

## Development status

This project is currently in public alpha development.

Feedback, bug reports and feature requests are welcome.

Please report issues through the GitHub Issues page.
Remove any API keys, passwords and private information
before sharing logs.

## Planned features

- Automatic audio-based subtitle synchronization
- Adaptive audio sampling
- Persistent audio analysis cache
- Improved subtitle release matching
- Automatic season prefetching
- Dynamic playback preparation screen
- Provider quota notifications
- Expanded cross-platform testing

## Credits

Built for the Jellyfin community.

This project is independent and is not officially
affiliated with Jellyfin or the supported subtitle providers.

## License

Copyright (c) 2026 MadBlubber

Subtitles On Demand is licensed under the
GNU General Public License v3.0 (GPL-3.0-only).

See the [LICENSE](LICENSE) file for details.
