// Checks every link inside the built user guide (site/dist) leads to a page, and to the heading it names if it names
// one, so a renamed page or heading fails the build rather than leaving a dead link. Only Node's own modules.
//
//   node tools/web/check-guide-links.mjs site/dist
import { readdir, readFile } from 'node:fs/promises';
import { join, relative, sep } from 'node:path';

const [dist] = process.argv.slice(2);
if (!dist) { console.error('usage: node tools/web/check-guide-links.mjs <site/dist>'); process.exit(2); }

const pages = new Map();
for (const entry of await readdir(dist, { recursive: true, withFileTypes: true })) {
  if (!entry.isFile() || !entry.name.endsWith('.html')) continue;
  const path = join(entry.parentPath ?? entry.path, entry.name);
  let url = '/swarf/' + relative(dist, path).split(sep).join('/');
  if (url.endsWith('index.html')) url = url.slice(0, -'index.html'.length);
  pages.set(url, await readFile(path, 'utf8'));
}

const ids = new Map([...pages].map(([url, text]) => [url, new Set([...text.matchAll(/id="([^"]+)"/g)].map(m => m[1]))]));
const unescape = s => s.replaceAll('&amp;', '&').replaceAll('&#39;', "'").replaceAll('&quot;', '"');
const broken = new Set();
for (const [url, text] of pages) {
  for (const [, raw] of text.matchAll(/href="(\/swarf\/[^"]*)"/g)) {
    const href = unescape(raw);
    const [target, anchor] = href.split('#');
    const page = decodeURIComponent(target);
    if (/\.(css|js|svg|png|webp|xml|ico)$/.test(page) || page.includes('/_astro/') || page.includes('/pagefind/')) continue;
    if (!pages.has(page)) broken.add(`${url} -> ${href}: no such page`);
    else if (anchor && !ids.get(page).has(anchor)) broken.add(`${url} -> ${href}: no such heading`);
  }
}

for (const b of [...broken].sort()) console.error(b);
console.log(`${pages.size} pages, ${broken.size} broken links`);
process.exit(broken.size === 0 ? 0 : 1);
