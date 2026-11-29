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
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

Merge(args[0]);

/// <summary>
/// Compacts <paramref name="directory"/> bottom-up: each subdirectory is compacted first [src/debloat/Program.cs:L28-29], then every <c>*.dll</c> that is present, with identical normalised bytes, in all eligible subdirectories is moved up into <paramref name="directory"/> and its duplicates are deleted [src/debloat/Program.cs:L33-79].
/// </summary>
/// <param name="directory">Directory to compact. The top-level statement passes <c>args[0]</c> without validating it [src/debloat/Program.cs:L24].</param>
/// <remarks>
/// A subdirectory whose path as enumerated contains both <c>x86</c> and <c>windows</c> is left out of this level's merge, and the recursion still visits it [src/debloat/Program.cs:L28-29], but every path below it also contains both substrings, so its subdirectories fail the same test at each level and nothing inside that branch is merged [src/debloat/Program.cs:L33-40].
/// Assumption: the test is a case-sensitive substring match on the whole enumerated path, which begins with <paramref name="directory"/> as given and can be relative, not on the directory name (reason: .NET <c>string.Contains</c> and <c>Directory.EnumerateDirectories</c> behaviour, not in the repository).
/// A copy in such an excluded subdirectory survives the promotion of its name [src/debloat/Program.cs:L33-37], [src/debloat/Program.cs:L66-79]; arc42 TS-37 covers which same-named copy a compile then references.
/// Only <c>*.dll</c> files directly inside each eligible subdirectory, including any that the deeper merges promoted into it [src/debloat/Program.cs:L28-29], are considered, grouped by file name, and a group qualifies only when it holds one file per eligible subdirectory [src/debloat/Program.cs:L40-52]; with exactly one eligible subdirectory every <c>*.dll</c> in it qualifies, because there is nothing to compare it with [src/debloat/Program.cs:L49-66].
/// The first copy's bytes, normalised by <c>SanitizedAssemblyBytes</c>, are compared with each other copy's, and the first mismatch leaves the whole group in place [src/debloat/Program.cs:L54-64].
/// When every copy matches, the first copy's DLL is moved into <paramref name="directory"/>, then its <c>.pdb</c> when one exists, and only then are every other copy and any <c>.pdb</c> beside it deleted; the moved file keeps its original bytes [src/debloat/Program.cs:L66-79].
/// Both moves use the two-argument <c>File.Move</c> with no check of the destination [src/debloat/Program.cs:L68], [src/debloat/Program.cs:L71].
/// Assumption: that overload throws rather than overwrite an existing file, and an uncaught exception ends the process (reason: .NET <c>File.Move</c> and runtime behaviour, not in the repository), so <paramref name="directory"/> must hold no file with the DLL's name [src/debloat/Program.cs:L68] and, when the <c>.pdb</c> is moved, none with the <c>.pdb</c>'s name [src/debloat/Program.cs:L69-71].
/// Nothing is caught or rolled back [`git grep -n -w -E "try|catch|finally" 5c2a614 -- src/debloat`: no match], so an exception from a move, a deletion or <c>SanitizedAssemblyBytes</c> on a copy [src/debloat/Program.cs:L55-58], [src/debloat/Program.cs:L66-79] ends the run, as assumed above, and every move and deletion made before it stays, which can leave the tree partly changed [src/debloat/Program.cs:L28-29], [src/debloat/Program.cs:L49-81] (arc42 TS-34).
/// The recursion has no link or containment check [`git grep -n -E "LinkTarget|ReparsePoint|Attributes|GetFullPath|LinkTo" 5c2a614 -- src/debloat`: no match], so its use is safe only on trusted, prepared layout trees without directory links (arc42 TS-35).
/// Assumption: <c>Directory.EnumerateDirectories</c> returns a directory link like an ordinary directory, so the recursion follows it and the moves and deletions can act on files outside the apparent input tree (reason: .NET enumeration behaviour, not in the repository).
/// The operation is destructive [src/debloat/Program.cs:L66-79] and has no dry-run mode [`git grep -n -i -E "dry|simulat|whatif|preview" 5c2a614 -- src/debloat`: no match], [`git grep -n -w -e args --and --not -e 'Merge(args\[0\]);' 5c2a614 -- src/debloat`: no match], and it writes no console output of its own [`git grep -n -E "Console\.|Environment\." 5c2a614 -- src/debloat`: no match].
/// </remarks>
static void Merge(string directory)
{
    foreach (string subDirectory in Directory.EnumerateDirectories(directory))
        Merge(subDirectory);

    Dictionary<string, List<string>> candidates = new Dictionary<string, List<string>>();
    int expectedFiles = 0;
    foreach (string subDirectory in Directory.EnumerateDirectories(directory))
    {
        // x86 Windows is hacked up
        if (subDirectory.Contains("x86") && subDirectory.Contains("windows"))
            continue;

        expectedFiles++;
        foreach (var f in Directory.EnumerateFiles(subDirectory, "*.dll"))
        {
            string key = Path.GetFileName(f);
            if (!candidates.TryGetValue(key, out List<string> list))
                candidates.Add(key, list = new List<string>());
            list.Add(f);
        }
    }

    foreach (var maybeSameFiles in candidates.Values)
    {
        if (maybeSameFiles.Count != expectedFiles)
            continue;

        bool allSame = true;
        ReadOnlySpan<byte> expected = SanitizedAssemblyBytes(maybeSameFiles[0]);
        for (int i = 1; i < maybeSameFiles.Count; i++)
        {
            ReadOnlySpan<byte> actual = SanitizedAssemblyBytes(maybeSameFiles[i]);
            if (!expected.SequenceEqual(actual))
            {
                allSame = false;
                break;
            }
        }

        if (allSame)
        {
            File.Move(maybeSameFiles[0], Path.Combine(directory, Path.GetFileName(maybeSameFiles[0])));
            string pdbFile = Path.ChangeExtension(maybeSameFiles[0], "pdb");
            if (File.Exists(pdbFile))
                File.Move(pdbFile, Path.Combine(directory, Path.GetFileName(pdbFile)));

            for (int i = 1; i < maybeSameFiles.Count; i++)
            {
                File.Delete(maybeSameFiles[i]);
                pdbFile = Path.ChangeExtension(maybeSameFiles[i], "pdb");
                if (File.Exists(pdbFile))
                    File.Delete(pdbFile);
            }
        }
    }
}

/// <summary>
/// Reads <paramref name="fileName"/> into memory and zeroes the ranges it takes to be build-specific, so that two copies can be compared byte for byte [src/debloat/Program.cs:L86-97].
/// </summary>
/// <param name="fileName">Path of the file to read [src/debloat/Program.cs:L86].</param>
/// <returns>The array holding the whole file [src/debloat/Program.cs:L86], [src/debloat/Program.cs:L97], with zeroes in the COFF header time stamp [src/debloat/Program.cs:L89], in the first 16-byte sequence equal to the module MVID [src/debloat/Program.cs:L90-92], in the data of every debug directory entry [src/debloat/Program.cs:L93-94] and, when its offset resolves, in the debug directory table [src/debloat/Program.cs:L95-96].</returns>
/// <remarks>
/// Only the returned in-memory array is changed; the file on disk is not modified [src/debloat/Program.cs:L86-97].
/// Precondition: <paramref name="fileName"/> is a managed PE image with metadata and with debug directory ranges inside the file, because the headers, the metadata and the debug directory are read and sliced without checks [src/debloat/Program.cs:L88-96], [`git grep -n -E "HasMetadata|IsPEImage|IsEntireImageAvailable" 5c2a614 -- src/debloat`: no match].
/// Assumption: otherwise <c>PEReader</c>, <c>GetMetadataReader</c>, <c>ReadDebugDirectory</c> or <c>Slice</c> throws (reason: System.Reflection.Metadata and span behaviour, not in the repository).
/// The MVID's 16 bytes are searched for in the whole buffer, after the time stamp is cleared and before the debug data is cleared, rather than located through the metadata GUID heap [src/debloat/Program.cs:L89-94], so the first match can be another occurrence; the metadata MVID then stays in place, and copies whose MVIDs differ compare unequal.
/// The search result is passed to <c>Slice</c> unchecked [src/debloat/Program.cs:L92]; Assumption: a failed search makes <c>IndexOf</c> return -1 and <c>Slice</c> throw (reason: .NET span behaviour, not in the repository).
/// The precondition and the MVID caveat are arc42 TS-36.
/// </remarks>
static byte[] SanitizedAssemblyBytes(string fileName)
{
    byte[] b = File.ReadAllBytes(fileName);
    Span<byte> span = b;
    PEReader perdr = new PEReader(ImmutableArray.Create(b));
    span.Slice(perdr.PEHeaders.CoffHeaderStartOffset + 4, 4).Clear();
    MetadataReader mdrdr = perdr.GetMetadataReader();
    Guid mvid = mdrdr.GetGuid(mdrdr.GetModuleDefinition().Mvid);
    span.Slice(span.IndexOf(mvid.ToByteArray()), 16).Clear();
    foreach (var ddentry in perdr.ReadDebugDirectory())
        span.Slice(ddentry.DataPointer, ddentry.DataSize).Clear();
    if (perdr.PEHeaders.TryGetDirectoryOffset(perdr.PEHeaders.PEHeader.DebugTableDirectory, out int debugDir))
        span.Slice(debugDir, perdr.PEHeaders.PEHeader.DebugTableDirectory.Size).Clear();
    return b;
}