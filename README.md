# Nocturne

Nocturne is a .NET 10 Blazor WebAssembly app. C# and Razor handle the interface, task state, filtering, validation, progress, account separation, and local-task import. The small JavaScript bridge in `src/Nocturne.Client/wwwroot/js/firebase-bridge.js` is limited to Firebase's browser SDK and browser storage. Google sign-in and realtime task sync retain the existing Firebase project and data format.

## Safe layout experiments

The `codex/layout-sandbox` branch contains a separate app for layout work. Start it from the repository root:

```powershell
.\scripts\preview-layout.ps1
```

Open `http://127.0.0.1:5180`. The script watches for changes; refresh the browser if an edit does not appear. Use `-NoWatch` for a regular run, or `-Port 5181` for a second preview. Stop with Ctrl+C.

- Change **`src/Nocturne.Preview/Pages/Dashboard.razor`** for layout experiments. It is a copy, separate from the production dashboard.
- Change **`src/Nocturne.Preview/wwwroot/preview-theme.css`** for colors, fonts, spacing, and other aesthetic overrides. The live app never loads this file.
- Preview motion lives in **`src/Nocturne.Preview/wwwroot/js/preview-motion.js`**. Task-view tabs crossfade; task cards animate into place and expand for editing. Reduced-motion preferences disable movement.
- Completing, reopening, deleting, or clearing tasks offers **Undo** for 10 seconds, paused while hovered or focused. Undo preserves the original task fields and refuses to overwrite a newer change. Resetting or switching the demo account clears undo.
- Sound starts off. The speaker button enables quiet completion tones; only this preference is saved in browser storage. Demo tasks still remain in memory and never connect to Firebase.

The live app now uses the psycho core glass design and interactions with its existing Google sign-in and Firebase task storage. Production undo validates the current cloud records in a transaction before restoring anything. Deletion undo restores task IDs and task details, with a new server creation timestamp as required by the existing rules; completion undo preserves the original creation timestamp. Completed tasks are cleared in groups of up to 200 so each undo stays atomic. No security rules or Firebase project configuration are changed by this release.
- The banner provides **Reset demo**, **Empty list**, **Sign-in view**, and **Demo tasks**. Every account and task is fake. Changes last only until refresh and never touch Firebase or browser-local production tasks. The Google button in the preview also uses the fake account.
- The preview references the real core logic and keyword component, but has its own in-memory backend. Its preview-local static assets exclude `firebase-bridge.js` and `appsettings.json`; CI checks this packaging boundary.
- For another design direction, create a branch from this sandbox: `git switch -c codex/layout-glass`. Keep experiments under `Nocturne.Preview`.
- Pull requests targeting `main` run **Preview checks**: core tests, preview behavior tests, production build, preview build, and the isolation checks. They have read-only repository permission and no deployment step.
- Production Pages deployment is restricted to the `main` ref, including manual runs. Review a design before intentionally porting approved changes to `Nocturne.Client` and merging to `main`.

No production Firebase configuration or security-rule changes are needed for layout work. This sandbox is for UI experiments, not a substitute for emulator tests when changing the real backend.

## Build and publish

Install the .NET 10 SDK, then run:

```text
dotnet run --project tests/Nocturne.Core.Tests/Nocturne.Core.Tests.csproj
dotnet run --project src/Nocturne.Client/Nocturne.Client.csproj
dotnet publish src/Nocturne.Client/Nocturne.Client.csproj -c Release -o artifacts/site
```

GitHub Pages uses the GitHub Actions source. `.github/workflows/pages.yml` tests the C# core, builds the app, sets the `/nocturne/` base path, and publishes `artifacts/site/wwwroot`. C# source remains in the repository; the browser runs compiled .NET WebAssembly. The initial download is larger than the former plain JavaScript app.

## Task tools

Tasks default to **P4** (lowest, neutral). **P1** is highest/red, **P2** pink, and **P3** blue. Set priority in the creation/edit selector or type **p1** / **priority 1** (similarly 2–4) while creating a task. Keywords highlight in the matching color, preview the selector, disappear on save, and combine with date/Daily keywords. The last priority wins if several are present. Removing a keyword restores the manual selector value; a new task starts at P4. Every view initially sorts P1 → P4, then by due date and creation time for ties; manual sort options remain available. Existing documents without a priority field are read as P4, and old clients that omit priority when editing preserve the stored value. Keyword rules return typed metadata shared by highlighting, preview, and submission in `TaskKeywords.cs`.

Date keywords work during task creation: **today**, **tomorrow**, **day after tomorrow**, **next week** (+7 days), **next month**, **in 3 days**, **in 2 weeks**, and weekday names such as **Friday** or **next Monday**. A bare weekday includes today; `next` makes it strictly future. **12/10** means month/day and chooses the next December 10, including today; **12/10/2027** and **2027-12-10** specify the year and may be in the past. Yearless February 29 chooses the next leap day. Invalid dates stay ordinary text. Date phrases highlight in lavender, show the exact resolved date in the picker/help text, and are removed on submission. `on` and `due` can prefix a date. If several dates are typed, the last one wins and the preview says so. A typed date overrides the manual picker until removed; removing it restores a previously selected manual date. Date keywords combine with **daily**/**every day** to set a daily task's start date. Relative dates use the local day at submission.

Set an optional **Due date** when adding or editing a task; **Remove date** clears it. **My day** (the initial view) includes unfinished undated tasks and unfinished tasks dated today or earlier. **Upcoming** shows only unfinished tasks dated after today, using priority order by default. Completed tasks appear only in **All tasks** and **Completed**. Search/category filters work in all views. A future date on a daily task is its start date: it enters My day on that day and repeats there daily afterward. Dates are calendar-day ordinals rather than UTC instants, so the selected date stays the same across devices. Open tabs update date-based views within 30 seconds of midnight or on resuming. The due-date schema is optional, preserving existing documents.

When creating tasks, type **daily** or **every day** anywhere in the name. Recognized whole-word phrases highlight immediately and preview Repeat daily; pressing Enter (or Add task) removes them from the saved name and enables daily recurrence. Matching ignores case. Removing a phrase before saving removes its automatic setting; a manually selected Repeat daily option is kept. Keyword-only input asks for a task name. The rule registry in `src/Nocturne.Core/TaskKeywords.cs` controls both highlighting and submission and can be extended with more setting rules.

Check **Repeat daily** when adding or editing a task. A daily task can be completed for the current local calendar date and becomes active again the following day, even after closing the app or skipping several days. An open tab refreshes within 30 seconds of midnight (or when it resumes). Devices use their own local dates. Completion is stored as a day ordinal, so reopening a task never requires a reset write or creates duplicate tasks. Changing repeat mode starts the task as active; editing its name/category preserves completion. **Clear completed one-time tasks** preserves recurring tasks; use Delete to remove a daily task permanently.

Use **Edit** beside any task to change its name or category; press Enter to save or Escape to cancel. Edits sync across devices and preserve completion and creation time. Search matches task names without case sensitivity and combines with the All/Active/Completed tabs and the Work/Personal category filter. Sort by priority (default), due date, oldest, newest, or A–Z. These view settings apply to the current session; adding a task resets the view so the new task is visible.

## Configuration

Edit `src/Nocturne.Client/wwwroot/randomDescriptionOfTheDay.json` to add or change the daily description below the dashboard heading. It is a JSON array: add each description as a quoted string, separated by commas (no comma after the last entry). Push changes to `main` to publish them. Nocturne makes a random selection seeded by the device's local calendar date, so it stays consistent throughout the day and across devices with the same date. An open app refreshes the description within 30 seconds of a date change. Random choices can repeat on consecutive days. Empty entries are ignored; an empty, invalid, or unavailable file falls back to the original description.

Firebase project: `nocturne-e4a34`. Public web app identifiers are in `src/Nocturne.Client/wwwroot/appsettings.json`. Do not publish service-account or provider private keys.

Google sign-in is configured in `firebase.json`. Deploy authentication configuration with `npx -y firebase-tools@latest deploy --only auth --project nocturne-e4a34 --config firebase.json`. The domain `chrishohl.github.io` remains configured in Firebase Authentication's Authorized domains settings.

## Storage and security scope

Tasks are stored in Cloud Firestore at `users/{uid}/tasks/{taskId}`. Signing in with the same Google account on another device loads the same list. Realtime listeners keep additions, completion changes, and deletions synchronized. Each task is a separate document, so changes on another device do not replace an entire task list.

Firestore Security Rules allow only the authenticated owner to read or write their task path, reject anonymous access, validate text/type/category/field limits, and protect creation timestamps. The database uses Standard edition in `us-central1`. Deploy its rules/indexes before publishing app changes with `npx -y firebase-tools@latest deploy --only firestore --project nocturne-e4a34 --config firebase.json`.

Saved tasks from the previous browser-local versions can be imported with the in-app import button after signing in. Import uses deterministic IDs and transactions to skip existing cloud documents. It preserves original local data and does not silently assign unsigned tasks to an account. Import markers hide already-imported local lists.

The web client uses memory caching. If connectivity drops after loading, writes may wait until reconnection; keep the tab open until the status says "Synced to your account." Pending writes are not guaranteed to survive closing the tab. Signing out unsubscribes listeners and clears the rendered task list.

## Optional providers

Apple: configure an Apple Services ID, signing key, Team ID, and Firebase callback URL in the provider consoles. Keep Apple private keys out of this repository. Set `Providers:Apple` to true in `appsettings.json` only after setup.

Phone: enable Firebase phone authentication, configure SMS billing/regions and abuse limits, then set `Providers:Phone` to true. The client verifies a code through Firebase and requires reCAPTCHA. Phone numbers are sent to Google for abuse prevention, disclosed before sending a code.

## Verification

Emulator tests cover two-device realtime add/complete/delete, simultaneous additions, idempotent import, account isolation, anonymous/unauthenticated denial, and schema/timestamp validation. UI lifecycle checks cover loading, rejected-write recovery, import, and sign-out cleanup. Production rules are compiled before deployment. These tests do not replace review before broader public use.

Run validation with `npm install`, `npm run test:ui`, and `npm test`. The cloud integration tests use a demo project in the local Firestore emulator and never write to production. Java 21 or newer is required for the emulator.
