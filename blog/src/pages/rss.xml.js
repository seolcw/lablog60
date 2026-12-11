import rss from '@astrojs/rss';
import { getCollection } from 'astro:content';
import { site, href } from '../site';

export async function GET(context) {
  const posts = (await getCollection('posts')).sort((a, b) => b.data.date.valueOf() - a.data.date.valueOf());
  return rss({
    title: site.name,
    description: site.tagline,
    site: context.site,
    items: posts.map((post) => ({
      title: post.data.title,
      description: post.data.hook,
      pubDate: post.data.date,
      link: href(`/posts/${post.id}/`),
    })),
  });
}
