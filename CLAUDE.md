# Swarf: instructions for Claude sessions

Swarf is an open-source C#/.NET 10 Avalonia CAD application for makers, over Kerf (`Kerf.Modeling` on nuget.org; Kerf's
source is the sibling folder `../kerf`). Owner: Jon Davies. GitHub: `renegadedynamics/swarf`.

**Read first:** [docs/vision.md](docs/vision.md) (what Swarf is for), [docs/conventions.md](docs/conventions.md) (the
numbered choices C1 to C20, each settled, proposed or open) and [docs/roadmap.md](docs/roadmap.md) (the order of work).
Spike write-ups go in `docs/spikes/`.

## Rules

- **Never depend on Bento** (the owner's closed-source spreadsheet, `../bento`). Reading Bento's code for ideas is fine,
  for example how it shows Kerf models (`../bento/Extensions/Bento.Cad`). Copying its code isn't.
- **Don't change Kerf from here.** If Swarf needs something Kerf lacks, write a short request (what, why, a small
  example) and give it to the owner.
- **Build on settled conventions only.** Ask before relying heavily on a *proposed* one, and don't build on an *open*
  one. When work settles or changes a convention, update conventions.md in the same change.
- **Wrong must be loud.** A result that might be wrong is an error or a warning, never quietly shown as right. This is
  the owner's standing rule for Kerf, and it applies here too.
- **Commits:** work on a branch, never directly on `main` or a release branch, and commit in sensible pieces. When a
  task is done, push the branch and open a pull request on GitHub without asking first (owner, 17 November 2026).
  Spikes go on `spike/…` branches and aren't merged; their write-ups are.
- **Release branches** (owner, 17 November 2026): `main` is the next version (0.2.0 now); `release/0.1` is 0.1.x,
  fixes only. Each version's tags (`v0.1.0-rc.3`, `v0.1.0`, `v0.1.1`) are made on its release branch.
  - A fix for a release branches from the release branch (`fix/…`), and its pull request targets that branch. Once it's
    merged, merge the release branch into `main` with a pull request of its own, so `main` has every fix. Never
    cherry-pick from `main` into a release.
  - Everything else branches from `main` and targets it.
  - A tag without a hyphen is a release: it deploys the web app to production and publishes the guide. A tag with a
    hyphen deploys the web app to the `prerelease` preview and publishes no guide.
- **Tests:** xUnit, and Avalonia headless for UI. Don't open real windows on the owner's machine unless they ask; take
  screenshots headlessly.
- **Style:** British English in documents and messages. Comments explain why, in plain English. Warnings are errors.
