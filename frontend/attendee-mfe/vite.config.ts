import { defineConfig } from "vite";
import react from "@vitejs/plugin-react";
import federation from "@originjs/vite-plugin-federation";

export default defineConfig({
  base: "/mfe/attendee/",
  plugins: [
    react(),
    federation({
      name: "attendeeApp",
      filename: "remoteEntry.js",
      exposes: {
        "./AttendeeApp": "./src/AttendeeApp.tsx",
      },
      shared: ["react", "react-dom"],
    }),
  ],
  server: {
    port: 3001,
  },
  build: {
    modulePreload: false,
    target: "esnext",
    minify: false,
    cssCodeSplit: false,
  },
});
