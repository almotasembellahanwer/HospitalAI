# Product

<!-- impeccable:product-schema 1 -->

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
