# MELOMIX 2.0 – You Choose the Beat!

QR-based audience song voting for the MELOMIX 2.0 event.

## Planned architecture
- React + Vite audience voting site
- ASP.NET Core 8 Web API
- SignalR live leaderboard
- PostgreSQL cloud database for persistent votes
- Admin dashboard with QR code and voting controls

## Deployment plan
- Frontend: Cloudflare Pages
- API: Render (Docker)
- Database: Neon PostgreSQL

The application source package is being added next. Do not configure deployment until the source files and environment variables are in place.

## Security
- Keep the admin key and database connection string in hosting-provider environment variables.
- Never commit secrets to this repository.
- Browser-based one-vote protection is a deterrent, not strong identity verification.
