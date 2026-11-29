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
/// files, reference assemblies, managed resources, the default output name and the layout root
/// [src/bflat/CommonOptions.cs:L24-142].
/// </summary>
/// <remarks>
/// Both verbs register the same static instances in their command factories [src/bflat/BuildCommand.cs:L93-132],
/// [src/bflat/ILBuildCommand.cs:L40-60], so they share each option's alias set (for example <c>-o</c> and
/// <c>--out</c>) and help text [src/bflat/CommonOptions.cs:L26-74]; what a verb does with the value is decided by that
/// verb, as <see cref="VerbosityOption"/> shows.
/// </remarks>
internal static class CommonOptions
{
    /// <summary>
    /// <c>-r</c>/<c>--reference</c>: a file list of additional .NET assemblies to reference
    /// [src/bflat/CommonOptions.cs:L26-31].
    /// </summary>
    /// <remarks>
    /// Both verbs pass the value through <see cref="GetReferencePaths"/> [src/bflat/BuildCommand.cs:L168],
    /// [src/bflat/ILBuildCommand.cs:L67-69], which appends the layout's reference assemblies according to
    /// <c>--stdlib</c> [src/bflat/CommonOptions.cs:L99-120].
    /// </remarks>
    public static Option<string[]> ReferencesOption =
        new Option<string[]>(new string[] { "-r", "--reference" },
            "Additional .NET assemblies to include")
        {
            ArgumentHelpName = "file list"
        };

    /// <summary>
    /// <c>--verbose</c>: a flag that enables verbose logging [src/bflat/CommonOptions.cs:L33-35].
    /// </summary>
    /// <remarks>
    /// <c>build</c> passes the value to its compiler logger [src/bflat/BuildCommand.cs:L217-218]; <c>build-il</c>
    /// registers the option [src/bflat/ILBuildCommand.cs:L49] but never reads it (TS-10)
    /// [`git grep -n -e VerbosityOption --and --not -e "^ *CommonOptions.VerbosityOption,$" 5c2a614 -- src/bflat/ILBuildCommand.cs`: no match].
    /// </remarks>
    public static Option<bool> VerbosityOption =
        new Option<bool>("--verbose",
            "Enable verbose logging");

    /// <summary>
    /// <c>--stdlib</c>: the <see cref="StandardLibType"/> that selects the standard library to compile against
    /// [src/bflat/CommonOptions.cs:L37-39].
    /// </summary>
    /// <remarks>
    /// When the option is absent the value is <see cref="StandardLibType.DotNet"/>, the enum's zero value
    /// [src/bflat/CommonOptions.cs:L151-156] and the documented default [README.md:L54]. The value drives
    /// <see cref="GetReferencePaths"/> [src/bflat/CommonOptions.cs:L99-120] and, in <c>build</c>, the system module and
    /// the process-wide compiler settings [src/bflat/BuildCommand.cs:L315-329].
    /// </remarks>
    public static Option<StandardLibType> StdLibOption =
        new Option<StandardLibType>("--stdlib",
            "C# standard library to use");

    /// <summary>
    /// <c>--deterministic</c>: a flag that requests deterministic outputs, including timestamps
    /// [src/bflat/CommonOptions.cs:L41-43].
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
    /// <c>-o</c>/<c>--out</c>: the output file path [src/bflat/CommonOptions.cs:L45-50].
    /// </summary>
    /// <remarks>
    /// Its file name without extension becomes the compiled module name [src/bflat/BuildCommand.cs:L209-222],
    /// [src/bflat/ILBuildCommand.cs:L73-80]. A given path is used as written, with no suffix added, for the linked
    /// <c>build</c> output [src/bflat/BuildCommand.cs:L274] and for the <c>build-il</c> output
    /// [src/bflat/ILBuildCommand.cs:L89-97]. <c>build</c> derives its object and exports file paths from it by changing
    /// the extension, so intermediates are placed beside the output [src/bflat/BuildCommand.cs:L764],
    /// [src/bflat/BuildCommand.cs:L773]. With <c>build -c</c> no linked file is written: the object file is the given
    /// path with its extension, if any, replaced by <c>.obj</c> for Windows and UEFI targets or <c>.o</c> otherwise
    /// [src/bflat/BuildCommand.cs:L764], and the handler returns before linking [src/bflat/BuildCommand.cs:L794-797].
    /// Without the option the path starts from <see cref="GetOutputFileNameWithoutSuffix"/>
    /// [src/bflat/BuildCommand.cs:L209-212], [src/bflat/ILBuildCommand.cs:L73-76].
    /// </remarks>
    public static Option<string> OutputOption =
        new Option<string>(new string[] { "-o", "--out" },
            "Output file path")
        {
            ArgumentHelpName = "file"
        };

    /// <summary>
    /// <c>-d</c>/<c>--define</c>: one or more conditional compilation symbols [src/bflat/CommonOptions.cs:L52-54].
    /// </summary>
    /// <remarks>
    /// The symbols are added to those bflat predefines: <c>BFLAT</c> in both verbs
    /// [src/bflat/ILBuildCommand.cs:L184-187], and in <c>build</c> also the target architecture and OS symbols, because
    /// <c>build</c> calls the public <c>ILBuildCommand.CreateCompilation</c> overload
    /// [src/bflat/BuildCommand.cs:L225-234], [src/bflat/ILBuildCommand.cs:L142-157]. Neither verb defines <c>DEBUG</c>
    /// itself (TS-6) [`git grep -n DEBUG 5c2a614 -- src/bflat/ILBuildCommand.cs src/bflat/BuildCommand.cs`: no match].
    /// </remarks>
    public static Option<string[]> DefinedSymbolsOption =
        new Option<string[]>(new string[] { "-d", "--define" },
            "Define conditional compilation symbol(s)");

    /// <summary>
    /// <c>-res</c>/<c>--resource</c>: a managed resource to embed, written as
    /// <c>&lt;file&gt;[,&lt;name&gt;[,public|private]]</c> [src/bflat/CommonOptions.cs:L56-61].
    /// </summary>
    /// <remarks>
    /// Both verbs parse the entries with <see cref="GetResourceDescriptions"/> [src/bflat/CommonOptions.cs:L122-141]
    /// and pass them to the Roslyn emit [src/bflat/BuildCommand.cs:L256-257], [src/bflat/ILBuildCommand.cs:L99-104].
    /// </remarks>
    public static Option<string[]> ResourceOption =
    new Option<string[]>(new string[] { "-res", "--resource" },
        "Managed resource to include")
    {
        ArgumentHelpName = "<file>[,<name>[,public|private]]",
    };


    /// <summary>
    /// <c>--target</c>: the <see cref="BuildTargetType"/> output kind [src/bflat/CommonOptions.cs:L64-66].
    /// </summary>
    /// <remarks>
    /// When the option is absent the value is 0, which names no member [src/bflat/CommonOptions.cs:L144-149], and two
    /// separate inferences replace it. Roslyn's output kind, in both verbs, comes from a syntax check: a method named
    /// <c>Main</c> whose syntax contains a <c>static</c> keyword and that declares at most one parameter, or any
    /// top-level statement, makes a console application, and anything else a library
    /// [src/bflat/ILBuildCommand.cs:L176-182], [src/bflat/ILBuildCommand.cs:L212-239]. <c>build</c> then queries the
    /// compilation's semantic entry point and treats the output as a shared library when there is none and as an
    /// executable otherwise [src/bflat/BuildCommand.cs:L237-248]; <c>build-il</c> uses the same query only to choose
    /// its default <c>.dll</c> or <c>.exe</c> suffix [src/bflat/ILBuildCommand.cs:L89-97].
    /// </remarks>
    public static Option<BuildTargetType> TargetOption =
        new Option<BuildTargetType>("--target",
            "Build target");

    /// <summary>
    /// The positional <c>file list</c> of C# source files to compile [src/bflat/CommonOptions.cs:L68].
    /// </summary>
    /// <remarks>
    /// When it is empty, <see cref="GetInputFiles"/> supplies every <c>*.cs</c> file under the current directory
    /// [src/bflat/CommonOptions.cs:L91-97], and <see cref="GetOutputFileNameWithoutSuffix"/> names the default output
    /// after the current directory [src/bflat/CommonOptions.cs:L79-80].
    /// </remarks>
    public static Argument<string[]> InputFilesArgument = new Argument<string[]>() { HelpName = "file list" };

    /// <summary>
    /// <c>--no-debug-info</c>: a flag [src/bflat/CommonOptions.cs:L70] that disables the embedded portable PDB
    /// [src/bflat/BuildCommand.cs:L250-252], [src/bflat/ILBuildCommand.cs:L86-88].
    /// </summary>
    /// <remarks>
    /// Both verbs then emit without debug information [src/bflat/BuildCommand.cs:L250-252],
    /// [src/bflat/ILBuildCommand.cs:L86-88]. <c>build</c> also generates native code without debug information and
    /// omits <c>/debug</c> from Windows and UEFI links [src/bflat/BuildCommand.cs:L669-670],
    /// [src/bflat/BuildCommand.cs:L862-863].
    /// </remarks>
    public static Option<bool> NoDebugInfoOption = new Option<bool>("--no-debug-info", "Disable generation of debug information");

    /// <summary>
    /// <c>--langversion</c>: a single language-version string, such as <c>latest</c> or <c>7.1</c>, that sets the C#
    /// language version used to parse the sources [src/bflat/CommonOptions.cs:L72-74].
    /// </summary>
    /// <remarks>
    /// The value is parsed when the compilation is created, and an unrecognised value throws
    /// <see cref="System.Exception"/> [src/bflat/ILBuildCommand.cs:L193-196].
    /// </remarks>
    public static Option<string> LangVersionOption =
        new Option<string>("--langversion",
            "C# language version ('latest', 'default', 'latestmajor', 'preview', or version like '6' or '7.1'");

    /// <summary>
    /// Computes the default output path stem, without a suffix, for a verb invoked without <c>-o</c>
    /// [src/bflat/CommonOptions.cs:L76-87].
    /// </summary>
    /// <param name="inputFileNames">The input files exactly as specified on the command line, possibly empty
    /// [src/bflat/BuildCommand.cs:L165], [src/bflat/BuildCommand.cs:L212], [src/bflat/ILBuildCommand.cs:L64],
    /// [src/bflat/ILBuildCommand.cs:L76].</param>
    /// <returns>A full path in the current directory [src/bflat/CommonOptions.cs:L84] whose last component is the
    /// first input's file name without its extension [src/bflat/CommonOptions.cs:L82], or the current directory's name
    /// when no input is specified [src/bflat/CommonOptions.cs:L79-80].</returns>
    /// <remarks>
    /// Both verbs pass the specified list, not the expanded default list [src/bflat/BuildCommand.cs:L212],
    /// [src/bflat/ILBuildCommand.cs:L76]. The first input's directory is discarded, so the default output is always in
    /// the current directory [src/bflat/CommonOptions.cs:L82-84]. Whether a suffix follows depends on the verb and
    /// target: <c>build</c> appends <c>.exe</c> for a Windows executable and <c>.dll</c> for a Windows shared library,
    /// <c>.efi</c> for UEFI, and <c>.so</c> with a <c>lib</c> prefix for a Linux shared library, while a Linux
    /// executable gets no suffix [src/bflat/BuildCommand.cs:L274-300]; <c>build-il</c> appends <c>.dll</c> or
    /// <c>.exe</c> [src/bflat/ILBuildCommand.cs:L89-97]. With no input the name is taken from the current directory
    /// [src/bflat/CommonOptions.cs:L79-80]. Assumption: at a file-system root the current directory has no name
    /// component, so the stem is the root path itself (reason: .NET path behaviour, outside the repository).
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
    /// The layout root holding <c>ref/</c>, <c>lib/</c>, <c>bin/</c> and, for Windows targets, <c>WindowsAPIs.txt</c>
    /// [src/bflat/CommonOptions.cs:L105], [src/bflat/BuildCommand.cs:L360], [src/bflat/BuildCommand.cs:L811],
    /// [src/bflat/BuildCommand.cs:L490-492].
    /// </summary>
    /// <returns>The value of the <c>BFLAT_HOME</c> environment variable when it is set; otherwise
    /// <see cref="System.AppContext.BaseDirectory"/> [src/bflat/CommonOptions.cs:L89]. Assumption: in a shipped layout
    /// that is the bflat binary's directory (reason: .NET runtime behaviour, outside the repository).</returns>
    /// <remarks>
    /// The value is read once per process, when the type is initialised, and is not validated (TS-19)
    /// [src/bflat/CommonOptions.cs:L89]. Consumers combine it with fixed relative paths
    /// [src/bflat/BuildCommand.cs:L354-360], [src/bflat/BuildCommand.cs:L492], [src/bflat/BuildCommand.cs:L811],
    /// [src/bflat/BuildCommand.cs:L1055].
    /// </remarks>
    public static string HomePath { get; } = Environment.GetEnvironmentVariable("BFLAT_HOME") ?? AppContext.BaseDirectory;

    /// <summary>
    /// Resolves the C# source files to compile [src/bflat/CommonOptions.cs:L91-97].
    /// </summary>
    /// <param name="inputFileNames">The input files exactly as specified on the command line, possibly empty
    /// [src/bflat/BuildCommand.cs:L165-166], [src/bflat/ILBuildCommand.cs:L64-65].</param>
    /// <returns>The given array unchanged when it is non-empty [src/bflat/CommonOptions.cs:L93-94]; otherwise every
    /// <c>*.cs</c> file under the current directory, searched recursively [src/bflat/CommonOptions.cs:L96].</returns>
    /// <remarks>
    /// The recursive default can pull in unintended files from subdirectories [src/bflat/CommonOptions.cs:L96].
    /// Specified paths are not checked here [src/bflat/CommonOptions.cs:L93-94]; a missing file fails when the
    /// compilation opens it [src/bflat/ILBuildCommand.cs:L199-201].
    /// </remarks>
    public static string[] GetInputFiles(string[] inputFileNames)
    {
        if (inputFileNames.Length > 0)
            return inputFileNames;

        return Directory.EnumerateFiles(Directory.GetCurrentDirectory(), "*.cs", SearchOption.AllDirectories).ToArray();
    }

    /// <summary>
    /// Builds a compilation's reference list from the user's references and the selected standard library
    /// [src/bflat/CommonOptions.cs:L99-120].
    /// </summary>
    /// <param name="referencePaths">The assemblies given with <c>-r</c> [src/bflat/BuildCommand.cs:L168],
    /// [src/bflat/ILBuildCommand.cs:L67-68].</param>
    /// <param name="stdlib">The standard library selected with <c>--stdlib</c> [src/bflat/BuildCommand.cs:L164],
    /// [src/bflat/ILBuildCommand.cs:L69].</param>
    /// <returns>For <see cref="StandardLibType.None"/>, <paramref name="referencePaths"/> itself
    /// [src/bflat/CommonOptions.cs:L101-102]; for <see cref="StandardLibType.Zero"/>, those paths followed by
    /// <c>ref/zerolib.dll</c> under <see cref="HomePath"/> [src/bflat/CommonOptions.cs:L104-109]; for
    /// <see cref="StandardLibType.DotNet"/>, those paths followed by every <c>*.dll</c> in <c>ref/</c> under
    /// <see cref="HomePath"/> whose name does not end in <c>zerolib.dll</c>
    /// [src/bflat/CommonOptions.cs:L110-119].</returns>
    /// <remarks>
    /// The ZeroLib path is added without an existence check [src/bflat/CommonOptions.cs:L108]. For
    /// <see cref="StandardLibType.DotNet"/> the <c>ref/</c> directory is enumerated with no handler here, so a missing
    /// directory escapes as a file-system exception [src/bflat/CommonOptions.cs:L112].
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
    /// Converts <c>-res</c> entries into Roslyn manifest resource descriptions [src/bflat/CommonOptions.cs:L122-141].
    /// </summary>
    /// <param name="resinfos">The entries given with <c>-res</c> [src/bflat/BuildCommand.cs:L256],
    /// [src/bflat/ILBuildCommand.cs:L99], each <c>&lt;file&gt;[,&lt;name&gt;[,public|private]]</c>
    /// [src/bflat/CommonOptions.cs:L56-61], [src/bflat/CommonOptions.cs:L122-141].</param>
    /// <returns>A lazily evaluated sequence with one <see cref="ResourceDescription"/> per entry
    /// [src/bflat/CommonOptions.cs:L124-140].</returns>
    /// <remarks>
    /// Entries are split at every comma, so a file path that contains a comma cannot be given
    /// [src/bflat/CommonOptions.cs:L126-127]. The name defaults to the file name without its directory
    /// [src/bflat/CommonOptions.cs:L128-132]; the resource is private only when the third part is exactly
    /// <c>private</c>, and public otherwise [src/bflat/CommonOptions.cs:L133-137]; further parts are ignored
    /// [src/bflat/CommonOptions.cs:L126-137]. Entries are parsed when the sequence is enumerated, and the file is
    /// opened only when the compiler invokes the data provider during emit [src/bflat/CommonOptions.cs:L139],
    /// [src/bflat/BuildCommand.cs:L256-257], so a missing file is not detected earlier.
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
/// Output kind requested with <c>--target</c> [src/bflat/CommonOptions.cs:L64-66].
/// </summary>
/// <remarks>
/// Numbering starts at 1 [src/bflat/CommonOptions.cs:L144-149], so the default value 0 names no member and means
/// "not given": both verbs then infer the kind from the sources [src/bflat/BuildCommand.cs:L238-244],
/// [src/bflat/ILBuildCommand.cs:L176-239], by the syntax check and the entry-point query that
/// <see cref="CommonOptions.TargetOption"/> describes.
/// </remarks>
public enum BuildTargetType
{
    /// <summary>
    /// Console executable; Windows targets link it with <c>/subsystem:console</c> [src/bflat/BuildCommand.cs:L834-835],
    /// and <c>build-il</c> emits a console application [src/bflat/ILBuildCommand.cs:L180].
    /// </summary>
    Exe = 1,
    /// <summary>
    /// Executable that selects the GUI subsystem, <c>/subsystem:windows</c>, only on a Windows link
    /// [src/bflat/BuildCommand.cs:L834-837]; <c>build-il</c> emits it with Roslyn's Windows application output kind
    /// [src/bflat/ILBuildCommand.cs:L179].
    /// </summary>
    /// <remarks>
    /// It is not inherently a Windows GUI binary: a Linux link takes the same executable path as
    /// <see cref="Exe"/> and produces an ordinary ELF executable [src/bflat/BuildCommand.cs:L919-936],
    /// [src/bflat/BuildCommand.cs:L970-977], and a UEFI link uses the EFI subsystem instead
    /// [src/bflat/BuildCommand.cs:L832-833].
    /// </remarks>
    WinExe,
    /// <summary>
    /// Shared library: <c>build</c> treats the output as a native library and generates an exports file for it
    /// [src/bflat/BuildCommand.cs:L237-248], [src/bflat/BuildCommand.cs:L770-782], and <c>build-il</c> emits a library
    /// assembly [src/bflat/ILBuildCommand.cs:L178].
    /// </summary>
    /// <remarks>
    /// The exports file is written beside the output before the <c>-c</c> check [src/bflat/BuildCommand.cs:L770-782],
    /// so <c>-c</c> keeps it and returns before linking [src/bflat/BuildCommand.cs:L794-797]. When <c>build</c> links,
    /// a Windows target links a DLL with <c>/dll</c> and the generated <c>.def</c> exports file
    /// [src/bflat/BuildCommand.cs:L853-859], and a Linux target links with <c>-shared</c> and the generated version
    /// script [src/bflat/BuildCommand.cs:L960-969]. A UEFI target takes the EFI branch instead, with
    /// <c>/subsystem:EFI_APPLICATION</c> and <c>/entry:EfiMain</c> [src/bflat/BuildCommand.cs:L832-841], so neither
    /// <c>/dll</c> nor the exports file reaches its link [src/bflat/BuildCommand.cs:L839-859].
    /// </remarks>
    Shared,
}

/// <summary>
/// Standard library selected with <c>--stdlib</c> [src/bflat/CommonOptions.cs:L37-39].
/// </summary>
/// <remarks>
/// It determines the reference assemblies (<see cref="CommonOptions.GetReferencePaths"/>)
/// [src/bflat/CommonOptions.cs:L99-120] and, in <c>build</c>, the system module and whether the non-DotNet
/// process-wide compiler settings are written [src/bflat/BuildCommand.cs:L315-329].
/// </remarks>
public enum StandardLibType
{
    /// <summary>
    /// The full .NET library from the layout [src/bflat/CommonOptions.cs:L110-118] and, as the zero value, the default
    /// [src/bflat/CommonOptions.cs:L151-156], [README.md:L54]; in <c>build</c> its system module is
    /// <c>System.Private.CoreLib</c> [src/bflat/BuildCommand.cs:L43], [src/bflat/BuildCommand.cs:L315].
    /// </summary>
    DotNet,
    /// <summary>
    /// No standard library: no layout reference assembly is added [src/bflat/CommonOptions.cs:L101-102].
    /// </summary>
    /// <remarks>
    /// In <c>build</c>, with no <c>-r</c> reference the compiled module becomes the system module
    /// [src/bflat/BuildCommand.cs:L316-317], and the non-DotNet process-wide compiler settings are written
    /// [src/bflat/BuildCommand.cs:L321-329].
    /// </remarks>
    None,
    /// <summary>
    /// ZeroLib: <c>ref/zerolib.dll</c> is referenced [src/bflat/CommonOptions.cs:L106-109] and, in <c>build</c>,
    /// <c>zerolib</c> becomes the system module [src/bflat/BuildCommand.cs:L318-319].
    /// </summary>
    /// <remarks>
    /// <c>build</c> writes the non-DotNet process-wide compiler settings [src/bflat/BuildCommand.cs:L321-329].
    /// </remarks>
    Zero,
}

/// <summary>
/// Target operating system of <c>build</c>, given with <c>--os</c> or taken from the host
/// [src/bflat/BuildCommand.cs:L170-205].
/// </summary>
/// <remarks>
/// This global-namespace enum [src/bflat/CommonOptions.cs:L158-164] is distinct from
/// <c>Internal.TypeSystem.TargetOS</c>: <c>build</c> maps <see cref="TargetOS.Windows"/> and
/// <see cref="TargetOS.UEFI"/> to the type system's Windows and <see cref="TargetOS.Linux"/> to its Linux
/// [src/bflat/BuildCommand.cs:L302-306]. The value also selects the predefined symbol <c>WINDOWS</c>, <c>LINUX</c> or
/// <c>UEFI</c> [src/bflat/ILBuildCommand.cs:L151-156].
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
