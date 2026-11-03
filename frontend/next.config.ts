import type { NextConfig } from "next";

const nextConfig: NextConfig = {
  // Defaults from create-next-app 16.4: Cache Components and partial link prefetching.
  cacheComponents: true,
  partialPrefetching: true,
  poweredByHeader: false,
  turbopack: {
    rules: {
      "*.css": {
        loaders: ["@tailwindcss/turbopack"],
        as: "*.css",
      },
    },
  },
};

export default nextConfig;
