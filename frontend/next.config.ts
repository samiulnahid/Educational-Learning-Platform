import type { NextConfig } from "next";
import createNextIntlPlugin from "next-intl/plugin";

// Interface localization (Bangla/English): request configuration in src/i18n/request.ts.
const withNextIntl = createNextIntlPlugin("./src/i18n/request.ts");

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

export default withNextIntl(nextConfig);
