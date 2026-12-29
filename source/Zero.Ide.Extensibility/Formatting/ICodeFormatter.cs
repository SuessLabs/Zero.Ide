// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

namespace Zero.Ide.Extensibility.Formatting;

public interface ICodeFormatter
{
  /// <summary>Formats the specified text using the provided code formatting options.</summary>
  /// <param name="text">The text to format.</param>
  /// <param name="options">Formatting options that control how the text is formatted.</param>
  /// <returns>A formatted string based on the input text and formatting options.</returns>
  string Format(string text, CodeFormattingOptions options);

  bool Supports(string extension);
}
