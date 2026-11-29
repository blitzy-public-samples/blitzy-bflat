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
    /// Resolves the native address for a <see cref="MethodFixupCell"/> and returns a non-default cached
    /// <see cref="MethodFixupCell.Target"/> directly
    /// [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L24-30]. Otherwise the slow path, with the
    /// <c>WINDOWS</c> or <c>LINUX</c> symbol, loads the module only when the module cell has no handle
    /// [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L34-49], then looks up the symbol, stores the
    /// result in the method cell and returns it, failing fast when the load or the lookup yields zero
    /// [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L52-67].
    /// </summary>
    /// <remarks>
    /// <para>The private <c>ResolvePInvoke</c> returns a non-default cached <see cref="MethodFixupCell.Target"/>
    /// without further work [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L24-30].</para>
    /// <para>Otherwise the private <c>ResolvePInvokeSlow</c> takes the module cell from
    /// <see cref="MethodFixupCell.Module"/> [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L34]. If
    /// its <see cref="ModuleFixupCell.Handle"/> is unset, it loads, with the <c>WINDOWS</c> or <c>LINUX</c> symbol, the
    /// module named by <see cref="ModuleFixupCell.ModuleName"/> and stores the handle
    /// [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L35-47]; a handle still unset after that calls
    /// <c>Environment.FailFast(null)</c> [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L48-49]. It
    /// then looks up the symbol named by <see cref="MethodFixupCell.MethodName"/> in that module, again only with the
    /// <c>WINDOWS</c> or <c>LINUX</c> symbol, stores the result in the cell's Target and returns it
    /// [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L52-62],
    /// [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L67]; a default result calls
    /// <c>Environment.FailFast(null)</c>
    /// [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L64-65].</para>
    /// <para>With the <c>WINDOWS</c> symbol, the loader and the lookup are <c>LoadLibraryA</c> and
    /// <c>GetProcAddress</c> from <c>kernel32</c>
    /// [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L37-41],
    /// [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L52-56]. With the <c>LINUX</c> symbol, they are
    /// <c>SystemNative_LoadLibrary</c> and <c>SystemNative_GetProcAddress</c> from <c>libSystem.Native</c>
    /// [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L42-46],
    /// [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L57-61]. All four are declared with
    /// <c>SuppressGCTransition</c> [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L40],
    /// [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L45],
    /// [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L55],
    /// [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L60].</para>
    /// <para>There is no UEFI branch. The load and the lookup are compiled only with the <c>WINDOWS</c> or <c>LINUX</c>
    /// symbol [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L37-47],
    /// [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L52-62], and ZeroLib's UEFI builds define
    /// <c>UEFI</c>, not <c>WINDOWS</c> or <c>LINUX</c> [src/bflat/bflat.csproj:L244], [src/bflat/bflat.csproj:L246],
    /// so on UEFI the helper writes neither cell and an unset handle stays unset. A non-default cached
    /// <see cref="MethodFixupCell.Target"/> is still returned by the fast path without reaching either guard
    /// [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L26-27]. On the slow path an unset handle fails
    /// fast at the first guard [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L35],
    /// [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L48-49]; a handle already present in the module
    /// cell passes that guard, and the method cell's Target, which the helper did not set and which was zero on entry
    /// to the slow path [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L26-29], fails fast at the
    /// second guard [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L64-65].</para>
    /// <para>The cells are read without synchronisation
    /// [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L26-27],
    /// [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L35] and, only with the <c>WINDOWS</c> or
    /// <c>LINUX</c> symbol, written without it
    /// [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L37-47],
    /// [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L52-62], so resolution is not guaranteed to
    /// happen only once.</para>
    /// <para>Only the name is passed to the loader, with no search-path argument
    /// [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L38],
    /// [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L41],
    /// [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L43],
    /// [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L46], so the loader's default library search
    /// order applies (TS-17). That order is defined outside the repository and is not verified in this run.</para>
    /// <para><c>Environment.FailFast</c> calls <c>RaiseFailFastException</c> on Windows
    /// [src/zerolib/System/Environment.Windows.cs:L30-36] and <c>SystemNative_Abort</c> on Linux
    /// [src/zerolib/System/Environment.Unix.cs:L30-36]; what these native functions do is defined outside the
    /// repository and is not verified in this run. On UEFI it prints its message, here the fallback text
    /// <c>FailFast</c> because the message is null, and then spins forever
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
        /// Fixup cell for one native module, whose handle the slow path reads and, with the <c>WINDOWS</c> or
        /// <c>LINUX</c> symbol, sets from the loader result for its module name when the handle is zero
        /// [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L34-46]. It declares the handle and the name
        /// pointer first, followed by two further fields
        /// [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L70-77].
        /// </summary>
        /// <remarks>
        /// <para>Sequential layout fixes the declared field order
        /// [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L70-77].</para>
        /// <para>ZeroLib reads <see cref="ModuleFixupCell.Handle"/> and, only with the <c>WINDOWS</c> or <c>LINUX</c>
        /// symbol, writes it and reads <see cref="ModuleFixupCell.ModuleName"/>
        /// [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L35-48]. The two later fields are never
        /// read: this file only declares them [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L75-76],
        /// and no other file under <c>src</c> names them
        /// [`git grep -n -E "CallingAssemblyType|DllImportSearchPathAndCookie" 5c2a614 -- src ':!src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs'`: no match].</para>
        /// <para>Within ZeroLib the cell is reached only through <see cref="MethodFixupCell.Module"/>
        /// [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L34].</para>
        /// <para>Assumption: the field order matches the cell that compiler-generated code emits (reason: the cell is
        /// never constructed in the repository, because this file only dereferences it
        /// [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L34-48] and no other file under <c>src</c>
        /// names the type
        /// [`git grep -n -E "ResolvePInvoke|ModuleFixupCell|MethodFixupCell" 5c2a614 -- src ':!src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs'`: no match],
        /// so its layout cannot be checked against its producer here).</para>
        /// </remarks>
        [StructLayout(LayoutKind.Sequential)]
        internal struct ModuleFixupCell
        {
            /// <summary>
            /// The module's cached loader handle; zero means this cell holds no cached handle
            /// [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L35].
            /// </summary>
            /// <remarks>
            /// When the slow path finds it zero, it attempts a load and stores the result here without locking, but
            /// only with the <c>WINDOWS</c> or <c>LINUX</c> symbol
            /// [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L37-47]; ZeroLib's UEFI builds define
            /// neither [src/bflat/bflat.csproj:L244], [src/bflat/bflat.csproj:L246], so no load is compiled there. A
            /// value still zero afterwards, from a failed load or because no load ran, fails fast
            /// [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L48-49]. A non-zero value is not
            /// reloaded [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L35] and, with the
            /// <c>WINDOWS</c> or <c>LINUX</c> symbol, is passed to the symbol lookup
            /// [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L53],
            /// [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L58].
            /// </remarks>
            public IntPtr Handle;
            /// <summary>
            /// Pointer passed unchanged as the <c>name</c> argument of the module loader
            /// [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L38],
            /// [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L41],
            /// [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L43],
            /// [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L46], a call compiled only with the
            /// <c>WINDOWS</c> or <c>LINUX</c> symbol
            /// [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L37-47]; ZeroLib only reads it, and only
            /// in that call.
            /// </summary>
            public IntPtr ModuleName;
            public IntPtr CallingAssemblyType;
            public uint DllImportSearchPathAndCookie;
        }

        /// <summary>
        /// Fixup cell for one native symbol: the private <c>ResolvePInvoke</c> returns its non-default target directly
        /// and otherwise passes the cell to the slow path
        /// [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L24-30], which, with the <c>WINDOWS</c> or
        /// <c>LINUX</c> symbol, stores in the target the result of looking up the cell's symbol name with the linked
        /// module cell's handle [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L52-58]. It declares
        /// the target, the name pointer, the module-cell link and a private <c>Flags</c> field in that order
        /// [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L79-86].
        /// </summary>
        /// <remarks>
        /// <para>Its address is the argument of the private <c>ResolvePInvoke</c>
        /// [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L24].</para>
        /// <para>Sequential layout fixes the declared field order. The private <c>Flags</c> field comes last and is
        /// never read, because the struct declares no member that reads it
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
            /// The cached native address of the symbol; zero means the cell holds no usable cached target
            /// [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L26-27].
            /// </summary>
            /// <remarks>
            /// A zero value is a cache miss that sends the private <c>ResolvePInvoke</c> to the slow path
            /// [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L26-29]. Only with the <c>WINDOWS</c> or
            /// <c>LINUX</c> symbol does the slow path write here, without locking and even when the lookup result is
            /// zero [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L52-62], and it then fails fast on
            /// zero [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L64-65], so zero does not tell an
            /// unresolved cell from one whose lookup failed. A non-zero value is returned directly, without the slow
            /// path [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L26-27].
            /// </remarks>
            public IntPtr Target;
            /// <summary>
            /// Pointer passed unchanged, with the module handle, as the <c>name</c> argument of the symbol lookup
            /// [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L53],
            /// [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L56],
            /// [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L58],
            /// [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L61], a call compiled only with the
            /// <c>WINDOWS</c> or <c>LINUX</c> symbol
            /// [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L52-62]; ZeroLib only reads it, and only
            /// in that call.
            /// </summary>
            public IntPtr MethodName;
            /// <summary>
            /// Pointer to the <see cref="ModuleFixupCell"/> of the module in which, with the <c>WINDOWS</c> or
            /// <c>LINUX</c> symbol, the symbol is looked up
            /// [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L34],
            /// [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L53],
            /// [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L58].
            /// </summary>
            /// <remarks>
            /// The slow path follows this pointer [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L34]
            /// and reuses the module cell's handle only if it is already non-default
            /// [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L35]. A cached-target hit in the private
            /// <c>ResolvePInvoke</c> does not read this field
            /// [src/zerolib/Internal/Runtime/CompilerHelpers/InteropHelpers.cs:L26-27].
            /// </remarks>
            public ModuleFixupCell* Module;
            private int Flags;
        }
    }
}
