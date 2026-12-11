// Site-wide names and links. Once the channel brand (decision 3) is decided, this is the only file to change.
export const site = {
  name: 'Lab Log 60', // 60 = the fixed 60 ticks per second every demo runs at
  tagline: "A student's lab log of game development techniques, explained by building them in Unity. Read the code, then play the demo.",
  author: 'Secu',
  // Public repo URL. Once set, the code viewer shows a "View on GitHub" link. e.g. https://github.com/<account>/<repo>
  repoUrl: 'https://github.com/seolcw/lablog60',
  repoBranch: 'main',
  youtubeUrl: 'https://www.youtube.com/@lab_log60',
  instagramUrl: 'https://www.instagram.com/lab_log60/',
};

/** Builds an internal link prefixed with the base path (/repo-name/). */
export function href(path: string): string {
  const base = import.meta.env.BASE_URL.replace(/\/$/, '');
  return base + (path.startsWith('/') ? path : '/' + path);
}

export const fields = {
  feel: 'Game feel',
  camera: 'Camera',
  collision: 'Collision',
  ai: 'AI & pathfinding',
  rendering: 'Rendering',
  optimization: 'Optimization',
  network: 'Networking',
  procedural: 'Procedural generation',
} as const;

export type FieldId = keyof typeof fields;

export const levelNames: Record<number, string> = {
  1: 'No background needed',
  2: 'One concept to learn first',
  3: 'Conference-talk depth',
};
