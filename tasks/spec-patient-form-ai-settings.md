# Spec: patient form and AI settings screen

Covers the open boxes of T11, T12 and T20, and the open box of T25 that waited for T20. Approved by the user on 2026-12-28, with [Q-1](questions-patient-form-ai-settings.md) answered yes: a stale patient save is refused.

## Problem Statement

A doctor can find and read patients but cannot add or correct one on screen, and the API cannot change a patient at all. An admin can switch the AI model only by calling the API; the AI settings page is empty.

## Solution

- **Doctor:** a "New patient" link on the patient list and an "Edit" link on the patient page. Both open the same form.
- **Admin:** the AI settings page shows the model in use, lets the admin pick another provider and model from what is offered right now, and saves it. If the AI is down, the page says so.

## User Stories

1. As a doctor, I want to add a patient, so that I can start a visit for them.
2. As a doctor, I want to correct a patient's details, allergies and conditions, so that the record and the AI use the right facts.
3. As a doctor, I want each mistake shown next to its field, in my language, so that I can fix it before saving.
4. As a doctor, I want to be told when a colleague changed the patient while I was editing, so that no allergy is lost.
5. As a doctor, I want the AI summary made again after an edit, so that it does not use old allergies.
6. As an admin, I want to see the provider and model in use, so that I know what doctors get.
7. As an admin, I want to choose only from models offered now, so that I cannot pick one that does not work.
8. As an admin, I want a clear message when the AI or one provider is down, so that I know why I cannot switch.

## Paths and edge cases

### P1: `PUT /api/patients/{id}` (new)

| Id | Case | Expected result | Covered by |
|---|---|---|---|
| P1.1 | Valid change | 204; `GET`, the list and the clinical context used by the AI show the new values | `PatientsApiTests` |
| P1.2 | MRN, id or created date in the body | ignored; they never change | `PatientsApiTests` |
| P1.3 | Invalid values, all limits | same rules as create; 400 naming every wrong field; nothing saved | `PatientsApiTests` |
| P1.4 | Phone, allergies or conditions left out or empty | cleared: the request replaces the whole record, as create reads it | `PatientsApiTests` |
| P1.5 | Same values sent again with the current version | 204, nothing changes | `PatientsApiTests` |
| P1.6 | Version missing | 400 | `PatientsApiTests` |
| P1.7 | Old version, including a repeat of a save that already changed the patient | 409 `patients.stale`, nothing changes | `PatientsApiTests` |
| P1.8 | Several different saves at once with the same version | exactly one 204, the others 409 | `PatientsApiTests` |
| P1.9 | Unknown id; id that is not a GUID | 404 | `PatientsApiTests` |
| P1.10 | Signed out; admin | 401; 403, even with an invalid body | `PatientsApiTests` |
| P1.11 | Several problems at once | checked in this order: role, fields (400), patient exists (404), version (409) | `PatientsApiTests` |
| P1.12 | Allergies, conditions, age or sex changed after a summary was stored | the next summary request calls the model again | `SummaryCacheTests` |

### P2: `GET /api/patients/{id}` and `POST /api/patients` (existing)

| Id | Case | Expected result | Covered by |
|---|---|---|---|
| P2.1 | Read a patient | the answer also has `version`, which is different after each change | `PatientsApiTests` |
| P2.2 | Create | unchanged | existing tests |
| P2.3 | Same create sent twice | two patients with two MRNs, as decided in SPEC.md | existing test |

### P3: New patient screen, `/patients/new`

| Id | Case | Expected result | Covered by |
|---|---|---|---|
| P3.1 | Valid form saved | opens the new patient's page; Back does not return to the filled form | `patients.test.tsx`, E2E |
| P3.2 | Empty form saved | message at first name, last name, date of birth and sex; no request | `patients.test.tsx` |
| P3.3 | Wrong value: long name, future or over-120-year date, bad phone, more than 20 list lines, a line over 100 characters | message at that field; no request; the typed text stays. Spaces around a value are removed before checking, and only spaces counts as empty. Edges: name 100 accepted, 101 refused; phone 7 and 20 accepted, 6 and 21 refused; 20 lines accepted, 21 refused; line 100 accepted, 101 refused; born exactly 120 years ago accepted | `patients.test.tsx` |
| P3.4 | Allergies and conditions | one per line; blank lines are dropped, repeats are kept; an empty box means none recorded | `patients.test.tsx` |
| P3.5 | Save clicked twice | one request; Save is off while saving | `patients.test.tsx` |
| P3.6 | Server refuses values the form accepted (400), such as a baby born "today" when the server's clock is still on yesterday | "The server did not accept these values. Check the fields."; the typed text stays | `patients.test.tsx` |
| P3.7 | Server error or lost connection | general error; the typed text stays and Save works again. If the first save did arrive, saving again makes a second patient (P2.3) | `patients.test.tsx` |
| P3.8 | Cancel or leaving the page | nothing is saved, no question asked, as on the visit page; Cancel goes to the patient list | `patients.test.tsx` (Cancel) |
| P3.9 | Session ended | sign-in page, then back to an empty form | existing shell tests |
| P3.10 | Admin opens the address | sent to AI settings with "no access" | existing shell tests cover the guard |
| P3.11 | Arabic | right-to-left, every label and error in Arabic; switching language keeps the typed text | `patients.test.tsx`, key parity test |
| P3.12 | Arabic digits (٠٧٩) in the phone | refused with the phone message, as on the server | `patients.test.tsx` |

### P4: Edit patient screen, `/patients/:id/edit`

P3.2 to P3.6 and P3.8 to P3.12 apply here too, with the same results, except: Cancel goes to the patient page (P3.8), and after signing in again the form is filled from the server (P3.9).

| Id | Case | Expected result | Covered by |
|---|---|---|---|
| P4.1 | Opened, also a second time | filled from a fresh server copy, never an old browser copy; the MRN is shown but cannot be edited | `patients.test.tsx` |
| P4.2 | Saved | back on the patient page with the new values; the list shows them too | `patients.test.tsx`, E2E |
| P4.3 | This browser, or another doctor's, holds an AI summary from before the edit | not used once the browser has the changed patient: the patient page asks for the summary again, in both languages | `patients.test.tsx` |
| P4.4 | Nothing changed | Save is off | `patients.test.tsx` |
| P4.5 | A colleague saved first | "This patient changed in another window. Reload to see the latest details; your changes will be lost." with a Reload button; nothing is overwritten | `patients.test.tsx` |
| P4.6 | Reload pressed | the form shows the latest details and can be saved | `patients.test.tsx` |
| P4.7 | Connection lost after the server saved, then Save again | the conflict message; Reload shows the saved details | same code as P4.5 |
| P4.8 | Server error or lost connection | general error; the typed text stays and Save works again | `patients.test.tsx` |
| P4.9 | Unknown patient | "Not found." and no form | `patients.test.tsx` |

### P5: AI settings screen, `/admin/ai-settings`

| Id | Case | Expected result | Covered by |
|---|---|---|---|
| P5.1 | Opened, the model in use is offered | shows the provider and model in use; both dropdowns start on them; Save is off until the choice differs | `aiSettings.test.tsx` |
| P5.2 | Other provider chosen | the model list changes to that provider's models and the model must be chosen again; Save is off until then | `aiSettings.test.tsx` |
| P5.3 | Saved | "Saved." and the model in use changes; still there after a reload | `aiSettings.test.tsx`, E2E |
| P5.4 | Save clicked twice | one request | `aiSettings.test.tsx` |
| P5.5 | One provider is down | listed as unavailable and cannot be chosen; the other still works. If it is the one in use, see P5.7 | `aiSettings.test.tsx` |
| P5.6 | A provider runs but has no models | can be chosen; "This provider has no models."; Save is off | `aiSettings.test.tsx` |
| P5.7 | The model in use is no longer offered, or its provider is down | still shown as in use, with "This model is not available right now."; Save is off. Provider down: both dropdowns start with nothing selected. Only the model gone: the provider stays selected and the model is empty | `aiSettings.test.tsx` |
| P5.8 | The whole AI service is down, or the provider list ends in a 502 or 504 | "AI unavailable. Try again later." and a "Try again" button; the model in use is still shown | `aiSettings.test.tsx` |
| P5.9 | The provider list is slow | "Loading..." in place of the dropdowns; the model in use is already shown | `aiSettings.test.tsx` |
| P5.10 | The settings cannot be read | error message, no form | `aiSettings.test.tsx` |
| P5.11 | The model disappears before Save (400) | "This model is no longer offered. Choose another one."; the lists are read again | `aiSettings.test.tsx` |
| P5.12 | The AI, or only the chosen provider, goes down before Save (503); or Save ends in a 502 or 504 | "AI unavailable. Try again later."; the choice stays. On 503 nothing is saved and the lists are read again, so a provider that is down shows as unavailable and is no longer selected | `aiSettings.test.tsx` |
| P5.13 | Two admins save at once, or the same save is repeated | the last save wins as a whole: the stored provider and model always come from the same save; no conflict message, because one choice replaces the other and nothing else is lost | `CopilotApiTests` |
| P5.14 | Left without saving | nothing changes | not covered: no request is sent |
| P5.15 | Doctor or signed out | doctor goes to the doctor home with "no access"; signed out goes to sign-in; API 403 and 401 | existing tests |
| P5.16 | Arabic | right-to-left, all text in Arabic; provider and model names stay as they are | `aiSettings.test.tsx`, key parity test |

### P6: AI calls after a model switch (existing)

| Id | Case | Expected result | Covered by |
|---|---|---|---|
| P6.1 | Next AI call | uses the new model, no restart; its audit row has the new model | audit row: existing `CopilotApiTests`; model reported by the next draft: E2E |
| P6.2 | Call already running at the model | finishes with the old model, and its audit row says so | not covered: existing behaviour |

## Implementation Decisions

- **Update patient** is a new command beside create. Both share one set of field rules, so they cannot drift apart.
- **Concurrency**: patients get the same version as visit notes (PostgreSQL `xmin`). `GET` returns it, `PUT` must send it back, an old one gives 409 `patients.stale`. No new column is needed, but a migration file is, because the app refuses to start when its data model and migrations differ.
- **One form** serves new and edit. It checks the same rules in the browser to give translated messages; the server's check stays the final one.
- **Allergies and conditions** are text boxes with one item per line, the simplest input that needs no library.
- **After an edit** the browser drops its copies of the patient and the lists.
- **AI summary in the browser**: the copy is tied to the patient's version, so a browser that reads the changed patient asks for the summary again. This happens after every edit, also a phone-only one; the server then returns its stored summary if nothing clinical changed.
- **AI settings** needs one backend change: every save writes the provider and model together, with who saved and when. Today only the changed values are written, so two saves at once can store one admin's provider with the other's model.
- **Text direction:** the phone field is always left-to-right; names, allergies and conditions follow the typed text, as on the visit page.
- **Documents to update:** SPEC.md (patient API row, `Patient` fields, a decision line, and the "for now" line that lists this screen as not built), README "Not built yet", the boxes in `todo.md`, decision 1 and the two-updates row in `path-table-t11-t13.md`, and the "not covered" row in `path-table-caching.md`.

New texts; everything else reuses existing ones:

| Text | EN | AR |
|---|---|---|
| Links and titles | New patient / Edit / Edit patient | مريض جديد / تعديل / تعديل بيانات المريض |
| Fields | First name / Last name / Date of birth / Sex / Phone (optional) | الاسم الأول / اسم العائلة / تاريخ الميلاد / الجنس / الهاتف (اختياري) |
| List hint | One per line | عنصر واحد في كل سطر |
| Buttons | Save / Saving... / Cancel | حفظ / جار الحفظ... / إلغاء |
| Required | This field is required. | هذا الحقل مطلوب. |
| Name length | Use at most 100 characters. | استخدم 100 حرف كحد أقصى. |
| Date | Enter a date from the last 120 years, not in the future. | أدخل تاريخا خلال آخر 120 سنة وليس في المستقبل. |
| Phone | Use 7 to 20 characters: digits 0-9, +, spaces and dashes. | استخدم من 7 إلى 20 خانة: الأرقام 0-9 وعلامة + والمسافات والشرطات. |
| List | At most 20 lines of up to 100 characters each. | 20 سطرا كحد أقصى، وكل سطر حتى 100 حرف. |
| Refused by server | The server did not accept these values. Check the fields. | لم يقبل الخادم هذه القيم. راجع الحقول. |
| Conflict | This patient changed in another window. Reload to see the latest details; your changes will be lost. | تغيرت بيانات هذا المريض في نافذة أخرى. أعد التحميل لعرض أحدث البيانات؛ ستفقد تغييراتك. |
| AI settings | In use / Provider / Model / Choose a model | قيد الاستخدام حاليا / المزود / النموذج / اختر نموذجا |
| AI settings states | Saved. / unavailable / This provider has no models. / This model is not available right now. / This model is no longer offered. Choose another one. | تم الحفظ. / غير متاح / لا توجد نماذج لدى هذا المزود. / هذا النموذج غير متاح الآن. / لم يعد هذا النموذج متاحا. اختر نموذجا آخر. |

## Testing Decisions

- `Seams:` the HTTP API against a real PostgreSQL (backend), the whole app rendered with a fake server (screens), and the browser against the Docker setup (E2E). All three exist already.
- Tests check what the user or API caller sees, not internal code. Closest examples: the visit tests for old versions and saves at once, and the visit page tests for conflict and reload.
- E2E, two new flows: a doctor creates and then edits a patient; an admin switches the model, a doctor drafts a note with AI and saves it, the saved visit names the new model, and the old model is restored. The visit is read through the API, as the first E2E flow does, because the visit page does not show the model name. T25 asks for the audit row; no API reads it, so `CopilotApiTests` checks the row and the E2E checks the model of the draft. For the second, the model stand-in offers two models and CI passes the admin password. The flow is skipped when a real setup offers only one model.
- By hand: create and edit a patient in Arabic; switch the model and reload.
- Rows without a test say why in the table.

## Out of Scope

Appointments, user management, deleting patients, duplicate detection, redesign of existing pages, a warning before leaving an unsaved form, and showing the phone on the patient page (it is visible in the edit form).

## Further Notes

- `path-table-t11-t13.md` lists "last save wins" for patients under "Decisions to confirm". Q-1 replaces it.
- A list item that contains a line break, possible only through the API, would become two items when edited on screen.
- Known limit: if a provider's machine accepts the connection but never answers, the healthy provider waits too, because the two are asked one after the other. Nginx gives up after 60 seconds per try and tries a read again, so "Loading..." lasts about 2 minutes with one API copy, and longer with several, before P5.8 applies. Save is not tried again and fails after about 60 seconds. Changing that is not part of this work.
- After a 502 or 504 on Save the page cannot know whether the save arrived. Saving the same choice again is harmless.
