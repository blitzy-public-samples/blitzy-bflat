// bflat minimal runtime library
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

#if LINUX

using System;
using System.Runtime;
using System.Runtime.InteropServices;

namespace Internal.Runtime.CompilerHelpers
{
    unsafe partial class StartupCodeHelpers
    {
        static int s_argc;
        static sbyte** s_argv;

        /// <summary>
        /// Stores the process argument count and argument vector for <see cref="GetMainMethodArguments"/>.
        /// </summary>
        /// <param name="argc">The argument count, including <c>argv[0]</c>.</param>
        /// <param name="argv">The argument vector; the pointer is kept, and the strings it points to are not
        /// copied.</param>
        /// <remarks>
        /// <para>Writes the process-wide statics <c>s_argc</c> and <c>s_argv</c> and validates nothing
        /// [src/zerolib/Internal/Startup.Unix.cs:L27-34].</para>
        /// <para>Assumption: compiler-generated startup code calls it with the values that <c>main</c> receives
        /// (reason: no caller exists in the repository
        /// [`git grep -n InitializeCommandLineArgs 5c2a614 -- src`: declarations only]; Linux executables built
        /// with a standard library other than DotNet bind <c>main</c> to <c>__managed__Main</c>
        /// [src/bflat/BuildCommand.cs:L899], [src/bflat/BuildCommand.cs:L919],
        /// [src/bflat/BuildCommand.cs:L934-935]).</para>
        /// </remarks>
        internal static unsafe void InitializeCommandLineArgs(int argc, sbyte** argv)
        {
            s_argc = argc;
            s_argv = argv;
        }

        /// <summary>
        /// Builds the argument array passed to the program's <c>Main</c>.
        /// </summary>
        /// <returns>A new array of the arguments after <c>argv[0]</c>, each converted with the <c>String(sbyte*)</c>
        /// constructor, whose ZeroLib implementation reads up to the first zero byte
        /// [src/zerolib/Internal/Startup.Unix.cs:L38-44], [src/zerolib/System/String.cs:L55-60].</returns>
        /// <remarks>
        /// <para>Unchecked precondition: <c>argc</c> is at least 1, because the array length is <c>s_argc - 1</c>
        /// [src/zerolib/Internal/Startup.Unix.cs:L38] (TS-32). With <c>argc</c> 0 the requested length is negative.
        /// Assumption: that allocation fails fast through <c>RhpNewArray</c>, which rejects a negative count
        /// [src/zerolib/Internal/Stubs.cs:L89-90] (reason: how the compiler lowers array allocation is not in the
        /// repository).</para>
        /// <para>Each call allocates a new array and new strings, which are never freed: ZeroLib has no GC
        /// [src/zerolib/README.md:L6].</para>
        /// <para>Assumption: the extern <c>String(sbyte*)</c> constructor runs the private <c>Ctor(sbyte*)</c>
        /// declared beside it (reason: how the compiler binds <c>InternalCall</c> string constructors is ILCompiler
        /// behaviour, outside the repository).</para>
        /// <para>Assumption: compiler-generated startup code calls it after <see cref="InitializeCommandLineArgs"/>
        /// (reason: no caller exists in the repository
        /// [`git grep -n GetMainMethodArguments 5c2a614 -- src`: declarations only]).</para>
        /// </remarks>
        internal static string[] GetMainMethodArguments()
        {
            string[] args = new string[s_argc - 1];
            for (int i = 1; i < s_argc; ++i)
            {
                args[i - 1] = new string(s_argv[i]);
            }

            return args;
        }
    }
}

#endif
