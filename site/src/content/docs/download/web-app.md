---
title: The web app
description: Swarf in a browser, with nothing to install, by invitation while it's in beta.
sidebar:
  order: 4
---

Swarf also runs in a browser, with nothing to install. It's the same Swarf, compiled to WebAssembly, and it works with the
same `.swarf` files.

## By invitation, for now

The web app is a beta, and open only to people invited to try it. An invitation is a link that asks you to sign in with
a Microsoft or GitHub account. There's no way to ask for one on this site. The public web app, open to everyone, is
planned for 1.0.

## What it needs

A recent Chrome, Edge, Firefox or Safari, with WebGL 2.
[Troubleshooting](/swarf/help/troubleshooting/#the-web-app-wont-start-or-runs-slowly) covers a web app that won't start.

## How it differs from the desktop app

- **It's slower.** It's compiled ahead of time, but still three to five times slower than the desktop app at working
  out shapes. For bigger models, use the desktop app.
- **No chat panel.** Designing with Claude needs the desktop app.
- **No screen reader.** The web app draws everything on a canvas, so a screen reader can reach nothing in it. That
  comes after 1.0 ([what Swarf isn't, yet](/swarf/about/what-swarf-isnt-yet/#a-screen-reader-in-the-browser)). Use
  the desktop app, which gives every control a name ([with a screen reader](/swarf/start/the-window/#with-a-screen-reader)).
- **Some keys belong to the browser.** A few shortcuts, such as **Ctrl+N**, are the browser's own, and Swarf says so
  where it can't have them.
