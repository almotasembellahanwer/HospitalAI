# Path table: T10 (Patients module: create and get)

Decisions come from the Decisions section at the end of SPEC.md. Doctor only on every route; Admin gets 403; no cookie gets 401.

| Path | Success | Failure | Duplicate | Empty | Limit | Abandoned | Switched option | Reopen to edit | Test |
|---|---|---|---|---|---|---|---|---|---|
| `POST /api/patients` | 201 with the new id and a `Location` header; MRN generated as `MRN-000001`, then `MRN-000002`; `CreatedAt` set | no cookie: 401; Admin: 403 | same name and date of birth twice: two patients with different MRNs (no duplicate check) | missing or blank FirstName, LastName, DateOfBirth or Sex: 400 ProblemDetails naming the field | FirstName or LastName at 100 characters accepted, 101: 400; Phone at 7 and 20 characters accepted, 6 and 21: 400; 20 allergies accepted, 21: 400; an allergy of 100 characters accepted, 101: 400 | n/a | Sex `Male` and `Female` accepted, any other value: 400 | n/a | integration |
| `POST /api/patients`, date of birth | today and 120 years ago accepted | tomorrow: 400; 120 years and one day ago: 400 | n/a | n/a | boundary dates | n/a | n/a | n/a | integration |
| `POST /api/patients`, phone | digits, `+`, spaces and dashes accepted | letters or other symbols: 400 | n/a | omitted or null: accepted, stored as none | 7 and 20 characters | n/a | n/a | n/a | integration |
| `POST /api/patients`, allergies and conditions | lists stored in order | n/a | repeated item in one list: kept as given | omitted, null or `[]`: stored as an empty list | see the limits row | n/a | n/a | n/a | integration |
| `POST /api/patients`, Arabic names | Arabic first and last names stored and returned unchanged | n/a | n/a | n/a | n/a | n/a | n/a | n/a | integration |
| `POST /api/patients`, malformed input | n/a | empty or malformed JSON body: 400; wrong types (DateOfBirth not a date, Sex a number, Allergies not a list): 400 | n/a | n/a | n/a | n/a | Sex is case-sensitive: `male` returns 400 (stated outcome) | n/a | integration |
| `POST /api/patients`, text trimming | surrounding spaces are trimmed from names, phone and list items before storing | whitespace-only FirstName or LastName: 400 | n/a | blank phone `""` or whitespace: stored as none | length limits apply after trimming | n/a | n/a | n/a | integration |
| `POST /api/patients`, list items | n/a | a blank or null allergy or condition item: 400 | n/a | n/a | n/a | n/a | n/a | n/a | integration |
| Authorization before validation | n/a | Admin with an invalid body: 403, not 400; no cookie with an invalid body: 401 | n/a | n/a | n/a | n/a | n/a | n/a | integration |
| Several invalid fields at once | n/a | one 400 ProblemDetails listing every invalid field by name, not only the first | n/a | n/a | n/a | n/a | n/a | n/a | integration |
| `POST /api/patients`, MRN under concurrency | two parallel creates get two different MRNs | n/a | the unique index rejects any duplicate MRN | n/a | n/a | n/a | n/a | n/a | integration |
| `GET /api/patients/{id}` | 200 with id, Mrn, FirstName, LastName, DateOfBirth, Sex, Phone, Allergies, ChronicConditions, CreatedAt | unknown id: 404; id that is not a GUID: 404; no cookie: 401; Admin: 403 | n/a | patient with no phone and empty lists: 200 with null and `[]` | n/a | n/a | n/a | the same data comes back after create (create then get) | integration |
| `IPatientsModule.GetClinicalContextAsync(id)` | returns only ageYears, sex, allergies and chronicConditions | unknown id: a not-found result, not an exception | n/a | no allergies or conditions: empty lists | n/a | n/a | n/a | n/a | integration |
| Clinical context holds no identifiers | the returned type has no name, MRN, phone or date of birth member | adding such a member fails the test | n/a | n/a | n/a | n/a | n/a | n/a | unit (reflection on the contract type) |
| Clinical context age | age in whole years computed from the date of birth at the call date | n/a | n/a | n/a | birthday today counts as the new age; birthday tomorrow does not | n/a | n/a | n/a | unit |
| Module scaffold | five projects wired through `IModule`; schema `patients`; initial migration; sequence for MRN | n/a | n/a | n/a | n/a | n/a | n/a | n/a | build and host start |
| Migrations | applied in Development, not in Production (as T3 after the review fix) | n/a | second start is a no-op | n/a | n/a | n/a | n/a | n/a | integration |
| Architecture tests | the new module passes layer direction, Contracts-only, Domain-free-of-EF and CQRS rules; `Clinical` and `Copilot` may reference `Patients.Contracts` only | a direct reference fails | n/a | n/a | n/a | n/a | n/a | n/a | architecture test |
| No cross-schema access | the `patients` schema has no foreign key to `identity` or any other schema | n/a | n/a | n/a | n/a | n/a | n/a | n/a | integration (query the catalog) |
| Error body shape | n/a | 400, 401, 403 and 404 are RFC 9457 ProblemDetails | n/a | n/a | n/a | n/a | n/a | n/a | integration |
| Request with unknown extra JSON fields | extra fields are ignored | n/a | n/a | n/a | n/a | n/a | n/a | n/a | integration |

## Client result

Not applicable. Nothing in T10 shows figures or records the client already sees elsewhere.
