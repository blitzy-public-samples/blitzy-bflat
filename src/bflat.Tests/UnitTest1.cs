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
    /// followed by <see cref="Environment.NewLine"/> on its standard output [src/bflat.Tests/UnitTest1.cs:L11] and
    /// exit code 0 [src/bflat.Tests/BflatCompilationResult.cs:L31].
    /// </summary>
    /// <exception cref="System.Exception">
    /// Propagates from the harness calls [src/bflat.Tests/UnitTest1.cs:L11]. Compile phase: no compiler file is found
    /// for the tuple the parameterless constructor selects [src/bflat.Tests/BflatCompilation.cs:L85], the compiler
    /// does not exit within its exit wait (<c>Timed out</c>) [src/bflat.Tests/BflatCompilation.cs:L51], or bflat
    /// exits with a non-zero code (<c>Non-zero exit code</c>) [src/bflat.Tests/BflatCompilation.cs:L59]. Run phase:
    /// the program does not exit within its exit wait (<c>Timed out</c>)
    /// [src/bflat.Tests/BflatCompilationResult.cs:L21].
    /// </exception>
    /// <remarks>
    /// The source is compiled with no extra <c>bflat build</c> arguments [src/bflat.Tests/UnitTest1.cs:L11], and the
    /// test needs a host that can execute both the compiler and the program it produces, as the preconditions on
    /// <see cref="BflatCompilation"/> state [src/bflat.Tests/BflatCompilation.cs:L47],
    /// [src/bflat.Tests/BflatCompilationResult.cs:L17]. Assumption: a failed <c>Assert.Equal</c> fails the test
    /// (reason: assertion failure handling is xUnit behaviour, not shown in the repository).
    /// </remarks>
    [Fact]
    public void Test1()
    {
        new BflatCompilation().Build("System.Console.WriteLine(\"Hello\");").Run("Hello" + Environment.NewLine);
    }
}