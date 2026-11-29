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
/// The <c>build</c> verb creates one instance per invocation [src/bflat/BuildCommand.cs:L342-343], after Roslyn has
/// emitted the program into a <see cref="MemoryStream"/> [src/bflat/BuildCommand.cs:L254-257]. This is the in-memory
/// hand-off between the C# front end and the native compilation engine: no intermediate IL file is written to disk.
/// </remarks>
class BflatTypeSystemContext : CompilerTypeSystemContext
{
    /// <summary>
    /// Maps the emitted PE image into memory and registers it as the compiled module under <paramref name="compiledModuleName"/>.
    /// </summary>
    /// <param name="details">Target architecture, operating system, ABI and SIMD vector length; <c>build</c> passes the
    /// NativeAOT ABI [src/bflat/BuildCommand.cs:L339-341].</param>
    /// <param name="genericsMode">Shared-generics mode passed to the base context; <c>build</c> passes
    /// <c>SharedGenericsMode.CanonicalReferenceTypes</c> [src/bflat/BuildCommand.cs:L337].</param>
    /// <param name="delegateFeatures">Delegate features passed to the base context; <c>build</c> passes all features only when
    /// reflection is supported, otherwise none [src/bflat/BuildCommand.cs:L331], [src/bflat/BuildCommand.cs:L343].</param>
    /// <param name="compiledModule">Stream holding the PE image, with an embedded PDB unless <c>--no-debug-info</c> is given
    /// [src/bflat/BuildCommand.cs:L250-251]. It must be positioned at its start, because the mapping is sized to the stream's
    /// full length while the copy starts at the current position; <c>build</c> seeks to the start first
    /// [src/bflat/BuildCommand.cs:L272]. The constructor disposes it.</param>
    /// <param name="compiledModuleName">Name under which the module is cached, passed as both string arguments of
    /// <c>CacheOpenModule</c>; <c>build</c> passes the output file name without its suffix [src/bflat/BuildCommand.cs:L222]
    /// and later retrieves the module by this simple name [src/bflat/BuildCommand.cs:L412].</param>
    /// <remarks>
    /// The image is copied into an anonymous memory-mapped file, then the stream and the view stream used for the copy are
    /// disposed. A read-only view accessor over the whole mapping backs a <see cref="PEReader"/>, an embedded portable PDB is
    /// requested with <c>PortablePdbSymbolReader.TryOpenEmbedded</c>, and the resulting module is cached together with the
    /// view accessor. Neither the accessor nor the mapping is disposed here; their lifetime is left to the base context, which
    /// is ILCompiler code outside this repository. Nothing is written to disk.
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
