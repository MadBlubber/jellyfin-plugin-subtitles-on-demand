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

> **Experimental v2 release**
>
> Version 2 introduces audio-based subtitle synchronization.
> Version 2.0.1.0 is packaged for Linux x64 only.
> Synchronization is disabled by default.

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
- Optional audio-based subtitle synchronization
- Local speech detection using Silero VAD
- Automatic subtitle offset and timing drift correction
- Adaptive audio sampling
- Persistent speech analysis cache
- Confidence-based synchronization decisions
- Automatic backup of original subtitles
- Synchronization history and retry cooldown
- Experimental dynamic playback preparation duration

## Requirements

- Jellyfin 12.4.0 or later, subject to API compatibility
- At least one supported subtitle provider
- Write access to media directories for permanent subtitle storage

Version 2.0.1.0 requires:

- Linux x64 (AMD64)
- Jellyfin-compatible FFmpeg and FFprobe
- Write access to Jellyfin's data directory

The packaged synchronization runtime is not currently
supported on Windows, macOS or ARM64.

Tested on Jellyfin running in Docker on Linux x64,
using Jellyfin Web and Android TV clients.

Synchronization runs locally without a separate
Python installation, Docker service or external AI API.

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

### Synchronization

- Enable or disable audio-based synchronization.
- Choose whether existing external subtitles are synchronized.
- Enable persistent speech analysis caching.
- Configure synchronization retry cooldown.
- Configure synchronization timeout.

Synchronization is optional and disabled by default.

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

## Audio-based subtitle synchronization

When enabled, the plugin analyzes short audio samples
from the movie using the Silero VAD speech detection model.

Detected speech is compared with subtitle timing to
estimate both constant offsets and progressive timing drift.

The plugin:

1. Selects audio sample positions across the movie.
2. Extracts and analyzes audio locally.
3. Calculates subtitle alignment and confidence.
4. Backs up the original subtitle before correcting it.
5. Updates the existing subtitle file in place.
6. Records the result to avoid unnecessary repeat analysis.

Subtitles that are already aligned or have insufficient
alignment confidence are left unchanged.

Speech analysis can be cached and reused for subsequent
subtitle synchronization attempts.

## Dynamic playback preparation

Compatible clients can receive a remote playback command
when subtitle preparation finishes, allowing the movie
to start without waiting for the full preparation video.

Remote intro advancement has been demonstrated on
Android TV. Completion-based advancement is experimental.

Unsupported clients retain the normal preparation duration.

## Known limitations

- Synchronization currently supports external UTF-8 SRT
  subtitles during compatible movie preparation.
- Embedded subtitle tracks are never modified.
- Synchronization analyzes the first audio track.
- Speech alignment cannot verify translation accuracy
  or detect incorrectly labelled subtitle languages.
- Low-confidence alignment results are left unchanged.
- Synchronization may time out on slow streaming sources.
- Automatic intro advancement is experimental.
- Concurrent preparation jobs may delay intro advancement.
- Jellyfin Web may require the full preparation duration.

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
- Improved subtitle release matching
- Automatic season prefetching
- Provider quota notifications
- Expanded cross-platform testing

## Credits

Built for the Jellyfin community.

Third-party components used for subtitle synchronization:

| Component | Version | License |
|---|---|---|
| [Silero VAD](https://github.com/snakers4/silero-vad) | 6.3 | MIT |
| [ONNX Runtime](https://github.com/microsoft/onnxruntime) | 1.23.2 | MIT |
| System.Numerics.Tensors | 9.0.0 | MIT |

Third-party licenses and notices are included in the
[licenses](licenses/) directory and distributed release packages.

This project is independent and is not officially
affiliated with Jellyfin or the supported subtitle providers.

## License

Copyright (c) 2026 MadBlubber

Subtitles On Demand is licensed under the
GNU General Public License v3.0 (GPL-3.0-only).

See the [LICENSE](LICENSE) file for details.
