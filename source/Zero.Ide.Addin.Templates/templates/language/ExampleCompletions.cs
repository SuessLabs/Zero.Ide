using Zero.Ide.Extensibility.Editor;

namespace StarterAddin;

/// <summary>Offers the print keyword when editing example source files.</summary>
public sealed class ExampleCompletions : IEditorIntelliSenseProvider
{
  /// <summary>Gets the source file extension handled by this provider.</summary>
  public string FileExtension => ".example";

  /// <summary>Finds the letters immediately before the cursor and offers a keyword completion.</summary>
  /// <param name="query">Current editor line and zero-based cursor column.</param>
  /// <returns>A case-insensitive completion list and the range to replace on acceptance.</returns>
  public EditorCompletionList? GetCompletions(EditorIntelliSenseQuery query)
  {
    var start = query.Column;
    while (start > 0 && char.IsLetter(query.Line[start - 1]))
      start--;

    return new EditorCompletionList(new(start, query.Column - start),
      [new("print", "print", ["Print a value"])], System.StringComparison.OrdinalIgnoreCase);
  }
}
