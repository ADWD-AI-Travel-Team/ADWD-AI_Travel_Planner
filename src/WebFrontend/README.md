# React + TypeScript + Vite

## Local API proxy with HTTPS

When Core redirects HTTP to HTTPS, point the Vite proxy at Core's HTTPS endpoint
and trust the exported public development certificate. In Git Bash, after
starting Core with its `https` launch profile:

```bash
export NODE_EXTRA_CA_CERTS="$(cygpath -w "$TEMP")\graph1-core-localhost.pem"
dotnet dev-certs https --export-path "$NODE_EXTRA_CA_CERTS" --format PEM
export API_PROXY_TARGET='https://localhost:7204'
npm run dev
```

`API_PROXY_TARGET` changes only the server-side proxy target; browser requests
still use `/api`. The proxy verifies HTTPS certificates when this setting is
used. Keep these environment variables in the terminal running Vite.

This template provides a minimal setup to get React working in Vite with HMR and some Oxlint rules.

Currently, two official plugins are available:

- [@vitejs/plugin-react](https://github.com/vitejs/vite-plugin-react/blob/main/packages/plugin-react) uses [Oxc](https://oxc.rs)
- [@vitejs/plugin-react-swc](https://github.com/vitejs/vite-plugin-react/blob/main/packages/plugin-react-swc) uses [SWC](https://swc.rs/)

## React Compiler

The React Compiler is not enabled on this template because of its impact on dev & build performances. To add it, see [this documentation](https://react.dev/learn/react-compiler/installation).

## Expanding the Oxlint configuration

If you are developing a production application, we recommend enabling type-aware lint rules by installing `oxlint-tsgolint` and editing `.oxlintrc.json`:

```json
{
  "$schema": "./node_modules/oxlint/configuration_schema.json",
  "plugins": ["react", "typescript", "oxc"],
  "options": {
    "typeAware": true
  },
  "rules": {
    "react/rules-of-hooks": "error",
    "react/only-export-components": ["warn", { "allowConstantExport": true }]
  }
}
```

See the [Oxlint rules documentation](https://oxc.rs/docs/guide/usage/linter/rules) for the full list of rules and categories.
