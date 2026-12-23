---
title: Design Guideline Principles
---

# Design Guideline Principles

Use these principles when designing a Zero IDE dialog, docked panel, toolbar,
or add-in. Match the surrounding controls so users can carry what they learn
from one part of the IDE into another.

* [Guidelines](design-guidelines.md) covers typography, margins, spacing, and control alignment.
* [Icon Library](design-icons.md) shows the IDE's vector icons and explains how to draw Symbolics.
* [Colors](design-colors.md) lists the logo and badge colors and the Light, Dark, and Cool Slate palettes.

Draw Symbolics as **16×16 px SVGs**. Use them at **16×16, 32×32, 64×64, or
128×128 px**. Use only those sizes to avoid fuzzy rendering from fractional
scaling. Give icon-only controls an accessible name and keep the icon centered
in a control with enough padding.

Use theme brushes for control surfaces, text, borders, and interaction states.
Check new layouts in all three themes and with longer labels.
