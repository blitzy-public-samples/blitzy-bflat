using System;
using Xunit;

namespace bflat.Tests;

/// <summary>
/// xUnit test class that holds the repository's only end-to-end compiler test
/// [`git grep -n -E "\[(Fact|Theory)" 5c2a614 -- ":!src/bflat.Tests/UnitTest1.cs"`: no match].
/// </summary>
/// <remarks>
/// The test needs a built layout for the tuple that the parameterless <see cref="BflatCompilation"/> constructor
/// selects [src/bflat.Tests/BflatCompilation.cs:L15-18], in or above the test assembly's directory:
/// <see cref="BflatCompilation"/> probes <c>layouts</c> in that directory and in each parent directory short of the
/// file-system root [src/bflat.Tests/BflatCompilation.cs:L71-83]. The CI workflow runs the test only on
/// <c>ubuntu-latest</c> [.github/workflows/cicd.yml:L18] and only in CI mode, that is, when no release version is
/// given [.github/workflows/cicd.yml:L116-118].
/// </remarks>
public class UnitTest1
{
    /// <summary>
    /// Compiles and runs the one-line program <c>System.Console.WriteLine("Hello");</c> and expects <c>Hello</c>
    /// followed by <see cref="Environment.NewLine"/> on its standard output [src/bflat.Tests/UnitTest1.cs:L11]. It
    /// uses the compiler of the layout that the parameterless <see cref="BflatCompilation"/> constructor selects
    /// [src/bflat.Tests/BflatCompilation.cs:L15-18], and <see cref="BflatCompilationResult.Run"/> asserts that standard
    /// output, then exit code 0 [src/bflat.Tests/BflatCompilationResult.cs:L26-31].
    /// </summary>
    /// <exception cref="System.Exception">
    /// Propagates from the harness calls [src/bflat.Tests/UnitTest1.cs:L11] in four cases. No compiler file is found for
    /// the tuple that the parameterless constructor passes down its constructor chain
    /// [src/bflat.Tests/BflatCompilation.cs:L15-22], thrown at [src/bflat.Tests/BflatCompilation.cs:L85]. The compiler
    /// has not exited when its 30,000 ms exit wait ends; a kill of its process tree is then requested, and once that
    /// call returns, the exception is thrown with the message <c>Timed out</c>, without waiting for the tree to end
    /// [src/bflat.Tests/BflatCompilation.cs:L48-51]. The compiler exits with a non-zero code; the
    /// message starts <c>Non-zero exit code</c> and includes both captured streams
    /// [src/bflat.Tests/BflatCompilation.cs:L57-59]. The binary has not exited when its 30,000 ms exit wait ends; a kill
    /// of its process tree is then requested, and once that call returns, the exception is thrown with the message
    /// <c>Timed out</c>, without waiting for the tree to end [src/bflat.Tests/BflatCompilationResult.cs:L18-21].
    /// </exception>
    /// <remarks>
    /// The parameterless constructor selects <c>windows</c> on Windows and <c>linux-glibc</c> on every other OS, each
    /// with the lowercase process architecture [src/bflat.Tests/BflatCompilation.cs:L15-18]. The call omits the second
    /// <see cref="BflatCompilation.Build"/> argument, so the source is compiled with no extra <c>bflat build</c>
    /// arguments [src/bflat.Tests/UnitTest1.cs:L11]; that parameter, <c>arguments</c>, defaults to <c>null</c>
    /// [src/bflat.Tests/BflatCompilation.cs:L26]. The stdout comparison runs first, then the exit-code comparison
    /// [src/bflat.Tests/BflatCompilationResult.cs:L26-31]. Assumption: a failed <c>Assert.Equal</c> throws, so it fails
    /// the test and a stdout mismatch leaves the exit code unchecked (reason: assertion failure handling is xUnit
    /// behaviour, not shown in the repository).
    /// </remarks>
    [Fact]
    public void Test1()
    {
        new BflatCompilation().Build("System.Console.WriteLine(\"Hello\");").Run("Hello" + Environment.NewLine);
    }
}