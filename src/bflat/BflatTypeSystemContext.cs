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

using System.IO;
using System.IO.MemoryMappedFiles;
using System.Reflection.PortableExecutable;

using Internal.IL;
using Internal.TypeSystem;
using Internal.TypeSystem.Ecma;

using ILCompiler;

/// <summary>
/// Compiler type-system context that serves the IL module emitted by Roslyn from memory as the compilation's compiled module.
/// </summary>
/// <remarks>
/// The <c>build</c> verb constructs one instance [src/bflat/BuildCommand.cs:L342-343] only when it reaches the native
/// type-system hand-off: after Roslyn's emit of the program into a <see cref="MemoryStream"/> has succeeded
/// [src/bflat/BuildCommand.cs:L254-257], since a failed emit returns 1 first [src/bflat/BuildCommand.cs:L259-271], and
/// after instruction-set configuration has returned [src/bflat/BuildCommand.cs:L308-311], which can throw for
/// unsupported instruction sets [src/bflat/InstructionSetHelpers.cs:L85],
/// [src/bflat/InstructionSetHelpers.cs:L158-203], [src/bflat/InstructionSetHelpers.cs:L275]. This is the in-memory
/// hand-off between the C# front end and the native compilation engine: no intermediate IL file is written to disk
/// [src/bflat/BuildCommand.cs:L254-257], [src/bflat/BflatTypeSystemContext.cs:L32-34].
/// </remarks>
class BflatTypeSystemContext : CompilerTypeSystemContext
{
    /// <summary>
    /// Maps the emitted PE image into memory and registers it as the compiled module under
    /// <paramref name="compiledModuleName"/> [src/bflat/BflatTypeSystemContext.cs:L32-45].
    /// </summary>
    /// <param name="details">Target architecture, operating system, ABI and SIMD vector length; <c>build</c> passes the
    /// NativeAOT ABI [src/bflat/BuildCommand.cs:L339-341].</param>
    /// <param name="genericsMode">Shared-generics mode passed to the base context
    /// [src/bflat/BflatTypeSystemContext.cs:L30]; <c>build</c> passes <c>SharedGenericsMode.CanonicalReferenceTypes</c>
    /// [src/bflat/BuildCommand.cs:L337].</param>
    /// <param name="delegateFeatures">Delegate features passed to the base context
    /// [src/bflat/BflatTypeSystemContext.cs:L30]; <c>build</c> passes all features only when reflection is supported,
    /// otherwise none [src/bflat/BuildCommand.cs:L331], [src/bflat/BuildCommand.cs:L343].</param>
    /// <param name="compiledModule">Stream holding the PE image, with an embedded PDB unless <c>--no-debug-info</c> is
    /// given [src/bflat/BuildCommand.cs:L250-251]. It must be positioned at its start, because the mapping is sized to
    /// the stream's full length while the copy starts at the current position
    /// [src/bflat/BflatTypeSystemContext.cs:L32-34]; <c>build</c> seeks to the start first
    /// [src/bflat/BuildCommand.cs:L272]. The constructor disposes it only after a successful copy
    /// [src/bflat/BflatTypeSystemContext.cs:L34-35].</param>
    /// <param name="compiledModuleName">Name under which the module is cached, passed as both string arguments of
    /// <c>CacheOpenModule</c> [src/bflat/BflatTypeSystemContext.cs:L45]. <c>build</c> passes the file-name part of its
    /// initial output stem [src/bflat/BuildCommand.cs:L222]: the <c>-o</c> file name without its extension, or without
    /// <c>-o</c> the first input file named on the command line, without its extension, else the current directory's
    /// name [src/bflat/BuildCommand.cs:L165], [src/bflat/BuildCommand.cs:L209-212],
    /// [src/bflat/CommonOptions.cs:L76-87]. The <c>lib</c> prefix of a default Linux shared-library file name is added
    /// later to the output path only [src/bflat/BuildCommand.cs:L291-298], so this name need not equal the final output
    /// file's name without its extension; <c>build</c> later retrieves the module by this simple name
    /// [src/bflat/BuildCommand.cs:L412].</param>
    /// <remarks>
    /// The image is copied into an anonymous memory-mapped file [src/bflat/BflatTypeSystemContext.cs:L32-34]. Only
    /// after the copy returns are the stream and the view stream used for it disposed
    /// [src/bflat/BflatTypeSystemContext.cs:L34-36]; an earlier exception leaves them undisposed by this code. A
    /// read-only view accessor over the whole mapping [src/bflat/BflatTypeSystemContext.cs:L38] backs a
    /// <see cref="PEReader"/> [src/bflat/BflatTypeSystemContext.cs:L40-41], an embedded portable PDB is requested with
    /// <c>PortablePdbSymbolReader.TryOpenEmbedded</c> [src/bflat/BflatTypeSystemContext.cs:L43], and the resulting
    /// module is passed to <c>CacheOpenModule</c> with the view accessor but not the mapping
    /// [src/bflat/BflatTypeSystemContext.cs:L45]. The constructor disposes neither the accessor nor the mapping: it
    /// calls <c>Dispose</c> on neither
    /// [`git grep -n -E "(accessor|mappedFile)\.Dispose" 5c2a614 -- src/bflat/BflatTypeSystemContext.cs`: no match] and
    /// declares no <c>using</c> resource
    /// [`git grep -n -E "^\s+.*\busing\b" 5c2a614 -- src/bflat/BflatTypeSystemContext.cs`: no match].
    /// <c>CacheOpenModule</c> is not defined in this repository, where the constructor's call is its only mention
    /// [`git grep -n -e CacheOpenModule --and --not -e "CacheOpenModule(compiledModuleName," 5c2a614`: no match], so
    /// what becomes of the accessor afterwards is not established here. Nothing is written to disk
    /// [src/bflat/BflatTypeSystemContext.cs:L32-45].
    /// </remarks>
    public unsafe BflatTypeSystemContext(TargetDetails details, SharedGenericsMode genericsMode, DelegateFeature delegateFeatures, MemoryStream compiledModule, string compiledModuleName)
        : base(details, genericsMode, delegateFeatures)
    {
        var mappedFile = MemoryMappedFile.CreateNew(mapName: null, compiledModule.Length);
        var vs = mappedFile.CreateViewStream();
        compiledModule.CopyTo(vs);
        compiledModule.Dispose();
        vs.Dispose();

        var accessor = mappedFile.CreateViewAccessor(0, 0, MemoryMappedFileAccess.Read);

        var safeBuffer = accessor.SafeMemoryMappedViewHandle;
        var peReader = new PEReader((byte*)safeBuffer.DangerousGetHandle(), (int)safeBuffer.ByteLength);

        var pdbReader = PortablePdbSymbolReader.TryOpenEmbedded(peReader, GetMetadataStringDecoder());

        CacheOpenModule(compiledModuleName, compiledModuleName, EcmaModule.Create(this, peReader, null, pdbReader), accessor);
    }
}
