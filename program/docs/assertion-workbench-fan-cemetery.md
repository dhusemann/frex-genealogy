# Assertion workbench + FAN + cemetery + forensic mode (2026-12-31)

Project author: a person has one birth date and one death date; evidence
determines that. Assertions are worked bench-style; the current
working conclusion is presented on the top-level card.

## Workbench (`src/Genealogy.Graph/Workbench/`)
- `Assertion` — GUID, person, predicate (birth/death/parents/marriage…),
  value, citation, asserted-by, evidence kind, confidence. Losing
  assertions are never deleted.
- `PersonCard` — exactly one conclusion per predicate (one birth, one
  death). Living masked. Conflicts stay underneath.
- Transparent scoring with reasons per point: primary record 3.0,
  DNA alignment 2.5, cemetery 2.0, FAN 1.5, secondary 1.5,
  oral 0.5, online tree 0.25 (common acceptance is not evidence;
  nine copied trees lose to one county record — tested).
- `NegativeEvidence` — searched what, where, when, how thorough, and
  what was expected if the claim were true. Absence counts only when
  the record should exist there.
- `DnaAlignment` — aligned / does-not-align per hypothesis.
  Non-alignment is negative evidence (−2.5, uncapped). Low-teens cM
  alignment is labelled weak and capped at +0.75: direction may hold,
  individual placement weak, never forced.
- Strength: Unresolved / Weak / Possible / Probable / Proven from
  score + margin over runner-up. Placed ≠ proven.

## FAN cluster
Friends, Associates/acquaintances, Neighbors (+ witnesses, bondsmen,
household). Cluster by person/place/year, repeated-surname signals,
FAN links convert to workbench assertions for a hypothesis.

## Cemetery — the ultimate FAN
`Burial`: cemetery, section, lot, plot, monument, sexton record, lot
owner, year. Adjacency: shared monument 0.95, same lot/section 0.90,
adjacent plots 0.70, same section 0.35. Adjacency feeds FAN as
CemeteryNeighbor links with sexton citation.

## Forensic guide mode — a setting, not a credential
`ForensicSettings.Enabled` on/off; team roles LeadReviewer /
Collector / DnaAnalyst / ReportWriter / Observer. Team collects, lead
reviews and signs; only lead can sign/accept conclusion. Checklist:
citations, conflicts shown, negative evidence, DNA alignment,
consent for living, chain of custody, no credential claimed.
Report markdown export states plainly it does not claim a forensic
genealogist credential and is not legal advice. (CAFG full credential
needs ~1,000 forensic hours etc. — not claimed here.)

## Synthetic Elias Hartwell fixture (invented names)
Ashford vs Mercer parents: Ashford built blind backtracking cousin DNA
matches, Cedar, Example FAN (Elias/Martha marriage 8 Mar 1845;
Eliza Linden–Fletcher Ashfurd 1846; Malon Linden–Mary Ann Ashford 1847;
1850 census Elias p.395, Linden p.396). Mercer = online-tree common
acceptance, online-tree weight, DNA non-alignment + negative
evidence → scores below zero. Marriage 1845 beats abt 1862 (no
child b.1861 anomaly). Next-generation Ashford DNA low teens = weak.
Cemetery demo rows are synthetic, labelled.

## API / UI
`GET /api/workbench?forensic=true|false`, `GET /api/workbench/report`.
Tab: Workbench + FAN + cemetery; forensic checkbox; card first,
conflicts/DNA/negative/FAN/cemetery/checklist below; report download.

## Gaps
Api endpoint serves the synthetic fixture; assertions/negative
  evidence/DNA alignment persist via the FREX store
  (docs/persistence.md), real-tree wiring of the endpoint pending, no
assertion editor UI, no cemetery import (Find a Grave/sexton CSV),
scoring weights are transparent defaults not calibrated probabilities,
report is markdown only (no PDF/affidavit), FAN auto-extraction from
census/witness tags not built.
