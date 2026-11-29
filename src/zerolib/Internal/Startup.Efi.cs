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
        /// Ignores both parameters and does nothing [src/zerolib/Internal/Startup.Efi.cs:L41-44]. ZeroLib's
        /// <c>EfiMain</c> passes no command-line arguments: it calls the managed entry with 0 and null
        /// [src/zerolib/Internal/Startup.Efi.cs:L36].
        /// </summary>
        /// <param name="argc">Ignored: the source comment says that both values "are garbage because EfiMain didn't
        /// pass any" [src/zerolib/Internal/Startup.Efi.cs:L43], and <c>EfiMain</c> calls the managed entry with 0 and
        /// null [src/zerolib/Internal/Startup.Efi.cs:L36].</param>
        /// <param name="argv">Ignored, for the same reason as <paramref name="argc"/>
        /// [src/zerolib/Internal/Startup.Efi.cs:L36], [src/zerolib/Internal/Startup.Efi.cs:L43].</param>
        /// <remarks>
        /// Assumption: compiler-generated startup code calls this method (reason: no caller exists in the repository
        /// [`git grep -n -e InitializeCommandLineArgs --and --not -e 'internal static unsafe void InitializeCommandLineArgs' 5c2a614 -- src`: no match],
        /// and the source comment on <c>StartupCodeHelpers</c> says that the compiler looks for this class and its
        /// helpers that initialize the process [src/zerolib/Internal/Stubs.cs:L56-58]).
        /// </remarks>
        internal static unsafe void InitializeCommandLineArgsW(int argc, char** argv)
        {
            // argc and argv are garbage because EfiMain didn't pass any
        }

        /// <summary>
        /// Returns a new empty <c>string</c> array on every call [src/zerolib/Internal/Startup.Efi.cs:L46-49]. It reads
        /// no argument state, and ZeroLib's <c>EfiMain</c> calls the managed entry with 0 and null
        /// [src/zerolib/Internal/Startup.Efi.cs:L36].
        /// </summary>
        /// <returns>A new empty <c>string</c> array [src/zerolib/Internal/Startup.Efi.cs:L48].</returns>
        /// <remarks>
        /// <para>Assumption: compiler-generated startup code calls this method and passes the returned array to the
        /// program's <c>Main</c> (reason: no caller exists in the repository
        /// [`git grep -n -e GetMainMethodArguments --and --not -e 'internal static string\[\] GetMainMethodArguments()' 5c2a614 -- src`: no match],
        /// the source comment on <c>StartupCodeHelpers</c> says that the compiler looks for this class and its helpers
        /// that initialize the process [src/zerolib/Internal/Stubs.cs:L56-58], and the method's name states that
        /// role).</para>
        /// <para>Each call allocates a new array [src/zerolib/Internal/Startup.Efi.cs:L48], and ZeroLib never frees
        /// memory [src/zerolib/README.md:L6].</para>
        /// </remarks>
        internal static string[] GetMainMethodArguments()
        {
            return new string[0];
        }
    }

    /// <summary>
    /// Holds one private <c>IntPtr</c> as an opaque pointer-sized value [src/zerolib/Internal/Startup.Efi.cs:L53-56].
    /// <see cref="EFI_SYSTEM_TABLE"/> declares three fields of this type, each occupying a position in that table
    /// [src/zerolib/Internal/Startup.Efi.cs:L101], [src/zerolib/Internal/Startup.Efi.cs:L103],
    /// [src/zerolib/Internal/Startup.Efi.cs:L105].
    /// </summary>
    /// <remarks>
    /// <para>ZeroLib never reads the value: <c>_handle</c> is private, the struct declares no other member
    /// [src/zerolib/Internal/Startup.Efi.cs:L53-56], and no code names <c>_handle</c> outside its declaration
    /// [`git grep -n -w -e _handle --and --not -e 'private IntPtr _handle;' 5c2a614 -- src`: no match].</para>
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
    /// ZeroLib writes text, sets the console colour and moves the cursor through the function pointers this table
    /// declares [src/zerolib/System/Console.Efi.cs:L28], [src/zerolib/System/Console.Efi.cs:L35],
    /// [src/zerolib/System/Console.Efi.cs:L41-44], [src/zerolib/System/Environment.Efi.cs:L30].
    /// </summary>
    /// <remarks>
    /// <para>ZeroLib reaches it through <see cref="EFI_SYSTEM_TABLE.ConOut"/>
    /// [src/zerolib/Internal/Startup.Efi.cs:L104], [src/zerolib/System/Console.Efi.cs:L28]. The private pads place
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
        /// the return value [src/zerolib/System/Console.Efi.cs:L28], [src/zerolib/System/Environment.Efi.cs:L30].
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
    /// <c>Console</c> passes the address of a local of this type to
    /// <see cref="EFI_SIMPLE_TEXT_INPUT_PROTOCOL.ReadKeyStroke"/> and, when the call returns zero, buffers both fields
    /// [src/zerolib/System/Console.Efi.cs:L54-58].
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
        /// <c>Console</c> copies this field into its scan-code buffer after a key read that returns zero
        /// [src/zerolib/System/Console.Efi.cs:L55], [src/zerolib/System/Console.Efi.cs:L58], and
        /// <c>Console.ReadKey</c> maps the values 1 to 4 to the arrow keys and any other value to the default key
        /// [src/zerolib/System/Console.Efi.cs:L72-79].
        /// </summary>
        public readonly ushort ScanCode;
        /// <summary>
        /// <c>Console</c> copies this field into its key buffer as a <c>char</c> after a key read that returns zero
        /// [src/zerolib/System/Console.Efi.cs:L55], [src/zerolib/System/Console.Efi.cs:L57], and
        /// <c>Console.ReadKey</c> returns it as the key character [src/zerolib/System/Console.Efi.cs:L81].
        /// </summary>
        public readonly ushort UnicodeChar;
    }

    /// <summary>
    /// <c>Console</c> reads keys through <see cref="ReadKeyStroke"/> [src/zerolib/System/Console.Efi.cs:L55], the only
    /// non-private member this table declares [src/zerolib/Internal/Startup.Efi.cs:L78-83].
    /// </summary>
    /// <remarks>
    /// <para>ZeroLib reaches it through <see cref="EFI_SYSTEM_TABLE.ConIn"/>, and every line that names that field,
    /// other than its declaration, also names <see cref="ReadKeyStroke"/> [src/zerolib/System/Console.Efi.cs:L55]
    /// [`git grep -n -w -e ConIn --and --not -e ReadKeyStroke --and --not -e 'EFI_SIMPLE_TEXT_INPUT_PROTOCOL\* ConIn;' 5c2a614 -- src`: no match].
    /// The private pad places <see cref="ReadKeyStroke"/> in the second pointer-sized slot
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
        /// key is available [src/zerolib/System/Console.Efi.cs:L55-61]. Its call in <c>Console</c> runs only while the
        /// scan-code buffer is zero [src/zerolib/System/Console.Efi.cs:L52-55], and no line other than that call
        /// [src/zerolib/System/Console.Efi.cs:L55] and its declaration [src/zerolib/Internal/Startup.Efi.cs:L82] names it
        /// [`git grep -n -w -e ReadKeyStroke --and --not -e 'EFI_INPUT_KEY\*, ulong. ReadKeyStroke;' --and --not -e 'ConIn-.ReadKeyStroke(EfiSystemTable-.ConIn, .key) == 0)' 5c2a614 -- src`: no match].
        /// </remarks>
        public readonly delegate* unmanaged<void*, EFI_INPUT_KEY*, ulong> ReadKeyStroke;
    }

    /// <summary>
    /// <see cref="EFI_SYSTEM_TABLE"/>, <see cref="EFI_RUNTIME_SERVICES"/> and <see cref="EFI_BOOT_SERVICES"/> each
    /// declare their first field, <c>Hdr</c>, with this type [src/zerolib/Internal/Startup.Efi.cs:L98],
    /// [src/zerolib/Internal/Startup.Efi.cs:L138], [src/zerolib/Internal/Startup.Efi.cs:L145]. Its size, set by its
    /// five fields, fixes the position of every member that follows <c>Hdr</c> in those tables
    /// [src/zerolib/Internal/Startup.Efi.cs:L86-93].
    /// </summary>
    /// <remarks>
    /// <para>ZeroLib reads neither the header nor any of its fields
    /// [`git grep -n -w -E -e 'Hdr|Signature|Revision|HeaderSize|Crc32|Reserved' --and --not -e 'readonly (ulong|uint|EFI_TABLE_HEADER) (Hdr|Signature|Revision|HeaderSize|Crc32|Reserved);' 5c2a614 -- src/zerolib`: no match].</para>
    /// <para>Sequential layout fixes a local declaration order of the fields
    /// [src/zerolib/Internal/Startup.Efi.cs:L85-93]; it is not verified against a foreign ABI. The correspondence to
    /// the UEFI type of the same name is external (UEFI Specification, [10]) and is not verified in this run.</para>
    /// </remarks>
    [StructLayout(LayoutKind.Sequential)]
    readonly struct EFI_TABLE_HEADER
    {
        /// <summary>
        /// This field comes first in the header, as a <c>ulong</c>; with the other header fields it fixes the position
        /// of the table members that follow a header [src/zerolib/Internal/Startup.Efi.cs:L86-93].
        /// </summary>
        /// <remarks>
        /// ZeroLib does not read it
        /// [`git grep -n -w -e Signature --and --not -e 'public readonly ulong Signature;' 5c2a614 -- src/zerolib`: no match]. Its meaning
        /// as a member of the UEFI structure is defined by the UEFI Specification (external, [10]) and is not verified
        /// in this run.
        /// </remarks>
        public readonly ulong Signature;
        /// <summary>
        /// This field comes second in the header, as a <c>uint</c>; with the other header fields it fixes the position
        /// of the table members that follow a header [src/zerolib/Internal/Startup.Efi.cs:L86-93].
        /// </summary>
        /// <remarks>
        /// ZeroLib does not read it
        /// [`git grep -n -w -e Revision --and --not -e 'public readonly uint Revision;' 5c2a614 -- src/zerolib`: no match]. Its meaning
        /// as a member of the UEFI structure is defined by the UEFI Specification (external, [10]) and is not verified
        /// in this run.
        /// </remarks>
        public readonly uint Revision;
        /// <summary>
        /// This field comes third in the header, as a <c>uint</c>; with the other header fields it fixes the position
        /// of the table members that follow a header [src/zerolib/Internal/Startup.Efi.cs:L86-93].
        /// </summary>
        /// <remarks>
        /// ZeroLib does not read it
        /// [`git grep -n -w -e HeaderSize --and --not -e 'public readonly uint HeaderSize;' 5c2a614 -- src/zerolib`: no match]. Its meaning
        /// as a member of the UEFI structure is defined by the UEFI Specification (external, [10]) and is not verified
        /// in this run.
        /// </remarks>
        public readonly uint HeaderSize;
        /// <summary>
        /// This field comes fourth in the header, as a <c>uint</c>; with the other header fields it fixes the position
        /// of the table members that follow a header [src/zerolib/Internal/Startup.Efi.cs:L86-93].
        /// </summary>
        /// <remarks>
        /// ZeroLib does not read it
        /// [`git grep -n -w -e Crc32 --and --not -e 'public readonly uint Crc32;' 5c2a614 -- src/zerolib`: no match]. Its meaning as a
        /// member of the UEFI structure is defined by the UEFI Specification (external, [10]) and is not verified in
        /// this run.
        /// </remarks>
        public readonly uint Crc32;
        /// <summary>
        /// This field comes fifth and last in the header, as a <c>uint</c>; with the other header fields it fixes the
        /// position of the table members that follow a header [src/zerolib/Internal/Startup.Efi.cs:L86-93].
        /// </summary>
        /// <remarks>
        /// ZeroLib does not read it
        /// [`git grep -n -w -e Reserved --and --not -e 'public readonly uint Reserved;' 5c2a614 -- src/zerolib`: no match]. Its meaning
        /// as a member of the UEFI structure is defined by the UEFI Specification (external, [10]) and is not verified
        /// in this run.
        /// </remarks>
        public readonly uint Reserved;
    }

    /// <summary>
    /// <c>EfiMain</c> receives a pointer to this table and stores it [src/zerolib/Internal/Startup.Efi.cs:L33-35].
    /// ZeroLib reaches the console, the runtime services and the boot services through the table
    /// [src/zerolib/System/Console.Efi.cs:L28], [src/zerolib/System/Environment.Efi.cs:L43],
    /// [src/zerolib/System/Thread.Efi.cs:L25].
    /// </summary>
    /// <remarks>
    /// <para>The pointer is kept in a process-wide static and read through <c>EfiSystemTable</c>
    /// [src/zerolib/System/Object.Efi.cs:L25], [src/zerolib/System/Object.Efi.cs:L27-28]. ZeroLib reads
    /// <see cref="ConIn"/>, <see cref="ConOut"/>, <see cref="RuntimeServices"/> and <see cref="BootServices"/>
    /// [src/zerolib/System/Console.Efi.cs:L55], [src/zerolib/System/Console.Efi.cs:L28],
    /// [src/zerolib/System/Environment.Efi.cs:L43], [src/zerolib/Internal/Stubs.cs:L149],
    /// [src/zerolib/System/Thread.Efi.cs:L25], and names none of the other seven fields outside their declarations
    /// [`git grep -n -w -E -e 'Hdr|FirmwareVendor|FirmwareRevision|ConsoleInHandle|ConsoleOutHandle|StandardErrorHandle|StdErr' --and --not -e 'public readonly [A-Za-z_]+\*? (Hdr|FirmwareVendor|FirmwareRevision|ConsoleInHandle|ConsoleOutHandle|StandardErrorHandle|StdErr);' --and --not -e 'readonly EFI_TABLE_HEADER Hdr;' 5c2a614 -- src/zerolib`: no match].
    /// The fields declared before the four read ones fix their positions
    /// [src/zerolib/Internal/Startup.Efi.cs:L96-109].</para>
    /// <para>Sequential layout fixes a local declaration order of the fields
    /// [src/zerolib/Internal/Startup.Efi.cs:L95-109]; it is not verified against a foreign ABI. The correspondence to
    /// the UEFI type of the same name is external (UEFI Specification, [10]) and is not verified in this run.</para>
    /// </remarks>
    [StructLayout(LayoutKind.Sequential)]
    unsafe readonly struct EFI_SYSTEM_TABLE
    {
        /// <summary>
        /// This table header precedes <see cref="ConIn"/> and the other read members and so fixes their positions
        /// [src/zerolib/Internal/Startup.Efi.cs:L98-108].
        /// </summary>
        /// <remarks>
        /// ZeroLib does not read it
        /// [`git grep -n -w -e Hdr --and --not -e 'readonly EFI_TABLE_HEADER Hdr;' 5c2a614 -- src/zerolib`: no match]. Its meaning as a
        /// member of the UEFI structure is defined by the UEFI Specification (external, [10]) and is not verified in
        /// this run.
        /// </remarks>
        public readonly EFI_TABLE_HEADER Hdr;
        /// <summary>
        /// This <c>char</c> pointer precedes <see cref="ConIn"/> and the other read members and so fixes their
        /// positions [src/zerolib/Internal/Startup.Efi.cs:L99-108].
        /// </summary>
        /// <remarks>
        /// ZeroLib does not read it
        /// [`git grep -n -w -e FirmwareVendor --and --not -e 'public readonly char\* FirmwareVendor;' 5c2a614 -- src/zerolib`: no match]. Its
        /// meaning as a member of the UEFI structure is defined by the UEFI Specification (external, [10]) and is not
        /// verified in this run.
        /// </remarks>
        public readonly char* FirmwareVendor;
        /// <summary>
        /// This <c>uint</c> precedes <see cref="ConIn"/> and the other read members and so fixes their positions
        /// [src/zerolib/Internal/Startup.Efi.cs:L100-108].
        /// </summary>
        /// <remarks>
        /// ZeroLib does not read it
        /// [`git grep -n -w -e FirmwareRevision --and --not -e 'public readonly uint FirmwareRevision;' 5c2a614 -- src/zerolib`: no match]. Its
        /// meaning as a member of the UEFI structure is defined by the UEFI Specification (external, [10]) and is not
        /// verified in this run.
        /// </remarks>
        public readonly uint FirmwareRevision;
        /// <summary>
        /// This handle precedes <see cref="ConIn"/> and so fixes its position
        /// [src/zerolib/Internal/Startup.Efi.cs:L101-102].
        /// </summary>
        /// <remarks>
        /// ZeroLib does not read it
        /// [`git grep -n -w -e ConsoleInHandle --and --not -e 'public readonly EFI_HANDLE ConsoleInHandle;' 5c2a614 -- src/zerolib`: no match]. Its
        /// meaning as a member of the UEFI structure is defined by the UEFI Specification (external, [10]) and is not
        /// verified in this run.
        /// </remarks>
        public readonly EFI_HANDLE ConsoleInHandle;
        /// <summary>
        /// Points to the console input table, through which <c>Console</c> calls
        /// <see cref="EFI_SIMPLE_TEXT_INPUT_PROTOCOL.ReadKeyStroke"/>, passing this pointer as the first argument
        /// [src/zerolib/System/Console.Efi.cs:L55].
        /// </summary>
        public readonly EFI_SIMPLE_TEXT_INPUT_PROTOCOL* ConIn;
        /// <summary>
        /// This handle precedes <see cref="ConOut"/> and so fixes its position
        /// [src/zerolib/Internal/Startup.Efi.cs:L103-104].
        /// </summary>
        /// <remarks>
        /// ZeroLib does not read it
        /// [`git grep -n -w -e ConsoleOutHandle --and --not -e 'public readonly EFI_HANDLE ConsoleOutHandle;' 5c2a614 -- src/zerolib`: no match]. Its
        /// meaning as a member of the UEFI structure is defined by the UEFI Specification (external, [10]) and is not
        /// verified in this run.
        /// </remarks>
        public readonly EFI_HANDLE ConsoleOutHandle;
        /// <summary>
        /// Points to the console output table, through which ZeroLib writes text, sets the attribute and moves the
        /// cursor, passing this pointer as the first argument [src/zerolib/System/Console.Efi.cs:L28],
        /// [src/zerolib/System/Console.Efi.cs:L35], [src/zerolib/System/Console.Efi.cs:L41-42],
        /// [src/zerolib/System/Environment.Efi.cs:L30].
        /// </summary>
        public readonly EFI_SIMPLE_TEXT_OUTPUT_PROTOCOL* ConOut;
        /// <summary>
        /// This handle precedes <see cref="RuntimeServices"/> and <see cref="BootServices"/> and so fixes their
        /// positions [src/zerolib/Internal/Startup.Efi.cs:L105-108].
        /// </summary>
        /// <remarks>
        /// ZeroLib does not read it
        /// [`git grep -n -w -e StandardErrorHandle --and --not -e 'public readonly EFI_HANDLE StandardErrorHandle;' 5c2a614 -- src/zerolib`: no match].
        /// Its meaning as a member of the UEFI structure is defined by the UEFI Specification (external, [10]) and is
        /// not verified in this run.
        /// </remarks>
        public readonly EFI_HANDLE StandardErrorHandle;
        /// <summary>
        /// This output table pointer precedes <see cref="RuntimeServices"/> and <see cref="BootServices"/> and so
        /// fixes their positions [src/zerolib/Internal/Startup.Efi.cs:L106-108].
        /// </summary>
        /// <remarks>
        /// ZeroLib does not read it
        /// [`git grep -n -w -e StdErr --and --not -e 'public readonly EFI_SIMPLE_TEXT_OUTPUT_PROTOCOL\* StdErr;' 5c2a614 -- src/zerolib`: no match]. Console and
        /// <c>FailFast</c> output both go through <see cref="ConOut"/> [src/zerolib/System/Console.Efi.cs:L28],
        /// [src/zerolib/System/Environment.Efi.cs:L30]. Its meaning as a member of the UEFI structure is defined by the
        /// UEFI Specification (external, [10]) and is not verified in this run.
        /// </remarks>
        public readonly EFI_SIMPLE_TEXT_OUTPUT_PROTOCOL* StdErr;
        /// <summary>
        /// Points to the runtime services table, through which <c>Environment.TickCount64</c> calls
        /// <see cref="EFI_RUNTIME_SERVICES.GetTime"/> [src/zerolib/System/Environment.Efi.cs:L43].
        /// </summary>
        public readonly EFI_RUNTIME_SERVICES* RuntimeServices;
        /// <summary>
        /// Points to the boot services table, through which the private <c>AllocObject</c> calls
        /// <see cref="EFI_BOOT_SERVICES.AllocatePool"/> [src/zerolib/Internal/Stubs.cs:L149] and <c>Thread.Sleep</c>
        /// calls <see cref="EFI_BOOT_SERVICES.Stall"/> [src/zerolib/System/Thread.Efi.cs:L25].
        /// </summary>
        public readonly EFI_BOOT_SERVICES* BootServices;
    }

    /// <summary>
    /// <c>Environment.TickCount64</c> passes the address of a local of this type to
    /// <see cref="EFI_RUNTIME_SERVICES.GetTime"/> and then reads its date and time fields
    /// [src/zerolib/System/Environment.Efi.cs:L42-46].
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
        /// <c>Environment.TickCount64</c> reads this field after its <see cref="EFI_RUNTIME_SERVICES.GetTime"/> call
        /// [src/zerolib/System/Environment.Efi.cs:L43-44].
        /// </summary>
        /// <remarks>
        /// <c>TickCount64</c> counts each year as 365 days: it multiplies the field by 365 and adds the product to its
        /// day count [src/zerolib/System/Environment.Efi.cs:L44]. The field's meaning as a member of the UEFI structure
        /// is defined by the UEFI Specification (external, [10]) and is not verified in this run.
        /// </remarks>
        public ushort Year;
        /// <summary>
        /// <c>Environment.TickCount64</c> reads this field after its <see cref="EFI_RUNTIME_SERVICES.GetTime"/> call
        /// [src/zerolib/System/Environment.Efi.cs:L43-44].
        /// </summary>
        /// <remarks>
        /// <c>TickCount64</c> counts each month as 31 days: it multiplies the field by 31 and adds the product to its
        /// day count [src/zerolib/System/Environment.Efi.cs:L44]. The field's meaning as a member of the UEFI structure
        /// is defined by the UEFI Specification (external, [10]) and is not verified in this run.
        /// </remarks>
        public byte Month;
        /// <summary>
        /// <c>Environment.TickCount64</c> reads this field after its <see cref="EFI_RUNTIME_SERVICES.GetTime"/> call
        /// [src/zerolib/System/Environment.Efi.cs:L43-44].
        /// </summary>
        /// <remarks>
        /// <c>TickCount64</c> adds the field unchanged to its day count, in days
        /// [src/zerolib/System/Environment.Efi.cs:L44]. The field's meaning as a member of the UEFI structure is
        /// defined by the UEFI Specification (external, [10]) and is not verified in this run.
        /// </remarks>
        public byte Day;
        /// <summary>
        /// <c>Environment.TickCount64</c> reads this field after its <see cref="EFI_RUNTIME_SERVICES.GetTime"/> call
        /// [src/zerolib/System/Environment.Efi.cs:L43], [src/zerolib/System/Environment.Efi.cs:L45].
        /// </summary>
        /// <remarks>
        /// <c>TickCount64</c> counts each hour as 3,600 seconds: it multiplies the field by 60 twice and adds the
        /// product to its second count [src/zerolib/System/Environment.Efi.cs:L45]. The field's meaning as a member of
        /// the UEFI structure is defined by the UEFI Specification (external, [10]) and is not verified in this run.
        /// </remarks>
        public byte Hour;
        /// <summary>
        /// <c>Environment.TickCount64</c> reads this field after its <see cref="EFI_RUNTIME_SERVICES.GetTime"/> call
        /// [src/zerolib/System/Environment.Efi.cs:L43], [src/zerolib/System/Environment.Efi.cs:L45].
        /// </summary>
        /// <remarks>
        /// <c>TickCount64</c> counts each minute as 60 seconds: it multiplies the field by 60 and adds the product to
        /// its second count [src/zerolib/System/Environment.Efi.cs:L45]. The field's meaning as a member of the UEFI
        /// structure is defined by the UEFI Specification (external, [10]) and is not verified in this run.
        /// </remarks>
        public byte Minute;
        /// <summary>
        /// <c>Environment.TickCount64</c> reads this field after its <see cref="EFI_RUNTIME_SERVICES.GetTime"/> call
        /// [src/zerolib/System/Environment.Efi.cs:L43], [src/zerolib/System/Environment.Efi.cs:L45].
        /// </summary>
        /// <remarks>
        /// <c>TickCount64</c> adds the field unchanged to its second count, in seconds
        /// [src/zerolib/System/Environment.Efi.cs:L45]. The field's meaning as a member of the UEFI structure is
        /// defined by the UEFI Specification (external, [10]) and is not verified in this run.
        /// </remarks>
        public byte Second;
        /// <summary>
        /// This byte precedes <see cref="Nanosecond"/> and so fixes its position
        /// [src/zerolib/Internal/Startup.Efi.cs:L120-121].
        /// </summary>
        /// <remarks>
        /// ZeroLib does not read it
        /// [`git grep -n -w -e Pad1 --and --not -e 'public byte Pad1;' 5c2a614 -- src/zerolib`: no match]. Its meaning as a
        /// member of the UEFI structure is defined by the UEFI Specification (external, [10]) and is not verified in
        /// this run.
        /// </remarks>
        public byte Pad1;
        /// <summary>
        /// <c>Environment.TickCount64</c> reads this field after its <see cref="EFI_RUNTIME_SERVICES.GetTime"/> call
        /// [src/zerolib/System/Environment.Efi.cs:L43], [src/zerolib/System/Environment.Efi.cs:L46].
        /// </summary>
        /// <remarks>
        /// <para><c>TickCount64</c> divides it by 1,000,000 with integer division and adds the quotient to its count as
        /// milliseconds [src/zerolib/System/Environment.Efi.cs:L46]. The source notes that some systems report zero
        /// here [src/zerolib/System/Environment.Efi.cs:L48-50].</para>
        /// <para>When the computed count equals the last recorded one, <c>TickCount64</c> adds
        /// <c>Environment.s_stallSinceLastTickCount</c>; when the count changes, it records the new count and resets
        /// that counter to 0 [src/zerolib/System/Environment.Efi.cs:L51-58]. <c>Thread.Sleep</c> adds each requested
        /// <c>delayMs</c> to the counter whatever <see cref="EFI_BOOT_SERVICES.Stall"/> returns
        /// [src/zerolib/System/Thread.Efi.cs:L25-26], so the added amount is the sum of the delays requested since the
        /// last reset, not measured or elapsed stall time.</para>
        /// <para>The field's meaning as a member of the UEFI structure is defined by the UEFI Specification (external,
        /// [10]) and is not verified in this run.</para>
        /// </remarks>
        public uint Nanosecond;
        /// <summary>
        /// This field is part of the <see cref="EFI_TIME"/> storage whose address <c>Environment.TickCount64</c>
        /// passes to <see cref="EFI_RUNTIME_SERVICES.GetTime"/> [src/zerolib/System/Environment.Efi.cs:L42-43].
        /// </summary>
        /// <remarks>
        /// ZeroLib does not read it
        /// [`git grep -n -w -e TimeZone --and --not -e 'public short TimeZone;' 5c2a614 -- src/zerolib`: no match]. Its meaning
        /// as a member of the UEFI structure is defined by the UEFI Specification (external, [10]) and is not verified
        /// in this run.
        /// </remarks>
        public short TimeZone;
        /// <summary>
        /// This field is part of the <see cref="EFI_TIME"/> storage whose address <c>Environment.TickCount64</c>
        /// passes to <see cref="EFI_RUNTIME_SERVICES.GetTime"/> [src/zerolib/System/Environment.Efi.cs:L42-43].
        /// </summary>
        /// <remarks>
        /// ZeroLib does not read it
        /// [`git grep -n -w -e Daylight --and --not -e 'public byte Daylight;' 5c2a614 -- src/zerolib`: no match]. Its meaning
        /// as a member of the UEFI structure is defined by the UEFI Specification (external, [10]) and is not verified
        /// in this run.
        /// </remarks>
        public byte Daylight;
        /// <summary>
        /// This field is part of the <see cref="EFI_TIME"/> storage whose address <c>Environment.TickCount64</c>
        /// passes to <see cref="EFI_RUNTIME_SERVICES.GetTime"/> [src/zerolib/System/Environment.Efi.cs:L42-43].
        /// </summary>
        /// <remarks>
        /// ZeroLib does not read it
        /// [`git grep -n -w -e PAD2 --and --not -e 'public byte PAD2;' 5c2a614 -- src/zerolib`: no match]. Its meaning as a
        /// member of the UEFI structure is defined by the UEFI Specification (external, [10]) and is not verified in
        /// this run.
        /// </remarks>
        public byte PAD2;
    }

    /// <summary>
    /// This type is the pointee type of the second parameter of <see cref="EFI_RUNTIME_SERVICES.GetTime"/>
    /// [src/zerolib/Internal/Startup.Efi.cs:L139]. ZeroLib passes null for that parameter
    /// [src/zerolib/System/Environment.Efi.cs:L43].
    /// </summary>
    /// <remarks>
    /// <para>The type is named only in its declaration [src/zerolib/Internal/Startup.Efi.cs:L128] and in that parameter
    /// type [src/zerolib/Internal/Startup.Efi.cs:L139]
    /// [`git grep -n -w -e EFI_TIME_CAPABILITIES --and --not -e 'struct EFI_TIME_CAPABILITIES$' --and --not -e 'unmanaged.EFI_TIME\*, EFI_TIME_CAPABILITIES\*, ulong. GetTime;' 5c2a614 -- src`: no match],
    /// so ZeroLib creates no instance of it. With no instance, the repository establishes no local role for its
    /// fields, so they carry no documentation comment (R-22).</para>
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
    /// <c>Environment.TickCount64</c> calls <see cref="GetTime"/> through this table
    /// [src/zerolib/System/Environment.Efi.cs:L43], and <see cref="GetTime"/> is the only member declared after its
    /// header [src/zerolib/Internal/Startup.Efi.cs:L135-140].
    /// </summary>
    /// <remarks>
    /// <para>ZeroLib reaches it through <see cref="EFI_SYSTEM_TABLE.RuntimeServices"/>, and every line that names that
    /// field, other than its declaration, also names <see cref="GetTime"/> [src/zerolib/System/Environment.Efi.cs:L43]
    /// [`git grep -n -w -e RuntimeServices --and --not -e GetTime --and --not -e 'EFI_RUNTIME_SERVICES\* RuntimeServices;' 5c2a614 -- src`: no match].
    /// The header places <see cref="GetTime"/> directly after it [src/zerolib/Internal/Startup.Efi.cs:L136-140].</para>
    /// <para>Sequential layout fixes a local declaration order of the fields
    /// [src/zerolib/Internal/Startup.Efi.cs:L135-140]; it is not verified against a foreign ABI. The correspondence to
    /// the UEFI type of the same name is external (UEFI Specification, [10]) and is not verified in this run.</para>
    /// </remarks>
    [StructLayout(LayoutKind.Sequential)]
    unsafe readonly struct EFI_RUNTIME_SERVICES
    {
        /// <summary>
        /// This table header precedes <see cref="GetTime"/> and so fixes its position
        /// [src/zerolib/Internal/Startup.Efi.cs:L138-139].
        /// </summary>
        /// <remarks>
        /// ZeroLib does not read it
        /// [`git grep -n -w -e Hdr --and --not -e 'readonly EFI_TABLE_HEADER Hdr;' 5c2a614 -- src/zerolib`: no match]. Its meaning as a
        /// member of the UEFI structure is defined by the UEFI Specification (external, [10]) and is not verified in
        /// this run.
        /// </remarks>
        public readonly EFI_TABLE_HEADER Hdr;
        /// <summary>
        /// <c>Environment.TickCount64</c> calls this service to fill a local <see cref="EFI_TIME"/> before reading its
        /// date and time fields [src/zerolib/System/Environment.Efi.cs:L42-46].
        /// </summary>
        /// <remarks>
        /// <c>TickCount64</c> passes the address of a local <see cref="EFI_TIME"/> and null for the
        /// <see cref="EFI_TIME_CAPABILITIES"/> argument, ignores the returned status and reads the fields whatever the
        /// call returns [src/zerolib/System/Environment.Efi.cs:L42-46]. The meaning of the status and of the time the
        /// service reports is defined by the UEFI Specification (external, [10]) and is not verified in this run.
        /// </remarks>
        public readonly delegate* unmanaged<EFI_TIME*, EFI_TIME_CAPABILITIES*, ulong> GetTime;
    }

    /// <summary>
    /// The private <c>AllocObject</c> calls <see cref="AllocatePool"/> and <c>Thread.Sleep</c> calls
    /// <see cref="Stall"/> through this table [src/zerolib/Internal/Stubs.cs:L149],
    /// [src/zerolib/System/Thread.Efi.cs:L25]. Those two are its only non-private members
    /// [src/zerolib/Internal/Startup.Efi.cs:L142-175].
    /// </summary>
    /// <remarks>
    /// <para>ZeroLib reaches it through <see cref="EFI_SYSTEM_TABLE.BootServices"/>, and every line that names that
    /// field, other than its declaration, also names <see cref="AllocatePool"/> or <see cref="Stall"/>
    /// [src/zerolib/Internal/Stubs.cs:L149], [src/zerolib/System/Thread.Efi.cs:L25]
    /// [`git grep -n -w -e BootServices --and --not -e AllocatePool --and --not -e Stall --and --not -e 'EFI_BOOT_SERVICES\* BootServices;' 5c2a614 -- src`: no match].
    /// The private header and pads place <see cref="AllocatePool"/> sixth and <see cref="Stall"/> twenty-ninth among
    /// the pointer-sized entries after the header [src/zerolib/Internal/Startup.Efi.cs:L143-175].</para>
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
        /// <c>Thread.Sleep</c> calls this service to wait, passing <c>1000 * (uint)delayMs</c>
        /// [src/zerolib/System/Thread.Efi.cs:L23-25].
        /// </summary>
        /// <remarks>
        /// <para>The factor 1000 suggests a microsecond argument; that unit is the UEFI meaning of the service
        /// (external, [10]) and is not verified in this run. <c>Thread.Sleep</c> ignores the returned status and does
        /// not check <c>delayMs</c>, so a negative delay, or one whose product with 1000 exceeds the <c>uint</c> range,
        /// is not rejected [src/zerolib/System/Thread.Efi.cs:L23-25].</para>
        /// <para>Whatever the call returns, <c>Thread.Sleep</c> then adds the requested <c>delayMs</c> to
        /// <c>Environment.s_stallSinceLastTickCount</c> [src/zerolib/System/Thread.Efi.cs:L26].
        /// <c>Environment.TickCount64</c> adds that counter when its computed count equals the last recorded one, and
        /// records the new count and resets the counter to 0 when the count changes
        /// [src/zerolib/System/Environment.Efi.cs:L51-58]. The counter therefore holds the sum of the delays requested
        /// since the last reset, not measured or elapsed stall time [src/zerolib/System/Thread.Efi.cs:L26],
        /// [src/zerolib/System/Environment.Efi.cs:L51-58].</para>
        /// </remarks>
        public readonly delegate* unmanaged<uint, ulong> Stall;
    }
}

#endif
