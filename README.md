# POSH training

Training website on preventing sexual harassment at work (POSH Act, 2013): 12 slides with subtitles, then a
10-question quiz. 8 out of 10 (80%) passes. English, Hindi, Malayalam, Kannada and Bengali; people can switch at any time.
There is no audio.

People enter their mobile number and a code sent to it by SMS, so there is a record of who took the training. There are no
accounts or passwords.

## Layout

| Path                    | What                                                                     |
|-------------------------|--------------------------------------------------------------------------|
| `src/Posh.Web/Content`  | **The course**: slides, subtitles and questions as files                  |
| `src/Posh.Web`          | ASP.NET Core (.NET 10) API + plain JS front end in `wwwroot`, sign-in by SMS code |
| `src/Posh.Core`         | Course loading, marking, SMS codes, training record, audit files         |
| `tests/Posh.Tests`      | Marking, SMS code, report, audit file and course file tests              |

There is no database. Who signed in, slides finished and quiz results are kept as one JSON file per person:
[DATA_MODEL.md](DATA_MODEL.md).

## Changing the course

| File                         | Holds                                                                     |
|------------------------------|---------------------------------------------------------------------------|
| `Content/{en,hi,ml,kn,bn}.json` | `slides` (title, points, captions) and `quiz` (text, 4 options)        |
| `Content/course.json`        | For each question, the right option and the slide that covers it, counted from 1 |
| `wwwroot/i18n.js`            | Buttons and other interface text                                          |
| `wwwroot/art.js`             | The picture for each slide, in slide order                                |

- Start a point with `✓ ` for a do or `✗ ` for a don't.
- Slide 9 says that everyone must report harassment they come to know of. That is a workplace rule, not part of the Act, so
  it needs to be in your own policy too.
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

Open http://localhost:5070. With no SMS provider set up, Development writes the code to the console instead of sending it.
In Development, 98450 12345 can see the training record.

To look around without signing in, use the demo switch. It only works in Development:

```powershell
dotnet run --project src/Posh.Web --launch-profile http -- --Posh:DemoPhone=9845012345 --Posh:AuditFolder=_audit/demo
```

## Settings

| Setting                                | Value                                                            |
|----------------------------------------|------------------------------------------------------------------|
| `Posh__AuditFolder`                    | Where the audit files go. On Azure App Service the default is `/home/_audit`, which deployments leave alone. Elsewhere in production use a full path outside the app folder. Back it up |
| `Posh__Admins`                         | Mobile numbers, comma separated, that can open the training record and download it as CSV |
| `Posh__CommitteeContact`               | Internal Committee contact shown on the start page and slides 9 and 10: `posh@example.com;Name,phone;Name,phone` |
| `Posh__SessionHours`                   | How long a sign-in lasts at most (default 8). It also ends when the browser closes |
| `Sms__...`                             | Your SMS provider, below. Outside Development the app won't start without it. In Development without it, codes appear in the console |
| `Otp__...`                             | Limits on codes, below                                           |
| `ASPNETCORE_FORWARDEDHEADERS_ENABLED`  | `true` behind Azure App Service, so limits see each visitor's address |

## SMS provider

**SMSIndiaHub** is built in. It needs three settings:

| Setting        | Value                                                                                      |
|----------------|--------------------------------------------------------------------------------------------|
| `Sms__ApiKey`  | Your API key. Never put it in the repository                                                |
| `Sms__Sender`  | Your 6-letter sender ID                                                                    |
| `Sms__Message` | Your message exactly as registered under TRAI's DLT rules, with `{code}` for the code       |

They can be app settings on the server, or go in `src/Posh.Web/appsettings.Local.json`, which git ignores but a publish
from this folder includes:

```json
{ "Sms": { "ApiKey": "", "Sender": "ABCDEF", "Message": "{code} is your verification code ..." } }
```

**Any other provider** with an HTTP API works too. Set these instead:

| Setting               | Value                                                                               |
|-----------------------|-------------------------------------------------------------------------------------|
| `Sms__Url`            | The provider's https address                                                        |
| `Sms__Method`         | Default `POST`                                                                      |
| `Sms__Body`           | The request body                                                                    |
| `Sms__ContentType`    | Default `application/json`                                                          |
| `Sms__Headers__{name}` | One setting per header, such as the API key. Keep it in app settings or user-secrets, never in the repository |
| `Sms__SuccessText`    | Text that must be in the reply, for providers that answer 200 even when they refuse a message |

`{phone}` (10 digits) and `{code}` are filled in wherever they appear in the address and body. Add the country code yourself.
For example, for Twilio, whose API takes a form and HTTP Basic sign-in:

```
Sms__Url          = https://api.twilio.com/2010-04-01/Accounts/{your account SID}/Messages.json
Sms__ContentType  = application/x-www-form-urlencoded
Sms__Body         = To=%2B91{phone}&From=%2B{your number}&Body={code}+is+your+POSH+training+code
Sms__Headers__Authorization = Basic {base64 of key:secret}
```

Send yourself a code after setting this up. A refusal is logged with the provider's reply, without the code.

## Limits on codes

| Setting                  | Default    | Limits                                                     |
|--------------------------|------------|------------------------------------------------------------|
| `Otp__ValidFor`          | `00:05:00` | How long a code works                                      |
| `Otp__ResendAfter`       | `00:00:30` | Wait before another code to the same number                |
| `Otp__Tries`             | 5          | Wrong tries before a code stops working                    |
| `Otp__PerPhonePerHour`   | 5          | Codes to one number                                        |
| `Otp__PerAddressPerHour` | 60         | Codes asked for from one network address. Raise it if a large office trains at once |
| `Otp__PerDay`            | 1000       | Codes in total over 24 hours, which caps the SMS bill      |

Codes and counts are kept in memory, so a restart clears them. The page text mentions 5 minutes and 30 seconds: change
`i18n.js` too if you change those.

## Licence

[MIT](LICENSE)
