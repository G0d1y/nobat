import tailwindcss from '@tailwindcss/vite'
import react from '@vitejs/plugin-react'
import { defineConfig } from 'vite'

const server = 'http://localhost:5056'

// The build goes into the server, so one program serves both the pages and the API.
export default defineConfig({
  plugins: [react(), tailwindcss()],
  build: { outDir: '../src/Nobat/wwwroot', emptyOutDir: true },
  server: { proxy: { '/api': server, '/hub': { target: server, ws: true } } },
})
