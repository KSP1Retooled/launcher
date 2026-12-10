# Contributing

Thanks for helping out. Bugs and ideas go in the [issue tracker](https://github.com/KSP1Retooled/launcher/issues);
changes go in a pull request.

## Getting started

You need the [.NET 11 SDK](https://dotnet.microsoft.com/en-us/download/dotnet/11.0).

```sh
dotnet build ksp1retooled-launcher.slnx
dotnet test ksp1retooled-launcher.slnx
dotnet run --project RetooledLauncher
```

The launcher needs a stock KSP 1.12.5 install to do anything useful.

## Where things live

| Project | |
| --- | --- |
| `RetooledLauncher` | The Avalonia UI |
| `RetooledLauncher.Common` | Project-wide utilities|
| `RetooledLauncher.Core` | Everything else in the launcher |
| `RetooledPatch` | Builds, applies and reverts `.rtpatch` files |
| `RetooledPatch.Cli` | The `retooled-patch` command line interface tool |

The [launcher](RetooledLauncher/README.md), [patcher](RetooledPatch/README.md),
and [CLI tool](RetooledPatch.Cli/README.md) READMEs describe how each one behaves.
Update them when you change that behaviour.

## Making a change

1. Branch from `main`.
2. Make the change, with tests for any change in behaviour. Logic belongs in
   `RetooledLauncher.Core` or `RetooledPatch`, where the tests can reach it.
3. Run `dotnet test ksp1retooled-launcher.slnx`.
4. If you changed the UI, start the app and try it, because the tests don't
   cover `RetooledLauncher`.
5. Open a pull request against `main`.
6. Make sure to respect the code style via the [.editorconfig](./.editorconfig)
   and [DotSettings](./ksp1retooled-launcher.sln.DotSettings)

## Licence

By contributing, you agree that your work is released under the
[MIT licence](LICENSE). If you add third-party code, keep its licence and add
it to [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).

## Releasing

Make a release by creating a new tag:

```sh
git tag v1.2.0
git push origin v1.2.0
```

CI will take care of creating the release and all the attached packages.
If you want to edit the release blurb it is in `.github\release-notes-header.md`.
