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
using System.CommandLine.Parsing;
using System.CommandLine;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Emit;
using Microsoft.CodeAnalysis;

using ILCompiler;
using ILCompiler.Dataflow;

using Internal.TypeSystem;
using Internal.IL;
using Internal.TypeSystem.Ecma;

/// <summary>
/// The <c>build</c> verb: compiles C# sources inside the bflat process, with Roslyn emitting IL into memory and
/// ILCompiler writing a native object file [src/bflat/BuildCommand.cs:L254-257], [src/bflat/BuildCommand.cs:L764-768].
/// Unless <c>-c</c> is given [src/bflat/BuildCommand.cs:L794-797], it links an executable, shared library or UEFI image
/// by running a linker as a child process [src/bflat/BuildCommand.cs:L1024-1037] and, for Linux targets with
/// <c>--separate-symbols</c>, splits off the debug symbols by running a symbol tool in child processes
/// [src/bflat/BuildCommand.cs:L1044-1066].
/// </summary>
/// <remarks>
/// The linker is <c>BFLAT_LD</c> when set, else the layout's <c>bin/lld</c> [src/bflat/BuildCommand.cs:L806-812]. The
/// symbol tool is <c>BFLAT_OBJCOPY</c> when set, else the layout's <c>bin/llvm-objcopy</c>
/// [src/bflat/BuildCommand.cs:L1051-1056], and it runs only after the linker returns 0
/// [src/bflat/BuildCommand.cs:L1044-1046]. With <c>-c</c>, a build that reaches the no-link branch after generating
/// its object file [src/bflat/BuildCommand.cs:L764-768] returns 0 there and runs neither tool
/// [src/bflat/BuildCommand.cs:L794-797]. The child tools run synchronously with no timeout (TS-2)
/// [src/bflat/BuildCommand.cs:L1024-1034]. A build whose standard library is not <c>DotNet</c> writes the process-wide
/// <c>SettingsTunnel</c> statics <c>ZerolibLike</c>, <c>EmitGCInfo</c>, <c>EmitEHInfo</c> and <c>EmitGSCookies</c>
/// when it reaches native setup [src/bflat/BuildCommand.cs:L321-329], which happens only after the in-memory emit
/// succeeds and instruction-set configuration returns: a failed emit returns 1 [src/bflat/BuildCommand.cs:L259-271],
/// and instruction-set configuration [src/bflat/BuildCommand.cs:L308-311] can throw
/// [src/bflat/InstructionSetHelpers.cs:L85], [src/bflat/InstructionSetHelpers.cs:L158-203]. <see cref="Handle"/> never
/// restores them, not even in a later <c>DotNet</c> build in the same process [src/bflat/BuildCommand.cs:L321-329],
/// and no code under <c>src</c> resets them
/// [`git grep -n -E -e SettingsTunnel --and --not -e "SettingsTunnel\.(ZerolibLike = true|EmitGCInfo = false|EmitEHInfo = false|EmitGSCookies = false|EmitUnwindInfo = false);" 5c2a614 -- src`: no match].
/// </remarks>
internal class BuildCommand : CommandBase
{
    private const string DefaultSystemModule = "System.Private.CoreLib";
    private BuildCommand() { }

    private static Option<bool> NoReflectionOption = new Option<bool>("--no-reflection", "Disable support for reflection");
    private static Option<bool> NoStackTraceDataOption = new Option<bool>("--no-stacktrace-data", "Disable support for textual stack traces");
    private static Option<bool> NoGlobalizationOption = new Option<bool>("--no-globalization", "Disable support for globalization (use invariant mode)");
    private static Option<bool> NoExceptionMessagesOption = new Option<bool>("--no-exception-messages", "Disable exception messages");
    private static Option<bool> NoPieOption = new Option<bool>("--no-pie", "Do not generate position independent executable");

    private static Option<bool> NoLinkOption = new Option<bool>("-c", "Produce object file, but don't run linker");
    private static Option<bool> MstatOption = new Option<bool>("--mstat", "Produce MSTAT and DGML files for size analysis");
    private static Option<string[]> LdFlagsOption = new Option<string[]>(new string[] { "--ldflags" }, "Arguments to pass to the linker");
    private static Option<bool> PrintCommandsOption = new Option<bool>("-x", "Print the commands");

    private static Option<bool> SeparateSymbolsOption = new Option<bool>("--separate-symbols", "Separate debugging symbols (Linux)");

    private static Option<string[]> DirectPInvokesOption = new Option<string[]>("-i", "Bind to entrypoint statically")
    {
        ArgumentHelpName = "library|library!function"
    };

    private static Option<bool> OptimizeSizeOption = new Option<bool>(new string[] { "-Os", "--optimize-space" }, "Favor code space when optimizing");
    private static Option<bool> OptimizeSpeedOption = new Option<bool>(new string[] { "-Ot", "--optimize-time" }, "Favor code speed when optimizing");
    private static Option<bool> DisableOptimizationOption = new Option<bool>(new string[] { "-O0", "--no-optimization" }, "Disable optimizations");

    private static Option<string> TargetArchitectureOption = new Option<string>("--arch", "Target architecture")
    {
        ArgumentHelpName = "x86|x64|arm64"
    };
    private static Option<string> TargetOSOption = new Option<string>("--os", "Target operating system")
    {
        ArgumentHelpName = "linux|windows|uefi"
    };
    private static Option<string> TargetIsaOption = new Option<string>("-m", "Target instruction set extensions")
    {
        ArgumentHelpName = "{isa1}[,{isaN}]|native"
    };

    private static Option<string> TargetLibcOption = new Option<string>("--libc", "Target libc (Windows: shcrt|none, Linux: glibc|bionic)");

    private static Option<string> MapFileOption = new Option<string>("--map", "Generate an object map file")
    {
        ArgumentHelpName = "file",
    };

    private static Option<string[]> FeatureSwitchOption = new Option<string[]>("--feature", "Set feature switch value")
    {
        ArgumentHelpName = "Feature=[true|false]",
    };

    /// <summary>
    /// Creates the <c>build</c> command with its argument, options and handler [src/bflat/BuildCommand.cs:L93-132].
    /// </summary>
    /// <returns>The <c>build</c> <see cref="Command"/>: the file-list argument and 30 options, with a new
    /// <see cref="BuildCommand"/> as its handler [src/bflat/BuildCommand.cs:L93-132].</returns>
    /// <remarks>
    /// The file-list argument and ten of the registered options are the shared <see cref="CommonOptions"/> instances
    /// [src/bflat/BuildCommand.cs:L97-101], [src/bflat/BuildCommand.cs:L118], [src/bflat/BuildCommand.cs:L123-127]; the
    /// <c>build-il</c> factory registers the same eleven and, besides them, only its own <c>-O</c>
    /// [src/bflat/ILBuildCommand.cs:L44-55]. The other twenty registrations are this verb's own options, which the
    /// <c>build-il</c> factory does not register [src/bflat/BuildCommand.cs:L102-117],
    /// [src/bflat/BuildCommand.cs:L119-122], [src/bflat/ILBuildCommand.cs:L40-60].
    /// </remarks>
    public static Command Create()
    {
        var command = new Command("build", "Compiles the specified C# source files into native code")
        {
            CommonOptions.InputFilesArgument,
            CommonOptions.DefinedSymbolsOption,
            CommonOptions.ReferencesOption,
            CommonOptions.TargetOption,
            CommonOptions.OutputOption,
            NoLinkOption,
            LdFlagsOption,
            PrintCommandsOption,
            TargetArchitectureOption,
            TargetOSOption,
            TargetIsaOption,
            TargetLibcOption,
            OptimizeSizeOption,
            OptimizeSpeedOption,
            DisableOptimizationOption,
            NoReflectionOption,
            NoStackTraceDataOption,
            NoGlobalizationOption,
            NoExceptionMessagesOption,
            NoPieOption,
            SeparateSymbolsOption,
            CommonOptions.NoDebugInfoOption,
            MapFileOption,
            MstatOption,
            DirectPInvokesOption,
            FeatureSwitchOption,
            CommonOptions.ResourceOption,
            CommonOptions.StdLibOption,
            CommonOptions.DeterministicOption,
            CommonOptions.VerbosityOption,
            CommonOptions.LangVersionOption,
        };
        command.Handler = new BuildCommand();

        return command;
    }

    private static IEnumerable<string> EnumerateExpandedDirectories(string paths, string pattern)
    {
        string[] split = paths.Split(RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? ';' : ':');
        foreach (var dir in split)
        {
            foreach (var file in Directory.GetFiles(dir, pattern))
            {
                yield return file;
            }
        }
    }

    /// <summary>
    /// Runs the native pipeline on one parsed <c>build</c> command line [src/bflat/BuildCommand.cs:L146-168]: Roslyn
    /// compiles and emits an IL assembly in memory [src/bflat/BuildCommand.cs:L224-271], RyuJIT compiles it into an
    /// object file in process [src/bflat/BuildCommand.cs:L484], [src/bflat/BuildCommand.cs:L749-768], and, unless
    /// <c>-c</c> is given, a linker run as a child process links it [src/bflat/BuildCommand.cs:L794-797],
    /// [src/bflat/BuildCommand.cs:L1024-1038].
    /// </summary>
    /// <param name="result">The parse result of the <c>build</c> command line. The optimisation flags, the standard
    /// library, the input-file argument, the defines and the references are read from it first
    /// [src/bflat/BuildCommand.cs:L146-168], and the other options at the stages that use them, for example <c>-c</c>
    /// [src/bflat/BuildCommand.cs:L794] and <c>--separate-symbols</c> [src/bflat/BuildCommand.cs:L1046].</param>
    /// <returns>0, 1, the <c>lld</c> exit code or the first <c>llvm-objcopy</c> pass's exit code: 1, with or without
    /// <c>-c</c>, when Roslyn's emit fails [src/bflat/BuildCommand.cs:L259-271] or when <c>BFLAT_LIB</c> is unset and
    /// the probed library directory does not exist [src/bflat/BuildCommand.cs:L355-356],
    /// [src/bflat/BuildCommand.cs:L390-394]; with <c>-c</c>, 0 only once the object file, and for a shared library the
    /// exports file, are produced and the no-link branch is reached [src/bflat/BuildCommand.cs:L764-768],
    /// [src/bflat/BuildCommand.cs:L770-782], [src/bflat/BuildCommand.cs:L794-797]; otherwise the non-zero <c>lld</c>
    /// exit code when linking fails [src/bflat/BuildCommand.cs:L1036-1037], [src/bflat/BuildCommand.cs:L1068]; for a
    /// Linux target with <c>--separate-symbols</c> whose link succeeds, the non-zero exit code of the first
    /// <c>llvm-objcopy</c> pass when that pass fails [src/bflat/BuildCommand.cs:L1044-1046],
    /// [src/bflat/BuildCommand.cs:L1059-1060]; and 0 when <c>lld</c> returns 0 and, where that pass runs, it also
    /// returns 0 (TS-1) [src/bflat/BuildCommand.cs:L1044-1068]. When set, <c>BFLAT_LD</c> and <c>BFLAT_OBJCOPY</c> name
    /// the tools run in place of <c>lld</c> and <c>llvm-objcopy</c> [src/bflat/BuildCommand.cs:L806-812],
    /// [src/bflat/BuildCommand.cs:L1051-1056].</returns>
    /// <exception cref="System.NotImplementedException">Thrown when the host OS is neither Windows nor Linux
    /// [src/bflat/BuildCommand.cs:L170-176].</exception>
    /// <exception cref="System.Runtime.CompilerServices.SwitchExpressionException">Thrown when the host process
    /// architecture is neither x64 nor arm64: the switch has no default arm, and warning CS8509 is suppressed for the
    /// file [src/bflat/BuildCommand.cs:L17], [src/bflat/BuildCommand.cs:L178-182].</exception>
    /// <exception cref="System.Exception">Thrown when <c>--arch</c> is not <c>x64</c>, <c>arm64</c> or <c>x86</c>
    /// [src/bflat/BuildCommand.cs:L187-192]; when <c>--os</c> is not <c>windows</c>, <c>linux</c> or <c>uefi</c>
    /// [src/bflat/BuildCommand.cs:L198-203], both compared case-insensitively; when <c>--langversion</c> is not
    /// recognised, through <c>ILBuildCommand.CreateCompilation</c> [src/bflat/ILBuildCommand.cs:L193-196]; or when
    /// <c>-m</c> requests <c>native</c> for an architecture other than the host's, or names an empty or unrecognised
    /// instruction set or an unsupported combination, through <c>Helpers.ConfigureInstructionSetSupport</c>
    /// [src/bflat/InstructionSetHelpers.cs:L85], [src/bflat/InstructionSetHelpers.cs:L158-203].</exception>
    /// <exception cref="System.NotSupportedException">Thrown when an instruction-set implication fails while the
    /// optimistic instruction set is computed, through <c>Helpers.ConfigureInstructionSetSupport</c>
    /// [src/bflat/InstructionSetHelpers.cs:L275].</exception>
    /// <remarks>
    /// In branch order, the optimisation mode is <c>-Os</c>, then <c>-Ot</c>, then <c>-O0</c>, then blended, in that
    /// precedence, with a warning on stdout when <c>-Os</c> overrides <c>-Ot</c> [src/bflat/BuildCommand.cs:L148-162].
    /// The standard library, input files, defines and reference paths are resolved next; with no file list the inputs
    /// are every <c>*.cs</c> file under the current directory, recursively [src/bflat/BuildCommand.cs:L164-168],
    /// [src/bflat/CommonOptions.cs:L91-97]. The host OS and architecture are the target defaults, overridden by
    /// <c>--arch</c> and <c>--os</c> [src/bflat/BuildCommand.cs:L170-205]. The Roslyn compilation is Release unless
    /// <c>-O0</c> is given [src/bflat/BuildCommand.cs:L207] and is created through
    /// <c>ILBuildCommand.CreateCompilation</c> [src/bflat/BuildCommand.cs:L224-235]. Without <c>--target</c>, the
    /// native target follows Roslyn's entry-point lookup: a shared library when the lookup returns no entry point,
    /// otherwise an executable [src/bflat/BuildCommand.cs:L237-248]. Roslyn then emits into a <c>MemoryStream</c>, with
    /// an embedded PDB unless <c>--no-debug-info</c> is given and with the <c>-res</c> resources
    /// [src/bflat/BuildCommand.cs:L250-257]. When emit fails, the errors and the warnings reported as errors go to
    /// stderr and 1 is returned before any native work [src/bflat/BuildCommand.cs:L259-271]; otherwise the stream is
    /// rewound [src/bflat/BuildCommand.cs:L272]. With <c>-o</c>, the given path is the output; without it, the output
    /// is named by target: <c>.exe</c> or <c>.dll</c> on Windows, <c>.efi</c> on UEFI, no suffix for a Linux
    /// executable and <c>lib&lt;name&gt;.so</c> for a Linux shared library [src/bflat/BuildCommand.cs:L274-300].
    /// Instruction-set support is configured from <c>-m</c> [src/bflat/BuildCommand.cs:L302-311]; the system module is
    /// chosen, and for a standard library other than <c>DotNet</c> the <c>SettingsTunnel</c> fields are written
    /// [src/bflat/BuildCommand.cs:L313-329]. The emitted image is handed to ILCompiler through a
    /// <see cref="BflatTypeSystemContext"/>, which copies it into an anonymous memory-mapped file and registers a
    /// read-only view of it as the compiled module [src/bflat/BuildCommand.cs:L337-343],
    /// [src/bflat/BflatTypeSystemContext.cs:L29-46]. When <c>BFLAT_LIB</c> is unset, the probed directory is
    /// <c>lib/&lt;os&gt;/&lt;arch&gt;</c> under the layout root, which for Linux is then combined through
    /// <c>Path.Combine</c> with the <c>--libc</c> value, or with <c>glibc</c> when none is given
    /// [src/bflat/BuildCommand.cs:L352-388]. When that directory does not exist, an error goes to stderr and 1 is
    /// returned [src/bflat/BuildCommand.cs:L390-394].
    /// For <c>DotNet</c> and <c>Zero</c>, the matching assemblies on the library path are added as references
    /// [src/bflat/BuildCommand.cs:L397-406]. Whatever the standard library, the reference paths are then given to the
    /// type-system context, the system module is set and the compiled module is looked up by name
    /// [src/bflat/BuildCommand.cs:L408-412]. The IL provider chain is then built: a hardware-intrinsic provider
    /// [src/bflat/BuildCommand.cs:L414-417], then the fixed feature switches, those the
    /// options add and the <c>--feature</c> entries, applied through a substituted IL provider
    /// [src/bflat/BuildCommand.cs:L510-571]. Only when optimizing, that is unless <c>-O0</c> is given without
    /// <c>-Os</c> or <c>-Ot</c> [src/bflat/BuildCommand.cs:L152-162], the IL scanner runs and the metadata and
    /// interop stub managers are replaced by ones derived from the scan [src/bflat/BuildCommand.cs:L622-667]; the
    /// RyuJIT builder then uses those managers [src/bflat/BuildCommand.cs:L683-684], and the scan results also
    /// drive its type map, body and field substitutions, IL provider, vtable and generic dictionary layouts,
    /// devirtualization, inlining policy, method importation errors and preinitialization
    /// [src/bflat/BuildCommand.cs:L691-747]. The RyuJIT compilation [src/bflat/BuildCommand.cs:L484]
    /// writes the object file, <c>.obj</c> for Windows and UEFI targets and <c>.o</c> otherwise, beside the output
    /// [src/bflat/BuildCommand.cs:L749-768]; for a shared library the exports file is then written beside the output
    /// as well [src/bflat/BuildCommand.cs:L770-782]. With <c>-c</c>, 0 is returned at this point and the object file
    /// and any exports file are kept [src/bflat/BuildCommand.cs:L794-797]. Otherwise the linker, taken from
    /// <c>BFLAT_LD</c> when set and from the layout's <c>bin/</c> otherwise [src/bflat/BuildCommand.cs:L806-812], runs
    /// as a child process with its output not captured [src/bflat/BuildCommand.cs:L1024-1038], and deletion of the
    /// object file and any exports file is attempted with failures ignored [src/bflat/BuildCommand.cs:L1040-1042].
    /// Only after the linker returns 0, for Linux targets with <c>--separate-symbols</c>
    /// [src/bflat/BuildCommand.cs:L1044-1046], <c>llvm-objcopy</c>, taken from <c>BFLAT_OBJCOPY</c> when set and from
    /// the layout's <c>bin/</c> otherwise [src/bflat/BuildCommand.cs:L1051-1056], runs its first pass, whose non-zero
    /// exit code is returned at once [src/bflat/BuildCommand.cs:L1059-1060]; only otherwise do the second and third
    /// passes run [src/bflat/BuildCommand.cs:L1061-1064]. Finally a non-zero linker exit code is returned as is, and
    /// otherwise 0 [src/bflat/BuildCommand.cs:L1068].
    /// When timing is enabled, <see cref="PerfWatch"/> prints to stdout each instrumented span that completes on the
    /// path taken [src/bflat/PerfWatch.cs:L25-49]: <c>Create IL compilation</c> [src/bflat/BuildCommand.cs:L224-235],
    /// <c>GetEntryPoint</c> only without <c>--target</c> [src/bflat/BuildCommand.cs:L238-244], <c>C# compiler emit</c>
    /// [src/bflat/BuildCommand.cs:L255-258], <c>Scanner</c> only when optimizing [src/bflat/BuildCommand.cs:L622-659],
    /// <c>Native compile</c> [src/bflat/BuildCommand.cs:L766-768], <c>Link</c> only without <c>-c</c>
    /// [src/bflat/BuildCommand.cs:L794-797], [src/bflat/BuildCommand.cs:L1036-1038], and <c>Objcopy</c> only after a
    /// successful first pass [src/bflat/BuildCommand.cs:L1058-1065].
    /// Known defects on this path are TS-1, TS-2, TS-3 and TS-4 in chapter 11 of the architecture document.
    /// </remarks>
    public override int Handle(ParseResult result)
    {
        bool nooptimize = result.GetValueForOption(DisableOptimizationOption);
        bool optimizeSpace = result.GetValueForOption(OptimizeSizeOption);
        bool optimizeTime = result.GetValueForOption(OptimizeSpeedOption);

        OptimizationMode optimizationMode = OptimizationMode.Blended;
        if (optimizeSpace)
        {
            if (optimizeTime)
                Console.WriteLine("Warning: overriding -Ot with -Os");
            optimizationMode = OptimizationMode.PreferSize;
        }
        else if (optimizeTime)
            optimizationMode = OptimizationMode.PreferSpeed;
        else if (nooptimize)
            optimizationMode = OptimizationMode.None;

        StandardLibType stdlib = result.GetValueForOption(CommonOptions.StdLibOption);
        string[] userSpecifiedInputFiles = result.GetValueForArgument(CommonOptions.InputFilesArgument);
        string[] inputFiles = CommonOptions.GetInputFiles(userSpecifiedInputFiles);
        string[] defines = result.GetValueForOption(CommonOptions.DefinedSymbolsOption);
        string[] references = CommonOptions.GetReferencePaths(result.GetValueForOption(CommonOptions.ReferencesOption), stdlib);

        TargetOS targetOS;
        if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            targetOS = TargetOS.Windows;
        else if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux))
            targetOS = TargetOS.Linux;
        else
            throw new NotImplementedException();
        
        TargetArchitecture targetArchitecture = RuntimeInformation.ProcessArchitecture switch
        {
            Architecture.X64 => TargetArchitecture.X64,
            Architecture.Arm64 => TargetArchitecture.ARM64,
        };

        string targetArchitectureStr = result.GetValueForOption(TargetArchitectureOption);
        if (targetArchitectureStr != null)
        {
            targetArchitecture = targetArchitectureStr.ToLowerInvariant() switch
            {
                "x64" => TargetArchitecture.X64,
                "arm64" => TargetArchitecture.ARM64,
                "x86" => TargetArchitecture.X86,
                _ => throw new Exception($"Target architecture '{targetArchitectureStr}' is not supported"),
            };
        }
        string targetOSStr = result.GetValueForOption(TargetOSOption);
        if (targetOSStr != null)
        {
            targetOS = targetOSStr.ToLowerInvariant() switch
            {
                "windows" => TargetOS.Windows,
                "linux" => TargetOS.Linux,
                "uefi" => TargetOS.UEFI,
                _ => throw new Exception($"Target OS '{targetOSStr}' is not supported"),
            };
        }

        OptimizationLevel optimizationLevel = nooptimize ? OptimizationLevel.Debug : OptimizationLevel.Release;

        string userSpecificedOutputFileName = result.GetValueForOption(CommonOptions.OutputOption);
        string outputNameWithoutSuffix =
            userSpecificedOutputFileName != null ? Path.GetFileNameWithoutExtension(userSpecificedOutputFileName) :
            CommonOptions.GetOutputFileNameWithoutSuffix(userSpecifiedInputFiles);

        bool disableCompilerGenerateHeuristics = false;

        ILProvider ilProvider = new NativeAotILProvider();
        bool verbose = result.GetValueForOption(CommonOptions.VerbosityOption);
        var logger = new Logger(Console.Out, ilProvider, verbose, Array.Empty<int>(), singleWarn: false, Array.Empty<string>(), Array.Empty<string>(), Array.Empty<string>(),
            false, new Dictionary<int, bool>(), disableCompilerGenerateHeuristics);

        BuildTargetType buildTargetType = result.GetValueForOption(CommonOptions.TargetOption);
        string compiledModuleName = Path.GetFileName(outputNameWithoutSuffix);

        PerfWatch createCompilationWatch = new PerfWatch("Create IL compilation");
        CSharpCompilation sourceCompilation = ILBuildCommand.CreateCompilation(
            compiledModuleName,
            inputFiles,
            references,
            defines,
            optimizationLevel,
            buildTargetType,
            targetArchitecture,
            targetOS,
            result.GetValueForOption(CommonOptions.LangVersionOption));
        createCompilationWatch.Complete();

        bool nativeLib;
        if (buildTargetType == 0)
        {
            PerfWatch getEntryPointWatch = new PerfWatch("GetEntryPoint");
            nativeLib = sourceCompilation.GetEntryPoint(CancellationToken.None) == null;
            getEntryPointWatch.Complete();
            buildTargetType = nativeLib ? BuildTargetType.Shared : BuildTargetType.Exe;
        }
        else
        {
            nativeLib = buildTargetType == BuildTargetType.Shared;
        }

        DebugInformationFormat debugInfoFormat = result.GetValueForOption(CommonOptions.NoDebugInfoOption)
            ? 0 : DebugInformationFormat.Embedded;
        var emitOptions = new EmitOptions(debugInformationFormat: debugInfoFormat);

        var ms = new MemoryStream();
        PerfWatch emitWatch = new PerfWatch("C# compiler emit");
        var resinfos = CommonOptions.GetResourceDescriptions(result.GetValueForOption(CommonOptions.ResourceOption));
        var compResult = sourceCompilation.Emit(ms, manifestResources: resinfos, options: emitOptions);
        emitWatch.Complete();
        if (!compResult.Success)
        {
            IEnumerable<Diagnostic> failures = compResult.Diagnostics.Where(diagnostic =>
                diagnostic.IsWarningAsError ||
                diagnostic.Severity == DiagnosticSeverity.Error);

            foreach (Diagnostic diagnostic in failures)
            {
                Console.Error.WriteLine(diagnostic.ToString());
            }

            return 1;
        }
        ms.Seek(0, SeekOrigin.Begin);

        string outputFilePath = userSpecificedOutputFileName;
        if (outputFilePath == null)
        {
            outputFilePath = outputNameWithoutSuffix;
            if (targetOS == TargetOS.Windows)
            {
                if (buildTargetType is BuildTargetType.Exe or BuildTargetType.WinExe)
                    outputFilePath += ".exe";
                else
                    outputFilePath += ".dll";
            }
            else if (targetOS == TargetOS.UEFI)
            {
                outputFilePath += ".efi";
            }
            else
            {
                if (buildTargetType is not BuildTargetType.Exe and not BuildTargetType.WinExe)
                {
                    outputFilePath += ".so";

                    outputFilePath = Path.Combine(
                        Path.GetDirectoryName(outputFilePath),
                        "lib" + Path.GetFileName(outputFilePath));
                }
            }
        }

        var tsTargetOs = targetOS switch
        {
            TargetOS.Windows or TargetOS.UEFI => Internal.TypeSystem.TargetOS.Windows,
            TargetOS.Linux => Internal.TypeSystem.TargetOS.Linux,
        };

        string isaArg = result.GetValueForOption(TargetIsaOption);
        InstructionSetSupport instructionSetSupport = Helpers.ConfigureInstructionSetSupport(isaArg, maxVectorTBitWidth: 0, isVectorTOptimistic: false, targetArchitecture, tsTargetOs,
                "Unrecognized instruction set {0}", "Unsupported combination of instruction sets: {0}/{1}", logger,
                optimizingForSize: optimizationMode == OptimizationMode.PreferSize);

        bool disableReflection = result.GetValueForOption(NoReflectionOption);
        bool disableStackTraceData = result.GetValueForOption(NoStackTraceDataOption) || stdlib != StandardLibType.DotNet;
        string systemModuleName = DefaultSystemModule;
        if (stdlib == StandardLibType.None && references.Length == 0)
            systemModuleName = compiledModuleName;
        if (stdlib == StandardLibType.Zero)
            systemModuleName = "zerolib";

        if (stdlib != StandardLibType.DotNet)
        {
            SettingsTunnel.ZerolibLike = true;
            SettingsTunnel.EmitGCInfo = false;
            SettingsTunnel.EmitEHInfo = false;
            SettingsTunnel.EmitGSCookies = false;
            //if (debugInfoFormat == 0)
            //    SettingsTunnel.EmitUnwindInfo = false;
        }

        bool supportsReflection = !disableReflection && systemModuleName == DefaultSystemModule;

        //
        // Initialize type system context
        //

        SharedGenericsMode genericsMode = SharedGenericsMode.CanonicalReferenceTypes;

        var simdVectorLength = instructionSetSupport.GetVectorTSimdVector();
        var targetAbi = TargetAbi.NativeAot;
        var targetDetails = new TargetDetails(targetArchitecture, tsTargetOs, targetAbi, simdVectorLength);
        CompilerTypeSystemContext typeSystemContext =
            new BflatTypeSystemContext(targetDetails, genericsMode, supportsReflection ? DelegateFeature.All : 0, ms, compiledModuleName);

        var referenceFilePaths = new Dictionary<string, string>();

        foreach (var reference in references)
        {
            referenceFilePaths[Path.GetFileNameWithoutExtension(reference)] = reference;
        }

        string libc = result.GetValueForOption(TargetLibcOption);

        string homePath = CommonOptions.HomePath;
        string libPath = Environment.GetEnvironmentVariable("BFLAT_LIB");
        if (libPath == null)
        {
            char separator = RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? ';' : ':';

            string currentLibPath = Path.Combine(homePath, "lib");

            libPath = currentLibPath;

            string osPart = targetOS switch
            {
                TargetOS.Linux => "linux",
                TargetOS.Windows => "windows",
                TargetOS.UEFI => "uefi",
                _ => throw new Exception(targetOS.ToString()),
            };
            currentLibPath = Path.Combine(currentLibPath, osPart);
            libPath = currentLibPath + separator + libPath;

            string archPart = targetArchitecture switch
            {
                TargetArchitecture.ARM64 => "arm64",
                TargetArchitecture.X64 => "x64",
                TargetArchitecture.X86 => "x86",
                _ => throw new Exception(targetArchitecture.ToString()),
            };
            currentLibPath = Path.Combine(currentLibPath, archPart);
            libPath = currentLibPath + separator + libPath;

            if (targetOS == TargetOS.Linux)
            {
                currentLibPath = Path.Combine(currentLibPath, libc ?? "glibc");
                libPath = currentLibPath + separator + libPath;
            }

            if (!Directory.Exists(currentLibPath))
            {
                Console.Error.WriteLine($"Directory '{currentLibPath}' doesn't exist.");
                return 1;
            }
        }

        if (stdlib != StandardLibType.None)
        {
            string mask = stdlib == StandardLibType.DotNet ? "*.dll" : "zerolib.dll";

            foreach (var reference in EnumerateExpandedDirectories(libPath, mask))
            {
                string assemblyName = Path.GetFileNameWithoutExtension(reference);
                referenceFilePaths[assemblyName] = reference;
            }
        }

        typeSystemContext.InputFilePaths = new Dictionary<string, string>();
        typeSystemContext.ReferenceFilePaths = referenceFilePaths;

        typeSystemContext.SetSystemModule(typeSystemContext.GetModuleForSimpleName(systemModuleName));
        EcmaModule compiledAssembly = typeSystemContext.GetModuleForSimpleName(compiledModuleName);

        ilProvider = new HardwareIntrinsicILProvider(
            instructionSetSupport,
            new ExternSymbolMappedField(typeSystemContext.GetWellKnownType(WellKnownType.Int32), "g_cpuFeatures"),
            ilProvider);

        //
        // Initialize compilation group and compilation roots
        //

        List<string> initAssemblies = new List<string> { "System.Private.CoreLib" };

        if (!disableReflection && !disableStackTraceData)
            initAssemblies.Add("System.Private.StackTraceMetadata");

        initAssemblies.Add("System.Private.TypeLoader");
        initAssemblies.Add("System.Private.Reflection.Execution");

        // Build a list of assemblies that have an initializer that needs to run before
        // any user code runs.
        List<ModuleDesc> assembliesWithInitalizers = new List<ModuleDesc>();
        if (stdlib == StandardLibType.DotNet)
        {
            foreach (string initAssemblyName in initAssemblies)
            {
                ModuleDesc assembly = typeSystemContext.GetModuleForSimpleName(initAssemblyName);
                assembliesWithInitalizers.Add(assembly);
            }
        }

        var libraryInitializers = new LibraryInitializers(typeSystemContext, assembliesWithInitalizers);

        List<MethodDesc> initializerList = new List<MethodDesc>(libraryInitializers.LibraryInitializerMethods);

        CompilationModuleGroup compilationGroup;
        List<ICompilationRootProvider> compilationRoots = new List<ICompilationRootProvider>();
        TypeMapManager typeMapManager = new UsageBasedTypeMapManager(TypeMapMetadata.CreateFromAssembly((EcmaAssembly)compiledAssembly, typeSystemContext));

        compilationRoots.Add(new UnmanagedEntryPointsRootProvider(compiledAssembly));

        if (stdlib == StandardLibType.DotNet)
        {
            compilationRoots.Add(new RuntimeConfigurationRootProvider("g_compilerEmbeddedSettingsBlob", Array.Empty<string>()));
            compilationRoots.Add(new RuntimeConfigurationRootProvider("g_compilerEmbeddedKnobsBlob", Array.Empty<string>()));
            compilationRoots.Add(new ExpectedIsaFeaturesRootProvider(instructionSetSupport));
        }
        else
        {
            compilationRoots.Add(new GenericRootProvider<object>(null, (_, rooter) => rooter.RootReadOnlyDataBlob(new byte[4], 4, "Trap threads", "RhpTrapThreads", exportHidden: true)));
        }

        if (!nativeLib)
        {
            compilationRoots.Add(new MainMethodRootProvider(compiledAssembly, initializerList, generateLibraryAndModuleInitializers: true));
        }

        if (compiledAssembly != typeSystemContext.SystemModule)
            compilationRoots.Add(new UnmanagedEntryPointsRootProvider((EcmaModule)typeSystemContext.SystemModule, hidden: true));
        compilationGroup = new SingleFileCompilationModuleGroup();

        if (nativeLib)
        {
            // Set owning module of generated native library startup method to compiler generated module,
            // to ensure the startup method is included in the object file during multimodule mode build
            compilationRoots.Add(new NativeLibraryInitializerRootProvider(typeSystemContext.GeneratedAssembly, initializerList));
        }

        //
        // Compile
        //

        CompilationBuilder builder = new RyuJitCompilationBuilder(typeSystemContext, compilationGroup);

        builder.UseCompilationUnitPrefix("");

        List<string> directPinvokeList = new List<string>();
        List<string> directPinvokes = new List<string>(result.GetValueForOption(DirectPInvokesOption));
        if (targetOS == TargetOS.Windows)
        {
            directPinvokeList.Add(Path.Combine(homePath, "WindowsAPIs.txt"));
            directPinvokes.Add("System.IO.Compression.Native");
            directPinvokes.Add("System.Globalization.Native");
            directPinvokes.Add("sokol");
            directPinvokes.Add("shell32!CommandLineToArgvW"); // zerolib uses this
        }
        else if (targetOS == TargetOS.Linux)
        {
            directPinvokes.Add("libSystem.Native");
            directPinvokes.Add("libSystem.Globalization.Native");
            directPinvokes.Add("libSystem.IO.Compression.Native");
            directPinvokes.Add("libSystem.Net.Security.Native");
            directPinvokes.Add("libSystem.Security.Cryptography.Native.OpenSsl");
            directPinvokes.Add("libsokol");
        }

        PInvokeILEmitterConfiguration pinvokePolicy = new ConfigurablePInvokePolicy(typeSystemContext.Target, directPinvokes, directPinvokeList);

        var featureSwitches = new Dictionary<string, bool>()
        {
            { "System.Diagnostics.Debugger.IsSupported", false },
            { "System.Diagnostics.Tracing.EventSource.IsSupported", false },
            { "System.Runtime.Serialization.EnableUnsafeBinaryFormatterSerialization", false },
            { "System.Resources.ResourceManager.AllowCustomResourceTypes", false },
            { "System.Text.Encoding.EnableUnsafeUTF7Encoding", false },
            { "System.Linq.Expressions.CanEmitObjectArrayDelegate", false },
            { "System.ComponentModel.DefaultValueAttribute.IsSupported", false },
            { "System.ComponentModel.Design.IDesignerHost.IsSupported", false },
            { "System.ComponentModel.TypeConverter.EnableUnsafeBinaryFormatterInDesigntimeLicenseContextSerialization", false },
            { "System.ComponentModel.TypeDescriptor.IsComObjectDescriptorSupported", false },
            { "System.Data.DataSet.XmlSerializationIsSupported", false },
            { "System.Linq.Enumerable.IsSizeOptimized", true },
            { "System.Net.SocketsHttpHandler.Http3Support", false },
            { "System.Reflection.Metadata.MetadataUpdater.IsSupported", false },
            { "System.Runtime.CompilerServices.RuntimeFeature.IsDynamicCodeSupported", false },
            { "System.Runtime.InteropServices.BuiltInComInterop.IsSupported", false },
            { "System.Runtime.InteropServices.EnableConsumingManagedCodeFromNativeHosting", false },
            { "System.Runtime.InteropServices.EnableCppCLIHostActivation", false },
            { "System.Runtime.InteropServices.Marshalling.EnableGeneratedComInterfaceComImportInterop", false },
            { "System.StartupHookProvider.IsSupported", false },
            { "System.Text.Json.JsonSerializer.IsReflectionEnabledByDefault", false },
            { "System.Threading.Thread.EnableAutoreleasePool", false },
            { "System.Threading.ThreadPool.UseWindowsThreadPool", true },
            { "System.Globalization.PredefinedCulturesOnly", true },
        };

        bool disableExceptionMessages = result.GetValueForOption(NoExceptionMessagesOption);
        if (disableExceptionMessages || disableReflection)
        {
            featureSwitches.Add("System.Resources.UseSystemResourceKeys", true);
        }

        bool disableGlobalization = result.GetValueForOption(NoGlobalizationOption) || libc == "bionic";
        if (disableGlobalization)
        {
            featureSwitches.Add("System.Globalization.Invariant", true);
        }

        if (disableStackTraceData)
        {
            featureSwitches.Add("System.Diagnostics.StackTrace.IsSupported", false);
        }

        foreach (var featurePair in result.GetValueForOption(FeatureSwitchOption))
        {
            int index = featurePair.IndexOf('=');
            if (index <= 0 || index == featurePair.Length - 1)
                continue;

            string name = featurePair.Substring(0, index);
            bool value = featurePair.Substring(index + 1) != "false";
            featureSwitches[name] = value;
        }

        BodyAndFieldSubstitutions substitutions = default;
        IReadOnlyDictionary<ModuleDesc, IReadOnlySet<string>> resourceBlocks = default;

        SubstitutionProvider substitutionProvider = new SubstitutionProvider(logger, featureSwitches, substitutions);
        ILProvider unsubstitutedILProvider = ilProvider;
        ilProvider = new SubstitutedILProvider(ilProvider, substitutionProvider, new DevirtualizationManager());

        var stackTracePolicy = !disableStackTraceData ?
            (StackTraceEmissionPolicy)new EcmaMethodStackTraceEmissionPolicy() : new NoStackTraceEmissionPolicy();

        MetadataBlockingPolicy mdBlockingPolicy;
        ManifestResourceBlockingPolicy resBlockingPolicy;
        UsageBasedMetadataGenerationOptions metadataGenerationOptions = default;
        if (supportsReflection)
        {
            mdBlockingPolicy = new NoMetadataBlockingPolicy();

            resBlockingPolicy = new ManifestResourceBlockingPolicy(logger, featureSwitches, resourceBlocks);

            metadataGenerationOptions |= UsageBasedMetadataGenerationOptions.ReflectionILScanning;
        }
        else
        {
            mdBlockingPolicy = new FullyBlockedMetadataBlockingPolicy();
            resBlockingPolicy = new FullyBlockedManifestResourceBlockingPolicy();
        }
        DynamicInvokeThunkGenerationPolicy invokeThunkGenerationPolicy = new DefaultDynamicInvokeThunkGenerationPolicy();

        CompilerGeneratedState compilerGeneratedState = new CompilerGeneratedState(ilProvider, logger, disableCompilerGenerateHeuristics);
        var flowAnnotations = new ILLink.Shared.TrimAnalysis.FlowAnnotations(logger, ilProvider, compilerGeneratedState);

        MetadataManagerOptions metadataOptions = default;
        if (stdlib == StandardLibType.DotNet)
            metadataOptions |= MetadataManagerOptions.DehydrateData;

        MetadataManager metadataManager = new UsageBasedMetadataManager(
            compilationGroup,
            typeSystemContext,
            mdBlockingPolicy,
            resBlockingPolicy,
            logFile: null,
            stackTracePolicy,
            invokeThunkGenerationPolicy,
            flowAnnotations,
            metadataGenerationOptions,
            metadataOptions,
            logger,
            featureSwitches,
            rootEntireAssembliesModules: Array.Empty<string>(),
            additionalRootedAssemblies: Array.Empty<string>(),
            trimmedAssemblies: Array.Empty<string>(),
            satelliteAssemblyFilePaths: Array.Empty<string>());

        InteropStateManager interopStateManager = new InteropStateManager(typeSystemContext.GeneratedAssembly);
        InteropStubManager interopStubManager = new UsageBasedInteropStubManager(interopStateManager, pinvokePolicy, logger);

        // We enable scanner for retail builds by default.
        bool useScanner = optimizationMode != OptimizationMode.None;

        // Enable static data preinitialization in optimized builds.
        bool preinitStatics = optimizationMode != OptimizationMode.None;

        TypePreinit.TypePreinitializationPolicy preinitPolicy = preinitStatics ?
                new TypePreinit.TypeLoaderAwarePreinitializationPolicy() : new TypePreinit.DisabledPreinitializationPolicy();

        var preinitManager = new PreinitializationManager(typeSystemContext, compilationGroup, ilProvider, preinitPolicy, new StaticReadOnlyFieldPolicy(), flowAnnotations);

        builder
            .UseILProvider(ilProvider)
            .UsePreinitializationManager(preinitManager)
            .UseTypeMapManager(typeMapManager)
        .UseResilience(true);

        ILScanResults scanResults = null;
        if (useScanner)
        {
            if (logger.IsVerbose)
                logger.LogMessage("Scanning input IL");
            ILScannerBuilder scannerBuilder = builder.GetILScannerBuilder()
                .UseCompilationRoots(compilationRoots)
                .UseMetadataManager(metadataManager)
                .UseInteropStubManager(interopStubManager)
                .UseTypeMapManager(typeMapManager)
                .UseLogger(logger);

            string scanDgmlLogFileName = result.GetValueForOption(MstatOption) ? Path.ChangeExtension(outputFilePath, ".scan.dgml.xml") : null;
            if (scanDgmlLogFileName != null)
                scannerBuilder.UseDependencyTracking(DependencyTrackingLevel.First);

            IILScanner scanner = scannerBuilder.ToILScanner();

            PerfWatch scanWatch = new PerfWatch("Scanner");
            scanResults = scanner.Scan();
            scanWatch.Complete();

            if (scanDgmlLogFileName != null)
                scanResults.WriteDependencyLog(scanDgmlLogFileName);

            metadataManager = ((UsageBasedMetadataManager)metadataManager).ToAnalysisBasedMetadataManager();

            interopStubManager = scanResults.GetInteropStubManager(interopStateManager, pinvokePolicy);
        }

        DebugInformationProvider debugInfoProvider =
            debugInfoFormat == 0 ? new NullDebugInformationProvider() : new DebugInformationProvider();

        string dgmlLogFileName = result.GetValueForOption(MstatOption) ? Path.ChangeExtension(outputFilePath, ".codegen.dgml.xml") : null; ;
        DependencyTrackingLevel trackingLevel = dgmlLogFileName == null ?
            DependencyTrackingLevel.None : DependencyTrackingLevel.First;

        bool foldMethodBodies = optimizationMode != OptimizationMode.None;
        
        compilationRoots.Add(metadataManager);
        compilationRoots.Add(interopStubManager);
        builder
            .UseInstructionSetSupport(instructionSetSupport)
            .UseMethodBodyFolding(foldMethodBodies ? MethodBodyFoldingMode.All : MethodBodyFoldingMode.None)
            .UseMetadataManager(metadataManager)
            .UseInteropStubManager(interopStubManager)
            .UseLogger(logger)
            .UseDependencyTracking(trackingLevel)
            .UseCompilationRoots(compilationRoots)
            .UseOptimizationMode(optimizationMode)
            .UseDebugInfoProvider(debugInfoProvider);

        if (scanResults != null)
        {
            DevirtualizationManager devirtualizationManager = scanResults.GetDevirtualizationManager();

            builder.UseTypeMapManager(scanResults.GetTypeMapManager());

            substitutions.AppendFrom(scanResults.GetBodyAndFieldSubstitutions());

            substitutionProvider = new SubstitutionProvider(logger, featureSwitches, substitutions);

            ilProvider = new SubstitutedILProvider(unsubstitutedILProvider, substitutionProvider, devirtualizationManager, metadataManager);

            // Use a more precise IL provider that uses whole program analysis for dead branch elimination
            builder.UseILProvider(ilProvider);

            // If we have a scanner, feed the vtable analysis results to the compilation.
            // This could be a command line switch if we really wanted to.
            builder.UseVTableSliceProvider(scanResults.GetVTableLayoutInfo());

            // If we have a scanner, feed the generic dictionary results to the compilation.
            // This could be a command line switch if we really wanted to.
            builder.UseGenericDictionaryLayoutProvider(scanResults.GetDictionaryLayoutInfo());

            // If we have a scanner, we can drive devirtualization using the information
            // we collected at scanning time (effectively sealing unsealed types if possible).
            // This could be a command line switch if we really wanted to.
            builder.UseDevirtualizationManager(devirtualizationManager);

            // If we use the scanner's result, we need to consult it to drive inlining.
            // This prevents e.g. devirtualizing and inlining methods on types that were
            // never actually allocated.
            builder.UseInliningPolicy(scanResults.GetInliningPolicy());

            // Use an error provider that prevents us from re-importing methods that failed
            // to import with an exception during scanning phase. We would see the same failure during
            // compilation, but before RyuJIT gets there, it might ask questions that we don't
            // have answers for because we didn't scan the entire method.
            builder.UseMethodImportationErrorProvider(scanResults.GetMethodImportationErrorProvider());

            // If we're doing preinitialization, use a new preinitialization manager that
            // has the whole program view.
            if (preinitStatics)
            {
                var readOnlyFieldPolicy = scanResults.GetReadOnlyFieldPolicy();
                preinitManager = new PreinitializationManager(typeSystemContext, compilationGroup, ilProvider, scanResults.GetPreinitializationPolicy(),
                    readOnlyFieldPolicy, flowAnnotations);
                builder.UsePreinitializationManager(preinitManager)
                    .UseReadOnlyFieldPolicy(readOnlyFieldPolicy);
            }

            // If we have a scanner, we can inline threadstatics storage using the information
            // we collected at scanning time.
            // Inlined storage implies a single type manager, thus we do not do it in multifile case.
            // This could be a command line switch if we really wanted to.
            //if (libc != "bionic")
            //    builder.UseInlinedThreadStatics(scanResults.GetInlinedThreadStatics());
        }

        ICompilation compilation = builder.ToCompilation();

        if (logger.IsVerbose)
            logger.LogMessage("Generating native code");
        string mapFileName = result.GetValueForOption(MapFileOption);
        string mstatFileName = result.GetValueForOption(MstatOption) ? Path.ChangeExtension(outputFilePath, ".mstat") : null;

        List<ObjectDumper> dumpers = new List<ObjectDumper>();

        if (mapFileName != null)
            dumpers.Add(new XmlObjectDumper(mapFileName));

        if (mstatFileName != null)
            dumpers.Add(new MstatObjectDumper(mstatFileName, typeSystemContext));

        string objectFilePath = Path.ChangeExtension(outputFilePath, targetOS is TargetOS.Windows or TargetOS.UEFI ? ".obj" : ".o");

        PerfWatch compileWatch = new PerfWatch("Native compile");
        CompilationResults compilationResults = compilation.Compile(objectFilePath, ObjectDumper.Compose(dumpers));
        compileWatch.Complete();

        string exportsFile = null;
        if (nativeLib)
        {
            exportsFile = Path.ChangeExtension(outputFilePath, targetOS == TargetOS.Windows ? ".def" : ".txt");
            ExportsFileWriter defFileWriter = new ExportsFileWriter(typeSystemContext, exportsFile, []);
            foreach (var compilationRoot in compilationRoots)
            {
                if (compilationRoot is UnmanagedEntryPointsRootProvider provider && !provider.Hidden)
                    defFileWriter.AddExportedMethods(provider.ExportedMethods);
            }

            defFileWriter.EmitExportedMethods();
        }

        typeSystemContext.LogWarnings(logger);

        if (dgmlLogFileName != null)
            compilationResults.WriteDependencyLog(dgmlLogFileName);

        if (debugInfoProvider is IDisposable)
            ((IDisposable)debugInfoProvider).Dispose();

        preinitManager.LogStatistics(logger);

        if (result.GetValueForOption(NoLinkOption))
        {
            return 0;
        }

        //
        // Run the platform linker
        //

        if (logger.IsVerbose)
            logger.LogMessage("Running the linker");

        string ld = Environment.GetEnvironmentVariable("BFLAT_LD");
        if (ld == null)
        {
            string toolSuffix = RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? ".exe" : "";

            ld = Path.Combine(homePath, "bin", "lld" + toolSuffix);
        }

        bool deterministic = result.GetValueForOption(CommonOptions.DeterministicOption);

        var ldArgs = new StringBuilder();

        if (targetOS is TargetOS.Windows or TargetOS.UEFI)
        {
            ldArgs.Append("-flavor link \"");
            ldArgs.Append(objectFilePath);
            ldArgs.Append("\" ");
            ldArgs.AppendFormat("/out:\"{0}\" ", outputFilePath);
            if (deterministic)
                ldArgs.Append("/Brepro ");

            foreach (var lpath in libPath.Split(RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? ';' : ':'))
            {
                ldArgs.AppendFormat("/libpath:\"{0}\" ", lpath);
            }

            if (targetOS == TargetOS.UEFI)
                ldArgs.Append("/subsystem:EFI_APPLICATION ");
            else if (buildTargetType == BuildTargetType.Exe)
                ldArgs.Append("/subsystem:console ");
            else if (buildTargetType == BuildTargetType.WinExe)
                ldArgs.Append("/subsystem:windows ");

            if (targetOS == TargetOS.UEFI)
            {
                ldArgs.Append("/entry:EfiMain ");
            }
            else if (buildTargetType is BuildTargetType.Exe or BuildTargetType.WinExe)
            {
                if (stdlib == StandardLibType.DotNet)
                    ldArgs.Append("/entry:wmainCRTStartup bootstrapper.obj ");
                else
                    ldArgs.Append("/entry:__managed__Main ");

                if (result.GetValueForOption(NoPieOption) && targetArchitecture != TargetArchitecture.ARM64)
                    ldArgs.Append("/fixed ");
            }
            else if (buildTargetType is BuildTargetType.Shared)
            {
                ldArgs.Append("/dll ");
                if (stdlib == StandardLibType.DotNet)
                    ldArgs.Append("bootstrapperdll.obj ");
                ldArgs.Append($"/def:\"{exportsFile}\" ");
            }

            ldArgs.Append("/incremental:no ");
            if (debugInfoFormat != 0)
                ldArgs.Append("/debug ");
            if (stdlib == StandardLibType.DotNet)
            {
                ldArgs.Append("Runtime.WorkstationGC.lib System.IO.Compression.Native.Aot.lib System.Globalization.Native.Aot.lib aotminipal.lib zlibstatic.lib brotlicommon.lib brotlienc.lib brotlidec.lib standalonegc-disabled.lib ");
                if (targetArchitecture == TargetArchitecture.X64)
                    ldArgs.Append("Runtime.VxsortDisabled.lib ");
            }
            else
            {
                ldArgs.Append("/merge:.modules=.rdata ");
                ldArgs.Append("/merge:.managedcode=.text ");

                if (stdlib == StandardLibType.Zero)
                {
                    if (targetArchitecture is TargetArchitecture.ARM64 or TargetArchitecture.X86)
                        ldArgs.Append("zerolibnative.obj ");
                }
            }
            if (targetOS == TargetOS.Windows)
            {
                if (targetArchitecture != TargetArchitecture.X86)
                    ldArgs.Append("sokol.lib ");
                ldArgs.Append("advapi32.lib bcrypt.lib crypt32.lib iphlpapi.lib kernel32.lib mswsock.lib ncrypt.lib normaliz.lib  ntdll.lib ole32.lib oleaut32.lib user32.lib version.lib ws2_32.lib shell32.lib Secur32.Lib ");

                if (libc != "none")
                {
                    ldArgs.Append("shcrt.lib ");
                    ldArgs.Append("api-ms-win-crt-conio-l1-1-0.lib api-ms-win-crt-convert-l1-1-0.lib api-ms-win-crt-environment-l1-1-0.lib ");
                    ldArgs.Append("api-ms-win-crt-filesystem-l1-1-0.lib api-ms-win-crt-heap-l1-1-0.lib api-ms-win-crt-locale-l1-1-0.lib ");
                    ldArgs.Append("api-ms-win-crt-multibyte-l1-1-0.lib api-ms-win-crt-math-l1-1-0.lib ");
                    ldArgs.Append("api-ms-win-crt-process-l1-1-0.lib api-ms-win-crt-runtime-l1-1-0.lib api-ms-win-crt-stdio-l1-1-0.lib ");
                    ldArgs.Append("api-ms-win-crt-string-l1-1-0.lib api-ms-win-crt-time-l1-1-0.lib api-ms-win-crt-utility-l1-1-0.lib ");
                }
            }
            ldArgs.Append("/opt:ref,icf /nodefaultlib:libcpmt.lib /nodefaultlib:libcmt.lib /nodefaultlib:oldnames.lib /nodefaultlib:uuid.lib ");
        }
        else if (targetOS == TargetOS.Linux)
        {
            ldArgs.Append("-flavor ld ");

            string firstLib = null;
            foreach (var lpath in libPath.Split(RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? ';' : ':'))
            {
                ldArgs.AppendFormat("-L\"{0}\" ", lpath);
                if (firstLib == null)
                    firstLib = lpath;
            }

            ldArgs.Append("-z now -z relro -z noexecstack --hash-style=gnu --eh-frame-hdr ");
            
            if (targetArchitecture == TargetArchitecture.ARM64)
                ldArgs.Append("-EL --fix-cortex-a53-843419 ");
            
            if (libc == "bionic")
                ldArgs.Append("--warn-shared-textrel -z max-page-size=4096 --enable-new-dtags ");

            if (buildTargetType != BuildTargetType.Shared)
            {
                if (libc == "bionic")
                {
                    ldArgs.Append("-dynamic-linker /system/bin/linker64 ");
                    ldArgs.Append($"\"{firstLib}/crtbegin_dynamic.o\" ");
                }
                else
                {
                    if (targetArchitecture == TargetArchitecture.ARM64)
                        ldArgs.Append("-dynamic-linker /lib/ld-linux-aarch64.so.1 ");
                    else
                        ldArgs.Append("-dynamic-linker /lib64/ld-linux-x86-64.so.2 ");
                    ldArgs.Append($"\"{firstLib}/Scrt1.o\" ");
                }
                if (stdlib != StandardLibType.DotNet)
                    ldArgs.Append("--defsym=main=__managed__Main ");
            }
            else
            {
                if (libc == "bionic")
                {
                    ldArgs.Append($"\"{firstLib}/crtbegin_so.o\" ");
                }
            }

            ldArgs.AppendFormat("-o \"{0}\" ", outputFilePath);

            if (libc != "bionic")
            {
                ldArgs.Append($"\"{firstLib}/crti.o\" ");
                ldArgs.Append($"\"{firstLib}/crtbeginS.o\" ");
            }

            ldArgs.Append('"');
            ldArgs.Append(objectFilePath);
            ldArgs.Append('"');
            ldArgs.Append(' ');
            ldArgs.Append("--as-needed --discard-all --gc-sections ");
            ldArgs.Append("-rpath \"$ORIGIN\" ");

            if (buildTargetType == BuildTargetType.Shared)
            {
                if (stdlib == StandardLibType.DotNet)
                {
                    ldArgs.Append($"\"{firstLib}/libbootstrapperdll.o\" ");
                }

                ldArgs.Append("-shared ");
                ldArgs.Append($"--version-script=\"{exportsFile}\" ");
            }
            else
            {
                if (stdlib == StandardLibType.DotNet)
                    ldArgs.Append($"\"{firstLib}/libbootstrapper.o\" ");

                if (!result.GetValueForOption(NoPieOption))
                    ldArgs.Append("-pie ");
            }

            if (stdlib != StandardLibType.None)
            {
                ldArgs.Append("-lSystem.Native ");
                if (stdlib == StandardLibType.DotNet)
                {
                    ldArgs.Append("-lstdc++compat -lRuntime.WorkstationGC -lSystem.IO.Compression.Native -lSystem.Security.Cryptography.Native.OpenSsl -laotminipal -lz -lstandalonegc-disabled ");
                    if (targetArchitecture == TargetArchitecture.X64)
                        ldArgs.Append("-lRuntime.VxsortDisabled ");
                    if (libc != "bionic")
                        ldArgs.Append("-lSystem.Globalization.Native -lSystem.Net.Security.Native ");
                }
                else if (stdlib == StandardLibType.Zero)
                {
                    if (targetArchitecture == TargetArchitecture.ARM64)
                        ldArgs.Append($"\"{firstLib}/libzerolibnative.o\" ");
                }
            }
                

            ldArgs.Append("--as-needed -ldl -lm -lz -z relro -z now --discard-all --gc-sections -lgcc -lc -lgcc ");
            if (libc != "bionic")
                ldArgs.Append("-lrt --as-needed -lgcc_s --no-as-needed -lpthread ");

            if (libc == "bionic")
            {
                if (buildTargetType == BuildTargetType.Shared)
                {
                    ldArgs.Append($"\"{firstLib}/crtend_so.o\" ");
                }
                else
                {
                    ldArgs.Append($"\"{firstLib}/crtend_android.o\" ");
                }
            }
            else
            {
                ldArgs.Append($"\"{firstLib}/crtendS.o\" ");
                ldArgs.Append($"\"{firstLib}/crtn.o\" ");
            }
        }

        ldArgs.AppendJoin(' ', result.GetValueForOption(LdFlagsOption));

        bool printCommands = result.GetValueForOption(PrintCommandsOption);

        static int RunCommand(string command, string args, bool print)
        {
            if (print)
            {
                Console.WriteLine($"{command} {args}");
            }

            var p = Process.Start(command, args);
            p.WaitForExit();
            return p.ExitCode;
        }

        PerfWatch linkWatch = new PerfWatch("Link");
        int exitCode = RunCommand(ld, ldArgs.ToString(), printCommands);
        linkWatch.Complete();

        try { File.Delete(objectFilePath); } catch { }
        if (exportsFile != null)
            try { File.Delete(exportsFile); } catch { }

        if (exitCode == 0
            && targetOS is not TargetOS.Windows and not TargetOS.UEFI
            && result.GetValueForOption(SeparateSymbolsOption))
        {
            if (logger.IsVerbose)
                logger.LogMessage("Running objcopy");

            string objcopy = Environment.GetEnvironmentVariable("BFLAT_OBJCOPY");
            if (objcopy == null)
            {
                string toolSuffix = RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? ".exe" : "";
                objcopy = Path.Combine(homePath, "bin", "llvm-objcopy" + toolSuffix);
            }

            PerfWatch objCopyWatch = new PerfWatch("Objcopy");
            exitCode = RunCommand(objcopy, $"--only-keep-debug \"{outputFilePath}\" \"{outputFilePath}.dwo\"", printCommands);
            if (exitCode != 0) return exitCode;
            RunCommand(objcopy, $"--strip-debug --strip-unneeded \"{outputFilePath}\"", printCommands);
            if (exitCode != 0) return exitCode;
            RunCommand(objcopy, $"--add-gnu-debuglink=\"{outputFilePath}.dwo\" \"{outputFilePath}\"", printCommands);
            if (exitCode != 0) return exitCode;
            objCopyWatch.Complete();
        }

        return exitCode;
    }
}
