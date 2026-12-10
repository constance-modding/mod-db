# mod-db

The Constance mod index: one entry per mod pointing at its repository, plus the
tooling that turns those entries into the generated `database.json` published on
GitHub Pages at
`https://constance-modding.github.io/mod-db/database.json`.

This repository contains no binaries. The shared C# models live in
[`src/ModDb.Models`](src/ModDb.Models) and are published as the NuGet package
`ModDb.Models`; `DbBuilder` and the desktop manager use the same classes, so the
format cannot diverge.

## Layout

```
mod-db/
├─ mods/                        one JSON entry per mod, file name = mod id
├─ schema/                      JSON Schema draft 2020-12 for entries, manifests, database
├─ src/ModDb.Models/            shared C# models (NuGet: ModDb.Models)
├─ tools/DbBuilder/             console tool: build + validate
├─ tests/                       xUnit tests
└─ .github/                     issue form + workflows
```

## Schemas

The JSON Schemas are published together with the database:

- `https://constance-modding.github.io/mod-db/schema/database.schema.json`
- `https://constance-modding.github.io/mod-db/schema/manifest.schema.json`
- `https://constance-modding.github.io/mod-db/schema/mod-entry.schema.json`

## Add your mod

The preferred route is a pull request:

1. Fork [mod-db](https://github.com/constance-modding/mod-db) and add
   `mods/<your-mod-id>.json`, where the file name is exactly your mod id (the
   `[BepInPlugin]` GUID):

   ```json
   {
     "id": "net.example.YourMod",
     "repo": "your-name/YourMod",
     "tags": ["gameplay"],
     "required": false,
     "hidden": false
   }
   ```

   - `repo` is the GitHub repository in `owner/name` format.
   - `tags` are free-form search tags.
   - `required` marks mods the manager must install (BepInEx, ConstanceKit).
   - `hidden` excludes an entry from the default listing.
   - `icon` (optional) is an absolute https URL of a PNG (at most 1 MB). It is
     the fallback used only when the latest release zip has no `icon.png`
     (zip icon first, then this URL, then the previously published icon).
     DbBuilder downloads it and republishes it as `icons/<id>.png`. A missing,
     oversized or non-PNG file is reported in the build summary and the build
     still succeeds.

2. Do **not** copy name, author, description or dependencies into the entry:
   they are read from `manifest.json` (inside the release zip, or at the
   repository root at the release tag for dll-only releases), so there is a
   single source of truth.

3. Your repository must publish GitHub releases tagged `vX.Y.Z` where the tag
   matches the `version` in `manifest.json` (see
   [`schema/manifest.schema.json`](schema/manifest.schema.json)). Two publishing
   options:

   - **Zip asset**: attach a `.zip` to the release. It must contain a valid
     `manifest.json` at its root, plus an `icon.png` (256x256) for the manager
     listing. Any layout (including `assets/`) is allowed. If a release has a
     zip, this option is always used.
   - **DLL only**: attach exactly one `.dll` to the release and no zip, and
     commit `manifest.json` (and optionally `icon.png`) at the repository root
     at the release tag. DbBuilder builds the standard mod zip itself
     (`manifest.json`, `icon.png`, `plugins/<your dll>`; stored, fixed
     timestamps, so the bytes and SHA-256 are identical on every run) and hosts
     it at
     `https://constance-modding.github.io/mod-db/packages/<id>/<version>.zip`.
     Limits: a single dll of at most 10 MB (the manager refuses any zip entry
     above that, see `SafeZipExtractor.MaxEntryBytes`), no `assets/` folder or
     other extra files, and the manifest is read from the tag, not from the
     release assets. A release with two or more dlls and no zip is rejected.
     Public repositories only: manifest and icon are fetched unauthenticated
     from raw.githubusercontent.com. Hosted packages count against the 1 GB
     GitHub Pages site limit; the build summary lists their total size and
     reports an error above 500 MB.

   The same validation applies to both options (id = entry id, version = tag
   without the leading `v`, prerelease rule, size caps).

4. Open the pull request. The `validate-pr` workflow checks the entry (id =
   file name, unique, repo exists, latest release has a zip, or a single dll
   plus `manifest.json` at the tag, whose manifest matches) and posts the result as a PR comment.

The hourly `build-database` workflow then picks the mod up automatically: it
downloads each release zip (or builds the package for dll-only releases),
validates the manifest, computes the SHA-256 and publishes the database. A mod in error never blocks the others; it keeps its
previously published versions and the error shows in the job summary.

If you cannot open a pull request, use the
[add-my-mod issue form](.github/ISSUE_TEMPLATE/add-mod.yml) instead; a
maintainer will open the PR for you.

### Pinned entries (no GitHub releases)

Mods that are not distributed as GitHub releases can pin a fixed download with
the `pinned` object instead of a repository lookup:

```json
{
  "id": "bepinex",
  "repo": "BepInEx/BepInEx",
  "tags": ["library", "loader"],
  "required": true,
  "hidden": false,
  "pinned": {
    "name": "BepInEx",
    "author": "BepInEx",
    "description": "...",
    "version": "5.4.23+6",
    "url": "https://github.com/BepInEx/BepInEx/releases/download/v5.4.23.6/BepInEx_win_x64_5.4.23.6.zip",
    "gameVersion": "*",
    "icon": "https://example.test/logo.png"
  }
}
```

`pinned.icon` has the same meaning as the entry-level `icon` and wins over
it when both are set (a pinned zip has no release to carry an icon, so the
official logo URL is usually declared here or at the entry level).

Note the BepInEx version: the official release is named `5.4.23.6`, whose four
numeric parts are not valid SemVer. The index stores it as `5.4.23+6`, which is
valid SemVer with `6` as build metadata, keeping the official release number
visible. Build metadata is ignored in SemVer precedence, so the manager must
detect pinned updates by `sha256` (or full version string) mismatch, not by
version comparison. Pinned versions are downloaded once and then reused across
builds; they are never looked up on GitHub.

## Version ranges

`gameVersion` and dependency ranges use npm range syntax (`^`, `~`, `>=`,
hyphen ranges, `||`, x-ranges), parsed by `ModDb.Models.VersionRange`. A few
deliberate deviations from npm:

- The empty range `""` and empty `||` clauses are rejected (npm treats them as
  `*`); write `*` explicitly.
- A leading `v` is accepted only after an operator (`^v1.2.3`, `>=v1.0.0`),
  never on a bare version (`v1.2.3`).
- The wildcard forms `>*`, `<*` and `=*` are rejected: in npm `>*` and `<*`
  match nothing and `=*` matches everything. Use `*` (or `>=*` / `<=*`, which
  all match everything) when you mean "any version".

## DbBuilder

```
# Build site/database.json (+ icons) from the entries.
dotnet run --project tools/DbBuilder -- build --entries mods --out site \
    [--previous <url-or-path>] [--token <value>]

# Validate entries (PR checks). --files restricts the check to changed files.
dotnet run --project tools/DbBuilder -- validate --entries mods \
    [--files <changed files...>] [--summary <path>] [--token <value>]
```

- `--previous` points at the last published `database.json` (URL or local
  path): versions already published keep their hash and size without the zip
  being downloaded again, and a mod that fails keeps its previous versions. The
  builder also keeps a `build-cache.json` next to it, keyed by GitHub asset id
  and update time, so an asset re-uploaded under the same URL is re-downloaded
  instead of reusing a stale hash. Dll-only versions are additionally keyed by
  the tag commit: when asset and commit are unchanged, the hosted package is
  carried forward from the live site (sha verified) instead of rebuilt, since
  GitHub Pages replaces the whole site on each deploy; a version whose hosted
  package cannot be produced is dropped rather than published with a dead URL. A 404 on the first run is tolerated; if the
  previous database exists but cannot be loaded after three retries, the build
  fails so the live index is never replaced by a lossy one.
- `--token` (or the `GITHUB_TOKEN` environment variable) authenticates against
  the GitHub API to lift rate limits. It is optional.
- `build` writes a markdown summary to `$GITHUB_STEP_SUMMARY` when set, else to
  stdout, and exits 0 unless the run is broken outright (per-mod errors are
  reported, never fatal; a previous-database load failure is).
- `validate` writes its markdown summary to `--summary <path>` (used to post a
  PR comment) and exits non-zero on errors.

## Development

```
dotnet build ModDb.slnx
dotnet test ModDb.slnx
dotnet pack src/ModDb.Models -c Release -o <feed>
```

## License

MIT, see [LICENSE](LICENSE).
