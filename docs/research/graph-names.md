# Graph: app and script names, throttling

## Why a signed-in read left a Win32 app as a GUID

The Intune Management Extension log and registry name an app by ID only, often in capitals, with braces, or with a revision suffix (`<GUID>_2`, or a hash after the ID). The old name read compared those strings as they were, and it asked only one list. So an ID matched nothing when:

- the case or braces differed from Graph's lower-case ID;
- the ID had a revision suffix;
- the app was not a Win32 app (a Store app, an Office app, a script or a remediation), because only part of the app types were listed;
- the list had a second page that was never read;
- the app was deleted in Intune (Graph answers 404), which looked the same as "not read".

The new reader (`src/IntuneNames.cs`) normalises every ID (`IdKey.Normalize`), reads all pages of every list, then asks one by one for IDs that are still missing. A 404 in every kind means "Deleted in Intune (xxxxxxxx)". The mark is cached per tenant for 30 days.

## Endpoints

| Kind | List | One item | Permission |
|---|---|---|---|
| Apps (all types) | `GET /beta/deviceAppManagement/mobileApps?$select=id,displayName` | `/beta/deviceAppManagement/mobileApps/{id}` | `DeviceManagementApps.Read.All` |
| Platform scripts | `GET /beta/deviceManagement/deviceManagementScripts?$select=id,displayName` | `.../deviceManagementScripts/{id}` | `DeviceManagementScripts.Read.All` |
| Remediations | `GET /beta/deviceManagement/deviceHealthScripts?$select=id,displayName` | `.../deviceHealthScripts/{id}` | `DeviceManagementConfiguration.Read.All` |

The Microsoft Learn Graph reference for `mobileApp`, `deviceManagementScript` and `deviceHealthScript` lists these paths. Assumption, not verified against a live tenant here: a deleted object answers 404; some Graph services answer 400 with "not found" text, so both are read as deleted (`IntuneNameReader.IsNotFound`).

## Throttling

Microsoft Learn, "Microsoft Graph throttling guidance": a throttled call answers 429 (or 503) and may send `Retry-After`. The value is seconds; the HTTP-date form is also valid in HTTP, so both are parsed (`Retry.ParseRetryAfter`).

Rules in `src/NetSafety.cs`:

- Wait the `Retry-After` time plus a small random extra. Without it, back off 2, 4, 8 s with jitter.
- Give up on one call when the waits would pass about 60 s, or after 5 attempts. A wait over the budget is not slept.
- Calls run one after another with a short pause (120 to 150 ms). After the first throttled lookup the loop stops and reports how many were not read.
- Errors are shown as one short sentence (`GraphErrors.Explain`); raw JSON goes only to the details.

## Tokens

The sign-in token is sent only to `graph.microsoft.com` and `login.microsoftonline.com` over HTTPS, and redirects are not followed. A `nextLink` outside Graph is refused.
