import { defineConfig } from 'vite';

// GitHub Pages project sites are served from /<repo-name>/.
export default defineConfig({
  base: process.env.VITE_BASE_PATH ?? '/flight-price-tracker/',
  server: { port: 5173 },
});
