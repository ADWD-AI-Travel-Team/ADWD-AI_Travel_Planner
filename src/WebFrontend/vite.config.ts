import react from '@vitejs/plugin-react'
import { defineConfig } from 'vite'

// https://vite.dev/config/
export default defineConfig({
  plugins: [react()],
  server: {
    proxy: {
      '/places': {
        target: 'https://localhost:7204',
        changeOrigin: true,
        secure: false,
        bypass: (request) => request.headers.accept?.includes('text/html')
          ? '/index.html'
          : undefined,
      },
    },
  },
})
