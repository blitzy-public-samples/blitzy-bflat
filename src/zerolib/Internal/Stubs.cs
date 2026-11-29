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
using System.Runtime;
using System.Runtime.InteropServices;
using System.Runtime.CompilerServices;

namespace System.Runtime
{
    /// <summary>
    /// Marks a static method for export under the native symbol name passed to its only constructor
    /// [src/zerolib/Internal/Stubs.cs:L24-27], as on <c>RhpNewFast</c> [src/zerolib/Internal/Stubs.cs:L78-79] and
    /// <c>EfiMain</c> [src/zerolib/Internal/Startup.Efi.cs:L32-33].
    /// </summary>
    /// <remarks>
    /// <para>The constructor stores nothing [src/zerolib/Internal/Stubs.cs:L24-27], so the symbol name exists only as
    /// the attribute's constructor argument.</para>
    /// <para>In the repository it marks the runtime helpers of <c>StartupCodeHelpers</c>
    /// [src/zerolib/Internal/Stubs.cs:L64-135] and the UEFI entry point <c>EfiMain</c>
    /// [src/zerolib/Internal/Startup.Efi.cs:L32-33], whose name bflat passes to the linker as <c>/entry:EfiMain</c> for
    /// UEFI targets [src/bflat/BuildCommand.cs:L839-842].</para>
    /// <para>How ILCompiler consumes the attribute is defined outside the repository and is not verified in this
    /// run.</para>
    /// </remarks>
    internal sealed class RuntimeExportAttribute : Attribute
    {
        /// <summary>
        /// Takes the native symbol name under which the marked method is to be exported; its empty body stores nothing
        /// [src/zerolib/Internal/Stubs.cs:L26].
        /// </summary>
        /// <param name="entry">The native symbol name to export, for example <c>RhpNewFast</c>
        /// [src/zerolib/Internal/Stubs.cs:L78]; the constructor does not store it
        /// [src/zerolib/Internal/Stubs.cs:L26].</param>
        public RuntimeExportAttribute(string entry) { }
    }

    /// <summary>
    /// Declares an <c>extern</c> method as an import of the native symbol named by the <c>entry</c> argument
    /// [src/zerolib/Internal/Stubs.cs:L29-33], as on <c>ManagedMain</c> [src/zerolib/Internal/Startup.Efi.cs:L28-30]
    /// and <c>NewString</c> [src/zerolib/System/String.cs:L76-78].
    /// </summary>
    /// <remarks>
    /// <para>Neither constructor stores its arguments [src/zerolib/Internal/Stubs.cs:L29-33].</para>
    /// <para>Every repository use passes <c>"*"</c> as the library argument together with an entry name
    /// [`git grep -n -e 'RuntimeImport(' --and --not -e 'RuntimeImport("\*", "' 5c2a614 -- src`: no match]: the managed
    /// entry <c>__managed__Main</c> on UEFI [src/zerolib/Internal/Startup.Efi.cs:L28-30], the eight division and
    /// modulus helpers [src/zerolib/System/Math.cs:L212-242] and <c>RhpNewArray</c>
    /// [src/zerolib/System/String.cs:L76-78], which this file also marks for export
    /// [src/zerolib/Internal/Stubs.cs:L86-87]. What <c>"*"</c> means to ILCompiler is defined outside the repository
    /// and is not verified in this run.</para>
    /// <para>The single-argument constructor is used nowhere in the repository
    /// [`git grep -n -E 'RuntimeImport\("[^"]*"\)' 5c2a614 -- src`: no match], so its contract is not established and
    /// it carries no documentation comment.</para>
    /// </remarks>
    internal sealed class RuntimeImportAttribute : Attribute
    {
        public RuntimeImportAttribute(string lib) { }
        /// <summary>
        /// Takes the library argument and the native symbol name of the imported method; its empty body stores neither
        /// [src/zerolib/Internal/Stubs.cs:L32].
        /// </summary>
        /// <param name="lib">The library argument; every repository use passes <c>"*"</c>
        /// [`git grep -n -e 'RuntimeImport(' --and --not -e 'RuntimeImport("\*", "' 5c2a614 -- src`: no match], whose
        /// meaning to ILCompiler is defined outside the repository. The constructor does not store it
        /// [src/zerolib/Internal/Stubs.cs:L32].</param>
        /// <param name="entry">The native symbol name to import, for example <c>RhpNewArray</c>
        /// [src/zerolib/System/String.cs:L77]; the constructor does not store it
        /// [src/zerolib/Internal/Stubs.cs:L32].</param>
        public RuntimeImportAttribute(string lib, string entry) { }
    }

    /// <summary>
    /// The leading type-header fields that ZeroLib reads; <c>m_pMethodTable</c>, the only instance field that
    /// <c>System.Object</c> declares, points to one [src/zerolib/System/Object.cs:L21-27],
    /// [src/zerolib/System/Object.Efi.cs:L23-29].
    /// </summary>
    /// <remarks>
    /// <para>ZeroLib reads only the three internal fields: the sizes when it allocates
    /// [src/zerolib/Internal/Stubs.cs:L81], [src/zerolib/Internal/Stubs.cs:L92] and the element type when it stores
    /// into an array [src/zerolib/Internal/Stubs.cs:L108]. The private fields are never read, because the struct
    /// declares no member that reads them [src/zerolib/Internal/Stubs.cs:L35-44].</para>
    /// <para>The private fields still hold positions in the declared field order: <c>_usFlags</c> sits between
    /// <c>_usComponentSize</c> and <c>_uBaseSize</c>, so <c>_uBaseSize</c> follows it
    /// [src/zerolib/Internal/Stubs.cs:L37-39], and <c>_usNumVtableSlots</c>, <c>_usNumInterfaces</c> and
    /// <c>_uHashCode</c> follow <c>_relatedType</c>, so they precede no field that ZeroLib reads
    /// [src/zerolib/Internal/Stubs.cs:L40-44]. Their byte offsets and their meaning in the compiler's type header are
    /// defined outside the repository and are not verified in this run.</para>
    /// <para>Assumption: the declared field order, including these positions, matches the type header that the
    /// compiler emits (reason: the header is produced by ILCompiler outside the repository, and the object layout that
    /// points to it is described only as "a contract with the compiler" [src/zerolib/System/Object.cs:L24]).</para>
    /// </remarks>
    internal unsafe struct MethodTable
    {
        /// <summary>
        /// The size of one component of a variable-length object of this type, which <c>RhpNewArray</c> uses to size
        /// the allocation [src/zerolib/Internal/Stubs.cs:L92].
        /// </summary>
        /// <remarks>
        /// <para>Unit: bytes per component. In <c>RhpNewArray</c>, <c>numElements</c> times this field and
        /// <see cref="_uBaseSize"/> are terms of a size expression that is converted to <c>uint</c> before it is passed
        /// to <c>AllocObject</c> [src/zerolib/Internal/Stubs.cs:L92]. Under the C# numeric-promotion rules in the
        /// default unchecked context that the <c>StartupCodeHelpers</c> remarks describe (external, [8]), the requested
        /// size is therefore the intended size reduced modulo 2^32 (TS-15) [src/zerolib/Internal/Stubs.cs:L92].</para>
        /// <para><c>FastNewString</c> passes the string type's method table and a character count to an import named
        /// <c>RhpNewArray</c> [src/zerolib/System/String.cs:L72-78]; how that import binds is defined outside the
        /// repository and is not verified in this run.</para>
        /// </remarks>
        internal ushort _usComponentSize;
        private ushort _usFlags;
        /// <summary>
        /// The base size of an object of this type, from which <c>RhpNewFast</c> and <c>RhpNewArray</c> size their
        /// allocations [src/zerolib/Internal/Stubs.cs:L81], [src/zerolib/Internal/Stubs.cs:L92].
        /// </summary>
        /// <remarks>
        /// Unit: bytes. It is the whole allocation in <c>RhpNewFast</c> [src/zerolib/Internal/Stubs.cs:L81]. In
        /// <c>RhpNewArray</c> it is the fixed term of a size expression, to which <c>numElements</c> times
        /// <see cref="_usComponentSize"/> is added, and the sum is converted to <c>uint</c> before it is passed to
        /// <c>AllocObject</c> [src/zerolib/Internal/Stubs.cs:L92], so, under the C# numeric-promotion rules (external,
        /// [8]), the requested size is the intended size reduced modulo 2^32 (TS-15).
        /// </remarks>
        internal uint _uBaseSize;
        /// <summary>
        /// The element type of an array type, which <c>StelemRef</c> compares with the stored object's type
        /// [src/zerolib/Internal/Stubs.cs:L108], [src/zerolib/Internal/Stubs.cs:L113].
        /// </summary>
        /// <remarks>
        /// ZeroLib reads it only there
        /// [`git grep -n _relatedType 5c2a614 -- src ':!src/zerolib/Internal/Stubs.cs'`: no match]. Any other meaning
        /// it has in the compiler's type header is defined outside the repository and is not verified in this run.
        /// </remarks>
        internal MethodTable* _relatedType;
        private ushort _usNumVtableSlots;
        private ushort _usNumInterfaces;
        private uint _uHashCode;
    }
}

namespace Internal.Runtime.CompilerHelpers
{
    /// <summary>
    /// Failure helpers for index, divide-by-zero and platform-not-supported errors; each private helper calls
    /// <c>Environment.FailFast(null)</c> instead of throwing [src/zerolib/Internal/Stubs.cs:L49-54].
    /// </summary>
    /// <remarks>
    /// <para>ZeroLib declares no exception class
    /// [`git grep -n -E "class [A-Za-z]*Exception" 5c2a614 -- src/zerolib`: no match], which is why these helpers fail
    /// fast.</para>
    /// <para>Assumption: compiler-generated code binds these helpers by name (reason: nothing in the repository calls
    /// them
    /// [`git grep -n -E "ThrowIndexOutOfRangeException|ThrowDivideByZeroException|ThrowPlatformNotSupportedException" 5c2a614 -- src ':!src/zerolib/Internal/Stubs.cs'`: no match];
    /// the binding is ILCompiler behaviour).</para>
    /// </remarks>
    partial class ThrowHelpers
    {
        static void ThrowIndexOutOfRangeException() => Environment.FailFast(null);
        static void ThrowDivideByZeroException() => Environment.FailFast(null);
        static void ThrowPlatformNotSupportedException() => Environment.FailFast(null);
    }

    // A class that the compiler looks for that has helpers to initialize the
    // process. The compiler can gracefully handle the helpers not being present,
    // but the class itself being absent is unhandled. Let's add an empty class.
    /// <summary>
    /// The class that the compiler looks for, holding the process-start helpers and the runtime helpers that
    /// compiler-generated code needs [src/zerolib/Internal/Stubs.cs:L56-63].
    /// </summary>
    /// <remarks>
    /// <para>Parts: this file is always compiled, because no platform guard encloses its types
    /// [src/zerolib/Internal/Stubs.cs]. <c>Startup.Efi.cs</c>, <c>Startup.Unix.cs</c> and <c>Startup.Windows.cs</c>
    /// each add a platform part, guarded independently by its own symbol: <c>UEFI</c>
    /// [src/zerolib/Internal/Startup.Efi.cs:L17], <c>LINUX</c> [src/zerolib/Internal/Startup.Unix.cs:L17] and
    /// <c>WINDOWS</c> [src/zerolib/Internal/Startup.Windows.cs:L17]. Each ZeroLib build in the <c>BuildLayouts</c>
    /// target [src/bflat/bflat.csproj:L185] defines exactly one of these symbols [src/bflat/bflat.csproj:L234-249].
    /// Other <c>build-il</c> invocations are not held to one symbol: <c>build-il</c> passes the caller's <c>-d</c>
    /// symbols through and adds only <c>BFLAT</c> [src/bflat/ILBuildCommand.cs:L66], [src/bflat/ILBuildCommand.cs:L80],
    /// [src/bflat/ILBuildCommand.cs:L184-187], [src/bflat/ILBuildCommand.cs:L202-205], so which platform parts compile
    /// follows the symbols the caller defines.</para>
    /// <para>Transition and poll hooks: the private exports <c>RhpReversePInvoke</c>, <c>RhpReversePInvokeReturn</c>,
    /// <c>RhpPInvoke</c>, <c>RhpPInvokeReturn</c> and <c>RhpGcPoll</c> do nothing, because there is no GC; the private
    /// export <c>RhpFallbackFailFast</c> calls <c>Environment.FailFast(null)</c>
    /// [src/zerolib/Internal/Stubs.cs:L61-76].</para>
    /// <para>Object allocation: the private export <c>RhpNewFast</c> allocates <see cref="MethodTable._uBaseSize"/>
    /// bytes through <c>AllocObject</c>, stores the <see cref="MethodTable"/> pointer in the first pointer-sized word
    /// and returns the block [src/zerolib/Internal/Stubs.cs:L78-84].</para>
    /// <para>Array allocation: the private export <c>RhpNewArray</c> is the allocation helper that takes a count, and a
    /// negative <c>numElements</c> calls <c>Environment.FailFast(null)</c> [src/zerolib/Internal/Stubs.cs:L89-90]. It
    /// then allocates <c>(uint)(_uBaseSize + numElements * _usComponentSize)</c> bytes and stores the
    /// <see cref="MethodTable"/> pointer in the first pointer-sized word and the original count as an <c>int</c> at the
    /// next pointer-sized offset [src/zerolib/Internal/Stubs.cs:L92-95]. bflat's <c>build-il</c>, which builds ZeroLib
    /// [src/bflat/bflat.csproj:L234-249], sets no overflow-checking option
    /// [`git grep -n -i checkoverflow 5c2a614 -- src/bflat/ILBuildCommand.cs`: no match], so the arithmetic runs in the
    /// default unchecked context, where the C# numeric-promotion rules apply (external, [8]): the product is computed
    /// as <c>int</c> and can wrap, the <c>uint</c> plus <c>int</c> sum is computed as <c>long</c>, and the cast keeps
    /// the low 32 bits. The allocated size is therefore the intended size, <c>_uBaseSize</c> plus <c>numElements</c>
    /// times <c>_usComponentSize</c>, reduced modulo 2^32: exact when the intended size fits in 32 bits and smaller
    /// otherwise, while the header keeps the original count, so later element writes can run past the block
    /// (TS-15).</para>
    /// <para>Memory source: the private <c>AllocObject</c> calls <c>LocalAlloc</c> from <c>kernel32</c> with flag
    /// <c>0x40</c> on Windows, which requests zero-initialised memory according to the Win32 documentation (external,
    /// [11]); <c>SystemNative_Malloc</c> from <c>libSystem.Native</c> on Linux; and, on UEFI, <c>AllocatePool</c>
    /// reached through <c>EfiSystemTable-&gt;BootServices</c> [src/zerolib/System/Object.Efi.cs:L27] with pool type 2,
    /// which the code comments as LoaderData, treating a non-zero status as failure. With none of <c>WINDOWS</c>,
    /// <c>LINUX</c> and <c>UEFI</c> defined, the build stops at <c>#error Nope</c>, and a null result calls
    /// <c>Environment.FailFast(null)</c> [src/zerolib/Internal/Stubs.cs:L137-159]. Only the Windows call requests
    /// zeroing, so there is no zero-initialisation guarantee on Linux and UEFI (TS-16); that does not show that the
    /// memory is non-zero. Nothing is ever freed: "We don't have a GC. This is all memory leaks."
    /// [src/zerolib/README.md:L6].</para>
    /// <para>UEFI entry: on UEFI the private export <c>EfiMain</c>, declared <c>long</c>, stores the system table with
    /// <c>SetEfiSystemTable</c>, calls the imported <c>__managed__Main</c> with 0 and null, and then spins forever, so
    /// it never returns [src/zerolib/Internal/Startup.Efi.cs:L28-39], [src/zerolib/System/Object.Efi.cs:L28].</para>
    /// </remarks>
    unsafe partial class StartupCodeHelpers
    {
        // A couple symbols the generated code will need we park them in this class
        // for no particular reason. These aid in transitioning to/from managed code.
        // Since we don't have a GC, the transition is a no-op.
        [RuntimeExport("RhpReversePInvoke")]
        static void RhpReversePInvoke(IntPtr frame) { }
        [RuntimeExport("RhpReversePInvokeReturn")]
        static void RhpReversePInvokeReturn(IntPtr frame) { }
        [RuntimeExport("RhpPInvoke")]
        static void RhpPInvoke(IntPtr frame) { }
        [RuntimeExport("RhpPInvokeReturn")]
        static void RhpPInvokeReturn(IntPtr frame) { }
        [RuntimeExport("RhpGcPoll")]
        static void RhpGcPoll() { }

        [RuntimeExport("RhpFallbackFailFast")]
        static void RhpFallbackFailFast() { Environment.FailFast(null); }

        [RuntimeExport("RhpNewFast")]
        static unsafe void* RhpNewFast(MethodTable* pMT)
        {
            MethodTable** result = AllocObject(pMT->_uBaseSize);
            *result = pMT;
            return result;
        }

        [RuntimeExport("RhpNewArray")]
        static unsafe void* RhpNewArray(MethodTable* pMT, int numElements)
        {
            if (numElements < 0)
                Environment.FailFast(null);

            MethodTable** result = AllocObject((uint)(pMT->_uBaseSize + numElements * pMT->_usComponentSize));
            *result = pMT;
            *(int*)(result + 1) = numElements;
            return result;
        }

        /// <summary>
        /// View of one object-array element; <c>StelemRef</c> reinterprets the array as an <c>ArrayElement</c> array to
        /// reach the element by reference [src/zerolib/Internal/Stubs.cs:L98-106].
        /// </summary>
        internal struct ArrayElement
        {
            /// <summary>
            /// The element's object reference, which <c>StelemRef</c> overwrites with the stored object or null
            /// [src/zerolib/Internal/Stubs.cs:L106], [src/zerolib/Internal/Stubs.cs:L117],
            /// [src/zerolib/Internal/Stubs.cs:L121].
            /// </summary>
            public object Value;
        }

        /// <summary>
        /// Stores an object reference into an element of an object array [src/zerolib/Internal/Stubs.cs:L116-122];
        /// marked for export as <c>RhpStelemRef</c> [src/zerolib/Internal/Stubs.cs:L103].
        /// </summary>
        /// <param name="array">The object array that receives the reference.</param>
        /// <param name="index">The index of the element to write.</param>
        /// <param name="obj">The object to store, or null.</param>
        /// <remarks>
        /// <para>Precondition: <paramref name="array"/> is a valid object array and <paramref name="index"/> is in
        /// range, because the element is addressed before any other check [src/zerolib/Internal/Stubs.cs:L106].</para>
        /// <para>A null <paramref name="obj"/> is stored without a type check [src/zerolib/Internal/Stubs.cs:L110-111],
        /// [src/zerolib/Internal/Stubs.cs:L120-122]. A non-null <paramref name="obj"/> is stored only when its
        /// <see cref="MethodTable"/> is exactly the array's element type [src/zerolib/Internal/Stubs.cs:L108],
        /// [src/zerolib/Internal/Stubs.cs:L113], [src/zerolib/Internal/Stubs.cs:L116-118]; any other type calls
        /// <c>Environment.FailFast(null)</c>, so array covariance is not supported
        /// [src/zerolib/Internal/Stubs.cs:L113-114].</para>
        /// </remarks>
        [RuntimeExport("RhpStelemRef")]
        public static unsafe void StelemRef(Array array, nint index, object obj)
        {
            ref object element = ref Unsafe.As<ArrayElement[]>(array)[index].Value;

            MethodTable* elementType = array.m_pMethodTable->_relatedType;

            if (obj == null)
                goto assigningNull;

            if (elementType != obj.m_pMethodTable)
                Environment.FailFast(null); /* covariance */

doWrite:
            element = obj;
            return;

assigningNull:
            element = null;
            return;
        }

        /// <summary>
        /// Stores a pointer at a location as a plain write [src/zerolib/Internal/Stubs.cs:L128]; marked for export as
        /// <c>RhpCheckedAssignRef</c> [src/zerolib/Internal/Stubs.cs:L125].
        /// </summary>
        /// <param name="dst">The valid, writable pointer-sized slot that receives <paramref name="r"/>
        /// [src/zerolib/Internal/Stubs.cs:L128].</param>
        /// <param name="r">The pointer stored at <paramref name="dst"/>.</param>
        /// <remarks>
        /// <para>Precondition: <paramref name="dst"/> points to a valid, writable pointer-sized slot, because the body
        /// writes through it with no check first [src/zerolib/Internal/Stubs.cs:L126-129].</para>
        /// <para>The store has no write barrier and checks neither argument [src/zerolib/Internal/Stubs.cs:L126-129];
        /// ZeroLib has no GC [src/zerolib/README.md:L6], so no barrier is needed. It behaves exactly like
        /// <see cref="RhpAssignRef"/> [src/zerolib/Internal/Stubs.cs:L132-135].</para>
        /// </remarks>
        [RuntimeExport("RhpCheckedAssignRef")]
        public static unsafe void RhpCheckedAssignRef(void** dst, void* r)
        {
            *dst = r;
        }

        /// <summary>
        /// Stores a pointer at a location as a plain write [src/zerolib/Internal/Stubs.cs:L134]; marked for export as
        /// <c>RhpAssignRef</c> [src/zerolib/Internal/Stubs.cs:L131].
        /// </summary>
        /// <param name="dst">The valid, writable pointer-sized slot that receives <paramref name="r"/>
        /// [src/zerolib/Internal/Stubs.cs:L134].</param>
        /// <param name="r">The pointer stored at <paramref name="dst"/>.</param>
        /// <remarks>
        /// <para>Precondition: <paramref name="dst"/> points to a valid, writable pointer-sized slot, because the body
        /// writes through it with no check first [src/zerolib/Internal/Stubs.cs:L132-135].</para>
        /// <para>The store has no write barrier and checks neither argument [src/zerolib/Internal/Stubs.cs:L132-135];
        /// ZeroLib has no GC [src/zerolib/README.md:L6], so no barrier is needed. It behaves exactly like
        /// <see cref="RhpCheckedAssignRef"/> [src/zerolib/Internal/Stubs.cs:L126-129].</para>
        /// </remarks>
        [RuntimeExport("RhpAssignRef")]
        public static unsafe void RhpAssignRef(void** dst, void* r)
        {
            *dst = r;
        }

        static unsafe MethodTable** AllocObject(uint size)
        {
#if WINDOWS
            [DllImport("kernel32"), SuppressGCTransition]
            static extern MethodTable** LocalAlloc(uint flags, uint size);
            MethodTable** result = LocalAlloc(0x40, size);
#elif LINUX
            [DllImport("libSystem.Native"), SuppressGCTransition]
            static extern MethodTable** SystemNative_Malloc(nuint size);
            MethodTable** result = SystemNative_Malloc(size);
#elif UEFI
            MethodTable** result;
            if (EfiSystemTable->BootServices->AllocatePool(2 /* LoaderData*/, (nint)size, (void**)&result) != 0)
                result = null;
#else
#error Nope
#endif

            if (result == null)
                Environment.FailFast(null);

            return result;
        }
    }
}
