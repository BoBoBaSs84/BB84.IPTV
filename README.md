# BB84.IPTV

[![Build](https://github.com/BoBoBaSs84/BB84.IPTV/actions/workflows/build.yml/badge.svg)](https://github.com/BoBoBaSs84/BB84.IPTV/actions/workflows/build.yml)
[![Pages](https://github.com/BoBoBaSs84/BB84.IPTV/actions/workflows/pages/pages-build-deployment/badge.svg)](https://github.com/BoBoBaSs84/BB84.IPTV/actions/workflows/pages/pages-build-deployment)
[![CodeQL](https://github.com/BoBoBaSs84/BB84.IPTV/actions/workflows/github-code-scanning/codeql/badge.svg)](https://github.com/BoBoBaSs84/BB84.IPTV/actions/workflows/github-code-scanning/codeql)
[![Dependabot Updates](https://github.com/BoBoBaSs84/BB84.IPTV/actions/workflows/dependabot/dependabot-updates/badge.svg)](https://github.com/BoBoBaSs84/BB84.IPTV/actions/workflows/dependabot/dependabot-updates)

[![.NET](https://img.shields.io/badge/net10.0-5C2D91?logo=.NET&labelColor=gray)](https://github.com/BoBoBaSs84/BB84.IPTV)
[![C#](https://img.shields.io/badge/C%23-14.0-239120)](https://github.com/BoBoBaSs84/BB84.IPTV)
[![Issues](https://img.shields.io/github/issues/BoBoBaSs84/BB84.IPTV)](https://github.com/BoBoBaSs84/BB84.IPTV/issues)
[![Commit](https://img.shields.io/github/last-commit/BoBoBaSs84/BB84.IPTV)](https://github.com/BoBoBaSs84/BB84.IPTV/commit/main)
[![Size](https://img.shields.io/github/repo-size/BoBoBaSs84/BB84.IPTV)](https://github.com/BoBoBaSs84/BB84.IPTV)
[![License: MIT](https://img.shields.io/badge/License-MIT-yellow.svg)](LICENSE)
[![Release](https://img.shields.io/github/v/release/BoBoBaSs84/BB84.IPTV?include_prereleases)](https://github.com/BoBoBaSs84/BB84.IPTV/releases)

A desktop application to view, create, edit and merge IPTV playlists (M3U). Channel data comes from the public [iptv-org API](https://github.com/iptv-org/api), is stored in a local SQLite database and can be combined with your own custom channels. The app can also generate a `channels.xml` for [iptv-org/epg](https://github.com/iptv-org/epg#usage), so that your custom channel list gets matching program guide data.

The application is a cross-platform AvaloniaUI app and runs on Windows, Linux and macOS. SQLite is the single store for catalog data, playlists, custom channels, guide mappings and logo cache metadata.

## Screenshots

|                                                                             |                                                                              |
| --------------------------------------------------------------------------- | ---------------------------------------------------------------------------- |
| ![The playlist editor](docs/images/playlists.png)<br>Playlist editor        | ![The channel catalog](docs/images/channels.png)<br>Channel catalog          |
| ![The merge screen](docs/images/merge.png)<br>Merge playlists               | ![The guide mapping screen](docs/images/guide.png)<br>`channels.xml` mapping |
| ![The database screen](docs/images/database.png)<br>Database and logo cache | ![The settings screen](docs/images/settings.png)<br>Settings                 |

## Features

Every grid sorts by a click on a column header, and its columns can be resized. A paged grid sorts the page it shows.

### Playlists

- Create, rename, delete, import and export playlists; they live in the database, M3U is the import and export format.
- Entry grid with add, remove, reorder and inline editing of title, group, `tvg-id`, `tvg-name` and URL, including dirty tracking and validation.
- Multi-select (Ctrl/Shift click, Ctrl+A) to edit, remove or move several entries at once. A bulk edit writes only the fields you change, and sets or removes one additional `#EXTINF` attribute (e.g. `catchup`) on every selected entry; the selection moves as one block, up, down or to a position.
- The M3U serializer keeps unknown `#EXTINF` attributes and directives such as `#EXTVLCOPT`, so an import → database → export round trip loses neither entries nor metadata.
- The playlist header (`url-tvg`, cache, deinterlace, refresh) is preserved.

### Channel catalog and custom channels

- Searchable, filterable catalog over the imported channels with their streams and logos (country, language, category, NSFW flag).
- Catalog channels are added to a playlist one by one or all results at once. An entry keeps the iptv-org `Channel` and `Feed` id, so it stays linked to the catalog.
- Custom channels (name, URL, group, logo, `tvg-id`) cover streams that are not in the catalog. Any URL scheme is allowed, for example `rtsp://192.168.12.1:554` for a stream from somewhere else in your network.
- The "Channels" screen (menu `Tools`) shows the catalog and the custom channels on two tabs. Results are paged, 500 channels per page, and report the total; playlists and custom channels are paged in SQL as well.

### Merging

- Merge two or more playlists in a chosen order into a new playlist; the sources are never modified.
- Options: append, de-duplicate by `tvg-id`, by URL or by either, keep the first or the last of two duplicates, rename or clear groups.
- The result is previewed before it is committed, with the merged entries, the number of dropped duplicates and the groups of the result. The header of the first source is kept, and an entry without a `tvg-id` or URL is never a duplicate.

### Local logo cache

- Channel logos are downloaded to `<app data>/logos/<channel>/<file>`; the local path, the ETag, a content hash, the size and the download time are stored in the database.
- One logo is picked per channel for a bulk run: the one of the feed, then the one without special tags, then the format that displays best, then the larger image. A single logo of any other feed, format or tag is downloaded from the `Logos` screen.
- Bulk download from the `Logo Cache` section of the Database screen, with progress, Cancel and Clear. Logos are downloaded in batches (four by default, at most 16), a run skips what is already on disk and is therefore resumable, and refreshes with the ETag.
- The catalog list and the playlist editor read the cache only, never the network. SVG renders through `Svg.Controls.Skia.Avalonia`, WebP through Skia, so a playlist displays fully offline.
- An M3U export can write `tvg-logo` as a local path, absolute or relative; the stored playlist keeps its URLs.

### Custom logos

- After an import, when a playlist is opened and after a merge, a playlist whose entries point `tvg-logo` at `http(s)` URLs offers to store those logos locally. A "No" is remembered per playlist; `Store logos` on the playlist screen stays available at any time.
- Custom logos live in `<app data>/custom-logos/<tvg-id>/<name>-<hash>.<ext>`: `<name>` is the last segment of the URL, `<hash>` a short hash of the URL, so two URLs never share a file, and `<ext>` follows the downloaded image, not the URL. A short hash of the URL names the folder of an entry without `tvg-id`. Each distinct URL is downloaded once, and the entries point at the stored file. The directory is separate from the logo cache, so `Clear` and `Create Database` do not delete it.
- A logo that cannot be downloaded, is not an image or is larger than 5 MB is reported on its own, and its entry keeps the URL.
- The `Logos` screen lists the custom logos with the `Custom` filter, assigns them to other entries and deletes them. An export writes them in the configured path style.

### Assigning logos

- The `Logos` screen (menu `Tools`) searches every logo the catalog knows, by channel, channel name, feed, format, remote path or local path, and filters by whether it is downloaded. Filtering and paging run in SQL, 100 logos per page, in a fixed order by channel. The text is matched case sensitively, as everywhere else in the catalog. The name and the country of a channel are read for the page that is shown.
- Each row shows the preview, the channel and its name, the feed, the country, the format, the size in pixels, the tags, the remote path, the local path, the file size and the download time. `Copy URL` and `Copy path` put either path on the clipboard.
- The entries of a picked playlist stand next to the logos. A selected logo is assigned to the selected entry with `Assign URL` or, once it is downloaded, with `Assign file`; `From disk` assigns an image of your own, `Clear` takes the logo off. `Every entry with the same tvg-id` applies an assignment to every entry of that channel at once, and `Save` writes the assignments to the stored playlist.
- `Download` caches the selected logo alone, which is how a logo that a bulk run does not pick gets a local file. A cached file is named after the channel, the feed and the id of the logo, so the logos of one channel never write over each other.
- The playlist editor shows the file the `tvg-logo` of the selected entry stands for, next to a preview, and assigns an image from disk or copies the path.
- The playlist editor also shows a remote `tvg-logo` that is neither cached nor a local file. It is downloaded when its row comes into view and kept in memory only: nothing is written to disk and the playlist does not change. A logo that cannot be loaded stays empty and is logged. Turn it off with `Load remote logos for display` in the settings, because each download sends your IP address to the logo host.

### `channels.xml` export and import

- Output in the format used by iptv-org/epg:

  ```xml
  <?xml version="1.0" encoding="UTF-8"?>
  <channels>
    <channel site="example.com" site_id="123" lang="de" xmltv_id="Das Erste.de">Das Erste</channel>
  </channels>
  ```

- Every playlist entry is mapped to `site`, `site_id`, `lang` and `xmltv_id` (the entry's `tvg-id`). The mapping is prefilled from the imported guide data, every value can be overridden, and custom channels are mapped by hand.
- An existing `channels.xml` can be imported into the mapping of a playlist. A channel matches an entry by its `xmltv_id` (the entry's `tvg-id`), otherwise by its name; when several channels match an entry, the first one in the file wins. A channel without `site` or `site_id` is skipped. Matched entries take the file's `site`, `site_id`, `lang`, `xmltv_id` and name, the others stay as they are. Nothing is stored until the mapping is saved.

### Guide overview

- A read-only screen next to the mapping, for the question which providers carry a guide for a channel: one row per guide, with channel, channel name, feed, provider, site id, site name, language and country.
- One search term matches the channel name, the channel id, the provider, the site id, the site name and the language; the form `channel@feed`, as a `channels.xml` holds it, finds that one guide.
- The provider list on the left shows what each provider covers and can be filtered by name; picking one limits the result to it.
- The result is paged in a fixed order by channel.

### Database

- The schema is managed by EF Core migrations, applied while the application starts.
- "Create Database" only resets the iptv-org catalog, so playlists, custom channels and guide mappings survive a catalog re-import.
- "Update Catalog" reads every iptv-org list and brings the stored catalog in line with it: a new record is added, a changed record is updated in place, and a row that is gone upstream is removed. The first run on an empty database adds everything, which is the former import.
- A list that comes back without a single record is left untouched, because a failed request looks exactly like an empty list; the run says which lists it skipped.
- A logo keeps its cached file when it only changed upstream, and loses it when the logo itself is gone.
- The catalog status shows per list when it was first imported, when it was last checked and last changed, and what the last run added, updated and removed.
- At the start the application offers to update a catalog that was read longer ago than the interval of the database settings (7 days by default, `0` switches the check off); with "Update the catalog automatically" it runs without asking.
- The import of the iptv-org data reports its progress in the status bar of the main window, like every other long running operation.

### Settings and diagnostics

- Data paths: the directory of the database, of the cached logos and of the log files are configurable, with a folder dialog per path. An empty or not fully qualified value falls back to the per-user data directory, and a changed path asks for a restart. The settings file itself always stays in the default directory, because it is what tells the application where everything else lives.
- Logo policy: whether an export writes the cached file instead of the URL, whether that path is absolute or relative, whether the playlist editor loads remote logos for display (on by default), and how many logos are downloaded at once.
- General: interface language, logging and log level, auto save and its interval. The user interface is localized in English, German, Spanish, French and Italian. A changed language is applied after a restart, which the application asks for once the settings are saved.
- Errors, warnings and information are reported through one notification path, which shows the message and writes the log entry.

## Data sources

| Source                                                                     | Used for                                                                                                                                   |
| -------------------------------------------------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------ |
| [`https://iptv-org.github.io/api/*.json`](https://github.com/iptv-org/api) | Channels, feeds, streams, guides, logos, categories, languages, countries. Imported by `WebService` / `DatabaseService`.                   |
| [iptv-org/epg](https://github.com/iptv-org/epg#usage)                      | Format of `channels.xml`.                                                                                                                  |
| `misc/epg-de.xml(.gz)`                                                     | German EPG snapshot, refreshed weekly by `.github/workflows/epg.yml` on the `epg` branch, which opens a pull request. Not part of the app. |

## Architecture

Clean-architecture layering, dependencies point inward:

```
Host (Avalonia)  →  Infrastructure  →  Application  →  Domain
```

- **Domain**: EF entities and playlist models.
- **Application**: interfaces, services, MVVM view models, events, settings, localized resources. View models stay UI-framework-free.
- **Infrastructure**: EF Core / SQLite, iptv-org HTTP client, file, settings and logging services.
- **Host**: UI and the presentation service implementations (`IFileDialogService`, `INotificationService`, `IUserService`).

## Data model

| Entity                            | Purpose                                                        | Key relations                                       |
| --------------------------------- | -------------------------------------------------------------- | --------------------------------------------------- |
| `PlaylistEntity`                  | Playlist header (name, `url-tvg`, cache, refresh, deinterlace) | 1 → n `PlaylistEntryEntity`                         |
| `PlaylistEntryEntity`             | Ordered entry with title, group, `tvg-*` metadata, URL         | iptv-org `Channel`/`Feed` id                        |
| `CustomChannelEntity`             | User-defined channel and stream URL                            | copied into an entry when it is added to a playlist |
| `GuideMappingEntity`              | `site` / `site_id` / `lang` / `xmltv_id` for `channels.xml`    | per entry, prefilled from `GuideEntity`             |
| Logo cache fields on `LogoEntity` | Local path, hash/ETag, downloaded-at                           | 1 → 1 with existing logo row                        |

## Build and run

```bash
dotnet build BB84.IPTV.slnx
dotnet test BB84.IPTV.slnx
dotnet run --project src/BB84.IPTV.M3U.Editor
```

Requires the .NET 10 SDK.

## License

[MIT](LICENSE). See also the [Code of Conduct](CODE_OF_CONDUCT.md).
