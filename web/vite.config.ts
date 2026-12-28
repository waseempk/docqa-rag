import react from '@vitejs/plugin-react'
import { defineConfig } from 'vite'

export default defineConfig({
  plugins: [react()],
  server: {
    port: 5173,
    strictPort: true,
    // The browser sees one origin, so the sign-in cookie works and no CORS setup is needed.
    proxy: { '/api': 'http://localhost:5046' },
  },
})
