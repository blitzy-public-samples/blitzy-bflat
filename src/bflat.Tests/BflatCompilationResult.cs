using System;
using System.Diagnostics;
using Xunit;

namespace bflat.Tests
{
    /// <summary>
    /// Holds the output path that <see cref="BflatCompilation.Build(string, string)"/> requested from the bflat
    /// compiler and the compiler output captured during that build [src/bflat.Tests/BflatCompilation.cs:L62].
    /// </summary>
    /// <param name="BinaryName">The requested output path, passed to the compiler with <c>-o:</c>
    /// [src/bflat.Tests/BflatCompilation.cs:L36-38]: the build's temporary base path plus the executable suffix,
    /// <c>.exe</c> for OS part <c>windows</c> and none otherwise [src/bflat.Tests/BflatCompilation.cs:L23],
    /// [src/bflat.Tests/BflatCompilation.cs:L28], [src/bflat.Tests/BflatCompilation.cs:L62]. The build does not check
    /// that a runnable file exists there [src/bflat.Tests/BflatCompilation.cs:L57-62].</param>
    /// <param name="StdErr">The text the bflat compiler wrote to standard error during the build
    /// [src/bflat.Tests/BflatCompilation.cs:L54-55], [src/bflat.Tests/BflatCompilation.cs:L62].</param>
    /// <param name="StdOut">The text the bflat compiler wrote to standard output during the build
    /// [src/bflat.Tests/BflatCompilation.cs:L54-55], [src/bflat.Tests/BflatCompilation.cs:L62].</param>
    /// <remarks>
    /// <see cref="BflatCompilation.Build(string, string)"/> creates an instance only after the compiler exits with
    /// code 0 [src/bflat.Tests/BflatCompilation.cs:L57-62]. <see cref="StdErr"/> and <see cref="StdOut"/> are the
    /// compiler's streams, not those of the file <see cref="Run(string)"/> starts
    /// [src/bflat.Tests/BflatCompilation.cs:L54-55], and <see cref="Run(string)"/> reads neither of them
    /// [src/bflat.Tests/BflatCompilationResult.cs:L9-32].
    /// </remarks>
    internal record BflatCompilationResult(string BinaryName, string StdErr, string StdOut)
    {
        /// <summary>
        /// Starts the file at <see cref="BinaryName"/> and asserts its standard output, when an expectation is given,
        /// and then its exit code 0 [src/bflat.Tests/BflatCompilationResult.cs:L11-31].
        /// </summary>
        /// <param name="expectedOutput">The complete expected standard output of the started process, compared with
        /// xUnit <c>Assert.Equal</c> [src/bflat.Tests/BflatCompilationResult.cs:L28]; <c>null</c>, the default
        /// [src/bflat.Tests/BflatCompilationResult.cs:L9], skips the comparison
        /// [src/bflat.Tests/BflatCompilationResult.cs:L26-29].</param>
        /// <exception cref="System.Exception">The started process does not exit within 30,000 ms
        /// [src/bflat.Tests/BflatCompilationResult.cs:L18]; the method then calls <c>Kill(entireProcessTree: true)</c>
        /// [src/bflat.Tests/BflatCompilationResult.cs:L20] and, once that call returns, throws the exception with the
        /// message <c>Timed out</c>, with no wait for the tree to end
        /// [src/bflat.Tests/BflatCompilationResult.cs:L21].</exception>
        /// <remarks>
        /// The method needs a runnable file at <see cref="BinaryName"/>, because it starts that path directly as a
        /// child process [src/bflat.Tests/BflatCompilationResult.cs:L11-17], with standard output and standard error
        /// redirected [src/bflat.Tests/BflatCompilationResult.cs:L13-14]. Assumption: when no runnable file exists
        /// there, the start fails with a framework exception, not a test assertion (reason: process start failures
        /// are .NET and operating-system behaviour, not in the repository). The 30,000 ms limit bounds only the wait
        /// for that process to exit [src/bflat.Tests/BflatCompilationResult.cs:L18]: when it expires, the method calls
        /// <c>Kill(entireProcessTree: true)</c> [src/bflat.Tests/BflatCompilationResult.cs:L20] and, once that call
        /// returns, throws <c>Timed out</c> with no wait for the tree to end, so the end of the tree is not confirmed
        /// [src/bflat.Tests/BflatCompilationResult.cs:L21]. After an in-time exit, only standard output is read, to
        /// its end and with no deadline [src/bflat.Tests/BflatCompilationResult.cs:L24]; standard error is redirected
        /// but never read [src/bflat.Tests/BflatCompilationResult.cs:L13],
        /// [src/bflat.Tests/BflatCompilationResult.cs:L24-31]. Assumption: a read waits for end of stream, which
        /// arrives only once every process holding the pipe's write end has closed it, so a process the started file
        /// left running can keep the method waiting past 30,000 ms, and a process that writes more than a pipe buffer
        /// holds to either redirected stream, including the standard error that is never read, blocks on that write
        /// and does not exit (reason: pipe end-of-stream and buffering semantics are .NET and operating-system
        /// behaviour, not in the repository). The exit wait of such a process expires, the kill is requested and,
        /// once that call returns, <c>Timed out</c> is thrown, so its termination is not confirmed
        /// [src/bflat.Tests/BflatCompilationResult.cs:L18-21]. The output comparison
        /// runs only when <paramref name="expectedOutput"/> is not <c>null</c>
        /// [src/bflat.Tests/BflatCompilationResult.cs:L26-29], and the exit-code assertion follows it
        /// [src/bflat.Tests/BflatCompilationResult.cs:L31]. Assumption: a failed <c>Assert.Equal</c> throws, so it
        /// surfaces as an xUnit test failure rather than as the timeout exception, and a failed output comparison
        /// leaves the exit code unasserted (reason: assertion failure handling is xUnit behaviour, not shown in the
        /// repository).
        /// </remarks>
        public void Run(string expectedOutput = null)
        {
            var psi = new ProcessStartInfo(BinaryName)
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
            
            if (expectedOutput != null)
            {
                Assert.Equal(expectedOutput, stdOut);
            }

            Assert.Equal(0, p.ExitCode);
        }

    }
}
