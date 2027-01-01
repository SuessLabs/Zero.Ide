// Copyright 2026-2027 Xeno Innovations, Inc.
// See the LICENSE file in the project root for more information.
// File: EditorDockFactory.cs

using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Avalonia.Input;
using Dock.Avalonia.Controls;
using Dock.Model.Controls;
using Dock.Model.Core;
using Dock.Model.Mvvm;
using Dock.Model.Mvvm.Controls;
using Zero.Ide.Extensibility.Welcome;
using Zero.Ide.Extensibility.Workbench;
using Zero.Ide.Input;
using Zero.Ide.ViewModels;

namespace Zero.Ide.Docking;

/// <summary>Creates the live docking layout and manages document tabs, tool visibility, focus and floating window lifetimes.</summary>
public sealed partial class EditorDockFactory : Factory
{
  private readonly HashSet<IDockWindow> _approvedWindows = [];
  private readonly HashSet<IDockWindow> _closingWindows = [];
  private readonly MainWindowViewModel _owner;

  private bool _applicationClosing;
  private ToolDock? _bottomDock;
  private ToolDock _debuggerDock = null!;
  private DocumentDock _documents = null!;
  private ToolDock? _leftDock;
  private ProportionalDock _main = null!;
  private ProportionalDock _vertical = null!;

  /// <summary>Configures docking and close behavior for the shell.</summary>
  /// <param name="owner">The shell that manages documents, commands, and save prompts.</param>
  public EditorDockFactory(MainWindowViewModel owner)
  {
    _owner = owner;

    HideDocumentsOnClose = false;
    HideToolsOnClose = true;
    DockableHidden += (_, e) => (e.Dockable as AddinTreePanel)?.NotifyHidden();
    DockableHidden += (_, e) =>
    {
      if (e.Dockable == _owner.Search)
        _owner.Search.Stop();
    };

    DefaultHostWindowLocator = CreateHostWindow;
  }

  /// <summary>Selects an editor tab and makes its document active in the shell.</summary>
  /// <param name="document">The editor document to focus.</param>
  public void Activate(EditorDocument document)
  {
    SetActiveDockable(document);
    if (document.Owner is IDock dock)
      SetFocusedDockable(dock, document);

    _owner.ActivateDocument(document);
  }

  /// <summary>Adds an editor to the main document dock and activates it.</summary>
  /// <param name="document">The new editor tab.</param>
  public void AddDocument(EditorDocument document)
  {
    AddDockable(_documents, document);
    Activate(document);
  }

  /// <summary>Marks application shutdown as approved so floating windows can close without repeated prompts.</summary>
  public void ApproveApplicationClose() => _applicationClosing = true;

  /// <summary>Requests closure of all document tabs in the same dock.</summary>
  /// <param name="dockable">The item identifying the target dock.</param>
  public override void CloseAllDockables(IDockable dockable)
  {
    if (dockable.Owner is IDock dock && dock.VisibleDockables is { } visible)
      _ = CloseDocumentsInRangeAsync(visible, 0, visible.Count);
  }

  /// <summary>Routes a close request through the appropriate save or tool handling logic.</summary>
  /// <param name="dockable">The document or tool to close.</param>
  public override void CloseDockable(IDockable dockable)
  {
    if (dockable is ProjectPropertiesDocument properties)
    {
      _ = _owner.CloseTabsAsync([], [properties]);
      return;
    }

    if (dockable is EditorDocument document)
    {
      _ = _owner.CloseDocumentAsync(document);
      return;
    }

    if (_owner.IsBusy)
      return;

    if (dockable is AddinDiffDocument or WelcomePageDocument)
      RemoveReadOnlyDocument(dockable);
    else
      base.CloseDockable(dockable);
  }

  /// <summary>Closes all floating windows after the shell approves application shutdown.</summary>
  public void CloseFloatingWindows()
  {
    if (!_applicationClosing)
      return;

    if (_owner.Layout.Windows is { } windows)
      foreach (var window in new List<IDockWindow>(windows))
        window.Exit();
  }

  /// <summary>Requests closure of document tabs to the left of a tab.</summary>
  /// <param name="dockable">The tab that marks the exclusive right boundary.</param>
  public override void CloseLeftDockables(IDockable dockable)
  {
    if (dockable.Owner is IDock dock && dock.VisibleDockables is { } visible)
      _ = CloseDocumentsInRangeAsync(visible, 0, visible.IndexOf(dockable));
  }

  /// <summary>Requests closure of the other document tabs in the same dock.</summary>
  /// <param name="dockable">The tab to keep open.</param>
  public override void CloseOtherDockables(IDockable dockable)
  {
    if (dockable.Owner is IDock dock && dock.VisibleDockables is { } visible)
      _ = CloseDocumentsInRangeAsync(visible, 0, visible.Count, dockable);
  }

  /// <summary>Requests closure of document tabs to the right of a tab.</summary>
  /// <param name="dockable">The tab that marks the exclusive left boundary.</param>
  public override void CloseRightDockables(IDockable dockable)
  {
    if (dockable.Owner is IDock dock && dock.VisibleDockables is { } visible)
      _ = CloseDocumentsInRangeAsync(visible, visible.IndexOf(dockable) + 1, visible.Count);
  }

  /// <summary>Builds the initial workspace from the shell's open documents and debugger.</summary>
  /// <returns>The root dock containing the document area and debugger pane.</returns>
  public override IRootDock CreateLayout()
  {
    var documents = new List<IDockable>(_owner.Documents.Count);

    foreach (var document in _owner.Documents)
      documents.Add(document);

    _documents = new DocumentDock
    {
      Id = "Documents",
      IsCollapsable = false,
      CanCloseLastDockable = true,
      CanCreateDocument = false,
      ActiveDockable = _owner.ActiveDocument,
      VisibleDockables = CreateList<IDockable>(documents.ToArray()),
    };

    _leftDock = null;

    _main = new ProportionalDock
    {
      Id = "Workspace",
      IsCollapsable = false,
      Orientation = Orientation.Horizontal,
      VisibleDockables = CreateList<IDockable>(_documents),
    };

    var root = CreateRootDock();
    root.Id = "Root";
    root.IsCollapsable = false;

    _debuggerDock = CreateDebuggerDock();
    _debuggerDock.VisibleDockables!.Add(_owner.Debugger);
    _debuggerDock.ActiveDockable = _owner.Debugger;
    _main.VisibleDockables.Add(new ProportionalDockSplitter());
    _main.VisibleDockables.Add(_debuggerDock);

    _vertical = new ProportionalDock
    {
      Id = "Workbench",
      IsCollapsable = false,
      Orientation = Orientation.Vertical,
      VisibleDockables = CreateList<IDockable>(_main),
    };

    root.VisibleDockables = CreateList<IDockable>(_vertical);
    root.DefaultDockable = _vertical;
    root.ActiveDockable = _vertical;

    return root;
  }

  /// <summary>Synchronizes the shell with the newly active document tab.</summary>
  /// <param name="dockable">The active dock item, or null when selection clears.</param>
  public override void OnActiveDockableChanged(IDockable? dockable)
  {
    base.OnActiveDockableChanged(dockable);

    if (dockable is EditorDocument document)
    {
      _owner.ActivateDocument(document);
      UpdateWindowTitle(document);
    }
    else if (dockable is AddinDiffDocument or WelcomePageDocument or ProjectPropertiesDocument)
    {
      _owner.ActivateReadOnlyDocument(dockable);
    }
  }

  /// <summary>Updates the shell and floating editor title when focus changes.</summary>
  /// <param name="dockable">The focused dock item, or null when focus clears.</param>
  public override void OnFocusedDockableChanged(IDockable? dockable)
  {
    base.OnFocusedDockableChanged(dockable);
    if (dockable is EditorDocument document)
    {
      _owner.ActivateDocument(document);
      UpdateWindowTitle(document);
    }
    else if (dockable is AddinDiffDocument or WelcomePageDocument or ProjectPropertiesDocument)
    {
      _owner.ActivateReadOnlyDocument(dockable);
    }
  }

  /// <summary>Defers closure while the shell confirms unsaved editor and project changes.</summary>
  /// <param name="window">The floating window requesting closure, if available.</param>
  /// <returns>True if the window may close immediately, otherwise false.</returns>
  public override bool OnWindowClosing(IDockWindow? window)
  {
    if (_applicationClosing || window is null || _approvedWindows.Remove(window))
      return base.OnWindowClosing(window);

    var documents = new List<EditorDocument>();
    var properties = new List<ProjectPropertiesDocument>();

    foreach (var item in Descendants(window.Layout))
    {
      if (item is EditorDocument document)
        documents.Add(document);
      else if (item is ProjectPropertiesDocument page)
        properties.Add(page);
    }

    if (documents.Count == 0 && properties.Count == 0)
      return base.OnWindowClosing(window);

    if (!_owner.IsBusy && _closingWindows.Add(window))
      _ = CloseWindowAsync(window, documents, properties);

    return false;
  }

  /// <summary>Removes an editor tab after the shell has handled unsaved changes.</summary>
  /// <param name="document">The document approved for removal.</param>
  public void RemoveDocument(EditorDocument document) => base.CloseDockable(document);

  /// <summary>Shows or hides the debugger pane.</summary>
  /// <param name="visible">True to display the debugger, false to hide it.</param>
  public void SetDebuggerVisible(bool visible)
  {
    var debugger = _owner.Debugger;
    var root = FindRoot(debugger, _ => true);
    var hidden = root?.HiddenDockables?.Contains(debugger) == true;

    if (visible)
    {
      var dock = RestoreToolDock(debugger);
      if (dock == null)
      {
        if (_main.VisibleDockables?.Contains(_debuggerDock) != true)
        {
          _debuggerDock = CreateDebuggerDock();
          AddDockable(_main, new ProportionalDockSplitter());
          AddDockable(_main, _debuggerDock);
        }

        AddDockable(_debuggerDock, debugger);
        SetActiveDockable(debugger);
      }
      else if (hidden)
      {
        dock.ActiveDockable = debugger;
        if (root?.Window?.Host is HostWindow host)
          host.Show();
      }
    }
    else if (!hidden)
    {
      var owner = debugger.Owner as IDock;
      HideDockable(debugger);

      if (owner is not null && ReferenceEquals(owner.ActiveDockable, debugger))
      {
        owner.ActiveDockable = FirstContent(owner.VisibleDockables);
        if (owner.ActiveDockable is { } active)
          SetActiveDockable(active);
      }

      if (root is not null && ReferenceEquals(root.FocusedDockable, debugger) && owner is not null)
        SetFocusedDockable(owner, owner.ActiveDockable);

      // Keep the layout and floating bounds so the next session restores the user's placement.
      if (root?.Window?.Host is HostWindow host &&
          !HasHostContent(root))
      {
        host.Hide();
      }
    }
  }

  /// <summary>Shows the explorer on the left without taking over an add-in when browsing a folder.</summary>
  /// <param name="activate">Whether to select Explorer even when an add-in is already active.</param>
  public void ShowSolutionExplorer(bool activate = true)
  {
    var activePanel = activate ? null : _leftDock?.ActiveDockable as AddinTextPanel;
    // Always restore the tool on the left, even after it was floated or moved.
    if (_owner.SolutionExplorer.Owner is IRootDock root && root.HiddenDockables?.Contains(_owner.SolutionExplorer) == true)
      RestoreDockable(_owner.SolutionExplorer);

    if (_owner.SolutionExplorer.Owner is IDock owner && owner != _leftDock)
      RemoveDockable(_owner.SolutionExplorer, true);

    var leftDock = EnsureLeftDock();
    if (leftDock.VisibleDockables?.Contains(_owner.SolutionExplorer) != true)
      AddDockable(leftDock, _owner.SolutionExplorer);

    if (activePanel != null && leftDock.VisibleDockables?.Contains(activePanel) == true)
      SetActiveDockable(activePanel);
    else
      SetActiveDockable(_owner.SolutionExplorer);
  }

  /// <summary>Updates a floating editor window with the document name and modification marker.</summary>
  /// <param name="document">The editor whose display title supplies the window caption.</param>
  public void UpdateWindowTitle(EditorDocument document)
  {
    if (FindRoot(document, _ => true)?.Window is { } window)
      window.Title = $"{document.DisplayTitle} — Zero IDE";
  }

  /// <summary>Removes only the Welcome Page during a successful workspace open operation.</summary>
  internal void CloseWelcomePage()
  {
    if (FindWelcomePage() is { } page)
      RemoveReadOnlyDocument(page);
  }

  /// <summary>Removes Explorer and collapses its pane only if no other tools remain.</summary>
  internal void HideSolutionExplorer()
  {
    var explorer = _owner.SolutionExplorer;
    if (IsDockablePinned(explorer, _owner.Layout))
      UnpinDockable(explorer);

    if (explorer.Owner is IDock dock && dock.VisibleDockables?.Contains(explorer) == true)
      RemoveDockable(explorer, true);
  }

  /// <summary>Removes a read-only tab and updates the active editor selection.</summary>
  /// <param name="document">The non-editor tab to remove after any required confirmation.</param>
  internal void RemoveReadOnlyDocument(IDockable document)
  {
    base.CloseDockable(document);
    _owner.OnReadOnlyDocumentClosed(document);
  }

  /// <summary>Shows a read-only diff in the document dock and reuses the tab for the same comparison.</summary>
  /// <param name="id">The comparison identifier.</param>
  /// <param name="title">The document tab title.</param>
  /// <param name="diff">The headings and aligned lines to display.</param>
  internal void ShowAddinDiff(string id, string title, IdeDiff diff)
  {
    if (_documents.VisibleDockables is { } documents)
    {
      foreach (var item in documents)
      {
        if (item is AddinDiffDocument existing && existing.Id == id)
        {
          existing.Diff = diff;
          SetActiveDockable(existing);
          SetFocusedDockable(_documents, existing);
          return;
        }
      }
    }

    var document = new AddinDiffDocument { Id = id, Title = title, Diff = diff, CanClose = true, CanFloat = false, CanPin = false };
    AddDockable(_documents, document);
    SetActiveDockable(document);
    SetFocusedDockable(_documents, document);
  }

  /// <summary>Shows or restores an add-in panel and selects it in the dock layout.</summary>
  /// <param name="panel">The host-owned panel for the add-in.</param>
  internal void ShowAddinPanel(AddinTextPanel panel)
  {
    if (RestoreToolDock(panel) == null)
      AddDockable(EnsureLeftDock(), panel);

    SetActiveDockable(panel);
    if (panel.Owner is IDock dock)
      SetFocusedDockable(dock, panel);
  }

  /// <summary>Opens workbench tools together at the bottom, respecting tabs that the user moved.</summary>
  /// <param name="tool">Output, Error List or Find Results to select.</param>
  internal void ShowBottomTool(IDockable tool)
  {
    if (RestoreToolDock(tool) != null)
    {
      SetActiveDockable(tool);
      return;
    }

    if (_bottomDock is null || !_vertical.VisibleDockables!.Contains(_bottomDock))
    {
      _bottomDock = new ToolDock
      {
        Id = "BuildDock",
        Alignment = Alignment.Bottom,
        Proportion = 0.28,
        VisibleDockables = CreateList<IDockable>(),
      };

      AddDockable(_vertical, new ProportionalDockSplitter());
      AddDockable(_vertical, _bottomDock);
    }

    if (_owner.ErrorList.Owner is null || tool == _owner.ErrorList)
      AddDockable(_bottomDock, _owner.ErrorList);

    if (_owner.Output.Owner is null || tool == _owner.Output)
      AddDockable(_bottomDock, _owner.Output);

    if (tool == _owner.FindResults)
      AddDockable(_bottomDock, tool);

    SetActiveDockable(tool);
  }

  /// <summary>Opens a project properties tab or focuses it in its current dock.</summary>
  /// <param name="document">The properties document for the selected project.</param>
  internal void ShowProperties(ProjectPropertiesDocument document)
  {
    if (document.Owner is null)
      AddDockable(_documents, document);

    SetActiveDockable(document);
    if (document.Owner is IDock dock)
      SetFocusedDockable(dock, document);

    _owner.ActivateReadOnlyDocument(document);
  }

  /// <summary>Floats the search tool initially and reuses its chosen dock on subsequent invocations.</summary>
  internal void ShowSearch()
  {
    var tool = _owner.Search;
    if (RestoreToolDock(tool) == null)
    {
      AddDockable(_documents, tool);
      FloatDockable(tool);

      if (FindRoot(tool, _ => true)?.Window?.Host is HostWindow created)
      {
        created.Width = 520;
        created.Height = 405;
      }
    }

    SetActiveDockable(tool);
    if (FindRoot(tool, _ => true)?.Window?.Host is HostWindow host)
    {
      if (!host.IsVisible)
        host.Show();

      host.Activate();
    }
  }

  /// <summary>Opens the Welcome Page or activates its existing tab.</summary>
  /// <param name="createPage">Creates the page content if a new tab is needed.</param>
  /// <param name="getNewsProvider">Supplies the optional news provider for a new tab.</param>
  internal void ShowWelcomePage(Func<IdeWelcomePage> createPage, Func<IWelcomeNewsProvider?> getNewsProvider)
  {
    if (FindWelcomePage() is { Owner: IDock dock } existing)
    {
      SetActiveDockable(existing);
      SetFocusedDockable(dock, existing);
      return;
    }

    var document = new WelcomePageDocument(_owner, createPage(), getNewsProvider())
    {
      Id = "Zero.Ide.WelcomePage",
      Title = "Welcome Page",
      CanClose = true,
      CanFloat = false,
      CanPin = false,
    };

    AddDockable(_documents, document);
    SetActiveDockable(document);
    SetFocusedDockable(_documents, document);
  }

  /// <summary>Traverses a dock item and its visible children in depth-first order.</summary>
  /// <param name="dockable">The starting item, or null for an empty sequence.</param>
  /// <returns>The starting item followed by its visible descendants.</returns>
  private static IEnumerable<IDockable> Descendants(IDockable? dockable)
  {
    if (dockable is null)
      yield break;

    yield return dockable;

    if (dockable is not IDock dock || dock.VisibleDockables is null)
      yield break;

    foreach (var child in dock.VisibleDockables)
      foreach (var descendant in Descendants(child))
        yield return descendant;
  }

  /// <summary>Finds the first dock item that is not a splitter.</summary>
  /// <param name="items">The ordered collection of dock items, if available.</param>
  /// <returns>The first content item, or null if none exists.</returns>
  private static IDockable? FirstContent(IList<IDockable>? items)
  {
    if (items is not null)
      foreach (var item in items)
        if (item is not ISplitter)
          return item;

    return null;
  }

  /// <summary>Checks whether a layout still contains a visible tool or document.</summary>
  /// <param name="root">The layout root to inspect.</param>
  /// <returns>True if the host contains a tool or document.</returns>
  private static bool HasHostContent(IDockable root)
  {
    foreach (var item in Descendants(root))
      if (item is ITool or IDocument)
        return true;

    return false;
  }

  /// <summary>Closes document tabs after any required save confirmations succeed.</summary>
  /// <param name="items">The visible dock items at the start of the close operation.</param>
  /// <param name="start">The first item index to close.</param>
  /// <param name="end">The exclusive end index.</param>
  /// <param name="exclude">The item to leave open for Close Other Tabs.</param>
  /// <returns>A task that completes when the group has closed or the request has been canceled.</returns>
  private async Task CloseDocumentsInRangeAsync(IList<IDockable> items, int start, int end, IDockable? exclude = null)
  {
    var documents = new List<EditorDocument>();
    var readOnlyDocuments = new List<IDockable>();
    var properties = new List<ProjectPropertiesDocument>();
    for (int i = start; i < end; i++)
    {
      if (ReferenceEquals(items[i], exclude))
        continue;

      if (items[i] is EditorDocument document)
        documents.Add(document);
      else if (items[i] is ProjectPropertiesDocument page)
        properties.Add(page);
      else if (items[i] is AddinDiffDocument or WelcomePageDocument)
        readOnlyDocuments.Add(items[i]);
    }

    if (await _owner.CloseTabsAsync(documents, properties))
      foreach (var document in readOnlyDocuments)
        RemoveReadOnlyDocument(document);
  }

  /// <summary>Confirms tab closure before closing a floating window.</summary>
  /// <param name="window">The window whose close request was deferred.</param>
  /// <param name="documents">The editor tabs in the window.</param>
  /// <param name="properties">The project properties tabs in the window.</param>
  /// <returns>A task that completes after the close request is resolved.</returns>
  private async Task CloseWindowAsync(IDockWindow window, List<EditorDocument> documents, List<ProjectPropertiesDocument> properties)
  {
    try
    {
      if (!await _owner.CloseTabsAsync(documents, properties))
        return;

      _approvedWindows.Add(window);
      base.CloseWindow(window);
    }
    finally
    {
      _closingWindows.Remove(window);
      _approvedWindows.Remove(window);
    }
  }

  /// <summary>Creates the debugger's default dock for the initial layout or after its floating host closes.</summary>
  /// <returns>An empty tool dock aligned to the right of the editor.</returns>
  private ToolDock CreateDebuggerDock() => new()
  {
    Id = "DebuggerDock",
    Alignment = Alignment.Right,
    Proportion = 0.34,
    VisibleDockables = CreateList<IDockable>(),
  };

  /// <summary>Creates a floating window with the shell's editor, build, and debugging shortcuts.</summary>
  /// <returns>The configured host window.</returns>
  private HostWindow CreateHostWindow()
  {
    var window = new HostWindow();
    FloatingWindowResize.Attach(window);

    // Dock can clear the host's Window reference before Avalonia raises Closed.
    // otherwise risk not being able to relaunch the floating window
    IRootDock? layout = null;
    window.Opened += (_, _) => layout = window.Window?.Layout as IRootDock;
    window.Closed += (_, _) => ReleaseWindowTools(layout);

    window.KeyBindings.Add(new KeyBinding { Gesture = EditorKeyGestures.Find, Command = _owner.Search.CmdFind });
    window.KeyBindings.Add(new KeyBinding { Gesture = EditorKeyGestures.Replace, Command = _owner.Search.CmdReplace });
    window.KeyBindings.Add(new KeyBinding { Gesture = EditorKeyGestures.FindInFiles, Command = _owner.Search.CmdFindInFiles });
    window.KeyBindings.Add(new KeyBinding { Gesture = EditorKeyGestures.ReplaceInFiles, Command = _owner.Search.CmdReplaceInFiles });
    window.KeyBindings.Add(new KeyBinding { Gesture = EditorKeyGestures.FindNext, Command = _owner.Search.CmdFindNext });
    window.KeyBindings.Add(new KeyBinding { Gesture = EditorKeyGestures.FindPrevious, Command = _owner.Search.CmdFindPrevious });
    window.KeyBindings.Add(new KeyBinding { Gesture = EditorKeyGestures.GoToLine, Command = _owner.Search.CmdGoToLine });
    window.KeyBindings.Add(new KeyBinding { Gesture = EditorKeyGestures.GoToFile, Command = _owner.Search.CmdGoToFile });
    window.KeyBindings.Add(new KeyBinding { Gesture = EditorKeyGestures.GoToDefinition, Command = _owner.CmdGoToDefinition });
    window.KeyBindings.Add(new KeyBinding { Gesture = EditorKeyGestures.FindAllReferences, Command = _owner.CmdFindAllReferences });
    window.KeyBindings.Add(new KeyBinding { Gesture = EditorKeyGestures.RenameSymbol, Command = _owner.CmdRenameSymbol });
    window.KeyBindings.Add(new KeyBinding { Gesture = EditorKeyGestures.NavigateBack, Command = _owner.CmdNavigateBack });
    window.KeyBindings.Add(new KeyBinding { Gesture = EditorKeyGestures.NavigateForward, Command = _owner.CmdNavigateForward });

    // Native floating windows have a separate input route from MainWindow.
    window.KeyBindings.Add(new KeyBinding { Gesture = EditorKeyGestures.NewFile, Command = _owner.CmdNew });
    window.KeyBindings.Add(new KeyBinding { Gesture = EditorKeyGestures.OpenFile, Command = _owner.CmdOpen });
    window.KeyBindings.Add(new KeyBinding { Gesture = EditorKeyGestures.Save, Command = _owner.CmdSave });
    window.KeyBindings.Add(new KeyBinding { Gesture = EditorKeyGestures.SaveAs, Command = _owner.CmdSaveAs });
    window.KeyBindings.Add(new KeyBinding { Gesture = EditorKeyGestures.SaveAll, Command = _owner.CmdSaveAll });
    window.KeyBindings.Add(new KeyBinding { Gesture = EditorKeyGestures.CloseDocument, Command = _owner.CmdCloseDocument });

    window.KeyBindings.Add(new KeyBinding { Gesture = EditorKeyGestures.NextDiagnostic, Command = _owner.CmdNextDiagnostic });
    window.KeyBindings.Add(new KeyBinding { Gesture = EditorKeyGestures.PreviousDiagnostic, Command = _owner.CmdPreviousDiagnostic });

    window.KeyBindings.Add(new KeyBinding { Gesture = EditorKeyGestures.CompileBuild, Command = _owner.CmdBuild });
    window.KeyBindings.Add(new KeyBinding { Gesture = EditorKeyGestures.CompileRebuild, Command = _owner.CmdRebuild });
    window.KeyBindings.Add(new KeyBinding { Gesture = EditorKeyGestures.CompileBuildAndRun, Command = _owner.CmdStart });

    window.KeyBindings.Add(new KeyBinding { Gesture = EditorKeyGestures.DebugStepOver, Command = _owner.CmdDebugStepOver });
    ////window.KeyBindings.Add(new KeyBinding { Gesture = EditorKeyGestures.DebugStepInto, Command = _owner.CmdDebugStepInto });    // F11
    window.KeyBindings.Add(new KeyBinding { Gesture = EditorKeyGestures.DebugToggleBreakpoint, Command = _owner.CmdToggleBreakpoint });
    window.KeyBindings.Add(new KeyBinding { Gesture = EditorKeyGestures.DebugStopDebugging, Command = _owner.CmdDebugStop });

    return window;
  }

  /// <summary>Creates the left pane and splitter only when an explorer or add-in panel needs them.</summary>
  /// <returns>The existing or newly inserted left tool dock.</returns>
  private ToolDock EnsureLeftDock()
  {
    if (_leftDock != null && _main.VisibleDockables?.Contains(_leftDock) == true)
      return _leftDock;

    _leftDock = new ToolDock
    {
      Id = "ExplorerDock",
      Alignment = Alignment.Left,
      Proportion = 0.23,
      VisibleDockables = CreateList<IDockable>(),
    };

    InsertDockable(_main, _leftDock, 0);
    InsertDockable(_main, new ProportionalDockSplitter(), 1);
    return _leftDock;
  }

  /// <summary>Locates the Welcome Page even when the user has moved it into another dock.</summary>
  /// <returns>The visible Welcome Page document, or null if none is open.</returns>
  private WelcomePageDocument? FindWelcomePage()
  {
    foreach (var item in Descendants(_owner.Layout))
      if (item is WelcomePageDocument page)
        return page;

    return null;
  }

  /// <summary>Releases tools owned by a closed floating host, leaving documents and live docks intact.</summary>
  /// <param name="root">The layout captured while the floating host was open.</param>
  private void ReleaseWindowTools(IRootDock? root)
  {
    if (_applicationClosing || root == null || root == _owner.Layout)
      return;

    // Removing a tool changes its parent's collection, so snapshot the layout before detaching anything.
    foreach (var item in new List<IDockable>(Descendants(root)))
    {
      if (item is not ITool tool || FindRoot(tool, _ => true) != root)
        continue;

      RemoveDockable(tool, false);
      tool.Owner = null;
      tool.OriginalOwner = null;
      OnDockableHidden(tool);
    }

    if (root.HiddenDockables is { } hidden)
      foreach (var item in new List<IDockable>(hidden))
        if (item is ITool tool && tool.Owner == root)
        {
          hidden.Remove(tool);
          tool.Owner = null;
          tool.OriginalOwner = null;
        }
  }

  /// <summary>Restores a tool hidden through its tab close command.</summary>
  /// <param name="tool">The tool requested by the workbench.</param>
  /// <returns>The dock containing the tool, or null when the caller must place it again.</returns>
  private IDock? RestoreToolDock(IDockable tool)
  {
    if (tool.Owner is IRootDock root && root.HiddenDockables?.Contains(tool) == true)
      RestoreDockable(tool);

    return tool.Owner is IDock dock && dock.VisibleDockables?.Contains(tool) == true ? dock : null;
  }
}
