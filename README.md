# Jellyfin Plugin - Fanedit Metadata

Metadata and posters for fanedits, from the [Internet Fanedit Database (IFDB)](https://fanedit.org/ifdb/) and [MoviesRemastered](https://www.moviesremastered.com/hub.php). Your fanedits get their own title, faneditor, synopsis, genres, ratings and poster, instead of being mistaken for the film they were cut from.

<p align="center">
  <img src="https://img.shields.io/github/last-commit/harveybridgewater-gif/Jellyfin-FanEdit-Metadata-Plugin/main?logo=semantic-release&logoColor=white&label=Last%20Updated&labelColor=black&color=AA5CC3&cacheSeconds=3600" alt="Last Updated">
  <img src="https://img.shields.io/badge/Jellyfin%20Version-12-AA5CC3?logo=jellyfin&logoColor=00A4DC&labelColor=black" alt="Jellyfin Version">
  <img src="https://img.shields.io/github/downloads/harveybridgewater-gif/Jellyfin-FanEdit-Metadata-Plugin/total?label=Downloads&labelColor=black&color=00A4DC&cacheSeconds=600" alt="Downloads">
  <br><br>
  <img alt="Fanedit Metadata" src="icon.png" width="80%" />
</p>

## ✨ Features

- **Two fanedit databases**: IFDB (fanedit.org) and MoviesRemastered (MRDb), as separate metadata and image providers you can order or turn off per library.
- **Proper fanedit details**: title, faneditor, the original film, fanedit type, release date, runtime, time cut and added, genres, franchise and awards as tags, community and reviewer ratings, age certificate and poster.
- **Readable overviews**: the synopsis, optionally followed by the faneditor's intention, the runtime changes and the full change list.
- **Fanedit Matcher page**: pick a film, find its page on either site, check a preview and confirm. It's in the dashboard's main menu.
- **Works with IFDB's browser check**: fanedit.org only lets real browsers in, so the Matcher's *Send to Jellyfin* bookmark carries the page from your browser to Jellyfin. You can also upload saved pages, or keep a saved page next to the film.
- **Exact matching when you want it**: put `[ifdbid-30273]` or `[mrdbid-10568]` in a file or folder name, or set the IFDB / MoviesRemastered id in *Edit metadata*. Links to both sites appear on the film's page.
- **Polite to the sites**: one request at a time per site with a minimum gap, an honest user agent, a page cache, and a pause after any refusal.

## ⚙️ Installation

1. In Jellyfin, go to **Dashboard** > **Plugins** > **Catalog** > ⚙️
2. Click **➕** and give the repository a name (e.g. "Fanedit Metadata").
3. Set the **Repository URL** to:

```
https://raw.githubusercontent.com/harveybridgewater-gif/Jellyfin-FanEdit-Metadata-Plugin/main/manifest.json
```

> [!NOTE]
> This plugin is for **Jellyfin 12**.

4. Click **Save**.
5. Go to the **Catalog** tab, find **Fanedit Metadata** and click **Install**.
6. **Restart** your Jellyfin server.

## 📚 Setting up a fanedit library

Fanedits are best kept in their own **Movies** library, because general providers such as TMDb will happily match *Predator 2 Refined* to *Predator 2*.

1. **Dashboard** > **Libraries** > add (or edit) a **Movies** library for your fanedits.
2. Under **Movie metadata downloaders**, tick **IFDB (fanedit.org)** and **MoviesRemastered** and drag them to the top. Untick TMDb and OMDb for this library.
3. Under **Movie image fetchers**, do the same.
4. Save, then run **Scan library**.

The plugin finds each fanedit like this, stopping at the first that works:

1. An id already set on the film (from *Edit metadata* or an earlier match).
2. An id in the file or folder name: `[ifdbid-30273]`, `[ifdb-30273]`, `[mrdbid-10568]`.
3. A saved page next to the film: `Film Name.ifdb.html`, `ifdb.html`, `Film Name.mrdb.html`, `mrdb.html` or `fanedit.html`.
4. A title search: pages already stored on the server, then the site itself. A result is only used when its title is close enough (0.85 similarity by default, ignoring case and punctuation; adjustable). A year in the name, such as `(2024)`, is ignored when searching.

## 🎬 Using the Fanedit Matcher

Open **Fanedit Matcher** from the dashboard menu (or the link on the plugin's settings page).

**One-time setup:** drag the **Send to Jellyfin** button at the top of the Matcher to your browser's bookmarks bar. (Ctrl+Shift+B shows the bar in Chrome, Edge and Firefox.)

Then for each film:

1. Pick the film on the left. *Only films without an id* narrows the list to the ones still to do.
2. Click **Find on IFDB** or **Find on MoviesRemastered**. The site opens in a new tab, searching for the film's title.
3. Open the right fanedit's page in that tab and click your **Send to Jellyfin** bookmark.
4. Back in Jellyfin, check the preview and click **Confirm**. The film gets its metadata, faneditor credit, poster and id straight away.

If your browser blocks the direct send, the bookmark copies the page instead: click the box under *Check and confirm* and press **Ctrl+V**.

For MoviesRemastered you can also click **Search here**, which searches from the server and lets you apply a result with one click.

## 🔧 Configuration

**Dashboard** > **Plugins** > **Fanedit Metadata**:

| Setting | What it does |
|---|---|
| Fetch MoviesRemastered pages from the server | Live search and lookup on moviesremastered.com. **Test connection** checks it. |
| Try to fetch IFDB pages from the server | Usually refused by fanedit.org's Cloudflare check; the plugin then waits 30 minutes before asking again and uses pages from your browser. **Test connection** shows what your server gets. |
| Minimum gap between requests | Per site, default 2 s. |
| Reuse fetched pages for | Default 7 days. Pages you sent or uploaded never expire. |
| How close a title must be | 0.5 – 1, default 0.85. |
| Unapproved IFDB listings | Whether IFDB's "Unapproved Fanedits" may match automatically. |
| Overview | Add the intention, runtime changes and/or the full change list. |
| Tagline | e.g. *FanFix by Nickshimmy23 · from Predator 2 (1990)*. |
| Faneditor as Director | Jellyfin shows directors on the film page; otherwise they are credited as Editor. |
| Year | The fanedit's release year, or the original film's. |
| Tags | "Fanedit", the fanedit type, franchise and awards. |

The settings page also takes **uploads of saved pages** (drag in any number of `.html` files saved from either site) and lists everything stored, with a delete button for each.

## ❓ Why IFDB works through your browser

fanedit.org is behind Cloudflare's browser check, which refuses servers and scripts. The plugin respects that and doesn't try to get around it. Your browser passes the check like any visitor, so the *Send to Jellyfin* bookmark (or a saved page) brings the page to your server. The bookmark only reads the page you're looking at and sends it to your own Jellyfin tab. Images come from IFDB's image host, which servers can reach normally.

MoviesRemastered has no such check, so it works fully from the server.

## 🛠️ Building

Requires the .NET 10 SDK.

```powershell
./build.ps1 -Changelog "What changed"
```

This builds the plugin, writes `release/Jellyfin.Plugin.FaneditMetadata_<version>.zip`, and adds the version (with its checksum) to `manifest.json`. Publish a GitHub release tagged `v<version>` with that zip attached, then push `manifest.json`.

The page parsers have a self-test that runs against saved copies of real pages; see [samples/README.md](samples/README.md).

## 🗒️ Notes

- This plugin reads public pages for personal library metadata. Neither site offers an API; please keep the request gap at its default or higher.
- Fanedit.org and IFDB don't host or link to fanedits, and neither does this plugin.
- Not affiliated with fanedit.org, MoviesRemastered or Jellyfin.

## 📄 License

[GPL-3.0](LICENSE)
