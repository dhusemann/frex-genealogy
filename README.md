# FREX Genealogy

FREX (placeholder name, pending trademark clearance) is a research-exchange
format for genealogy: people, families, assertions with evidence, DNA match
observations (never raw DNA), genograms, and places — including a local
sub-level for sharing your own location additions on top of a standard
reference base.

## Layout

- `spec/` — the FREX specification: v0.1, v0.2, and current **v0.2.1**
  (adds the places profile and local sub-level location exchange).
- `program/` — reference program (C# / .NET): GEDCOM 5.5.1/7 validator and
  editor, vendor-file readers, DNA match/workbench tools, assertion
  workbench with FAN and cemetery support, location database layer, and
  FREX place sharing. See `program/README.md` and `program/docs/`.

## Design commitments

- Database independent; canonical exchange is files (JSONL), not a vendor DB.
- Never carries full raw DNA data — observations, cM, and segments only.
- One birth/death conclusion per person, evidence decides; losing assertions
  and negative evidence are kept, not deleted.
- Social-group relationship naming is open vocabulary, never forced into
  blood-kin terms.
- Consent and licence travel per record; local additions are never silently
  overwritten by an upstream reference base.

## Licences

- Reference program code: Apache License 2.0 (see `LICENSE`).
- Specification text in `spec/`: Creative Commons Attribution 4.0
  International (CC BY 4.0) — see `spec/LICENSE.md`.

Sample data in this repository is synthetic. No real tree, DNA kit, or
personal data is included.
