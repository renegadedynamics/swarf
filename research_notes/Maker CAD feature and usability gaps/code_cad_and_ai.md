# Code-CAD, node-based and AI-assisted CAD for makers (state at November 2026)

Research date: 19 November 2026. Conventions used below:

- "Fetched" means the page was opened in this session. "Search summary" means the claim comes from a search-result
  digest and the page itself was not opened; treat those as leads to verify.
- Forum and Hacker News (HN) quotes were extracted from the pages by an automated reader. They are presented as
  verbatim, but spot-check any quote before publishing it. HN pages show only relative dates ("7 months ago"), so
  approximate months are derived from that and marked "approx.".
- "Vendor" marks a source with a commercial interest (ModelRift sells an OpenSCAD AI tool; Zoo's blog is Zoo's).

## 1. OpenSCAD: why makers love it, why they leave, release state, the Customizer

### Takeaway
OpenSCAD is still the default code-CAD for makers because it is small, text-based, diffable and has a Customizer that
the model-sharing sites adopted, but the same complaints recur every year: no real fillets or chamfers, no edges or
faces to refer to, mesh-only output with no clean STEP, and a five-year gap in stable releases. As of 19 November 2026
the last stable release is still 2021.01; a release candidate, 2026.11-RC0, was published on 7 November 2026.

### Cited Findings
**Release state**
- GitHub releases lists "OpenSCAD 2026.11-RC0" as a pre-release dated 07 Nov (year inferred from the version name),
  with "51 commits to master since this release"; "OpenSCAD 2021.01" is still the entry marked "Latest". The RC page
  has no changelog and no statement about final release timing (fetched) —
  [GitHub releases](https://github.com/openscad/openscad/releases),
  [RC0 tag](https://github.com/openscad/openscad/releases/tag/openscad-2026.11-RC0)
- The official downloads page has a "Release Candidates" section ("builds that contain all features that will be
  included in the next release") and tells nightly users to enable the Manifold engine in Preferences for a
  performance boost (fetched) — [openscad.org downloads](https://openscad.org/downloads.html)
- Manifold was made the default backend in development snapshots in August 2025, per a maintainer's mailing-list
  announcement; a GitHub meta-issue tracked promoting it out of experimental (search summary; the exact list thread
  was not opened) — [openscad issue 4825](https://github.com/openscad/openscad/issues/4825),
  [mailing list](https://lists.openscad.org/empathy/thread/TMJEJCZINIJNYJX2YF7IDNBAPQY66KIF)
- In January 2026 a mailing-list user noted the website still listed 2021.01 as the latest stable, and another post
  said the developers wanted to ship a release to get Manifold "and Python integration and a bunch of other good
  stuff" out (search summary) —
  [mailing list](https://lists.openscad.org/empathy/thread/KB6GS2JJ7H6A3FGAB7UWRFJLOOERD663)
- User advice in October 2026 was still to ignore the stable build. jacquesm: "The one you want is the experimental
  build, it is way faster to the point that 'preview mode' should be disabled." jeffbarr: "use the latest nightly
  build for best results." (HN, 6 Oct 2026, via a summary mirror showing 8 of 140 comments) —
  [HN 49984349](https://news.ycombinator.com/item?id=49984349), [mirror](https://zeli.app/story/49984349)
- A 2025 r/openscad thread was titled "Small rant: why is Manifold not the default backend" (title only; page not
  opened) — [r/openscad mirror](https://lr.eu.psf.lt/r/openscad/comments/1k4h7gc/small_rant_why_is_manifold_not_the_default_backend)
- Speed with Manifold in a mid-2026 snapshot (2026.06.12): recompute of 12 to 43 ms on three test parts, against
  1.56 to 1.95 s for CadQuery 2.8.0 on the same parts (vendor benchmark, 12 Sep 2026) —
  [ModelRift](https://modelrift.com/blog/cadquery-vs-openscad/)

**What users praise (opinion)**
- nayuki: "The program is small and easy to download, not some multi-gigabyte sprawling software package." and "The
  textual nature of 3D models means that I can use Git version control, diff between versions" (HN, 6 Oct 2026) —
  [HN 49984349](https://news.ycombinator.com/item?id=49984349)
- jacquesm: "it looks as if you are programming but really you are describing geometry and objects" (HN, 6 Oct 2026)
  — [HN 49984349](https://news.ycombinator.com/item?id=49984349)

**Why they leave (opinion)**
- erjiang: "A lot of common operations, such as arbitrary fillets on various edges, are simply hard to express or
  do." nayuki: "Performing fillets and chamfers on corners is quite tedious" and "I get things done, but it isn't
  easy, and it's hard to recommend it to other people." socializer: "it's just a very inconvenient way to iterate on
  shapes by editing code." (HN, 6 Oct 2026) — [HN 49984349](https://news.ycombinator.com/item?id=49984349)
- wren6991 on language quirks: "In OpenSCAD, the last assignment wins and it prints "2"." and, by contrast, "Want to
  fillet a box in CadQuery? .edges().fillet()" (HN, 6 Oct 2026) —
  [HN 49984349](https://news.ycombinator.com/item?id=49984349)
- gcr: "OpenSCAD is all triangles and vertices. Fillets are difficult to do." (HN, approx. April 2026) —
  [HN 47772725](https://news.ycombinator.com/item?id=47772725)
- carpenecopinum: "they use a mesh kernel and will thus never be able to provide fillets and chamfers painlessly
  (for the user)." alanbernstein: "It has been one of the main complaints about openscad for some time" (HN, approx.
  March/April 2026) — [HN 47475417](https://news.ycombinator.com/item?id=47475417)
- No STEP: rao-v: "I couldn't STEP export work from OpenSCAD to something like Fusion." Cargo4286: "SCAD is incapable
  of outputting clean STEP files." (HN, approx. April 2026) —
  [HN 47567242](https://news.ycombinator.com/item?id=47567242)
- A mailing-list poster who moved to FreeCAD called fillets and chamfers "the #1 reason I use anything other than
  OpenSCAD"; another described workarounds with "difference, minkowski and other trickery" (search summary) —
  [mailing list](https://lists.openscad.org/empathy/thread/HR4GO2LQCVOFMKNARJKJCFRX5YX2RLE5)

**Debugging (documented)**
- Modifier characters: `%` "Ignore this subtree for the normal rendering process and draw it in transparent gray";
  `#` "Use this subtree as usual in the rendering process but also draw it unmodified in transparent pink"; `!`
  "Ignore the rest of the design and use this subtree as design root"; `*` "Simply ignore this entire subtree"
  (fetched) — [OpenSCAD manual](https://en.wikibooks.org/wiki/OpenSCAD_User_Manual/Modifier_Characters)
- OpenSCAD can report success on broken output: in the vendor benchmark the Manifold backend reported
  `Status: NoError` for an STL with 4 non-manifold edges and 60 zero-area triangles, and across about 45 invocations
  produced no errors or warnings while a subtraction had deleted four mounting posts —
  [ModelRift](https://modelrift.com/blog/cadquery-vs-openscad/)
- dofm (HN, Sept 2026) put it as OpenSCAD having no concept of failure (paraphrase from a summary mirror) —
  [mirror of HN 49676577](https://zeli.app/story/49676577)

**The Customizer (documented, via a vendor history article, fetched)**
- Thingiverse Customizer launched in early 2013 and invented "magic comments" because OpenSCAD had no UI metadata.
  The desktop Customizer began as a 2016 Google Summer of Code project and shipped officially in OpenSCAD 2019.05,
  which also added JSON presets (usable from the command line with `-p`/`-P`) and a `/* [Hidden] */` section —
  [ModelRift customizer history](https://modelrift.com/blog/openscad-customizer-history)
- Widgets are inferred from the variable's type plus a trailing comment: plain number gives a spin box;
  `// [10:100]` a slider; `// [0:5:100]` a slider with a step; a list gives a dropdown, with labelled entries such as
  `M3:M3 (2.5mm)`; a boolean a checkbox; a vector of up to four numbers a row of spin boxes. Tabs are block comments
  such as `/* [Dimensions] */`; `[Global]` shows on every tab —
  [ModelRift customizer history](https://modelrift.com/blog/openscad-customizer-history)
- The syntax cannot express conditional visibility (show a parameter only when another has a given value); the
  article calls this the most common feature request, tracked as OpenSCAD issue 6592, and says users therefore see
  irrelevant sliders — [ModelRift customizer history](https://modelrift.com/blog/openscad-customizer-history)
- The article's judgement: "OpenSCAD went with the least formal option, which made the customizer easy to use" for
  the existing community but harder to extend —
  [ModelRift customizer history](https://modelrift.com/blog/openscad-customizer-history)

### Inferences
- OpenSCAD's lasting strengths are properties of the format (one small text file, parameters at the top, a free
  form generated from them), not of its geometry. A new tool can copy those without copying CSG-only modelling.
- The five-year release gap pushed every serious user onto nightlies, which fragmented behaviour between desktop,
  Thingiverse and MakerWorld (see section 5). Predictable releases are themselves a feature for shared models.
- "No concept of failure" is the clearest anti-pattern here for a tool whose rule is that wrong must be loud: the
  kernel returned a clean status for corrupt output.

### Gaps
- No changelog for 2026.11-RC0 was found, so whether Manifold is the default in the RC, and whether Python support
  or 3MF colour export are included, is unconfirmed. One May 2026 mailing-list reply reportedly said "the latest
  stable release" has Manifold available, which conflicts with the releases page; unresolved.
- BOSL2 specifics (its rounding, attachments and anchors as the de facto answer to missing fillets) were not
  researched beyond its being bundled by MakerWorld.
- r/openscad threads could not be fetched (mirror TLS errors); Reddit sentiment here rests on search summaries.

## 2. build123d and CadQuery: modes, selectors, viewers, complaints and praise

### Takeaway
Users choose build123d and CadQuery for real B-rep geometry (fillets, STEP) in ordinary Python, and the consistent
pain is referring to edges and faces without clicking: selectors work, but users must hold the geometry in their
heads, queries break under symmetry, and OCCT's errors are opaque. OCP CAD Viewer narrows the gap with hover
information, picking and copying IDs, but nothing yet turns a click into a robust selector in the code.

### Cited Findings
**Selectors (documented, fetched)**
- build123d describes selection as a selector (`vertices()`, `edges()`, `wires()`, `faces()`, `solids()`), operators
  (`sort_by`, `group_by`, `filter_by`, `filter_by_position`, slicing; shorthand `>`, `<`, `>>`, `<<`, `|`) and
  criteria of three kinds: what a feature is (`GeomType`, area, length, radius), how it sits in its shape
  (`Convexity`, `topo_path`, `topo_distance_to()`), and when it came to be (history via `Select`) —
  [build123d topology selection](https://build123d.readthedocs.io/en/stable/topology_selection.html)
- `Select.LAST` returns features the last operation brought in or created; `Select.NEW` returns only features that
  existed in no input ("Select.NEW returns nothing when every edge of the result already existed in an input").
  `edges(Select.NEW)` is now preferred over the older geometric `new_edges()` —
  [build123d topology selection](https://build123d.readthedocs.io/en/stable/topology_selection.html)
- "a ShapeList from a selector is unordered", so sort before slicing —
  [build123d topology selection](https://build123d.readthedocs.io/en/stable/topology_selection.html)
- The selector tutorial: "When possible, avoid using static list indices to refer to features extracted from methods
  like `edges()`", "as the order within the list is not guaranteed to remain the same." It claims the approach
  avoids the topological naming problem by never "referring to features with names or tags that could become
  obsolete as the part changes". Its own final example still ends in `[-2:]` and `[-1]`, but only after sorting by
  radius and Z — [build123d selector tutorial](https://build123d.readthedocs.io/en/stable/tutorial_selectors.html)
- Tips page: "As the selectors work off global coordinates, selection of the 'top right' of this sketch would be
  quite challenging"; select "from higher up in the topology first"; delay 3D fillets ("it's recommended to perform
  these operations towards the end of the object's design"); 2D fillets "are less likely to fail than their 3D
  counterparts"; "3D operations can be slower and more prone to failure"; "Designers may have to explore different
  design approaches." The page has no guidance on debugging or error messages —
  [build123d tips](https://build123d.readthedocs.io/en/stable/tips.html)
- build123d publishes a "Transitioning from OpenSCAD" guide —
  [build123d docs](https://build123d.readthedocs.io/en/stable/OpenSCAD.html)

**OCP CAD Viewer (documented, fetched README; Marketplace version named as 4.2.0)**
- 4.0.0 added GPU id-based picking, an always-on status bar, and a topology filter (All, Vertex, Edge, Face, Solid)
  driven by lowercase keys. Hovering needs no active tool and "highlights it and shows a status line with its fixed
  attributes" (geometry type, estimated length/area/volume; centre and radius for circular edges; exact B-rep
  vertices for edge ends) — [vscode-ocp-cad-viewer](https://github.com/bernhard-42/vscode-ocp-cad-viewer)
- The select tool has a copy-IDs shortcut (moved from `S` to `I`). The README does not say what the IDs look like or
  where they go — [vscode-ocp-cad-viewer](https://github.com/bernhard-42/vscode-ocp-cad-viewer)
- Measure: a built-in backend "Computes real values (area, length, volume, bounding box, min/center distance,
  angle) from the tessellated mesh" without the Python backend —
  [vscode-ocp-cad-viewer](https://github.com/bernhard-42/vscode-ocp-cad-viewer)
- Visual debugging: "After each step, the debugger checks all variables in `locals()` for being CAD objects" and
  shows them under their variable names (F5) — [vscode-ocp-cad-viewer](https://github.com/bernhard-42/vscode-ocp-cad-viewer)
- Also: clipping with section caps (up to three free planes in earlier docs), animated explode for assemblies about
  the origin, a "Studio" PBR mode with MaterialX, hide by Cmd-double-click with one-step restore, a standalone
  viewer (`pip install ocp_viewer`, served at `http://127.0.0.1:3939`), and `show`, `show_object`, `show_all`,
  `push_object`, `save_screenshot` in the Python API — [vscode-ocp-cad-viewer](https://github.com/bernhard-42/vscode-ocp-cad-viewer),
  [ocp-vscode on PyPI](https://pypi.org/project/ocp-vscode/)
- The same author's "selector123d" is an "Experimental project to create selectors for build123d with the help of
  the OCP CAD Viewer UI": 5 commits, 4 stars, no description of its method —
  [selector123d](https://github.com/bernhard-42/selector123d)

**CQ-editor (documented, fetched README)**
- "Graphical debugger for CadQuery scripts", "CadQuery object stack inspector", automatic code reloading, STL and
  STEP export. The GitHub Releases section is empty; 108 open issues —
  [CQ-editor](https://github.com/CadQuery/CQ-editor)
- Recent user reports (search summary): `print()` output not appearing in the log viewer (Dec 2025) and Render and
  Debug behaving differently on the same script (Jan 2026) —
  [CadQuery group](https://groups.google.com/g/CADQuery/c/iybfdl3etds),
  [CadQuery group](https://groups.google.com/g/cadquery/c/r33hUhSao5I)

**Errors (documented and user reports)**
- Fillet, chamfer and shell failures surface as "StdFail_NotDone: BRep_API: command not done"; a 2022 user called
  the message not helpful for troubleshooting, and the same error recurs in April and June 2026 threads (search
  summary) — [CadQuery issue 1553](https://www.github.com/CadQuery/cadquery/issues/1553),
  [CadQuery group](https://groups.google.com/g/cadquery/c/iONAZDOHvas),
  [CadQuery group](https://groups.google.com/g/cadquery/c/fsN55wQPZns)
- In the vendor benchmark, CadQuery's `.fillet(3.0)` failed with a non-descriptive `BRep_API` error whose real
  cause was two R3 fillets not fitting a 4 mm wall; and `union()` silently dropped a core cylinder at an exact
  tangency while reporting `valid=True`, `solids=1` (volume 7065 mm³ against an expected 10323 mm³, caught only by a
  volume check) — [ModelRift](https://modelrift.com/blog/cadquery-vs-openscad/)

**User sentiment (opinion)**
- Praise: tda: "compose a model using functions and iterators instead of the clumsy GUI workflows is a godsend."
  atoav: "It literally saved me days of manual work." DrNefario: "CadQuery can export STEP files, and is overall much
  nicer to use in my opinion." (HN, approx. April 2026) —
  [HN 47772725](https://news.ycombinator.com/item?id=47772725)
- Praise: torayeff: "I fell in love with build123d". htgb: "Inconvenient in OpenSCAD, trivial in build123d."
  interstice: "build123d has been my favourite conceptually so far (it's just Python)" —
  [HN 47567242](https://news.ycombinator.com/item?id=47567242),
  [HN 47475417](https://news.ycombinator.com/item?id=47475417)
- The selection complaint: willrshansen: "Having to keep all the geometry selection stuff relating to the model in
  my head is hard." and "I want gui tools that write code." ethan_smith: "Still a long way from the OnShape
  FeatureScript model where GUI and code are truly bidirectional though." —
  [HN 47772725](https://news.ycombinator.com/item?id=47772725)
- CarVac: "I want to be able to click on entities and have them show up in the code editor". bschwindHN: "selecting
  stuff with a mouse will almost always be easier." throwup238: "the second that symmetry is introduced, the query
  breaks down." Cargo4286: "The biggest caveat is that there is currently absolutely zero mitigation for
  toponaming." mft_: "As soon as you need to refer to aspects that have been created within the CAD" (truncated in
  extraction) — [HN 47567242](https://news.ycombinator.com/item?id=47567242)
- Other complaints: gmiller123456: "I really wanted it to work, but it has a lot of issues, mainly in
  documentation." autumn-antlers: "it was quite tricky to get the center of an object in the right form". tda:
  "CadQuery is not always that easy to write." lutusp: "don't have the programming background for CADQuery".
  jwagenet: "build123d is a fairly thin layer over the OCCT kernel with some pythonic affordances."
  wisemanwillhear: "The productivity of graphical tools is so much greater (as far as my brain works)." —
  [HN 47475417](https://news.ycombinator.com/item?id=47475417),
  [HN 47772725](https://news.ycombinator.com/item?id=47772725),
  [HN 47567242](https://news.ycombinator.com/item?id=47567242)
- unholiness: "It's like editing generated code and it's not a viable long-term setup." (context not verified; it
  appears to concern code produced by a GUI or generator) —
  [HN 47567242](https://news.ycombinator.com/item?id=47567242)

### Inferences
- The most repeated wish in this territory is exactly "click an entity and get it in the code". The nearest shipped
  thing (OCP CAD Viewer copy-IDs) yields identifiers, not queries, and build123d's own docs say indices are unsafe.
  A click that writes a readable, property-based selector, and shows which entities it currently matches, is unmet.
- build123d's three kinds of criteria (what it is, where it sits, when it was made) and `Select.LAST`/`Select.NEW`
  are the state of the art for selector vocabularies. "When it was made" is the one users reach for first after an
  operation, and it is the least fragile under symmetry.
- Symmetry is the known failure of geometric queries ("the query breaks down"). A selector that matches more or
  fewer entities than when it was authored should say so loudly, not quietly apply.
- The viewer's debugger showing every CAD object in `locals()` after each step is the code-CAD equivalent of
  rollback in a feature tree. A list of named operations gets this for free and should make it a first-class view.
- OCCT's "command not done" is the anti-pattern for error text. Naming the operation, the entities and a likely
  cause (radius against wall thickness) would be a visible advance.

### Gaps
- No dedicated r/build123d or r/cadquery material was retrieved; sentiment is from HN and Google Groups.
- Builder mode against algebra mode: only one summary-level remark (a commenter preferring algebra mode) was found;
  no documented comparison of user preference.
- What OCP CAD Viewer's copy-IDs output looks like, and whether joints animation is still current in 4.x, were not
  confirmed (the README links to animation docs without detail).

## 3. Zoo Design Studio: GUI that writes KCL, selections in code, AI, reception

### Takeaway
Zoo is the closest shipped analogue of "a visual UI over a program": every point-and-click operation writes KCL, and
KCL is the sole source of truth. Its documented weak points are the ones a similar tool must plan for: references to
created geometry rely on tags and edge-walking helpers, 3D positioning is not declarative, caching was not
implemented at v1, and independent tests in 2025 to 2026 found the AI reliable only on simple parts. Community
discussion is thin compared with OpenSCAD or build123d.

### Cited Findings
**How UI and code relate (documented)**
- "In Zoo Design Studio, KCL remains the source of truth." and "KCL source is the model authority, so graphical
  edits and code edits stay linked." The stated limitation is that you cannot treat point-and-click edits as separate
  from code. The editor offers "diagnostics, lint markers, and syntax-aware editor behavior" (fetched) —
  [Zoo code editor docs](https://zoo.dev/docs/zoo-design-studio/features/workspace/code-editor)
- Sketching with the mouse "generates KCL code, which you can view"; Extrude, Revolve, Sweep and Fillet are
  point-and-click tools too. KCL "just _defines_ your geometry"; variables "are not updated or looped over", which
  enables "clicking on an edge in your 3D viewer to highlight the exact location in the code that defined that edge"
  (20 May 2025, fetched) — [Introducing KCL](https://zoo.dev/research/introducing-kcl)
- FAQ: every CAD function in Design Studio generates KCL, and using KCL directly is optional (search summary) —
  [Zoo FAQ](https://docs.zoo.dev/docs/faq)
- v1 pitch: "no mechanical engineer ever has to touch KCL." and "fillet an edge by clicking, adjust a dimension in
  code, or re-prompt with natural language, on the exact same model." (21 May 2025, fetched) —
  [Zoo Design Studio v1](https://zoo.dev/blog/zoo-design-studio-v1)

**How selections are encoded (documented, search summary only; the KCL book pages returned 404 to the fetcher)**
- Sketch segments are tagged, and edges that exist only after an extrude are reached by helper functions that walk
  from a tag: `getOppositeEdge(tag)`, `getNextAdjacentEdge(tag)`, `getPreviousAdjacentEdge(tag)`, each taking a tag
  and returning an edge ID. `fillet` and `chamfer` take a `tags = [...]` list mixing tags and these calls, and a
  chamfer can itself be tagged "to reference it later". Older docs use `$name` tags with `%` pipes; newer ones the
  `tags = [...]` form — [KCL book: tags](https://zoo.dev/docs/kcl-book/tags.html),
  [getOppositeEdge](https://zoo.dev/docs/kcl/getOppositeEdge),
  [getNextAdjacentEdge](https://zoo.dev/docs/kcl/getNextAdjacentEdge), [fillet](https://zoo.dev/docs/kcl/fillet)

**Acknowledged limits (documented)**
- KCL "does not properly support declaratively positioning 3D parts relative to each other"; "It's difficult to
  serve both beginners and experts"; on caching: "Right now we haven't actually implemented this, but we've
  architected it to make it easy in the future." (20 May 2025) —
  [Introducing KCL](https://zoo.dev/research/introducing-kcl)
- v1 roadmap items, i.e. missing at v1: constraints 2.0 and assembly mates, engine-side and KCL caching, drawings
  and GD&T, faster patterns. The web client supported only "single-file workflows"; the native app (macOS, Windows,
  Linux) was the full one. The application layer is open source; the geometry engine is not described as such —
  [Zoo Design Studio v1](https://zoo.dev/blog/zoo-design-studio-v1)
- Stability: experimental features are "likely to break", and assembly mates were still on the roadmap per the FAQ
  (search summary) — [What's New, September](https://zoo.dev/blog/whats-new-september),
  [Zoo FAQ](https://docs.zoo.dev/docs/faq)

**AI: Text-to-CAD and Zookeeper (documented, vendor)**
- Zookeeper, "the conversational CAD agent natively integrated into Zoo Design Studio", was announced 5 February
  2026 (shipped with Design Studio v1.1, January 2026). It writes and edits KCL, accepts viewport selections of
  bodies, faces or edges as context, searches the web, and "By default, Zookeeper will trigger snapshots to review
  and validate any modifications it makes on the user's behalf" (a four-view snapshot is shown) —
  [Announcing Zookeeper](https://zoo.dev/blog/announcing-zookeeper)
- Architecture: a plan, act, observe loop "powered by LLMs with strict context management"; tools to write, execute
  and debug KCL, read documentation, and compute mass, centre of mass, surface area and volume; it "frequently
  executes the model to check for errors". No benchmark or success rate is published. Neither post describes a
  diff, accept/reject step or how changes are shown — [Zookeeper research post](https://zoo.dev/research/zookeeper)
- Pricing at the February 2026 announcement: Free with $10 a month of Zookeeper credit then $0.50 a minute; Plus
  $20 a month; Pro $99 a month for unlimited Zookeeper. Modelling itself is unlimited; "Zookeeper reasoning time and
  billable API usage are metered" — [Announcing Zookeeper](https://zoo.dev/blog/announcing-zookeeper),
  [Zoo pricing](https://zoo.dev/pricing)

**Independent reception (opinion and tests)**
- Xometry's hands-on test of free tiers (18 June 2026): Zoo produced an accurate, editable 20 mm cylinder with live
  sliders, failed on a 24-tooth gear and returned nothing for a manifold block; its main usability fault was that it
  "Overwrites prior model when generating new one". Listed prices: Plus $20, Pro $99, Team $399 a month —
  [Wevolver](https://www.wevolver.com/article/we-tested-7-text-to-cad-tools-are-they-actually-useful-for-engineers)
- Fabbaloo's July 2025 review was impressed that a generated model had the requested dimensions, noted a fillet
  bug where the tool wanted to select edges that were already selected, and observed that the GUI "is simply
  generating more KCL" visible in the KCL panel (search summary; page returned 403) —
  [Fabbaloo](https://www.fabbaloo.com/news/zoo-design-studio-is-a-free-ai-powered-3d-cad-tool-with-parametric-modeling)
- Older HN thread on Text-to-CAD (20 Dec 2023, 119 points, 95 comments). Animats: "result is a cylinder with no bolt
  head." and "It has no clue what the standard NEMA motor frame sizes are". monkmartinez: "My results have been
  quite terrible". frontiersummit: "The value is not in creating models of new/custom parts, but in quickly
  generating models of standard parts" and "They don't include any parametric logic". Robotbeat: "it's like a more
  advanced OpenSCAD but cloud-only, not open-source, and pay-as-you-go." —
  [HN 38713927](https://news.ycombinator.com/item?id=38713927)
- HN traction since then is low: "Zoo Design Studio v1" drew 11 points and 0 comments, and "Zoo CAD Engine Overview"
  44 points and 5 comments (both 21 May 2025) —
  [HN search](https://hn.algolia.com/api/v1/search?query=zoo.dev%20CAD&tags=story&hitsPerPage=30)
- A user reported STEP import failing in Design Studio v1.3.5 desktop (search summary) —
  [Zoo community](https://community.zoo.dev/t/step-import-failing-in-zoo-design-studio-v1-3-5-desktop/576)

### Inferences
- Zoo validates the architecture (one program, three ways to edit it: click, code, prompt) but shows its cost: when
  code is the only truth, every GUI gesture must be expressible as a code edit, and references to derived geometry
  need a naming scheme. Zoo's is tags plus "next adjacent edge" walking, which is positional and reads poorly;
  property-based selector queries are a real differentiator if they are also what a click produces.
- A custom language is a recurring objection in code-CAD discussions (one HN commenter called using "a custom
  language rather than python or javascript" a "big mistake"; the target was probably OpenSCAD, unverified:
  [HN 47567242](https://news.ycombinator.com/item?id=47567242)). Exporting to a mainstream language answers this.
- Metered per-minute agent pricing, cloud dependence and a closed engine are the standing maker objections to Zoo.
  A local, open tool with a bring-your-own-key assistant sits on the other side of each.
- "Overwrites prior model when generating new one" is an AI-UX anti-pattern: a generation should be a reviewable,
  undoable change beside the previous state, never a replacement.

### Gaps
- No 2025 to 2026 Reddit or HN discussion of Zookeeper by hobbyists was found; searches collide with unrelated
  "zoo" results. The absence may itself indicate limited maker adoption, but that is not established.
- Zoo's feature tree pane, how viewport selection maps back to code when the edge has no tag, and where two-way sync
  breaks (hand-written loops or functions edited through the GUI) are undocumented in what was retrieved. The
  modeling-app GitHub issues were not searched.
- A claim that "KCL 3" shipped in October 2026 appears only on aggregator pages; unverified.
- Current plan prices: the pricing page did not render for the fetcher; aggregators give conflicting figures ($25
  to $30 a month individual).

## 4. Node-based parametric modelling: Grasshopper, Geometry Nodes, maker tools

### Takeaway
The lesson from two decades of Grasshopper is that wires do not scale: large definitions become unreadable, and
every remedy (groups, named relays, wireless senders, clusters, splitting files) trades one legibility problem for
another. Blender Geometry Nodes is used by some makers for parametric printables, but the mesh basis keeps it out of
precise functional work.

### Cited Findings
- Navigation of large graphs. gerryark: "If I zoom in and start dragging it takes forever and You get lost"
  (McNeel forum, 16 Feb 2018; older source) —
  [McNeel forum](https://discourse.mcneel.com/t/managing-large-projects/55455)
- Grasshopper's author on hiding wires: "even if you make wires invisible, they will still 'be' there" and "I
  predict you will loathe not seeing wires within the hour." (DavidRutten, 18 Feb 2018) —
  [McNeel forum](https://discourse.mcneel.com/t/managing-large-projects/55455)
- Named, wireless references are the favoured community fix. qythium on the Telepathy plugin: "I've found it really
  useful for wire management, even for medium sized projects". anikolo: "Telepathy can help you organize your canvas
  in very distinct groups, separated according to functionality." (16 Feb 2018) —
  [McNeel forum](https://discourse.mcneel.com/t/managing-large-projects/55455)
- Splitting and performance. dharman: "I find breaking large projects up into multiple files makes
  maintenance,collaboration and re-use much easier." and "Once a gh file gets really large, it's pretty unlikely it
  will solve interactively" (17 Feb 2018) —
  [McNeel forum](https://discourse.mcneel.com/t/managing-large-projects/55455)
- Clusters hide complexity but are black boxes that are hard to debug; one forum user advises against clusters
  within clusters because "trouble shooting is much easier with a 'flat' canvas"; relays lose the wire's visual type
  (search summary) — [Syntegrate blog](https://blog.syntegrate.jp/?p=4183),
  [McNeel: GH large project canvas management](https://discourse.mcneel.com/t/gh-large-project-canvas-management/101557),
  [McNeel: clean coding](https://discourse.mcneel.com/t/clean-coding-in-grasshopper/188032/5)
- A 2026 teaching source recommends grouping by job, colouring and titling groups, naming sliders at creation, and
  an inputs-left, outputs-right flow, observing that tidying a finished spaghetti definition rarely happens (search
  summary) — [Studio Matrx](https://www.studiomatrx.org/students/computational-parametric-design/managing-complexity)
- Geometry Nodes for printing: one HN commenter builds all their parametric models in Blender with geometry nodes
  and uses variables for clearances and screw holes; others in the same thread split the tools as Blender for art,
  CAD for manufacturing (approx. October 2025, search summary of a mirror) —
  [HN mirror](https://sveltekit-hacker-news-pwa.vercel.app/item/45458986),
  [HN mirror](https://sveltekit-hacker-news-pwa.vercel.app/item/45459163)
- A CAD-background commenter on r/geometrynodes (12 Aug 2025) argued mesh-based parametric models are not
  manufacturing-ready, 3D printing being a partial exception (search summary) —
  [r/geometrynodes mirror](https://libreddit.winscloud.net/r/geometrynodes/comments/1mon98l/parametric_modeling/n8fjs3r/?context=3)
- Make magazine covered geometry nodes for automated creation of printable models —
  [Make](https://makezine.com/article/digital-fabrication/3d-printing-workshop/making-blender-do-things-that-cad-can-only-dream-of/)

### Inferences
- The devices that help are, in order of how often they are recommended: named references in place of long wires,
  titled and coloured groups, a fixed reading direction, and shallow nesting. A model stored as an ordered list of
  named operations that refer to each other by name already has the first and third; it should resist adding a
  free-form canvas that reintroduces layout work.
- Clusters show the cost of encapsulation without inspection. User-defined functions in a visual program need to be
  openable in place with intermediate results visible, or they will be avoided as clusters are.
- Grasshopper's data trees came up only as a source of breakage ("this only works when the param tree has a single
  branch and leaf"). Implicit list-matching rules are an anti-pattern; explicit loops are easier to reason about.

### Gaps
- nTop: no maker-relevant material found. Maker-focused node CAD: none surfaced in searches; candidates not
  researched include bitbybit.dev, Sverchok for Blender, and the browser tool covered by Hackaday on 4 Dec 2025
  ([Hackaday](https://hackaday.com/2025/12/04/new-browser-based-cad-system-is-best-friends-with-triangle-meshes)).
- Most Grasshopper quotes date from 2018; no evidence was found that Grasshopper 2 changed the picture.
- No first-hand Blender Geometry Nodes quotes were fetched (mirrors failed); the points above are summaries.

## 5. Customiser platforms: MakerWorld, Thingiverse, Printables, MakerLab

### Takeaway
The customiser is how most non-CAD users ever touch a parametric model, and in 2026 MakerWorld's Parametric Model
Maker (PMM) is the live one: OpenSCAD magic comments plus platform extensions for fonts, colours, file uploads and
multi-plate 3MF. Thingiverse's is acknowledged to need rework and Printables has none. Parameter metadata lives in
comments with no formal schema, and the missing features users ask for are conditional parameters, presets, auto
refresh and better errors.

### Cited Findings
**MakerWorld PMM (unofficial documentation, fetched; Bambu publishes no formal specification)**
- PMM "mainly follows" the OpenSCAD Customizer manual; Thingiverse-style `// preview[...]` comments are not
  supported — [unofficial PMM docs](https://nelsonjchen.github.io/unofficial-makerworld-parametric-model-maker-openscad-docs/feature-reference/)
- Extensions: `accent = "#FF0000"; // color` (v0.9.0); `font_name = "Roboto"; // font` for a font picker (v0.10.0);
  file parameters with fixed default names `"default.png"`, `"default.svg"`, `"default.stl"` (v0.8.0); modules named
  `mw_plate_N()` define separate print plates and `mw_assembly_view()` a preview-only assembled view excluded from
  the 3MF; multi-plate scripts offer no STL download —
  [unofficial PMM docs](https://nelsonjchen.github.io/unofficial-makerworld-parametric-model-maker-openscad-docs/feature-reference/)
- Bundled libraries include BOSL2 (`include <BOSL2/std.scad>;`) and threads-scad; only bundled libraries and
  installed fonts work. Manifold was enabled by 13 March 2025. In v1.1.0 the code editor moved behind a "Code"
  button — [unofficial PMM docs](https://nelsonjchen.github.io/unofficial-makerworld-parametric-model-maker-openscad-docs/feature-reference/)
- Conflict: the ModelRift history says PMM "runs OpenSCAD 2021.01 server-side with extensions" and lists BOSL2, UB
  and KeyV2 as preinstalled; the unofficial docs' backend commits and Manifold date suggest a newer build —
  [ModelRift customizer history](https://modelrift.com/blog/openscad-customizer-history)
- Fonts grew from "only three fonts" at launch (May 2024) to roughly 8,000 fonts in about 1,800 families; custom
  font upload is still unsupported (search summary for the later figure) —
  [Bambu forum feedback thread](https://forum.bambulab.com/t/parametric-model-maker-review-and-feedback/75758),
  [Bambu forum font overview](https://forum.bambulab.com/t/overview-of-all-the-makerworld-fonts-available-in-the-customizer/220171)
- MakerWorld awards points for parametric models based on customisation and print activity; the effect on quality
  is "an open question" — [ModelRift customizer history](https://modelrift.com/blog/openscad-customizer-history)
- PMM began as a standalone MakerLab tool and was later reachable from the model page, with scripts validated on
  upload (search summary) — [MakerWorld release notes](https://wiki.bambulab.com/en/makerworld/release-note/makerworld-release-notes)

**What PMM users asked for (opinion, May 2024 launch thread; older source)**
- Madmax: "I would like to be able to save and access parameter presets." Henlor: "add a toggle button to enable an
  auto refresh on the customized parameter changes." ozarkexpeditions: "Add line numbers to the editor to align
  with the error messages that specify line numbers." Topik: "Please, let us use the color function. Also allow the
  color to be exported in 3MF." DrJones: "The Customizer does not work with negative parameter values." Henlor wanted
  "a project directory that allows us to store assets for the project". MalcTheOracle: "I do not believe private
  source code should be the default or even the norm." —
  [Bambu forum feedback thread](https://forum.bambulab.com/t/parametric-model-maker-review-and-feedback/75758)
- Later reports: a library that works locally fails unless its path matches MakerWorld's library folder; fonts that
  work in the editor can fail validation on upload (search summary) —
  [Bambu forum](https://forum.bambulab.com/t/create-customizable-models-on-maker-world-using-parametric-model-maker/156334)

**Thingiverse**
- Historic limits: a single `.scad` file only (`include`/`use` broke the parser), silent failure on non-ASCII
  comments, and an older kernel on the server that sometimes gave different results from the desktop —
  [ModelRift customizer history](https://modelrift.com/blog/openscad-customizer-history)
- Reliability: "many users have experienced app failures" (All3DP, 2021) and jobs "may or may not complete"
  (Fabbaloo, 2022) (search summary; older sources) —
  [All3DP](https://all3dp.com/2/thingiverse-customizer-tutorial/),
  [Fabbaloo](https://www.fabbaloo.com/news/makewithtech-launches-thingiverse-customizer)
- MyMiniFactory acquired Thingiverse in February 2026. Its team said the Customizer "is a very popular tool, but we
  know it needs a lot of love", and the Customizer page says a new experience is in development, undated (search
  summary) — [Thingiverse Customizer](https://www.thingiverse.com/customizer),
  [Fabbaloo](https://www.fabbaloo.com/?p=234955)

**Printables and MakerLab**
- Printables has no built-in customiser: a March 2026 Prusa forum thread asks for one ("enter the dimensions into a
  form on printables and printables generates the correctly sized STL"); creators instead ship `.scad` files and tell
  users to open OpenSCAD's Customizer panel (search summary) —
  [Prusa forum](https://forum.prusa3d.com/forum/english-forum-general-discussion-announcements-and-releases/please-integrate-openscad-with-printables-com/)
- Bambu MakerLab's fixed-purpose generators are Make My Sign, Make My Vase and Pixel Puzzle Maker; "MakerLab
  Experiments" (March 2024) added 3D to Relief Sculpture and an AI Scanner (search summary) —
  [Bambu blog](https://blog.bambulab.com/new-launch-of-makerlab-experiments),
  [All3DP](https://all3dp.com/4/bambu-lab-launches-makerlab-experiments-with-ai-powered-3d-scanning/)

**What kinds of models are published as customisable (examples surfaced, not a survey)**
- Sign and name generators, an electronics panel generator, a QR-code plate, a fabric generator, and one Printables
  model advertising "130+ parameters" —
  [MakerWorld name sign](https://makerworld.com/ja/models/2834751-customizable-initial-name-sign),
  [MakerWorld panel generator](https://makerworld.com/pt/models/3082544-parametric-electronics-panel-generator-openscad),
  [Printables fabric generator](https://www.printables.com/model/1126999-parametric-fabric-generator-29-designs)

### Inferences
- For a model to be shareable as a customisable thing, each parameter needs declared metadata: a label,
  description, type, range and step, a set of choices with display labels, a group or tab, a hidden flag, and
  presets. OpenSCAD's comment syntax carries all of these informally, and its one structural gap, visibility that
  depends on another parameter, is the top request. A model whose parameters are typed, named objects can do this
  properly, conditions included.
- Platforms had to add parameter types OpenSCAD lacks: colour, font, and image/SVG/STL file inputs, plus print
  plates and an assembly preview. Personalised text and image-driven parts are evidently what customisers are used
  for, so these types matter as much as numeric sliders.
- The only route onto MakerWorld's customiser today is an OpenSCAD script using bundled libraries. A new CAD
  application's models cannot be customised there unless it exports OpenSCAD (impractical for B-rep) or offers its
  own web customiser. With Printables lacking one, a self-contained shareable web customiser is an open niche.
- Anti-patterns: a server kernel that differs from the desktop; a customiser that silently drops unsupported
  constructs; no auto-refresh; error messages without usable locations; a wall of sliders with no dependencies.

### Gaps
- No usage statistics were found for which customisable model categories succeed (gridfinity bins, boxes, hooks);
  the examples above are merely what search surfaced.
- PMM run-time limits (timeouts, memory) are undocumented in what was retrieved. Whether PMM now has presets and
  auto-refresh (requested in 2024) was not confirmed.
- Whether Printables announced anything after March 2026 is unknown.

## 6. AI in CAD as of late 2026

### Takeaway
What works for makers is an LLM writing code-CAD inside a loop that renders the result and checks it; what does not
work is one-shot generation of anything beyond simple parts. Published benchmarks call text-to-CAD "largely unsolved
beyond basic geometry", the dominant failure is spatial reasoning, and both major code-CAD stacks can report success
on wrong geometry. The large vendors moved in 2026 by shipping MCP servers, while Autodesk's generative "neural CAD"
was still not in the product.

### Cited Findings
**Measured quality**
- Text2CAD-Bench (arXiv, May 2026; CadQuery output only; seven general LLMs including GPT-5.2, Claude 4.5 Sonnet and
  Gemini 3 Flash): GPT-5.2's invalid-code rate rose from 11.1% (level 1) to 20.0% (level 2) to 68.0% (level 3,
  where sweep, loft and shell appear); its IoU fell from 0.59 to 0.50 to 0.23. Authors: "Text-to-CAD remains largely
  unsolved beyond basic geometry." and "Output representation matters critically." Executability, geometric
  similarity and design understanding were "largely independent"; domain-specific models ran but with IoU of about
  0.03 to 0.08 — [Text2CAD-Bench](https://arxiv.org/html/2605.18430v1)
- P3D-Bench (arXiv, June 2026) has models write JSON, OpenSCAD, CadQuery or Three.js and finds that programs which
  run and render can still have wrong parametric geometry; CADTestBench (May 2026) verifies generated models with
  executable CadQuery tests instead of shape similarity (search summary) —
  [P3D-Bench](https://arxiv.org/html/2606.11152v2), [CADTestBench](https://arxiv.org/pdf/2605.07807)
- Vendor benchmark, 12 Sep 2026: six Claude Opus 5 agents (Claude Code) built a bracket, a two-part enclosure and a
  threaded adapter in OpenSCAD and CadQuery. "All six came out printable, after 16 failures along the way that the
  tools reported very differently." Silent wrong geometry occurred 5 times in OpenSCAD and 4 in CadQuery. Renders
  caught only coarse errors; a volume measurement caught the dropped solid. Recommended practice: parse the
  exported mesh independently (watertightness, non-manifold edges, volume, components) and assert wall thickness,
  clearance and interference numerically. Conclusion: CadQuery's advantage "sits mostly in verification" —
  [ModelRift](https://modelrift.com/blog/cadquery-vs-openscad/)
- Vendor benchmark, 21 May 2026 (model the Pantheon in OpenSCAD from two images, rendering PNG previews): scores
  out of 5 ranged from 4.5 (Gemini 3.5 Flash in Antigravity) through 3.4 (Claude Sonnet 4.6) and 3.0 (Claude Opus
  4.7; Codex 5.5) to 1.4 (Cursor Composer 2.5). Findings: "Tool use was not the bottleneck."; "Preview and export
  are not the same thing." (Codex's STL had non-manifold facets its previews hid); "Fully autonomous generation is
  not the right workflow for this kind of task yet."; drawing arrows and notes on the render was more precise than
  text feedback — [ModelRift](https://modelrift.com/blog/openscad-llm-benchmark)
- Xometry test of seven text-to-CAD services (18 June 2026, free tiers): AdamCAD was best (accurate cylinder and
  gear with editable parameters, simplified manifold); Zoo did the cylinder only; CADGPT returned DXF-style code
  with no preview; Vondy claimed files but gave no working downloads; CADScribe truncated long prompts. Verdict:
  "These tools aren't yet a replacement for professional CAD software." and "Lack of control, inconsistent file
  exports, and minimal support for complex assemblies or functional constraints." —
  [Wevolver](https://www.wevolver.com/article/we-tested-7-text-to-cad-tools-are-they-actually-useful-for-engineers)

**What users report (opinion)**
- The render loop is what makes it work. garfij: "started getting much better results when I told it how to produce
  rendered PNGs of the file". brookst: "iterating with screenshots, adjusting view angle and zoom and rendering
  mode". david_mchale: "makes a lot of sense to render shots from all the sides and ortho view" but "still needs
  heavy manual checking to generate anything usable" and "it uses up tokens like crazy." (HN "Text-to-CAD", approx.
  May 2026) — [HN 47970497](https://news.ycombinator.com/item?id=47970497)
- arjie: "The fact that it can generate preview PNGs, inspect them, and then cycle back to continue iterating is
  pretty valuable." fragmede: "I was able to make something that I could 3d print, without having to learn
  SOLIDWORKS." (HN, approx. January 2026) — [HN 46591100](https://news.ycombinator.com/item?id=46591100)
- Spatial reasoning fails. ur-whale: "has really no idea where things are in space". zacharyfmarion: "the model
  failing to understand spatial concepts is really tilting". pedropaulovc: "Claude could not differentiate up from
  down, features etc." and "Attempts to close the loop by feeding CC png renders in multiple views had absolutely
  horrible results." jetter: "Llms are bad at spatial understanding but you can steer them using annotated
  screenshots" — [HN 47970497](https://news.ycombinator.com/item?id=47970497),
  [HN 46591100](https://news.ycombinator.com/item?id=46591100),
  [HN 47475417](https://news.ycombinator.com/item?id=47475417)
- Text is the wrong input for shape. alnwlsn: "What a nightmare to describe all this in text!" and "no room between
  the flange and fins to install nuts." morganherlocker: "It got harder as the complexity of the object grew, since
  one constraint affects another." and "In the end, I switched to FreeCAD and did it by hand." abdullahkhalids:
  "It's really difficult to explain 3d figures in text" — [HN 47970497](https://news.ycombinator.com/item?id=47970497),
  [HN 46591100](https://news.ycombinator.com/item?id=46591100)
- Expertise is still needed. Eisenstein: "is to be an expert in the field already." (truncated in extraction) —
  [HN 47970497](https://news.ycombinator.com/item?id=47970497)
- Which library agents handle best is contested. arjie reports better results with build123d than OpenSCAD with
  current agents; rao-v adapted a CadQuery skill to build123d with good results; z3ugma uses build123d with Gemini:
  "It's really useful to get an iteration loop going with an LLM."; bdcravens: "I've had better luck telling it to
  use CadQuery."; fortran77: "I've been "vibe coding" with OpenSCAD with good results!"; against these, ifloop: "the
  only downside is that AI fails horribly with those libs and frameworks." and hgoel: "AI still isn't quite good
  enough to generate correct scripts" — [HN 49984349](https://news.ycombinator.com/item?id=49984349),
  [mirror of HN 49676577](https://zeli.app/story/49676577),
  [HN 47567242](https://news.ycombinator.com/item?id=47567242),
  [HN 47475417](https://news.ycombinator.com/item?id=47475417),
  [HN 47772725](https://news.ycombinator.com/item?id=47772725)
- Trust in AI-built tools is itself an issue. autumn-antlers: "the dev team's interest in llm-generated code does
  not inspire confidence that it will become more reliable." —
  [HN 47475417](https://news.ycombinator.com/item?id=47475417)

**Vendors, copilots and MCP**
- Autodesk announced "neural CAD" foundation models at AU 2025; at AU 2026 its research lead said it is "still an
  exploration. This is not in the product yet." (search summary) —
  [Engineering.com](https://www.engineering.com/au-2026-autodesks-ai-assistant-is-evolving/),
  [Develop3D](https://develop3d.com/cad/autodesks-ai-blueprint-for-cad/)
- Autodesk released two official Fusion MCP servers on 28 April 2026 (a local one driving a running Fusion and a
  remote data one); Blender Lab released an official MCP connector the same day —
  [ChatForest review](https://chatforest.com/reviews/cad-3d-modeling-mcp-servers/),
  [Fusion connector](https://claude.com/connectors/autodesk-fusion)
- Community MCP servers (review updated 14 Aug 2026): blender-mcp about 25,800 stars, built on `execute_code` plus
  viewport screenshots ("Art-focused, not engineering-focused."); freecad-mcp about 1,800 stars with 12 tools,
  `execute_code` and `get_view` screenshots, but "Visual feedback only" with no structured query of dimensions,
  constraints or topology; a community Fusion server with 27 structured tools. "Community servers still lead on raw
  capability and installation base." — [ChatForest review](https://chatforest.com/reviews/cad-3d-modeling-mcp-servers/)
- Onshape AI Advisor launched in April 2025 as an in-product question-and-answer assistant, later adding real-time
  design guidance; Onshape Labs offers a FeatureScript MCP server (search summary) —
  [Develop3D](https://develop3d.com/cad/onshape-release-ai-advisor-for-real-time-guidance/),
  [Engineering.com](https://www.engineering.com/onshape-ai-advisor-is-coming-soon-heres-everything-we-know/)
- AdamCAD (Y Combinator W25, $4.1M seed): text to parametric models with editable parameters; Standard $9.99 and
  Pro $29.99 a month per the Xometry test; its open-source CADAM project is GPL-3.0 (search summary for funding and
  licence; prices conflict across sources) —
  [Wevolver](https://www.wevolver.com/article/we-tested-7-text-to-cad-tools-are-they-actually-useful-for-engineers),
  [adam.new](https://adam.new/web)
- Pricing models seen: per-minute metered agent time with a monthly credit (Zoo: $0.50 a minute; $20 and $99
  tiers); flat subscriptions with generation caps (AdamCAD, CADGPT at $8 to $40, CADScribe at $4.99); and users
  bringing their own general coding agent (Claude Code, Codex, Gemini) to free code-CAD libraries —
  [Announcing Zookeeper](https://zoo.dev/blog/announcing-zookeeper),
  [Wevolver](https://www.wevolver.com/article/we-tested-7-text-to-cad-tools-are-they-actually-useful-for-engineers)

**The "slop" backlash**
- Thingiverse banned AI-generated models; All3DP's headline (16 March 2026) was "AI-Generated 3D Models Are Here –
  And Only One Platform Has Banned Them". Printables requires AI models to be tagged and lets users filter or hide
  them. MakerWorld added an image requirement in February 2026 against misleading AI listings (search summary) —
  [All3DP](https://all3dp.com/4/thingiverse-gave-ai-models-the-boot-but-other-repositories-suggest-thats-the-wrong-fight/),
  [Fabbaloo](https://www.fabbaloo.com/?p=234795), [Fabbaloo](https://www.fabbaloo.com/?p=230056)
- Forum complaints: one account uploading about 700 models, cover images not matching files, renders that hide
  non-manifold or structurally unsound geometry; users note MakerWorld runs its own AI generator (search summary) —
  [Bambu forum](https://forum.bambulab.com/t/reducing-ai-slop-on-makerworld/243785),
  [Bambu forum](https://forum.bambulab.com/t/makerworld-lack-of-quality-control-is-killing-the-platform/162794),
  [Prusa forum](https://forum.prusa3d.com/forum/english-forum-general-discussion-announcements-and-releases/ai-slop-has-to-stop-no-pun-intended)

### Inferences
- The patterns that make AI edits trustworthy, as far as the evidence goes: (1) the AI edits the same program the
  user edits, so its work is inspectable and undoable; (2) it re-executes after each change and reads real errors;
  (3) it checks numbers (volume, bounding box, solid count, wall thickness, interference), since renders catch only
  coarse mistakes and can look right while the export is broken; (4) it renders several views for itself and the
  user; (5) the user can point, by selecting geometry or annotating a view, because text is a poor channel for
  shape; (6) the result exposes parameters afterwards. No product reviewed documents a per-operation diff with
  accept or reject, which is an open opportunity.
- An application whose assistant works through tools over named operations can do what freecad-mcp cannot: answer
  structured questions about dimensions and topology instead of relying on screenshots.
- Silent failure is the central risk. An assistant amplifies any kernel that returns "valid" for wrong geometry,
  because the agent trusts the status. Loud, specific errors and cheap assertions are what make an agent loop
  converge.
- The slop backlash is aimed at unverified, untested uploads and mesh generators, and no source drew a line between
  those and AI-written parametric code. A maker tool should assume scepticism: keep AI optional, keep its output
  editable, and avoid encouraging one-click publish of unchecked models.
- Token cost is a live complaint; a bring-your-own-key assistant makes cost visible to the user, so compact tool
  results matter.

### Gaps
- No systematic 2026 measurement of print success for LLM-written maker parts was found; the vendor benchmarks are
  small (three tasks; one task) and from a company selling an OpenSCAD AI product.
- Nothing was found on MCP servers specifically for build123d, CadQuery or Zoo, nor on real maker experience with
  the official Fusion MCP server.
- The All3DP article body did not load, so the platforms' own statements are unquoted. No source was found on maker
  attitudes to AI-written code-CAD as distinct from AI meshes.
- "CADGPT"-style tools: only the Xometry test covers them. Onshape and AdamCAD integration claims are from
  aggregators.

## 7. Cross-cutting: errors, intermediate results, caching, sharing, and viewport-to-program references

### Takeaway
No tool reviewed closes the loop from "I clicked this edge" to "a robust reference in the program": OpenSCAD has no
edges to click, build123d and CadQuery have robust queries but no click-to-query, and Zoo has click-to-code but
through tags and edge-walking. Error reporting is weak everywhere, and both mesh and B-rep kernels can fail
silently.

### Cited Findings
- Viewport to program: Zoo highlights the defining code from a clicked edge and writes code from GUI actions
  ([Introducing KCL](https://zoo.dev/research/introducing-kcl)); OCP CAD Viewer offers hover information and a
  copy-IDs shortcut ([vscode-ocp-cad-viewer](https://github.com/bernhard-42/vscode-ocp-cad-viewer)); build123d's
  docs advise against the indices such IDs imply
  ([selector tutorial](https://build123d.readthedocs.io/en/stable/tutorial_selectors.html)); selector123d is an
  experiment only ([selector123d](https://github.com/bernhard-42/selector123d)).
- The wish, in users' words: "I want gui tools that write code."; "I want to be able to click on entities and have
  them show up in the code editor"; and on the general stance, injidup: "whereas in reality they are complementary."
  and IshKebab: "Most CAD is inherently visual." —
  [HN 47772725](https://news.ycombinator.com/item?id=47772725),
  [HN 47567242](https://news.ycombinator.com/item?id=47567242)
- Intermediate results: OpenSCAD's `#`, `%`, `!`, `*` modifiers
  ([manual](https://en.wikibooks.org/wiki/OpenSCAD_User_Manual/Modifier_Characters)); CQ-editor's graphical debugger
  and object stack inspector ([CQ-editor](https://github.com/CadQuery/CQ-editor)); OCP CAD Viewer's display of all
  CAD objects in `locals()` at each debugger step
  ([vscode-ocp-cad-viewer](https://github.com/bernhard-42/vscode-ocp-cad-viewer)).
- Errors: OCCT's "BRep_API: command not done" for fillet, chamfer and shell
  ([CadQuery issue 1553](https://www.github.com/CadQuery/cadquery/issues/1553)); OpenSCAD `Status: NoError` on a
  corrupt mesh, and CadQuery `valid=True` after dropping a solid
  ([ModelRift](https://modelrift.com/blog/cadquery-vs-openscad/)); PMM users asking for editor line numbers to match
  error messages ([Bambu forum](https://forum.bambulab.com/t/parametric-model-maker-review-and-feedback/75758)).
- Performance and caching: OpenSCAD with Manifold recomputes in tens of milliseconds, CadQuery in 1.5 to 2 s on the
  same small parts ([ModelRift](https://modelrift.com/blog/cadquery-vs-openscad/)); Zoo had not implemented KCL
  caching at v1 although pure functions were designed to allow it
  ([Introducing KCL](https://zoo.dev/research/introducing-kcl)); CQ-editor reloads code automatically
  ([CQ-editor](https://github.com/CadQuery/CQ-editor)); build123d suggests shallow copies for repeated parts
  ([tips](https://build123d.readthedocs.io/en/stable/tips.html)).
- Version control and sharing: text diffs and Git are the stated attraction of OpenSCAD
  ([HN 49984349](https://news.ycombinator.com/item?id=49984349)); sharing as a customisable thing runs through
  OpenSCAD-syntax customisers only (section 5); STEP export is the reason given for moving to OCCT-based libraries
  ([HN 47567242](https://news.ycombinator.com/item?id=47567242)).
- Other small-tool lessons from the same threads: picking that is "selecting a couple of pixels away" from the
  pointer, and sketch constraints that are "like pulling teeth", were complaints about a new GUI CAD (Dune3D);
  FreeCAD's UX drew "the worst I've seen for any software" from one user and "improving rapidly" from another —
  [HN 47475417](https://news.ycombinator.com/item?id=47475417)

### Inferences
**What repeatedly works**
- Parameters as named values at the top of the model, with a generated form.
- A plain-text, diffable source in a mainstream language.
- Property-based and history-based selectors (`filter_by`, `sort_by`, `group_by`, `Select.LAST`, `Select.NEW`).
- Seeing every intermediate object by name; hover information on any entity without entering a tool.
- An AI that edits the same source, executes it, and looks at the result.

**Anti-patterns to avoid**
- Success statuses on wrong geometry (both kernels). Check results after booleans: solid count, volume change and
  validity, and raise a warning when an input vanishes.
- Kernel jargon as the error message, with no operation, entity or cause named.
- References by index or by walking "next adjacent edge", which read badly and shift when the model changes.
- A GUI that writes code the user then cannot comfortably maintain (the "editing generated code" complaint); code
  written by a click should look like code a person would write.
- A custom language with its own quirks (OpenSCAD's last-assignment-wins) where a mainstream one would do.
- Stable releases so rare that everyone runs nightlies, and platform kernels that differ from the desktop.
- Free-form node canvases and black-box clusters for large models; implicit data-tree matching.
- AI generation that overwrites the model, shows only a render as proof, or bills in ways users cannot predict.
- Parameter forms with no conditional visibility, no presets and no automatic refresh.

**The unmet wish, stated plainly**
- "OpenSCAD, but with fillets and clicking on edges": a code-first, parametric, diffable model with a real B-rep
  kernel, where a click produces a durable, readable reference. Every element of this exists somewhere; no single
  tool reviewed combines them.

### Gaps
- Onshape FeatureScript was cited by a user as the model for truly bidirectional GUI and code, but was not
  researched here (it is a professional tool and likely covered elsewhere).
- No data on how well build123d-style selectors survive real parameter changes at scale; the evidence is anecdote.

## 8. Other code-CAD in brief: Replicad, JSCAD, ImplicitCAD, libfive, Curv

### Takeaway
These matter mainly as evidence of what the browser and alternative kernels offer: Replicad brings OCCT fillets to
JavaScript in the browser, JSCAD is CSG and slow next to Manifold, and the implicit-surface tools remain niche.

### Cited Findings
- Replicad is "a library for programmatic 3D modeling in the browser" giving a high-level abstraction over
  OpenCascade; its docs suggest running the kernel in a Web Worker (search summary) —
  [replicad on npm](https://npmjs.org/package/replicad)
- One HN user doing LLM code-to-CAD said "the best workflow yet has been with Replicad." (jehna1, approx. January
  2026) — [HN 46591100](https://news.ycombinator.com/item?id=46591100)
- JSCAD is a browser and command-line toolkit for parametric 2D and 3D design in JavaScript. A JSCAD GitHub
  discussion reported cutting a 256-segment sphere from a cube took 35 s in JSCAD against 0.07 s in Manifold, with
  non-manifold 3MF output (single anecdote, search summary) —
  [JSCAD](https://github.com/jscad/OpenJSCAD.org),
  [JSCAD discussion 1158](https://github.com/jscad/OpenJSCAD.org/discussions/1158)
- libfive Studio is a minimalist GUI over the libfive implicit kernel; ImplicitCAD is a Haskell program whose
  feature list includes CSG, bevels and shells (search summary) —
  [comparison listing](https://www.saashub.com/compare-openjscad-org-vs-libfive-studio),
  [ImplicitCAD](https://relatedrepos.com/gh/Haskell-Things/ImplicitCAD)
- New kernels keep appearing: one HN commenter described a tool "based off my own experimental BREP geometry
  kernel", built with GPT and aimed at use through coding agents (Oct 2026) —
  [HN 49984349](https://news.ycombinator.com/item?id=49984349)

### Inferences
- A browser build with a real B-rep kernel is established practice (Replicad), so a web version of a maker CAD app
  is not exotic; the competitive question is the editing experience, not feasibility.
- Implicit tools get rounded blends cheaply but have no maker following in the sources found; they are not where
  the demand is.

### Gaps
- Nothing was found on Curv. No user sentiment was gathered for Replicad, JSCAD, libfive or ImplicitCAD beyond the
  items above, and none of their documentation was opened directly.
