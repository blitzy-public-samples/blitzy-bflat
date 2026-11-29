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
/// Times one named compiler phase and, when the instance has a stopwatch, writes its elapsed wall-clock time to
/// standard output in one <see cref="Console.WriteLine(string)"/> call per completion [src/bflat/PerfWatch.cs:L41-47].
/// The constructor creates that stopwatch only while phase timing is enabled for the process
/// [src/bflat/PerfWatch.cs:L27-39].
/// </summary>
/// <remarks>
/// Timing is enabled only when the <c>BFLAT_TIMINGS</c> environment variable equals <c>1</c> exactly, the value the
/// code compares against [src/bflat/PerfWatch.cs:L25]; a static initializer reads the variable once per process.
/// Each write has the form <c>name: elapsed</c>, with the elapsed <see cref="TimeSpan"/> in its default string form,
/// and goes to <see cref="Console.Out"/>, not to standard error [src/bflat/PerfWatch.cs:L45]. The constructor stores
/// the label as given [src/bflat/PerfWatch.cs:L31], so a write is one line only for a single-line label: a label
/// containing line breaks spans several output lines, and a null or empty label contributes no text before the
/// colon [src/bflat/PerfWatch.cs:L45]. Callers use the single-line literal phase names <c>Total</c>
/// [src/bflat/Program.cs:L44], <c>Create IL compilation</c> [src/bflat/BuildCommand.cs:L224], <c>GetEntryPoint</c>
/// [src/bflat/BuildCommand.cs:L240], <c>C# compiler emit</c> [src/bflat/BuildCommand.cs:L255], <c>Scanner</c>
/// [src/bflat/BuildCommand.cs:L657], <c>Native compile</c> [src/bflat/BuildCommand.cs:L766], <c>Link</c>
/// [src/bflat/BuildCommand.cs:L1036] and <c>Objcopy</c> [src/bflat/BuildCommand.cs:L1058]. A default-initialised
/// instance has no stopwatch [src/bflat/PerfWatch.cs:L22] and is inert: it never prints, because every write
/// requires a stopwatch [src/bflat/PerfWatch.cs:L43].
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
    /// [src/bflat/PerfWatch.cs:L29-32]. Otherwise it sets the label and the stopwatch to null, leaving an inert
    /// instance [src/bflat/PerfWatch.cs:L34-38]: <see cref="Complete"/> never prints for it
    /// [src/bflat/PerfWatch.cs:L43], nor does <see cref="Dispose"/>, which forwards to it [src/bflat/PerfWatch.cs:L49].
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
    /// Dispose forwards to <see cref="Complete"/> [src/bflat/PerfWatch.cs:L49], so leaving a <c>using</c> scope, as for
    /// the <c>Total</c> phase [src/bflat/Program.cs:L44], writes the phase line only when the instance has a stopwatch,
    /// that is, when it was constructed while timing was enabled [src/bflat/PerfWatch.cs:L29-32]; a disabled or
    /// default-initialised instance writes nothing [src/bflat/PerfWatch.cs:L43].
    /// </remarks>
    public void Dispose() => Complete();
}
