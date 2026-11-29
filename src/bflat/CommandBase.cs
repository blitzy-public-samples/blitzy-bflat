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

using System.CommandLine.Invocation;
using System.CommandLine.Parsing;
using System.Threading.Tasks;

/// <summary>
/// Synchronous base for bflat's verb handlers: adapts System.CommandLine's <see cref="ICommandHandler"/> to one <see cref="Handle"/> method that returns the process exit code [src/bflat/CommandBase.cs:L21-25].
/// </summary>
/// <remarks>
/// Template method: the <c>build</c> verb [src/bflat/BuildCommand.cs:L41] and the <c>build-il</c> verb [src/bflat/ILBuildCommand.cs:L34] derive from this type and implement <see cref="Handle"/>.
/// Both invocation entry points forward to <see cref="Handle"/> on the calling thread [src/bflat/CommandBase.cs:L23-24]; no asynchronous work is done.
/// </remarks>
internal abstract class CommandBase : ICommandHandler
{
    /// <summary>
    /// Runs the verb synchronously and wraps its exit code in a completed task [src/bflat/CommandBase.cs:L23].
    /// </summary>
    /// <param name="context">The invocation context whose parse result is passed to <see cref="Handle"/> [src/bflat/CommandBase.cs:L23].</param>
    /// <returns>An already completed <see cref="Task{TResult}"/> whose result is the exit code <see cref="Handle"/> returned [src/bflat/CommandBase.cs:L23].</returns>
    /// <exception cref="System.NotImplementedException">Thrown when the verb's handler throws it: <c>build</c> on a host OS other than Windows or Linux [src/bflat/BuildCommand.cs:L176].</exception>
    /// <exception cref="System.Runtime.CompilerServices.SwitchExpressionException">Thrown when the verb's handler throws it: <c>build</c> on a host architecture other than x64 or arm64, which has no switch arm [src/bflat/BuildCommand.cs:L178-182].</exception>
    /// <exception cref="System.Exception">Thrown when the verb's handler throws it: <c>build</c> with an unsupported <c>--arch</c> [src/bflat/BuildCommand.cs:L192] or <c>--os</c> [src/bflat/BuildCommand.cs:L203], or an <c>-m</c> instruction set that cannot be configured [src/bflat/InstructionSetHelpers.cs:L85], [src/bflat/InstructionSetHelpers.cs:L158-203]; either verb with an unrecognised <c>--langversion</c> [src/bflat/ILBuildCommand.cs:L193-196].</exception>
    /// <exception cref="System.NotSupportedException">Thrown when the verb's handler throws it: <c>build</c> when computing the optimistic instruction set meets an invalid implication [src/bflat/InstructionSetHelpers.cs:L275].</exception>
    /// <remarks>
    /// <see cref="Handle"/> is evaluated before the task is created, so an exception from the verb propagates directly to the caller instead of being returned as a faulted task [src/bflat/CommandBase.cs:L23].
    /// </remarks>
    public Task<int> InvokeAsync(InvocationContext context) => Task.FromResult(Handle(context.ParseResult));
    /// <summary>
    /// Runs the verb synchronously and returns its exit code [src/bflat/CommandBase.cs:L24].
    /// </summary>
    /// <param name="context">The invocation context whose parse result is passed to <see cref="Handle"/> [src/bflat/CommandBase.cs:L24].</param>
    /// <returns>The exit code <see cref="Handle"/> returned [src/bflat/CommandBase.cs:L24].</returns>
    /// <exception cref="System.NotImplementedException">Thrown when the verb's handler throws it: <c>build</c> on a host OS other than Windows or Linux [src/bflat/BuildCommand.cs:L176].</exception>
    /// <exception cref="System.Runtime.CompilerServices.SwitchExpressionException">Thrown when the verb's handler throws it: <c>build</c> on a host architecture other than x64 or arm64, which has no switch arm [src/bflat/BuildCommand.cs:L178-182].</exception>
    /// <exception cref="System.Exception">Thrown when the verb's handler throws it: <c>build</c> with an unsupported <c>--arch</c> [src/bflat/BuildCommand.cs:L192] or <c>--os</c> [src/bflat/BuildCommand.cs:L203], or an <c>-m</c> instruction set that cannot be configured [src/bflat/InstructionSetHelpers.cs:L85], [src/bflat/InstructionSetHelpers.cs:L158-203]; either verb with an unrecognised <c>--langversion</c> [src/bflat/ILBuildCommand.cs:L193-196].</exception>
    /// <exception cref="System.NotSupportedException">Thrown when the verb's handler throws it: <c>build</c> when computing the optimistic instruction set meets an invalid implication [src/bflat/InstructionSetHelpers.cs:L275].</exception>
    /// <remarks>
    /// The context's parse result is passed to <see cref="Handle"/>, which runs synchronously on the calling thread, and its result is returned unchanged [src/bflat/CommandBase.cs:L24].
    /// </remarks>
    public int Invoke(InvocationContext context) => Handle(context.ParseResult);
    /// <summary>
    /// Performs the verb for one parsed command line; the <c>build</c> [src/bflat/BuildCommand.cs:L146] and <c>build-il</c> [src/bflat/ILBuildCommand.cs:L62] verbs override this abstract method [src/bflat/CommandBase.cs:L25].
    /// </summary>
    /// <param name="result">The parse result of the verb's command line, which both invocation entry points take from the invocation context [src/bflat/CommandBase.cs:L23-24].</param>
    /// <returns>The process exit code: 0 for success, or non-zero for a failure the verb reports by exit code rather than by exception [src/bflat/BuildCommand.cs:L259-271], [src/bflat/BuildCommand.cs:L390-394], [src/bflat/BuildCommand.cs:L794-797], [src/bflat/BuildCommand.cs:L1036-1068], [src/bflat/ILBuildCommand.cs:L107-129].</returns>
    /// <remarks>
    /// The <c>build</c> and <c>build-il</c> overrides define the specific codes they return.
    /// <c>build</c> returns 1 when the Roslyn emit fails [src/bflat/BuildCommand.cs:L259-271] or the probed library directory is missing [src/bflat/BuildCommand.cs:L390-394], 0 with <c>-c</c> after native code generation [src/bflat/BuildCommand.cs:L794-797], and otherwise the linker's exit code [src/bflat/BuildCommand.cs:L1036-1068] or, when the link succeeds for a Linux target given <c>--separate-symbols</c>, the first <c>llvm-objcopy</c> pass's exit code [src/bflat/BuildCommand.cs:L1044-1064].
    /// <c>build-il</c> returns 1 on compile errors and 0 on success [src/bflat/ILBuildCommand.cs:L107-129].
    /// Not every failure yields a non-zero code (TS-1) [src/bflat/BuildCommand.cs:L1059-1064].
    /// </remarks>
    public abstract int Handle(ParseResult result);
}
