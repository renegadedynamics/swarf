// The user guide (docs/user-guide.md): Astro Starlight, built to plain files. Published on GitHub Pages under /swarf,
// and shipped inside the desktop app, which serves it from a local web server under the same path (search and links
// need http, not file://).
import { defineConfig } from 'astro/config';
import starlight from '@astrojs/starlight';
// Written by tools/Kerf.Swarf.Docs with the reference pages (npm run reference).
import reference from './src/reference-sidebar.json' with { type: 'json' };

export default defineConfig({
  site: 'https://renegadedynamics.github.io',
  base: '/swarf',
  trailingSlash: 'always',
  // Pages that moved. The destination needs the base; the source doesn't (Astro adds it).
  redirects: {
    // Objects became groups (owner, 17 November 2026).
    '/concepts/names-and-objects/': '/swarf/concepts/names-and-groups/',
    // Sheets became graphs, and rows nodes (owner, 17 November 2026).
    '/concepts/the-sheet/': '/swarf/concepts/the-graph/',
    '/concepts/programs-in-the-sheet/': '/swarf/concepts/programs-in-the-graph/',
  },
  integrations: [
    starlight({
      title: 'Swarf',
      description: 'The guide to Swarf, a CAD application for makers.',
      logo: { src: './src/assets/logo.svg', alt: 'Swarf' },
      favicon: '/favicon.svg',
      social: [{ icon: 'github', label: 'GitHub', href: 'https://github.com/renegadedynamics/swarf' }],
      editLink: { baseUrl: 'https://github.com/renegadedynamics/swarf/edit/main/site/' },
      customCss: ['./src/styles/swarf.css'],
      sidebar: [
        { label: 'Getting started', items: [{ autogenerate: { directory: 'start' } }] },
        { label: 'Tutorials', items: [{ autogenerate: { directory: 'tutorials' } }] },
        { label: 'How-to guides', items: [{ autogenerate: { directory: 'how-to' } }] },
        { label: 'Concepts', items: [{ autogenerate: { directory: 'concepts' } }] },
        { label: 'Swarf with Claude', items: [{ autogenerate: { directory: 'claude' } }] },
        { label: 'Reference', items: reference },
        { label: 'Help', items: [{ autogenerate: { directory: 'help' } }] },
      ],
    }),
  ],
});
