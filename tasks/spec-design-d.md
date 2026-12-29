# Spec: design D (friendly blue) for the whole app

Status: approved by the user on 2026-12-29. The approval includes:

1. adding the Poppins and Tajawal font files to the repo;
2. the points under "Where the build differs from the pictures";
3. creating PRODUCT.md from the draft in the appendix.

## Problem Statement

The app works, but the user does not like how it looks: black borders, plain text, no colour. Allergies look the same as any other text. On a phone, the side menu takes a large part of the screen.

## Solution

Every screen gets design D: a pale blue ground, white cards, a blue patient banner, one red block for allergies, yellow for drafts, and new fonts for English and Arabic. On phones the menu becomes a bar at the bottom. What the app does, saves and asks the server stays the same.

## User Stories

1. As a doctor, I want allergies in one red block near the top, so that I do not miss them.
2. As a doctor, I want the patient's name, MRN, date of birth, age and sex together, so that I know I have the right patient.
3. As a doctor, I want drafts to stand out from signed notes, in words and colour, so that I can finish them.
4. As a doctor, I want AI text to be clearly marked, so that I check it before I use it.
5. As a doctor on a phone, I want the menu in reach of my thumb and no sideways scrolling, so that I can work with one hand.
6. As a doctor, I want a home page with links to my usual tasks, so that I can start fast.
7. As an Arabic reader, I want the same quality right-to-left, so that Arabic is not a second choice.
8. As a keyboard user, I want to see where the focus is, so that I can work without a mouse.
9. As an admin, I want the AI settings page to look like the rest of the app and to show problems clearly.

## Where the build differs from the pictures

The pictures show only the patient page, and some details in them do not fit the real app or its tests. The build does this instead:

| Picture | Build | Why |
|---|---|---|
| Only "Check it against the record." is bold | The whole note line is bold, in the main text colour | `visits.test.tsx:100` reads the full note as one piece of text. Bold on one sentence would split it and break the test |
| "Based on 3 signed visits · Qwen3.5-4B" | "Signed visits used: 3. Model: unsloth/Qwen3.5-4B-GGUF. ..." as today | Unit and browser tests read this text |
| Language button says "العربية" on the English page and "English" on the Arabic page | It says "Arabic" and "الإنجليزية", as today | Tests find the button by this name. A hidden name different from the visible text is bad for voice control |
| Phone: Start visit and Edit are below the allergies | They stay inside the blue banner at every width | The buttons must exist once, and the allergies must come right after the banner |
| 700 px: full side menu on top of the page | The phone layout, up to 767 px | The side menu starts at `md` (768 px) |
| Arabic date "3 سبتمبر 1994" | "03/09/1994", as today | The app's date format does not change |
| "Dr. Demo Doctor" | The stored full name, for example "Doctor User" | No new data. The name is not translated |

## Paths and edge cases

**What each check can prove.** Unit tests run in jsdom, which does not draw the page. They prove text, names, roles, order and behaviour, not colour or layout.

| Mark | Meaning |
|---|---|
| Existing | An existing unit test. It proves that behaviour did not change, not that the screen looks right |
| New unit | A new Vitest test |
| Browser | New Playwright check `e2e/design.spec.ts`, with made-up API answers |
| Flow | An existing Playwright test against the full Docker setup |
| Eye | A person looks at the screen in English and Arabic, at 390 and 1280 px. Nothing automatic proves it |

Every state in the tables below also needs **Eye** for its look, even when another check is named.

### P1: Rules for every screen

| Id | Case | Expected result | Covered by |
|---|---|---|---|
| P1.1 | Text contrast | At least 4.5:1 for each colour pair in "Colours" | New unit (the pairs); Eye and Impeccable `detect` (that only these pairs are used) |
| P1.2 | Field borders, icons with a meaning, focus ring | At least 3:1 against what is next to them | New unit (the pairs); Eye |
| P1.3 | Widths 320, 390, 640, 700, 768 and 1280 px, English and Arabic | No sideways page scroll. 640 px is the same as 1280 px at 200% zoom | Browser |
| P1.4 | Only the text size is made larger | Text wraps; nothing is cut off or covered | Browser (twice the size, 320 and 390 px); Eye |
| P1.5 | Buttons, links, inputs and selects | At least 44 px high. Icon-only buttons are also 44 px wide | Browser |
| P1.6 | Keyboard focus | A 3 px ring on every control, with a gap of at least 2 px between the ring and the control. Dark on light areas, white on the blue banner. The bottom bar never hides the focused control | Browser (ring colour, width and gap; the control is not hidden); Eye |
| P1.7 | Hover | Slightly darker; nothing moves | Eye |
| P1.8 | Disabled | Looks off, cannot be clicked. Exempt from the contrast rule | Existing (disabled); Eye |
| P1.9 | Reduced motion is on in the system | No transition and no spinning icon | Browser |
| P1.10 | Fonts | Poppins in English, Tajawal in Arabic, from the app's own address. No request to any other address | Browser |
| P1.11 | A font file does not load | Text shows in the system font; the page stays usable | Browser |
| P1.12 | Arabic name on an English page, or the reverse | It is drawn in Poppins or Tajawal, never with missing letters; the text direction is right | Eye |
| P1.13 | Right-to-left | The whole layout is mirrored. Arrows (back, previous, next, sign out) are mirrored; other icons are not | Existing (`dir`, no left/right classes); Eye |
| P1.14 | A text is missing in one language | The test fails | Existing `keys.test.ts` |
| P1.15 | A number with its unit in fixed UI text, such as the age | Never split over two lines | Browser (age); Eye |
| P1.16 | Icons, the drawing and the initials | Hidden from screen readers; button and link names do not change | Existing (names); New unit |
| P1.17 | Very long text without spaces, such as a 100-letter name | Breaks inside its card | Browser |

### P2: Shell (menu, language, sign out)

| Id | Case | Expected result | Covered by |
|---|---|---|---|
| P2.1 | 768 px and wider | White side menu: brand, links with icons, name and role, language, sign out. It stays in view while the page scrolls | Browser (position); Eye |
| P2.2 | Below 768 px | Top row: brand, language, sign out as an icon named "Sign out". The links are in a bar fixed to the bottom. Name and role are hidden | Browser |
| P2.3 | Any width | One navigation, one link per page, one language button and one sign out button in the page | New unit |
| P2.4 | Short and long pages on a phone | The bar is always at the bottom and never covers the end of the page | Browser |
| P2.5 | Phone with a home indicator line | The bar leaves space for it | Eye, on a real phone or simulator |
| P2.6 | Phone keyboard is open | The field being typed in stays visible | Eye, on a real phone |
| P2.7 | Current page | The link is marked in colour, bold and `aria-current`. "Patients" is also marked on the patient, new and edit pages. On a visit page no link is marked, as today | New unit; Eye |
| P2.8 | Doctor, admin | A doctor sees Home and Patients. An admin sees AI settings only | Existing |
| P2.9 | Role has no access and is sent home | "You do not have access to this page." in an error box above the page | Existing |
| P2.10 | Signed-in user is being loaded | "Loading..." in the middle of the ground, no menu yet | Existing; Eye |
| P2.11 | Language change is running | The button is off | Browser |
| P2.12 | Language change fails | The language stays; the error shows below the button, or below the top row on a phone, and the row does not break | Existing (text); Browser (no sideways scroll) |
| P2.13 | Sign out, sign out fails, session ended | As today | Existing |
| P2.14 | Full name of 200 characters | Two lines at most, then cut with "..." | Eye |

### P3: Sign-in, `/login`

| Id | Case | Expected result | Covered by |
|---|---|---|---|
| P3.1 | First view | White card with title, two fields and the button; language button above it. From `md` up, a blue panel with the drawing is beside it. No drawing on phones, so the form fits | Browser (scroll, drawing); Eye |
| P3.2 | Empty fields | Message below each field, red border | Existing (texts); Eye |
| P3.3 | Wrong password, inactive user, bad email format | One error box above the button; the typed email stays | Existing |
| P3.4 | Too many tries (429), server error, lost connection | The same box with its text; the button works again | Existing |
| P3.5 | Signing in | "Signing in..." and the button is off; a double click sends one request | Existing (one request); New unit (text, button off) |
| P3.6 | Already signed in | Goes to the home page | Existing |
| P3.7 | Opened after the session ended | Same screen; returns to the earlier page after sign-in | Existing |
| P3.8 | Arabic | Card and panel change sides | Existing (texts, `dir`); Eye |

### P4: Doctor home, `/`

| Id | Case | Expected result | Covered by |
|---|---|---|---|
| P4.1 | Opened | Blue banner with the heading "Doctor home", "Welcome" and the doctor's name. The drawing shows from `md` up | New unit; Eye |
| P4.2 | Links | Two cards: "See all patients" and "New patient". Each goes to its page | New unit |
| P4.3 | Link names | The first card is not named only "Patients". The menu has that name, and the browser tests must find one link | Flow |
| P4.4 | Requests | The page makes none of its own; the name comes from the signed-in user already loaded | New unit |
| P4.5 | Name in the other script, or 200 characters | Right direction; wraps | Eye |
| P4.6 | Loading, error, empty | n/a: the page reads nothing. The shell covers the user (P2.10) | - |

### P5: Patient list, `/patients`

| Id | Case | Expected result | Covered by |
|---|---|---|---|
| P5.1 | Patients found | One card. Each row has initials, name and MRN, and the whole row is the link. No new data | Existing; Eye |
| P5.2 | First load | "Loading..." in a card | Browser |
| P5.3 | Nothing found | "No patients found." in a card; search stays | Browser |
| P5.4 | Error | Error box; search stays | Browser |
| P5.5 | More than 20 patients | Previous, "Page 1 of 3", Next. Previous is off on the first page, Next on the last | Browser |
| P5.6 | Moving to another page or a new search | The old rows stay until the new ones arrive, as today | not covered: no change in behaviour |
| P5.7 | Narrow phone | Search button and "New patient" move to their own line when there is no room | Browser |

### P6: Patient page, `/patients/:id`

| Id | Case | Expected result | Covered by |
|---|---|---|---|
| P6.1 | Opened | In this order in the page: banner, allergies, conditions, AI summary, visits. From `lg` (1024 px), allergies and conditions are in a side column of 260 px | New unit (order); Browser (columns) |
| P6.2 | Patient is loading; error; not found | Card with "Loading..."; error box; error box with "Not found." | Browser |
| P6.3 | Banner | Initials, name as the only level-1 heading, MRN, date of birth, age, sex, Edit, Start visit | New unit |
| P6.4 | Initials, Latin name | First letters of the first and last name, capital: "OK" | New unit |
| P6.5 | Initials, Arabic letter in the first or last name | First letter of the first name only: "ل". Two Arabic letters would join and look like a word, and two scripts are never mixed | New unit |
| P6.6 | Age, 1 year or more | Full years: "65 years", "32 سنة", "3 سنوات" | New unit |
| P6.7 | Age, under 1 year | Full months: "5 months". Under 1 month, days: "12 days". Born today: "0 days" | New unit |
| P6.8 | Birthday is today | The new age counts from today | New unit |
| P6.9 | Born on 29 February | In a normal year the birthday is 28 February, in a leap year 29 February. The server uses the same rule for the AI | New unit |
| P6.10 | Time zone | "Today" is the doctor's own date on their computer. Date of birth is a calendar day and never moves. The server uses its own date, so on the birthday the AI text can differ by 1 year for some hours | New unit (day does not move); the difference is accepted |
| P6.11 | Date of birth is after the browser's today, because the server is a day ahead | "0 days", never a negative age | New unit |
| P6.12 | Allergies recorded | White text on solid red with a warning icon. All allergies in one text, joined by commas | Flow (text); Browser (colour, order) |
| P6.13 | No allergies | White card, "None recorded", no red and no warning icon | New unit (text, icon); Browser (colour) |
| P6.14 | 20 allergies of 100 characters | The block grows; nothing is cut off | Browser |
| P6.15 | Conditions; none | One pale blue tag each; plain "None recorded" | New unit |
| P6.16 | Start visit is running; fails | Button is off; error box after the allergy block, so nothing comes between the banner and the allergies | Browser |
| P6.17 | AI summary ready | Text as it came, then the bold note, then Regenerate | Existing; Flow |
| P6.18 | AI summary is waiting in the queue | "Waiting for the AI. Place in the queue: 2" with an icon; button is off; `aria-busy` is true | Existing (same component); Browser |
| P6.19 | AI summary is being made | "Summarizing the history..."; button is off; the rest of the page works | Existing; Browser |
| P6.20 | AI is down, or too many requests | Error box inside the card and "Try again"; the rest of the page works | Existing (down); Browser |
| P6.21 | No signed visits | "No prior visits." | Existing; Flow |
| P6.22 | Visits | One card. Draft rows: yellow, pencil icon, word "Draft". Signed rows: white, tick icon, word "Signed" | New unit (words); Browser (row colour) |
| P6.23 | Draft with an empty assessment, as every new visit has | The row shows the date and "Draft"; no empty line | New unit; Eye |
| P6.24 | Assessment of up to 8000 characters | Two lines at most, then "..." | Browser |
| P6.25 | Visits are loading; error; none | "Loading..."; error box; "No visits yet.", all inside the card | Browser |
| P6.26 | Patient changed by another doctor; opened again | As today | Existing |

### P7: New and edit patient, `/patients/new`, `/patients/:id/edit`

| Id | Case | Expected result | Covered by |
|---|---|---|---|
| P7.1 | Opened | White card. Two columns from `md` up, one on phones. Tab order follows the reading order | Browser (columns); Eye |
| P7.2 | Edit: loading; error; not found | Card with "Loading..."; error box, no form | Existing (not found); Browser |
| P7.3 | Edit | The MRN shows above the form as text, not as a field | Existing |
| P7.4 | Wrong values | Message below the field, red border, `aria-invalid` | Existing (texts); Browser (border) |
| P7.5 | Nothing changed (edit) | Save is off | Existing |
| P7.6 | Saving | "Saving...", all fields and Cancel are off; one request on a double click | Existing |
| P7.7 | Server refuses, server error, lost connection | Error box above the buttons; typed text stays | Existing |
| P7.8 | Conflict (409) | Error box with the text and Reload. On a phone Reload goes below the text | Existing (text); Browser |
| P7.9 | Reload fails | Both messages show; the form stays | Existing |
| P7.10 | Language changed while typing | Typed text stays | Existing |
| P7.11 | Direction | Phone is left-to-right; names and lists follow the typed text | Existing |
| P7.12 | Date field and dropdown | The browser's own controls, with the new border and size | Eye |

### P8: Visit page, `/visits/:id`

| Id | Case | Expected result | Covered by |
|---|---|---|---|
| P8.1 | Own draft | Back link, title with date, yellow "Draft". One card for raw notes, one for the four SOAP fields | Existing (names); Eye |
| P8.2 | Loading; error; not found | Card with "Loading..."; error box | Browser |
| P8.3 | Signed | "Signed" in a quiet colour; fields read-only on a grey ground, text still 4.5:1; no action buttons | Existing; Browser (colour) |
| P8.4 | Another doctor's draft | "Draft", read-only fields, no action buttons. No new text explains it | Existing; Eye |
| P8.5 | AI text in the fields, not signed | One "AI draft" label beside the title, and a pale yellow ground behind the SOAP fields. The label shows once: tests look for one | Existing (label); Eye |
| P8.6 | AI draft, then signed | The label and the yellow go away, as today | Existing (code path); Eye |
| P8.7 | Raw notes are empty; nothing changed; a SOAP field is empty | "Draft with AI", "Save draft" and "Sign" are off, in that order | Existing ("Save draft", "Sign"); New unit ("Draft with AI") |
| P8.8 | Waiting in the queue; drafting | The queue place, then "Drafting the note..."; fields and buttons are off | Existing; Eye |
| P8.9 | AI is down, too many requests, job failed | Error box; typed text stays; buttons work again | Existing |
| P8.10 | Conflict (409) on save, draft or sign | Error box with the text and Reload | Existing (save, draft); sign uses the same code |
| P8.14 | Saving or signing is running; fails for a reason other than a conflict | Fields and buttons are off; then an error box, and the typed text stays | New unit |
| P8.11 | Replace the SOAP text; sign | The browser's own question window, as today | Existing |
| P8.12 | 8000 characters | The field scrolls inside; the page does not go sideways | Browser |
| P8.13 | Phone at 320 px, Arabic | The three buttons wrap, each fully readable | Browser |

### P9: AI settings, `/admin/ai-settings`

| Id | Case | Expected result | Covered by |
|---|---|---|---|
| P9.1 | Opened | Card "In use" with provider and model; card with the two dropdowns and Save | Existing; Eye |
| P9.2 | Settings are loading; cannot be read | Card with "Loading..."; error box, no form | Existing |
| P9.3 | Provider list is loading | "In use" already shows; "Loading..." in place of the form | Existing |
| P9.4 | AI is down | "In use" shows; error box with "Try again" | Existing |
| P9.5 | One provider is down | Listed as "unavailable" and cannot be chosen | Existing |
| P9.6 | Provider has no models | "This provider has no models."; Save is off | Existing |
| P9.7 | Model in use is not offered | The text shows in "In use" with a warning icon in the normal text colour, on pale yellow | Existing (text); Eye |
| P9.8 | Saving; saved | "Saving..." and fields are off; then "Saved." with a tick | Existing |
| P9.9 | Save refused, or AI goes down before Save | Error box; the choice behaves as today | Existing |
| P9.10 | Long model name at 320 px | Wraps in the card; the dropdown does not go past the card | Browser |

## Implementation Decisions

### Look

- **Colours.** All colours are tokens in `src/index.css` under `@theme`. Screens use only tokens; Tailwind's `neutral` and `amber` classes go away.

| Token | Value | Use | Measured contrast |
|---|---|---|---|
| ground | #ecf4fe | page | - |
| ink | #16233d | main text | 14.1 on ground, 14.8 on draft pale, 10.7 on draft yellow |
| main | #0b5cd5 | main button, banner | 6.0 with white |
| dark blue | #0a4aad | text on pale blue, links | 7.0 on pale blue, 8.1 on white |
| pale blue | #e4effd | second button, tags | - |
| muted | #55647d | small text | 6.0 on white, 5.4 on ground, 5.3 on quiet grey, 5.7 on draft pale |
| banner label | #d6e6fe | small labels on the banner | 4.7 on main |
| danger | #d92d31 | allergy block only | 4.8 with white |
| danger text | #b3261e | errors, sign out | 6.5 on white, 5.9 on ground, 5.7 on error pale |
| error pale | #fdecec | error box | - |
| draft | #ffcf5c, #fff8e6 | draft label, draft row | with ink, see above |
| quiet grey | #edf2f9 | read-only fields, "Signed" | - |
| field border | #7a8aa5 | inputs | 3.5 on white |
| line, banner line, selection | #e3ebf6, #a9c9f8, #bcd7fb | lines between rows, border of Edit on the banner, selected text | - |

- **Danger is never a text colour.** #d92d31 on the ground is only 4.3:1. Errors use #b3261e. Text on the red block is pure white; pale blue there is only 4.1:1.
- **Focus ring.** Ink on light areas. On the blue banner it is white, because ink on blue is only 2.6:1.
- **Red.** The allergy block is the only solid red block. Errors are dark red text on a pale box with an icon.
- **Fonts.** Poppins 400, 500, 600 and 700, Latin and extended Latin. Tajawal 400, 500 and 700, Arabic and Latin. Tajawal has no 600, so the browser uses 700 there. English pages use Poppins, then Tajawal, then the system font. Arabic pages use Tajawal, then Poppins, then the system font. Tajawal also has Latin letters, so it draws a Latin name on an Arabic page. `font-display: swap`. The woff2 files and both licence texts go in `src/assets/fonts`, so the build gives them hashed names and Nginx caches them. They are downloaded once by the developer, from Google Fonts, and committed unchanged.
- **Text size.** 16 px or more in inputs, because iPhones zoom in on smaller ones.
- **Drawing.** `const art` becomes one component. It needs a blue ground, because the coat is white. Its small red cross becomes blue: red belongs to allergies, and the red cross is a protected sign.
- **Icons.** One file of small SVGs, copied from the mockup and hidden from screen readers. Back, previous and next arrows are added.
- **Brand.** "Hospital" in blue and "AI" in ink. The name is the same in both languages, so it moves from the text files into the brand component, and `app.title` is removed.

### Structure

- **Shared parts:** Button (main, second, plain, white, on-banner), Card, Field, error box, loading line. Field moves out of the patient form, so sign-in uses it too. Labels stay the same.
- **Shell:** one block of HTML. Below `md`, CSS places the same links at the bottom of the screen. On a phone the Tab key therefore reaches the links before the language button. This is the cost of having each link once.
- **Patient page order** is the HTML order. Wide screens only place cards in columns.
- **Age** is a small function beside the date formatting. It takes the date of birth and "now". The text comes from the browser's `Intl.NumberFormat` with a unit, which knows the Arabic plural forms. Text keys with plurals would break the test that both languages have the same keys.
- **AI text stays exactly as it came.** No no-break space is added at display time. It would need guessing what a unit is, and a doctor who copies the text would copy hidden characters. `text-wrap: pretty` is allowed, because it changes only the line breaks.
- **`logicalProperties.test.ts`** refuses words such as `left`, `right` and `text-left` as classes. Use `start`, `end` and `inset-x-0`.

### Rules that keep the existing tests green

- The home heading stays "Doctor home".
- Error boxes use `role="alert"`. The allergy block does not: it is always there, and tests expect one alert.
- "AI draft", "Signed", and the MRN each appear once on their page, as the full text of one element.
- The summary card stays the only `section` with `aria-busy`, and its first paragraph is the summary.
- No new `aria-label` on the visit page. The browser tests find fields by part of their name.
- No `text-transform` on the summary note: the browser test reads the text as displayed.

### Texts to add

Everything else reuses existing texts: "Date of birth" and "Sex" from the form, "Welcome" and "New patient".

| Key | EN | AR |
|---|---|---|
| `patients.mrn` | MRN | رقم الملف الطبي |
| `patients.age` | Age | العمر |
| `nav.roles.Doctor` | Doctor | طبيب |
| `nav.roles.Admin` | Admin | مدير النظام |
| `home.allPatients` | See all patients | عرض كل المرضى |

### Build slices

Each slice leaves the app working, with lint, unit tests and build green.

1. **Foundation:** tokens, fonts and licences, icons, Button, Card, Field, error box, loading line, contrast test.
2. **Shell:** side menu, phone layout, loading screen, no-access box. Start `e2e/design.spec.ts`; each later slice adds its screen to it.
3. **Patient page:** banner, initials, age, allergies, conditions, summary, visits.
4. **Patient list and form.**
5. **Visit page.**
6. **Sign-in, home, AI settings,** with the drawing.
7. **Final check:** Impeccable `detect`, the by-eye list, the full browser tests on the Docker setup, README pictures, documents.

### Files expected to change

All under `frontend/` unless noted.

| Slice | Files |
|---|---|
| 1 | `src/index.css`, `index.html`, `src/components/ui/button.tsx`; new `src/assets/fonts/*`, `src/theme.test.ts`, and `card.tsx`, `field.tsx`, `notice.tsx`, `icons.tsx` in `src/components/ui/` |
| 2 | `src/components/AppShell.tsx`, `guards.tsx`, `LanguageSwitcher.tsx`; new `Brand.tsx` there; new `e2e/design.spec.ts` |
| 3 | `src/features/patients/PatientPage.tsx`, `src/features/copilot/SummaryCard.tsx`, `AiJobStatus.tsx`; new `src/lib/age.ts`, `src/lib/initials.ts` with tests |
| 4 | `src/features/patients/PatientsPage.tsx`, `PatientForm.tsx`, `NewPatientPage.tsx`, `EditPatientPage.tsx` |
| 5 | `src/features/visits/VisitPage.tsx` |
| 6 | `src/features/auth/LoginPage.tsx`, `src/features/doctor/DoctorHome.tsx`, `src/features/admin/AiSettingsPage.tsx`; new `src/components/DoctorDrawing.tsx` |
| 7 | in the repo root: `docs/screenshots/*.png`, `README.md` (font licences, browser test note), `SPEC.md` (a decision line for the design), `PRODUCT.md` |
| 2 to 6 | `src/locales/en.json`, `ar.json`; new cases in the existing test files |

No change to `package.json`, `nginx.conf`, the backend or the AI service.

## Testing Decisions

- `Seams:` the whole app rendered with a fake server (`src/test/harness.tsx`, exists), and the built app in a real browser. The second one exists for the full Docker setup; new is a file that gives made-up API answers inside the browser.
- **Existing tests that must change: none.** On 2026-12-29 all 140 unit tests passed before this work. New cases are added beside them.
- **`e2e/design.spec.ts`** answers every `/api` request itself. So it can show every state (AI down, queue, conflict) at every width, needs no password, and writes no data. It runs with the other browser tests in CI, and locally against `npm run build` and `npm run preview` with `E2E_URL=http://localhost:4173`.
- It measures: page width, control height, position, computed colour and font, and requests to other addresses. It does not compare pictures: fonts draw differently on each machine, and such tests fail for no reason.
- Made-up answers can become different from the real API. The existing Flow tests cover the real one.
- The contrast test reads the token values from `src/index.css` and checks the pairs in "Colours". It cannot know which pair a screen uses.
- **By eye,** in English and Arabic, at 390 and 1280 px: each screen and each state marked Eye. Once on a real phone or simulator: P2.5 and P2.6.
- **README pictures:** run `e2e/screenshots.spec.ts` with `E2E_SCREENSHOTS=1` against the real model. Mary Collins has no allergies, so the first picture shows the neutral card.
- No automatic test covers P5.6 (no change in behaviour) and the rows marked only Eye: P1.7, P1.12, P2.5, P2.6, P2.14, P4.5 and P7.12.

## Out of Scope

Dark mode, new features on home, appointments, user management, DESIGN.md, backend work, new texts that explain read-only notes, a new date format, own dialogs instead of the browser's question window, and a warning before leaving unsaved work.

## Further Notes

- `.impeccable/` in the repo root is not tracked by git and is not part of this work.
- Impeccable `detect` gives advice. A finding that goes against this spec is noted, not followed.

## Appendix: PRODUCT.md draft

Confirmed by the user on 2026-12-29. Facts come from SPEC.md, the README and `docs/intent/hospital-ai-copilot.md`.

```markdown
# Product

## Platform

web

## Users

- Doctors: read a patient's history before a visit, write visit notes, and sign them.
- Admins: choose the AI provider and model the app uses.

## Product Purpose

HospitalAI helps doctors with paperwork. The AI summarizes a patient's history and turns rough notes into a structured SOAP note. The doctor edits and signs it. Nothing the AI writes enters the patient record on its own.

## Positioning

The AI model runs on the owner's own computer, so clinical text is not sent to an outside service.

## Operating Context

- A doctor opens a patient, reads the summary, starts a visit, types rough notes, asks for a draft, edits it and signs.
- An AI answer can take a minute or more, so it runs in the background and shows its progress.
- When the AI is down, the rest of the app keeps working.

## Capabilities and Constraints

- Built: patients, visit notes with signing, AI summaries, AI drafts, AI settings.
- Not built yet: screens for appointments and user management.
- A signed note cannot be changed.
- An AI-drafted note is labelled as an AI draft until the doctor signs. A summary has the heading "AI history summary".
- The app never adds a name, MRN, phone number or date of birth to an AI request.
- Terms: MRN, SOAP note, visit, draft, signed.

## Brand Commitments

- Name: HospitalAI, the same in English and Arabic.

## Evidence on Hand

- Demo data with four made-up patients. Pictures in docs/screenshots. Load test results in docs/load-tests.md.
- A portfolio project. No real patients, customers or medical certification: do not claim any.

## Product Principles

- The AI drafts; the doctor decides.
- Patient privacy comes before convenience.
- The clinical work must go on when the AI does not.
- English and Arabic are equal.

## Accessibility & Inclusion

- English (left-to-right) and Arabic (right-to-left), chosen per user.
```
