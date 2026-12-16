import { defineCollection } from 'astro:content';
import { glob } from 'astro/loaders';
import { z } from 'astro/zod';

const posts = defineCollection({
  loader: glob({ pattern: '**/*.md', base: './src/content/posts' }),
  schema: z.object({
    title: z.string(),
    hook: z.string(), // one-liner shown in lists and at the top of the post
    date: z.coerce.date(),
    episode: z.number().int(),
    field: z.enum(['feel', 'camera', 'collision', 'ai', 'rendering', 'optimization', 'network', 'procedural']),
    level: z.number().int().min(1).max(3),
    tags: z.array(z.string()).default([]),
    draft: z.boolean().default(false), // true puts a "draft" banner on the post (it is still listed)
    youtubeId: z.string().optional(), // Shorts video ID. Filled in after upload.
    demo: z
      .object({
        scenario: z.string(),
        variants: z.array(z.object({ id: z.string(), label: z.string() })),
        initial: z.string(),
        poster: z.string(), // path relative to public/
        manualHint: z.string().optional(),
        overlayLabel: z.string().default('Hitboxes'), // name of the button that shows and hides the overlay
      })
      .optional(),
    numbers: z.array(z.object({ label: z.string(), value: z.string() })).default([]), // tuning values
    code: z
      .array(
        z.object({
          path: z.string(), // path relative to the repo root
          from: z.number().int().optional(), // first and last line when showing only part of the file
          to: z.number().int().optional(),
          notes: z.array(z.object({ lines: z.tuple([z.number().int(), z.number().int()]), text: z.string() })).default([]),
        }),
      )
      .default([]),
    interview: z.array(z.object({ q: z.string(), a: z.string() })).default([]),
    sources: z
      .array(z.object({ title: z.string(), by: z.string(), year: z.number().int().optional(), url: z.string().url().optional(), note: z.string().optional() }))
      .default([]),
  }),
});

export const collections = { posts };
