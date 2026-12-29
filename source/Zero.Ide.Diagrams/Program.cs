// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using Lite.StateMachine.DotGraph;
using Zero.Ide.Services.Execution;

string? outputDirectory = null;
var renderSvg = false;
foreach (var argument in args)
{
  if (argument == "--svg")
    renderSvg = true;
  else if (outputDirectory is null && !argument.StartsWith("--", StringComparison.Ordinal))
    outputDirectory = argument;
  else
  {
    Console.Error.WriteLine("Usage: Zero.Ide.Diagrams [output-directory] [--svg]");
    return 1;
  }
}

var destination = Path.GetFullPath(outputDirectory ?? "docs/images/ide-execution");
Directory.CreateDirectory(destination);
var renderer = renderSvg ? new GraphvizRenderer() : null;
foreach (var mode in Enum.GetValues<BuildExecutionMode>())
{
  var name = mode.ToString().ToLowerInvariant();
  var dot = EditorExecutionCoordinator.ExportStateDiagram(mode);
  var dotPath = Path.Combine(destination, $"{name}.dot");
  await File.WriteAllTextAsync(dotPath, dot);
  Console.WriteLine(dotPath);

  if (renderer is not null)
  {
    var svgPath = Path.Combine(destination, $"{name}.svg");
    await renderer.RenderAsync(StyleDiagram(dot, mode), svgPath);
    Console.WriteLine(svgPath);
  }
}

return 0;

/// <summary>Applies documentation styling to a rendering copy of the exported DOT.</summary>
/// <param name="dot">The state machine's original DOT graph.</param>
/// <param name="mode">The diagram's execution mode and title suffix.</param>
/// <returns>DOT with the original nodes and transitions and the documentation styles.</returns>
static string StyleDiagram(string dot, BuildExecutionMode mode)
{
  const string elementStyles = """

      node [fontname="Arial", fontsize=12, color="#64748B", fontcolor="#0F172A", penwidth=1.2, margin="0.15,0.1"];
      edge [fontname="Arial", fontsize=10, penwidth=1.3];
    """;
  var graphStyle = $"""
      graph [bgcolor="white", pad=0.3, nodesep=0.5, ranksep=0.55, label="Zero IDE — {mode}", labelloc=t, fontname="Arial", fontsize=20];

    """;

  return dot.Insert(dot.LastIndexOf('}'), graphStyle).Insert(dot.IndexOf('{') + 1, elementStyles);
}
