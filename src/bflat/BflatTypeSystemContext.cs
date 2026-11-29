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
/// The <c>build</c> verb constructs one instance [src/bflat/BuildCommand.cs:L342-343], and only after Roslyn's emit of
/// the program has succeeded: a failed emit returns 1 before it [src/bflat/BuildCommand.cs:L259-271]. This type is the
/// in-memory hand-off from the C# front end to the native compilation engine: Roslyn emits into a
/// <see cref="MemoryStream"/>, and no intermediate IL file is written [src/bflat/BuildCommand.cs:L254-257],
/// [src/bflat/BflatTypeSystemContext.cs:L32-34].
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
    /// <param name="compiledModule">Stream holding the PE image. It must be positioned at its start, because the
    /// mapping is sized to the stream's full length while the copy starts at the current position
    /// [src/bflat/BflatTypeSystemContext.cs:L32-34]; <c>build</c> seeks to the start first
    /// [src/bflat/BuildCommand.cs:L272]. The constructor disposes it once the copy has completed
    /// [src/bflat/BflatTypeSystemContext.cs:L34-35].</param>
    /// <param name="compiledModuleName">Name under which the module is registered, passed as both string arguments of
    /// <c>CacheOpenModule</c> [src/bflat/BflatTypeSystemContext.cs:L45]. <c>build</c> passes the file-name part of its
    /// initial output stem [src/bflat/BuildCommand.cs:L222] and later retrieves the module by this name
    /// [src/bflat/BuildCommand.cs:L412]. The name need not equal the output file's name without its extension: the
    /// <c>lib</c> prefix of a default Linux shared-library file name is added to the output path only
    /// [src/bflat/BuildCommand.cs:L291-298].</param>
    /// <remarks>
    /// The image is copied into an anonymous memory-mapped file [src/bflat/BflatTypeSystemContext.cs:L32-34], and a
    /// read-only view accessor over that mapping [src/bflat/BflatTypeSystemContext.cs:L38] backs a
    /// <see cref="PEReader"/> [src/bflat/BflatTypeSystemContext.cs:L40-41]. An embedded portable PDB is requested from
    /// the image [src/bflat/BflatTypeSystemContext.cs:L43]; <c>build</c> embeds one unless <c>--no-debug-info</c> is
    /// given [src/bflat/BuildCommand.cs:L250-251]. The accessor, not the mapping, is handed to <c>CacheOpenModule</c>
    /// [src/bflat/BflatTypeSystemContext.cs:L45], and the constructor disposes neither
    /// [`git grep -n -E "(accessor|mappedFile)\.Dispose" 5c2a614 -- src/bflat/BflatTypeSystemContext.cs`: no match],
    /// [`git grep -n -E "^\s+.*\busing\b" 5c2a614 -- src/bflat/BflatTypeSystemContext.cs`: no match].
    /// <c>CacheOpenModule</c> is defined outside the repository; the constructor's call is its only mention
    /// [`git grep -n -e CacheOpenModule --and --not -e "CacheOpenModule(compiledModuleName," 5c2a614 -- .`: no match].
    /// Nothing is written to disk by this code [src/bflat/BflatTypeSystemContext.cs:L32-45]; how the .NET runtime backs
    /// the anonymous mapping is outside the repository.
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
