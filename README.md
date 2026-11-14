# Swarf

A CAD application for makers, built on [Kerf](https://github.com/renegadedynamics/kerf), the pure managed C# CAD
kernel. It runs on the desktop, with the aim of running in the browser through WebAssembly too.

A Swarf model is a **sheet**: a list of rows, each holding an optional name, an operation and its result. A row works
on the row above unless it names another, so a model reads top to bottom like a recipe and branches only where you ask
it to. Because Kerf's values never change, every row's result is kept: you can look at the model as it was at any row,
and editing a row recalculates only what depends on it. A sheet can be exported as readable C# using Kerf.Modeling.

**Status:** planning. Nothing is built yet. Start with [docs/vision.md](docs/vision.md), then
[docs/conventions.md](docs/conventions.md) and [docs/roadmap.md](docs/roadmap.md).
