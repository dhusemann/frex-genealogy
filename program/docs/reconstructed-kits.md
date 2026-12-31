# Reconstructed ancestor kits — design

project author idea (2026-12-28): each person without DNA starts
building a kit as DNA passes through them. Every non-tested
person gets a virtual/reconstructed kit accumulating segment
evidence from tested descendants (and spouse/children where
applicable), Lazarus-style.

## Rules
- Reconstructed ≠ tested. Never present as a real kit; UI label
  is always "Reconstructed (virtual) — not a tested kit".
- Coverage is partial and estimated; overlaps double-count
  until position-aware merging exists.
- Each segment records: source tested kit, service, chromosome,
  start/end positions if known, cM, SNP count, descent path
  through the person, confidence, conflict note, memo.
- Conflicts (incompatible assignments) are stored, not hidden.

## Implemented
- C#: `src/Genealogy.Dna/Reconstruction/ReconstructedKit.cs`
  (KitKind, ReconstructedKit, SegmentEvidence, coverage estimate).
- Python: schema v6 `reconstructed_kits` + `segment_evidence`,
  `src/dna_cluster/reconstruction.py`
  (ensure/add/coverage), tested in tests/test_reconstruction.py.

## Designed only
- Automatic assignment of descendant segments up the tree,
  triangulation/conflict detection, position-aware coverage
  merging, spouse/child inference, person-view coverage panel.
