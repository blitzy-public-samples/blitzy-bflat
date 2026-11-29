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
    /// P/Invoke policy that decides, per method, whether a call binds directly to a named native symbol
    /// [src/bflat/ConfigurablePInvokePolicy.cs:L142-171].
    /// </summary>
    /// <remarks>
    /// When <c>build</c> reaches its P/Invoke setup [src/bflat/BuildCommand.cs:L488-508], it constructs one policy
    /// [src/bflat/BuildCommand.cs:L508]; an invocation that throws or returns before that point, for example in
    /// target selection [src/bflat/BuildCommand.cs:L170-205], on failed C# emission
    /// [src/bflat/BuildCommand.cs:L259-271] or on a missing library directory [src/bflat/BuildCommand.cs:L390-394],
    /// constructs none. Its inline entries are the <c>-i</c> values [src/bflat/BuildCommand.cs:L59-62],
    /// [src/bflat/BuildCommand.cs:L489] plus per-OS defaults: four for the Windows target OS, which also gets the
    /// list file <c>WindowsAPIs.txt</c> at the layout root [src/bflat/BuildCommand.cs:L354],
    /// [src/bflat/BuildCommand.cs:L490-497]; six for Linux [src/bflat/BuildCommand.cs:L498-506]; none for UEFI
    /// [src/bflat/BuildCommand.cs:L488-506]. The instance is passed to the interop stub manager
    /// [src/bflat/BuildCommand.cs:L620], [src/bflat/BuildCommand.cs:L666].
    /// Assumption: the compiler binds a call that this policy reports as direct at link time and leaves every other
    /// P/Invoke to lazy resolution at run time (reason: the interop stub managers that consume the policy are
    /// ILCompiler code outside this repository). Library names match case-insensitively when the target's
    /// <c>IsWindows</c> is true and ordinally otherwise [src/bflat/ConfigurablePInvokePolicy.cs:L21], and the same
    /// flag selects the Windows name variations of <see cref="GenerateDirectCall"/>
    /// [src/bflat/ConfigurablePInvokePolicy.cs:L85-91], [src/bflat/ConfigurablePInvokePolicy.cs:L110-135];
    /// entry-point names always match ordinally [src/bflat/ConfigurablePInvokePolicy.cs:L69],
    /// [src/bflat/ConfigurablePInvokePolicy.cs:L160]. <c>build</c> passes <c>typeSystemContext.Target</c>
    /// [src/bflat/BuildCommand.cs:L508] and creates that context from target details whose OS is the type-system
    /// Windows for both the Windows and the UEFI target OS [src/bflat/BuildCommand.cs:L302-306],
    /// [src/bflat/BuildCommand.cs:L339-343]. Assumption: <c>typeSystemContext.Target</c> is the target details given
    /// at construction, and their <c>IsWindows</c> is true for the type-system Windows OS (reason: TargetDetails and
    /// the type-system context are ILCompiler code outside this repository). UEFI builds therefore get the Windows
    /// matching and name variations, but neither the Windows default entries nor <c>WindowsAPIs.txt</c>
    /// [src/bflat/BuildCommand.cs:L490-497]. This file carries the .NET Foundation MIT license header
    /// [src/bflat/ConfigurablePInvokePolicy.cs:L1-2], not bflat's AGPL header, for example
    /// [src/bflat/Program.cs:L1-15].
    /// </remarks>
    class ConfigurablePInvokePolicy : PInvokeILEmitterConfiguration
    {
        private readonly TargetDetails _target;
        private readonly Dictionary<string, HashSet<string>> _directPInvokes;

        /// <summary>
        /// Builds the table of directly bound libraries and entry points from entry-list files and inline entries
        /// [src/bflat/ConfigurablePInvokePolicy.cs:L19-40].
        /// </summary>
        /// <param name="target">The type-system target details [src/bflat/ConfigurablePInvokePolicy.cs:L19]. When
        /// their <c>IsWindows</c> is true, library names compare case-insensitively
        /// [src/bflat/ConfigurablePInvokePolicy.cs:L21] and <see cref="GenerateDirectCall"/> applies the Windows name
        /// variations [src/bflat/ConfigurablePInvokePolicy.cs:L39], [src/bflat/ConfigurablePInvokePolicy.cs:L85-91],
        /// [src/bflat/ConfigurablePInvokePolicy.cs:L110-135]. <c>build</c> passes the target of a type-system context
        /// created for the type-system Windows OS on both Windows and UEFI builds [src/bflat/BuildCommand.cs:L302-306],
        /// [src/bflat/BuildCommand.cs:L339-343], [src/bflat/BuildCommand.cs:L508], so under the assumption stated on
        /// the type both get these Windows rules.</param>
        /// <param name="directPInvokes">Inline entries, each <c>library</c> or <c>library!entry</c>
        /// [src/bflat/ConfigurablePInvokePolicy.cs:L34-37], [src/bflat/ConfigurablePInvokePolicy.cs:L54-77].</param>
        /// <param name="directPInvokeLists">Paths of text files that hold one such entry per line
        /// [src/bflat/ConfigurablePInvokePolicy.cs:L26-32].</param>
        /// <remarks>
        /// The module name <c>*</c> is entered first as fully direct, and no later entry narrows it
        /// [src/bflat/ConfigurablePInvokePolicy.cs:L23-24], [src/bflat/ConfigurablePInvokePolicy.cs:L61-65],
        /// [src/bflat/ConfigurablePInvokePolicy.cs:L76-77]. Each list file is read to its end with
        /// <c>File.ReadLines</c>, in list order and before any inline entry
        /// [src/bflat/ConfigurablePInvokePolicy.cs:L26-37], and the constructor handles no exception
        /// [src/bflat/ConfigurablePInvokePolicy.cs:L19-40]. Assumption: <c>File.ReadLines</c> throws for a missing or
        /// unreadable file, so such a file makes construction throw (reason: <c>File.ReadLines</c> is .NET library
        /// code outside this repository). An entry whose first character is <c>#</c> is a comment; this is checked
        /// before trimming [src/bflat/ConfigurablePInvokePolicy.cs:L44-48]. Entries are then trimmed, and empty ones
        /// are ignored [src/bflat/ConfigurablePInvokePolicy.cs:L48-52]. A <c>library</c> entry makes every entry point
        /// of that library direct and supersedes its <c>library!entry</c> entries, whichever comes first
        /// [src/bflat/ConfigurablePInvokePolicy.cs:L61-65], [src/bflat/ConfigurablePInvokePolicy.cs:L76-77]; otherwise
        /// <c>library!entry</c>, split at its first <c>!</c>, adds one entry point
        /// [src/bflat/ConfigurablePInvokePolicy.cs:L54-73].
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
        /// Reports whether <paramref name="method"/> binds directly to a native symbol and, if so, which symbol
        /// [src/bflat/ConfigurablePInvokePolicy.cs:L142-171].
        /// </summary>
        /// <param name="method">The P/Invoke method whose names are looked up: variations of its metadata module name
        /// in the table [src/bflat/ConfigurablePInvokePolicy.cs:L146-148], and, for a matched library whose entry
        /// points are not all direct [src/bflat/ConfigurablePInvokePolicy.cs:L152-156], candidates of its entry-point
        /// name (the metadata name, else the method name [src/bflat/ConfigurablePInvokePolicy.cs:L150]) among the
        /// entry points listed for that library [src/bflat/ConfigurablePInvokePolicy.cs:L158-160]. Its metadata flags
        /// are not matched: <c>ExactSpelling</c> and <c>CharSet</c> only select, when the target's <c>IsWindows</c> is
        /// true, which entry-point name candidates are generated and in what order
        /// [src/bflat/ConfigurablePInvokePolicy.cs:L108-139], [src/bflat/ConfigurablePInvokePolicy.cs:L158].</param>
        /// <param name="externName">When the method returns <c>true</c>, the native symbol to bind
        /// [src/bflat/ConfigurablePInvokePolicy.cs:L154], [src/bflat/ConfigurablePInvokePolicy.cs:L162]; otherwise
        /// <c>null</c> [src/bflat/ConfigurablePInvokePolicy.cs:L169].</param>
        /// <returns><c>true</c> when a variation of the method's module name is registered and either every entry
        /// point of that library is direct or a variation of the entry-point name is listed for it
        /// [src/bflat/ConfigurablePInvokePolicy.cs:L146-167]; otherwise <c>false</c>
        /// [src/bflat/ConfigurablePInvokePolicy.cs:L169-170].</returns>
        /// <remarks>
        /// Variations of the metadata module name are tried in order, and a registered variation that lists none of
        /// the entry-point variations falls through to the next [src/bflat/ConfigurablePInvokePolicy.cs:L146-167]: the
        /// name itself [src/bflat/ConfigurablePInvokePolicy.cs:L83]; when the target's <c>IsWindows</c> is true, which
        /// for <c>build</c> includes UEFI under the assumption stated on the type, only the name with its trailing
        /// <c>.dll</c> removed, if it ends in <c>.dll</c> in any letter case, so a name without that suffix yields
        /// only the name itself [src/bflat/ConfigurablePInvokePolicy.cs:L83],
        /// [src/bflat/ConfigurablePInvokePolicy.cs:L85-91]; only when <c>IsWindows</c> is false, the name without its
        /// <c>.so</c> suffix (<c>.dylib</c> on Apple targets), without its <c>lib</c> prefix, and without both, each
        /// when the part it removes is present [src/bflat/ConfigurablePInvokePolicy.cs:L92-105]. The entry-point name
        /// is the metadata name, else the method name [src/bflat/ConfigurablePInvokePolicy.cs:L150], and a fully
        /// direct library binds it unchanged [src/bflat/ConfigurablePInvokePolicy.cs:L152-156]. Otherwise, when
        /// <c>IsWindows</c> is true and <c>ExactSpelling</c> is not set, <c>CharSet.Unicode</c> and
        /// <c>CharSet.Auto</c> try the name with a <c>W</c> suffix before the bare name, and every other character
        /// set tries the bare name before the name with an <c>A</c> suffix
        /// [src/bflat/ConfigurablePInvokePolicy.cs:L108-135]; with <c>ExactSpelling</c> set or <c>IsWindows</c>
        /// false, only the bare name is tried [src/bflat/ConfigurablePInvokePolicy.cs:L110],
        /// [src/bflat/ConfigurablePInvokePolicy.cs:L136-139]. The first listed variation is bound
        /// [src/bflat/ConfigurablePInvokePolicy.cs:L158-164].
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
