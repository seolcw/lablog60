import { defineConfig } from 'astro/config';
import sitemap from '@astrojs/sitemap';

// Once the address is decided, pass it via environment variables (the deploy workflow sets them automatically).
//   SITE_URL  e.g. https://<account>.github.io  or a custom domain
//   BASE_PATH e.g. /<repo name>  (leave empty for a custom domain or an <account>.github.io repo)
const site = process.env.SITE_URL || 'http://localhost:4321';
const base = process.env.BASE_PATH || '/';

export default defineConfig({
  site,
  base,
  trailingSlash: 'always',
  integrations: [sitemap()],
  markdown: {
    shikiConfig: { theme: 'github-dark' },
  },
});
