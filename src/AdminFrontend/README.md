# AdminFrontend

Separate React + TypeScript promotion moderation application. Run `npm install`,
then `npm run dev`. Development URL: http://localhost:5174. The Vite proxy sends
`/api` requests to http://localhost:5044. Build with `npm run build`.

Use an existing account with the server-provisioned `administrator` Identity role.
There is no public administrator registration. Configure `Auth:FrontendOrigin`
to the admin application's origin when serving this application; existing backend
Origin checks remain enforced. For production, serve the compiled application and
`/api` reverse proxy over HTTPS on the same origin. Do not put secrets in frontend
environment variables. Queue currently shows up to 50 items per status; backend
cursor pagination is not yet implemented.
