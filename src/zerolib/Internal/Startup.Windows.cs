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

#if WINDOWS

using System;
using System.Runtime;
using System.Runtime.InteropServices;

namespace Internal.Runtime.CompilerHelpers
{
    unsafe partial class StartupCodeHelpers
    {
        /// <summary>
        /// Does nothing and ignores both parameters [src/zerolib/Internal/Startup.Windows.cs:L27-30].
        /// <see cref="GetMainMethodArguments"/> obtains its argument count and vector from the process command line
        /// instead [src/zerolib/Internal/Startup.Windows.cs:L34-35].
        /// </summary>
        /// <param name="argc">Not meaningful and not used: the C runtime did not start the process
        /// [src/zerolib/Internal/Startup.Windows.cs:L29]. Windows executables built against ZeroLib are linked with the entry
        /// point <c>__managed__Main</c>, whereas <c>DotNet</c> executables use <c>wmainCRTStartup</c>
        /// [src/bflat/BuildCommand.cs:L843-848].</param>
        /// <param name="argv">Not meaningful and not used, for the same reason as <paramref name="argc"/>.</param>
        /// <remarks>
        /// Assumption: compiler-generated startup code calls this method (reason: nothing in the repository calls it
        /// [`git grep -n -e InitializeCommandLineArgs --and --not -e 'internal static unsafe void InitializeCommandLineArgs' 5c2a614 -- src`: no match];
        /// the call is ILCompiler behaviour).
        /// </remarks>
        internal static unsafe void InitializeCommandLineArgsW(int argc, char** argv)
        {
            // argc and argv are a lie because CRT didn't start the process on Windows
        }

        /// <summary>
        /// Supplies the command-line arguments from the process command line rather than from the values passed to
        /// <see cref="InitializeCommandLineArgsW"/> [src/zerolib/Internal/Startup.Windows.cs:L27-35].
        /// </summary>
        /// <returns>A new array holding, in order, one string for each argument that <c>CommandLineToArgvW</c> returns
        /// except the first (index 0) [src/zerolib/Internal/Startup.Windows.cs:L35-49].</returns>
        /// <remarks>
        /// <para>The method passes <c>GetCommandLineW()</c> to <c>CommandLineToArgvW</c>, whose external Win32 contract
        /// defines how the command line is split into arguments, and takes the argument count from that function's out
        /// parameter [src/zerolib/Internal/Startup.Windows.cs:L34-35]. For Windows targets bflat binds
        /// <c>shell32!CommandLineToArgvW</c> directly, noting that ZeroLib uses it [src/bflat/BuildCommand.cs:L490-497].</para>
        /// <para>Neither the returned pointer nor the count is checked, and the array length is <c>argc - 1</c>, so the
        /// method relies on a non-null result and a count of at least 1; with a count of 0 the requested length is negative
        /// [src/zerolib/Internal/Startup.Windows.cs:L35-46].</para>
        /// <para>Each successful call parses the command line again and allocates a new array and one string per copied
        /// argument [src/zerolib/Internal/Startup.Windows.cs:L35-47]. None of them is freed, because ZeroLib has no garbage
        /// collector [src/zerolib/README.md:L6], and the buffer that <c>CommandLineToArgvW</c> returns is never released
        /// [src/zerolib/Internal/Startup.Windows.cs:L35-50],
        /// [`git grep -n -i -E "LocalFree|free\(" 5c2a614 -- src/zerolib`: no match].</para>
        /// <para>Each element is created with <c>new string(char*)</c> [src/zerolib/Internal/Startup.Windows.cs:L46], that
        /// is, with the <c>extern</c> constructor <c>String(char*)</c>, which ZeroLib declares beside a private
        /// <c>Ctor(char*)</c> that copies the characters before the first zero character
        /// [src/zerolib/System/String.cs:L40-51].</para>
        /// <para>Assumption: the compiler routes the <c>String(char*)</c> constructor to <c>Ctor(char*)</c>, and
        /// compiler-generated startup code calls this method and passes the returned array to the program's <c>Main</c>
        /// (reason: the constructor is an <c>InternalCall</c> with no body
        /// [src/zerolib/System/String.cs:L40-41], nothing in the repository calls this method
        /// [`git grep -n -e GetMainMethodArguments --and --not -e 'internal static string\[\] GetMainMethodArguments()' 5c2a614 -- src`: no match],
        /// and both are ILCompiler behaviour).</para>
        /// </remarks>
        internal static string[] GetMainMethodArguments()
        {
            int argc;
            char** argv = CommandLineToArgvW(GetCommandLineW(), &argc);

            [DllImport("kernel32"), SuppressGCTransition]
            static extern char* GetCommandLineW();

            [DllImport("shell32"), SuppressGCTransition]
            static extern char** CommandLineToArgvW(char* lpCmdLine, int* pNumArgs);

            string[] args = new string[argc - 1];
            for (int i = 1; i < argc; ++i)
            {
                args[i - 1] = new string(argv[i]);
            }

            return args;
        }
    }
}

#endif
