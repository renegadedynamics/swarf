# Swarf: instructions for Claude sessions

Swarf is an open-source C#/.NET 10 Avalonia CAD application for makers, over Kerf (`Kerf.Modeling` on nuget.org; Kerf's
source is the sibling folder `../kerf`). Owner: Jon Davies. GitHub: `renegadedynamics/swarf`.

**Read first:** [docs/vision.md](docs/vision.md) (what Swarf is for), [docs/conventions.md](docs/conventions.md) (the
numbered choices C1 to C22, each settled, proposed or open) and [docs/roadmap.md](docs/roadmap.md) (the order of work:
"Closing the gap, to 1.0" is the current plan, and [docs/format-4.md](docs/format-4.md) the breaking changes it starts
with). Spike write-ups go in `docs/spikes/`.

## Rules

- **Never depend on Bento** (the owner's closed-source spreadsheet, `../bento`). Reading Bento's code for ideas is fine,
  for example how it shows Kerf models (`../bento/Extensions/Bento.Cad`). Copying its code isn't.
- **Kerf changes go through a pull request to Kerf** (owner, 19 November 2026; before that, by written request only).
  Kerf's GitHub is `renegadedynamics/kerf`; clone it to `../kerf` if it isn't there. Where Swarf needs something Kerf
  lacks, make the change on a branch in Kerf, by Kerf's own rules (`kernel/docs/agents/common-rules-19.md` and
  `kernel/docs/design-rules.md`), and open a pull request there saying what Swarf needs and why, with a small example.
  The session directing the work reviews and merges them, by the rule under **Merging** below (owner, 19 November
  2026); Kerf's tags and releases stay the owner's. Swarf's `main` builds only against a Kerf that is on nuget.org, so
  a Swarf change that needs a new Kerf waits for its release. A fault found in Kerf and not fixed is written up in
  [docs/kerf-requests.md](docs/kerf-requests.md), as before.
- **Build on settled conventions only.** Ask before relying heavily on a *proposed* one, and don't build on an *open*
  one. When work settles or changes a convention, update conventions.md in the same change. Until 1.0 any convention
  may be changed, a settled one included, so long as the change is recorded there and reported to the owner (owner,
  19 November 2026): say so in the pull request, under a heading "Conventions changed".
- **Breaking changes are allowed until 1.0** (owner, 19 November 2026): to the `.swarf` file, the assistant tools, the
  command line and the C# export. Old files need not load and no migration is written. Each break goes in the
  changelog, and the examples, `tests/files` and the guide change in the same pull request.
- **Wrong must be loud.** A result that might be wrong is an error or a warning, never quietly shown as right. This is
  the owner's standing rule for Kerf, and it applies here too.
- **Commits:** work on a branch, never directly on `main` or a release branch, and commit in sensible pieces. When a
  task is done, push the branch and open a pull request on GitHub without asking first (owner, 17 November 2026).
  Spikes go on `spike/…` branches and aren't merged; their write-ups are. Stage the files you changed by
  name: never `git add -A` or `git add .`, which sweep in whatever else is lying in the folder (on 19 November 2026
  one swept another session's research notes into `main`, and history had to be rewritten to take them out). Base
  every pull request on `main` (or the release branch it fixes), never on another open branch.
- **Merging** (owner, 19 November 2026): while the work in the roadmap's "Closing the gap" is under way, the session
  directing it reviews and merges the pull requests of the agents it has set to work, in Swarf and in Kerf, so the
  owner isn't waited on.
  An agent never merges its own. Nothing merges with a conflict or a failed check. The one exception is a check that
  timed out because no runner was free (most often macOS), and only when the same change passed on the other
  platforms and touches nothing particular to that one. Tags and releases stay the owner's.
- **Versions follow Kerf's** (owner, 12 December 2026): Swarf's major and minor are Kerf's, so Swarf 0.12 is built on
  Kerf 0.12; the patch is Swarf's own, so a fix ships without waiting for Kerf. 0.1.0, 0.2.0 and 0.11.0 are never
  released; the first release is 0.12.0 (owner, 21 December 2026), and `release/0.1` is retired.
- **Release branches** (owner, 17 November 2026): `main` is the next version (0.12.0 now; `integration/offline` while
  GitHub is away); `release/0.12` will be 0.12.x, fixes only. Each version's tags (`v0.12.0-rc.1`, `v0.12.0`,
  `v0.12.1`) are made on its release branch.
  - A fix for a release branches from the release branch (`fix/…`), and its pull request targets that branch. Once it's
    merged, merge the release branch into `main` with a pull request of its own, so `main` has every fix. Never
    cherry-pick from `main` into a release.
  - Everything else branches from `main` and targets it.
  - A tag without a hyphen is a release: it deploys the web app to production and publishes the guide. A tag with a
    hyphen deploys the web app to the `prerelease` preview and publishes no guide.
- **Tests:** xUnit, and Avalonia headless for UI. Don't open real windows on the owner's machine unless they ask; take
  screenshots headlessly.
- **Style:** British English in documents and messages. Comments explain why, in plain English. Warnings are errors.
