using DotMake.CommandLine;
using KSP.Retooled.Patch.Patcher;
using Microsoft.Extensions.Logging;

namespace KSP.Retooled.Patch.Cli.Commands;

[CliCommand(Name = "revert", Parent = typeof(RootCliCommand),
            Description = "Undoes an in-place apply, so that the install is stock again. Your saves and settings aren't changed.")]
public sealed class RevertCliCommand(ILogger<RevertCliCommand> logger) : ICliRun
{
    [CliOption(Name = "--install", HelpName = "ksp-dir", Description = "The install that was patched with apply --in-place.", ValidationRules = CliValidationRules.ExistingDirectory)]
    public required DirectoryInfo Install { get; set; }

    public void Run() => PatchReverter.Revert(this.Install.FullName, logger);
}
