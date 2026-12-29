---
title: Zero IDE Colors
---

# Colors

[Design Guideline Principles](design.md) · [Guidelines](design-guidelines.md) · [Icon Library](design-icons.md)

## Branding

The Zero IDE lockup pairs the split badge (`0`) with the navy
`ZERO` wordmark. The badge uses the same two colors on its own.

<img src="../images/zero-ide-logo.svg" width="300" alt="Zero IDE logo">
<img src="../images/zero-badge.svg" width="80" alt="Azure and Electric Violet Zero IDE badge">

| Color | Sample | Placement |
| --- | --- | --- |
| Azure | <span class="color-swatch" style="background-color: #008CFF" aria-hidden="true"></span> `#008CFF` | Upper-left half of the logo and badge |
| Electric Violet | <span class="color-swatch" style="background-color: #7547FF" aria-hidden="true"></span> `#7547FF` | Lower-right half of the logo and badge |
| Navy | <span class="color-swatch" style="background-color: #0A1B43" aria-hidden="true"></span> `#0A1B43` | `ZERO` wordmark |

## Application themes

Light, Dark, and Cool Slate define separate UI palettes. Use the named dynamic
brushes in Avalonia so a control follows the active theme. The system setting
selects Light or Dark according to the operating system.

| Color role | Brush | Light | Dark | Cool Slate |
| --- | --- | --- | --- | --- |
| Window background | `IdeWindowBrush` | <span class="color-swatch" style="background-color: #F5F5F5" aria-hidden="true"></span> `#F5F5F5` | <span class="color-swatch" style="background-color: #1F1F1F" aria-hidden="true"></span> `#1F1F1F` | <span class="color-swatch" style="background-color: #242B35" aria-hidden="true"></span> `#242B35` |
| Panel and input background | `IdePanelBrush` | <span class="color-swatch" style="background-color: #FFFFFF" aria-hidden="true"></span> `#FFFFFF` | <span class="color-swatch" style="background-color: #252526" aria-hidden="true"></span> `#252526` | <span class="color-swatch" style="background-color: #2B3440" aria-hidden="true"></span> `#2B3440` |
| Menu, toolbar, and status bar | `IdeChromeBrush` | <span class="color-swatch" style="background-color: #EBEBEB" aria-hidden="true"></span> `#EBEBEB` | <span class="color-swatch" style="background-color: #2B2B2B" aria-hidden="true"></span> `#2B2B2B` | <span class="color-swatch" style="background-color: #303C4A" aria-hidden="true"></span> `#303C4A` |
| Editor background | `IdeEditorBrush` | <span class="color-swatch" style="background-color: #FFFFFF" aria-hidden="true"></span> `#FFFFFF` | <span class="color-swatch" style="background-color: #262626" aria-hidden="true"></span> `#262626` | <span class="color-swatch" style="background-color: #202731" aria-hidden="true"></span> `#202731` |
| Primary text | `IdeTextBrush` | <span class="color-swatch" style="background-color: #1F1F1F" aria-hidden="true"></span> `#1F1F1F` | <span class="color-swatch" style="background-color: #D4D4D4" aria-hidden="true"></span> `#D4D4D4` | <span class="color-swatch" style="background-color: #DFE7F0" aria-hidden="true"></span> `#DFE7F0` |
| Secondary text | `IdeSecondaryBrush` | <span class="color-swatch" style="background-color: #616161" aria-hidden="true"></span> `#616161` | <span class="color-swatch" style="background-color: #A6A6A6" aria-hidden="true"></span> `#A6A6A6` | <span class="color-swatch" style="background-color: #A5B7CC" aria-hidden="true"></span> `#A5B7CC` |
| Borders and separators | `IdeBorderBrush` | <span class="color-swatch" style="background-color: #D4D4D4" aria-hidden="true"></span> `#D4D4D4` | <span class="color-swatch" style="background-color: #414141" aria-hidden="true"></span> `#414141` | <span class="color-swatch" style="background-color: #465568" aria-hidden="true"></span> `#465568` |
| Hover background | `IdeHoverBrush` | <span class="color-swatch" style="background-color: #E2E7EF" aria-hidden="true"></span> `#E2E7EF` | <span class="color-swatch" style="background-color: #37373D" aria-hidden="true"></span> `#37373D` | <span class="color-swatch" style="background-color: #39495D" aria-hidden="true"></span> `#39495D` |
| Selected item background | `IdeSelectedBrush` | <span class="color-swatch" style="background-color: #CDE4FF" aria-hidden="true"></span> `#CDE4FF` | <span class="color-swatch" style="background-color: #094771" aria-hidden="true"></span> `#094771` | <span class="color-swatch" style="background-color: #365A7A" aria-hidden="true"></span> `#365A7A` |
| Accent | `IdeAccentBrush` | <span class="color-swatch" style="background-color: #0078D4" aria-hidden="true"></span> `#0078D4` | <span class="color-swatch" style="background-color: #4DAAFC" aria-hidden="true"></span> `#4DAAFC` | <span class="color-swatch" style="background-color: #8BBDEB" aria-hidden="true"></span> `#8BBDEB` |
| Editor text selection | `IdeSelectionBrush` | <span class="color-swatch" style="background-color: #ADD6FF" aria-hidden="true"></span> `#ADD6FF` | <span class="color-swatch" style="background-color: #264F78" aria-hidden="true"></span> `#264F78` | <span class="color-swatch" style="background-color: #3B556F" aria-hidden="true"></span> `#3B556F` |
| Editor line numbers | `IdeLineNumbersBrush` | <span class="color-swatch" style="background-color: #6E7681" aria-hidden="true"></span> `#6E7681` | <span class="color-swatch" style="background-color: #858585" aria-hidden="true"></span> `#858585` | <span class="color-swatch" style="background-color: #8B9EB4" aria-hidden="true"></span> `#8B9EB4` |
| Current editor line | `IdeCurrentLineBrush` | <span class="color-swatch" style="background-color: #EDF2FA" aria-hidden="true"></span> `#EDF2FA` | <span class="color-swatch" style="background-color: #303030" aria-hidden="true"></span> `#303030` | <span class="color-swatch" style="background-color: #2D3A49" aria-hidden="true"></span> `#2D3A49` |
| Editor gutter | `IdeGutterBrush` | <span class="color-swatch" style="background-color: #F0F0F0" aria-hidden="true"></span> `#F0F0F0` | <span class="color-swatch" style="background-color: #1E1E1E" aria-hidden="true"></span> `#1E1E1E` | <span class="color-swatch" style="background-color: #242B35" aria-hidden="true"></span> `#242B35` |
| Welcome page column | `IdeWelcomeColumnBrush` | <span class="color-swatch" style="background-color: #FAFAFA" aria-hidden="true"></span> `#FAFAFA` | <span class="color-swatch" style="background-color: #2C2C2C" aria-hidden="true"></span> `#2C2C2C` | <span class="color-swatch" style="background-color: #2B3440" aria-hidden="true"></span> `#2B3440` |

[Application palette source](https://github.com/SuessLabs/Zero.Ide/blob/HEAD/source/Zero.Ide/Themes/IdeThemes.cs)
