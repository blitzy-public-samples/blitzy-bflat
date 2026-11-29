using System;
using Xunit;

namespace bflat.Tests;

/// <summary>
/// xUnit test class that holds the repository's only end-to-end compiler test
/// [`git grep -n -E "\[(Fact|Theory)" 5c2a614 -- ":!src/bflat.Tests/UnitTest1.cs"`: no match].
/// </summary>
/// <remarks>
/// The test needs a built layout for the host in or above the test assembly's directory:
/// <see cref="BflatCompilation"/> probes <c>layouts</c> in that directory and in each parent directory short of the
/// file-system root [src/bflat.Tests/BflatCompilation.cs:L71-83]. The CI workflow runs the test only on
/// <c>ubuntu-latest</c> [.github/workflows/cicd.yml:L18] and only in CI mode, that is, when no release version is
/// given [.github/workflows/cicd.yml:L116-118].
/// </remarks>
public class UnitTest1
{
    /// <summary>
    /// Compiles a one-line program that writes <c>Hello</c> with the host's layout compiler, runs it, and asserts that
    /// its standard output is <c>Hello</c> followed by <see cref="Environment.NewLine"/> and that it exits with code 0.
    /// </summary>
    /// <remarks>
    /// The parameterless <see cref="BflatCompilation"/> constructor selects the layout from the host OS and the process
    /// architecture [src/bflat.Tests/BflatCompilation.cs:L15-18]. The source is a single top-level statement, compiled
    /// with no extra <c>bflat build</c> arguments [src/bflat.Tests/BflatCompilation.cs:L26-32]. The test fails when no
    /// layout compiler is found for the host [src/bflat.Tests/BflatCompilation.cs:L85], when compilation does not
    /// finish within 30,000 ms or exits with a non-zero code [src/bflat.Tests/BflatCompilation.cs:L48-60], when the
    /// binary does not exit within 30,000 ms [src/bflat.Tests/BflatCompilationResult.cs:L18-22], or when the binary's
    /// standard output or exit code differs from the expectation [src/bflat.Tests/BflatCompilationResult.cs:L26-31].
    /// </remarks>
    [Fact]
    public void Test1()
    {
        new BflatCompilation().Build("System.Console.WriteLine(\"Hello\");").Run("Hello" + Environment.NewLine);
    }
}