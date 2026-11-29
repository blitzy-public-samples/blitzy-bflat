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
/// Compacts <paramref name="directory"/> bottom-up: each subdirectory is compacted first, then every <c>*.dll</c> that is present, with identical normalised bytes, in all eligible subdirectories is moved up into <paramref name="directory"/> and its duplicates are deleted.
/// </summary>
/// <param name="directory">Directory to compact. The top-level statement passes <c>args[0]</c> without validating it.</param>
/// <remarks>
/// The recursion into every subdirectory finishes before the current level is merged, so files promoted from deeper levels are compared again at this level.
/// A subdirectory whose path contains both <c>x86</c> and <c>windows</c> is skipped; the test is a case-sensitive substring match on the whole path as enumerated, which begins with <paramref name="directory"/>, not on the directory name.
/// Only <c>*.dll</c> files directly inside each eligible subdirectory are considered, grouped by file name, and a group qualifies only when it holds one file per eligible subdirectory; with exactly one eligible subdirectory every <c>*.dll</c> in it qualifies, because there is nothing to compare it with.
/// The first copy's bytes, normalised by <c>SanitizedAssemblyBytes</c>, are compared with each other copy's, and the first mismatch leaves the whole group in place.
/// On a full match the first copy is moved into <paramref name="directory"/> with its <c>.pdb</c> when one exists, and every other copy and any <c>.pdb</c> beside it are deleted; the moved file keeps its original bytes.
/// The operation is destructive, has no dry-run mode and writes no console output.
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
/// Reads the assembly <paramref name="fileName"/> and clears the fields that differ between otherwise identical builds, so that two copies can be compared byte for byte.
/// </summary>
/// <param name="fileName">Path of the PE assembly to read.</param>
/// <returns>A new array holding the whole file, with the COFF header time stamp, the first occurrence of the module MVID, the data of every debug directory entry and, when its offset resolves, the debug directory table set to zero.</returns>
/// <remarks>
/// The whole file is read into memory. Only the returned array is changed; the file on disk is not modified.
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