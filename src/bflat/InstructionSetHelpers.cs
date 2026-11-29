// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics.X86;

using ILCompiler;

using Internal.TypeSystem;

using InstructionSet = Internal.JitInterface.InstructionSet;
using CommandLineException = System.Exception;

namespace System.CommandLine
{
    /// <summary>
    /// Parses target-architecture names and configures instruction-set support for compilation [src/bflat/InstructionSetHelpers.cs:L20-315].
    /// </summary>
    /// <remarks>
    /// The file carries the .NET Foundation MIT license header [src/bflat/InstructionSetHelpers.cs:L1-2]. Assumption: these helpers derive from the upstream .NET compiler's command-line helpers (reason: the license header [src/bflat/InstructionSetHelpers.cs:L1-2] and the <c>System.CommandLine</c> namespace [src/bflat/InstructionSetHelpers.cs:L16] point to that origin, but they establish the licensor and the naming only, not the derivation). In this file <c>CommandLineException</c> is an alias of <see cref="System.Exception"/>, so the errors raised under that name are plain <see cref="System.Exception"/> instances [src/bflat/InstructionSetHelpers.cs:L14]. When the <c>build</c> verb reaches instruction-set configuration, which follows a successful C# emit [src/bflat/BuildCommand.cs:L254-271], it calls <see cref="ConfigureInstructionSetSupport"/> once [src/bflat/BuildCommand.cs:L308-311]. An earlier exit ends the invocation without that call, for example an exception during host or target selection [src/bflat/BuildCommand.cs:L170-205]; an exception from compilation creation, such as an unrecognised <c>--langversion</c> value [src/bflat/CommonOptions.cs:L72-74], which <c>build</c> passes to the public <c>ILBuildCommand.CreateCompilation</c> [src/bflat/BuildCommand.cs:L225-234], which forwards it to the private overload [src/bflat/ILBuildCommand.cs:L159-163], which throws when the language version does not parse [src/bflat/ILBuildCommand.cs:L193-196]; or the return of 1 after a failed emit [src/bflat/BuildCommand.cs:L259-271].
    /// </remarks>
    internal static partial class Helpers
    {
        /// <summary>
        /// Maps an architecture name, or the architecture of the current process, to a <see cref="TargetArchitecture"/> [src/bflat/InstructionSetHelpers.cs:L20-46].
        /// </summary>
        /// <param name="token">An architecture name, matched case-insensitively: <c>x86</c>, <c>x64</c>, <c>arm</c> or <c>armel</c>, <c>arm64</c>, or <c>loongarch64</c> [src/bflat/InstructionSetHelpers.cs:L36-44]. Null or empty selects the architecture of the current process [src/bflat/InstructionSetHelpers.cs:L22-32].</param>
        /// <returns>The matching <see cref="TargetArchitecture"/>: X86, X64, ARM, ARM64 or LoongArch64 [src/bflat/InstructionSetHelpers.cs:L24-30], [src/bflat/InstructionSetHelpers.cs:L36-42].</returns>
        /// <exception cref="System.NotImplementedException"><paramref name="token"/> is null or empty and the process architecture is none of X86, X64, Arm, Arm64 and LoongArch64 [src/bflat/InstructionSetHelpers.cs:L26-31].</exception>
        /// <exception cref="System.Exception"><paramref name="token"/> is neither null nor empty and names none of the accepted architectures [src/bflat/InstructionSetHelpers.cs:L36-43].</exception>
        /// <remarks>
        /// <c>build</c> parses <c>--arch</c> itself [src/bflat/BuildCommand.cs:L184-194]. <see cref="ConfigureInstructionSetSupport"/> calls this method with <c>null</c> to compare the process architecture with the target architecture for <c>native</c> [src/bflat/InstructionSetHelpers.cs:L78-85].
        /// </remarks>
        public static TargetArchitecture GetTargetArchitecture(string token)
        {
            if (string.IsNullOrEmpty(token))
            {
                return RuntimeInformation.ProcessArchitecture switch
                {
                    Architecture.X86 => TargetArchitecture.X86,
                    Architecture.X64 => TargetArchitecture.X64,
                    Architecture.Arm => TargetArchitecture.ARM,
                    Architecture.Arm64 => TargetArchitecture.ARM64,
                    Architecture.LoongArch64 => TargetArchitecture.LoongArch64,
                    _ => throw new NotImplementedException()
                };
            }
            else
            {
                return token.ToLowerInvariant() switch
                {
                    "x86" => TargetArchitecture.X86,
                    "x64" => TargetArchitecture.X64,
                    "arm" or "armel" => TargetArchitecture.ARM,
                    "arm64" => TargetArchitecture.ARM64,
                    "loongarch64" => TargetArchitecture.LoongArch64,
                    _ => throw new CommandLineException($"Target architecture '{token}' is not supported")
                };
            }
        }

        /// <summary>
        /// Computes the supported, unsupported and optimistic instruction sets for <paramref name="targetArchitecture"/> from an instruction-set specification [src/bflat/InstructionSetHelpers.cs:L201-203], [src/bflat/InstructionSetHelpers.cs:L274-277].
        /// </summary>
        /// <param name="instructionSet">The instruction-set specification; <c>build</c> passes the <c>-m</c> value [src/bflat/BuildCommand.cs:L76-79], [src/bflat/BuildCommand.cs:L308-309]. Exactly <c>native</c> selects the instruction sets of the host CPU [src/bflat/InstructionSetHelpers.cs:L78-96]. Any other non-null value is a comma-separated list whose entries are trimmed, read as additions unless prefixed with <c>-</c> (remove), with <c>+</c> (add) optional, and applied in order [src/bflat/InstructionSetHelpers.cs:L147-185]; an empty string, or an entry that is empty or only whitespace, such as the middle entry of <c>a,,b</c>, raises the <paramref name="mustNotBeMessage"/> error before any entry is applied [src/bflat/InstructionSetHelpers.cs:L150-170]. <c>null</c> means no explicit list: the supported set is computed from the baseline alone [src/bflat/InstructionSetHelpers.cs:L147], [src/bflat/InstructionSetHelpers.cs:L201], and optimistic expansion stays enabled unless <paramref name="optimizingForSize"/> is <c>true</c> [src/bflat/InstructionSetHelpers.cs:L74], [src/bflat/InstructionSetHelpers.cs:L213-271].</param>
        /// <param name="maxVectorTBitWidth">Maximum <c>Vector&lt;T&gt;</c> width in bits that the method passes to the instruction-set builder; the supported set is always computed with the value passed [src/bflat/InstructionSetHelpers.cs:L201], and <c>build</c> passes 0 [src/bflat/BuildCommand.cs:L309]. The optimistic set is computed with the same value [src/bflat/InstructionSetHelpers.cs:L274], except when optimistic expansion on x86 or x64 finds AVX without AVX2 in the supported set: that branch sets 128 bits for the optimistic calculation whatever value was passed [src/bflat/InstructionSetHelpers.cs:L213], [src/bflat/InstructionSetHelpers.cs:L230-245].</param>
        /// <param name="isVectorTOptimistic">When <c>true</c>, the supported set is computed with the builder's <c>skipAddingVectorT</c> argument set, which the source comment describes as keeping <c>Vector&lt;T&gt;</c> to the optimistic set only [src/bflat/InstructionSetHelpers.cs:L188-201]; the optimistic set is always computed without that skip [src/bflat/InstructionSetHelpers.cs:L273-274]. <c>build</c> passes <c>false</c> [src/bflat/BuildCommand.cs:L309].</param>
        /// <param name="targetArchitecture">The architecture to compile for. It selects the baseline [src/bflat/InstructionSetHelpers.cs:L53-69] and the optimistic candidates [src/bflat/InstructionSetHelpers.cs:L213-271], and for <c>native</c> it must equal the process architecture [src/bflat/InstructionSetHelpers.cs:L83-85].</param>
        /// <param name="targetOS">The type-system target OS. On ARM64, <c>OSX</c> selects the <c>apple-m1</c> baseline and every other value <c>neon</c> [src/bflat/InstructionSetHelpers.cs:L58-68]; <c>build</c> passes <c>Windows</c>, also for UEFI targets, or <c>Linux</c> [src/bflat/BuildCommand.cs:L302-306].</param>
        /// <param name="mustNotBeMessage">Composite format string for the error raised when an entry is empty [src/bflat/InstructionSetHelpers.cs:L157-158] or the builder does not accept the addition [src/bflat/InstructionSetHelpers.cs:L177-178] or removal [src/bflat/InstructionSetHelpers.cs:L182-183] it names; <c>{0}</c> receives the entry's name without its <c>+</c> or <c>-</c> prefix [src/bflat/InstructionSetHelpers.cs:L170-183], or an empty string for an empty entry [src/bflat/InstructionSetHelpers.cs:L157-158].</param>
        /// <param name="invalidImplicationMessage">Composite format string for the error raised when the builder rejects an implication of the supported set; <c>{0}</c> receives the specified instruction set and <c>{1}</c> the implied one [src/bflat/InstructionSetHelpers.cs:L201-203].</param>
        /// <param name="logger">Receives up to two messages on the <c>native</c> path, each written only when its <c>IsVerbose</c> is <c>true</c>: the expanded instruction set, on every architecture [src/bflat/InstructionSetHelpers.cs:L144-145], and <c>Vector512 is throttled</c>, only on x86 and x64 targets and only when the CPU is detected as throttling 512-bit vectors [src/bflat/InstructionSetHelpers.cs:L98-141].</param>
        /// <param name="optimizingForSize">When <c>true</c>, disables optimistic expansion [src/bflat/InstructionSetHelpers.cs:L74], [src/bflat/InstructionSetHelpers.cs:L213], [src/bflat/InstructionSetHelpers.cs:L262]; <c>build</c> passes <c>true</c> for <c>-Os</c> [src/bflat/BuildCommand.cs:L153-158], [src/bflat/BuildCommand.cs:L311].</param>
        /// <returns>An <see cref="InstructionSetSupport"/> built from the supported, unsupported and optimistic sets, the non-specifiable sets of <paramref name="targetArchitecture"/> and the architecture itself [src/bflat/InstructionSetHelpers.cs:L310-314].</returns>
        /// <exception cref="System.Exception"><paramref name="instructionSet"/> is <c>native</c> and <paramref name="targetArchitecture"/> differs from the process architecture [src/bflat/InstructionSetHelpers.cs:L83-85]; an entry is empty [src/bflat/InstructionSetHelpers.cs:L157-158] or names an instruction set whose addition [src/bflat/InstructionSetHelpers.cs:L177-178] or removal [src/bflat/InstructionSetHelpers.cs:L182-183] the builder does not accept; or the builder rejects an implication of the supported set [src/bflat/InstructionSetHelpers.cs:L201-203].</exception>
        /// <exception cref="System.NotSupportedException">The builder rejects an implication while computing the optimistic set [src/bflat/InstructionSetHelpers.cs:L274-275].</exception>
        /// <exception cref="System.NotImplementedException"><paramref name="instructionSet"/> is <c>native</c> and the process architecture is one that <see cref="GetTargetArchitecture"/> cannot map, through its call with <c>null</c> [src/bflat/InstructionSetHelpers.cs:L83], [src/bflat/InstructionSetHelpers.cs:L31].</exception>
        /// <remarks>
        /// The supported set starts from the baseline: <c>base</c> on x86 and x64, <c>apple-m1</c> or <c>neon</c> on ARM64, and none on other architectures [src/bflat/InstructionSetHelpers.cs:L53-69]. Explicit entries are then normalised and added or removed in order [src/bflat/InstructionSetHelpers.cs:L149-185].
        /// For <c>native</c>, optimistic expansion is disabled [src/bflat/InstructionSetHelpers.cs:L78-81]. After the architecture check [src/bflat/InstructionSetHelpers.cs:L83-85], the method builds the library name <c>jitinterface_&lt;arch&gt;</c> from the process architecture in lowercase [src/bflat/InstructionSetHelpers.cs:L88] and passes that name, not a path, to <c>NativeLibrary.Load</c> with the executing assembly and the <c>DllImportSearchPath.ApplicationDirectory</c> search policy [src/bflat/InstructionSetHelpers.cs:L89]. Assumption: the runtime resolves that name to a library in the directory of the running bflat application (reason: how <c>NativeLibrary.Load</c> applies a name and a search policy is .NET runtime behaviour, not repository code). The method then calls the library's <c>JitGetProcessorFeatures</c> export and adds the processor features it returns to the builder through <c>HardwareIntrinsicHelpers.AddRuntimeRequiredIsaFlagsToBuilder</c> [src/bflat/InstructionSetHelpers.cs:L93-96]. Neither the load nor the export lookup is guarded [src/bflat/InstructionSetHelpers.cs:L88-96].
        /// On x86 and x64 targets under <c>native</c>, the method reads the CPU identification and treats a GenuineIntel CPU of family 6 with extended model 5 and model 5, or extended model 6 and model 6, as throttling 512-bit vectors [src/bflat/InstructionSetHelpers.cs:L98-138]. When that detection holds and the logger is verbose, the method logs <c>Vector512 is throttled</c> [src/bflat/InstructionSetHelpers.cs:L140-141], whether or not the adjustment that follows applies [src/bflat/InstructionSetHelpers.cs:L279-282]. That adjustment additionally requires AVX-512 in the supported set: that set then gains the virtual <c>Vector256</c> instruction set, which the source comment describes as passing a 256-bit preferred vector width to the JIT [src/bflat/InstructionSetHelpers.cs:L279-294], and a 512-bit <c>Vector&lt;T&gt;</c> is replaced by a 256-bit one in the supported and optimistic sets [src/bflat/InstructionSetHelpers.cs:L296-306]. Separately, on the <c>native</c> path for every architecture, a verbose logger receives the expanded instruction set [src/bflat/InstructionSetHelpers.cs:L144-145].
        /// The optimistic set starts from a copy of the builder that produced the supported set [src/bflat/InstructionSetHelpers.cs:L210]. Unless <paramref name="optimizingForSize"/> is <c>true</c> or <c>native</c> is used [src/bflat/InstructionSetHelpers.cs:L74-81], it adds a fixed list of optimistic candidate extensions on x86 and x64 [src/bflat/InstructionSetHelpers.cs:L213-224] and on ARM64 [src/bflat/InstructionSetHelpers.cs:L262-271]; on x86 and x64 it adds further VEX-encoded extensions when AVX is in the supported set [src/bflat/InstructionSetHelpers.cs:L226-237] and AVX-512, AVX10 and other 512-bit extensions when AVX-512 is in the supported set [src/bflat/InstructionSetHelpers.cs:L248-258]. The optimistic set is then made to contain the supported set and to exclude the unsupported set [src/bflat/InstructionSetHelpers.cs:L276-277], before the throttling adjustment above [src/bflat/InstructionSetHelpers.cs:L279-307].
        /// </remarks>
        public static InstructionSetSupport ConfigureInstructionSetSupport(string instructionSet, int maxVectorTBitWidth, bool isVectorTOptimistic, TargetArchitecture targetArchitecture, Internal.TypeSystem.TargetOS targetOS,
            string mustNotBeMessage, string invalidImplicationMessage, Logger logger, bool optimizingForSize = false)
        {
            InstructionSetSupportBuilder instructionSetSupportBuilder = new(targetArchitecture);

            // Ready to run images are built with certain instruction set baselines
            if ((targetArchitecture == TargetArchitecture.X86) || (targetArchitecture == TargetArchitecture.X64))
            {
                instructionSetSupportBuilder.AddSupportedInstructionSet("base");
            }
            else if (targetArchitecture == TargetArchitecture.ARM64)
            {
                if (targetOS == Internal.TypeSystem.TargetOS.OSX)
                {
                    // For osx-arm64 we know that apple-m1 is a baseline
                    instructionSetSupportBuilder.AddSupportedInstructionSet("apple-m1");
                }
                else
                {
                    instructionSetSupportBuilder.AddSupportedInstructionSet("neon");
                }
            }

            // Whether to allow optimistically expanding the instruction sets beyond what was specified.
            // We seed this from optimizingForSize - if we're size-optimizing, we don't want to unnecessarily
            // compile both branches of IsSupported checks.
            bool allowOptimistic = !optimizingForSize;

            bool throttleAvx512 = false;

            if (instructionSet == "native")
            {
                // We're compiling for a specific chip
                allowOptimistic = false;

                if (GetTargetArchitecture(null) != targetArchitecture)
                {
                    throw new CommandLineException("Instruction set 'native' not supported when cross-compiling to a different architecture.");
                }

                string jitInterfaceLibrary = "jitinterface_" + RuntimeInformation.ProcessArchitecture.ToString().ToLowerInvariant();
                nint libHandle = NativeLibrary.Load(jitInterfaceLibrary, System.Reflection.Assembly.GetExecutingAssembly(), DllImportSearchPath.ApplicationDirectory);
                int cpuFeatures;
                unsafe
                {
                    var getCpuFeatures = (delegate* unmanaged<int>)NativeLibrary.GetExport(libHandle, "JitGetProcessorFeatures");
                    cpuFeatures = getCpuFeatures();
                }
                HardwareIntrinsicHelpers.AddRuntimeRequiredIsaFlagsToBuilder(instructionSetSupportBuilder, cpuFeatures);

                if (targetArchitecture is TargetArchitecture.X64 or TargetArchitecture.X86)
                {
                    // Some architectures can experience frequency throttling when executing
                    // 512-bit width instructions. To account for this we set the
                    // default preferred vector width to 256-bits in some scenarios.
                    (int Eax, int Ebx, int Ecx, int Edx) cpuidInfo = X86Base.CpuId(0, 0);
                    bool isGenuineIntel = (cpuidInfo.Ebx == 0x756E6547) && // Genu
                                          (cpuidInfo.Edx == 0x49656E69) && // ineI
                                          (cpuidInfo.Ecx == 0x6C65746E);   // ntel
                    if (isGenuineIntel)
                    {
                        cpuidInfo = X86Base.CpuId(1, 0);
                        Debug.Assert((cpuidInfo.Edx & (1 << 15)) != 0); // CMOV
                        int model = (cpuidInfo.Eax >> 4) & 0xF;
                        int family = (cpuidInfo.Eax >> 8) & 0xF;
                        int extendedModel = (cpuidInfo.Eax >> 16) & 0xF;

                        if (family == 0x06)
                        {
                            if (extendedModel == 0x05)
                            {
                                if (model == 0x05)
                                {
                                    // * Skylake (Server)
                                    // * Cascade Lake
                                    // * Cooper Lake

                                    throttleAvx512 = true;
                                }
                            }
                            else if (extendedModel == 0x06)
                            {
                                if (model == 0x06)
                                {
                                    // * Cannon Lake

                                    throttleAvx512 = true;
                                }
                            }
                        }
                    }

                    if (throttleAvx512 && logger.IsVerbose)
                        logger.LogMessage("Vector512 is throttled");
                }

                if (logger.IsVerbose)
                    logger.LogMessage($"The 'native' instruction set expanded to {instructionSetSupportBuilder}");
            }
            else if (instructionSet != null)
            {
                List<string> instructionSetParams = new List<string>();
                string[] instructionSetParamsInput = instructionSet.Split(',');

                // Normalize instruction set format to include implied +.
                for (int i = 0; i < instructionSetParamsInput.Length; i++)
                {
                    instructionSet = instructionSetParamsInput[i].Trim();

                    if (string.IsNullOrEmpty(instructionSet))
                        throw new CommandLineException(string.Format(mustNotBeMessage, ""));

                    char firstChar = instructionSet[0];

                    if ((firstChar != '+') && (firstChar != '-'))
                    {
                        instructionSet = "+" + instructionSet;
                    }

                    instructionSetParams.Add(instructionSet);
                }

                foreach (string instructionSetSpecifier in instructionSetParams)
                {
                    instructionSet = instructionSetSpecifier.Substring(1);

                    bool enabled = instructionSetSpecifier[0] == '+' ? true : false;
                    if (enabled)
                    {
                        if (!instructionSetSupportBuilder.AddSupportedInstructionSet(instructionSet))
                            throw new CommandLineException(string.Format(mustNotBeMessage, instructionSet));
                    }
                    else
                    {
                        if (!instructionSetSupportBuilder.RemoveInstructionSetSupport(instructionSet))
                            throw new CommandLineException(string.Format(mustNotBeMessage, instructionSet));
                    }
                }
            }

            // When we are in a fully AOT scenario, such as NativeAOT, then Vector<T>
            // can be directly part of the supported ISAs. This is because we are targeting
            // an exact machine and we won't have any risk of a more capable machine supporting
            // a larger Vector<T> and needing to invalidate any methods pre-compiled targeting
            // smaller sizes.
            //
            // However, when we are in a partial AOT scenario, such as Crossgen2, then
            // Vector<T> must only appear in the optimistic set since the size supported
            // by the pre-compiled code may be smaller (or larger) than what is actually
            // supported at runtime.

            bool skipAddingVectorT = isVectorTOptimistic;

            instructionSetSupportBuilder.ComputeInstructionSetFlags(maxVectorTBitWidth, skipAddingVectorT, out var supportedInstructionSet, out var unsupportedInstructionSet,
                (string specifiedInstructionSet, string impliedInstructionSet) =>
                    throw new CommandLineException(string.Format(invalidImplicationMessage, specifiedInstructionSet, impliedInstructionSet)));

            // Due to expansion by implication, the optimistic set is most often a pure superset of the supported set
            //
            // However, there are some gaps in cases like Arm64 neon where none of the optimistic sets imply it. Likewise,
            // the optimistic set would be missing the explicitly unsupported sets. So we effectively clone the list and
            // tack on the additional optimistic bits after. This ensures the optimistic set remains an accurate superset
            InstructionSetSupportBuilder optimisticInstructionSetSupportBuilder = new InstructionSetSupportBuilder(instructionSetSupportBuilder);

            // Optimistically assume some instruction sets are present.
            if (allowOptimistic && targetArchitecture is TargetArchitecture.X86 or TargetArchitecture.X64)
            {
                // We set these hardware features as opportunistically enabled as most of hardware in the wild supports them.
                // Note that we do not indicate support for AVX, or any other instruction set which uses the VEX encodings as
                // the presence of those makes otherwise acceptable code be unusable on hardware which does not support VEX encodings.
                //
                optimisticInstructionSetSupportBuilder.AddSupportedInstructionSet("sse42");
                optimisticInstructionSetSupportBuilder.AddSupportedInstructionSet("aes");
                optimisticInstructionSetSupportBuilder.AddSupportedInstructionSet("gfni");
                optimisticInstructionSetSupportBuilder.AddSupportedInstructionSet("sha");
                optimisticInstructionSetSupportBuilder.AddSupportedInstructionSet("waitpkg");
                optimisticInstructionSetSupportBuilder.AddSupportedInstructionSet("x86serialize");

                // If AVX was enabled, we can opportunistically enable instruction sets which use the VEX encodings
                Debug.Assert(InstructionSet.X64_AVX == InstructionSet.X86_AVX);
                Debug.Assert(InstructionSet.X64_AVX2 == InstructionSet.X86_AVX2);

                if (supportedInstructionSet.HasInstructionSet(InstructionSet.X64_AVX))
                {
                    optimisticInstructionSetSupportBuilder.AddSupportedInstructionSet("avx2");
                    optimisticInstructionSetSupportBuilder.AddSupportedInstructionSet("avxifma");
                    optimisticInstructionSetSupportBuilder.AddSupportedInstructionSet("avxvnni");
                    optimisticInstructionSetSupportBuilder.AddSupportedInstructionSet("avxvnniint");
                    optimisticInstructionSetSupportBuilder.AddSupportedInstructionSet("aes_v256");
                    optimisticInstructionSetSupportBuilder.AddSupportedInstructionSet("gfni_v256");

                    // If AVX2 is not in the supported set, we need to restrict the optimistic Vector<T> size, because
                    // 256-bit Vector<T> cannot be fully accelerated based on AVX2 being in the optimistic set only.

                    if (!supportedInstructionSet.HasInstructionSet(InstructionSet.X64_AVX2))
                    {
                        maxVectorTBitWidth = 128;
                    }
                }

                Debug.Assert(InstructionSet.X64_AVX512 == InstructionSet.X86_AVX512);
                if (supportedInstructionSet.HasInstructionSet(InstructionSet.X64_AVX512))
                {
                    optimisticInstructionSetSupportBuilder.AddSupportedInstructionSet("avx512v2");
                    optimisticInstructionSetSupportBuilder.AddSupportedInstructionSet("avx512v3");
                    optimisticInstructionSetSupportBuilder.AddSupportedInstructionSet("avx10v1");
                    optimisticInstructionSetSupportBuilder.AddSupportedInstructionSet("avx10v2");
                    optimisticInstructionSetSupportBuilder.AddSupportedInstructionSet("avxvnniint_v512");
                    optimisticInstructionSetSupportBuilder.AddSupportedInstructionSet("avx512vp2intersect");
                    optimisticInstructionSetSupportBuilder.AddSupportedInstructionSet("aes_v512");
                    optimisticInstructionSetSupportBuilder.AddSupportedInstructionSet("gfni_v512");

                }
            }
            else if (allowOptimistic && targetArchitecture is TargetArchitecture.ARM64)
            {
                optimisticInstructionSetSupportBuilder.AddSupportedInstructionSet("aes");
                optimisticInstructionSetSupportBuilder.AddSupportedInstructionSet("crc");
                optimisticInstructionSetSupportBuilder.AddSupportedInstructionSet("sha1");
                optimisticInstructionSetSupportBuilder.AddSupportedInstructionSet("sha2");
                optimisticInstructionSetSupportBuilder.AddSupportedInstructionSet("lse");
                optimisticInstructionSetSupportBuilder.AddSupportedInstructionSet("dotprod");
                optimisticInstructionSetSupportBuilder.AddSupportedInstructionSet("rdma");
            }

            // Vector<T> can always be part of the optimistic set, we only want to optionally exclude it from the supported set
            optimisticInstructionSetSupportBuilder.ComputeInstructionSetFlags(maxVectorTBitWidth, skipAddingVectorT: false, out var optimisticInstructionSet, out _,
                (string specifiedInstructionSet, string impliedInstructionSet) => throw new NotSupportedException());
            optimisticInstructionSet.Remove(unsupportedInstructionSet);
            optimisticInstructionSet.Add(supportedInstructionSet);

            if (throttleAvx512)
            {
                Debug.Assert(InstructionSet.X86_AVX512 == InstructionSet.X64_AVX512);
                if (supportedInstructionSet.HasInstructionSet(InstructionSet.X86_AVX512))
                {
                    Debug.Assert(InstructionSet.X86_Vector256 == InstructionSet.X64_Vector256);
                    Debug.Assert(InstructionSet.X86_VectorT256 == InstructionSet.X64_VectorT256);
                    Debug.Assert(InstructionSet.X86_VectorT512 == InstructionSet.X64_VectorT512);

                    // AVX-512 is supported, but we are compiling specifically for hardware that has a performance penalty for
                    // using 512-bit ops. We want to tell JIT not to consider Vector512 to be hardware accelerated, which we do
                    // by passing a PreferredVectorBitWidth value, in the form of a virtual vector ISA of the appropriate size.
                    //
                    // If we are downgrading the max accelerated vector size, we also need to downgrade Vector<T> size.

                    supportedInstructionSet.AddInstructionSet(InstructionSet.X86_Vector256);

                    if (supportedInstructionSet.HasInstructionSet(InstructionSet.X86_VectorT512))
                    {
                        supportedInstructionSet.RemoveInstructionSet(InstructionSet.X86_VectorT512);
                        supportedInstructionSet.AddInstructionSet(InstructionSet.X86_VectorT256);
                    }

                    if (optimisticInstructionSet.HasInstructionSet(InstructionSet.X86_VectorT512))
                    {
                        optimisticInstructionSet.RemoveInstructionSet(InstructionSet.X86_VectorT512);
                        optimisticInstructionSet.AddInstructionSet(InstructionSet.X86_VectorT256);
                    }
                }
            }

            return new InstructionSetSupport(supportedInstructionSet,
                unsupportedInstructionSet,
                optimisticInstructionSet,
                InstructionSetSupportBuilder.GetNonSpecifiableInstructionSetsForArch(targetArchitecture),
                targetArchitecture);
        }
    }
}
