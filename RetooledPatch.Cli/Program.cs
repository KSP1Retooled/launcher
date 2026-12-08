using System.CommandLine;
using System.CommandLine.Parsing;
using DotMake.CommandLine;
using KSP.Retooled.Patch.Cli.Commands;
using KSP.Retooled.Patch.Exceptions;
using Microsoft.Extensions.DependencyInjection;
using Serilog;
using DotMakeCli = DotMake.CommandLine.Cli;

namespace KSP.Retooled.Patch.Cli;

internal static class Program
{
    /// <summary>
    /// The exit code for a bad command line, a bad install or a bad patch file.
    /// </summary>
    internal const int USAGE_ERROR = 2;

    internal static int Main(string[] args)
    {
        Console.Title = "KSP Retooled CLI";

        Log.Logger = new LoggerConfiguration()
                    .WriteTo.Console()
                    .Enrich.FromLogContext()
                    .CreateLogger();

        DotMakeCli.Ext.ConfigureServices(services =>
        {
            services.AddLogging(builder =>
            {
                builder.AddSerilog(Log.Logger);
            });
        });

        try
        {
            CliRunnableResult result = DotMakeCli.Parse<RootCliCommand>(args);
            ParseResult parse = result.ParseResult;

            // Help and --version clear parse errors, so a command can show its help even when its required options are missing.
            if (parse.Errors.Count > 0 && parse.Action is not { ClearsParseErrors: true })
            {
                foreach (ParseError error in parse.Errors)
                {
                    Log.Error("Parse error: {ErrorMessage:l}", error.Message);
                }

                Command command = parse.CommandResult.Command;
                string name = command.Parents.Any() ? $"retooled-patch {command.Name}" : "retooled-patch";
                Log.Fatal("To see the options, run '{Name:l} --help'", name);
                return USAGE_ERROR;
            }

            return result.Run();
        }
        catch (Exception e) when (e is PatchException or InvalidDataException or IOException)
        {
            // A bad install or patch file is the user's problem to fix, so it doesn't need a stack trace.
            Log.Fatal(e, "Fatal patcher exception encountered");
            return USAGE_ERROR;
        }
        catch (Exception e)
        {
            // Unknown error
            Log.Fatal(e, "Unexpected fatal exception encountered");
            return 1;
        }
        finally
        {
            Log.CloseAndFlush();
        }
    }
}
