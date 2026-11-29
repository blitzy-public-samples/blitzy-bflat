// bflat C# compiler
// Copyright (C) 2021-2022 Michal Strehovsky
//
// This program is free software: you can redistribute it and/or modify
// it under the terms of the GNU Affero General Public License as published
// by the Free Software Foundation, either version 3 of the License, or
// (at your option) any later version.
//
// This program is distributed in the hope that it will be useful,
// but WITHOUT ANY WARRANTY; without even the implied warranty of
// MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
// GNU Affero General Public License for more details.
//
// You should have received a copy of the GNU Affero General Public License
// along with this program.  If not, see <https://www.gnu.org/licenses/>.

using System;
using System.CommandLine;
using System.CommandLine.Builder;
using System.CommandLine.Help;
using System.CommandLine.Parsing;
using System.Diagnostics;
using System.IO;
using System.Reflection;

/// <summary>
/// Entry type of the bflat executable: when its process path is a symbolic link, it re-executes the link's resolved
/// final target directly, as a child process with the same arguments [src/bflat/Program.cs:L32-42]. Otherwise it
/// builds the root command with the <c>build</c> and <c>build-il</c> verbs and the <c>--info</c> option
/// [src/bflat/Program.cs:L46-54] and invokes it, inside a top-level error boundary in release builds
/// [src/bflat/Program.cs:L87-99].
/// </summary>
/// <remarks>
/// The private <c>Main</c> entry point carries this contract, in order:
/// <list type="number">
/// <item><description>
/// When <see cref="Environment.ProcessPath"/> is known and <see cref="File.ResolveLinkTarget(string, bool)"/>, asked
/// for the final target, resolves it to a link target, that final target is started with the same arguments before
/// any other work, waited for with no timeout (TS-2), and its exit code is returned [src/bflat/Program.cs:L32-42].
/// </description></item>
/// <item><description>
/// Otherwise <c>Main</c> constructs a <see cref="PerfWatch"/> for the <c>Total</c> phase in a <c>using</c>
/// declaration [src/bflat/Program.cs:L44]. The watch starts a stopwatch only when <c>BFLAT_TIMINGS</c> enables
/// timing [src/bflat/PerfWatch.cs:L25], [src/bflat/PerfWatch.cs:L27-39], and its elapsed line is printed to
/// standard output when <c>Main</c> returns and disposes the watch, only if that stopwatch exists
/// [src/bflat/PerfWatch.cs:L41-49]. The root command is built with the banner, <see cref="BuildCommand.Create"/>,
/// <see cref="ILBuildCommand.Create"/> and <c>--info</c> [src/bflat/Program.cs:L46-54]. The root handler prints,
/// with <c>--info</c>, the <c>.NET Runtime</c> and <c>C# Compiler</c> versions from the assembly metadata keys
/// <c>BflatRuntimeVersion</c> and <c>MicrosoftCodeAnalysisCSharpVersion</c>, and otherwise writes help to standard
/// output [src/bflat/Program.cs:L55-78]; the project defines both keys [src/bflat/bflat.csproj:L22-31]. The parser
/// adds <c>-v</c> as the version option, parse-error reporting and help [src/bflat/Program.cs:L81-85].
/// </description></item>
/// <item><description>
/// When the parser dispatches the <c>build</c> or <c>build-il</c> verb, <c>parser.Invoke</c> runs that verb's
/// handler, which forwards to <see cref="CommandBase.Handle"/> [src/bflat/CommandBase.cs:L23-24], and returns the
/// verb's exit code, which <c>Main</c> returns [src/bflat/Program.cs:L88], [src/bflat/Program.cs:L92]. The root handler
/// handles <c>--info</c> and an invocation without a verb [src/bflat/Program.cs:L55-78], and the parser registers
/// <c>-v</c> as the version option, parse-error reporting and help [src/bflat/Program.cs:L81-85]. Assumption: the
/// registered version, parse-error and help middleware stop the invocation before any verb handler runs and write their
/// own output, and System.CommandLine sets the exit code that <c>parser.Invoke</c> returns on those paths and after the
/// root handler (reason: System.CommandLine behaviour, outside the repository; the package is referenced at
/// [src/bflat/bflat.csproj:L36]). In release builds of bflat (compiled without
/// <c>DEBUG</c>) only this step is inside the <c>try</c>: an exception is written to standard error as
/// <c>Error: </c> plus its message, then the full exception text, and 1 is returned [src/bflat/Program.cs:L90-99].
/// Failures in steps 1 and 2 are not caught, and <c>DEBUG</c> builds of bflat let every exception escape
/// [src/bflat/Program.cs:L87-88].
/// </description></item>
/// </list>
/// </remarks>
class Program
{
    private readonly static Option<bool> InfoOption = new Option<bool>("--info", "Show .NET information");

    private static int Main(string[] args)
    {
        string exeName = Environment.ProcessPath;
        if (exeName != null)
        {
            FileSystemInfo actualExeInfo = File.ResolveLinkTarget(exeName, returnFinalTarget: true);
            if (actualExeInfo != null)
            {
                Process p = Process.Start(actualExeInfo.FullName, args);
                p.WaitForExit();
                return p.ExitCode;
            }
        }

        using PerfWatch total = new PerfWatch("Total");

        var root = new RootCommand(
            "Bflat C# compiler\n" +
            "Copyright (c) 2021-2022 Michal Strehovsky\n" +
            "https://flattened.net\n")
        {
            BuildCommand.Create(),
            ILBuildCommand.Create(),
            InfoOption,
        };
        root.SetHandler(ctx =>
        {
            if (ctx.ParseResult.GetValueForOption(InfoOption))
            {
                foreach (var attr in Assembly.GetExecutingAssembly().GetCustomAttributes<AssemblyMetadataAttribute>())
                {
                    string friendlyName = attr.Key switch
                    {
                        "BflatRuntimeVersion" => ".NET Runtime",
                        "MicrosoftCodeAnalysisCSharpVersion" => "C# Compiler",
                        _ => null,
                    };

                    if (friendlyName != null)
                    {
                        Console.WriteLine($"{friendlyName} Version:");
                        Console.WriteLine($"  {attr.Value}");
                    }
                }
            }
            else
            {
                ctx.HelpBuilder.Write(root, Console.Out);
            }
        });

        Parser parser = new CommandLineBuilder(root)
                .UseVersionOption("-v")
                .UseParseErrorReporting()
                .UseHelp()
                .Build();

#if DEBUG
        return parser.Invoke(args);
#else
        try
        {
            return parser.Invoke(args);
        }
        catch (Exception e)
        {
            Console.Error.WriteLine("Error: " + e.Message);
            Console.Error.WriteLine(e.ToString());
            return 1;
        }
#endif
    }
}
