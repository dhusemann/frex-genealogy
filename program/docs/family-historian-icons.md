# Family Historian-inspired icons: biological vs legal

Project author direction (2026-12-28): a few Family Historian-style features —
different icons on the tree, in particular biological relationship vs
legal. Style inspiration only; no Family Historian assets, icons, or code
copied. Icons here are data (name/glyph/color/tooltip) a UI renders with
its own icon set.

## Implemented
- `RelationshipKind` on every `ParentOf` edge
  (`src/Genealogy.Graph/RelationshipKind.cs`, `Edge.cs`):
  Biological, Adoptive, Foster, Step, LegalGuardian, Unknown (default).
  A child can hold several parent links of different kinds at once
  (e.g. biological mother + adoptive parents — Clara Ann's case).
- Domain mirror: `PedigreeLinkKind`, `Relationship.Kind`,
  `Family.ChildLinks` with GEDCOM PEDI text kept (`ChildLink.GedcomPedi`).
- Icon/badge catalog + legend (`Display/TreeIcons.cs`):
  biological 🧬 solid green, adoptive ⚖ dashed purple,
  legal/guardian § dashed purple, foster ⌂ dotted amber,
  step ↗ dash-dot grey, unknown ? dotted grey.
  Person badges: DNA tested, reconstructed kit (◐, "never tested"),
  brick wall, living, TMG flag badges.
- Line styles per kind: Solid / Dashed / Dotted / DashDot + line color,
  carried in `RelationshipDisplay` for the tree renderer.
- View filters (`Display/TreeViewFilter.cs`): All / Biological /
  Legal presets (`TreeViewMode`), or any custom visible-kind set for
  show/hide checkboxes.
- Traversal rules: `PedigreeTraversal.BiologicalAncestors` (DNA paths,
  segment pass-through, reconstructed kits, cM expectation — biological
  only), `LegalAncestors` (biological + adoptive + legal/guardian),
  `DnaPathExists`.
- Cypher: `PARENT_OF` edges project `kind`, `isBiological`, `isLegal`
  properties; schema text tells the AI layer to filter
  `WHERE r.isBiological = true` for DNA questions and
  `WHERE r.isLegal = true` for legal view. Inline
  `[:PARENT_OF {kind: 'Adoptive'}]` also works.
- Tests: `tests/Genealogy.Graph.Tests/RelationshipKindTests.cs`
  (DNA vs legal ancestors on a Clara Ann-shaped fixture, filters,
  icons/legend, parse/rules, Cypher kind queries).

## Designed only (no tree UI yet)
- Tree/person renderer drawing badges on person boxes and styled
  connectors with the legend panel; kind checkboxes wired to
  `TreeViewFilter`; biological/legal view toggle in the header.
- GEDCOM import mapping PEDI (birth/adopted/foster) and ADOP events
  into `Kind`; export writing PEDI back. Parser does not set Kind yet —
  imported links land as Unknown until classified.
- Icon picker per flag/person (custom icon assignment like Family
  Historian diagram icons): badge catalog is the data layer for it;
  per-person icon override storage not built.
- Half/step sibling derivation and pedigree-collapse display rules.
