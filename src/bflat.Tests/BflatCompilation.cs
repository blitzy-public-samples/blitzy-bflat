using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;

namespace bflat.Tests
{
    /// <summary>
    /// End-to-end test harness: compiles a C# snippet with a bflat compiler taken from a built layout and returns the
    /// produced binary as a <see cref="BflatCompilationResult"/> to be run.
    /// </summary>
    /// <remarks>
    /// The constructor locates the compiler once. Starting at the directory of the executing test assembly, the lookup
    /// probes <c>layouts/&lt;osPart&gt;-&lt;archPart&gt;/&lt;name&gt;</c> in that directory and in each parent in
    /// turn and uses the first file that exists; the file-system root itself is not probed. The compiler file name is
    /// <c>bflat.exe</c> on a Windows host and <c>bflat</c> otherwise, independent of the requested OS part. When no
    /// candidate exists, the lookup throws <see cref="System.Exception"/> with a message that names the file, the
    /// tuple, the start directory and the directory reached, and asks whether the layouts were built. The
    /// <c>LayoutsDirectory</c> MSBuild property [src/Directory.Build.props:L3] is not used; discovery only walks
    /// parent directories. <c>BuildLayouts</c> produces the tuples <c>windows-x64</c>, <c>windows-arm64</c>,
    /// <c>linux-glibc-x64</c> and <c>linux-glibc-arm64</c> [src/bflat/bflat.csproj:L46-61], naming the compiler
    /// <c>bflat.exe</c> in the layouts for Windows hosts and <c>bflat</c> otherwise [src/bflat/bflat.csproj:L195-196].
    /// Nothing is emulated: the harness starts the found compiler directly, and
    /// <see cref="BflatCompilationResult.Run(string)"/> starts the produced binary directly
    /// [src/bflat.Tests/BflatCompilationResult.cs:L11-17], so the host must be able to execute both.
    /// </remarks>
    internal class BflatCompilation
    {
        private string _exeExtension;
        private readonly string _compilerPath;

        /// <summary>
        /// Creates a harness for the host's own layout: OS part <c>windows</c> on Windows and <c>linux-glibc</c> on any
        /// other OS, and the lowercase name of the process architecture as the architecture part.
        /// </summary>
        /// <exception cref="System.Exception">No compiler for the selected tuple exists under <c>layouts</c> in the
        /// test assembly's directory or any parent directory the lookup probes; thrown by the private compiler lookup
        /// through the constructor chain.</exception>
        /// <remarks>
        /// <c>BuildLayouts</c> produces only <c>x64</c> and <c>arm64</c> layouts [src/bflat/bflat.csproj:L46-61], so on
        /// any other process architecture no layout it built matches and the lookup throws.
        /// </remarks>
        public BflatCompilation()
            : this(RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? "windows" : "linux-glibc",
                RuntimeInformation.ProcessArchitecture.ToString().ToLowerInvariant())
        { }

        /// <summary>
        /// Creates a harness that uses the compiler of the layout <c>&lt;osPart&gt;-&lt;archPart&gt;</c>.
        /// </summary>
        /// <param name="osPart">OS part of the layout tuple, for example <c>windows</c> or <c>linux-glibc</c>; the
        /// exact value <c>windows</c> also gives the produced binary the <c>.exe</c> suffix.</param>
        /// <param name="archPart">Architecture part of the layout tuple, for example <c>x64</c> or
        /// <c>arm64</c>.</param>
        /// <exception cref="System.Exception">No compiler file exists in
        /// <c>layouts/&lt;osPart&gt;-&lt;archPart&gt;/</c> under the test assembly's directory or any parent directory
        /// the lookup probes; thrown by the private compiler lookup.</exception>
        /// <remarks>
        /// The compiler file name follows the host OS, not <paramref name="osPart"/>, while <c>BuildLayouts</c> names
        /// the compiler after the layout's OS [src/bflat/bflat.csproj:L195-196], so only layouts of the host's OS
        /// family resolve. A layout for another architecture can resolve, but its compiler must still be executable on
        /// the host.
        /// </remarks>
        public BflatCompilation(string osPart, string archPart)
        {
            _compilerPath = FindCompiler(osPart, archPart);
            _exeExtension = osPart == "windows" ? ".exe" : "";
        }

        /// <summary>
        /// Writes <paramref name="source"/> to a temporary <c>.cs</c> file, compiles it with <c>bflat build</c>, and
        /// returns the result once the compiler exits with code 0.
        /// </summary>
        /// <param name="source">C# source text, written unchanged to the temporary file.</param>
        /// <param name="arguments">Extra <c>bflat build</c> arguments, inserted verbatim and without quoting after the
        /// verb and before the source path; <c>null</c>, the default, adds none.</param>
        /// <returns>A <see cref="BflatCompilationResult"/> holding the output binary's path, which is the temporary
        /// base path plus <c>.exe</c> for a harness created with OS part <c>windows</c> and no suffix otherwise, and
        /// the compiler's captured standard error and standard output.</returns>
        /// <exception cref="System.Exception">The compiler does not exit within 30,000 ms; its process tree is killed
        /// and the message is <c>Timed out</c>. Also thrown when the compiler exits with a non-zero code; the message
        /// then starts with <c>Non-zero exit code</c> and contains the captured standard output and standard
        /// error.</exception>
        /// <remarks>
        /// The base path comes from <see cref="Path.GetTempFileName"/>, which creates an empty file there; that file,
        /// <c>&lt;base&gt;.cs</c> and the output binary are never deleted. The compiler runs as a child process with
        /// standard output and standard error redirected, and the output path is passed explicitly with <c>-o:</c>.
        /// The wait limit is 30,000 milliseconds, after which the entire process tree is killed; both streams are read
        /// only after the process exits.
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
