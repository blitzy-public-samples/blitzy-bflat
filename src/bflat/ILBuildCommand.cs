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

#pragma warning disable 8509

using System;
using System.Collections.Generic;
using System.CommandLine;
using System.CommandLine.Parsing;
using System.IO;
using System.Linq;
using System.Threading;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Emit;
using Microsoft.CodeAnalysis.Text;

using Internal.TypeSystem;

/// <summary>
/// The <c>build-il</c> verb: compiles C# sources into an IL assembly with Roslyn and performs no native compilation.
/// It also provides the C# compilation factory that <c>build</c> uses [src/bflat/BuildCommand.cs:L225-234].
/// </summary>
/// <remarks>
/// Both verbs reach Roslyn through one private factory [src/bflat/ILBuildCommand.cs:L166-247], whose contract is this.
/// The output kind follows the requested <see cref="BuildTargetType"/>. When none is requested, a method declaration
/// named <c>Main</c> that contains a <c>static</c> token and declares zero or one parameter, or any global statement,
/// makes a console application, and anything else makes a library [src/bflat/ILBuildCommand.cs:L176-239]. <c>BFLAT</c>
/// is appended to the given symbols [src/bflat/ILBuildCommand.cs:L184-187]. Every reference is loaded from its file,
/// and the language version is parsed next: an unrecognised value throws <see cref="System.Exception"/> before any
/// source file is read [src/bflat/ILBuildCommand.cs:L189-196]. A source path that is not rooted is resolved against
/// the current directory, a rooted one is kept as given, and the syntax tree carries the resulting path (TS-20)
/// [src/bflat/ILBuildCommand.cs:L206-209]. Unsafe code is allowed, and the compilation is deterministic only when the
/// caller requests it [src/bflat/ILBuildCommand.cs:L241-246].
/// </remarks>
internal class ILBuildCommand : CommandBase
{
    private ILBuildCommand() { }

    private static Option<bool> OptimizeOption = new Option<bool>("-O", "Enable optimizations");

    /// <summary>
    /// Creates the <c>build-il</c> command.
    /// </summary>
    /// <returns>The <c>build-il</c> <see cref="Command"/>: the file-list argument and 11 options, ten shared
    /// <see cref="CommonOptions"/> options plus <c>-O</c>, with a new <see cref="ILBuildCommand"/> as its handler
    /// [src/bflat/ILBuildCommand.cs:L42-57].</returns>
    /// <remarks>
    /// The shared option instances are the ones <c>build</c> also registers [src/bflat/BuildCommand.cs:L93-132].
    /// <c>--verbose</c> is registered [src/bflat/ILBuildCommand.cs:L49] but never read by <see cref="Handle"/>
    /// (TS-10): no other line of the file refers to the option
    /// [`git grep -n -e VerbosityOption --and --not -e "CommonOptions.VerbosityOption,$" 5c2a614 -- src/bflat/ILBuildCommand.cs`: no match].
    /// </remarks>
    public static Command Create()
    {
        var command = new Command("build-il", "Compiles the specified C# source files into IL format")
        {
            CommonOptions.InputFilesArgument,
            CommonOptions.DefinedSymbolsOption,
            CommonOptions.ReferencesOption,
            CommonOptions.StdLibOption,
            CommonOptions.DeterministicOption,
            CommonOptions.VerbosityOption,
            CommonOptions.OutputOption,
            CommonOptions.TargetOption,
            CommonOptions.ResourceOption,
            CommonOptions.NoDebugInfoOption,
            CommonOptions.LangVersionOption,
            OptimizeOption,
        };
        command.Handler = new ILBuildCommand();

        return command;
    }

    /// <summary>
    /// Compiles the C# sources named on the <c>build-il</c> command line, or every file matching <c>*.cs</c> under the
    /// current directory and its subdirectories when none is named [src/bflat/ILBuildCommand.cs:L64-65],
    /// [src/bflat/CommonOptions.cs:L91-97], and writes the IL assembly [src/bflat/ILBuildCommand.cs:L102-105].
    /// </summary>
    /// <param name="result">The parsed <c>build-il</c> command line.</param>
    /// <returns>0 on success; 1 on compile errors [src/bflat/ILBuildCommand.cs:L107-128].</returns>
    /// <exception cref="System.Exception">Thrown by the private compilation factory when <c>--langversion</c> is not
    /// recognised [src/bflat/ILBuildCommand.cs:L193-196].</exception>
    /// <remarks>
    /// <c>-O</c> selects <see cref="OptimizationLevel.Release"/>, otherwise <see cref="OptimizationLevel.Debug"/>
    /// [src/bflat/ILBuildCommand.cs:L71]. The compilation is deterministic only with <c>--deterministic</c>
    /// [src/bflat/ILBuildCommand.cs:L79-84]. <c>BFLAT</c> is the only symbol added automatically, appended to the
    /// <c>-d</c> symbols [src/bflat/ILBuildCommand.cs:L184-187]. The <c>-d</c> symbols are passed on as given, so an
    /// OS, architecture or <c>DEBUG</c> symbol is predefined only when <c>-d</c> names it (TS-6)
    /// [src/bflat/CommonOptions.cs:L52-54], [src/bflat/ILBuildCommand.cs:L66], [src/bflat/ILBuildCommand.cs:L80-84].
    /// A portable PDB is embedded unless <c>--no-debug-info</c> is given
    /// [src/bflat/ILBuildCommand.cs:L86-88]. The assembly name is the output file name without its extension
    /// [src/bflat/ILBuildCommand.cs:L73-80], [src/bflat/ILBuildCommand.cs:L96]. Without <c>-o</c>, the output is the
    /// <see cref="CommonOptions.GetOutputFileNameWithoutSuffix"/> path plus <c>.dll</c> for a library
    /// (<see cref="BuildTargetType.Shared"/> requested with <c>--target</c>, or no <c>--target</c> and no entry point)
    /// and <c>.exe</c> otherwise [src/bflat/ILBuildCommand.cs:L89-97]. The output file is created before emit, so an
    /// existing file is overwritten [src/bflat/ILBuildCommand.cs:L101-105]. On compile errors the errors and the
    /// warnings reported as errors are written to stderr, deletion of the output is attempted with failures ignored,
    /// and 1 is returned [src/bflat/ILBuildCommand.cs:L107-126].
    /// </remarks>
    public override int Handle(ParseResult result)
    {
        string[] userSpecifiedInputFiles = result.GetValueForArgument(CommonOptions.InputFilesArgument);
        string[] inputFiles = CommonOptions.GetInputFiles(userSpecifiedInputFiles);
        string[] defines = result.GetValueForOption(CommonOptions.DefinedSymbolsOption);
        string[] references = CommonOptions.GetReferencePaths(
            result.GetValueForOption(CommonOptions.ReferencesOption),
            result.GetValueForOption(CommonOptions.StdLibOption));

        OptimizationLevel optimizationLevel = result.GetValueForOption(OptimizeOption) ? OptimizationLevel.Release : OptimizationLevel.Debug;

        string userSpecificedOutputFileName = result.GetValueForOption(CommonOptions.OutputOption);
        string outputNameWithoutSuffix =
            userSpecificedOutputFileName != null ? Path.GetFileNameWithoutExtension(userSpecificedOutputFileName) :
            CommonOptions.GetOutputFileNameWithoutSuffix(userSpecifiedInputFiles);

        BuildTargetType buildTargetType = result.GetValueForOption(CommonOptions.TargetOption);
        bool deterministic = result.GetValueForOption(CommonOptions.DeterministicOption);
        CSharpCompilation compilation = CreateCompilation(Path.GetFileName(outputNameWithoutSuffix), inputFiles, references, defines,
            optimizationLevel,
            buildTargetType,
            deterministic,
            result.GetValueForOption(CommonOptions.LangVersionOption));

        DebugInformationFormat debugInfoFormat = result.GetValueForOption(CommonOptions.NoDebugInfoOption)
            ? 0 : DebugInformationFormat.Embedded;
        var emitOptions = new EmitOptions(debugInformationFormat: debugInfoFormat);
        string outputFileName = userSpecificedOutputFileName;
        if (outputFileName == null)
        {
            bool isLibrary = buildTargetType == 0 ?
                compilation.GetEntryPoint(CancellationToken.None) == null :
                buildTargetType == BuildTargetType.Shared;
            string suffix = isLibrary ? ".dll" : ".exe";
            outputFileName = outputNameWithoutSuffix + suffix;
        }

        var resinfos = CommonOptions.GetResourceDescriptions(result.GetValueForOption(CommonOptions.ResourceOption));

        EmitResult compResult;
        using (var fs = File.Create(outputFileName))
        {
            compResult = compilation.Emit(fs, manifestResources: resinfos, options: emitOptions);
        }

        if (!compResult.Success)
        {
            IEnumerable<Diagnostic> failures = compResult.Diagnostics.Where(diagnostic =>
                diagnostic.IsWarningAsError ||
                diagnostic.Severity == DiagnosticSeverity.Error);

            foreach (Diagnostic diagnostic in failures)
            {
                Console.Error.WriteLine(diagnostic.ToString());
            }

            try
            {
                if (File.Exists(outputFileName))
                    File.Delete(outputFileName);
            }
            catch { }

            return 1;
        }

        return 0;
    }

    /// <summary>
    /// Creates the Roslyn compilation of a native build's sources, with the target's architecture and OS symbols
    /// predefined; <c>build</c> calls it [src/bflat/BuildCommand.cs:L225-234].
    /// </summary>
    /// <param name="moduleName">The compilation's assembly name [src/bflat/ILBuildCommand.cs:L159],
    /// [src/bflat/ILBuildCommand.cs:L246].</param>
    /// <param name="inputFiles">Paths of the C# source files, each opened and parsed into one syntax tree
    /// [src/bflat/ILBuildCommand.cs:L159], [src/bflat/ILBuildCommand.cs:L198-209].</param>
    /// <param name="references">Paths of the reference assemblies, each loaded from its file
    /// [src/bflat/ILBuildCommand.cs:L159], [src/bflat/ILBuildCommand.cs:L189-191].</param>
    /// <param name="userDefines">The caller's conditional compilation symbols; <c>build</c> passes those given with
    /// <c>-d</c> [src/bflat/BuildCommand.cs:L167].</param>
    /// <param name="optimizationLevel">The Roslyn optimization level of the compilation options
    /// [src/bflat/ILBuildCommand.cs:L159-160], [src/bflat/ILBuildCommand.cs:L244].</param>
    /// <param name="buildTargetType">The requested output kind: <see cref="BuildTargetType.Shared"/>,
    /// <see cref="BuildTargetType.WinExe"/> or <see cref="BuildTargetType.Exe"/>; any other value, such as 0, leaves
    /// the kind to be inferred from the sources [src/bflat/ILBuildCommand.cs:L161],
    /// [src/bflat/ILBuildCommand.cs:L176-182], [src/bflat/ILBuildCommand.cs:L212-239].</param>
    /// <param name="arch">The target architecture, which selects the architecture symbol
    /// [src/bflat/ILBuildCommand.cs:L144-150].</param>
    /// <param name="os">The target operating system, which selects the OS symbol
    /// [src/bflat/ILBuildCommand.cs:L151-156].</param>
    /// <param name="languageVersion">The C# language version as text, parsed before any source file is read
    /// [src/bflat/ILBuildCommand.cs:L163], [src/bflat/ILBuildCommand.cs:L193-196]; <c>build</c> passes the
    /// <c>--langversion</c> value [src/bflat/BuildCommand.cs:L234].</param>
    /// <returns>The <see cref="CSharpCompilation"/> that the private factory creates from the parsed syntax trees, the
    /// loaded references and the compilation options [src/bflat/ILBuildCommand.cs:L159-163],
    /// [src/bflat/ILBuildCommand.cs:L241-246]; <c>build</c> emits it [src/bflat/BuildCommand.cs:L257].</returns>
    /// <exception cref="System.Runtime.CompilerServices.SwitchExpressionException">Thrown when <paramref name="arch"/>
    /// is not <c>X86</c>, <c>X64</c>, <c>ARM</c> or <c>ARM64</c>, or <paramref name="os"/> is not <c>Windows</c>,
    /// <c>Linux</c> or <c>UEFI</c>, for example <c>TargetOS.Unknown</c>: neither switch has a default arm, and warning
    /// CS8509 is suppressed for the file [src/bflat/ILBuildCommand.cs:L17], [src/bflat/ILBuildCommand.cs:L144-156].
    /// </exception>
    /// <exception cref="System.Exception">Thrown when <paramref name="languageVersion"/> is not recognised
    /// [src/bflat/ILBuildCommand.cs:L193-196].</exception>
    /// <remarks>
    /// The architecture symbol (<c>X86</c>, <c>X64</c>, <c>ARM</c> or <c>ARM64</c>) and the OS symbol (<c>WINDOWS</c>,
    /// <c>LINUX</c> or <c>UEFI</c>) follow <paramref name="userDefines"/> [src/bflat/ILBuildCommand.cs:L142-157], and
    /// the private factory appends <c>BFLAT</c> [src/bflat/ILBuildCommand.cs:L184-187]. The compilation is always
    /// deterministic [src/bflat/ILBuildCommand.cs:L162]. Output-kind inference, unsafe code and source-path handling
    /// are as described on <see cref="ILBuildCommand"/>.
    /// </remarks>
    public static CSharpCompilation CreateCompilation(
        string moduleName,
        string[] inputFiles,
        string[] references,
        string[] userDefines,
        OptimizationLevel optimizationLevel,
        BuildTargetType buildTargetType,
        TargetArchitecture arch,
        TargetOS os,
        string languageVersion)
    {
        List<string> defines = new List<string>(userDefines)
        {
            arch switch
            {
                TargetArchitecture.X86 => "X86",
                TargetArchitecture.X64 => "X64",
                TargetArchitecture.ARM => "ARM",
                TargetArchitecture.ARM64 => "ARM64",
            },
            os switch
            {
                TargetOS.Windows => "WINDOWS",
                TargetOS.Linux => "LINUX",
                TargetOS.UEFI => "UEFI",
            }
        };

        return CreateCompilation(moduleName, inputFiles, references, defines.ToArray(),
            optimizationLevel,
            buildTargetType,
            deterministic: true,
            languageVersion);
    }

    private static CSharpCompilation CreateCompilation(
        string moduleName,
        string[] inputFiles,
        string[] references,
        string[] userDefines,
        OptimizationLevel optimizationLevel,
        BuildTargetType buildTargetType,
        bool deterministic,
        string languageVersion)
    {
        OutputKind? outputKind = buildTargetType switch
        {
            BuildTargetType.Shared => OutputKind.DynamicallyLinkedLibrary,
            BuildTargetType.WinExe => OutputKind.WindowsApplication,
            BuildTargetType.Exe => OutputKind.ConsoleApplication,
            _ => null,
        };

        List<string> defines = new List<string>(userDefines)
        {
            "BFLAT"
        };

        var metadataReferences = new List<MetadataReference>();
        foreach (var reference in references)
            metadataReferences.Add(MetadataReference.CreateFromFile(reference));

        if (!LanguageVersionFacts.TryParse(languageVersion, out LanguageVersion langVer))
        {
            throw new Exception($"Language version '{languageVersion}' not recognized");
        }

        var trees = new List<SyntaxTree>();
        foreach (var sourceFile in inputFiles)
        {
            var st = SourceText.From(File.OpenRead(sourceFile));
            CSharpParseOptions parseOptions = new CSharpParseOptions(
                languageVersion: langVer,
                documentationMode: DocumentationMode.None,
                preprocessorSymbols: defines);
            string path = sourceFile;
            if (!Path.IsPathRooted(sourceFile))
                path = Path.GetFullPath(sourceFile, Directory.GetCurrentDirectory());
            trees.Add(CSharpSyntaxTree.ParseText(st, parseOptions, path));
        }

        if (!outputKind.HasValue)
        {
            foreach (var tree in trees)
            {
                foreach (var descendant in tree.GetRoot().DescendantNodes())
                {
                    if (descendant is Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax methodSyntax)
                    {
                        if (methodSyntax.Identifier.Text == "Main" &&
                            methodSyntax.DescendantTokens().Any(x => x.IsKind(SyntaxKind.StaticKeyword)))
                        {
                            int paramCount = methodSyntax.ParameterList.Parameters.Count;
                            if (paramCount == 0 || paramCount == 1)
                            {
                                outputKind = OutputKind.ConsoleApplication;
                            }
                        }
                    }
                    else if (descendant is Microsoft.CodeAnalysis.CSharp.Syntax.GlobalStatementSyntax)
                    {
                        outputKind = OutputKind.ConsoleApplication;
                    }
                }
            }
        }

        if (!outputKind.HasValue)
            outputKind = OutputKind.DynamicallyLinkedLibrary;

        var compilationOptions = new CSharpCompilationOptions(
            outputKind.Value,
            allowUnsafe: true,
            optimizationLevel: optimizationLevel,
            deterministic: deterministic);
        return CSharpCompilation.Create(moduleName, trees, metadataReferences, compilationOptions);
    }
}
