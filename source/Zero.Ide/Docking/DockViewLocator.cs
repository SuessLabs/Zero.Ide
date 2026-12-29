// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Zero.Ide.Addins;
using Zero.Ide.ViewModels;
using Zero.Ide.Views;

namespace Zero.Ide.Docking;

/// <summary>Recycles dock content only when the existing view matches the requested view model.</summary>
public sealed class DockViewLocator(AddinHost? addins = null) : IRecyclingDataTemplate
{
  public Control? Build(object? data) => Build(data, null);

  public Control? Build(object? data, Control? existing)
  {
    // Dock can supply the previous tab's view, even when it belongs to a different template.
    Control? view = data switch
    {
      EditorDocument => existing as EditorView ?? new EditorView(addins),
      ProjectPropertiesDocument => existing as ProjectPropertiesView ?? new ProjectPropertiesView(),
      DebuggerViewModel => existing as DebuggerView ?? new DebuggerView(),
      SolutionExplorerViewModel => existing as SolutionExplorerView ?? new SolutionExplorerView(),
      AddinTreePanel => existing as AddinTreePanelView ?? new AddinTreePanelView(),
      AddinTextPanel => existing as AddinTextPanelView ?? new AddinTextPanelView(),
      AddinDiffDocument => existing as AddinDiffView ?? new AddinDiffView(),
      WelcomePageDocument => existing as WelcomePageView ?? new WelcomePageView(),
      _ => null,
    };

    view?.DataContext = data is EditorDocument document ? document.Editor : data;

    return view;
  }

  public bool Match(object? data) =>
    data is EditorDocument or ProjectPropertiesDocument or DebuggerViewModel or SolutionExplorerViewModel or AddinTextPanel or AddinDiffDocument or WelcomePageDocument;
}
