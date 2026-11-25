# The kept files

`tests/files/<format>/` holds `.swarf` files saved in that file format: each of Swarf's examples; in `operations/` a
graph for every operation as a new node makes it; and in `problems/` graphs that fail or warn as makers' do (a failure
and what waits on it, solids that don't touch, an input whose node was deleted, a selector with no rule yet, a selector
whose shape was deleted, a selection whose elements changed, a made-by step that can't say what its node made); and in
`selectors/` graphs whose selectors take which group from a number node and from a loop's pass, the file's form for an
argument inside a step, and one for each of Swarf's own steps (the edges round a face, a chain, the nearest to a point,
what a node made) and for a step's axis taken from a node. Every selector in them holds what it selected when made, as
the app's do: the writer fills each from a first evaluation, and one that can't be worked out says `"unset"`. Beside
each is `<name>.results.json`, the result of every top-level node when the file was written: its kind and its measures
(counts of solids, faces and edges; volume, area and bounds; a number's value; an error's code and the node that is its
cause; each warning's code).

`FileCompatibilityTests` (in `tests/Kerf.Swarf.App.Tests`) opens every file here with the current build and checks it
gives the same model (docs/format-4.md, D16): the same kinds and counts exactly; volumes, areas and bounds to a part in a
million (bounds to 1e-6 mm at least); errors by their codes and causes, and warnings by their codes, in order. A file in the current
format must also be written exactly as the build writes it, so a change to the file is noticed.

## Writing them again

While format 4 is being made (until it is released), a pull request that changes the file, an operation, an example or
a result writes the current format's files again from the build. Never edit them or merge them by hand:

```sh
SWARF_REWRITE_CORPUS=1 dotnet test tests/Kerf.Swarf.App.Tests -c Release --filter "FullyQualifiedName~FileCompatibilityTests"
```

This deletes `tests/files/4/`, writes every file and its results from the build, and then checks them. Node ids are made
from each file's name and the node's place, not at random, so the diff shows only what the build changed. Look over that
diff before committing it: every changed result should be one the pull request meant.

**A kept file's inputs are fixtures.** The files a kept file holds (an import's STEP, STL, SVG, DXF or 3MF) are made by
the build only when that kept file is first written, its name not yet here. Every rewrite after that keeps them byte for
byte, whatever the build would make now, as Swarf's and Kerf's exporters drift (a STEP's header names Kerf's version, a
3MF's ids and order change) and a changed input would make the file test something else. To change an input on purpose,
add a kept file of a new name, or delete the old one and write the files again, so the change shows in the diff.
`The_rewrite_over_a_copy_of_the_kept_files_changes_no_held_input_or_table_row` holds it.

**So are a kept file's table rows.** A generator copies each row a kept file holds (a screw's, a thread's, an insert's, a
nut's) from Swarf's own tables, but only when that kept file is first written. Every rewrite after that keeps the rows
the kept file holds, by kind and key, whatever Swarf's tables now say, so a new table of figures (the CNC Kitchen
inserts, for one) changes no model a kept file already tests. A row of a key the kept file hasn't is the build's own.
To change a kept file's row on purpose, add a kept file of a new name, or delete the old one and write the files again.
The same test holds it, with every row of Swarf's tables changed.

**A pull request that changes the format raises `GraphFile.Draft`** (in `src/Kerf.Swarf.Core/Files/GraphFile.cs`) by
one, and then writes the kept files again as above, so a file from another development build is refused rather than
misread. `The_kept_files_are_at_this_builds_draft` fails if the kept files' draft and the build's differ. Two open pull requests that both raise it collide on purpose: the second to merge
rebases, takes the next number and writes the files again.

## From 1.0

Once format 4 is released, its folder is never written again: every later Swarf must open every file here and get the
same model. A change to an operation's meaning then raises its version, with a migration that upgrades old nodes as they
are read, and a new format gets a folder of its own beside this one.
