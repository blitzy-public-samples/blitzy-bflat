using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;

namespace bflat.Tests
{
    /// <summary>
    /// End-to-end test harness: compiles a C# snippet with a bflat compiler taken from a built layout
    /// [src/bflat.Tests/BflatCompilation.cs:L65-86] and returns the requested output path and the compiler's captured
    /// streams as a <see cref="BflatCompilationResult"/> to be run [src/bflat.Tests/BflatCompilation.cs:L26-63].
    /// </summary>
    /// <remarks>
    /// The constructor locates the compiler once, through the private lookup
    /// [src/bflat.Tests/BflatCompilation.cs:L22], [src/bflat.Tests/BflatCompilation.cs:L65-86]. Starting at the
    /// directory of the executing test assembly, the lookup probes
    /// <c>layouts/&lt;osPart&gt;-&lt;archPart&gt;/&lt;name&gt;</c> in that directory and in each parent in turn, never
    /// the file-system root itself, and returns the first candidate that exists
    /// [src/bflat.Tests/BflatCompilation.cs:L71-83]. When no candidate exists, the lookup throws
    /// <see cref="System.Exception"/> with a message that names the file, the tuple, the start directory and the
    /// directory reached, and asks whether the layouts were built [src/bflat.Tests/BflatCompilation.cs:L85]. The
    /// <c>LayoutsDirectory</c> MSBuild property [src/Directory.Build.props:L3] is not used
    /// [`git grep -n LayoutsDirectory 5c2a614 -- src/bflat.Tests`: no match]. <c>BuildLayouts</c> produces the tuples
    /// <c>windows-x64</c>, <c>windows-arm64</c>, <c>linux-glibc-x64</c> and <c>linux-glibc-arm64</c>
    /// [src/bflat/bflat.csproj:L46-61] and names the compiler <c>bflat.exe</c> in the <c>windows-*</c> layouts and
    /// <c>bflat</c> in the others [src/bflat/bflat.csproj:L195-196]. The lookup takes the file name from the host
    /// OS, <c>bflat.exe</c> on Windows and <c>bflat</c> on every other OS, not from the requested OS part
    /// [src/bflat.Tests/BflatCompilation.cs:L69], so against that output a Windows host matches only
    /// <c>windows-*</c> layouts and every other host only <c>linux-glibc-*</c> layouts. Nothing checks that the host
    /// can execute what the harness starts: the lookup tests only that the file exists
    /// [src/bflat.Tests/BflatCompilation.cs:L78], and the harness starts the found compiler
    /// [src/bflat.Tests/BflatCompilation.cs:L41-47] and <see cref="BflatCompilationResult.Run(string)"/> starts the
    /// requested output path [src/bflat.Tests/BflatCompilationResult.cs:L11-17] directly, without emulation, so the
    /// host must be able to execute both.
    /// </remarks>
    internal class BflatCompilation
    {
        private string _exeExtension;
        private readonly string _compilerPath;

        /// <summary>
        /// Creates a harness for the layout tuple the host selects: OS part <c>windows</c> on Windows and
        /// <c>linux-glibc</c> on every other OS, and the lowercase name of the process architecture as the architecture
        /// part [src/bflat.Tests/BflatCompilation.cs:L15-18].
        /// </summary>
        /// <exception cref="System.Exception">The lookup described on <see cref="BflatCompilation"/> finds no
        /// compiler file for the selected tuple; thrown at [src/bflat.Tests/BflatCompilation.cs:L85] through the
        /// chained <c>(osPart, archPart)</c> constructor [src/bflat.Tests/BflatCompilation.cs:L16-17],
        /// [src/bflat.Tests/BflatCompilation.cs:L22].</exception>
        /// <remarks>
        /// On a host that is neither Windows nor Linux the selected OS part, <c>linux-glibc</c>, is not the host's own
        /// OS [src/bflat.Tests/BflatCompilation.cs:L16]. <c>BuildLayouts</c> produces only <c>x64</c> and
        /// <c>arm64</c> layouts [src/bflat/bflat.csproj:L46-61], so on any other process architecture no layout it
        /// built matches and the constructor throws.
        /// </remarks>
        public BflatCompilation()
            : this(RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? "windows" : "linux-glibc",
                RuntimeInformation.ProcessArchitecture.ToString().ToLowerInvariant())
        { }

        /// <summary>
        /// Creates a harness that uses the compiler of the layout <c>&lt;osPart&gt;-&lt;archPart&gt;</c>
        /// [src/bflat.Tests/BflatCompilation.cs:L20-24], [src/bflat.Tests/BflatCompilation.cs:L67].
        /// </summary>
        /// <param name="osPart">OS part of the layout tuple, for example <c>windows</c> or <c>linux-glibc</c>
        /// [src/bflat.Tests/BflatCompilation.cs:L67]; the exact value <c>windows</c> also gives the requested output
        /// path the <c>.exe</c> suffix [src/bflat.Tests/BflatCompilation.cs:L23].</param>
        /// <param name="archPart">Architecture part of the layout tuple, for example <c>x64</c> or <c>arm64</c>
        /// [src/bflat.Tests/BflatCompilation.cs:L67].</param>
        /// <exception cref="System.Exception">The lookup described on <see cref="BflatCompilation"/> finds no
        /// compiler file for the <c>&lt;osPart&gt;-&lt;archPart&gt;</c> tuple; thrown at
        /// [src/bflat.Tests/BflatCompilation.cs:L85] by that lookup, which this constructor calls
        /// [src/bflat.Tests/BflatCompilation.cs:L22].</exception>
        /// <remarks>
        /// The constructor passes <paramref name="osPart"/> and <paramref name="archPart"/> to the lookup as given,
        /// with no check of its own [src/bflat.Tests/BflatCompilation.cs:L20-24]; the type remarks state which tuples a
        /// host can match.
        /// </remarks>
        public BflatCompilation(string osPart, string archPart)
        {
            _compilerPath = FindCompiler(osPart, archPart);
            _exeExtension = osPart == "windows" ? ".exe" : "";
        }

        /// <summary>
        /// Writes <paramref name="source"/> to a temporary <c>.cs</c> file
        /// [src/bflat.Tests/BflatCompilation.cs:L28-29], compiles it with <c>bflat build</c>
        /// [src/bflat.Tests/BflatCompilation.cs:L31-47], and returns the result once the compiler exits with code 0
        /// [src/bflat.Tests/BflatCompilation.cs:L57-62].
        /// </summary>
        /// <param name="source">C# source text, written unchanged to the temporary file
        /// [src/bflat.Tests/BflatCompilation.cs:L29].</param>
        /// <param name="arguments">Extra <c>bflat build</c> arguments, inserted verbatim and without quoting after the
        /// verb and before the source path [src/bflat.Tests/BflatCompilation.cs:L31-35]; the default is <c>null</c>
        /// [src/bflat.Tests/BflatCompilation.cs:L26]. Assumption: <c>null</c> adds no argument text (reason:
        /// <c>StringBuilder.Append</c> treating a null string as empty is .NET behaviour, not shown in the
        /// repository).</param>
        /// <returns>A <see cref="BflatCompilationResult"/> holding the requested output path that the method passed to
        /// the compiler with <c>-o:</c> [src/bflat.Tests/BflatCompilation.cs:L36-38], which is the temporary base path
        /// plus <c>.exe</c> for a harness created with OS part <c>windows</c> and no suffix otherwise
        /// [src/bflat.Tests/BflatCompilation.cs:L23], [src/bflat.Tests/BflatCompilation.cs:L28], and the compiler's
        /// captured standard error and standard output [src/bflat.Tests/BflatCompilation.cs:L54-55],
        /// [src/bflat.Tests/BflatCompilation.cs:L62]. The path is not a verified executable: the record is constructed
        /// after exit code 0 without checking that a runnable file exists there
        /// [src/bflat.Tests/BflatCompilation.cs:L57-62], and extra arguments such as <c>-c</c>, which produces an
        /// object file without running the linker [src/bflat/BuildCommand.cs:L52], make bflat return 0 before linking
        /// [src/bflat/BuildCommand.cs:L794-797], so no linked output is produced, and the object file is written to
        /// the output path with its extension changed to <c>.obj</c> or <c>.o</c>
        /// [src/bflat/BuildCommand.cs:L764].</returns>
        /// <exception cref="System.Exception">The compiler process has not exited when the 30,000 ms exit wait ends
        /// [src/bflat.Tests/BflatCompilation.cs:L48]; a kill of its process tree is then requested
        /// [src/bflat.Tests/BflatCompilation.cs:L50], and once that call returns the exception is thrown with the
        /// message <c>Timed out</c>, without waiting for the tree to end [src/bflat.Tests/BflatCompilation.cs:L51].
        /// Also thrown when the compiler exits in time with a non-zero code
        /// [src/bflat.Tests/BflatCompilation.cs:L57]; the message then starts with <c>Non-zero exit code</c> and
        /// contains the captured standard output and standard error
        /// [src/bflat.Tests/BflatCompilation.cs:L59].</exception>
        /// <remarks>
        /// The base path comes from <see cref="Path.GetTempFileName"/> [src/bflat.Tests/BflatCompilation.cs:L28], and
        /// the source is written to <c>&lt;base&gt;.cs</c> [src/bflat.Tests/BflatCompilation.cs:L29]; the source file
        /// and the output are never deleted [`git grep -n Delete 5c2a614 -- src/bflat.Tests`: no match]. Assumption:
        /// <see cref="Path.GetTempFileName"/> also creates an empty file at the base path, which is never deleted
        /// either (reason: that is .NET runtime behaviour, not shown in the repository). The compiler runs as a child
        /// process [src/bflat.Tests/BflatCompilation.cs:L47] with standard output and standard error redirected
        /// [src/bflat.Tests/BflatCompilation.cs:L41-45], and the output path is passed explicitly with <c>-o:</c>
        /// [src/bflat.Tests/BflatCompilation.cs:L36-38]. After an in-time exit, standard output and then standard
        /// error are read to their end with no deadline [src/bflat.Tests/BflatCompilation.cs:L54-55]. Assumption: a
        /// read lasts until every process holding the pipe's write end has closed it, so a process the compiler left
        /// running can hold the method past 30,000 ms, and a compiler that writes more than a pipe buffer holds to
        /// either stream blocks on that write and runs out the exit wait (reason: pipe end-of-stream and buffering
        /// semantics are .NET and operating-system behaviour, not in the repository) (TS-33, TS-44).
        /// <c>Test1</c> passes no extra arguments [src/bflat.Tests/UnitTest1.cs:L11], so none changes what its build
        /// writes; a caller that passes arguments such as <c>-c</c> cannot rely on
        /// <see cref="BflatCompilationResult.Run(string)"/>, which starts the returned path directly
        /// [src/bflat.Tests/BflatCompilationResult.cs:L11-17].
        /// </remarks>
        public BflatCompilationResult Build(string source, string arguments = null)
        {
            string fileWithoutExtension = Path.GetTempFileName();
            File.WriteAllText(fileWithoutExtension + ".cs", source);

            StringBuilder argBuilder = new StringBuilder("build ")
                .Append(arguments)
                .Append(" \"")
                .Append(fileWithoutExtension)
                .Append(".cs\" ")
                .Append("-o:\"")
                .Append(fileWithoutExtension)
                .Append(_exeExtension)
                .Append("\" ");

            var psi = new ProcessStartInfo(_compilerPath, argBuilder.ToString())
            {
                RedirectStandardError = true,
                RedirectStandardOutput = true,
            };

            var p = Process.Start(psi);
            if (!p.WaitForExit(30000))
            {
                p.Kill(entireProcessTree: true);
                throw new Exception("Timed out");
            }

            string stdOut = p.StandardOutput.ReadToEnd();
            string stdErr = p.StandardError.ReadToEnd();

            if (p.ExitCode != 0)
            {
                throw new Exception($"Non-zero exit code\nStdout:\n{stdOut}\nStderr:\n{stdErr}");
            }

            return new BflatCompilationResult(fileWithoutExtension + _exeExtension, stdErr, stdOut);
        }

        private static string FindCompiler(string os, string arch)
        {
            string compilerTuple = $"{os}-{arch}";

            string compilerName = RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? "bflat.exe" : "bflat";

            string startPath = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
            string currentPath = startPath;
            string root = Path.GetPathRoot(currentPath);

            while (currentPath != root)
            {
                string candidate = Path.Combine(currentPath, "layouts", compilerTuple, compilerName);
                if (File.Exists(candidate))
                {
                    return candidate;
                }
                currentPath = Path.GetDirectoryName(currentPath);
            }

            throw new Exception($"Compiler '{compilerName}' for '{compilerTuple}' not found in '{startPath}' (reached '{currentPath}'). Did you build the layouts before running tests?");
        }
    }
}
