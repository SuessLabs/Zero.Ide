// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

namespace Zero.Ide.Extensibility.Formatting;

/// <summary>Formats the complete editor text for supported file extensions.</summary>
public interface ICodeFormatter
{
  /// <summary>Formats the specified text using the provided code formatting options.</summary>
  /// <param name="text">The text to format.</param>
  /// <param name="options">Formatting options that control how the text is formatted.</param>
  /// <returns>A formatted string based on the input text and formatting options.</returns>
  string Format(string text, CodeFormattingOptions options);

  /// <summary>Checks whether this provider can format a file type.</summary>
  /// <param name="extension">The filename suffix including the leading dot, or an empty string.</param>
  /// <returns>True if the provider handles this extension.</returns>
  bool Supports(string extension);
}
