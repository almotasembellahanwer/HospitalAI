# Questions: patient form and AI settings screen

## Q-1 feature patient-form-ai-settings: When two doctors edit the same patient, should the second save be refused instead of silently replacing the first?
Evidence:
1. SPEC.md, API table: `PUT /api/patients/{id}` has no version; only visit notes carry one and return 409.
2. tasks/path-table-t11-t13.md, "Decisions to confirm" 1: "Patient updates are last-write-wins with no concurrency token. The spec only asks for one on visit notes."
3. A save replaces the whole record. If doctor A adds "Penicillin" while doctor B has the form open, B's save removes it and nobody is told.
Recommended: Yes, refuse it. Use the visit-note version (PostgreSQL `xmin`, 409, Reload button): it protects allergies, needs no new column and the pattern already exists. The cost is that the second doctor must reload and type the change again.
Otherwise: the last save wins, and P1.6 to P1.8, P2.1, P4.5 to P4.7 and the conflict text leave the spec. P4.3 then holds only for the browser that saved; another doctor's browser can keep showing the old AI summary for a while.
Answer: Yes, refuse it (user, 2026-12-28).
