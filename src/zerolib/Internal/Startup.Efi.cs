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

#if UEFI

using System;
using System.Runtime;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Internal.Runtime.CompilerHelpers
{
    unsafe partial class StartupCodeHelpers
    {
        [RuntimeImport("*", "__managed__Main")]
        [MethodImpl(MethodImplOptions.InternalCall)]
        static extern int ManagedMain(int argc, char** argv);

        [RuntimeExport("EfiMain")]
        static long EfiMain(IntPtr imageHandle, EFI_SYSTEM_TABLE* systemTable)
        {
            SetEfiSystemTable(systemTable);
            ManagedMain(0, null);

            while (true) ;
        }

        /// <summary>
        /// Receives the command-line arguments that startup code passes and ignores both, because UEFI passes no
        /// arguments to the program [src/zerolib/Internal/Startup.Efi.cs:L41-44].
        /// </summary>
        /// <param name="argc">Ignored and not meaningful on UEFI: the source comment says that both values "are garbage
        /// because EfiMain didn't pass any" [src/zerolib/Internal/Startup.Efi.cs:L43], and <c>EfiMain</c> calls the
        /// managed entry with 0 and null [src/zerolib/Internal/Startup.Efi.cs:L36].</param>
        /// <param name="argv">Ignored and not meaningful on UEFI, for the same reason as <paramref name="argc"/>
        /// [src/zerolib/Internal/Startup.Efi.cs:L36], [src/zerolib/Internal/Startup.Efi.cs:L43].</param>
        /// <remarks>
        /// Assumption: called by compiler-generated startup code (reason: no caller exists in the repository
        /// [`git grep -n InitializeCommandLineArgs 5c2a614 -- src`: declarations only]).
        /// </remarks>
        internal static unsafe void InitializeCommandLineArgsW(int argc, char** argv)
        {
            // argc and argv are garbage because EfiMain didn't pass any
        }

        /// <summary>
        /// Returns the arguments for the program's <c>Main</c> method, which on UEFI are always none.
        /// </summary>
        /// <returns>A new empty array on every call, because UEFI passes no arguments
        /// [src/zerolib/Internal/Startup.Efi.cs:L46-49].</returns>
        /// <remarks>
        /// <para>Assumption: called by compiler-generated startup code (reason: no caller exists in the repository
        /// [`git grep -n GetMainMethodArguments 5c2a614 -- src`: declarations only]).</para>
        /// <para>Each call allocates a new array [src/zerolib/Internal/Startup.Efi.cs:L48], and ZeroLib never frees
        /// memory [src/zerolib/README.md:L6].</para>
        /// </remarks>
        internal static string[] GetMainMethodArguments()
        {
            return new string[0];
        }
    }

    /// <summary>
    /// Opaque pointer-sized value that holds one private <c>IntPtr</c> [src/zerolib/Internal/Startup.Efi.cs:L53-56];
    /// three of them occupy positions in <see cref="EFI_SYSTEM_TABLE"/> [src/zerolib/Internal/Startup.Efi.cs:L101],
    /// [src/zerolib/Internal/Startup.Efi.cs:L103], [src/zerolib/Internal/Startup.Efi.cs:L105].
    /// </summary>
    /// <remarks>
    /// <para>ZeroLib never reads the value: <c>_handle</c> is private, and the struct declares no other member
    /// [src/zerolib/Internal/Startup.Efi.cs:L53-56].</para>
    /// <para>Sequential layout fixes a local declaration order of the fields
    /// [src/zerolib/Internal/Startup.Efi.cs:L52-56]; it is not verified against a foreign ABI. The correspondence to
    /// the UEFI type of the same name is external (UEFI Specification, [10]) and is not verified in this run.</para>
    /// </remarks>
    [StructLayout(LayoutKind.Sequential)]
    struct EFI_HANDLE
    {
        private IntPtr _handle;
    }

    /// <summary>
    /// Function table through which ZeroLib writes text, sets the console colour and moves the cursor
    /// [src/zerolib/System/Console.Efi.cs:L28], [src/zerolib/System/Console.Efi.cs:L35],
    /// [src/zerolib/System/Console.Efi.cs:L41-44], [src/zerolib/System/Environment.Efi.cs:L30].
    /// </summary>
    /// <remarks>
    /// <para>ZeroLib reaches it through <see cref="EFI_SYSTEM_TABLE.ConOut"/>. The private pads place
    /// <see cref="OutputString"/>, <see cref="SetAttribute"/> and <see cref="SetCursorPosition"/> in the second, sixth
    /// and eighth pointer-sized slots [src/zerolib/Internal/Startup.Efi.cs:L59-69].</para>
    /// <para>Sequential layout fixes a local declaration order of the fields
    /// [src/zerolib/Internal/Startup.Efi.cs:L58-69]; it is not verified against a foreign ABI. The correspondence to
    /// the UEFI type of the same name is external (UEFI Specification, [10]) and is not verified in this run.</para>
    /// </remarks>
    [StructLayout(LayoutKind.Sequential)]
    unsafe readonly struct EFI_SIMPLE_TEXT_OUTPUT_PROTOCOL
    {
        private readonly IntPtr _pad0;
        /// <summary>
        /// Writes text to the console; ZeroLib passes <see cref="EFI_SYSTEM_TABLE.ConOut"/> as the first argument
        /// [src/zerolib/System/Console.Efi.cs:L28], [src/zerolib/System/Environment.Efi.cs:L30].
        /// </summary>
        /// <remarks>
        /// <c>Console.Write</c> calls it with the address of an <c>int</c> that holds one character
        /// [src/zerolib/System/Console.Efi.cs:L25-29], and <c>Environment.FailFast</c> with the message, or the text
        /// <c>FailFast</c> when the message is null [src/zerolib/System/Environment.Efi.cs:L26-30]. Both sites ignore
        /// the return value.
        /// </remarks>
        public readonly delegate* unmanaged<void*, char*, void*> OutputString;
        private readonly IntPtr _pad1;
        private readonly IntPtr _pad2;
        private readonly IntPtr _pad3;
        /// <summary>
        /// Sets the console text attribute; the <c>Console.ForegroundColor</c> setter calls it with
        /// <see cref="EFI_SYSTEM_TABLE.ConOut"/> and the <c>ConsoleColor</c> value converted to <c>uint</c>
        /// [src/zerolib/System/Console.Efi.cs:L31-36].
        /// </summary>
        /// <remarks>
        /// The value is passed without translation [src/zerolib/System/Console.Efi.cs:L35]; how the firmware interprets
        /// it is defined by the UEFI Specification (external, [10]) and is not verified in this run.
        /// </remarks>
        public readonly delegate* unmanaged<void*, uint, void> SetAttribute;
        private readonly IntPtr _pad4;
        /// <summary>
        /// Moves the console cursor; <c>Console.SetCursorPosition</c> calls it with
        /// <see cref="EFI_SYSTEM_TABLE.ConOut"/> and its <c>x</c> and <c>y</c> arguments converted to <c>uint</c>
        /// [src/zerolib/System/Console.Efi.cs:L39-45].
        /// </summary>
        public readonly delegate* unmanaged<void*, uint, uint, void> SetCursorPosition;
    }

    /// <summary>
    /// Key record that <see cref="EFI_SIMPLE_TEXT_INPUT_PROTOCOL.ReadKeyStroke"/> fills; <c>Console</c> declares a
    /// local of this type for the call and buffers both fields [src/zerolib/System/Console.Efi.cs:L54-58].
    /// </summary>
    /// <remarks>
    /// Sequential layout fixes a local declaration order of the fields [src/zerolib/Internal/Startup.Efi.cs:L71-76]; it
    /// is not verified against a foreign ABI. The correspondence to the UEFI type of the same name is external (UEFI
    /// Specification, [10]) and is not verified in this run.
    /// </remarks>
    [StructLayout(LayoutKind.Sequential)]
    readonly struct EFI_INPUT_KEY
    {
        /// <summary>
        /// Scan code of the key read; <c>Console</c> copies it into its scan-code buffer
        /// [src/zerolib/System/Console.Efi.cs:L58], and <c>Console.ReadKey</c> maps the values 1 to 4 to the arrow keys
        /// and any other value to the default key [src/zerolib/System/Console.Efi.cs:L72-79].
        /// </summary>
        public readonly ushort ScanCode;
        /// <summary>
        /// Character of the key read; <c>Console</c> copies it into its key buffer as a <c>char</c>
        /// [src/zerolib/System/Console.Efi.cs:L57], and <c>Console.ReadKey</c> returns it as the key character
        /// [src/zerolib/System/Console.Efi.cs:L81].
        /// </summary>
        public readonly ushort UnicodeChar;
    }

    /// <summary>
    /// Function table holding <see cref="ReadKeyStroke"/>, the only console input entry ZeroLib calls
    /// [src/zerolib/System/Console.Efi.cs:L55].
    /// </summary>
    /// <remarks>
    /// <para>ZeroLib reaches it through <see cref="EFI_SYSTEM_TABLE.ConIn"/>. The private pad places
    /// <see cref="ReadKeyStroke"/> in the second pointer-sized slot
    /// [src/zerolib/Internal/Startup.Efi.cs:L79-83].</para>
    /// <para>Sequential layout fixes a local declaration order of the fields
    /// [src/zerolib/Internal/Startup.Efi.cs:L78-83]; it is not verified against a foreign ABI. The correspondence to
    /// the UEFI type of the same name is external (UEFI Specification, [10]) and is not verified in this run.</para>
    /// </remarks>
    [StructLayout(LayoutKind.Sequential)]
    unsafe readonly struct EFI_SIMPLE_TEXT_INPUT_PROTOCOL
    {
        private readonly IntPtr _pad0;
        /// <summary>
        /// Reads one key; <c>Console</c> calls it with <see cref="EFI_SYSTEM_TABLE.ConIn"/> and the address of a local
        /// <see cref="EFI_INPUT_KEY"/> [src/zerolib/System/Console.Efi.cs:L54-55].
        /// </summary>
        /// <remarks>
        /// A zero return is treated as a key read, and both key fields are buffered; any other return reports that no
        /// key is available [src/zerolib/System/Console.Efi.cs:L55-61]. <c>Console</c> calls it only while its
        /// scan-code buffer is zero [src/zerolib/System/Console.Efi.cs:L52].
        /// </remarks>
        public readonly delegate* unmanaged<void*, EFI_INPUT_KEY*, ulong> ReadKeyStroke;
    }

    /// <summary>
    /// Type of the <c>Hdr</c> field that comes first in <see cref="EFI_SYSTEM_TABLE"/>,
    /// <see cref="EFI_RUNTIME_SERVICES"/> and <see cref="EFI_BOOT_SERVICES"/> and precedes their read members
    /// [src/zerolib/Internal/Startup.Efi.cs:L98], [src/zerolib/Internal/Startup.Efi.cs:L138],
    /// [src/zerolib/Internal/Startup.Efi.cs:L145]; ZeroLib reads none of its fields.
    /// </summary>
    /// <remarks>
    /// <para>Its size, set by its five fields [src/zerolib/Internal/Startup.Efi.cs:L86-93], fixes the position of every
    /// member that follows it in those tables. ZeroLib reads neither the header nor any of its fields
    /// [`git grep -n -w -E "Hdr|Signature|Revision|HeaderSize|Crc32|Reserved" 5c2a614 -- src/zerolib`: declarations only].</para>
    /// <para>Sequential layout fixes a local declaration order of the fields
    /// [src/zerolib/Internal/Startup.Efi.cs:L85-93]; it is not verified against a foreign ABI. The correspondence to
    /// the UEFI type of the same name is external (UEFI Specification, [10]) and is not verified in this run.</para>
    /// </remarks>
    [StructLayout(LayoutKind.Sequential)]
    readonly struct EFI_TABLE_HEADER
    {
        /// <summary>
        /// First header field, a <c>ulong</c>; with the other header fields it fixes the position of the table members
        /// that follow a header [src/zerolib/Internal/Startup.Efi.cs:L86-93].
        /// </summary>
        /// <remarks>
        /// ZeroLib does not read it [`git grep -n -w Signature 5c2a614 -- src/zerolib`: declaration only]. Its meaning
        /// as a member of the UEFI structure is defined by the UEFI Specification (external, [10]) and is not verified
        /// in this run.
        /// </remarks>
        public readonly ulong Signature;
        /// <summary>
        /// Second header field, a <c>uint</c>; with the other header fields it fixes the position of the table members
        /// that follow a header [src/zerolib/Internal/Startup.Efi.cs:L86-93].
        /// </summary>
        /// <remarks>
        /// ZeroLib does not read it [`git grep -n -w Revision 5c2a614 -- src/zerolib`: declaration only]. Its meaning
        /// as a member of the UEFI structure is defined by the UEFI Specification (external, [10]) and is not verified
        /// in this run.
        /// </remarks>
        public readonly uint Revision;
        /// <summary>
        /// Third header field, a <c>uint</c>; with the other header fields it fixes the position of the table members
        /// that follow a header [src/zerolib/Internal/Startup.Efi.cs:L86-93].
        /// </summary>
        /// <remarks>
        /// ZeroLib does not read it [`git grep -n -w HeaderSize 5c2a614 -- src/zerolib`: declaration only]. Its meaning
        /// as a member of the UEFI structure is defined by the UEFI Specification (external, [10]) and is not verified
        /// in this run.
        /// </remarks>
        public readonly uint HeaderSize;
        /// <summary>
        /// Fourth header field, a <c>uint</c>; with the other header fields it fixes the position of the table members
        /// that follow a header [src/zerolib/Internal/Startup.Efi.cs:L86-93].
        /// </summary>
        /// <remarks>
        /// ZeroLib does not read it [`git grep -n -w Crc32 5c2a614 -- src/zerolib`: declaration only]. Its meaning as a
        /// member of the UEFI structure is defined by the UEFI Specification (external, [10]) and is not verified in
        /// this run.
        /// </remarks>
        public readonly uint Crc32;
        /// <summary>
        /// Fifth and last header field, a <c>uint</c>; with the other header fields it fixes the position of the table
        /// members that follow a header [src/zerolib/Internal/Startup.Efi.cs:L86-93].
        /// </summary>
        /// <remarks>
        /// ZeroLib does not read it [`git grep -n -w Reserved 5c2a614 -- src/zerolib`: declaration only]. Its meaning
        /// as a member of the UEFI structure is defined by the UEFI Specification (external, [10]) and is not verified
        /// in this run.
        /// </remarks>
        public readonly uint Reserved;
    }

    /// <summary>
    /// The table that <c>EfiMain</c> receives and stores [src/zerolib/Internal/Startup.Efi.cs:L33-35], through which
    /// ZeroLib reaches the console, the runtime services and the boot services.
    /// </summary>
    /// <remarks>
    /// <para>The pointer is kept in a process-wide static and read through <c>EfiSystemTable</c>
    /// [src/zerolib/System/Object.Efi.cs:L25], [src/zerolib/System/Object.Efi.cs:L27-28]. ZeroLib reads only
    /// <see cref="ConIn"/>, <see cref="ConOut"/>, <see cref="RuntimeServices"/> and <see cref="BootServices"/>
    /// [src/zerolib/System/Console.Efi.cs:L55], [src/zerolib/System/Console.Efi.cs:L28],
    /// [src/zerolib/System/Environment.Efi.cs:L43], [src/zerolib/Internal/Stubs.cs:L149],
    /// [src/zerolib/System/Thread.Efi.cs:L25]; the fields declared before them fix their positions
    /// [src/zerolib/Internal/Startup.Efi.cs:L96-109].</para>
    /// <para>Sequential layout fixes a local declaration order of the fields
    /// [src/zerolib/Internal/Startup.Efi.cs:L95-109]; it is not verified against a foreign ABI. The correspondence to
    /// the UEFI type of the same name is external (UEFI Specification, [10]) and is not verified in this run.</para>
    /// </remarks>
    [StructLayout(LayoutKind.Sequential)]
    unsafe readonly struct EFI_SYSTEM_TABLE
    {
        /// <summary>
        /// Table header; it precedes <see cref="ConIn"/> and the other read members and so fixes their positions
        /// [src/zerolib/Internal/Startup.Efi.cs:L98-108].
        /// </summary>
        /// <remarks>
        /// ZeroLib does not read it [`git grep -n -w Hdr 5c2a614 -- src/zerolib`: declarations only]. Its meaning as a
        /// member of the UEFI structure is defined by the UEFI Specification (external, [10]) and is not verified in
        /// this run.
        /// </remarks>
        public readonly EFI_TABLE_HEADER Hdr;
        /// <summary>
        /// A <c>char</c> pointer that precedes <see cref="ConIn"/> and the other read members and so fixes their
        /// positions [src/zerolib/Internal/Startup.Efi.cs:L99-108].
        /// </summary>
        /// <remarks>
        /// ZeroLib does not read it [`git grep -n -w FirmwareVendor 5c2a614 -- src/zerolib`: declaration only]. Its
        /// meaning as a member of the UEFI structure is defined by the UEFI Specification (external, [10]) and is not
        /// verified in this run.
        /// </remarks>
        public readonly char* FirmwareVendor;
        /// <summary>
        /// A <c>uint</c> that precedes <see cref="ConIn"/> and the other read members and so fixes their positions
        /// [src/zerolib/Internal/Startup.Efi.cs:L100-108].
        /// </summary>
        /// <remarks>
        /// ZeroLib does not read it [`git grep -n -w FirmwareRevision 5c2a614 -- src/zerolib`: declaration only]. Its
        /// meaning as a member of the UEFI structure is defined by the UEFI Specification (external, [10]) and is not
        /// verified in this run.
        /// </remarks>
        public readonly uint FirmwareRevision;
        /// <summary>
        /// Handle that precedes <see cref="ConIn"/> and so fixes its position
        /// [src/zerolib/Internal/Startup.Efi.cs:L101-102].
        /// </summary>
        /// <remarks>
        /// ZeroLib does not read it [`git grep -n -w ConsoleInHandle 5c2a614 -- src/zerolib`: declaration only]. Its
        /// meaning as a member of the UEFI structure is defined by the UEFI Specification (external, [10]) and is not
        /// verified in this run.
        /// </remarks>
        public readonly EFI_HANDLE ConsoleInHandle;
        /// <summary>
        /// Console input table, through which <c>Console</c> calls
        /// <see cref="EFI_SIMPLE_TEXT_INPUT_PROTOCOL.ReadKeyStroke"/>, passing the table itself as the first argument
        /// [src/zerolib/System/Console.Efi.cs:L55].
        /// </summary>
        public readonly EFI_SIMPLE_TEXT_INPUT_PROTOCOL* ConIn;
        /// <summary>
        /// Handle that precedes <see cref="ConOut"/> and so fixes its position
        /// [src/zerolib/Internal/Startup.Efi.cs:L103-104].
        /// </summary>
        /// <remarks>
        /// ZeroLib does not read it [`git grep -n -w ConsoleOutHandle 5c2a614 -- src/zerolib`: declaration only]. Its
        /// meaning as a member of the UEFI structure is defined by the UEFI Specification (external, [10]) and is not
        /// verified in this run.
        /// </remarks>
        public readonly EFI_HANDLE ConsoleOutHandle;
        /// <summary>
        /// Console output table, through which ZeroLib writes text, sets the attribute and moves the cursor, passing
        /// the table itself as the first argument [src/zerolib/System/Console.Efi.cs:L28],
        /// [src/zerolib/System/Console.Efi.cs:L35], [src/zerolib/System/Console.Efi.cs:L41-42],
        /// [src/zerolib/System/Environment.Efi.cs:L30].
        /// </summary>
        public readonly EFI_SIMPLE_TEXT_OUTPUT_PROTOCOL* ConOut;
        /// <summary>
        /// Handle that precedes <see cref="RuntimeServices"/> and <see cref="BootServices"/> and so fixes their
        /// positions [src/zerolib/Internal/Startup.Efi.cs:L105-108].
        /// </summary>
        /// <remarks>
        /// ZeroLib does not read it [`git grep -n -w StandardErrorHandle 5c2a614 -- src/zerolib`: declaration only].
        /// Its meaning as a member of the UEFI structure is defined by the UEFI Specification (external, [10]) and is
        /// not verified in this run.
        /// </remarks>
        public readonly EFI_HANDLE StandardErrorHandle;
        /// <summary>
        /// Output table pointer that precedes <see cref="RuntimeServices"/> and <see cref="BootServices"/> and so fixes
        /// their positions [src/zerolib/Internal/Startup.Efi.cs:L106-108].
        /// </summary>
        /// <remarks>
        /// ZeroLib does not read it [`git grep -n -w StdErr 5c2a614 -- src/zerolib`: declaration only]. Console and
        /// <c>FailFast</c> output both go through <see cref="ConOut"/> [src/zerolib/System/Console.Efi.cs:L28],
        /// [src/zerolib/System/Environment.Efi.cs:L30]. Its meaning as a member of the UEFI structure is defined by the
        /// UEFI Specification (external, [10]) and is not verified in this run.
        /// </remarks>
        public readonly EFI_SIMPLE_TEXT_OUTPUT_PROTOCOL* StdErr;
        /// <summary>
        /// Runtime services table, through which <c>Environment.TickCount64</c> calls
        /// <see cref="EFI_RUNTIME_SERVICES.GetTime"/> [src/zerolib/System/Environment.Efi.cs:L43].
        /// </summary>
        public readonly EFI_RUNTIME_SERVICES* RuntimeServices;
        /// <summary>
        /// Boot services table, through which the private <c>AllocObject</c> calls
        /// <see cref="EFI_BOOT_SERVICES.AllocatePool"/> [src/zerolib/Internal/Stubs.cs:L149] and <c>Thread.Sleep</c>
        /// calls <see cref="EFI_BOOT_SERVICES.Stall"/> [src/zerolib/System/Thread.Efi.cs:L25].
        /// </summary>
        public readonly EFI_BOOT_SERVICES* BootServices;
    }

    /// <summary>
    /// Storage whose address <c>Environment.TickCount64</c> passes to <see cref="EFI_RUNTIME_SERVICES.GetTime"/>, after
    /// which it reads the date and time fields [src/zerolib/System/Environment.Efi.cs:L42-46].
    /// </summary>
    /// <remarks>
    /// <para><c>TickCount64</c> combines the fields with approximate calendar arithmetic, counting 365 days per year
    /// and 31 days per month, so its result is not an exact elapsed-time count
    /// [src/zerolib/System/Environment.Efi.cs:L44-46].</para>
    /// <para>Sequential layout fixes a local declaration order of the fields
    /// [src/zerolib/Internal/Startup.Efi.cs:L111-125]; it is not verified against a foreign ABI. The correspondence to
    /// the UEFI type of the same name is external (UEFI Specification, [10]) and is not verified in this run.</para>
    /// </remarks>
    [StructLayout(LayoutKind.Sequential)]
    struct EFI_TIME
    {
        /// <summary>
        /// Read by <c>Environment.TickCount64</c>, which counts each year as 365 days
        /// [src/zerolib/System/Environment.Efi.cs:L44].
        /// </summary>
        public ushort Year;
        /// <summary>
        /// Read by <c>Environment.TickCount64</c>, which counts each month as 31 days
        /// [src/zerolib/System/Environment.Efi.cs:L44].
        /// </summary>
        public byte Month;
        /// <summary>
        /// Read by <c>Environment.TickCount64</c>, which adds it to its day count
        /// [src/zerolib/System/Environment.Efi.cs:L44].
        /// </summary>
        public byte Day;
        /// <summary>
        /// Read by <c>Environment.TickCount64</c>, which counts each hour as 3,600 seconds
        /// [src/zerolib/System/Environment.Efi.cs:L45].
        /// </summary>
        public byte Hour;
        /// <summary>
        /// Read by <c>Environment.TickCount64</c>, which counts each minute as 60 seconds
        /// [src/zerolib/System/Environment.Efi.cs:L45].
        /// </summary>
        public byte Minute;
        /// <summary>
        /// Read by <c>Environment.TickCount64</c>, which adds it to its second count
        /// [src/zerolib/System/Environment.Efi.cs:L45].
        /// </summary>
        public byte Second;
        /// <summary>
        /// Byte that precedes <see cref="Nanosecond"/> and so fixes its position
        /// [src/zerolib/Internal/Startup.Efi.cs:L120-121].
        /// </summary>
        /// <remarks>
        /// ZeroLib does not read it [`git grep -n -w Pad1 5c2a614 -- src/zerolib`: declaration only]. Its meaning as a
        /// member of the UEFI structure is defined by the UEFI Specification (external, [10]) and is not verified in
        /// this run.
        /// </remarks>
        public byte Pad1;
        /// <summary>
        /// Read by <c>Environment.TickCount64</c>, which divides it by 1,000,000 and adds the result as milliseconds
        /// [src/zerolib/System/Environment.Efi.cs:L46].
        /// </summary>
        /// <remarks>
        /// The source notes that some systems report zero here [src/zerolib/System/Environment.Efi.cs:L48-50]. When the
        /// computed count equals the previous one, <c>TickCount64</c> adds the milliseconds that <c>Thread.Sleep</c>
        /// has stalled since that count was recorded [src/zerolib/System/Environment.Efi.cs:L51-58],
        /// [src/zerolib/System/Thread.Efi.cs:L26].
        /// </remarks>
        public uint Nanosecond;
        /// <summary>
        /// Part of the <see cref="EFI_TIME"/> storage whose address <c>Environment.TickCount64</c> passes to
        /// <see cref="EFI_RUNTIME_SERVICES.GetTime"/> [src/zerolib/System/Environment.Efi.cs:L42-43].
        /// </summary>
        /// <remarks>
        /// ZeroLib does not read it [`git grep -n -w TimeZone 5c2a614 -- src/zerolib`: declaration only]. Its meaning
        /// as a member of the UEFI structure is defined by the UEFI Specification (external, [10]) and is not verified
        /// in this run.
        /// </remarks>
        public short TimeZone;
        /// <summary>
        /// Part of the <see cref="EFI_TIME"/> storage whose address <c>Environment.TickCount64</c> passes to
        /// <see cref="EFI_RUNTIME_SERVICES.GetTime"/> [src/zerolib/System/Environment.Efi.cs:L42-43].
        /// </summary>
        /// <remarks>
        /// ZeroLib does not read it [`git grep -n -w Daylight 5c2a614 -- src/zerolib`: declaration only]. Its meaning
        /// as a member of the UEFI structure is defined by the UEFI Specification (external, [10]) and is not verified
        /// in this run.
        /// </remarks>
        public byte Daylight;
        /// <summary>
        /// Part of the <see cref="EFI_TIME"/> storage whose address <c>Environment.TickCount64</c> passes to
        /// <see cref="EFI_RUNTIME_SERVICES.GetTime"/> [src/zerolib/System/Environment.Efi.cs:L42-43].
        /// </summary>
        /// <remarks>
        /// ZeroLib does not read it [`git grep -n -w PAD2 5c2a614 -- src/zerolib`: declaration only]. Its meaning as a
        /// member of the UEFI structure is defined by the UEFI Specification (external, [10]) and is not verified in
        /// this run.
        /// </remarks>
        public byte PAD2;
    }

    /// <summary>
    /// Pointee type of the second parameter of <see cref="EFI_RUNTIME_SERVICES.GetTime"/>
    /// [src/zerolib/Internal/Startup.Efi.cs:L139]; ZeroLib passes null for it and creates no instance
    /// [src/zerolib/System/Environment.Efi.cs:L43].
    /// </summary>
    /// <remarks>
    /// <para>The type is named only in its declaration and in that parameter type
    /// [`git grep -n -w EFI_TIME_CAPABILITIES 5c2a614 -- src`: L128 and L139 only]. With no instance, the repository
    /// establishes no local role for its fields, so they carry no documentation comment (R-22).</para>
    /// <para>Sequential layout fixes a local declaration order of the fields
    /// [src/zerolib/Internal/Startup.Efi.cs:L127-133]; it is not verified against a foreign ABI. The correspondence to
    /// the UEFI type of the same name is external (UEFI Specification, [10]) and is not verified in this run.</para>
    /// </remarks>
    [StructLayout(LayoutKind.Sequential)]
    struct EFI_TIME_CAPABILITIES
    {
        public uint Resolution;
        public uint Accuracy;
        public byte SetsToZero;
    }

    /// <summary>
    /// Table holding <see cref="GetTime"/>, the only runtime service ZeroLib calls
    /// [src/zerolib/System/Environment.Efi.cs:L43].
    /// </summary>
    /// <remarks>
    /// <para>ZeroLib reaches it through <see cref="EFI_SYSTEM_TABLE.RuntimeServices"/>. The header places
    /// <see cref="GetTime"/> directly after it [src/zerolib/Internal/Startup.Efi.cs:L136-140].</para>
    /// <para>Sequential layout fixes a local declaration order of the fields
    /// [src/zerolib/Internal/Startup.Efi.cs:L135-140]; it is not verified against a foreign ABI. The correspondence to
    /// the UEFI type of the same name is external (UEFI Specification, [10]) and is not verified in this run.</para>
    /// </remarks>
    [StructLayout(LayoutKind.Sequential)]
    unsafe readonly struct EFI_RUNTIME_SERVICES
    {
        /// <summary>
        /// Table header; it precedes <see cref="GetTime"/> and so fixes its position
        /// [src/zerolib/Internal/Startup.Efi.cs:L138-139].
        /// </summary>
        /// <remarks>
        /// ZeroLib does not read it [`git grep -n -w Hdr 5c2a614 -- src/zerolib`: declarations only]. Its meaning as a
        /// member of the UEFI structure is defined by the UEFI Specification (external, [10]) and is not verified in
        /// this run.
        /// </remarks>
        public readonly EFI_TABLE_HEADER Hdr;
        /// <summary>
        /// Reads the current time; <c>Environment.TickCount64</c> calls it with the address of a local
        /// <see cref="EFI_TIME"/> and null for the <see cref="EFI_TIME_CAPABILITIES"/> argument, and ignores the return
        /// value [src/zerolib/System/Environment.Efi.cs:L42-43].
        /// </summary>
        public readonly delegate* unmanaged<EFI_TIME*, EFI_TIME_CAPABILITIES*, ulong> GetTime;
    }

    /// <summary>
    /// Table holding <see cref="AllocatePool"/> and <see cref="Stall"/>, the two boot services ZeroLib calls
    /// [src/zerolib/Internal/Stubs.cs:L149], [src/zerolib/System/Thread.Efi.cs:L25].
    /// </summary>
    /// <remarks>
    /// <para>ZeroLib reaches it through <see cref="EFI_SYSTEM_TABLE.BootServices"/>. The private header and pads place
    /// <see cref="AllocatePool"/> sixth and <see cref="Stall"/> twenty-ninth among the pointer-sized entries after the
    /// header [src/zerolib/Internal/Startup.Efi.cs:L143-175].</para>
    /// <para>Sequential layout fixes a local declaration order of the fields
    /// [src/zerolib/Internal/Startup.Efi.cs:L142-175]; it is not verified against a foreign ABI. The correspondence to
    /// the UEFI type of the same name is external (UEFI Specification, [10]) and is not verified in this run.</para>
    /// </remarks>
    [StructLayout(LayoutKind.Sequential)]
    unsafe readonly struct EFI_BOOT_SERVICES
    {
        readonly EFI_TABLE_HEADER Hdr;
        private readonly void* pad0;
        private readonly void* pad1;
        private readonly void* pad2;
        private readonly void* pad3;
        private readonly void* pad4;
        /// <summary>
        /// Allocates memory; the private <c>AllocObject</c> passes pool type 2 (commented in the code as LoaderData),
        /// the requested size and the address that receives the allocated pointer
        /// [src/zerolib/Internal/Stubs.cs:L148-149].
        /// </summary>
        /// <remarks>
        /// A non-zero status sets the result to null, and <c>AllocObject</c> then calls
        /// <c>Environment.FailFast(null)</c> [src/zerolib/Internal/Stubs.cs:L149-150],
        /// [src/zerolib/Internal/Stubs.cs:L155-156]. Nothing allocated is ever freed [src/zerolib/README.md:L6]. The
        /// meaning of pool type 2 and of the status is defined by the UEFI Specification (external, [10]) and is not
        /// verified in this run.
        /// </remarks>
        public readonly delegate* unmanaged<int, nint, void**, ulong> AllocatePool;
        private readonly void* pad6;
        private readonly void* pad7;
        private readonly void* pad8;
        private readonly void* pad9;
        private readonly void* pad10;
        private readonly void* pad11;
        private readonly void* pad12;
        private readonly void* pad13;
        private readonly void* pad14;
        private readonly void* pad15;
        private readonly void* pad16;
        private readonly void* pad17;
        private readonly void* pad18;
        private readonly void* pad19;
        private readonly void* pad20;
        private readonly void* pad21;
        private readonly void* pad22;
        private readonly void* pad23;
        private readonly void* pad24;
        private readonly void* pad25;
        private readonly void* pad26;
        private readonly void* pad27;
        /// <summary>
        /// Waits; <c>Thread.Sleep</c> calls it with 1000 times its millisecond delay
        /// [src/zerolib/System/Thread.Efi.cs:L23-25].
        /// </summary>
        /// <remarks>
        /// That factor implies a microsecond argument; the unit is the UEFI meaning of the service (external, [10]) and
        /// is not verified in this run. <c>Thread.Sleep</c> also adds the delay to the stall counter that
        /// <c>Environment.TickCount64</c> adds when its computed count equals the previous one
        /// [src/zerolib/System/Thread.Efi.cs:L26], [src/zerolib/System/Environment.Efi.cs:L51-54].
        /// </remarks>
        public readonly delegate* unmanaged<uint, ulong> Stall;
    }
}

#endif
