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
        /// Stores the argument count and argument vector it receives for <see cref="GetMainMethodArguments"/>
        /// [src/zerolib/Internal/Startup.Unix.cs:L30-34].
        /// </summary>
        /// <param name="argc">The argument count, including <c>argv[0]</c>
        /// [src/zerolib/Internal/Startup.Unix.cs:L38-39].</param>
        /// <param name="argv">The argument vector; only the pointer is kept [src/zerolib/Internal/Startup.Unix.cs:L33].
        /// When <paramref name="argc"/> is greater than 1, the vector and each string at indexes 1 to <c>argc - 1</c>
        /// must remain readable through every later <see cref="GetMainMethodArguments"/> call until another call to this
        /// method replaces the pointer, because each of those calls reads them through it
        /// [src/zerolib/Internal/Startup.Unix.cs:L38-42].</param>
        /// <remarks>
        /// <para>Writes the process-wide statics <c>s_argc</c> and <c>s_argv</c> and validates nothing
        /// [src/zerolib/Internal/Startup.Unix.cs:L27-34]. It must run before <see cref="GetMainMethodArguments"/>,
        /// which reads those statics [src/zerolib/Internal/Startup.Unix.cs:L38-41].</para>
        /// <para>Assumption: compiler-generated startup code calls it with the values that <c>main</c> receives
        /// (reason: no caller exists in the repository
        /// [`git grep -n -e InitializeCommandLineArgs --and --not -e 'internal static unsafe void InitializeCommandLineArgs' 5c2a614 -- src`: no match]; Linux executables built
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
        /// Supplies the command-line arguments from the argument vector that <see cref="InitializeCommandLineArgs"/>
        /// stored [src/zerolib/Internal/Startup.Unix.cs:L30-34], [src/zerolib/Internal/Startup.Unix.cs:L36-44].
        /// </summary>
        /// <returns>A new array holding, in order, one string for each argument after <c>argv[0]</c> of the stored
        /// vector [src/zerolib/Internal/Startup.Unix.cs:L38-44].</returns>
        /// <remarks>
        /// <para>Unchecked ordering precondition: <see cref="InitializeCommandLineArgs"/> has run first, because
        /// this method reads the statics <c>s_argc</c> and <c>s_argv</c> [src/zerolib/Internal/Startup.Unix.cs:L38-41],
        /// which have no initializer [src/zerolib/Internal/Startup.Unix.cs:L27-28] and which that method stores
        /// [src/zerolib/Internal/Startup.Unix.cs:L30-34].</para>
        /// <para>Unchecked precondition: <c>argc</c> is at least 1, because the array length is <c>s_argc - 1</c>
        /// [src/zerolib/Internal/Startup.Unix.cs:L38] (TS-32). With <c>argc</c> 0 the requested length is negative
        /// [src/zerolib/Internal/Startup.Unix.cs:L38].
        /// Assumption: that allocation fails fast through <c>RhpNewArray</c>, which rejects a negative count
        /// [src/zerolib/Internal/Stubs.cs:L89-90] (reason: how the compiler lowers array allocation is not in the
        /// repository).</para>
        /// <para>Unchecked lifetime precondition: when <c>argc</c> is greater than 1, the argument vector and each string
        /// at indexes 1 to <c>argc - 1</c> remain readable through every call made while that vector's pointer is
        /// installed, from the <see cref="InitializeCommandLineArgs"/> call that stores it until another such call
        /// replaces it. That method keeps only the pointer [src/zerolib/Internal/Startup.Unix.cs:L33], every call of this
        /// method reads the vector and the strings through it [src/zerolib/Internal/Startup.Unix.cs:L38-42], and no other
        /// code names <c>s_argv</c>
        /// [`git grep -n -w -e s_argv --and --not -e 'static sbyte\*\* s_argv;' --and --not -e 's_argv = argv;' --and --not -e 'new string(s_argv\[i\])' 5c2a614 -- src`: no match].</para>
        /// <para>Each successful call allocates a new array and one string per copied argument
        /// [src/zerolib/Internal/Startup.Unix.cs:L38-42]. None of them is freed, because ZeroLib has no garbage collector
        /// [src/zerolib/README.md:L6].</para>
        /// <para>Each element is created with <c>new string(sbyte*)</c> [src/zerolib/Internal/Startup.Unix.cs:L41], that
        /// is, with the <c>extern</c> <c>InternalCall</c> constructor <c>String(sbyte*)</c>
        /// [src/zerolib/System/String.cs:L54-55]. Assumption: that constructor runs the private <c>Ctor(sbyte*)</c>
        /// declared beside it (reason: how the compiler binds <c>InternalCall</c> string constructors is ILCompiler
        /// behaviour, outside the repository). Under that assumption each string at indexes 1 to <c>argc - 1</c>
        /// must also be zero-terminated, because <c>Ctor(sbyte*)</c> reads up to the first zero byte
        /// [src/zerolib/System/String.cs:L57-60].</para>
        /// <para>Assumption: compiler-generated startup code calls it after <see cref="InitializeCommandLineArgs"/>
        /// and passes the returned array to the program's <c>Main</c> (reason: no caller exists in the repository
        /// [`git grep -n -e GetMainMethodArguments --and --not -e 'internal static string\[\] GetMainMethodArguments()' 5c2a614 -- src`: no match]).</para>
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
