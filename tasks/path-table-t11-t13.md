# Path table: T11 and T13 (wave 2)

Decisions come from the Decisions section at the end of SPEC.md. Doctor only; Admin gets 403; no cookie gets 401; authorization runs before validation.

## T11: Patients search, list, update

| Path | Success | Failure | Duplicate | Empty | Limit | Abandoned | Switched option | Reopen to edit | Test |
|---|---|---|---|---|---|---|---|---|---|
| `GET /api/patients` (no search) | 200 with `items`, `page`, `pageSize` (20) and `total`; ordered by last name then first name; item has id, Mrn, FirstName, LastName, DateOfBirth, Sex | no cookie: 401; Admin: 403 | n/a | no patients: 200 with `items: []` and `total: 0` | page 1 holds 20 and page 2 the rest; a page past the end: 200 with empty items; `page` of 0, negative or not a number: 400; omitted page means 1 | n/a | n/a | n/a | integration |
| `GET /api/patients?search=` by name | case-insensitive contains on first name, last name and full name ("ali ha" finds "Ali Hassan") | n/a | two patients with the same name: both returned | blank or whitespace search: same as no search | search text of 100 characters accepted, over 100: 400 | n/a | n/a | n/a | integration |
| `GET /api/patients?search=` by MRN | `MRN-000012`, `mrn-000012` and `000012` all find that patient | no match: 200 empty | n/a | n/a | n/a | n/a | n/a | n/a | integration |
| `GET /api/patients?search=`, Arabic and special characters | Arabic text matches as typed (no normalization) | `%`, `_` and `\` in the search are matched literally, not as wildcards | n/a | n/a | n/a | n/a | n/a | n/a | integration |
| List item content | n/a | n/a | n/a | n/a | n/a | n/a | n/a | the list shows what an update just saved | integration |
| `GET /api/patients`, search with paging | `total` is the size of the filtered set; 25 matches give 20 on page 1, 5 on page 2 and `total` 25 | n/a | n/a | n/a | n/a | n/a | n/a | n/a | integration |
| `PUT /api/patients/{id}`, check order | n/a | role (401, 403), then body validation (400), then id lookup (404), then version (409); an unknown id with an invalid body returns 400; a non-GUID id: 404 | n/a | n/a | n/a | n/a | n/a | n/a | integration |
| `PUT /api/patients/{id}` | 204; the same fields and rules as create; `Mrn` and `CreatedAt` never change; get returns the new values | unknown id: 404; no cookie: 401; Admin: 403 even with an invalid body | same values sent again: 204, no change | blank or missing required fields, or no version: 400 naming every invalid field | every create limit applies on update | n/a | changing Sex, date of birth, allergies or conditions persists | after update, `GetClinicalContextAsync` reflects the new age, allergies and conditions | integration |
| `PUT /api/patients/{id}`, body tries to change MRN or id | MRN and id in the body are ignored | n/a | n/a | n/a | n/a | n/a | n/a | n/a | integration |
| `PUT /api/patients/{id}`, two updates at once | exactly one 204, the others 409 `patients.stale` (see decision 1) | n/a | n/a | n/a | n/a | n/a | n/a | n/a | integration |

## T13: Clinical module and appointments API

Contract addition: `IPatientsModule` gets `PatientExistsAsync(id)` and `GetPatientNamesAsync(ids)` (id, Mrn, FullName only, used for display and never sent to the AI), see decision 2.

| Path | Success | Failure | Duplicate | Empty | Limit | Abandoned | Switched option | Reopen to edit | Test |
|---|---|---|---|---|---|---|---|---|---|
| `POST /api/appointments` | 201 with `{id}` in the body (no `Location` header, there is no GET-by-id route); status `Scheduled`; `DoctorId` is the current user; `ScheduledAt` stored as UTC | unknown patient: 400; no cookie: 401; Admin: 403 even with an invalid body; `utcOffsetMinutes` beyond plus or minus 840: 400 | same patient, doctor and time twice: both created (no overlap check) | missing patient id or `ScheduledAt`: 400 naming the field | `Reason` of 500 characters accepted, 501: 400 | n/a | a `DoctorId` in the body is ignored, the current user is used | n/a | integration |
| `POST /api/appointments`, date rules | today (including an earlier time) accepted; a future date accepted | a date before today in the doctor's local day: 400 | n/a | n/a | the boundary just before and after local midnight, using the sent UTC offset | n/a | a `ScheduledAt` with a non-UTC offset is converted to UTC | n/a | integration |
| `POST /api/appointments`, malformed input | n/a | malformed JSON, wrong types, a non-GUID patient id: 400 | n/a | blank or whitespace `Reason`: stored as none | n/a | n/a | n/a | n/a | integration |
| `GET /api/appointments?date=&utcOffsetMinutes=&doctorId=` | 200, sorted by `ScheduledAt` ascending; each item has id, patient id, patient Mrn and name, doctor id, `ScheduledAt`, Reason, Status; includes all statuses | missing or invalid `date`: 400; invalid `utcOffsetMinutes` (beyond plus or minus 840): 400; non-GUID `doctorId`: 400; no cookie: 401; Admin: 403 | n/a | a day with no appointments: 200 with `[]`; an unknown, inactive or non-Doctor `doctorId`: 200 with `[]` (the filter is not checked against Identity, which keeps the module boundary) | an appointment at 23:59 local appears on its own day, not the next; one at 00:00 local likewise | n/a | `doctorId` omitted means the current user; another doctor's id lists that doctor's day, read-only | n/a | integration |
| `GET /api/appointments`, patient names | names come from `GetPatientNamesAsync`, not from a join across schemas | a patient missing from the lookup: the item still appears with the name empty | n/a | n/a | n/a | n/a | n/a | n/a | integration |
| `PATCH /api/appointments/{id}/status` | Scheduled to Completed: 204; Scheduled to Cancelled: 204; the new status is returned by the list | no cookie: 401; Admin: 403; status value other than `Completed` or `Cancelled` (including `Scheduled`): 400, checked before the id lookup; unknown or non-GUID id: 404; another doctor's appointment: 403, checked before the transition rule | the same status again: 409 | missing status: 400 | n/a | n/a | n/a | from Completed or Cancelled to `Completed` or `Cancelled`, including the other final status: 409; a final appointment with body `Scheduled`: 400 | integration |
| Appointment status, two changes at once | one of two parallel changes wins and the other gets 409 | n/a | n/a | n/a | n/a | n/a | n/a | n/a | integration |
| `PATCH /api/appointments/{id}/status`, check order | n/a | role (401, 403), then body validation (400), then id lookup (404), then ownership (403), then the transition rule (409) | n/a | n/a | n/a | n/a | n/a | n/a | integration |
| `GetPatientNamesAsync` edge cases | n/a | n/a | the same id twice returns one entry | an empty id list returns an empty result | n/a | n/a | n/a | n/a | integration |
| Module scaffold | five projects wired through `IModule`; schema `clinical`; initial migration applied only in Development; Appointment entity enforces the transitions in the domain | n/a | second start is a no-op | n/a | n/a | n/a | n/a | n/a | build, host start and unit tests |
| No cross-schema access | the `clinical` schema has no foreign key to `patients` or `identity` | n/a | n/a | n/a | n/a | n/a | n/a | n/a | integration (catalog query) |
| Architecture tests | `Clinical` references `Patients.Contracts` only; layer, Domain and CQRS rules pass for the new module | a direct reference to `Patients` internals fails | n/a | n/a | n/a | n/a | n/a | n/a | architecture test |
| Error body shape | n/a | 400, 401, 403, 404 and 409 are RFC 9457 ProblemDetails | n/a | n/a | n/a | n/a | n/a | n/a | integration |

## Decisions to confirm

1. Decided 2026-12-28: patient updates carry a version like visit notes, and a stale save gets 409. See `spec-patient-form-ai-settings.md`.
2. The Patients contract gains two methods for the clinical module: `PatientExistsAsync` and `GetPatientNamesAsync` (id, Mrn, FullName only). The appointment list needs patient names, and the clinical context has no identifiers by design, so it cannot be used for display.
3. The list endpoint takes `date` (YYYY-MM-DD) plus `utcOffsetMinutes` (within plus or minus 840), and `POST /api/appointments` takes the same optional field (default 0) to decide whether a date is before today. Check order everywhere: role, body validation, id lookup, ownership, transition rule.
4. Searching `000012` (digits only) finds MRN-000012.
5. Search text is limited to 100 characters.

## Client result

Not applicable. Nothing here shows figures or records the client already sees elsewhere.
