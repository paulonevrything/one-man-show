import { defineConfig } from "vite";
export default defineConfig({
  server: {
    host: "127.0.0.1",
    proxy: Object.fromEntries(
      ["/api", "/ws"].map((path) => [
        path,
        {
          target: "http://127.0.0.1:5080",
          ws: true,
          changeOrigin: true,
          configure(proxy) {
            proxy.on("proxyReq", (req) =>
              req.setHeader("origin", "http://127.0.0.1:5080"),
            );
            proxy.on("proxyReqWs", (req) =>
              req.setHeader("origin", "http://127.0.0.1:5080"),
            );
          },
        },
      ]),
    ),
  },
});
