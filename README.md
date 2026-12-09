# OKI Investments (local)

Run API: `dotnet run --project src/Oki.Api` (http://localhost:5241, SQLite file `oki.db` created automatically)
Run web: `cd web; npm run dev` (http://localhost:5173, proxies /api to the API)
Tests: `dotnet test` (API + domain), `cd web; npm test` (Vitest)

Set a real `Jwt:Key` (env `Jwt__Key`) and `Encryption:Key` (env `Encryption__Key`, base64 of 32 random bytes) outside local development; the API refuses to start without an encryption key.

Development plan / roadmap: [docs/PLAN.md](docs/PLAN.md). Agent & contributor guide: [AGENTS.md](AGENTS.md).

## Database
SQLite file: src/Oki.Api/oki.db. Migrations are applied automatically on startup (existing databases created before migrations are baselined).
Add a migration after changing entities: `dotnet tool restore` then `dotnet dotnet-ef migrations add <Name> --project src/Oki.Infrastructure --startup-project src/Oki.Api -o Persistence/Migrations`.
View data with DB Browser for SQLite or the VS Code 'SQLite Viewer' extension (SSMS can't open SQLite).
