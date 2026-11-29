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
/// Times one named compiler phase and, when completed, prints its elapsed wall-clock time as one line on standard
/// output, but only when phase timing is enabled for the process.
/// </summary>
/// <remarks>
/// Timing is enabled only when the <c>BFLAT_TIMINGS</c> environment variable equals <c>1</c> exactly, the value the
/// code compares against [src/bflat/PerfWatch.cs:L25]; a static initializer reads the variable once per process.
/// Each line has the form <c>name: elapsed</c>, with the elapsed <see cref="TimeSpan"/> in its default string form,
/// and is written to <see cref="Console.Out"/>, not to standard error. Callers use the phase names <c>Total</c>
/// [src/bflat/Program.cs:L44], <c>Create IL compilation</c> [src/bflat/BuildCommand.cs:L224], <c>GetEntryPoint</c>
/// [src/bflat/BuildCommand.cs:L240], <c>C# compiler emit</c> [src/bflat/BuildCommand.cs:L255], <c>Scanner</c>
/// [src/bflat/BuildCommand.cs:L657], <c>Native compile</c> [src/bflat/BuildCommand.cs:L766], <c>Link</c>
/// [src/bflat/BuildCommand.cs:L1036] and <c>Objcopy</c> [src/bflat/BuildCommand.cs:L1058]. A default-initialised
/// instance has no stopwatch and is inert: it never prints.
/// </remarks>
internal struct PerfWatch : IDisposable
{
    private Stopwatch _sw;
    private string _name;

    private static bool IsEnabled { get; } = Environment.GetEnvironmentVariable("BFLAT_TIMINGS") == "1";

    /// <summary>
    /// Starts timing the named phase when timing is enabled; otherwise creates an inert instance that never prints.
    /// </summary>
    /// <param name="name">The phase label printed before the elapsed time.</param>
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
    /// Prints the phase line to standard output if this instance started a stopwatch; otherwise does nothing.
    /// </summary>
    /// <remarks>
    /// The stopwatch is not stopped, and the line is printed on every call, so a second call prints a second line
    /// with a later elapsed time.
    /// </remarks>
    public void Complete()
    {
        if (_sw != null)
        {
            Console.WriteLine($"{_name}: {_sw.Elapsed}");
        }
    }

    /// <summary>
    /// Calls <see cref="Complete"/>, so a <c>using</c> declaration prints the phase line when its scope exits, as for
    /// the <c>Total</c> phase [src/bflat/Program.cs:L44].
    /// </summary>
    public void Dispose() => Complete();
}
