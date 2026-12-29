// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using AvaloniaEdit.Highlighting;
using AvaloniaEdit.Highlighting.Xshd;
using Zero.Ide.Extensibility.Editor;

namespace Zero.Ide.Highlighting;

internal static class EditorHighlighting
{
  private static readonly ConditionalWeakTable<IEditorSyntaxBundle, ThemeDefinitions> Definitions = new();

  public static IHighlightingDefinition? GetDefinition(IEditorSyntaxBundle bundle, bool darkTheme)
  {
    var definitions = Definitions.GetValue(bundle, static bundle => new ThemeDefinitions(bundle));
    return darkTheme ? definitions.Dark.Value : definitions.Light.Value;
  }

  private static IHighlightingDefinition? Load(IEditorSyntaxBundle bundle, bool darkTheme)
  {
    try
    {
      using var reader = bundle.OpenSyntax(darkTheme);
      return HighlightingLoader.Load(reader, HighlightingManager.Instance);
    }
    catch (Exception ex)
    {
      Trace.TraceError($"Could not load syntax highlighting from '{bundle.GetType().FullName}': {ex}");
      return null;
    }
  }

  private sealed class ThemeDefinitions(IEditorSyntaxBundle bundle)
  {
    public Lazy<IHighlightingDefinition?> Dark { get; } = new(() => Load(bundle, true));
    public Lazy<IHighlightingDefinition?> Light { get; } = new(() => Load(bundle, false));
  }
}
