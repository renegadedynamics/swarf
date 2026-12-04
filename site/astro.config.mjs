// The user guide (docs/user-guide.md) and the website around it: Astro Starlight, built to plain files. Published on
// GitHub Pages under /swarf, and shipped inside the desktop app, which serves it from a local web server under the same
// path (search and links need http, not file://).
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
    // One word per idea (docs/format-4.md, D14): the reference pages named for the old ids.
    '/reference/operations/structure/value-object/': '/swarf/reference/operations/structure/value-group/',
    '/reference/operations/sketches/sketch-constrained/': '/swarf/reference/operations/sketches/sketch-drawn/',
    '/reference/operations/booleans/op-union/': '/swarf/reference/operations/booleans/op-join/',
    '/reference/operations/sketch-dimensions/dimension-sweep/': '/swarf/reference/operations/sketch-dimensions/dimension-arc-angle/',
    '/reference/operations/outlines/outline-helix/': '/swarf/reference/operations/curves/curve-helix/',
    '/reference/operations/outlines/sketch-regions/': '/swarf/reference/operations/curves/sketch-regions/',
    '/reference/operations/flow/flow-for/': '/swarf/reference/operations/flow/flow-repeat/',
  },
  integrations: [
    starlight({
      title: 'Swarf',
      description: 'Swarf, an open-source CAD application for makers, and its guide.',
      logo: { src: './src/assets/logo.svg', alt: 'Swarf' },
      favicon: '/favicon.svg',
      social: [{ icon: 'github', label: 'GitHub', href: 'https://github.com/renegadedynamics/swarf' }],
      editLink: { baseUrl: 'https://github.com/renegadedynamics/swarf/edit/main/site/' },
      customCss: ['./src/styles/swarf.css'],
      sidebar: [
        // The website's own pages (the roadmap's "The website"): downloads, the examples and what Swarf isn't (yet). The
        // landing page is the site's index.
        { label: 'Download', items: [{ autogenerate: { directory: 'download' } }] },
        { label: 'About Swarf', items: [{ autogenerate: { directory: 'about' } }] },
        { label: 'Getting started', items: [{ autogenerate: { directory: 'start' } }] },
        { label: 'Tutorials', items: [{ autogenerate: { directory: 'tutorials' } }] },
        { label: 'How-to guides', items: [{ autogenerate: { directory: 'how-to' } }] },
        { label: 'Concepts', items: [{ autogenerate: { directory: 'concepts' } }] },
        // What is the same and what differs for a maker used to another program, in ideas and in keys (the glossary in docs/conventions.md).
        { label: 'Coming from…', items: [{ autogenerate: { directory: 'coming-from' } }] },
        { label: 'Swarf with Claude', items: [{ autogenerate: { directory: 'claude' } }] },
        { label: 'Reference', items: reference },
        { label: 'Help', items: [{ autogenerate: { directory: 'help' } }] },
      ],
    }),
  ],
});
