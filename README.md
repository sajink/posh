# POSH training

Training website on preventing sexual harassment at work (POSH Act, 2013): 12 slides with subtitles, then a
10-question quiz. 8 out of 10 (80%) passes. English, Hindi, Malayalam, Kannada and Bengali; people can switch at any time.
There is no audio.

People sign in with their mobile number, so there is a record of who took the training.

## Layout

| Path                    | What                                                                     |
|-------------------------|--------------------------------------------------------------------------|
| `src/Posh.Web/Content`  | **The course**: slides, subtitles and questions as files                  |
| `src/Posh.Web`          | ASP.NET Core (.NET 10) API + plain JS front end in `wwwroot`, sign-in via Inda.Rp |
| `src/Posh.Core`         | Course loading, marking, training record, audit files                    |
| `tests/Posh.Tests`      | Marking, report, audit file and course file tests                        |

There is no database. Who signed in, slides finished and quiz results are kept as one JSON file per person:
[DATA_MODEL.md](DATA_MODEL.md).

## Changing the course

| File                         | Holds                                                                     |
|------------------------------|---------------------------------------------------------------------------|
| `Content/{en,hi,ml,kn,bn}.json` | `slides` (title, points, captions) and `quiz` (text, 4 options)        |
| `Content/course.json`        | For each question, the right option and the slide that covers it, counted from 1 |
| `wwwroot/i18n.js`            | Buttons and other interface text                                          |
| `wwwroot/art.js`             | The picture for each slide, in slide order                                |

- Each slide has one caption more than it has points: the first introduces the slide, the rest go with one point each.
- Keep slides, questions and options in the same order in every language: they share one answer key.
- The files are read when the app starts, so restart it after an edit. It refuses to start if the languages don't line up.
- `dotnet test tests/Posh.Tests` also checks that the numbers in the subtitles and options (3 months, 90 days, ₹50,000) match the English.
- The interface text mentions 12 slides, 10 questions and 8 to pass. Change `i18n.js` too if you change those counts.
- The folder is outside `wwwroot`, so the answers can't be downloaded.

## Run locally

You need the .NET 10 SDK, nothing else.

```powershell
dotnet run --project src/Posh.Web --launch-profile http
```

Open http://localhost:5070. With no inda credentials, Development shows a stand-in sign-in page that asks for a mobile
number. In Development, 98450 12345 can see the training record.

## Settings

| Setting                                | Value                                                            |
|----------------------------------------|------------------------------------------------------------------|
| `Posh__AuditFolder`                    | Where the audit files go. In production use a full path outside the app folder, on a disk that is backed up |
| `Posh__Admins`                         | Mobile numbers, comma separated, that can open the training record and download it as CSV |
| `Posh__CommitteeContact`               | Internal Committee contact shown on the start page and slides 8 and 9 |
| `Inda__ClientId`, `Inda__ClientSecret` | The inda.id OIDC app. Outside Development the app won't start without a client id |
| `ASPNETCORE_FORWARDEDHEADERS_ENABLED`  | `true` behind Azure App Service, so sign-in callbacks use https   |

In the inda console, register the reply URL `https://{host}/inda/callback` and the sign-out return URL
`https://{host}/inda/signed-out`.
