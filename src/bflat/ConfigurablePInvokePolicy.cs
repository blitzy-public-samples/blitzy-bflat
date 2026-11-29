// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;

using Internal.IL;
using Internal.TypeSystem;

namespace ILCompiler
{
    /// <summary>
    /// P/Invoke policy that decides, per method, whether a call binds directly to its native symbol at link time
    /// or is left to lazy resolution at run time.
    /// </summary>
    /// <remarks>
    /// <c>build</c> creates one instance per invocation from the <c>-i</c> entries [src/bflat/BuildCommand.cs:L59-62]
    /// plus per-OS default entries, and for Windows targets also from the <c>WindowsAPIs.txt</c> list at the
    /// layout root [src/bflat/BuildCommand.cs:L488-508]. The instance is passed to the interop stub manager
    /// [src/bflat/BuildCommand.cs:L620], [src/bflat/BuildCommand.cs:L666]. Library names match case-insensitively
    /// for Windows targets and ordinally otherwise; entry-point names always match ordinally. This file carries the
    /// .NET Foundation MIT license header, not bflat's AGPL header [src/bflat/Program.cs:L1-15].
    /// </remarks>
    class ConfigurablePInvokePolicy : PInvokeILEmitterConfiguration
    {
        private readonly TargetDetails _target;
        private readonly Dictionary<string, HashSet<string>> _directPInvokes;

        /// <summary>
        /// Builds the table of directly bound libraries and entry points from entry-list files and inline entries.
        /// </summary>
        /// <param name="target">The compilation target. Windows targets compare library names case-insensitively
        /// and enable the Windows name variations of <see cref="GenerateDirectCall"/>.</param>
        /// <param name="directPInvokes">Inline entries, each <c>library</c> or <c>library!entry</c>.</param>
        /// <param name="directPInvokeLists">Paths of text files that hold one such entry per line.</param>
        /// <remarks>
        /// The module name <c>*</c> is always fully direct. The list files are read completely here, before the
        /// inline entries, so a missing or unreadable file fails construction. An entry whose first character is
        /// <c>#</c> is a comment; this is checked before trimming. Entries are then trimmed, and empty ones are
        /// ignored. A <c>library</c> entry makes every entry point of that library direct and supersedes its
        /// <c>library!entry</c> entries, whichever comes first; otherwise <c>library!entry</c> adds one entry point.
        /// </remarks>
        public ConfigurablePInvokePolicy(TargetDetails target, IReadOnlyList<string> directPInvokes, IReadOnlyList<string> directPInvokeLists)
        {
            _directPInvokes = new Dictionary<string, HashSet<string>>(target.IsWindows ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);

            // * is always a direct call
            _directPInvokes.Add("*", null);

            foreach (var file in directPInvokeLists)
            {
                foreach (var entry in File.ReadLines(file))
                {
                    AddDirectPInvoke(entry);
                }
            }

            foreach (var entry in directPInvokes)
            {
                AddDirectPInvoke(entry);
            }

            _target = target;
        }

        private void AddDirectPInvoke(string entry)
        {
            // Ignore comments
            if (entry.StartsWith('#'))
                return;

            entry = entry.Trim();

            // Ignore empty entries
            if (string.IsNullOrEmpty(entry))
                return;

            int separator = entry.IndexOf('!');

            if (separator != -1)
            {
                string libraryName = entry.Substring(0, separator);
                string entrypointName = entry.Substring(separator + 1);

                if (_directPInvokes.TryGetValue(libraryName, out HashSet<string> entrypointSet))
                {
                    // All entrypoints from the library are direct
                    if (entrypointSet == null)
                        return;
                }
                else
                {
                    _directPInvokes.Add(libraryName, entrypointSet = new HashSet<string>());
                }

                entrypointSet.Add(entrypointName);
            }
            else
            {
                // All entrypoints from the library are direct
                _directPInvokes[entry] = null;
            }
        }

        private IEnumerable<string> ModuleNameVariations(string name)
        {
            yield return name;

            if (_target.IsWindows)
            {
                string suffix = ".dll";

                if (name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
                    yield return name.Substring(0, name.Length - suffix.Length);
            }
            else
            {
                string suffix = _target.IsApplePlatform ? ".dylib" : ".so";
                bool hasSharedLibraryExtension = name.EndsWith(suffix, StringComparison.Ordinal);
                const string LibPrefix = "lib";
                bool hasLibPrefix = name.StartsWith(LibPrefix, StringComparison.Ordinal);

                if (hasSharedLibraryExtension)
                    yield return name.Substring(0, name.Length - suffix.Length);
                if (hasLibPrefix)
                    yield return name.Substring(LibPrefix.Length);
                if (hasLibPrefix && hasSharedLibraryExtension)
                    yield return name.Substring(LibPrefix.Length, name.Length - suffix.Length - LibPrefix.Length);
            }
        }

        private IEnumerable<string> EntryPointNameVariations(string name, PInvokeFlags flags)
        {
            if (_target.IsWindows && !flags.ExactSpelling)
            {
                // Mirror CharSet normalization from Marshaller.CreateMarshaller
                bool isAnsi = flags.CharSet switch
                {
                    CharSet.Ansi => true,
                    CharSet.Unicode => false,
                    CharSet.Auto => false,
                    _ => true
                };

                if (isAnsi)
                {
                    // For ANSI, look for the user-provided entry point name first.
                    // If that does not exist, try the charset suffix.
                    yield return name;
                    yield return name + "A";
                }
                else
                {
                    // For Unicode, look for the entry point name with the charset suffix first.
                    // The 'W' API takes precedence over the undecorated one.
                    yield return name + "W";
                    yield return name;
                }
            }
            else
            {
                yield return name;
            }
        }

        /// <summary>
        /// Reports whether <paramref name="method"/> binds directly to a native symbol at link time and, if so,
        /// which symbol.
        /// </summary>
        /// <param name="method">The P/Invoke method being compiled.</param>
        /// <param name="externName">When the method returns <see langword="true"/>, the native symbol to bind;
        /// otherwise <see langword="null"/>.</param>
        /// <returns><see langword="true"/> when a variation of the method's module name is registered and either
        /// every entry point of that library is direct or a variation of the entry-point name is listed for it;
        /// otherwise <see langword="false"/>.</returns>
        /// <remarks>
        /// Module-name variations are tried in order, and a registered variation that lists none of the entry-point
        /// variations falls through to the next: the name itself; on Windows targets, the name without a <c>.dll</c>
        /// suffix, compared case-insensitively; elsewhere, when present, the name without its <c>.so</c> suffix
        /// (<c>.dylib</c> on Apple targets), without its <c>lib</c> prefix, and without both. The entry-point name is
        /// the metadata entry point, else the method name, and a fully direct library binds it unchanged. Otherwise,
        /// on Windows targets without <c>ExactSpelling</c>, <c>CharSet.Unicode</c> and <c>CharSet.Auto</c> try the
        /// name with a <c>W</c> suffix before the bare name, and every other character set tries the bare name before
        /// the name with an <c>A</c> suffix; elsewhere only the bare name is tried. The first listed variation is
        /// bound.
        /// </remarks>
        public override bool GenerateDirectCall(MethodDesc method, out string externName)
        {
            var pInvokeMetadata = method.GetPInvokeMethodMetadata();

            foreach (var moduleName in ModuleNameVariations(pInvokeMetadata.Module))
            {
                if (_directPInvokes.TryGetValue(moduleName, out HashSet<string> entrypoints))
                {
                    string entryPointMetadataName = pInvokeMetadata.Name ?? method.Name;

                    if (entrypoints == null)
                    {
                        externName = entryPointMetadataName;
                        return true;
                    }

                    foreach (var entryPointName in EntryPointNameVariations(entryPointMetadataName, pInvokeMetadata.Flags))
                    {
                        if (entrypoints.Contains(entryPointName))
                        {
                            externName = entryPointName;
                            return true;
                        }
                    }
                }
            }

            externName = null;
            return false;
        }
    }
}
