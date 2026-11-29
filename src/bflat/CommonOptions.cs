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

using Microsoft.CodeAnalysis;
using System;
using System.Collections.Generic;
using System.CommandLine;
using System.IO;
using System.Linq;

/// <summary>
/// Option and argument instances shared by the <c>build</c> and <c>build-il</c> verbs, plus helpers that resolve input
/// files, reference assemblies, managed resources, the default output name and the layout root.
/// </summary>
/// <remarks>
/// Both verbs register the same static instances on their commands [src/bflat/BuildCommand.cs:L97-127],
/// [src/bflat/ILBuildCommand.cs:L44-54], so a shared option has one token and help text; what a verb does with the
/// value is decided by that verb, as <see cref="VerbosityOption"/> shows.
/// </remarks>
internal static class CommonOptions
{
    /// <summary>
    /// <c>-r</c>/<c>--reference</c>: a file list of additional .NET assemblies to reference.
    /// </summary>
    /// <remarks>
    /// Both verbs pass the value through <see cref="GetReferencePaths"/>, which appends the layout's reference
    /// assemblies according to <c>--stdlib</c> [src/bflat/BuildCommand.cs:L168], [src/bflat/ILBuildCommand.cs:L67-69].
    /// </remarks>
    public static Option<string[]> ReferencesOption =
        new Option<string[]>(new string[] { "-r", "--reference" },
            "Additional .NET assemblies to include")
        {
            ArgumentHelpName = "file list"
        };

    /// <summary>
    /// <c>--verbose</c>: a flag that enables verbose logging.
    /// </summary>
    /// <remarks>
    /// <c>build</c> passes the value to its compiler logger [src/bflat/BuildCommand.cs:L217-218]; <c>build-il</c>
    /// registers the option but never reads it (TS-10).
    /// </remarks>
    public static Option<bool> VerbosityOption =
        new Option<bool>("--verbose",
            "Enable verbose logging");

    /// <summary>
    /// <c>--stdlib</c>: the <see cref="StandardLibType"/> that selects the standard library to compile against.
    /// </summary>
    /// <remarks>
    /// When the option is absent the value is <see cref="StandardLibType.DotNet"/>, the enum's zero value. The value
    /// drives <see cref="GetReferencePaths"/> and, in <c>build</c>, the system module and the process-wide compiler
    /// settings [src/bflat/BuildCommand.cs:L315-329].
    /// </remarks>
    public static Option<StandardLibType> StdLibOption =
        new Option<StandardLibType>("--stdlib",
            "C# standard library to use");

    /// <summary>
    /// <c>--deterministic</c>: a flag that requests deterministic outputs, including timestamps.
    /// </summary>
    /// <remarks>
    /// In <c>build-il</c> it makes the Roslyn compilation deterministic [src/bflat/ILBuildCommand.cs:L79-84]. In
    /// <c>build</c> it adds <c>/Brepro</c> to the Windows and UEFI link lines [src/bflat/BuildCommand.cs:L824-825]; the
    /// Roslyn compilation of <c>build</c> is deterministic whether or not the flag is given
    /// [src/bflat/ILBuildCommand.cs:L162].
    /// </remarks>
    public static Option<bool> DeterministicOption =
        new Option<bool>("--deterministic",
            "Produce deterministic outputs including timestamps");

    /// <summary>
    /// <c>-o</c>/<c>--out</c>: the output file path.
    /// </summary>
    /// <remarks>
    /// A given path is used as written, with no suffix added, and its file name without extension becomes the compiled
    /// module name [src/bflat/BuildCommand.cs:L209-222], [src/bflat/BuildCommand.cs:L274],
    /// [src/bflat/ILBuildCommand.cs:L73-89]. <c>build</c> names its object and exports files after it, so intermediates
    /// are placed beside the output [src/bflat/BuildCommand.cs:L764], [src/bflat/BuildCommand.cs:L773]. Without the
    /// option the path comes from <see cref="GetOutputFileNameWithoutSuffix"/>.
    /// </remarks>
    public static Option<string> OutputOption =
        new Option<string>(new string[] { "-o", "--out" },
            "Output file path")
        {
            ArgumentHelpName = "file"
        };

    /// <summary>
    /// <c>-d</c>/<c>--define</c>: one or more conditional compilation symbols.
    /// </summary>
    /// <remarks>
    /// The symbols are added to those bflat predefines: <c>BFLAT</c> in both verbs, and in <c>build</c> also the target
    /// architecture and OS symbols [src/bflat/ILBuildCommand.cs:L142-157], [src/bflat/ILBuildCommand.cs:L184-187].
    /// bflat never defines <c>DEBUG</c> itself (TS-6).
    /// </remarks>
    public static Option<string[]> DefinedSymbolsOption =
        new Option<string[]>(new string[] { "-d", "--define" },
            "Define conditional compilation symbol(s)");

    /// <summary>
    /// <c>-res</c>/<c>--resource</c>: a managed resource to embed, written as
    /// <c>&lt;file&gt;[,&lt;name&gt;[,public|private]]</c>.
    /// </summary>
    /// <remarks>
    /// Both verbs parse the entries with <see cref="GetResourceDescriptions"/> and pass them to the Roslyn emit
    /// [src/bflat/BuildCommand.cs:L256-257], [src/bflat/ILBuildCommand.cs:L99-104].
    /// </remarks>
    public static Option<string[]> ResourceOption =
    new Option<string[]>(new string[] { "-res", "--resource" },
        "Managed resource to include")
    {
        ArgumentHelpName = "<file>[,<name>[,public|private]]",
    };


    /// <summary>
    /// <c>--target</c>: the <see cref="BuildTargetType"/> output kind.
    /// </summary>
    /// <remarks>
    /// When the option is absent the value is 0, which names no member, and the kind is inferred from the sources'
    /// entry point [src/bflat/BuildCommand.cs:L238-244], [src/bflat/ILBuildCommand.cs:L92-94],
    /// [src/bflat/ILBuildCommand.cs:L212-239].
    /// </remarks>
    public static Option<BuildTargetType> TargetOption =
        new Option<BuildTargetType>("--target",
            "Build target");

    /// <summary>
    /// The positional <c>file list</c> of C# source files to compile.
    /// </summary>
    /// <remarks>
    /// When it is empty, <see cref="GetInputFiles"/> supplies every <c>*.cs</c> file under the current directory, and
    /// <see cref="GetOutputFileNameWithoutSuffix"/> names the default output after the current directory.
    /// </remarks>
    public static Argument<string[]> InputFilesArgument = new Argument<string[]>() { HelpName = "file list" };

    /// <summary>
    /// <c>--no-debug-info</c>: a flag that disables the embedded portable PDB.
    /// </summary>
    /// <remarks>
    /// Both verbs then emit without debug information [src/bflat/BuildCommand.cs:L250-252],
    /// [src/bflat/ILBuildCommand.cs:L86-88]. <c>build</c> also generates native code without debug information and
    /// omits <c>/debug</c> from Windows and UEFI links [src/bflat/BuildCommand.cs:L669-670],
    /// [src/bflat/BuildCommand.cs:L862-863].
    /// </remarks>
    public static Option<bool> NoDebugInfoOption = new Option<bool>("--no-debug-info", "Disable generation of debug information");

    /// <summary>
    /// <c>--langversion</c>: the C# language version used to parse the sources.
    /// </summary>
    /// <remarks>
    /// The value is parsed when the compilation is created, and an unrecognised value throws
    /// <see cref="System.Exception"/> [src/bflat/ILBuildCommand.cs:L193-196].
    /// </remarks>
    public static Option<string> LangVersionOption =
        new Option<string>("--langversion",
            "C# language version ('latest', 'default', 'latestmajor', 'preview', or version like '6' or '7.1'");

    /// <summary>
    /// Computes the default output path, without extension, for a verb invoked without <c>-o</c>.
    /// </summary>
    /// <param name="inputFileNames">The input files exactly as specified on the command line, possibly empty.</param>
    /// <returns>A full path in the current directory whose name is the first input's base name, or the current
    /// directory's name when no input is specified.</returns>
    /// <remarks>
    /// Both verbs pass the specified list, not the expanded default list [src/bflat/BuildCommand.cs:L212],
    /// [src/bflat/ILBuildCommand.cs:L76]. The first input's directory is discarded, so the default output is always in
    /// the current directory; the verb then adds the target-specific suffix, and <c>build</c> a <c>lib</c> prefix for
    /// Linux shared libraries [src/bflat/BuildCommand.cs:L274-300], [src/bflat/ILBuildCommand.cs:L89-97].
    /// </remarks>
    public static string GetOutputFileNameWithoutSuffix(string[] inputFileNames)
    {
        string outputFileName;
        if (inputFileNames.Length == 0)
            outputFileName = Path.GetFileName(Directory.GetCurrentDirectory());
        else
            outputFileName = Path.GetFileNameWithoutExtension(inputFileNames[0]);

        outputFileName = Path.Combine(Directory.GetCurrentDirectory(), outputFileName);

        return outputFileName;
    }

    /// <summary>
    /// The layout root holding <c>ref/</c>, <c>lib/</c>, <c>bin/</c> and, for Windows targets, <c>WindowsAPIs.txt</c>.
    /// </summary>
    /// <returns>The value of the <c>BFLAT_HOME</c> environment variable when it is set; otherwise
    /// <see cref="System.AppContext.BaseDirectory"/>, the bflat binary's directory in a shipped layout.</returns>
    /// <remarks>
    /// The value is read once per process, when the type is initialised, and is not validated (TS-19). Consumers
    /// combine it with fixed relative paths [src/bflat/BuildCommand.cs:L354-360], [src/bflat/BuildCommand.cs:L492],
    /// [src/bflat/BuildCommand.cs:L811], [src/bflat/BuildCommand.cs:L1055].
    /// </remarks>
    public static string HomePath { get; } = Environment.GetEnvironmentVariable("BFLAT_HOME") ?? AppContext.BaseDirectory;

    /// <summary>
    /// Resolves the C# source files to compile.
    /// </summary>
    /// <param name="inputFileNames">The input files exactly as specified on the command line, possibly empty.</param>
    /// <returns>The given array unchanged when it is non-empty; otherwise every <c>*.cs</c> file under the current
    /// directory, searched recursively.</returns>
    /// <remarks>
    /// The recursive default can pull in unintended files from subdirectories. Specified paths are not checked here; a
    /// missing file fails when the compilation opens it [src/bflat/ILBuildCommand.cs:L199-201].
    /// </remarks>
    public static string[] GetInputFiles(string[] inputFileNames)
    {
        if (inputFileNames.Length > 0)
            return inputFileNames;

        return Directory.EnumerateFiles(Directory.GetCurrentDirectory(), "*.cs", SearchOption.AllDirectories).ToArray();
    }

    /// <summary>
    /// Builds a compilation's reference list from the user's references and the selected standard library.
    /// </summary>
    /// <param name="referencePaths">The assemblies given with <c>-r</c>.</param>
    /// <param name="stdlib">The standard library selected with <c>--stdlib</c>.</param>
    /// <returns>For <see cref="StandardLibType.None"/>, <paramref name="referencePaths"/> itself; for
    /// <see cref="StandardLibType.Zero"/>, those paths followed by <c>ref/zerolib.dll</c> under <see cref="HomePath"/>;
    /// for <see cref="StandardLibType.DotNet"/>, those paths followed by every <c>*.dll</c> in <c>ref/</c> under
    /// <see cref="HomePath"/> whose name does not end in <c>zerolib.dll</c>.</returns>
    /// <remarks>
    /// The ZeroLib path is added without an existence check. For <see cref="StandardLibType.DotNet"/> the <c>ref/</c>
    /// directory is enumerated, so a missing directory escapes as a file-system exception.
    /// </remarks>
    public static string[] GetReferencePaths(string[] referencePaths, StandardLibType stdlib)
    {
        if (stdlib == StandardLibType.None)
            return referencePaths;

        List<string> result = new List<string>(referencePaths);
        string refPath = Path.Combine(HomePath, "ref");
        if (stdlib == StandardLibType.Zero)
        {
            result.Add(Path.Combine(refPath, "zerolib.dll"));
        }
        else
        {
            foreach (var f in Directory.GetFiles(refPath, "*.dll"))
            {
                if (f.EndsWith("zerolib.dll"))
                    continue;
                result.Add(f);
            }
        }
        return result.ToArray();
    }

    /// <summary>
    /// Converts <c>-res</c> entries into Roslyn manifest resource descriptions.
    /// </summary>
    /// <param name="resinfos">The entries given with <c>-res</c>, each
    /// <c>&lt;file&gt;[,&lt;name&gt;[,public|private]]</c>.</param>
    /// <returns>A lazily evaluated sequence with one <see cref="ResourceDescription"/> per entry.</returns>
    /// <remarks>
    /// Entries are split at every comma, so a file path that contains a comma cannot be given. The name defaults to the
    /// file name without its directory; the resource is private only when the third part is exactly <c>private</c>, and
    /// public otherwise; further parts are ignored. Entries are parsed when the sequence is enumerated, and the file is
    /// opened only when the compiler invokes the data provider during emit, so a missing file is not detected earlier.
    /// </remarks>
    public static IEnumerable<ResourceDescription> GetResourceDescriptions(string[] resinfos)
    {
        foreach (var resinfo in resinfos)
        {
            var components = resinfo.Split(',');
            string fileName = components[0];
            string name = Path.GetFileName(fileName);
            if (components.Length > 1)
            {
                name = components[1];
            }
            bool pub = true;
            if (components.Length > 2)
            {
                pub = components[2] != "private";
            }

            yield return new ResourceDescription(name, () => File.OpenRead(fileName), pub);
        }
    }
}

/// <summary>
/// Output kind requested with <c>--target</c>.
/// </summary>
/// <remarks>
/// Numbering starts at 1, so the default value 0 names no member and means "not given": both verbs then infer the kind
/// from the sources [src/bflat/BuildCommand.cs:L238-244], [src/bflat/ILBuildCommand.cs:L176-239].
/// </remarks>
public enum BuildTargetType
{
    /// <summary>
    /// Console executable; Windows targets link it with <c>/subsystem:console</c> [src/bflat/BuildCommand.cs:L834-835],
    /// and <c>build-il</c> emits a console application [src/bflat/ILBuildCommand.cs:L180].
    /// </summary>
    Exe = 1,
    /// <summary>
    /// Windows GUI executable; Windows targets link it with <c>/subsystem:windows</c>
    /// [src/bflat/BuildCommand.cs:L836-837], and <c>build-il</c> emits a Windows application
    /// [src/bflat/ILBuildCommand.cs:L179].
    /// </summary>
    WinExe,
    /// <summary>
    /// Shared library: <c>build</c> links a native shared library with a generated exports file
    /// [src/bflat/BuildCommand.cs:L770-782], and <c>build-il</c> emits a library assembly
    /// [src/bflat/ILBuildCommand.cs:L178].
    /// </summary>
    Shared,
}

/// <summary>
/// Standard library selected with <c>--stdlib</c>.
/// </summary>
/// <remarks>
/// It determines the reference assemblies (<see cref="CommonOptions.GetReferencePaths"/>) and, in <c>build</c>, the
/// system module and whether the non-DotNet process-wide compiler settings are written
/// [src/bflat/BuildCommand.cs:L315-329].
/// </remarks>
public enum StandardLibType
{
    /// <summary>
    /// The full .NET library from the layout, and the default; in <c>build</c> its system module is
    /// <c>System.Private.CoreLib</c> [src/bflat/BuildCommand.cs:L43], [src/bflat/BuildCommand.cs:L315].
    /// </summary>
    DotNet,
    /// <summary>
    /// No standard library: no layout reference assembly is added.
    /// </summary>
    /// <remarks>
    /// In <c>build</c>, with no <c>-r</c> reference the compiled module becomes the system module
    /// [src/bflat/BuildCommand.cs:L316-317], and the non-DotNet process-wide compiler settings are written
    /// [src/bflat/BuildCommand.cs:L321-329].
    /// </remarks>
    None,
    /// <summary>
    /// ZeroLib: <c>ref/zerolib.dll</c> is referenced and, in <c>build</c>, <c>zerolib</c> becomes the system module
    /// [src/bflat/BuildCommand.cs:L318-319].
    /// </summary>
    /// <remarks>
    /// <c>build</c> writes the non-DotNet process-wide compiler settings [src/bflat/BuildCommand.cs:L321-329].
    /// </remarks>
    Zero,
}

/// <summary>
/// Target operating system of <c>build</c>, given with <c>--os</c> or taken from the host.
/// </summary>
/// <remarks>
/// This global-namespace enum is distinct from <c>Internal.TypeSystem.TargetOS</c>: <c>build</c> maps
/// <see cref="TargetOS.Windows"/> and <see cref="TargetOS.UEFI"/> to the type system's Windows and
/// <see cref="TargetOS.Linux"/> to its Linux [src/bflat/BuildCommand.cs:L302-306]. The value also selects the
/// predefined symbol <c>WINDOWS</c>, <c>LINUX</c> or <c>UEFI</c> [src/bflat/ILBuildCommand.cs:L151-156].
/// </remarks>
public enum TargetOS
{
    /// <summary>
    /// No target: option parsing never produces it [src/bflat/BuildCommand.cs:L170-205], and
    /// <c>ILBuildCommand.CreateCompilation</c> has no arm for it [src/bflat/ILBuildCommand.cs:L151-156].
    /// </summary>
    Unknown,
    /// <summary>
    /// PE output for Windows, linked by lld in its <c>link</c> flavour [src/bflat/BuildCommand.cs:L818-820].
    /// </summary>
    Windows,
    /// <summary>
    /// ELF output for Linux, linked by lld in its <c>ld</c> flavour [src/bflat/BuildCommand.cs:L899-901].
    /// </summary>
    Linux,
    /// <summary>
    /// PE EFI application, linked with <c>/subsystem:EFI_APPLICATION</c> and the entry point <c>EfiMain</c>
    /// [src/bflat/BuildCommand.cs:L832-841].
    /// </summary>
    UEFI,
}
