# Tamp.Yarn

Yarn Berry CLI wrapper for [Tamp](https://github.com/tamp-build/tamp).

| Package | Yarn | Status |
|---|---|---|
| [`Tamp.Yarn.V4`](src/Tamp.Yarn.V4) | 4.x (Berry) | preview |

Requires `Tamp.Core ≥ 1.0.3`. Auth via `Secret` (`YARN_NPM_AUTH_TOKEN`
env var on the spawned process); OTP for 2FA is a `Secret` CLI arg.

## Why a separate repo

Yarn Berry ships every few weeks and the major has bumped in
recent memory (3 → 4 in 2024). Per the satellite-repo convention,
this tracks Berry's release cadence independently of `tamp` core.

## Install

In your build script's `Directory.Packages.props`:

```xml
<PackageVersion Include="Tamp.Yarn.V4" Version="0.2.1" />
```

In `build/Build.csproj`:

```xml
<PackageReference Include="Tamp.Yarn.V4" />
```

## Sub-facades

| Sub-facade | Verbs |
|---|---|
| `Yarn` | `Install`, `Run`, `Dlx`, `Pack`, `Dedupe`, `Exec`, `Raw` (escape hatch) |
| `YarnWorkspaces` | `List`, `Foreach`, `Focus` |
| `YarnNpm` | `Publish`, `TagAdd`, `TagRemove`, `Whoami` |

## Quick example — HoldFast-shaped frontend build

```csharp
using Tamp;
using Tamp.Yarn.V4;

class Build : TampBuild
{
    public static int Main(string[] args) => Execute<Build>(args);

    [NuGetPackage("yarn", UseSystemPath = true)]
    readonly Tool Yarn = null!;

    [Secret("npm auth token", EnvironmentVariable = "NPM_TOKEN")]
    readonly Secret NpmAuthToken = null!;

    AbsolutePath Frontend => RootDirectory / "src" / "frontend";

    Target FrontendInstall => _ => _
        .Executes(() => Tamp.Yarn.V4.Yarn.Install(Yarn, s => s
            .SetWorkingDirectory(Frontend)
            .SetImmutable()));

    Target FrontendBuild => _ => _
        .DependsOn(nameof(FrontendInstall))
        .Executes(() => YarnWorkspaces.Foreach(Yarn, s => s
            .SetWorkingDirectory(Frontend)
            .SetFrom("@holdfast-io/frontend")
            .SetRecursive()
            .SetTopological()
            .SetParallel()
            .SetJobs(4)
            .SetCommand("run")
            .AddCommandArg("build:fast")));

    Target PublishBrowserSdk => _ => _
        .Requires(() => NpmAuthToken != null)
        .Executes(() => YarnNpm.Publish(Yarn, s => s
            .SetWorkingDirectory(RootDirectory / "sdk" / "client" / "browser")
            .SetTag("latest")
            .SetAccess(YarnNpmAccess.Public)
            .SetNpmAuthToken(NpmAuthToken)
            .SetTolerateRepublish()));
}
```

## Auth design

`SetNpmAuthToken(Secret)` registers the token with the runner's
redaction table AND sets it as `YARN_NPM_AUTH_TOKEN` on the spawned
process, which Yarn maps to its `npmAuthToken` setting (see
[Yarn's configuration docs](https://yarnpkg.com/configuration/yarnrc)).
The token never lands on the command line, so it stays out of the OS
process table.

Two Yarn rules decide whether the token is used:

- **More specific entries win.** An `npmScopes` entry that has its own
  credentials, then an `npmRegistries` entry for the registry (even one
  without credentials), is used instead of the variable. Refer to the
  variable there:

  ```yaml
  npmRegistries:
    "https://npm.example.com":
      npmAuthToken: "${YARN_NPM_AUTH_TOKEN}"
  ```

  Yarn stops with `Environment variable not found` when a variable named
  in `.yarnrc.yml` is not set. If you also run Yarn without a token,
  write `"${YARN_NPM_AUTH_TOKEN:-}"`.
- **`yarn install` sends it for scoped packages only**, unless
  `npmAlwaysAuth: true` is set (in `.yarnrc.yml`, or as
  `YARN_NPM_ALWAYS_AUTH`). `yarn npm publish` and `whoami` always send it.

The token is also set as `NPM_CONFIG_TOKEN`, the only name before 0.2.1.
Yarn does not read that one by itself; it is there for `.yarnrc.yml`
files that refer to `${NPM_CONFIG_TOKEN}`.

For 2FA-protected publishes, `YarnNpmPublishSettings.SetOtp(Secret)`
takes the one-time code as a `Secret` CLI argument (Yarn's
`--otp <code>` flag — there's no env-var path for OTP). The code is
written into the plan's arguments when the plan is built, and is
registered with redaction.

## See also

- [tamp](https://github.com/tamp-build/tamp) — the core framework
- [Yarn Berry docs](https://yarnpkg.com/) — CLI reference, configuration

## Settings authoring style

Examples above use the fluent `Set*`-chain shape. Every wrapper verb also accepts a `new XxxSettings { ... }` object-init form — both produce identical `CommandPlan`s. The fluent shape stays canonical in docs and the `tamp init` template; opt into object-init scaffolding via `tamp init --settings-style=init`.

See [Build Script Authoring → Two authoring styles](https://github.com/tamp-build/tamp/wiki/Build-Script-Authoring#two-authoring-styles-for-wrapper-calls-120) on the wiki for the side-by-side comparison.

## License

[MIT](LICENSE) — same as `tamp` core. (Yarn itself is BSD-2-Clause.)
