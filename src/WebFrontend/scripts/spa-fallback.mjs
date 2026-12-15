import { copyFileSync } from 'node:fs'
import { dirname, resolve } from 'node:path'
import { fileURLToPath } from 'node:url'

// Static hosts without a SPA rewrite (for example Render Static Sites when the
// Redirects/Rewrites setting is unavailable) serve 404.html for unknown paths.
// Copying the built index.html there lets client-side routes such as /places
// keep working after a direct visit or a reload.
const root = resolve(dirname(fileURLToPath(import.meta.url)), '..')
const dist = resolve(root, 'dist')
copyFileSync(resolve(dist, 'index.html'), resolve(dist, '404.html'))
console.log('Copied dist/index.html to dist/404.html for SPA route fallback.')
