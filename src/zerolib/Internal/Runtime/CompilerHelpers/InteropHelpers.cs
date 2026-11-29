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

using System;
using System.Runtime.InteropServices;

namespace Internal.Runtime.CompilerHelpers
{
    /// <summary>
    /// Resolves the native address of the symbol that a <see cref="MethodFixupCell"/> names, caches it in the cell,
    /// and fails fast when it cannot [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L24-68].
    /// </summary>
    /// <remarks>
    /// <para>The private <c>ResolvePInvoke</c> returns a non-default cached <see cref="MethodFixupCell.Target"/>
    /// directly [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L24-30]. Otherwise the private
    /// <c>ResolvePInvokeSlow</c> follows <see cref="MethodFixupCell.Module"/> to the module cell
    /// [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L34], loads the module named by
    /// <see cref="ModuleFixupCell.ModuleName"/> and stores its handle only when <see cref="ModuleFixupCell.Handle"/>
    /// is unset [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L35-47], then looks up the symbol
    /// named by <see cref="MethodFixupCell.MethodName"/> with that handle, stores the result in the target and
    /// returns it [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L52-62],
    /// [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L67]. A handle or a target that is still zero
    /// at its check calls <c>Environment.FailFast(null)</c>
    /// [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L48-49],
    /// [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L64-65].</para>
    /// <para>With the <c>WINDOWS</c> symbol the load and the lookup are <c>LoadLibraryA</c> and
    /// <c>GetProcAddress</c> from <c>kernel32</c>
    /// [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L37-41],
    /// [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L52-56], and with the <c>LINUX</c> symbol
    /// <c>SystemNative_LoadLibrary</c> and <c>SystemNative_GetProcAddress</c> from <c>libSystem.Native</c>
    /// [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L42-46],
    /// [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L57-61], all four imported with
    /// <c>SuppressGCTransition</c>.</para>
    /// <para>There is no UEFI branch: the load and the lookup are compiled only with the <c>WINDOWS</c> or
    /// <c>LINUX</c> symbol [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L37-47],
    /// [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L52-62], and ZeroLib's UEFI builds define
    /// <c>UEFI</c> instead [src/bflat/bflat.csproj:L244], [src/bflat/bflat.csproj:L246]. On UEFI a cached target is
    /// still returned [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L26-27], but the slow path
    /// writes neither cell and fails fast: at the handle check when the handle is unset
    /// [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L35],
    /// [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L48-49], and otherwise at the target check,
    /// because the target was zero on entry to the slow path
    /// [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L26-29],
    /// [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L64-65].</para>
    /// <para>The cells are read [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L26-27],
    /// [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L35] and written
    /// [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L37-47],
    /// [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L52-62] without synchronisation, so resolution
    /// is not guaranteed to happen only once.</para>
    /// <para>Only the module name is passed to the loader, with no search-path argument
    /// [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L38],
    /// [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L41],
    /// [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L43],
    /// [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L46] (TS-17). Assumption: the Windows or Linux
    /// loader therefore applies its default library search order to decide which module is loaded (reason: library
    /// search is behaviour of the platform loader, which the repository does not establish).</para>
    /// <para><c>Environment.FailFast</c> calls the Win32 <c>RaiseFailFastException</c> from <c>kernel32</c> on
    /// Windows [src/zerolib/System/Environment.Windows.cs:L30-36] and <c>SystemNative_Abort</c> from
    /// <c>libSystem.Native</c> on Linux [src/zerolib/System/Environment.Unix.cs:L30-36]; those native
    /// implementations, not ZeroLib, define what the call does. On UEFI it prints its message, here the fallback
    /// text <c>FailFast</c> because the message is null, and then spins forever
    /// [src/zerolib/System/Environment.Efi.cs:L26-33].</para>
    /// <para>Assumption: compiler-generated code emits the fixup cells and calls <c>ResolvePInvoke</c> for P/Invokes
    /// that bflat's policy does not bind directly [src/bflat/BuildCommand.cs:L488-508] (reason: no caller, cell
    /// initialiser or other reference exists in the repository
    /// [`git grep -n -E "ResolvePInvoke|ModuleFixupCell|MethodFixupCell" 5c2a614 -- src ':!src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs'`: no match]).</para>
    /// </remarks>
    internal unsafe static class InteropHelpers
    {
        private static IntPtr ResolvePInvoke(MethodFixupCell* pCell)
        {
            if (pCell->Target != default)
                return pCell->Target;

            return ResolvePInvokeSlow(pCell);
        }

        private static IntPtr ResolvePInvokeSlow(MethodFixupCell* pCell)
        {
            ModuleFixupCell* pModuleCell = pCell->Module;
            if (pModuleCell->Handle == default)
            {
#if WINDOWS
                pModuleCell->Handle = LoadLibraryA(pModuleCell->ModuleName);

                [DllImport("kernel32"), SuppressGCTransition]
                extern static IntPtr LoadLibraryA(IntPtr name);
#elif LINUX
                pModuleCell->Handle = SystemNative_LoadLibrary(pModuleCell->ModuleName);

                [DllImport("libSystem.Native"), SuppressGCTransition]
                extern static IntPtr SystemNative_LoadLibrary(IntPtr name);
#endif
                if (pModuleCell->Handle == default)
                    Environment.FailFast(null);
            }

#if WINDOWS
            pCell->Target = GetProcAddress(pModuleCell->Handle, pCell->MethodName);

            [DllImport("kernel32"), SuppressGCTransition]
            extern static IntPtr GetProcAddress(IntPtr hModule, IntPtr name);
#elif LINUX
            pCell->Target = SystemNative_GetProcAddress(pModuleCell->Handle, pCell->MethodName);

            [DllImport("libSystem.Native"), SuppressGCTransition]
            extern static IntPtr SystemNative_GetProcAddress(IntPtr hModule, IntPtr name);
#endif

            if (pCell->Target == default)
                Environment.FailFast(null);

            return pCell->Target;
        }

        /// <summary>
        /// Caches the loader handle of one native module and holds the name pointer that the loader receives for it
        /// [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L35-47].
        /// </summary>
        /// <remarks>
        /// <para>Sequential layout keeps the declared field order
        /// [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L70-77]. The two fields after
        /// <see cref="ModuleFixupCell.ModuleName"/> are never read, because this file only declares them
        /// [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L75-76] and no other file under <c>src</c>
        /// names them
        /// [`git grep -n -E "CallingAssemblyType|DllImportSearchPathAndCookie" 5c2a614 -- src ':!src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs'`: no match].
        /// See <see cref="InteropHelpers"/> for when the handle is loaded.</para>
        /// <para>Assumption: the field order matches the cell that compiler-generated code emits (reason: the cell is
        /// never constructed in the repository, because this file only reaches it through
        /// <see cref="MethodFixupCell.Module"/> and dereferences it
        /// [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L34-48] and no other file under <c>src</c>
        /// names the type
        /// [`git grep -n -E "ResolvePInvoke|ModuleFixupCell|MethodFixupCell" 5c2a614 -- src ':!src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs'`: no match],
        /// so its layout cannot be checked against its producer here).</para>
        /// </remarks>
        [StructLayout(LayoutKind.Sequential)]
        internal struct ModuleFixupCell
        {
            /// <summary>
            /// Caches the loader handle of the module; zero means that no handle is cached
            /// [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L35-47].
            /// </summary>
            /// <remarks>
            /// See <see cref="InteropHelpers"/> for when the handle is loaded and reused and for the synchronisation
            /// limit on the cells.
            /// </remarks>
            public IntPtr Handle;
            /// <summary>
            /// Holds the pointer that the slow path passes unchanged as the <c>name</c> argument of the module loader,
            /// the only place ZeroLib reads it [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L38],
            /// [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L41],
            /// [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L43],
            /// [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L46].
            /// </summary>
            public IntPtr ModuleName;
            public IntPtr CallingAssemblyType;
            public uint DllImportSearchPathAndCookie;
        }

        /// <summary>
        /// Caches the native address of one symbol
        /// [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L26-27] and holds the symbol's name pointer
        /// and the link to its module cell [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L82-84].
        /// </summary>
        /// <remarks>
        /// <para>Its address is the argument of the private <c>ResolvePInvoke</c>
        /// [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L24]; see
        /// <see cref="InteropHelpers"/>.</para>
        /// <para>Sequential layout keeps the declared field order, which ends with the private <c>Flags</c> field that
        /// is never read, because the struct declares no member that reads it
        /// [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L79-86].</para>
        /// <para>Assumption: the field order matches the cell that compiler-generated code emits (reason: the cell is
        /// never constructed in the repository, because this file only receives and dereferences pointers to it
        /// [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L24-67] and no other file under <c>src</c>
        /// names the type
        /// [`git grep -n -E "ResolvePInvoke|ModuleFixupCell|MethodFixupCell" 5c2a614 -- src ':!src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs'`: no match],
        /// so its layout cannot be checked against its producer here).</para>
        /// </remarks>
        [StructLayout(LayoutKind.Sequential)]
        internal struct MethodFixupCell
        {
            /// <summary>
            /// Caches the resolved native address of the symbol; zero means that no usable address is cached
            /// [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L26-29].
            /// </summary>
            /// <remarks>
            /// Zero does not distinguish an unresolved cell from one whose lookup failed, because the slow path stores
            /// the lookup result in this field before its zero check
            /// [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L52-62],
            /// [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L64-65]. See
            /// <see cref="InteropHelpers"/> for when the address is resolved and for the synchronisation limit on the
            /// cells.
            /// </remarks>
            public IntPtr Target;
            /// <summary>
            /// Holds the pointer that the slow path passes unchanged, with the module handle, as the <c>name</c>
            /// argument of the symbol lookup, the only place ZeroLib reads it
            /// [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L53],
            /// [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L56],
            /// [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L58],
            /// [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L61].
            /// </summary>
            public IntPtr MethodName;
            /// <summary>
            /// Points to the <see cref="ModuleFixupCell"/> of the module in which the symbol is looked up
            /// [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L34],
            /// [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L53],
            /// [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L58].
            /// </summary>
            /// <remarks>
            /// Only the slow path of <see cref="InteropHelpers"/> follows this pointer
            /// [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L26-29],
            /// [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L34].
            /// </remarks>
            public ModuleFixupCell* Module;
            private int Flags;
        }
    }
}
