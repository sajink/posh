# Audit record

There is no database. The course is in files (`src/Posh.Web/Content`), and so is the record of who took it: one JSON file per
person, `{10-digit mobile number}.json`, in the audit folder (`Posh:AuditFolder`, default `_audit` in the app folder).
Code: `src/Posh.Core/AuditStore.cs`.

```json
{
  "phone": "9845012345",
  "name": "Asha",
  "language": "ml",
  "slidesDone": 12,
  "trainedAt": "2026-12-22T00:49:10+00:00",
  "logins": ["2026-12-22T00:40:02+00:00"],
  "attempts": [
    { "name": "Asha", "language": "ml", "score": 8, "total": 10, "passed": true,
      "takenAt": "2026-12-22T00:52:31+00:00", "answers": [1, 2, 0, 3, 1, 2, 3, 0, 1, 0] }
  ]
}
```

- `logins` gets an entry per sign-in, and `attempts` one per finished quiz. The app only adds to them.
- `answers` are the options picked, counted from 0.
- Slides count as done in order, one at a time; the server refuses to skip ahead and opens the quiz after the last one.
- The quiz is marked on the server. After a fail, only the slides to read again are shown; the right answers appear after a pass.
- The training record page shows the first pass, or the best score so far for someone who hasn't passed.
- Times are stored in UTC and shown in `Posh:TimeZone` (default `Asia/Kolkata`) in the CSV.

## Looking after the folder

- **It holds names and mobile numbers.** `.gitignore` and the publish step leave `_audit` out, and the site never serves it.
  If you use another folder inside the repository, exclude that too.
- **Put it on a disk that lasts.** On a server or in a container, set `Posh:AuditFolder` to a path outside the app folder,
  or a deploy can wipe it. Back it up like any other compliance record.
- **Run one instance of the app per folder.** Changes are kept in order in memory, so two instances could overwrite each other.
- Each save replaces the whole file in one step, so a crash can't leave half a record. If a file is damaged anyway, the app
  names it in the log and leaves it alone; the training record page won't open until it is fixed or moved.
- The files are not tamper-proof: anyone who can write to the folder can change them. Restrict access to the folder.
- To remove a person's record, delete their file.
