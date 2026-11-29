using System;
using System.Diagnostics;
using Xunit;

namespace bflat.Tests
{
    /// <summary>
    /// Holds the path of the native binary that <see cref="BflatCompilation.Build(string, string)"/> produced and
    /// the bflat compiler output captured during that build.
    /// </summary>
    /// <param name="BinaryName">Path of the produced binary: the build's temporary base path plus the executable
    /// suffix, <c>.exe</c> for the <c>windows</c> layout and none otherwise [src/bflat.Tests/BflatCompilation.cs:L23],
    /// [src/bflat.Tests/BflatCompilation.cs:L28], [src/bflat.Tests/BflatCompilation.cs:L62].</param>
    /// <param name="StdErr">The text the bflat compiler wrote to standard error during the build.</param>
    /// <param name="StdOut">The text the bflat compiler wrote to standard output during the build.</param>
    /// <remarks>
    /// <see cref="BflatCompilation.Build(string, string)"/> creates an instance only after the compiler exits with
    /// code 0 [src/bflat.Tests/BflatCompilation.cs:L57-62]. <see cref="StdErr"/> and <see cref="StdOut"/> are the
    /// compiler's streams, not the produced binary's [src/bflat.Tests/BflatCompilation.cs:L54-55], and
    /// <see cref="Run(string)"/> reads neither of them.
    /// </remarks>
    internal record BflatCompilationResult(string BinaryName, string StdErr, string StdOut)
    {
        /// <summary>
        /// Runs the produced binary and asserts its standard output, when an expectation is given, and its exit
        /// code 0.
        /// </summary>
        /// <param name="expectedOutput">The complete expected standard output of the binary, compared with xUnit
        /// <c>Assert.Equal</c>; <c>null</c>, the default, skips the output assertion.</param>
        /// <exception cref="System.Exception">The binary does not exit within 30,000 ms; its process tree is killed
        /// and the message is <c>Timed out</c>.</exception>
        /// <remarks>
        /// The binary at <see cref="BinaryName"/> is started directly as a child process, with standard output and
        /// standard error redirected. The wait limit is 30,000 milliseconds, after which the entire process tree is
        /// killed. Standard output is read only after the process exits; standard error is redirected but never
        /// read. The output assertion runs before the exit-code assertion, and assertion failures surface as xUnit
        /// test failures rather than as the timeout exception.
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
