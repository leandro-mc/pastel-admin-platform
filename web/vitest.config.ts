import react from "@vitejs/plugin-react";
import { fileURLToPath } from "node:url";
import { defineConfig } from "vitest/config";

export default defineConfig({
  plugins: [react()],
  resolve: { alias: { "@": fileURLToPath(new URL("./src", import.meta.url)) } },
  test: {
    environment: "jsdom",
    include: ["tests/components/**/*.test.{ts,tsx}"],
    setupFiles: ["./tests/setup.ts"],
    // Las pruebas de accesibilidad (axe) tardan 6 s en el runner de CI con toda la suite en paralelo; el valor por defecto (5 s) las vencía.
    testTimeout: 20_000,
    clearMocks: true,
    restoreMocks: true,
  },
});
