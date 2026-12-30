// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

namespace Zero.Ide.Extensibility.Build;

/// <summary>Describes a compiler message and its optional source location.</summary>
/// <param name="Severity">Importance of the message.</param>
/// <param name="Message">Human-readable explanation without the location prefix.</param>
/// <param name="FilePath">Absolute source path, including an included file when applicable.</param>
/// <param name="Line">One-based source line, or zero when unknown.</param>
/// <param name="Column">One-based source column, or zero when unknown.</param>
/// <param name="Code">Compiler-specific identifier, if reported.</param>
public sealed record CompilerDiagnostic(
  DiagnosticSeverity Severity, string Message, string? FilePath = null, int Line = 0, int Column = 0, string? Code = null);
