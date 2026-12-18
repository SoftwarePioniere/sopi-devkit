import { defineConfig } from "vite";
import react from "@vitejs/plugin-react";
import tailwindcss from "@tailwindcss/vite";

// Die SPA wird in src/DevKit.Host/wwwroot gebaut und vom Host ausgeliefert (:4620).
// `npm run dev` läuft auf :4621 und proxyt /api auf den Host — ein Ursprung, keine CORS-Fragen.
export default defineConfig({
  plugins: [react(), tailwindcss()],
  server: {
    port: 4621,
    strictPort: true,
    proxy: {
      "/api": {
        target: "http://localhost:4620",
        changeOrigin: false,
      },
    },
  },
  build: {
    outDir: "../src/DevKit.Host/wwwroot",
    emptyOutDir: true,
    chunkSizeWarningLimit: 3000,
  },
});
