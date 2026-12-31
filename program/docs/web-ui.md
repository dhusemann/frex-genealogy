# Web UI visuals (2026-12-28, Project author: "Build web UI visuals first")

ASP.NET Core Api serves static HTML/CSS/JS from
`src/Genealogy.Api/wwwroot/` — no npm build step.

Run: `dotnet run --project src/Genealogy.Api` then open
http://localhost:5000 (or printed URL).

Views: TMG modernized person view (header, badges, flags, memo,
parents/children, tag/event list with witnesses + per-tag citations,
research log); tree person cards with biological vs legal icons/line
styles + legend + All/Biological/Legal filter; multiple-birth callout
always (twins, zygosity unknown); cluster graph (members + shared-match
edges); placement review approve/reject (placed != accepted, approval
credits reconstructed virtual kits); Cypher query box (read-only) +
AI generate stub; dark/light mode; search (Ctrl+K).

Endpoints: GET /api/health, /api/demo, /api/clusters, /api/placements;
POST /api/placements/{id}/approve|reject, /api/cypher, /api/ai/cypher.

Data: synthetic demo only (invented people/kits). Placements/clusters
are the real blind DNA-to-tree engine on SyntheticSample; Cypher runs
on the real executor. Gaps: no persistence, no real CSV/GEDCOM loader
into UI yet, AI offline stub (no live LLM), tree is card layout not a
drawn pedigree/genogram canvas, no editing.

Import dialogs: Kit management → Import kit… and Tree → Import
GEDCOM… modals (preview counts/rows/warnings/duplicates/progress,
confirm once, cancel discards; dark mode default).
