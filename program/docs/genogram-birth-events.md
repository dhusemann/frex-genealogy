# HEADLINE: Genogram birth-event tree — single vs multiple, zygosity

project author (2026-12-28): no one has a genogram tree style showing the
birth event as single vs multiple and zygosity. This program does:
the birth event is a first-class node grouping its siblings, and the
tree draws children hanging from that event — not from a family box.

## Model (implemented)
- `Genogram/BirthEvent.cs`: BirthEvent node (children, date, place,
  parents), BirthMultiplicity Single/Twin/Triplet/Quadruplet/...,
  ZygoteGroup partition, derived Zygosity
  Single/Monozygotic/Polyzygotic/Mixed/Unknown, human Label
  ("Triplets — mixed: 2 identical + 1 fraternal").
- Zygosity is a partition of the children into zygote groups:
  one group of all = identical; all singletons = fraternal;
  identical set(s) + singleton(s) = mixed. Valid combinations only:
  triplets are 3 identical, 2 identical + 1 fraternal, or 3 fraternal —
  every other claim is unrepresentable, and Validate() rejects
  malformed partitions (child in two groups, missing child, duplicates).
  Unknown zygosity is valid-but-unrecorded, never guessed.
- Constructors: BirthEvent.Single / Identical / Fraternal / UnknownZygosity.

## Display: person cards default, genogram shapes optional
- Default tree keeps normal person cards/icons/badges
  (TreeDisplayMode.PersonCards). Square/circle/diamond genogram
  shapes are a quick-and-dirty OPTIONAL toggle only
  (TreeDisplayMode.GenogramShapes), per project author 2026-12-28.
- Multiple birth is ALWAYS called out — badge + sibling grouping
  on the birth event — even when zygosity is Unknown. Unknown is
  first-class (amber ⫿? badge), never a missing badge.

## Genogram symbols (implemented as layout data)
- `Genogram/GenogramSymbols.cs`: shape by sex (square male, circle
  female, diamond unknown), connector per child: SingleVertical,
  FraternalV (plain V, no bar), IdenticalBar (horizontal bar joining
  identical siblings' lines, standard genogram convention),
  identical-group index, badge per birth (identical/fraternal/mixed/
  unknown with DNA tooltip).
- Renderer (designed, no UI yet): parents' line drops to the birth
  event point; sibling lines fan from that point; identical sets get
  the bar; badge on the birth event; click birth event to edit
  multiplicity/zygosity with only valid combinations offered.

## DNA implications (implemented)
- Identical: ~100% sharing (~3,400+ cM). DuplicateKitWarning before
  merging kits / calling a near-total match a duplicate — identical
  twins are two people with near-identical kits, never merged.
- Fraternal: ~50%, ordinary full siblings.
- Reconstructed kits: tested identical twin fills sibling's
  reconstructed kit at weight 1.0, fraternal ~0.5 expected,
  unknown zygosity = no transfer until recorded.
- ExpectedSharedPercent returns null for non-siblings and unknown
  zygosity — no prediction without the fact.

## Cypher / AI (implemented)
- BirthEvent label + BORN_IN edges (identicalGroup property);
  schema text explains sibling/zygosity queries to the AI layer, e.g.
  MATCH (p:Person)-[:BORN_IN]->(b:BirthEvent) WHERE b.zygosity='Mixed'.

## Designed only
- Tree renderer drawing genogram connectors/bars/badges; birth-event
  editor UI; GEDCOM import inferring multiple birth from same-date
  siblings (must stay a suggestion — same date ≠ same birth event,
  and zygosity is never inferred from dates); segment transfer engine
  applying ReconstructedTransferWeight.
