# Changelog

All notable changes to **Tamp.Yarn** are recorded here.

The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/);
versions follow [SemVer](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

## [0.2.1] - 2026-12-28 - The npm token reaches Yarn

### Fixed

- **`SetNpmAuthToken` works without help from `.yarnrc.yml`** ([#19](https://github.com/tamp-build/tamp-yarn/issues/19)). The token was exported only as `NPM_CONFIG_TOKEN`, which Yarn does not read, so `yarn npm publish` and `whoami` stopped with `YN0033: No authentication configured for request`, and an install from a private registry was sent without credentials. It is now exported as `YARN_NPM_AUTH_TOKEN`, which Yarn maps to its `npmAuthToken` setting. This affected every use of the setter in a project whose `.yarnrc.yml` did not refer to `${NPM_CONFIG_TOKEN}`. Checked with Yarn 4.0.0, 4.5.3 and 4.19.0 against a local registry.

  **After upgrading:** nothing to do in most projects. `NPM_CONFIG_TOKEN` is still set as well, so a `.yarnrc.yml` that refers to it keeps working. If your `.yarnrc.yml` has another top-level `npmAuthToken`, the one you pass now overrides it. An `npmRegistries` entry, or an `npmScopes` entry with credentials, still takes precedence over the variable; the README shows how to refer to it there. For packages without a scope, `yarn install` sends a token only with `npmAlwaysAuth: true`.

### Changed

- The README's publish example reads the token from `NPM_TOKEN`, a name of your own choice, so that it is not mistaken for the variable Yarn reads. It also no longer says that the one-time password is revealed only when the process starts: it is written into the plan's arguments when the plan is built.

## [0.2.0] - 2026-11-20 - .NET 11 in, .NET 8 and .NET 9 out

### Changed

- **Multi-targets `net10.0;net11.0`** instead of `net8.0;net9.0;net10.0` ([ADR 0015](https://github.com/tamp-build/tamp/blob/main/docs/adr/0015-target-framework-strategy.md)). .NET 11 shipped 2026-11-10 and .NET 8 and .NET 9 reached end of support the same day; the rule is to add a TFM the day a release ships and drop one the day Microsoft ends its support. `global.json` pins SDK 11.0.100.

  **If you target `net8.0` or `net9.0`, stay on the previous version** — this one carries no assets your project can resolve.

- **`Tamp.*` pinned to 1.21.0**, which carries a SARIF fix worth knowing about if this project's output is read as evidence: before 1.21.0, a SARIF result whose scanner omitted `level` was read as `none` — the least severe value — instead of the declared `warning`, on every runtime before net11 ([tamp#166](https://github.com/tamp-build/tamp/issues/166)).

- **Publishing moved to nuget.org trusted publishing (OIDC).** The `tamp_nuget_api_key` org secret expired 2026-11-01 along with every other pre-2026-08-17 nuget.org key. The publish job now mints a short-lived key from its own OIDC token, so there is no long-lived credential to rotate or leak.

## [0.1.2] — 2026-09-27

- Package now ships XML documentation files (`.xml`) alongside the assembly, so consumers get IntelliSense and API docs. (Mirrors [tamp-build/tamp#3](https://github.com/tamp-build/tamp/pull/50).)

## [0.1.1] - 2026-05-11

### Added

- Object-init overloads on every Yarn wrapper (TAM-161 satellite fanout).

### Fixed

- Collapsed duplicate `<Version>` element in `Directory.Build.props` (TAM-81 canonical entry was being shadowed by a trailing `0.0.x-alpha` block under MSBuild last-wins). Single source of truth restored.
