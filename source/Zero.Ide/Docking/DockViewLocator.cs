// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Zero.Ide.Addins;
using Zero.Ide.ViewModels;
using Zero.Ide.ViewModels.Debugging;
using Zero.Ide.ViewModels.Workspace;
using Zero.Ide.Views;
using Zero.Ide.Views.Addins;
using Zero.Ide.Views.Debugging;
using Zero.Ide.Views.Editor;
using Zero.Ide.Views.ProjectProperties;
using Zero.Ide.Views.Welcome;
using Zero.Ide.Views.Workspace;

namespace Zero.Ide.Docking;

/// <summary>Recycles dock content only when the existing view matches the requested view model.</summary>
/// <param name="addins">The optional add-in host supplied to new editor views.</param>
public sealed class DockViewLocator(AddinHost? addins = null) : IRecyclingDataTemplate
{
  /// <summary>Creates a view for a dock item and assigns its data context.</summary>
  /// <param name="data">The document or tool model to display.</param>
  /// <returns>The new view, or null for an unsupported model.</returns>
  public Control? Build(object? data) => Build(data, null);

  /// <summary>Binds a compatible existing view or creates one for the requested dock item.</summary>
  /// <param name="data">The document or tool model to display.</param>
  /// <param name="existing">The previous view offered for reuse, if any.</param>
  /// <returns>The bound view, or null for an unsupported model.</returns>
  public Control? Build(object? data, Control? existing)
  {
    // Dock can supply the previous tab's view, even when it belongs to a different template.
    Control? view = data switch
    {
      SearchViewModel => existing as SearchView ?? new SearchView(),
      FindResultsViewModel => existing as FindResultsView ?? new FindResultsView(),
      ErrorListViewModel => existing as ErrorListView ?? new ErrorListView(),
      EditorDocument => existing as EditorView ?? new EditorView(addins),
      ProjectPropertiesDocument => existing as ProjectPropertiesView ?? new ProjectPropertiesView(),
      DebuggerViewModel => existing as DebuggerView ?? new DebuggerView(),
      SolutionExplorerViewModel => existing as SolutionExplorerView ?? new SolutionExplorerView(),
      AddinTreePanel => existing as AddinTreePanelView ?? new AddinTreePanelView(),
      EditorDockFactory.BottomPanel panel => panel.CreateView(),
      AddinTextPanel => existing as AddinTextPanelView ?? new AddinTextPanelView(),
      AddinDiffDocument => existing as AddinDiffView ?? new AddinDiffView(),
      WelcomePageDocument => existing as WelcomePageView ?? new WelcomePageView(),
      _ => null,
    };

    view?.DataContext = data is EditorDocument document ? document.Editor : data;

    return view;
  }

  /// <summary>Checks whether this template supports the supplied dock item.</summary>
  /// <param name="data">The candidate document or tool model.</param>
  /// <returns>True if the locator can build a view for the model.</returns>
  public bool Match(object? data) =>
    data is SearchViewModel or FindResultsViewModel or ErrorListViewModel or EditorDocument or ProjectPropertiesDocument
      or DebuggerViewModel or SolutionExplorerViewModel or AddinTextPanel or AddinDiffDocument or WelcomePageDocument
      or EditorDockFactory.BottomPanel;
}
