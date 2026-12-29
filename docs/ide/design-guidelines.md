---
title: IDE Design Guidelines
---

# Guidelines

[Design Guideline Principles](design.md) · [Icon Library](design-icons.md) · [Colors](design-colors.md)

Use these defaults for new dialogs and panels. Layout values and Avalonia
`FontSize` values are in device-independent pixels.

## Typography

| Element | Font family | Size | Weight |
| --- | --- | ---: | --- |
| Dialog title | Inherited Fluent UI font | 24 | Semibold |
| Options page title | Inherited Fluent UI font | 19 | Semibold |
| Control text and form labels | Inherited Fluent UI font | 14 | Regular |
| Group label | Inherited Fluent UI font | 14 | Semibold |
| Hints and secondary labels | Inherited Fluent UI font | 12 | Regular |
| Compact metadata such as the settings path | Inherited Fluent UI font | 11 | Regular |
| Source editor | Cascadia Mono, Consolas, Menlo, monospace | 12 default, adjustable from 8 to 48 | Regular |

Inherit the application's UI font for chrome and controls. Use Segoe UI as the
Windows design reference. Set the code editor from the user's font preferences,
including the fallback list. Use the theme's secondary text brush for hints.

## Margins and spacing

| Layout element | Size | Placement |
| --- | --- | --- |
| Dialog content inset | 24 | Set the margin on the outer layout container. |
| Options page inset | 24 horizontal, 20 vertical | Set it on the content inside the scroll viewer. |
| Major sections | 20 | Separate independent groups, including the options title and form. |
| Related fields | 12 | Apply spacing on the parent stack or grid. |
| Field label to input | 6 | Place a stacked label directly above its input. |
| Hint or validation message | 4–6 | Keep it next to the field it describes. |
| Input and browse button | 6 | Use a shared grid row and keep the button at its natural width. |
| Dialog action buttons | 8 in Options, 10 in template dialogs | Use consistent spacing within the action row. |

## Alignment and control sizing

* Left-align headings, labels, and input text to a shared edge. In a two-column
  form, align the label column across rows and center each label vertically
  beside its control.
* Stretch text inputs and selectors to the available width. Use a grid with an
  `Auto` column for a short companion action such as Browse. Let helper text
  wrap at the form width.
* Place dialog actions at the trailing edge. Center button content and use a
  minimum width of 80 in Options or 88 in New File and New Project. Let the
  buttons grow for longer labels.
* Center [Symbolics](design-icons.md) inside their controls. Keep the glyph size
  independent of button padding or hit area. Provide an accessible name for
  icon-only buttons.
* Use dynamic brushes such as `IdeTextBrush`, `IdeSecondaryBrush`, and
  `IdeBorderBrush` so focus, hover, and selection work across the
  [application themes](design-colors.md#application-themes).

The [Options dialog](https://github.com/SuessLabs/Zero.Ide/blob/HEAD/source/Zero.Ide/Views/Options/OptionsDialogView.axaml)
and its [Appearance panel](https://github.com/SuessLabs/Zero.Ide/blob/HEAD/source/Zero.Ide/Views/Options/AppearanceOptionsView.axaml)
show these patterns in use.
