# Worked-data importers/interpreters (2026-12-28)

Program interprets data already worked on. Provenance (format/file/row)
on every record; unknown fields kept raw; nothing invented.

- Ancestry match CSV: Match Name/Shared cM/Segments/GUID/relationship/
  side/unweighted/longest; home kit from argument, URL, or
  "Test <guid>" filename.
- ThruLines CSV: real export headers; ancestor, family line, DNA/tree
  relationship, confidence, meioses, proposed Path (hypothetical,
  never proven), tree/owner, review columns kept raw.
- GEDCOM worked data: DNA Markers GUID facts (EVEN/TYPE/DESC, _DNA),
  match notes, picture filename status, _TAG tags; unknown tags raw.
- Match notes: cM/segments, longest, GUID, kit owner, MRCA couple,
  A > B > C path, relationship text, NEEDS INVESTIGATION flag.
  Absent fields stay null.
- Tags/picture: black solid/placed, blue unplaced, orange abnormal;
  connector/match/both roles; service tokens; Multi Path.
- Python SQLite (dna-clustering-python schema v1-v6): all tables read
  raw; tester_kits/profiles/match_observations become observations
  when GUIDs parse; non-GUID ids stay raw with warning; unknown
  tables inventoried.
- Python inbox CSVs: classified by headers (Ancestry / ThruLines /
  23andMe / shared matches / generic / tags-picture); unknown files
  quarantined with raw headers, not guessed.

Samples: samples/worked-data/ (synthetic).
