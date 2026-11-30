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

using System;
using System.Diagnostics;

/// <summary>
/// Times one named compiler phase and, when phase timing is enabled for the process, writes its elapsed wall-clock
/// time to standard output [src/bflat/PerfWatch.cs:L27-47].
/// </summary>
/// <remarks>
/// Timing is enabled only when the <c>BFLAT_TIMINGS</c> environment variable equals <c>1</c> exactly, the value the
/// code compares against [src/bflat/PerfWatch.cs:L25]; a static initializer reads the variable once per process.
/// Each write has the form <c>name: elapsed</c>, with the elapsed <see cref="TimeSpan"/> in its default string form,
/// and goes to <see cref="Console.Out"/>, not to standard error [src/bflat/PerfWatch.cs:L45]. The label is written
/// as given [src/bflat/PerfWatch.cs:L31], [src/bflat/PerfWatch.cs:L45], so a write is one line only for a single-line
/// label, and a null or empty label contributes no text before the colon. A default-initialised instance has no
/// stopwatch [src/bflat/PerfWatch.cs:L22] and never prints [src/bflat/PerfWatch.cs:L43].
/// </remarks>
internal struct PerfWatch : IDisposable
{
    private Stopwatch _sw;
    private string _name;

    private static bool IsEnabled { get; } = Environment.GetEnvironmentVariable("BFLAT_TIMINGS") == "1";

    /// <summary>
    /// Creates a timer for the named phase.
    /// </summary>
    /// <param name="name">The phase label printed before the elapsed time.</param>
    /// <remarks>
    /// When timing is enabled, the constructor stores <paramref name="name"/> and starts a stopwatch
    /// [src/bflat/PerfWatch.cs:L29-32]; otherwise the instance has no stopwatch [src/bflat/PerfWatch.cs:L34-38].
    /// </remarks>
    public PerfWatch(string name)
    {
        if (IsEnabled)
        {
            _name = name;
            _sw = Stopwatch.StartNew();
        }
        else
        {
            _name = null;
            _sw = null;
        }
    }

    /// <summary>
    /// Prints the phase line to standard output if this instance started a stopwatch; otherwise does nothing
    /// [src/bflat/PerfWatch.cs:L43-46].
    /// </summary>
    /// <remarks>
    /// The stopwatch is neither stopped nor reset, so every call on an instance with a stopwatch writes the phase line
    /// again, carrying the elapsed reading taken at that call [src/bflat/PerfWatch.cs:L41-47].
    /// </remarks>
    public void Complete()
    {
        if (_sw != null)
        {
            Console.WriteLine($"{_name}: {_sw.Elapsed}");
        }
    }

    /// <summary>
    /// Completes the phase [src/bflat/PerfWatch.cs:L49], so a <c>using</c> declaration can time the scope it encloses.
    /// </summary>
    /// <remarks>
    /// Dispose calls <see cref="Complete"/> [src/bflat/PerfWatch.cs:L49], so leaving a <c>using</c> scope writes the
    /// phase line under the conditions stated on <see cref="Complete"/>.
    /// </remarks>
    public void Dispose() => Complete();
}
