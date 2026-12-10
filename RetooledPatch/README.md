# RetooledPatch

RetooledPatch is a .NET 11 library for turning a stock KSP 1.12.5 install into a
KSP Retooled release. Use `PatchApplier` when you have a `.rtpatch` file.
Use `PatchBuilder` to create one from stock files and a Retooled release build.

Run this command in your .NET 11 project directory, or add a project reference
to `RetooledPatch/RetooledPatch.csproj` if you are working from this repository.

```sh
dotnet add package KSP1Retooled.Patch
```

For shell commands, see the [CLI guide](../RetooledPatch.Cli/README.md).

## Apply a patch to a separate directory

Open the patch for the install's platform and pass the stock game directory to
`PatchApplier`. Choose an output directory outside the stock install. It must be
empty if it already exists.

```csharp
using KSP.Retooled.Patch.Patcher;

PatchFile patch = PatchFile.Open("retooled-windows.rtpatch");
PatchApplier applier = new(patch, "games/KSP");
applier.Apply(new ApplyOptions
{
    OutputDirectory = "games/KSP-Retooled",
    Logger = NullLogger.Instance
});
```

Launch the game from `games/KSP-Retooled`. The patcher includes each expansion
present in the stock install. It hard-links unchanged files where possible, so
editing a linked file in place can affect both installs.

## Check whether an install can be patched

`Apply` checks the required stock files before writing patched files. To show a
compatibility result before the user chooses to install, call `Check()` on the
same `PatchApplier` before calling `Apply`.

```csharp
InstallCheck check = applier.Check();
if (!check.CanApply)
{
    foreach (string problem in check.Problems)
    {
        logger.LogWarning("Problem: {problem:l}", problem);
    }
    return;
}

logger.LogInformation("Sources: {Sources:l}", check.Variant ?? "Install matches multiple sources");
```

`Problems` identifies missing or modified inputs. If `AlreadyPatched` is true,
revert the in-place patch first. `SkippedComponents` lists absent DLC. To report
progress or allow cancellation during checking and staging, pass `Progress` or
`Cancellation` in `ApplyOptions`.

## Patch in place and restore stock

To patch the stock directory itself, omit `OutputDirectory` from the apply call.

```csharp
applier.Apply(new ApplyOptions { Logger = NullLogger.Instance });
```

Keep the install's `.retooled` directory. It holds the journal and the originals
of files the patcher replaced or removed. To restore those originals and remove
files the patch added, pass the same install directory to `Revert`. You can also
use `Revert` after an interrupted in-place apply that left a journal.

```csharp
using KSP.Retooled.Patch.Patcher;

PatchReverter.Revert("games/KSP", logger: NullLogger.Instance);
```

## Build a patch

Build one patch per platform. Supply a clean stock install for each distribution
you want to support. Use a complete Retooled release build for that platform as
the target, including its stock folder layout. An in-place apply can remove
stock files omitted from the target.

```csharp
using KSP.Retooled.Patch;

BuildResult result = PatchBuilder.Build(new BuildOptions
{
    Sources =
    [
        new BuildSource { Name = "Steam", Roots = ["stock/steam"] },
        new BuildSource { Name = "GOG", Roots = ["stock/gog"] }
    ],
    Target = "builds/retooled-windows",
    Output = "retooled-windows.rtpatch"
});
logger.LogInformation("Report: {Report:l}", result.Report);
```

One `BuildSource` is enough for a single distribution. If its base game and DLC
are in separate directories, list them in that source's `Roots`. Later entries
override earlier ones at the same path. The builder detects the platform from
the target's game executable and writes the patch to `Output`.

To customize which files the patch handles, set these properties on
`BuildOptions`. All paths are relative to the game directory.

- `Excludes` ignores matching paths in every source and the target. Patterns
  such as `tools/*` can span directories. The defaults exclude player saves,
  logs, and `settings.cfg` from patch content.
- `TargetExcludes` omits matching paths from the target only. Use it for files
  the patched game should omit even if stock ships them.
- `CopiedPaths` takes exact file or directory paths, such as `GameData/MyMod`.
  A side-by-side apply carries them over from the user's install. An in-place
  apply leaves them alone.
