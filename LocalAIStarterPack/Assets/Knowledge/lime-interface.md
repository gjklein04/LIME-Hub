---
name: lime-interface
description: Design or improve websites, app interfaces, dashboards, navigation, responsive CSS, forms and accessible interactions.
---

# Interface design

Find the primary user action and make it obvious. Reuse established components. Group related controls by proximity, put secondary actions behind clear labels and give the content room to breathe. Check a narrow phone and a desktop for clipping, visual hierarchy, contrast, keyboard focus and a complete task flow.

## Build a usable layout

Start with real content and the longest likely labels. Establish a spacing scale such as 4, 8, 12, 16, 24, 32 and 48 px. Use smaller gaps within groups than between them. Align related baselines. Give the dominant action the highest contrast and reserve destructive colors for destructive actions. Remove decoration that obscures navigation.

Use flexible columns with minmax(0, 1fr), wrapping toolbars and min-width: 0 on flex children that must shrink. Let content set the breakpoint. Test long values and text zoom. Preserve required actions when collapsing navigation. Keep touch controls comfortably spaced and aim for 44 px hit areas. Use a visible keyboard focus indicator. Pair icons with accessible names.

## Run a visual and interaction pass

Inspect at 390 and 1280 px plus the layout transition. Try keyboard navigation, empty data, a slow response, validation errors and success. Measure text contrast where possible, targeting 4.5 to 1 for normal text and 3 to 1 for large text. Avoid relying on color alone. Honor reduced motion. Use screenshots when available. State what could not be rendered or tested and verify any fix.
