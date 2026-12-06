# Path table: T9 (login, app shell, language switch)

Uses `POST /api/auth/login|logout`, `GET /api/auth/me` and `PUT /api/auth/me/language` from T4.

| Path | Success | Failure | Duplicate | Empty | Limit | Abandoned | Switched option | Reopen to edit | Test |
|---|---|---|---|---|---|---|---|---|---|
| Login form submit | valid credentials: redirect to the home route, user loaded | wrong credentials: stay on the form and show the server's invalid-credentials message (not "Unauthorized"); the global 401 handler must not fire for the login request | double click on submit: one request | empty email or password: inline error, no request | very long input or malformed email: server 400 shown | leaves the page mid-submit: no state update after unmount | form shown in Arabic: labels and errors in Arabic, RTL | n/a | vitest |
| Login, server errors | n/a | 5xx or network failure: generic error message, form stays usable | n/a | n/a | n/a | n/a | n/a | n/a | vitest |
| Login, inactive user | n/a | same message as wrong credentials | n/a | n/a | n/a | n/a | n/a | n/a | vitest |
| Route guard | `/me` 200: protected routes render | `/me` 401: redirect to `/login`, original path kept for after login | n/a | while `/me` is loading: loading state, no flash of protected content | n/a | session expires or the user is deactivated mid-session: next API 401 redirects to `/login`; a 401 while already on `/login` does not redirect again (no loop) | n/a | after login, return to the kept path | vitest |
| Visiting `/login` while logged in | redirect to the home route | n/a | n/a | n/a | n/a | n/a | n/a | n/a | vitest |
| Logout | `POST /api/auth/logout`, query cache cleared, redirect to `/login` | logout request fails (401 or network): still clear local state and go to `/login` | n/a | n/a | n/a | n/a | n/a | back button after logout does not show protected content | vitest |
| App shell sidebar by role | Doctor sees doctor items only; Admin sees admin items only (patients and visits are Doctor-only, so an Admin link would 403) | n/a | n/a | n/a | n/a | n/a | login as the other role on the same browser: sidebar matches the new role | n/a | vitest |
| Admin-only routes as Doctor | n/a | hidden from the sidebar; a direct URL redirects to the Doctor home with a forbidden notice; an API 403 shows a forbidden message | n/a | n/a | n/a | n/a | n/a | n/a | vitest |
| Language switcher | click calls `PUT /api/auth/me/language`; `html` gets `lang` and `dir` at once; the control offers the other language, in both directions | request fails: UI keeps the previous language and shows an error | same language chosen again: no request | n/a | n/a | n/a | en to ar to en each flips `dir` and updates `me` | reload: language comes from `me.preferredLanguage` after login, from the stored value before login | vitest |
| Language on the login page (not logged in) | switch applies locally and is stored | no `PUT` is sent (401 would follow) | n/a | n/a | n/a | n/a | n/a | after login, the user's saved preference wins | vitest |
| Language change, session expired | n/a | `PUT /me/language` returns 401: redirect to `/login`, previous language kept | n/a | n/a | n/a | n/a | n/a | n/a | vitest |
| Home route per role | Doctor lands on the Doctor home; Admin lands on the Admin home (AI settings page, per decision 5) | n/a | n/a | n/a | n/a | n/a | n/a | n/a | vitest |
| Translations | every new key exists in `en.json` and `ar.json` (parity test) | a missing key fails the test naming it | n/a | n/a | n/a | n/a | n/a | n/a | vitest |
| Logical CSS properties | no physical `ml/mr/pl/pr/left/right` utilities in the new components | the existing scan fails naming the file | n/a | n/a | n/a | n/a | n/a | n/a | vitest scan |
| Manual end-to-end | log in as both users in EN and AR, switch to Arabic, reload, Arabic persists | n/a | n/a | n/a | n/a | n/a | n/a | n/a | manual with the Playwright site runner against the local stack, needs the backend, Postgres and secrets set |

Decisions to confirm:
1. The global 401 handler redirects to `/login`, except for the login request itself (the deferred review finding).
2. The language control becomes a two-way switcher (the deferred review finding).
3. Logging in as a different user clears the TanStack Query cache.
4. Direct URL to an admin route as Doctor redirects to the Doctor home with a forbidden notice.
5. Admin sees admin items only and lands on the AI settings page; Admin cannot open Doctor pages.
