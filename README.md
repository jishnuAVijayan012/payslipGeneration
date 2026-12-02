# Payslip Web (v2.0)

Salary Excel upload -> review/edit -> PIN-protected PDF payslips, following `Development_Web_App_v2.0.docx` and the approved prototype.


| Layer | Technology |
|---|---|
| Front end | React 19, TypeScript, Vite, MUI, React Router, Vitest (`frontend/`) |
| Back end | ASP.NET Core (net10.0), EF Core 9 + Pomelo MySQL, ClosedXML, PDFsharp (Noto Sans embedded), MailKit, Serilog (`backend/`) |
| Database | MySQL 8 (SQLite is supported for local development and tests) |
| Deploy | Docker Compose: nginx (HTTPS), API, MySQL, nightly backup |


Folders: `backend/` (Domain, Application, Infrastructure, Api, tests), `frontend/`, `deploy/`, `docs/` (API contract, user manual v2, screenshots, sample PDF), `archive/` (superseded v1 prototype code).

## Run locally (SQLite, no Docker)
```
cd frontend && npm install && npm run build && cp -r dist ../backend/Payslip.Api/wwwroot     # or: npm run dev (port 5173, proxies /api to 5080)
cd ../backend
export Database__Provider=sqlite Security__RequireHttps=false
FIRST_ADMIN_EMAIL=admin@seeroo.com FIRST_ADMIN_PASSWORD='Seeroo@2026Admin' dotnet run --project Payslip.Api -- create-admin
dotnet run --project Payslip.Api --no-launch-profile --urls http://localhost:5080
```
Data (database, signatures, logs, a development key) goes to `backend/data` (`Storage__Directory`). Set `Dev__LogOtp=true` to see password-reset codes in the console when no mailbox is configured (development only).


## Local development logins (current database)
| Role | Login | Password |
|---|---|---|
| Admin | `admin@seeroo.com` | `Seeroo@2026Admin` |
| HR | `meera.nair@seeroo.com` | `Meera@2026Seeroo` |
| Accountant | `viewer@seeroo.com` (username `viewer1`) | not recorded; reset it from the Users page |

Front end dev server: http://localhost:3000. API and Swagger: http://localhost:5080/swagger (run the API with `ASPNETCORE_ENVIRONMENT=Development`; Swagger is off in Production).

## Production (Docker Compose)
See `docker-compose.yml`, `.env.example`, `deploy/grants.sql`, `deploy/nginx/nginx.conf`, and section 13 of the user manual. Commands `migrate` and `create-admin` run through `docker compose run --rm api ...`.

## Tests
`cd backend && dotnet test` (domain rules, amount in words, import rules, insert-only, edits, concurrency, PIN lock, account lock, roles, anti-forgery, PDF) and `cd frontend && npm test`.

## First steps after install
Sign in -> change the temporary password -> Settings: set the generation PIN and the mailbox -> Profile: upload your signature -> Users: add HR/Accountant users -> Wizard.

## Notes
* One company-wide PIN (set by the Administrator in Settings) is used as the spec requires; the earlier prototype's per-user PINs are not used.
* API contract: `docs/API.md`. User manual: `docs/Payslip_Web_User_Manual_v2.docx`.
