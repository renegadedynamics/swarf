# The web app's site

What Azure Static Web Apps serves beside the browser head's build (docs/web-app.md): `staticwebapp.config.json`, its
headers and caching. The deployment workflow (`.github/workflows/web.yml`) copies these files into the published
`wwwroot` before deploying.

- **COOP and COEP** make the page cross-origin isolated, which the multithreaded build needs to start (C4, spike A).
- **Caching:** the `_framework` files have fingerprinted names, so they're kept for a year; `index.html` is always
  checked, so a new deployment is picked up on the next visit.

Sign-in for the invite-only beta, the licence and privacy pages and the single-threaded fallback come in the plan's
step 2, before the first tagged release.
