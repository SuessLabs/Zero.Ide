---
title: Zero IDE Cached Files
---

# Zero IDE Cached Files

The system stores cached and save information into your user's `LocalApplicationData` Special Folder.

## Workspace sessions and recovery

Zero IDE keeps session files beside the user's settings in `Workspaces`. On Windows this is `%LOCALAPPDATA%\ZeroIDE\Workspaces\`. These files stay outside the project's source tree.

* Opening a solution, standalone project or folder restores its file-backed editor tabs, active editor, caret and scroll positions, expanded Solution Explorer branches and selected build configuration. Missing files and configurations are skipped.
* The main dock layout remembers splits, proportions, tool tabs and pinned edges. Floating window coordinates and transient views such as diffs are outside the saved layout. Add-in panels must already be available to be placed.
* A session file is keyed by the full workspace path and contains paths and UI state. Moving the workspace starts a new session.
* While the IDE is idle it checks for changes every three seconds. A separate per-instance `recovery-*.json` journal holds the **plain text of unsaved editors**, including untitled tabs. Keep this directory private. A crash can lose edits since the last completed checkpoint.
* After an unexpected shutdown, **Recover** restores drafts as unsaved tabs. If the original changed or disappeared, the draft opens separately so you can compare it and use **Save As**. **Discard** removes that journal. **Cancel** leaves it for the next startup.
* A clean close retires the recovery journal after the save prompts complete. Closing a solution normally keeps its session for the next open.

### External file changes

Zero IDE checks open files periodically and verifies their contents when the main window regains focus. Checks pause during debugging and active IDE operations. A clean tab reloads automatically. For unsaved edits, **Reload** discards the local edits and **Keep edits** preserves them. Use **Save As** to write a separate copy. Saving to the original path still checks its disk version. A removed file stays open as an unsaved buffer.

## Add-In Data

Root Folder: `%LOCALAPPDATA%\ZeroIDE\Addins\Registry\`

## vNext

Root Folder: `%LOCALAPPDATA%\ZeroIDE\<VERSION>`

```txt
1.0\
-- Cache\
  -- Addins\
  -- AutoSave\
-- Config\
  -- RecentlyUsed.json
  -- RecentlyUsedTemplates.json
-- Logs\
```

### RecentlyUsed.json

* Filename
* URI (full path in url format)
* Timestamp
