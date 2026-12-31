"use strict";
const $=s=>document.querySelector(s), esc=s=>String(s??"").replace(/[&<>"]/g,c=>({"&":"&amp;","<":"&lt;",">":"&gt;",'"':"&quot;"}[c]));
let demo=null, selected="p-ada";
// Protected-zip detection in the browser: scan zip central-directory
// headers (PK\x01\x02) for general-purpose bit 0 (encrypted). The
// password field shows only when an encrypted entry is detected;
// it is sent once with the upload and cleared right after.
async function zipIsEncrypted(file){
  if(!file)return false;
  try{
    const buf=new Uint8Array(await file.arrayBuffer());
    for(let i=0;i+10<buf.length;i++){
      if(buf[i]===0x50&&buf[i+1]===0x4b&&buf[i+2]===0x01&&buf[i+3]===0x02){
        const flags=buf[i+8]|(buf[i+9]<<8);
        if(flags&1)return true;
      }
    }
  }catch(e){/* not a zip */}
  return false;
}
function wirePassword(fileSel,wrapSel){
  const input=$(fileSel); if(!input)return;
  input.addEventListener("change",async()=>{
    const enc=await zipIsEncrypted(input.files[0]);
    $(wrapSel).hidden=!enc;
  });
}
wirePassword("#val-file","#val-password-wrap");
wirePassword("#ki-file","#ki-password-wrap");
wirePassword("#gi-file","#gi-password-wrap");
wirePassword("#vendor-file","#vendor-password-wrap");
const takePassword=sel=>{const el=$(sel);const v=el?el.value:"";if(el)el.value="";return v;};
const ftmProbeHtml=p=>`<h3>FTM probe — ${esc(p.fileName)} (${esc(p.kind)}, ${p.fileSizeBytes} bytes)</h3>
  <p>Zip container: ${p.isZipContainer} · encrypted: ${p.isEncrypted} (${esc(p.encryptionSummary)}) ·
  embedded tree: ${esc(p.embeddedTreeEntry||"none")} · embedded GEDCOM: ${esc(p.embeddedGedcomEntry||"none")} ·
  media: ${p.mediaEntryCount} entries (${p.mediaBytes} bytes)</p>
  ${p.entries.length?`<table><tr><th>Entry</th><th>Size</th><th>Encryption</th></tr>${p.entries.map(e=>`<tr><td>${esc(e.name)}</td><td>${e.size}</td><td>${esc(e.encryption)}${e.aesKeySize?"-"+e.aesKeySize:""}</td></tr>`).join("")}</table>`:""}
  <p>SQLite: ${p.isSqlite}. ${esc(p.sqliteNote||"")}</p>
  ${p.tables.length?`<table><tr><th>Table</th><th>Rows</th><th>Columns</th></tr>${p.tables.map(t=>`<tr><td>${esc(t.name)}</td><td>${t.rowCount??"?"}</td><td>${esc(t.columns.join(", "))}</td></tr>`).join("")}</table>`:""}
  <p>Heuristic people: ${p.heuristicPersonCount??"unknown"} · families: ${p.heuristicFamilyCount??"unknown"} ·
  full import supported: ${p.fullImportSupported}</p>
  <ul>${p.notes.map(n=>`<li>${esc(n)}</li>`).join("")}</ul>`;
const badgeGlyph={"dna-tested":"🧬 DNA tested","reconstructed-kit":"◐ Reconstructed kit (virtual)","brick-wall":"🧱 Brick wall","living":"● Living","multiple-birth":"⫿? Multiple birth"};
const badges=p=>p.badges.map(b=>`<span class="badge ${esc(b)}">${esc(badgeGlyph[b]||b)}</span>`).join("");
const nameOf=id=>demo.people.find(p=>p.id===id)?.name||id;

document.querySelectorAll("#tabs button").forEach(b=>b.onclick=()=>{
  document.querySelectorAll("#tabs button").forEach(x=>x.classList.toggle("active",x===b));
  ["person","tree","clusters","placements","kits","dnabase","cypher","validate","genogram","gedmatch","workbench"].forEach(t=>$("#tab-"+t).hidden=t!==b.dataset.tab);
});
$("#theme").onclick=()=>{const h=document.documentElement,d=h.dataset.theme!=="dark";h.dataset.theme=d?"dark":"light";$("#theme").textContent=d?"☀ Light":"🌙 Dark";};
document.addEventListener("keydown",e=>{if((e.ctrlKey||e.metaKey)&&e.key.toLowerCase()==="k"){e.preventDefault();$("#search").focus();}});
$("#search").oninput=e=>renderPeople(e.target.value.toLowerCase());

function renderPeople(q=""){
  $("#people-list").innerHTML=demo.people.filter(p=>p.name.toLowerCase().includes(q))
    .map(p=>`<button class="person-btn" data-id="${p.id}">${esc(p.name)}<br><small>${esc(p.lifespan)}</small> ${badges(p)}</button>`).join("")||"<p>No matches.</p>";
  document.querySelectorAll(".person-btn").forEach(b=>b.onclick=()=>{selected=b.dataset.id;renderPerson();});
}
function renderPerson(){
  const p=demo.people.find(x=>x.id===selected); if(!p)return;
  const rel=(list,label)=>list.length?`<h3>${label}</h3><ul>${list.map(r=>`<li>${esc(nameOf(r.id))} <span class="badge">${esc(r.kind)}</span></li>`).join("")}</ul>`:"";
  $("#person-view").innerHTML=`<div class="card"><h2>${esc(p.name)}</h2><p>${esc(p.lifespan)} ${badges(p)}</p>
    <p class="flag">Flags: ${p.flags.map(esc).join(" · ")||"—"}</p><p><b>Memo:</b> ${esc(p.memo)}</p>
    ${rel(p.parents,"Parents")}${rel(p.children,"Children")}
    <h3>DNA kits</h3>${p.kits&&p.kits.kits.length?`<ul>${p.kits.kits.map(k=>`<li><span class="badge">${esc(k.badge)}</span> ${esc(k.kitName)} <small>${esc(k.kitId)} · ${esc(k.linkBasis)}</small></li>`).join("")}</ul>`:"<p>No tested kits.</p>"}
    ${p.kits&&p.kits.reconstructedKit?`<p><span class="badge reconstructed-kit">◐ ${esc(p.kits.reconstructedKit.label)}</span></p>`:""}
    ${p.kits&&p.kits.warnings.length?`<p class="callout">${p.kits.warnings.map(esc).join("<br>")}</p>`:""}
    <h3>Tags / events</h3><table><tr><th>Tag</th><th>Date</th><th>Place</th><th>Memo / witnesses</th><th>Citations</th></tr>
    ${p.tags.map(t=>`<tr><td><b>${esc(t.type)}</b>${t.primary?" ★":""}</td><td>${esc(t.date)}</td><td>${esc(t.place)}</td>
      <td>${esc(t.memo)}<br><small>${t.witnesses.map(esc).join(", ")}</small></td><td>${t.citations.map(esc).join("<br>")}</td></tr>`).join("")}</table>
    <h3>Research log</h3><ul>${demo.researchLog.map(r=>`<li>${esc(r.date)} — ${esc(r.entry)}</li>`).join("")}</ul></div>`;
}
function renderTree(){
  const f=$("#tree-filter").value;
  const keep=k=>f==="all"||(f==="biological"&&k==="Biological")||(f==="legal"&&["Biological","Adoptive","LegalGuardian"].includes(k));
  $("#legend").innerHTML=demo.legend.map(l=>`<span class="badge" title="${esc(l.tooltip)}" style="color:${esc(l.color)}">${esc(l.glyph)} ${esc(l.kind)} (${esc(l.lineStyle)})</span>`).join("");
  $("#birth-callouts").innerHTML=demo.birthEvents.map(b=>`<div class="callout">${esc(b.callout)}: ${b.children.map(id=>esc(nameOf(id))).join(" + ")} — ${esc(b.label)}</div>`).join("");
  $("#tree").innerHTML=demo.people.map(p=>`<div class="card tree-card"><b>${esc(p.name)}</b><br><small>${esc(p.lifespan)}</small><br>${badges(p)}
    ${demo.links.filter(l=>l.parentId===p.id&&keep(l.kind)).map(l=>`<div class="link-${esc(l.kind.toLowerCase())}">↓ ${esc(l.kind)} → ${esc(nameOf(l.childId))}</div>`).join("")}</div>`).join("");
}
$("#tree-filter").onchange=renderTree;

async function renderClusters(){
  const d=await(await fetch("/api/clusters")).json();
  $("#clusters").innerHTML=d.clusters.map(c=>`<div class="card"><h3>Cluster ${esc(c.clusterId.slice(0,18))}… density ${c.density}</h3>
    ${c.members.map(m=>`<span class="cluster-dot">${esc(m.name)}<br><small>${m.sharedCentimorgans??"—"} cM to home</small></span>`).join("")}</div>`).join("")
    +`<div class="card"><h3>Shared-match edges</h3><ul>${d.sharedEdges.map(e=>`<li>${esc(e.a)} — ${esc(e.b)}: ${e.sharedCentimorgans} cM</li>`).join("")}</ul></div>`;
}
async function renderPlacements(){
  const d=await(await fetch("/api/placements")).json();
  $("#placements").innerHTML=`<p>${esc(d.note)} Reconstructed kits credited: ${d.reconstructedKits} (virtual, never tested).</p>`
    +d.placements.map(p=>`<div class="card"><b>${esc(p.matchKitName)}</b> — ${p.sharedCentimorgans} cM/${p.segmentCount} seg ·
      best ${esc(p.bestRelationship)} · tier ${esc(p.tier)} · state <b>${esc(p.state)}</b> · confidence ${p.confidence}
      <br><small>Path: ${p.path.map(esc).join(" → ")}</small>
      <ul>${p.evidence.map(e=>`<li>[${esc(e.kind)}] ${esc(e.description)}</li>`).join("")}</ul>
      <button class="approve" data-act="approve" data-id="${esc(p.placementId)}">Approve</button>
      <button class="reject" data-act="reject" data-id="${esc(p.placementId)}">Reject</button></div>`).join("");
  document.querySelectorAll("#placements button").forEach(b=>b.onclick=async()=>{
    await fetch(`/api/placements/${encodeURIComponent(b.dataset.id)}/${b.dataset.act}`,{method:"POST"}); renderPlacements();});
}
async function renderKits(){
  const d=await(await fetch("/api/kits")).json();
  $("#kit-list").innerHTML=`<p>${esc(d.note)}</p>${(d.managers||[]).map(m=>`<div class="card"><b>Manager: ${esc(m.name)}</b> — supports ${m.kitsSupported} kits for ${m.personsSupported} people. ${esc(m.note)}<ul>${m.assignments.map(a=>`<li>${esc(a.person)}${a.kitId?" (one kit)":" (all kits)"}: <span class="badge">${esc(a.permission)}</span> ${esc(a.note)}</li>`).join("")}</ul></div>`).join("")}<table><tr><th>Kit</th><th>Service</th><th>Owner</th><th>Manager (support, ≠ owner)</th><th>Control</th><th>Status</th><th>Primary</th><th>Last import</th><th>Last review</th></tr>
    ${d.kits.map(k=>`<tr><td><b>${esc(k.kitName)}</b><br><small>${esc(k.kitId)}</small></td><td><span class="badge">${esc(k.service)}</span></td>
      <td>${esc(k.owner||"—")}</td><td>${(k.managers||[]).map(m=>`${esc(m.name)} <span class="badge">${esc(m.permission)}</span>`).join("<br>")||"—"}</td><td><span class="badge">${esc(k.control)}</span></td><td>${esc(k.status)}</td>
      <td>${k.isPrimary?"★ primary":""}</td><td>${esc(k.lastImportUtc||"—")}</td><td>${esc(k.lastReviewUtc||"—")}</td></tr>`).join("")}</table>`;
  $("#kit-audit").innerHTML=`<ul>${d.auditHistory.slice(-30).map(h=>`<li>${esc(h.atUtc)} — ${esc(h.actor)} · ${esc(h.action)}: ${esc(h.detail)}</li>`).join("")}</ul>`;
  const q=await(await fetch("/api/kits/review-queue")).json();
  $("#review-queue").innerHTML=`<p>${esc(q.note)}</p>`+q.items.map(i=>`<div class="card">
    <b>${esc(i.title)}</b> <span class="badge">${esc(i.rule)}</span> <span class="badge">${esc(i.severity)}</span>
    state <b>${esc(i.state)}</b><br>${esc(i.detail)}<br><small>Proposed: ${esc(i.proposedAction)}</small><br>
    <button class="approve" data-act="approve" data-id="${esc(i.id)}">Approve proposal</button>
    <button class="reject" data-act="hold" data-id="${esc(i.id)}">Hold</button></div>`).join("");
  document.querySelectorAll("#review-queue button").forEach(b=>b.onclick=async()=>{
    await fetch(`/api/kits/review-queue/${encodeURIComponent(b.dataset.id)}/${b.dataset.act}`,{method:"POST"}); renderKits();});
}
function renderRealTree(d){
  $("#real-tree-status").textContent=d.loaded
    ? `${d.note} Source: ${d.source}. ${d.peopleCount} people, ${d.familiesCount} families, ${d.livingCount} living, ${d.dnaMarkerCount} DNA Markers GUIDs.`
    : d.note;
  if(d.merge)$("#real-tree-status").textContent+=` Overlay: ${d.merge.matchedPeople} matched, ${d.merge.addedPeople} added people; ${d.merge.conflicts.length} conflicts (base kept).`;
  $("#real-tree-people").innerHTML=d.loaded
    ? `<ul>${d.people.map(p=>`<li><b>${esc(p.name)}</b> ${esc(p.birthDate||"")}–${esc(p.deathDate||"")} <span class="badge">${esc(p.picture)}</span> <span class="badge">${esc(p.role)}</span>${p.dnaMarkerGuids.length?` <small>DNA Markers: ${p.dnaMarkerGuids.map(esc).join(", ")}</small>`:""}</li>`).join("")}</ul>`
    : "";
}
$("#load-sample-tree").onclick=async()=>{
  const r=await fetch("/api/tree/sample",{method:"POST"}); renderRealTree(await r.json());};
const showRows=d=>d.error?("Error: "+d.error):[(d.columns||[]).join(" | "),...(d.rows||[]).map(r=>Object.values(r).join(" | "))].join("\n");
$("#run-cypher").onclick=async()=>{
  const r=await fetch("/api/cypher",{method:"POST",headers:{"Content-Type":"application/json"},body:JSON.stringify({query:$("#cypher").value})});
  $("#cypher-out").textContent=showRows(await r.json());};
$("#run-ai").onclick=async()=>{
  const r=await fetch("/api/ai/cypher",{method:"POST",headers:{"Content-Type":"application/json"},body:JSON.stringify({question:$("#ai-q").value})});
  const d=await r.json();
  $("#cypher-out").textContent=d.error?("Error: "+d.error):`Provider: ${d.provider}\nCypher: ${d.cypher}\n${d.explanation}\n\n${showRows(d)}`;
  if(d.cypher)$("#cypher").value=d.cypher;};

async function renderDnaBase(){
  const d=await(await fetch("/api/dna-base")).json();
  $("#dna-base").innerHTML=`<div class="card"><b>${esc(d.name)}</b> · stage <b>${esc(d.stage)}</b><br>
    <small>${esc(d.workflow)}</small><br>${d.kitCount} kits · ${d.matchCount} match observations ·
    tree ${d.treeLoaded?`loaded (${d.treePeople} people)`:"not imported yet"}
    <ul>${d.history.map(h=>`<li>${esc(h)}</li>`).join("")}</ul>
    ${d.links.length?`<h3>Kit → tree links</h3><ul>${d.links.map(l=>`<li>${esc(l.kitName)} → ${esc(l.treePerson)} (${esc(l.treeXref)}) <span class="badge">${esc(l.basis)}</span></li>`).join("")}</ul>`:""}
    ${d.reconcile?`<h3>Reconcile report</h3><p>Auto-linked ${d.reconcile.autoLinked} · confirmed ${d.reconcile.confirmedLinked} ·
      unmatched kits ${d.reconcile.unmatchedKitGuids.length} · unmatched tree markers ${d.reconcile.unmatchedTreeMarkerGuids.length} ·
      duplicate marker GUIDs ${d.reconcile.duplicateTreeMarkerGuids.length}</p>
      <ul>${d.reconcile.placementReconciliations.map(p=>`<li>${esc(p)}</li>`).join("")}</ul>
      <p class="note">${d.reconcile.notes.map(esc).join(" ")}</p>`:""}</div>`;
}
[["db-reset","reset"],["db-dna","import-demo-dna"],["db-tree","import-sample-tree"],["db-reconcile","reconcile"]]
.forEach(([id,act])=>$("#"+id).onclick=async()=>{
  const r=await fetch(`/api/dna-base/${act}`,{method:"POST"});
  const d=await r.json();
  if(d.error){$("#dna-base").innerHTML=`<div class="callout">Error: ${esc(d.error)}</div>`;return;}
  renderDnaBase();});

// ---- Import dialogs (kit + GEDCOM): preview -> confirm/cancel ----
const previewTable=rows=>{
  if(!rows||!rows.length)return "<p>No preview rows.</p>";
  const cols=[...new Set(rows.flatMap(r=>Object.keys(r)))];
  return `<div class="preview-scroll"><table><tr>${cols.map(c=>`<th>${esc(c)}</th>`).join("")}</tr>${
    rows.map(r=>`<tr>${cols.map(c=>`<td>${esc(r[c]??"")}</td>`).join("")}</tr>`).join("")}</table></div>`;
};
const warnList=(title,items,cls="")=>items&&items.length
  ?`<h3>${esc(title)}</h3><ul class="${cls}">${items.map(w=>`<li>${esc(w)}</li>`).join("")}</ul>`:"";
const fillSelect=(id,values,blankLabel)=>{
  $(id).innerHTML=(blankLabel?`<option value="">${esc(blankLabel)}</option>`:"")
    +values.map(v=>typeof v==="string"
      ?`<option value="${esc(v)}">${esc(v)}</option>`
      :`<option value="${esc(v.value)}">${esc(v.label)}</option>`).join("");
};

let kiPreviewId=null;
async function openKitImport(){
  const d=await(await fetch("/api/kits/import/options")).json();
  fillSelect("#ki-format",d.formats); fillSelect("#ki-service",d.services);
  fillSelect("#ki-permission",d.permissions); fillSelect("#ki-duplicates",d.duplicatePolicies);
  fillSelect("#ki-owner",d.people.map(p=>({value:p.personId,label:p.name})),"— none / new owner below —");
  fillSelect("#ki-manager",d.managers.map(m=>({value:m.managerId,label:m.name})),"— none / new manager below —");
  $("#ki-preview").innerHTML=`<p class="note">${esc(d.note)}</p>`;
  $("#ki-confirm-btn").disabled=true; kiPreviewId=null;
  $("#kit-import-dialog").showModal();
}
$("#open-kit-import").onclick=openKitImport;
$("#ki-preview-btn").onclick=async()=>{
  const f=$("#ki-file").files[0];
  if(!f){$("#ki-preview").innerHTML='<p class="error">Choose a file first — nothing imported.</p>';return;}
  const form=new FormData(); form.append("file",f);
  form.append("format",$("#ki-format").value); form.append("service",$("#ki-service").value);
  form.append("ownerPersonId",$("#ki-owner").value); form.append("ownerName",$("#ki-owner-name").value);
  form.append("homeKitId",$("#ki-home-guid").value.trim()); form.append("homeKitName",$("#ki-home-name").value);
  form.append("managerId",$("#ki-manager").value); form.append("managerName",$("#ki-manager-name").value);
  form.append("permission",$("#ki-permission").value);
  form.append("duplicatePolicy",$("#ki-duplicates").value);
  form.append("makePrimary",$("#ki-primary").checked?"true":"false");
  form.append("password",takePassword("#ki-password"));
  $("#ki-preview").innerHTML="<p>Parsing preview… registry unchanged.</p>";
  const r=await fetch("/api/kits/import/preview",{method:"POST",body:form});
  const d=await r.json();
  if(d.error){$("#ki-preview").innerHTML=`<p class="error">Error: ${esc(d.error)}</p>`;return;}
  kiPreviewId=d.previewId;
  $("#ki-confirm-btn").disabled=!d.canConfirm;
  const c=d.counts;
  $("#ki-preview").innerHTML=`<h3>Preview — ${esc(d.fileName)} (${esc(d.detectedFormat)}, ${d.fileSizeBytes} bytes)</h3>
    <p>${esc(d.note)} Provenance: ${esc(d.provenance.sourceFormat)} / ${esc(d.provenance.sourceName)}</p>
    <p>Rows ${c.rows} · kits ${c.kits} (${c.newKits} new, ${c.existingKits} existing) ·
    duplicate GUIDs in file ${c.duplicateGuidsInFile} · matches ${c.matches} · people ${c.people}
    ${d.homeKitId?`· home kit ${esc(d.homeKitId)}`:"· no home kit identified"}</p>
    ${warnList("Errors",d.errors,"error")}${warnList("Warnings",d.warnings,"warnings")}
    ${previewTable(d.rows)}`;
};
$("#ki-confirm-btn").onclick=async()=>{
  if(!kiPreviewId)return;
  const r=await fetch(`/api/kits/import/${encodeURIComponent(kiPreviewId)}/confirm`,{method:"POST"});
  const d=await r.json();
  if(d.error){$("#ki-preview").innerHTML=`<p class="error">Error: ${esc(d.error)}</p>`;return;}
  const i=d.import;
  $("#ki-preview").innerHTML=`<h3>Imported ${esc(i.fileName)}</h3>
    <p>Registered ${i.kitsRegistered} · skipped existing ${i.kitsSkippedExisting} ·
    refreshed ${i.kitsRefreshed} · matches observed ${i.matchesObserved}
    ${i.madePrimary?"· home kit made primary":""}</p>${warnList("Notes",i.notes)}`;
  $("#ki-confirm-btn").disabled=true; kiPreviewId=null; renderKits();
};
$("#ki-cancel-btn").onclick=async()=>{
  if(kiPreviewId)await fetch(`/api/kits/import/${encodeURIComponent(kiPreviewId)}/cancel`,{method:"POST"});
  kiPreviewId=null; $("#kit-import-dialog").close();
};

let giPreviewId=null;
$("#open-gedcom-import").onclick=async()=>{
  const d=await(await fetch("/api/tree/import/options")).json();
  $("#gi-preview").innerHTML=`<p class="note">${esc(d.note)}</p>
    <p>Current tree: ${d.currentTreeLoaded?`${d.currentTreePeople} people from ${esc(d.currentTreeSource)}`:"none loaded"} · known kits ${d.knownKits}</p>`;
  $("#gi-progress").hidden=true; $("#gi-progress").value=0;
  $("#gi-confirm-btn").disabled=true; giPreviewId=null;
  $("#gedcom-import-dialog").showModal();
};
$("#gi-preview-btn").onclick=async()=>{
  const f=$("#gi-file").files[0];
  if(!f){$("#gi-preview").innerHTML='<p class="error">Choose a GEDCOM file first — current tree unchanged.</p>';return;}
  const form=new FormData(); form.append("file",f);
  form.append("mode",$("#gi-mode").value); form.append("source",$("#gi-source").value);
  form.append("maskLiving",$("#gi-mask").checked?"true":"false");
  form.append("linkDnaMarkers",$("#gi-link").checked?"true":"false");
  form.append("sameSourceXrefs",$("#gi-xrefs").checked?"true":"false");
  form.append("password",takePassword("#gi-password"));
  const bar=$("#gi-progress"); bar.hidden=false; bar.removeAttribute("value");
  $("#gi-preview").innerHTML="<p>Uploading + streaming parse… current tree unchanged.</p>";
  const r=await fetch("/api/tree/import/preview",{method:"POST",body:form});
  const d=await r.json();
  if(d.error){bar.hidden=true;$("#gi-preview").innerHTML=`<p class="error">Error: ${esc(d.error)}</p>`;return;}
  giPreviewId=d.previewId;
  $("#gi-confirm-btn").disabled=!d.canConfirm;
  const last=(d.progress||[]).at(-1);
  bar.value=last?last.fraction:1;
  const c=d.counts,m=d.markerReport,o=d.overlayPreview;
  $("#gi-preview").innerHTML=`<h3>Preview — ${esc(d.fileName)} (${esc(d.mode)} / ${esc(d.source)}, ${d.fileSizeBytes} bytes)</h3>
    <p>${esc(d.note)} Provenance: ${esc(d.provenance.sourceFormat)} / ${esc(d.provenance.sourceName)}
    ${last?`· parsed ${last.recordsRead} records, ${last.peopleLoaded} people (${Math.round(last.fraction*100)}%)`:""}</p>
    <p>People ${c.people} · families ${c.families} · living ${c.living}${d.maskLiving?" (masked)":""} ·
    DNA Markers ${c.dnaMarkers} (${c.uniqueDnaMarkers} unique, ${c.duplicateDnaMarkers} duplicate,
    ${c.markersMatchingKnownKits} matching known kits, ${c.markersUnmatchedToKits} unmatched) ·
    duplicate people ${c.duplicatePeople}</p>
    ${o?`<p>Overlay preview: ${o.matchedPeople} matched, ${o.addedPeople} added people;
      ${o.matchedFamilies} matched, ${o.addedFamilies} added families; ${o.conflicts.length} conflicts (base kept).</p>`:""}
    <h3>DNA Markers linking ${m.linkingEnabled?"ON":"OFF"}</h3>
    <p>Auto-linked ${m.autoLinked.length} · duplicate marker GUIDs ${m.duplicateMarkerGuids.length} ·
    unmatched marker GUIDs ${m.unmatchedMarkerGuids.length}</p>
    ${m.autoLinked.length?`<ul>${m.autoLinked.map(l=>`<li>${esc(l.kitName)} → ${esc(l.treePerson)} (${esc(l.treeXref)}) [${esc(l.basis)}]</li>`).join("")}</ul>`:""}
    ${warnList("Marker notes",m.notes)}
    ${warnList("Errors",d.errors,"error")}${warnList("Warnings",d.warnings,"warnings")}
    ${d.ftmProbe?ftmProbeHtml(d.ftmProbe):""}
    ${previewTable(d.rows)}`;
};
$("#gi-confirm-btn").onclick=async()=>{
  if(!giPreviewId)return;
  const r=await fetch(`/api/tree/import/${encodeURIComponent(giPreviewId)}/confirm`,{method:"POST"});
  const d=await r.json();
  if(d.error){$("#gi-preview").innerHTML=`<p class="error">Error: ${esc(d.error)}</p>`;return;}
  renderRealTree(d.tree);
  $("#gi-preview").innerHTML=`<h3>Imported ${esc(d.fileName)} (${esc(d.mode)} / ${esc(d.source)})</h3>
    <p>People ${d.people} · families ${d.families} · living ${d.living} · DNA Markers ${d.dnaMarkers}
    ${d.mergeReport?`· overlay matched ${d.mergeReport.matchedPeople}, added ${d.mergeReport.addedPeople}`:""}</p>
    <p>DNA Markers linking ${d.markerReport.linkingEnabled?"ON":"OFF"}: auto-linked ${d.markerReport.autoLinked.length},
    duplicates ${d.markerReport.duplicateMarkerGuids.length}, unmatched ${d.markerReport.unmatchedMarkerGuids.length}</p>
    ${warnList("Notes",d.notes)}`;
  $("#gi-confirm-btn").disabled=true; giPreviewId=null;
};
$("#gi-cancel-btn").onclick=async()=>{
  if(giPreviewId)await fetch(`/api/tree/import/${encodeURIComponent(giPreviewId)}/cancel`,{method:"POST"});
  giPreviewId=null; $("#gedcom-import-dialog").close();
};


// Validate & fix GEDCOM tab.
const ruleTable=(rules,examples=3)=>rules.length?`<table><tr><th>Severity</th><th>Rule</th><th>Count</th><th>Examples</th></tr>${rules.map(r=>`<tr><td>${esc(r.severity||"")}</td><td><b>${esc(r.ruleId)}</b></td><td>${r.count}</td><td>${(r.examples||[]).slice(0,examples).map(e=>`line ${e.lineNumber} ${esc(e.xref||"")}: ${esc(e.message)}`).join("<br>")}</td></tr>`).join("")}</table>`:"<p>No issues.</p>";
const validationHtml=d=>`<p>Lines ${d.stats.lines} · individuals ${d.stats.individuals} · families ${d.stats.families} · GEDCOM ${esc(d.stats.gedcomVersion||"?")} · DNA Markers ${d.stats.dnaMarkersEvents} (${d.stats.dnaMarkersUniqueGuids} unique GUIDs)</p><p><b>Errors ${d.errors} · warnings ${d.warnings} · info ${d.infos} · total ${d.totalIssues}</b></p>${ruleTable(d.rules)}${Object.keys(d.customTagCounts||{}).length?`<p>Custom tags: ${Object.entries(d.customTagCounts).sort((a,b)=>b[1]-a[1]).map(([k,v])=>esc(k)+" x"+v).join(", ")}</p>`:""}`;
const valForm=()=>{const f=$("#val-file").files[0];if(!f)return null;const fd=new FormData();fd.append("file",f);fd.append("password",takePassword("#val-password"));return fd;};
$("#val-run").onclick=async()=>{const fd=valForm();if(!fd){$("#val-out").innerHTML='<p class="error">Choose a GEDCOM file first.</p>';return;}$("#val-out").textContent="Validating…";const d=await(await fetch("/api/gedcom/validate",{method:"POST",body:fd})).json();$("#val-out").innerHTML=d.error?`<p class="error">${esc(d.error)}</p>`:(d.ftmProbe?`<p>${esc(d.note||"")}</p>`+ftmProbeHtml(d.ftmProbe):validationHtml(d));};
$("#ftm-probe-btn").onclick=async()=>{const fd=valForm();if(!fd){$("#ftm-out").innerHTML='<p class="error">Choose an .ftm/.ftmb file first.</p>';return;}$("#ftm-out").textContent="Probing…";const d=await(await fetch("/api/ftm/probe",{method:"POST",body:fd})).json();$("#ftm-out").innerHTML=d.error?`<p class="error">${esc(d.error)}</p>`:ftmProbeHtml(d.ftmProbe);};
const fixForm=download=>{const fd=valForm();if(!fd)return null;document.querySelectorAll("[data-fix]").forEach(c=>fd.append(c.dataset.fix,c.checked?"true":"false"));fd.append("stripTags",$("#fix-strip").value);fd.append("download",download?"true":"false");return fd;};
$("#fix-dry").onclick=async()=>{const fd=fixForm(false);if(!fd){$("#fix-out").innerHTML='<p class="error">Choose a GEDCOM file first.</p>';return;}$("#fix-out").textContent="Dry-running fixes…";const d=await(await fetch("/api/gedcom/fix",{method:"POST",body:fd})).json();$("#fix-out").innerHTML=d.error?`<p class="error">${esc(d.error)}</p>`:`<p>${esc(d.note)}</p><p><b>${d.fix.totalFixes} fixes</b> (lines ${d.fix.linesIn} → ${d.fix.linesOut})</p>${ruleTable(d.fix.rules)}<p>Issues before ${d.before.totalIssues} → after ${d.after.totalIssues} (errors ${d.before.errors} → ${d.after.errors})</p>`;};
$("#fix-download").onclick=async()=>{const fd=fixForm(true);if(!fd){$("#fix-out").innerHTML='<p class="error">Choose a GEDCOM file first.</p>';return;}const r=await fetch("/api/gedcom/fix",{method:"POST",body:fd});if(!r.ok){$("#fix-out").innerHTML='<p class="error">Fix failed.</p>';return;}const blob=await r.blob();const a=document.createElement("a");a.href=URL.createObjectURL(blob);a.download=(($("#val-file").files[0]?.name||"").toLowerCase().endsWith(".gdz")?"fixed.gdz":"fixed.ged");a.click();URL.revokeObjectURL(a.href);$("#fix-out").innerHTML="<p>Downloaded fixed file — original untouched.</p>";};


// Genogram + DNA tab: cards and symbols complementary (combined default).
let genoData=null, genoMatch=null, genoPerson=null;
const genoParams=()=>{const q=new URLSearchParams({
  focus:$("#geno-focus").value||"", mode:$("#geno-mode").value,
  emotional:$("#geno-emotional").checked, medical:$("#geno-medical").checked,
  households:$("#geno-households").checked, dna:$("#geno-dna").checked,
  clusters:$("#geno-clusters").checked, maskLiving:$("#geno-mask").checked,
  theme:document.documentElement.dataset.theme});
  if(genoMatch)q.set("match",genoMatch);
  if(genoPerson)q.set("person",genoPerson);
  return q.toString();};
async function renderGenogram(){
  const d=await(await fetch("/api/genogram?"+genoParams())).json();
  genoData=d;
  const sel=$("#geno-focus");
  if(!sel.options.length){
    sel.innerHTML=d.people.map(p=>`<option value="${p.id}">${esc(p.name)}</option>`).join("");
    sel.value=d.focusId;
  }
  $("#geno-canvas").innerHTML=d.svg;
  document.querySelectorAll("#geno-canvas .person, #geno-canvas .person-card").forEach(el=>{
    el.style.cursor="pointer";
    el.onclick=()=>{genoPerson=el.dataset.id||el.dataset.person; renderGenogram();};
  });
  const person=d.people.find(p=>p.id===genoPerson)||d.people.find(p=>p.id===d.focusId);
  if(person)$("#geno-person").innerHTML=`<b>${esc(person.name)}</b><br><small>${esc(person.gender)}${person.birthYear?" · b. "+person.birthYear:""}${person.deathYear?"–"+person.deathYear:""}${person.indexPerson?" · index person":""}</small>`+
    (person.kits.length?`<ul>${person.kits.map(k=>`<li><span style="color:${esc(k.color)}">●</span> ${esc(k.label)}${k.coveragePercent!=null?" "+k.coveragePercent+"%":""}${k.kitId?`<br><small><code>${esc(k.kitId)}</code> <button type="button" onclick="navigator.clipboard.writeText('${esc(k.kitId)}')">copy GUID</button></small>`:""}</li>`).join("")}</ul>`:"<p>Untested — no kit badge.</p>")+
    (person.conditions.length?`<p>Medical: ${person.conditions.map(c=>esc(c.condition)).join(", ")}</p>`:"");
  $("#geno-matches").innerHTML=d.matches.map(m=>`<div class="card" style="border-left:6px solid ${esc(m.statusColor)}">
    <button type="button" data-match="${m.id}">${esc(m.nameA)} ↔ ${esc(m.nameB)}</button><br>
    <b>${esc(m.label)}</b><br><small>${esc(m.status)} · ${esc(m.fitVerdict)}${m.sharedMatchCount!=null?" · "+m.sharedMatchCount+" shared matches":""}${m.clusterId?" · "+esc(m.clusterId):""}</small></div>`).join("");
  document.querySelectorAll("#geno-matches [data-match]").forEach(b=>b.onclick=()=>{
    genoMatch=genoMatch===b.dataset.match?null:b.dataset.match; renderGenogram();});
  $("#geno-path").innerHTML=d.selectedMatch
    ? `<b>${esc(d.selectedMatch.label)}</b><br>${esc(d.selectedMatch.fitVerdict)}<br>MRCA: ${d.selectedMatch.mrcaNames.map(esc).join(" + ")||"—"}<br>Path: ${d.selectedMatch.pathNames.map(esc).join(" → ")}`
    : "Select a match to highlight the path up through the MRCA couple and back down.";
}
["geno-focus","geno-mode","geno-emotional","geno-medical","geno-households","geno-dna","geno-clusters","geno-mask"]
  .forEach(id=>$("#"+id).onchange=renderGenogram);
$("#geno-svg").onclick=()=>{const a=document.createElement("a");a.href="/api/genogram.svg?"+genoParams();a.download="genogram.svg";a.click();};
$("#geno-png").onclick=()=>{
  const svg=$("#geno-canvas svg"); if(!svg)return;
  const xml=new XMLSerializer().serializeToString(svg);
  const img=new Image();
  img.onload=()=>{const c=document.createElement("canvas");
    c.width=img.width*2; c.height=img.height*2;
    c.getContext("2d").drawImage(img,0,0,c.width,c.height);
    const a=document.createElement("a");a.href=c.toDataURL("image/png");a.download="genogram.png";a.click();};
  img.src="data:image/svg+xml;charset=utf-8,"+encodeURIComponent(xml);};

(async()=>{demo=await(await fetch("/api/demo")).json();renderPeople();renderPerson();renderTree();renderClusters();renderPlacements();renderKits();renderDnaBase();renderGenogram();})();

// Vendor-direct import preview/confirm/cancel.
let vendorPreviewId=null;
$("#vendor-preview-btn").onclick=async()=>{
  const f=$("#vendor-file").files[0];
  if(!f){$("#vendor-out").innerHTML='<p class="error">Choose a vendor file first.</p>';return;}
  const fd=new FormData(); fd.append("file",f);
  fd.append("vendor",$("#vendor-kind").value);
  fd.append("password",takePassword("#vendor-password"));
  $("#vendor-out").textContent="Parsing vendor file… current tree unchanged.";
  const d=await(await fetch("/api/vendor/import/preview",{method:"POST",body:fd})).json();
  if(d.error){$("#vendor-out").innerHTML=`<p class="error">${esc(d.error)}</p>`;return;}
  vendorPreviewId=d.previewId;
  $("#vendor-confirm-btn").disabled=!d.canConfirm;
  $("#vendor-out").innerHTML=`<h3>Preview — ${esc(d.fileName)} (${esc(d.vendor)})</h3>
    <p>${esc(d.note)}</p>
    <p>People ${d.people} · families ${d.families} · events ${d.events} · places ${d.places} ·
    living ${d.living} · witnesses ${d.witnesses} · citations ${d.citations} · flags ${d.flags}
    ${d.wasEncrypted?"· input was password-protected":""}</p>
    ${d.loss.length?`<h4>Loss report</h4><ul>${d.loss.map(l=>`<li>[${esc(l.category)}] x${l.count}: ${esc(l.detail)}</li>`).join("")}</ul>`:"<p>No loss reported.</p>"}
    ${warnList("Errors",d.errors,"error")}${warnList("Warnings",d.warnings,"warnings")}`;
};
$("#vendor-confirm-btn").onclick=async()=>{
  if(!vendorPreviewId)return;
  const d=await(await fetch(`/api/vendor/import/${encodeURIComponent(vendorPreviewId)}/confirm`,{method:"POST"})).json();
  if(d.error){$("#vendor-out").innerHTML=`<p class="error">${esc(d.error)}</p>`;return;}
  vendorPreviewId=null; $("#vendor-confirm-btn").disabled=true;
  $("#vendor-out").innerHTML=`<h3>Imported ${esc(d.fileName)} (${esc(d.vendor)})</h3>
    <p>People ${d.people} · families ${d.families}</p>
    ${d.loss.length?`<h4>Loss report</h4><ul>${d.loss.map(l=>`<li>[${esc(l.category)}] x${l.count}: ${esc(l.detail)}</li>`).join("")}</ul>`:""}
    ${warnList("Notes",d.notes)}`;
  if(typeof renderRealTree==="function"&&d.tree)renderRealTree(d.tree);
};
$("#vendor-cancel-btn").onclick=async()=>{
  if(vendorPreviewId)await fetch(`/api/vendor/import/${encodeURIComponent(vendorPreviewId)}/cancel`,{method:"POST"});
  vendorPreviewId=null; $("#vendor-confirm-btn").disabled=true;
  $("#vendor-out").innerHTML="<p>Preview discarded; current tree unchanged.</p>";
};

let gmPreviewId=null;
async function renderGedmatch(){
  const a=$("#gm-kita").value,b=$("#gm-kitb").value;
  const q=new URLSearchParams(); if(a&&b){q.set("kitA",a);q.set("kitB",b);}
  const d=await(await fetch("/api/gedmatch?"+q)).json();
  for(const sel of ["#gm-kita","#gm-kitb"]){
    const el=$(sel),cur=el.value;
    el.innerHTML='<option value="">All kits</option>'+d.kits.map(k=>`<option ${k===cur?"selected":""}>${esc(k)}</option>`).join("");
  }
  const rows=d.chromosomes.filter(r=>r.bars.length).map(r=>{
    const bars=r.bars.map((bar,i)=>`<rect x="${(bar.startFraction*720).toFixed(1)}" y="${4+i*14}" width="${Math.max(2,(bar.endFraction-bar.startFraction)*720).toFixed(1)}" height="10" rx="2" fill="${esc(bar.color)}"><title>chr${esc(r.chromosome)} ${bar.start.toLocaleString()}–${bar.end.toLocaleString()} · ${bar.centimorgans} cM · ${bar.snpCount??"?"} SNPs · ${esc(bar.kitA)}×${esc(bar.kitB)}${bar.triangulationGroup?" · "+esc(bar.triangulationGroup):""}</title></rect>`).join("");
    const h=8+r.bars.length*14;
    return `<div style="display:grid;grid-template-columns:44px 1fr;gap:8px;align-items:center">
      <b>chr${esc(r.chromosome)}</b>
      <svg viewBox="0 0 720 ${h}" width="100%" height="${h}" role="img" aria-label="Chromosome ${esc(r.chromosome)} segments">
      <rect x="0" y="${h/2-2}" width="720" height="4" rx="2" fill="currentColor" opacity="0.25"/>${bars}</svg></div>`;
  }).join("");
  $("#gm-browser").innerHTML=`<p class="note">${esc(d.note)}</p>
    <p>Segments ${d.segmentCount} · matches ${d.matchCount} · triangulation groups ${d.triangulationGroups} · kits ${d.kits.map(esc).join(", ")||"none"}</p>
    ${rows||"<p>No segments yet — import a GEDmatch export above.</p>"}`;
}
$("#gm-refresh").onclick=renderGedmatch;
$("#gm-preview-btn").onclick=async()=>{
  const f=$("#gm-file").files[0];
  if(!f){$("#gm-out").innerHTML='<p class="error">Choose a GEDmatch export file first.</p>';return;}
  const fd=new FormData(); fd.append("file",f);
  fd.append("homeKit",$("#gm-home").value.trim());
  fd.append("kind",$("#gm-kind").value);
  fd.append("segmentExchange",$("#gm-exchange").checked);
  const d=await(await fetch("/api/gedmatch/import/preview",{method:"POST",body:fd})).json();
  if(d.error){$("#gm-out").innerHTML=`<p class="error">${esc(d.error)}</p>`;return;}
  gmPreviewId=d.previewId; $("#gm-confirm-btn").disabled=!d.canConfirm;
  $("#gm-out").innerHTML=`<h3>Preview — ${esc(d.fileName)} (${esc(d.kind)})</h3>
    <p>${esc(d.note)}</p>
    <p>Matches ${d.matches} · segments ${d.segments} (${d.totalSegmentCm} cM) · kits ${d.kits} ·
    rows read ${d.rowsRead} · skipped ${d.rowsSkipped} · sha256 ${esc(d.fileSha256.slice(0,12))}…</p>
    ${warnList("Warnings",d.warnings,"warnings")}`;
};
$("#gm-confirm-btn").onclick=async()=>{
  if(!gmPreviewId)return;
  const d=await(await fetch(`/api/gedmatch/import/${encodeURIComponent(gmPreviewId)}/confirm`,{method:"POST"})).json();
  if(d.error){$("#gm-out").innerHTML=`<p class="error">${esc(d.error)}</p>`;return;}
  gmPreviewId=null; $("#gm-confirm-btn").disabled=true;
  $("#gm-out").innerHTML=`<h3>Imported</h3><p>Matches +${d.matchesAdded} · segments +${d.segmentsAdded} ·
    duplicates skipped ${d.segmentsDuplicate} · triangulation groups ${d.triangulationGroups}</p>
    ${warnList("Notes",d.notes)}`;
  renderGedmatch();
};
$("#gm-cancel-btn").onclick=async()=>{
  if(gmPreviewId)await fetch(`/api/gedmatch/import/${encodeURIComponent(gmPreviewId)}/cancel`,{method:"POST"});
  gmPreviewId=null; $("#gm-confirm-btn").disabled=true;
  $("#gm-out").innerHTML="<p>Preview discarded; nothing imported.</p>";
};
$("#gm-frex-btn").onclick=()=>{const a=document.createElement("a");a.href="/api/gedmatch/frex";a.download="segments.frex.jsonl";a.click();};
renderGedmatch();

$("wb-refresh").onclick=async()=>{
  const d=await(await fetch("/api/workbench?forensic="+$("wb-forensic").checked)).json();
  const esc=x=>String(x??"").replace(/[&<>"]/g,c=>({"&":"&amp;","<":"&lt;",">":"&gt;",'"':"&quot;"}[c]));
  let h=`<h3>Card — ${esc(d.card.name)}</h3><ul>`+
    d.card.conclusions.map(c=>`<li><b>${esc(c.predicate)}</b>: ${esc(c.value)} — ${esc(c.strength)} (${c.score})${c.hasConflict?" ⚠ conflict below":""}</li>`).join("")+"</ul>";
  h+="<h3>Workbench — conflicts</h3>"+d.conflicts.map(x=>
    `<p><b>${esc(x.predicate)}</b></p><ul>`+x.values.map(v=>
      `<li>${esc(v.value)} (${v.score})<ul>${v.reasons.map(r=>`<li>${esc(r)}</li>`).join("")}</ul></li>`).join("")+"</ul>").join("");
  h+="<h3>DNA alignment</h3><ul>"+d.dna.map(x=>`<li>${esc(x.label)}: ${esc(x.hypothesisValue)} ${x.minCm}-${x.maxCm} cM — ${esc(x.note)}</li>`).join("")+"</ul>";
  h+="<h3>Negative evidence</h3><ul>"+d.negative.map(n=>`<li>Against ${esc(n.againstValue)}: searched ${esc(n.searchedWhat)}; expected if true: ${esc(n.expectedIfTrue)}</li>`).join("")+"</ul>";
  h+="<h3>FAN cluster — Cedar</h3><ul>"+d.fan.map(l=>`<li>${esc(l.relation)}: ${esc(l.otherName)}, ${esc(l.place)} — ${esc(l.evidence)}</li>`).join("")+"</ul>";
  h+="<h3>Cemetery adjacency (synthetic demo)</h3><ul>"+d.cemetery.map(a=>`<li>${esc(a.other)} — ${esc(a.basis)} (${a.confidence})</li>`).join("")+"</ul>";
  if(d.forensicEnabled)h+="<h3>Forensic checklist</h3><p>"+esc(d.noCredentialClaim)+"</p><ul>"+
    d.checklist.map(c=>`<li>${c.done?"☑":"☐"} ${esc(c.item)}</li>`).join("")+"</ul>";
  $("wb-out").innerHTML=h;
};
$("wb-report").onclick=()=>{const a=document.createElement("a");
  a.href="/api/workbench/report?forensic="+$("wb-forensic").checked;
  a.download="synthetic-workbench-report.md";a.click();};

// Thin store status only (persistence; full UI after features).
fetch('/api/store/status').then(r=>r.json()).then(d=>{
  const el=document.querySelector('#store-status'); if(!el)return;
  const c=d.counts||{};
  el.textContent=`Store: ${d.path} · schema v${d.schemaVersion} · people ${c.people||0}, families ${c.families||0}, places ${c.places||0}, assertions ${c.assertions||0}, segments ${c.segment_observations||0}`+(d.treeSource?` · tree ${d.treeSource} (restores on restart)`:' · no tree stored yet');
}).catch(()=>{});

// Places bulk manager: paged fetch, virtualized window render,
// keyboard navigation (arrows/Enter/PageUp/PageDown, / = search).
(()=>{const q=document.querySelector("#pl-q");if(!q)return;
let skip=0,take=100,total=0,items=[],sel=0;
const list=document.querySelector("#pl-list"),status=document.querySelector("#pl-status");
async function load(){const r=await fetch(`/api/places/page?q=${encodeURIComponent(q.value)}&skip=${skip}&take=${take}`);
const d=await r.json();items=d.items;total=d.total;sel=0;render();
status.textContent=`${total?skip+1:0}–${skip+items.length} of ${total}`;}
function render(){const rowH=28,start=Math.max(0,Math.floor(list.scrollTop/rowH)-5);
const end=Math.min(items.length,start+Math.ceil(list.clientHeight/rowH)+10);
list.innerHTML=`<div style="height:${items.length*rowH}px;position:relative">`+
items.slice(start,end).map((p,i)=>{const idx=start+i;return `<div role="option" data-i="${idx}" aria-selected="${idx===sel}"
style="position:absolute;top:${idx*rowH}px;height:${rowH}px;left:0;right:0;cursor:pointer;${idx===sel?"background:#335":""}">${p.formatted} [${p.kind}]</div>`;}).join("")+"</div>";
list.querySelectorAll("[data-i]").forEach(el=>el.onclick=()=>{sel=+el.dataset.i;render();open();});}
async function open(){const p=items[sel];if(!p)return;
const d=await (await fetch(`/api/places/${p.guid}/open`)).json();
document.querySelector("#pl-open").innerHTML=`<h3>${d.formatted}</h3>`+
(d.path.length?`<p>Path: ${d.path.map(x=>x.name).join(" > ")} > ${d.name}</p>`:"")+
(d.children.length?`<p>Contains: ${d.children.map(c=>c.name+" ["+c.kind+"]").join(", ")}</p>`:"")+
(d.media.length?`<p>Media: ${d.media.map(m=>m.kind+": "+m.uri).join(", ")}</p>`:"")+
(d.address?`<p>Address: ${d.address}</p>`:"")+
(d.originalWording?`<p>Original: ${d.originalWording}</p>`:"");}
let timer;q.addEventListener("input",()=>{clearTimeout(timer);timer=setTimeout(()=>{skip=0;load();},150);});
document.querySelector("#pl-next").onclick=()=>{if(skip+take<total){skip+=take;load();}};
document.querySelector("#pl-prev").onclick=()=>{skip=Math.max(0,skip-take);load();};
list.addEventListener("scroll",render);
list.addEventListener("keydown",e=>{
if(e.key==="ArrowDown"){e.preventDefault();sel=Math.min(items.length-1,sel+1);render();}
else if(e.key==="ArrowUp"){e.preventDefault();sel=Math.max(0,sel-1);render();}
else if(e.key==="Enter"){e.preventDefault();open();}
else if(e.key==="PageDown"){e.preventDefault();if(skip+take<total){skip+=take;load();}}
else if(e.key==="PageUp"){e.preventDefault();skip=Math.max(0,skip-take);load();}
else if(e.key==="/"){e.preventDefault();q.focus();}});
document.querySelector('[data-tab="places"]').addEventListener("click",load);
})();
