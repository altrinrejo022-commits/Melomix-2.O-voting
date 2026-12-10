# MELOMIX 2.0 – You Choose the Beat!

## Free-tier deployment layout
- GitHub: source repository
- Cloudflare Pages: React/Vite audience frontend (`frontend` folder)
- Render: ASP.NET Core 8 API using the included Dockerfile (`backend` folder)
- Neon: persistent PostgreSQL database

This deployment-ready variant can use SQLite locally and PostgreSQL in the cloud.

## Local development
Backend:
```bash
cd backend
dotnet restore
dotnet run
```
Frontend:
```bash
cd frontend
npm install
npm run dev
```
Set `VITE_API_URL=http://localhost:5080` in `frontend/.env` if your local API uses port 5080.

## Deploy the database (Neon)
1. Create a free Neon project.
2. Create a database (for example `melomix`).
3. Copy the connection details and use the Npgsql format:
   `Host=YOUR_HOST;Database=YOUR_DATABASE;Username=YOUR_USER;Password=YOUR_PASSWORD;SSL Mode=Require;Trust Server Certificate=true`
4. Keep the connection string private. Do not commit it to GitHub.

## Deploy API to Render
1. Create a Render Web Service connected to this GitHub repository.
2. Select Docker as the runtime.
3. Set the Dockerfile path to `backend/Dockerfile`.
4. Set these environment variables:
   - `DatabaseProvider` = `Postgres`
   - `ConnectionStrings__Default` = the Neon Npgsql connection string
   - `AdminKey` = a long random secret (do not use the sample key)
   - `AllowedOrigins` = the exact Cloudflare Pages URL, e.g. `https://your-project.pages.dev`
5. Choose the Free instance for testing.
6. Deploy and test `https://YOUR-API.onrender.com/`.

Render free web services sleep after 15 minutes without inbound traffic and have ephemeral local filesystems. The database is external, so votes persist through API restarts; the first request after sleep may be delayed.

## Deploy frontend to Cloudflare Pages
1. Create a Pages project and connect the GitHub repository.
2. Framework preset: Vite.
3. Root directory: `frontend`
4. Build command: `npm run build`
5. Build output directory: `dist`
6. Add build environment variable:
   - `VITE_API_URL` = `https://YOUR-API.onrender.com`
7. Deploy.
8. Copy the generated `https://YOUR-PROJECT.pages.dev` URL and add it to Render's `AllowedOrigins` environment variable, then redeploy the API.

## Event-day checklist
- Test on both venue Wi-Fi and mobile data.
- Open the admin dashboard at `/admin`.
- Keep the admin dashboard open and test the API before the audience arrives.
- Start voting only when the MC announces it.
- Close voting before the DJ set.
- Export/save the winning song list manually as a backup.
- Keep a backup playlist ready.

## Security and limitations
- Replace the sample admin key before deployment.
- Do not put database credentials or admin keys in frontend variables.
- The browser ID is only a basic duplicate-vote deterrent; clearing browser storage or changing devices can bypass it. For stronger controls, add ticket codes or OTP.
- Free tiers have quotas, cold starts, and no production uptime guarantee. Confirm current provider limits before the event.
- The app currently uses `EnsureCreated` for first-run schema creation. For a larger production system, replace this with EF Core migrations and backups.
