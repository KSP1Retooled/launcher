using DotMake.CommandLine;
using KSP.Retooled.Patch.Models.Manifest;
using KSP.Retooled.Patch.Patcher;
using Microsoft.Extensions.Logging;

namespace KSP.Retooled.Patch.Cli.Commands;

[CliCommand(Name = "info", Parent = typeof(RootCliCommand),
            Description = "Shows what a patch file contains: the platform, the source installs that it accepts, "
                        + "the files that it copies unchanged, its compressed sections, and its DLC components.")]
public sealed class InfoCliCommand(ILogger<InfoCliCommand> logger) : ICliRunWithReturn
{
    [CliOption(Name = "--patch", HelpName = "file", Description = "The patch file to describe.", ValidationRules = CliValidationRules.ExistingFile)]
    public required FileInfo Patch { get; set; }

    public int Run()
    {
        PatchManifest m = PatchFile.Open(this.Patch.FullName).Manifest;
        logger.LogInformation("Patch file: {PatchFile:l}", PatchFile.Describe(m));
        foreach (Variant variant in m.Variants)
        {
            HashSet<int> files = [..variant.Files];
            int alternatives = m.Outputs.Count(x => x.Recipes.FindIndex(r => r.Inputs().All(files.Contains)) > 0);
            logger.LogInformation("  source {VariantId:l}: {FilesCount} stock files, {Alternatives} outputs use a recipe of its own",
                                  variant.Id, variant.Files.Count, alternatives);
        }

        foreach (string path in m.CopiedPaths)
        {
            logger.LogInformation("  copied whole: {Path:l}", path);
        }

        foreach (Section section in m.Sections)
        {
            logger.LogInformation("  section {SectionName,-32} {SectionSize,10:F1} MB -> {SectionLength,8:F1} MB",
                                  section.Name, section.Size / 1048576.0, section.Length / 1048576.0);
        }

        foreach (Component component in m.Components)
        {
            logger.LogInformation("  component {ComponentName:l}: {Count} outputs, removes {RemoveCount} stock files",
                                  component.Name, m.Outputs.Count(x => m.Components[x.Component] == component), component.Remove.Count);
        }

        return 0;
    }
}
