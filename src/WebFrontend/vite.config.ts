import react from '@vitejs/plugin-react'
import { defineConfig, loadEnv } from 'vite'

// https://vite.dev/config/
export default defineConfig(({ mode }) => {
  const env = loadEnv(mode, process.cwd(), '')
  const apiProxyTarget = env.API_PROXY_TARGET
  const apiTarget = apiProxyTarget || env.VITE_API_BASE_URL
    || 'http://localhost:5044'

  return {
    plugins: [react()],
    server: {
      port: 5173,
      strictPort: true,
      proxy: {
        '/api': {
          target: apiTarget,
          changeOrigin: false,
          secure: apiProxyTarget ? true : false,
          rewrite: (path) => path.replace(/^\/api/, ''),
          configure: (proxy) => {
            proxy.on('proxyRes', (response) => {
              const location = response.headers.location
              if (response.statusCode === 303 && location?.startsWith('/agent/runs/')) {
                response.headers.location = `/api${location}`
              }
            })
          },
        },
      },
    },
  }
})
