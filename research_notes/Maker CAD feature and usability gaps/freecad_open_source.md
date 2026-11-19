# FreeCAD, SolveSpace and Dune 3D for makers: features, interface mechanisms and user sentiment (state at 19 November 2026)

Reading notes for the report writer:

- **Versions in play.** FreeCAD 1.0 (18–19 November 2024), 1.1 (24–25 March 2026), 1.1.2 (23 July 2026, fixes only), and 26.3 (formerly "1.2"; release candidates 8 and 18 October 2026, final not yet released on 19 November 2026). SolveSpace 3.2 and 3.3. Dune 3D 1.4.0.
- **Source access.** `wiki.freecad.org` refuses automated readers (Anubis), so wiki facts were read from the HTML mirror at `reqrefusion.github.io/FreeCAD-Documentation-html/`, which carries the same pages including "introduced in 26.3" tags. Reddit could not be read at all (search and fetch both refused), so there are **no first-hand Reddit quotes** here; Hacker News is the main sentiment source.
- **Quotes.** User quotes were pulled from the pages by an automated reader that was asked for verbatim text. They are short and attributed, but spot-check any quote against its URL before publishing it.
- **Fact vs opinion.** "Documented" means project documentation, release notes or an issue tracker. "User opinion" means a forum or blog comment and is one person's view.
- Items marked *(search snippet only)* were seen in a search result summary and the page itself was not opened.

## 1. FreeCAD feature inventory relevant to makers

### Takeaway
FreeCAD covers almost everything a maker needs (constraint sketcher, feature-based solids, threads, patterns, assemblies, parameters, drawings, mesh import, a large addon ecosystem), and 1.1 and 26.3 added the direct-manipulation pieces it lacked (transparent previews, 3D draggers, sketch faces, direct external references). The gaps are in robustness and coherence, not in the feature list.

### Cited Findings

**Sketcher**
- Constraint set (documented): dimensional (contextual Dimension, horizontal, vertical, distance, radius/diameter, angle, lock) and geometric (coincident, point-on-object, horizontal/vertical, parallel, perpendicular, tangent/collinear, equal, symmetric, block, refraction), plus toggles for driving/reference and active/inactive — [Sketcher Workbench](https://reqrefusion.github.io/FreeCAD-Documentation-html/wiki/Sketcher_Workbench.html)
- Auto-constraints: a proposed constraint's icon appears beside the cursor and is applied on click; covers coincident, point-on-object, horizontal, vertical, tangent and symmetric (midpoint); parallel and perpendicular hints arrive in 26.3 — [Sketcher Workbench](https://reqrefusion.github.io/FreeCAD-Documentation-html/wiki/Sketcher_Workbench.html)
- On-view parameters (OVP) were introduced in 1.0: fields in the 3D view for sizes and coordinates while drawing, with a preference for off / dimensions only / all; shape tools have modes switched with the M key — [Release notes 1.0](https://reqrefusion.github.io/FreeCAD-Documentation-html/wiki/Release_notes_1.0.html)
- 1.1 refined OVP: once a value is typed, mouse movement is ignored; Tab cycles fields, Enter confirms, clearing the field hands control back to the mouse — [Release notes 1.1](https://reqrefusion.github.io/FreeCAD-Documentation-html/wiki/Release_notes_1.1.html)
- 1.0 added one contextual Dimension tool, Offset, Arc slot, polar and scale transforms, copy/paste of geometry with constraints, a Symmetry tool with preview, and automatic horizontal/vertical on drawn lines — [Release notes 1.0](https://reqrefusion.github.io/FreeCAD-Documentation-html/wiki/Release_notes_1.0.html)
- 1.1: external geometry is "defining" (real) geometry by default instead of construction geometry that had to be traced; new Projection and Intersection tools; selecting a face projects it; "Make Internals" (experimental) shows closed regions as selectable faces for Part Design; the sketch rescales itself after the first dimension; all parts of a dimension are selectable; left-to-right and right-to-left box selection have different colours — [Release notes 1.1](https://reqrefusion.github.io/FreeCAD-Documentation-html/wiki/Release_notes_1.1.html)
- 26.3 (release candidate): dimension and constraint tools can pick model edges and vertices outside the sketch directly and create the projection automatically; broken external geometry is flagged in the tree with a tooltip; a Cancel button discards sketch changes; Make Internals and the grid are on by default; an experimental Text tool; autoconstraints apply while dragging — [Release notes 26.3](https://reqrefusion.github.io/FreeCAD-Documentation-html/wiki/Release_notes_26.3.html)
- Solver messages in the task panel (documented, exact strings): "Empty sketch", "Over-constrained: (#, #, #)", "Malformed constraints", "Redundant constraints", "Partially redundant", "Solver failed to converge", "Under-constrained: n Degrees of Freedom", "Fully constrained". Only the first that applies is shown; the underlined text is a link that selects the under-constrained elements or the offending constraints — [Sketcher Dialog](https://reqrefusion.github.io/FreeCAD-Documentation-html/wiki/Sketcher_Dialog.html)
- The same documentation page admits the constraint list's Datums and Named filters "do not work properly" — [Sketcher Dialog](https://reqrefusion.github.io/FreeCAD-Documentation-html/wiki/Sketcher_Dialog.html)
- Construction geometry is blue by default and hidden outside edit mode; fully constrained geometry cannot be dragged — [Sketcher Workbench](https://reqrefusion.github.io/FreeCAD-Documentation-html/wiki/Sketcher_Workbench.html)

**Part Design**
- A Body "is intended to hold a single contiguous solid"; 1.0 added an experimental "Allow Compound" property, and 1.1 turned multiple solids per Body on by default — [PartDesign Body](https://reqrefusion.github.io/FreeCAD-Documentation-html/wiki/PartDesign_Body.html); [Release notes 1.1](https://reqrefusion.github.io/FreeCAD-Documentation-html/wiki/Release_notes_1.1.html)
- 1.0: Pad/Pocket "Up to shape"; new Revolution/Groove modes; pattern "Offset" spacing mode; a Suppressed property; Thickness inward by default — [Release notes 1.0](https://reqrefusion.github.io/FreeCAD-Documentation-html/wiki/Release_notes_1.0.html)
- 1.1: transparent previews of added and removed material; interactive 3D draggers for feature values (a Google Summer of Code project); a redesigned diagram-based Hole panel; Whitworth, BSP and NPT thread profiles; holes from sketch points; "Toggle freeze" — [Release notes 1.1](https://reqrefusion.github.io/FreeCAD-Documentation-html/wiki/Release_notes_1.1.html)
- 26.3: parametric Defeaturing with live preview; circular, path and point patterns with per-instance suppression from the 3D view; start offsets for Pad/Pocket; clicking a dragger arrow reverses direction; cosmetic threads; instant suppression with strikethrough labels; a "Common" (intersect) mode on subtractive features — [Release notes 26.3](https://reqrefusion.github.io/FreeCAD-Documentation-html/wiki/Release_notes_26.3.html)
- Hole tool: driven by a sketch whose circle/arc centres or points set positions (radii are ignored); thread standard, size, class and clearance fit (ISO 273); counterbore, countersink, counterdrill; drill-point angle; taper. "Model Thread" makes real thread geometry and the documentation warns it "consumes much computing power" — [PartDesign Hole](https://reqrefusion.github.io/FreeCAD-Documentation-html/wiki/PartDesign_Hole.html)
- Documented Hole trap: the hole cuts "below" the sketch plane, so a sketch on the XY plane under a solid sitting on that plane cuts into empty space and gives no result until Reversed is set — [PartDesign Hole](https://reqrefusion.github.io/FreeCAD-Documentation-html/wiki/PartDesign_Hole.html)
- Tip: the feature exposed outside the Body; moving it (context menu "Set Tip") is how history rollback is done — [PartDesign Body](https://reqrefusion.github.io/FreeCAD-Documentation-html/wiki/PartDesign_Body.html)

**Part workbench, parameters, assembly, mesh, others**
- Part is CSG-style (separate solids combined by Booleans); Part Design is one cumulative solid in a Body. A Part Boolean on a Body yields a Part object that Part Design tools can no longer edit unless it is dragged into a new Body as a base feature — [Part and PartDesign](https://reqrefusion.github.io/FreeCAD-Documentation-html/wiki/Part_and_PartDesign.html)
- VarSet (1.0): a core object holding typed, grouped, named properties for use in expressions, added through an Add Property dialog; properties can also be created from the expression editor ("Store in Variable Set") — [Std VarSet](https://reqrefusion.github.io/FreeCAD-Documentation-html/wiki/Std_VarSet.html)
- Assembly (built in since 1.0, Ondsel solver): joints are Fixed, Revolute, Cylindrical, Slider, Ball, Distance, Parallel, Perpendicular, Angle, Rack and Pinion, Screw, Gears, Belt; exploded views; bill of materials; simulation (1.1); link arrays, snapshots, Rigid Group and solver over-constraint messages (26.3) — [Assembly Workbench](https://reqrefusion.github.io/FreeCAD-Documentation-html/wiki/Assembly_Workbench.html); [Release notes 26.3](https://reqrefusion.github.io/FreeCAD-Documentation-html/wiki/Release_notes_26.3.html)
- Mesh to solid is a multi-step manual path: repair in the Mesh workbench, then Part → Shape From Mesh (optional sewing), then Refine Shape, then Make Solid — [Part ShapeFromMesh](https://reqrefusion.github.io/FreeCAD-Documentation-html/wiki/Part_ShapeFromMesh.html)
- TechDraw gained snapping, a contextual dimension tool and broken views in 1.0, and editable captions and screen-constant vertex size in 26.3 — [Release notes 1.0](https://reqrefusion.github.io/FreeCAD-Documentation-html/wiki/Release_notes_1.0.html); [Release notes 26.3](https://reqrefusion.github.io/FreeCAD-Documentation-html/wiki/Release_notes_26.3.html)
- Draft ShapeString (text outlines) remembers font, text and height in 1.1 and accepts `.ttc` files — [Release notes 1.1](https://reqrefusion.github.io/FreeCAD-Documentation-html/wiki/Release_notes_1.1.html)
- Addon Manager in 1.1 can update itself and addons can declare supported FreeCAD versions — [Release notes 1.1](https://reqrefusion.github.io/FreeCAD-Documentation-html/wiki/Release_notes_1.1.html)
- User opinion on what addons matter: a Fusion convert of ten years lists a Gridfinity addon, a Stream Deck addon and automatic 2D drawing pages among his reasons to switch (31 May 2026) — [wejn.org](https://wejn.org/2026/05/freecad-1.1-killed-fusion-360-for-me/)
- User opinion on spreadsheets: "use the spreadsheet tool to make everything parametric" (_whiteCaps_); "The downside of spreadsheets is they can really slow your model down" (MegaDeKay); "I need to add an alias for every value" (Lukas_Skywalker) — [HN, FreeCAD 1.1 thread, 25 March 2026](https://news.ycombinator.com/item?id=47521945)

### Inferences
- The 1.1 → 26.3 direction is clear: fewer modal dialogs, more in-view manipulation (draggers, previews, OVP), fewer steps to reference existing geometry. A new tool competes with that moving target, not with 0.21-era FreeCAD.
- Sketch regions ("Make Internals") only became default in 26.3. Until then FreeCAD required one closed, non-overlapping profile per feature, a long-standing difference from Fusion that explains several user quotes in section 7.
- The Hole "cuts into nothing" trap and "radii are ignored" are examples of tools whose input rules are not visible in the interface.

### Gaps
- Sketcher colour scheme for unconstrained / fully constrained / conflicting geometry (commonly white / green / red-orange) was not confirmed from a page that could be read; the mirror pages only confirm blue construction geometry and red warning messages.
- Fasteners and Gears addon workbenches: no page was read. Their existence is well known, but no sourced detail is offered here.
- The first-start wizard's exact pages (language, units, navigation style, theme) were not confirmed from a primary source; one Japanese user note says first launch offers FreeCAD Light or Dark *(search snippet only)* — [zenn.dev](https://zenn.dev/ymkn/articles/af727f2172b1eb)
- Mesh workbench changes: the 1.1 notes list none; 26.3 lists one (a status message when adding a triangle fails).

## 2. The topological naming problem (TNP)

### Takeaway
1.0 shipped a mitigation whose stated first aim is to detect and flag broken references, not to repair every one; the project's own page says it was oversold as a "fix". In 2026 the tracker still has confirmed open bugs where reordering features, thickness followed by chamfer, or a spreadsheet change breaks references, and re-attaching a broken reference is still manual and lossy.

### Cited Findings
- Definition (documented): "a shape changing its internal name after a modelling operation", so a sketch attached to `Face13` ends up misplaced when that face becomes `Face14` — [Topological naming problem](https://reqrefusion.github.io/FreeCAD-Documentation-html/wiki/Topological_naming_problem.html)
- The 1.0 algorithm is based on Realthunder's work and reached parity with his LinkStage 3 fork. Goals in priority order: identify broken references and "display an error to the user"; suggest a likely replacement; repair automatically only with high confidence. Guiding principle: "First, do no harm" — [Topological naming problem](https://reqrefusion.github.io/FreeCAD-Documentation-html/wiki/Topological_naming_problem.html)
- "The algorithm is not intended to fix every failure introduced by topological naming ambiguity." The page says describing it as a fix misled users into thinking datums and explicit placement were no longer needed, and it still "strongly" recommends attaching sketches to origin or datum planes rather than solid faces — [Topological naming problem](https://reqrefusion.github.io/FreeCAD-Documentation-html/wiki/Topological_naming_problem.html)
- Repair is more reliable for parametric changes than when operations are added or removed in the middle of a Body — [Topological naming problem](https://reqrefusion.github.io/FreeCAD-Documentation-html/wiki/Topological_naming_problem.html)
- The 1.0 release notes say the problem is "not completely solved" — [Release notes 1.0](https://reqrefusion.github.io/FreeCAD-Documentation-html/wiki/Release_notes_1.0.html)
- The fillet page still advises finishing the body before adding fillets and chamfers because edge numbers are not fully stable, and offers "Use All Edges" as partial protection — [PartDesign Fillet](https://reqrefusion.github.io/FreeCAD-Documentation-html/wiki/PartDesign_Fillet.html)
- A search for issues mentioning toponaming created since 1 January 2025 returns 83, 25 on the first page. Confirmed open examples: #33838 "Changing order of features in the feature tree, breaks model" (23 October 2026); #27266 "Chamfer loses reference (face) after applying thickness command" (31 January 2026, labelled Known issue); #26084 a spreadsheet parameter tied to a SubShapeBinder "triggers toponaming" (11 December 2025); #22482 TechDraw dimensions corrupted after a sketch change (14 July 2025); #26815 "Error in Mirror with No Message" (10 January 2026) — [FreeCAD issues search](https://github.com/FreeCAD/FreeCAD/issues?q=is%3Aissue+toponaming+created%3A%3E2025-01-01+sort%3Areactions-%2B1-desc)
- Fixed in the 1.1/26.3 cycle: pipes generated no element maps (#23264); revolutions generated bad ones (#23341); "Most Part operations have improper element map generation" (#23150); sketch internal faces had unstable names (#29016) — [FreeCAD issues search](https://github.com/FreeCAD/FreeCAD/issues?q=is%3Aissue+toponaming+created%3A%3E2025-01-01+sort%3Areactions-%2B1-desc)
- How a failure looks inside a sketch (issue, 12 February 2026): the broken external geometry "is still shown in its last state"; the user must delete it, and "All constraints depending on it are lost"; a commenter says it is "very hard to tell which ones are broken". The request for a "reassign broken reference" command is in the backlog; a commenter notes the LinkStage fork already has it — [FreeCAD issue #27546](https://github.com/FreeCAD/FreeCAD/issues/27546)
- An issue open in the Report view category shows the raw message users see: `<TopoShape> TopoShapeExpansion.cpp(983): hasher mismatch` (#26192) — [FreeCAD issues search](https://github.com/FreeCAD/FreeCAD/issues?q=is%3Aissue+toponaming+created%3A%3E2025-01-01+sort%3Areactions-%2B1-desc)
- A 1.0-era report describes fillet and chamfer edges renamed with "?" markers that stay broken after repair *(search snippet only)* — [FreeCAD issue #19356](https://github.com/FreeCAD/FreeCAD/issues/19356)
- User opinion: "TNP is really a research-grade problem that all CAD packages have to mitigate", with fragility remaining when "building on faces generated by chamfers, drafts or thicknesses" (throwgfgfd25, September 2024) — [HN, 1.0 RC thread](https://news.ycombinator.com/item?id=41515101)
- User opinion, older (September 2021, FreeCAD 0.18): a model-engineering forum member repeated the edit from the video "FreeCAD is Fundamentally Broken"; FreeCAD failed, Fusion 360 personal edition also failed ("everything after that sketch disappeared"), Onshape "worked perfectly"; a moderator objected that other CAD packages share the problem — [model-engineer.co.uk](https://model-engineer.co.uk/?p=21355)

### Inferences
- The 1.0 design choice (flag rather than guess) matches a "wrong must be loud" rule, but the follow-through is weak: the flag is often a raw kernel-level string, and the repair path destroys dependent constraints.
- The lesson for a new tool is as much about repair UX as about naming: show which reference broke, keep its dependants, and let the user re-point it in one action.
- Whether a competitor's naming is "better" is best tested with the specific open cases above (reorder a feature; thickness then chamfer; change a driving parameter).

### Gaps
- No first-hand user accounts (forum or Reddit) from 2025–2026 of everyday models breaking could be read; the evidence here is the issue tracker. The forum sits behind the same bot wall as the wiki.
- The creator and date of the "FreeCAD is Fundamentally Broken" video were not confirmed from a readable source (the brief attributes the discourse to Maker Tales; the forum reply to it is dated September 2021).

## 3. FreeCAD interface implementation in detail

### Takeaway
FreeCAD's interface is a set of workbenches that swap toolbars and menus, a tree plus a task panel for the active command, and a property editor; errors go to a text Report view. 1.0 to 26.3 layered modern mechanisms on top (overlay panels, draggers, previews, selection disambiguation, preference search), but the underlying model (active Body, Tip, workbench switching, Part vs Part Design) is unchanged and is where newcomers stumble.

### Cited Findings

**Layout and workbenches**
- Main window (documented): 3D view in a tabbed area; Combo view with Tree view and Task panel above the Property editor; Selection view; Report view ("the text box that shows different messages from the application and its tools"); Python console; status bar with the navigation-style selector; workbench selector; File/Workbench/Macro/View/Structure toolbars — [Interface](https://reqrefusion.github.io/FreeCAD-Documentation-html/wiki/Interface.html)
- 1.0 made the Task panel a standalone dockable widget, replaced tabbed preferences with a tree, added a tab-bar workbench selector, a Start page with "New file" buttons, and Help → Restart in safe mode (disables user configuration, addons and themes) — [Release notes 1.0](https://reqrefusion.github.io/FreeCAD-Documentation-html/wiki/Release_notes_1.0.html)
- Overlay dock panels (1.0): panels float transparently over the 3D view, with per-panel modes None, Auto hide, Show on edit, Hide on edit and Auto task — [Interface](https://reqrefusion.github.io/FreeCAD-Documentation-html/wiki/Interface.html)
- 1.1 hides the Inspection, OpenSCAD, Robot, Test Framework and "none" workbenches by default, adds a search bar to Preferences, a theme editor with design tokens, status-bar input hints and three-point lighting — [Release notes 1.1](https://reqrefusion.github.io/FreeCAD-Documentation-html/wiki/Release_notes_1.1.html)
- 26.3 extends preference search to tooltips, dropdown values and group titles; moves shortcut customisation into Preferences; allows several documents to be in edit mode at once, each with its own undo stack; lightens the dark theme — [Release notes 26.3](https://reqrefusion.github.io/FreeCAD-Documentation-html/wiki/Release_notes_26.3.html)

**Navigation, selection, measuring, moving**
- 1.0: rotation-centre indicator while orbiting; selection filters for vertex/edge/face; "Align to selection"; animated view changes; a unified Measure tool replacing the Part measure tools; Quick Measure in the status bar (length, area, distance, angle, radius of the current selection) — [Release notes 1.0](https://reqrefusion.github.io/FreeCAD-Documentation-html/wiki/Release_notes_1.0.html)
- 1.1: SolidWorks and Siemens NX navigation presets; "Rounded Arcball" becomes the default orbit style; Clarify Selection (press G, G or hold the left button) makes the model temporarily transparent and lists nearby objects, faces, edges and vertices to pick from — [Release notes 1.1](https://reqrefusion.github.io/FreeCAD-Documentation-html/wiki/Release_notes_1.1.html)
- 1.1 Transform tool: numeric entry beside dragging; the dragger can be aligned to any element; local or global axes; align to centre of mass. Measure gains auto-save and additive selection — [Release notes 1.1](https://reqrefusion.github.io/FreeCAD-Documentation-html/wiki/Release_notes_1.1.html)
- 26.3: navigation cube gets a home button, drag-to-rotate and double-click-face to centre; drag box selection in the 3D view; double-click no longer selects the whole object; Measure converts units on the fly and shows deltas; a Mass Properties command — [Release notes 26.3](https://reqrefusion.github.io/FreeCAD-Documentation-html/wiki/Release_notes_26.3.html)
- User opinion (February 2026): a FreeCAD contributor calls the pre-26.3 cube "the non-interactive view cube" (sho_hn) — [HN, "FreeCAD" thread, 17 February 2026](https://news.ycombinator.com/item?id=47047010)
- Edit mode on double-click is a global setting (Edit → Edit Mode, since 0.20) with modes Default, Transform, Cutting (documented as used by no object) and Color — [Std UserEditMode](https://reqrefusion.github.io/FreeCAD-Documentation-html/wiki/Std_UserEditMode.html)

**Body, active object and attachment**
- Only one Body is active; activate by double-click or context menu; it is shown in bold with a background colour, and activating it switches workbench. The Tip has a green-circle arrow overlay; an unattached feature has a purple chain-link overlay — [PartDesign Body](https://reqrefusion.github.io/FreeCAD-Documentation-html/wiki/PartDesign_Body.html)
- Body visibility rule: several sketches can show, but only one solid feature at a time — [PartDesign Body](https://reqrefusion.github.io/FreeCAD-Documentation-html/wiki/PartDesign_Body.html)
- Using a Body's inner feature with Part or Draft tools can give "Links go out of the allowed scope" in the Report view — [PartDesign Body](https://reqrefusion.github.io/FreeCAD-Documentation-html/wiki/PartDesign_Body.html)
- Documented confusions: selecting a feature inside the Body rather than the Body ("the selected feature does not represent THE complete solid"); a moved Tip hiding later features; mirroring a subtractive tip giving an "essentially empty" result. New users are told not to mix Part and Part Design "until the ramifications of doing so are understood" — [Part and PartDesign](https://reqrefusion.github.io/FreeCAD-Documentation-html/wiki/Part_and_PartDesign.html)
- Std Part is a separate container "intended to create assemblies" and "not used for modelling", a third concept beside Part workbench and Part Design Body — [PartDesign Body](https://reqrefusion.github.io/FreeCAD-Documentation-html/wiki/PartDesign_Body.html)
- 1.0 renamed the `Support` property to `AttachmentSupport`, so older FreeCAD versions need a conversion macro for files saved in 1.0 — [Release notes 1.0](https://reqrefusion.github.io/FreeCAD-Documentation-html/wiki/Release_notes_1.0.html)
- 1.1 Attachment Editor shows the origin and orientation of the object being attached; 26.3 opens the Attachment dialog on New Sketch unless one planar face or plane is already selected, and adds a "midplane between faces" mode — [Release notes 1.1](https://reqrefusion.github.io/FreeCAD-Documentation-html/wiki/Release_notes_1.1.html); [Release notes 26.3](https://reqrefusion.github.io/FreeCAD-Documentation-html/wiki/Release_notes_26.3.html)
- 1.1's new origin datums mean files saved in 1.1 or later "may break in 1.0 and below" — [Release notes 1.1](https://reqrefusion.github.io/FreeCAD-Documentation-html/wiki/Release_notes_1.1.html)

**How errors surface**
- Thickness failure modes are documented as `BRep_API: command not done.`, `BRep_Tool: no parameter on edge.`, or "silently fails, producing no result and no error message" — [PartDesign Thickness](https://reqrefusion.github.io/FreeCAD-Documentation-html/wiki/PartDesign_Thickness.html)
- The fillet page says FreeCAD "may crash without an explanation" on coincident sharp edges — [PartDesign Fillet](https://reqrefusion.github.io/FreeCAD-Documentation-html/wiki/PartDesign_Fillet.html)
- 26.3 moves fillet and chamfer errors from a popup to the notification area and Report view — [Release notes 26.3](https://reqrefusion.github.io/FreeCAD-Documentation-html/wiki/Release_notes_26.3.html)
- User opinion: "the console solely gave cryptic error messages" (Milpotel, March 2026) — [HN, 1.1 thread](https://news.ycombinator.com/item?id=47521945); "unhelpful python errors when you try to do something" (noncoml, September 2024) — [HN, 1.0 RC thread](https://news.ycombinator.com/item?id=41515101)
- User opinion on the single-solid error: a Reddit commenter said "you have to think like a programmer to deduce from the cryptic message what went wrong" *(search snippet only; the page refused access)* — [r/FreeCAD via mirror](https://reddit.birdcat.cafe/r/FreeCAD/comments/1jxl0nm/cannot_add_a_polar_pattern/mmt9gxg/?context=3)
- Rollback discoverability: "it took me quite a while to figure out rollback is done via right-click->set tip" (IshKebab); reply: "Setting the tip isn't a rollback." (MegaDeKay) — [HN, 17 February 2026](https://news.ycombinator.com/item?id=47047010)
- Undo and solver: a constraint sometimes "takes a ctrl+z and a second attempt at the same action to properly add" (dracotomes) — [HN, 17 February 2026](https://news.ycombinator.com/item?id=47047010)
- Toolbar density: "their legendary five-stacked toolbars" (rcarmo); "the overwhelming number of buttons and hotkeys" (oliwarner); "Just the explosion of menu bar options is a lot" (Rebelgecko) — [HN, 1.1 thread](https://news.ycombinator.com/item?id=47521945)

### Inferences
- **Anti-pattern: hidden modal state.** Active Body, Tip position, active workbench and global edit mode all change what a click does, and each is shown only by a small tree decoration. Most "it did nothing" reports trace back to one of these.
- **Anti-pattern: three things called "part"** (Part workbench, Part Design, Std Part container), documented by the project itself as a source of confusion.
- **Anti-pattern: errors as kernel strings in a log pane**, including the documented case of no message at all. This is the clearest opening for a tool whose rule is that wrong must be loud *and* legible.
- **Anti-pattern: file format drift.** Both 1.0 and 1.1 made files that older versions cannot open cleanly.
- Good recent mechanisms worth studying closely: Clarify Selection (transparency plus pick list), Quick Measure in the status bar, OVP's "typing locks the field, clearing releases it" rule, clickable solver messages, click-the-arrow-to-reverse draggers, safe mode.

### Gaps
- Undo reliability: only anecdote found; no documented statement or statistics. 26.3 removed the preference that let users disable undo.
- Section cut and clip plane tools (Part SectionCut, Std ToggleClipPlane): no page read; no changes listed in the 1.0, 1.1 or 26.3 notes that were read.
- "Recompute failed" wording and red exclamation tree overlays: not confirmed from a readable page, though widely known.

## 4. Roadmap, community, funding and forks

### Takeaway
FreeCAD is volunteer-led and donation-funded at roughly €130–155k a year; Ondsel's 2024 closure removed the only venture-backed UX effort, though its work went upstream. For 2026 the association has explicitly prioritised documentation, testing and a predictable release cycle over UX, while moving to three releases a year under calendar versioning.

### Cited Findings
- 1.0 roadmap goals: TNP mitigation; an integrated assembly workbench with "an intuitive and user-friendly user interface"; a materials system; and initial user experience (first-run wizard, better Start page, discoverability) — [Developers Handbook roadmap](https://freecad.github.io/DevelopersHandbook/roadmap/next)
- The roadmap page concedes "FreeCAD is often criticized as being hard to learn" *(search snippet of the same page)* — [Developers Handbook roadmap](https://freecad.github.io/DevelopersHandbook/roadmap/next)
- 1.1 was released 24 March 2026 per the release notes; the blog post is dated 25 March — [Release notes 1.1](https://reqrefusion.github.io/FreeCAD-Documentation-html/wiki/Release_notes_1.1.html); [FreeCAD blog](https://blog.freecad.org/2026/03/25/freecad-version-1-1-released/)
- 1.1.2 (23 July 2026) is a fixes-only release — [FreeCAD blog](https://blog.freecad.org/2026/07/23/freecad-1-1-2-released/)
- "1.2" was renamed 26.3: three stable releases a year with YY.N versioning (FEP-0003). RC1 was 8 October 2026 and RC2 18 October 2026, final "targeted for November if no blocker remains"; weekly builds are already labelled 27.1.0-dev — [Release notes 26.3](https://reqrefusion.github.io/FreeCAD-Documentation-html/wiki/Release_notes_26.3.html); [FreeCAD releases](https://github.com/FreeCAD/FreeCAD/releases)
- On 11 November 2026 the project blog still described 26.3 as upcoming, with blockers being cleared — [FreeCAD blog](https://blog.freecad.org/)
- 26.3 adapts to Open CASCADE 8 while keeping version 7 compatibility — [Release notes 26.3](https://reqrefusion.github.io/FreeCAD-Documentation-html/wiki/Release_notes_26.3.html)
- FPA finances: 2025 donations about $144k against a $159k target (shortfall attributed to no release in 2025); 31 grants from a €60k budget; five contract roles including an OCCT liaison; maintainers receive €200 a month — [FPA 2025 report and 2026 plan](https://fpa.freecad.org/annualreports/2026.html)
- FPA on UX: hard to measure, a continuing effort with the Design Working Group. The 2026 theme is "doing the shit work" (bugs, documentation, tests, refactoring); the four priorities are documentation, testing, release cycles and making contributing more fun. UX is not listed. 2026 budget about €230k, drawing €80k from reserves — [FPA 2025 report and 2026 plan](https://fpa.freecad.org/annualreports/2026.html)
- The same report notes 2025 "turmoil": long-term developers left and some community members criticised FPA actions — [FPA 2025 report and 2026 plan](https://fpa.freecad.org/annualreports/2026.html)
- Ondsel: the company closed and its Lens service went offline on 22 November 2024 *(search snippet)* — [Ondsel FAQ](https://ondsel.com/faq). Hackaday (12 November 2024): "the business case was not strong enough to attract such commercial partners" — [Hackaday](https://hackaday.com/2024/11/12/the-end-of-ondsel-and-reflecting-on-the-commercial-prospects-for-freecad)
- In comments there, an Ondsel team member said about 150 of the team's pull requests went upstream between May and November 2024 and "I think FreeCAD has never been stronger than today"; another commenter said Ondsel funded the TNP mitigation work — [Hackaday comments](https://hackaday.com/2024/11/12/the-end-of-ondsel-and-reflecting-on-the-commercial-prospects-for-freecad)
- AstoCAD (reported 13 February 2025): a paid-membership "soft fork" rebuilt on current FreeCAD with a Fusion-like interface, led by the developer behind much of FreeCAD's recent Sketcher and Assembly UI; €48 a year standard; source stays open; UI features pushed upstream "after some time" — [Notebookcheck](https://www.notebookcheck.net/AstoCAD-launches-as-new-FreeCAD-paid-membership-to-make-open-source-AutoCAD-alternative-easier-to-use.960255.0.html)
- User opinion on culture: "The entire FreeCAD development philosophy is to not compare FreeCAD with commercial CAD tools" (imtringued); "it has suffered from a certain amount of developer churn and lack of focus" (adiabatichottub) — [HN, 1.1 thread](https://news.ycombinator.com/item?id=47521945). "It leads to 'patchwork software' without a clear vision" (fainpul); "developers seem to really dislike doing frontend work" (obelisk79) — [HN, 17 February 2026](https://news.ycombinator.com/item?id=47047010)

### Inferences
- FreeCAD's improvement rate is real and now on a four-month cadence, but its UX work is grant-by-grant with no owner for the whole experience; the association itself says so indirectly by dropping UX from its 2026 priorities.
- Ondsel's lesson: a nicer skin over FreeCAD did not make a business. AstoCAD is a second, narrower attempt at the same idea; its state in late 2026 is unknown.

### Gaps
- No Design Working Group document could be read (the guessed repository URL returned 404), so its current priority list is unsourced here.
- AstoCAD's status after February 2025 was not found.
- FEP-0003 itself was not read; cadence details come from the release notes page.

## 5. SolveSpace

### Takeaway
SolveSpace is loved for a fast, legible constraint workflow in a tiny program, and limited by its own small NURBS kernel: no solid fillets or chamfers and Booleans that still fail. It is actively maintained (3.2 and 3.3 in 2026, with a browser build), and its maintainer says fillets and chamfers are next.

### Cited Findings
- Features (documented): 2D and 3D sketching with constraints in both; extrude, lathe, helix; Booleans; step-and-repeat; linked-part assemblies with constraints; degrees-of-freedom check; mechanism tracing; exports to DXF, SVG, PDF, STEP, STL, OBJ and G-code — [SolveSpace features](https://solvespace.com/features.pl)
- 3.1: about 8× faster solving of large sketches (Eigen); solver limit raised to 2048 unknowns; exploded view; STL linking — [SolveSpace changelog](https://raw.githubusercontent.com/solvespace/solvespace/master/CHANGELOG.md)
- 3.2 (27 March; year 2026 inferred from context): constraints applied to several entities at once; better difference Booleans; STEP export as solids; optional Qt front end on Linux; experimental web version merged — [SolveSpace releases](https://github.com/solvespace/solvespace/releases); [changelog](https://raw.githubusercontent.com/solvespace/solvespace/master/CHANGELOG.md)
- 3.3 (21 October; year 2026 inferred): many NURBS fixes with a "Significant reduction in red lines, naked edges, and missing surfaces"; solver converges on more valid cases; fixes a 3.2 regression that deleted unsatisfiable constraints; web version multithreaded and hosted at solvespace.com — [SolveSpace releases](https://github.com/solvespace/solvespace/releases)
- Documented limits: "some types of surface intersection are not handled by the current NURBS Booleans"; in triangle-mesh mode "the resulting mesh quality will often be poor" and may not be watertight. Users are told to check with Analyze → Show Naked Edges and to use fewer Booleans (sketch a plate and its hole together) — [SolveSpace known issues](https://solvespace.readthedocs.io/en/latest/issues.html)
- Maintainer statements (about March 2026): "solvespace frequently fails with NURBS boolean operations"; "Chamfers and Fillets are my next major undertaking"; switching to OCCT "has been considered"; named parameters for sketches are planned — [HN, SolveSpace web thread](https://news.ycombinator.com/item?id=47586614); [HN, Dune 3D thread](https://news.ycombinator.com/item?id=47475417)
- Scale: "OCCT is >1M lines of code, and SolveSpace's NURBS kernel is <10k" (jwesthues, original author); the web build "is literally one megabyte of WebAssembly" (ruevs) — [HN, SolveSpace web thread](https://news.ycombinator.com/item?id=47586614)
- Praise (user opinion): "With SolveSpace I've been productive in like 2 hours after launching it the first time" (mordae); "it feels joyous to use" (somat); "The sketcher is amazing and it has a straight forward workflow for laser cutting" (fps-hero); FreeCAD "takes 10× as long to sketch in" (mordae) — [HN, SolveSpace web thread](https://news.ycombinator.com/item?id=47586614)
- Complaints (user opinion): "fundamentally incapable of some pretty rudimentary features" (MrDOS); "my biggest gripe is the modal dialogs that pop when a constraint is deleted" (somat); "why does the rendered in-window text use a really awful pixelated font?" (JoshTriplett) — [HN, SolveSpace web thread](https://news.ycombinator.com/item?id=47586614). "The main things it's missing are shells, fillets, and chamfers" (sakras); "missing fillets and chamfers is kind of a deal-breaker" and "small holes turning into diamonds" (IshKebab) — [HN, 17 February 2026](https://news.ycombinator.com/item?id=47047010)

### Inferences
- SolveSpace shows that makers will forgive a dated look and missing features if the first two hours are productive. Its sketch-anywhere, constrain-in-3D, groups-as-history model is the thing users name.
- Missing fillets is treated as disqualifying for 3D print design even by sympathetic users, so fillet quality is a threshold feature rather than a nicety.

### Gaps
- Release years for 3.2 and 3.3 are inferred (the releases page shows day and month only).
- The text-window "browser" interface and groups model were not described from a primary page read here.

## 6. Dune 3D

### Takeaway
Dune 3D pairs SolveSpace's solver and workflow with Open CASCADE and a GTK 4 interface, aimed squarely at 3D-printed enclosures. Its interaction ideas (spacebar command menu, hover selection, long-click disambiguation, constraint previews, per-group degrees-of-freedom count) are the most copyable in this set; its limits are a single main developer and fillets that live outside the solver.

### Cited Findings
- Self-description: "Dune3D = Solver and workflow from SolveSpace + Open CASCADE + Horizon EDA user interface". FreeCAD "technically does everything I need" but has a "modal sketcher that only works in 2D", no 3D constraints on extrusions, and error-prone references; SolveSpace "gets the workflow part right" but lacks STEP import and fillets/chamfers. Open CASCADE was "the only viable choice" — [Why another 3D CAD](https://docs.dune3d.org/en/latest/why-another-3d-cad.html); [README](https://raw.githubusercontent.com/dune3d/dune3d/main/README.md)
- Releases: 1.0.0 (31 January), 1.1.0 (1 May), 1.2.0 (22 October), 1.3.0 (14 March), 1.4.0 "Einstein" (28 January, latest; years 2024, 2024, 2024, 2025, 2026 inferred) — [Dune 3D releases](https://github.com/dune3d/dune3d/releases)
- 1.4.0: DXF drawing export; clickable view cube replacing "lollipop" axes; constraints movable after creation and convertible to measurements and back; export all bodies as one STEP; array and mirror groups with several source groups — [Dune 3D releases](https://github.com/dune3d/dune3d/releases)
- 1.3.0: pipe, clone and solid-model-operation groups; picture import; curvature combs; context menu for adding constraints with a preview on hover; "Selection menu opens on long click"; shortcuts shown in tooltips and menus — [Dune 3D releases](https://github.com/dune3d/dune3d/releases)
- 1.1.0 and 1.2.0: selection filter; "Canvas turns red when there are solver errors"; action to select under-constrained points; filtering of redundant constraints; a popup listing what a delete removed; a popup when a group cannot be created; body colours; text; loft and revolve groups; linked documents; copy/paste — [Dune 3D releases](https://github.com/dune3d/dune3d/releases)
- Interface (documented): Space opens a searchable menu of every tool and action with its shortcut; hover selection by default (hover then Delete works), switching to click selection on first click, with the mode shown bottom-left; long click or Shift+click lists overlapping items, even inside a tool; hovering a constraint highlights what it constrains; a bar at the bottom shows what keys do in the active tool — [Dune 3D usage](https://docs.dune3d.org/en/latest/usage.html)
- Groups (documented): clicking a group makes it current and hides later groups; the number beside each group is its degrees of freedom; PgUp/PgDn step through history; clipping planes hide parts of the solid; point glyphs differ by type (square endpoints, cross centres, diamond origins) — [Dune 3D usage](https://docs.dune3d.org/en/latest/usage.html)
- Group types: sketch, extrude, lathe, revolve, loft, pipe, linear and polar array, mirror, fillet/chamfer, solid model operation, clone, exploded cluster; about 40 constraint types — [Dune 3D docs index](https://docs.dune3d.org/en/latest/)
- Limit (contributor statement): fillets and chamfers "only exist on the solid model though, so they are not integrated with the solver" (viernullvier) — [HN, Dune 3D thread](https://news.ycombinator.com/item?id=47475417)
- Praise (user opinion, about March 2026): "I found the UI far more approachable in Dune 3D than any other 3D CAD program I've tried" (WillAdams); "I really like the space-key based command access and default shortcuts for all the commands" (nathanmcrae); "Dune3D as a flatpak is about 33mb. FreeCAD is 354mb." (Levitating) — [HN, Dune 3D thread](https://news.ycombinator.com/item?id=47475417)
- Concerns (user opinion): "I don't want to spend too much time on an application maintained mostly by a single developer" (BozeWolf); "Dune3d comes off like a reskin of SolveSpace" (freeopinion); "compiling from source is very difficult" (lutusp); "Would love to see a quick video demo" (raziel2701) — [HN, Dune 3D thread](https://news.ycombinator.com/item?id=47475417)
- The thread drew 236 points and 115 comments — [HN, Dune 3D thread](https://news.ycombinator.com/item?id=47475417)

### Inferences
- Dune 3D is the nearest architectural cousin to a new Open CASCADE-based maker tool, and it reached "more approachable than FreeCAD" with a small feature set and one developer, mostly through interaction design.
- Its red-canvas solver state and "what did my delete remove" popup are cheap, loud-failure mechanisms.
- Its exposure is bus factor and a feature list without shell/thickness, draft, threads or assemblies with joints (none appear in its group list).

### Gaps
- No documented limitations page exists; missing features are inferred from the group-type list.
- Release years are inferred; no later release than 1.4.0 was found.

## 7. User sentiment

### Takeaway
Across 2024–2026 threads the pattern is steady: people respect what FreeCAD can do and its freedom, say 1.0 and 1.1 were large steps, and still describe the first hours as bewildering and the interface as dense and unmemorable. Occasional users forget how to use it between projects, and crashes and cryptic errors remain common complaints.

### Cited Findings

**First-hour and discoverability (user opinion)**
- "new users will always be turned off by the first use experience" (fainpul); "I kept being unable to interpret/remember all the tool icons" (mijoharas); "FreeCAD really wants you to things the 'FreeCAD way'" (burnt_toast); "Spent hours and hours learning how to use it to draw a part." "Next time, couldn't remember how." (kitesay) — [HN, 17 February 2026](https://news.ycombinator.com/item?id=47047010)
- "I use it so rarely that I forget how to use it by the time I need it again" (sgt); "I know what I need to do but don't know the freecad ways" (spacebouy); "I can use the draw tool to create a rectangle but than immediately cannot apply symmetry" (class3shock) — [HN, 1.1 thread, 25 March 2026](https://news.ycombinator.com/item?id=47521945)
- "The UX is the worst I've seen for any software." "Finding any functionality is next to impossible." (Pay08); "the word I would use last to describe the UI is 'discoverable'" (regularfry); "Even selecting things in the UI has sucked." "Getting the constraints to behave is like pulling teeth." (daotoad) — [HN, Dune 3D thread, about March 2026](https://news.ycombinator.com/item?id=47475417)
- Older (September 2024, 1.0 RC): "It takes me 5x the time to do the same thing vs fusion or solidworks" (noncoml); "Every time there is a new major release I try it only to rage quit two hours later" (daghamm); "there are no visual arrows to pull the extrusion along" (imtringued; since addressed by 1.1 draggers) — [HN, 1.0 RC thread](https://news.ycombinator.com/item?id=41515101)

**Crashes, stability, performance (user opinion)**
- "any time I tried a complex model I get performance issues, lock ups and crashes pretty consistently" (fileoffset); "models seem to go over a performance cliff at a certain point" (regularfry) — [HN, 1.1 thread](https://news.ycombinator.com/item?id=47521945)
- "it crashed on me for everything and nothing all at once" (ezst); "I've had a few crashes" (dracotomes); "it's easy to lock up the program for multiple seconds" (burnt_toast); "way too buggy initially, especially on macOS" (snapetom) — [HN, 17 February 2026](https://news.ycombinator.com/item?id=47047010)
- "My main complaint these days is the performance of the geometry engine" (uberduper) — [HN, Dune 3D thread](https://news.ycombinator.com/item?id=47475417)
- Assembly: "when I went to the assembly step it failed horribly" (Milpotel) — [HN, 1.1 thread](https://news.ycombinator.com/item?id=47521945)
- Older (September 2024): "the different, incompatible assembly plugins is why I stopped using FreeCAD a few years ago" (justinclift) — [HN, 1.0 RC thread](https://news.ycombinator.com/item?id=41515101)

**What converts from Fusion say (user opinion)**
- "Fusion does a LOT of stuff for you that FreeCAD doesn't" (dracotomes); "Synchronous editing is simply the best for 3d printing and fast iteration" (mickeyp, on direct editing in commercial tools) — [HN, 17 February 2026](https://news.ycombinator.com/item?id=47047010)
- "I just end up using Fusion 360." (wolvoleo) — [HN, Dune 3D thread](https://news.ycombinator.com/item?id=47475417); "Fusion is very easy to learn." (faangguyindia) — [HN, 1.1 thread](https://news.ycombinator.com/item?id=47521945)
- "no easy reuse of sketches between parts for one"; "refactoring is nightmare stuff" (chopin) — [HN, 1.1 thread](https://news.ycombinator.com/item?id=47521945)
- Blog, 31 May 2026, a ten-year Fusion hobbyist: "FreeCAD 1.1 basically killed Fusion 360 for me"; left because of Autodesk's "relentless threadmill of nerfing features"; was persuaded by Deltahedra videos; "a few hours later, I'm actually kinda liking it already"; first part took "a few hours and two revisions"; expects "a long and winding road" to full productivity; held back for four years by "high switching costs" — [wejn.org](https://wejn.org/2026/05/freecad-1.1-killed-fusion-360-for-me/)
- "After doing the tut I can say that 1.1 is very nice, i can uninstall Fusion and Solid Edge finally :)" (kuratkull) — [HN, 17 February 2026](https://news.ycombinator.com/item?id=47047010)

**What long-time users value (user opinion)**
- "Subscription-based, cloud-based. That's two strikes." (JKCalhoun, on Fusion); "1.0 and 1.1 are monumental improvements over the decades of releases that came before" (cucumber3732842); "Inside an initially off-putting and frustrating UI experience is a really good application trying to get out" (sho_hn) — [HN, 17 February 2026](https://news.ycombinator.com/item?id=47047010)
- "FreeCAD is really the only serious contender for CAD on Linux." "I love how everything is hackable via Python APIs." (eblanshey); "its free and local so can't complain to much" (briandw); "my skills are the limit, and not the software" (mauvehaus) — [HN, 1.1 thread](https://news.ycombinator.com/item?id=47521945)
- "Personally I value 'Freedom' so I will continue to use it despite the difficulties" (bmurphy1976); "it's basically the exact same workflow as SolidWorks" (mitthrowaway2); "discovered that v1.1 is different … 95% as good as Solidworks" (mft_); "on-canvas gizmos that at times actually are easier to use than e.g. the Fusion ones" (sho_hn); "I think it's close to having its own Blender/KiCAD moment" (sho_hn) — [HN, Dune 3D thread](https://news.ycombinator.com/item?id=47475417)
- Counter-view: "it is still one of the worst, most counter-intuitive pieces of 3D software I've ever used" (rcarmo, February 2026) — [HN, 17 February 2026](https://news.ycombinator.com/item?id=47047010); "The problem with FreeCAD … is that it's a 'just two more weeks and it'll be great' solution" (Deep-States) — same thread
- Unmet demand: "I am still waiting for a better product which is also free and opensource" (faangguyindia) — [HN, 1.1 thread](https://news.ycombinator.com/item?id=47521945)
- Learning aids: users report leaning on video tutorials for hours and on LLMs as a guide (JKCalhoun) — [HN, 17 February 2026](https://news.ycombinator.com/item?id=47047010)
- 3D printing forum, undated *(search snippet only)*: FreeCAD called "the most user unfriendly interface" compared with Fusion 360 and Onshape, while a ten-year user argued many crashes come from doing operations in an order FreeCAD cannot handle — [Bambu Lab forum](https://forum.bambulab.com/t/first-time-user-best-cad-software-is/90374?page=3)

### Inferences
- The most repeated complaint is not a missing feature but **re-learnability**: hobbyists use CAD in bursts and FreeCAD does not let them pick it back up. Icon-only toolbars, hidden state and "the FreeCAD way" all feed this.
- Switching triggers are external (Autodesk reducing the free tier, subscriptions, cloud dependence, Linux). Retention is decided in the first few hours and by tutorial quality; Deltahedra and similar channels are doing onboarding the product does not.
- Sentiment moved measurably after 1.1: positive comments cite previews, draggers and 1.1 by name. A competitor cannot assume FreeCAD stays as awkward as it was in 2024.
- "Fusion does a lot for you" and the rectangle-symmetry complaint point at inferred intent (auto-constraints, sketch regions, automatic projection) as what converts miss most.

### Gaps
- **Reddit (r/FreeCAD, r/3Dprinting, r/functionalprint, r/cad) could not be accessed at all**; no dated Reddit quotes are included. This is the largest hole in the sentiment evidence.
- YouTube comment sentiment (MangoJelly, Deltahedra, Maker Tales) was not gathered; only the blog reference to Deltahedra videos as a conversion aid.
- The FreeCAD forum is behind the same bot wall as the wiki and was not read.
- Hacker News skews towards programmers and Linux users; it under-represents non-technical makers.

## 8. Open CASCADE kernel limits users hit regardless of interface

### Takeaway
Fillets, chamfers, thickness/offset and large patterns are where Open CASCADE fails or slows, and FreeCAD passes those failures through as raw strings, silence or crashes. A fix for one long-standing fillet case was merged upstream in August 2026 for OCCT 8.1, so this ground is shifting.

### Cited Findings
- Fillet: cannot consume an adjacent face (a 10 mm cube cannot take a 10 mm radius); the kernel "sometimes struggles with coincident sharp edges" and FreeCAD "may crash without an explanation"; first advice is a smaller radius — [PartDesign Fillet](https://reqrefusion.github.io/FreeCAD-Documentation-html/wiki/PartDesign_Fillet.html)
- OCCT issue #172 "Fillet can not round a face" (opened 29 November 2024): when adjacent fillets meet and the face between them reaches zero width, OCCT fails with "BRep_API: command not done" (a 10 mm box takes 4 mm fillets but not 5 mm); the reporter says the same bug stood in the old tracker for about ten years; also affects chamfers. Fix merged 9 August 2026 for OCCT 8.1.0 — [OCCT issue #172](https://github.com/Open-Cascade-SAS/OCCT/issues/172)
- Thickness: "may fail" on complex shapes; errors `BRep_API: command not done.` and `BRep_Tool: no parameter on edge.`, or no result and no message; the Intersection option relies on "an incomplete OpenCASCADE method" and is not recommended; Pipe mode was listed but never implemented until hidden in 26.3 — [PartDesign Thickness](https://reqrefusion.github.io/FreeCAD-Documentation-html/wiki/PartDesign_Thickness.html)
- Fillet on a mirrored additive pipe fails; commenters suggest a simple copy plus Part Fillet and conclude it is a kernel limit; another thread says a vertex where three edges meet is hard to fillet *(search snippets only)* — [r/FreeCAD via mirror](https://redlib.astrial.org/r/FreeCAD/comments/1k26mcd/unable_to_add_fillet_to_a_mirrored_element)
- Older tracker entries *(search snippets only)*: fillet/chamfer failing after resizing a cube, with the maintainer saying the fix belongs upstream — [FreeCAD tracker 2110](https://tracker.freecad.org/view.php?id=2110); thickness failure tagged as upstream OCC bug — [FreeCAD tracker 3670](https://tracker.freecad.org/view.php?id=3670)
- Patterns: Part Design transformation features are "extremely slow when the number of occurrences is high" (filed against 0.17) *(search snippet only)* — [FreeCAD tracker 3600](https://tracker.freecad.org/view.php?id=3600); a user's 2025 profiling found the time is in a single call into Open CASCADE *(search snippet only)* — [incoherency.co.uk](https://incoherency.co.uk/notes/20250218.html)
- Modelled threads are documented as heavy enough to "increase recomputation time significantly" — [PartDesign Hole](https://reqrefusion.github.io/FreeCAD-Documentation-html/wiki/PartDesign_Hole.html)
- Lofts (older, September 2024): "frequently generating bizarre shapes due to numerical issues when trying to do things like complex lofts" (mafm) — [HN, 1.0 RC thread](https://news.ycombinator.com/item?id=41515101)
- User opinion on the ceiling: "FreeCAD's geometry is hard limited by what OpenCASCADE can do" (dgroshev); "OCC will fail on cases that Parasolid handles without complaint" and "Fillets and chamfers are a good example. They seem simple but are geometrically non-trivial" (tda) — [HN, 17 February 2026](https://news.ycombinator.com/item?id=47047010)
- Counter-opinion: "The vast majority of problems are in the UI" (imtringued) — [HN, 1.1 thread](https://news.ycombinator.com/item?id=47521945); even Fusion "doesn't seem to handle them well" on some fillets (dgroshev) — [HN, Dune 3D thread](https://news.ycombinator.com/item?id=47475417)
- The same error string appears in CadQuery reports, confirming the shared-kernel origin *(search snippet only)* — [CadQuery issue #1553](https://www.github.com/CadQuery/cadquery/issues/1553)
- FreeCAD's association now funds an "OCCT Liaison" contract role — [FPA 2025 report](https://fpa.freecad.org/annualreports/2026.html)

### Inferences
- Any Open CASCADE-derived tool inherits these cases. The differentiator available is presentation: catch the failure, say which edge or face caused it and what to try (smaller radius, different order), never crash, never return nothing silently.
- Test cases worth owning: fillet radius equal to half the face width; three fillets meeting at a vertex; fillet across a mirror seam or swept pipe; shell of a filleted or drafted body; shell with inward thickness above the smallest feature; a pattern of 100+ instances; modelled threads.
- Dune 3D's choice to advertise fillets and chamfers at the top of its README, and SolveSpace's maintainer dreading "corners where 3 fillets meet", show how much weight makers put on this one operation.

### Gaps
- No quantitative failure rates or benchmarks were found.
- Whether FreeCAD 26.3 ships with an OCCT containing the August 2026 fillet fix is not established (26.3 supports OCCT 7 and 8; the fix targets 8.1.0).
- Boolean robustness in FreeCAD specifically: only general remarks found, no sourced reproducible cases.

## 9. What these tools get right, and what not to do

### Takeaway
The things to copy are mostly small, legible mechanisms (clickable solver status, a command menu on Space, disambiguation pick lists, typed values that lock a field, visible degrees of freedom per step); the things to avoid are FreeCAD's hidden modes, overlapping concepts and unreadable failures.

### Cited Findings
- Clickable solver status that selects the offending or free elements — [Sketcher Dialog](https://reqrefusion.github.io/FreeCAD-Documentation-html/wiki/Sketcher_Dialog.html)
- Typed value locks the field, clearing releases it, Tab cycles — [Release notes 1.1](https://reqrefusion.github.io/FreeCAD-Documentation-html/wiki/Release_notes_1.1.html)
- Transparent add/remove previews and draggers whose arrow reverses on click — [Release notes 1.1](https://reqrefusion.github.io/FreeCAD-Documentation-html/wiki/Release_notes_1.1.html); [Release notes 26.3](https://reqrefusion.github.io/FreeCAD-Documentation-html/wiki/Release_notes_26.3.html)
- Clarify Selection: transparency plus a typed pick list — [Release notes 1.1](https://reqrefusion.github.io/FreeCAD-Documentation-html/wiki/Release_notes_1.1.html)
- Quick Measure in the status bar from the bare selection — [Release notes 1.0](https://reqrefusion.github.io/FreeCAD-Documentation-html/wiki/Release_notes_1.0.html)
- Safe mode restart; preference search — [Release notes 1.0](https://reqrefusion.github.io/FreeCAD-Documentation-html/wiki/Release_notes_1.0.html); [Release notes 1.1](https://reqrefusion.github.io/FreeCAD-Documentation-html/wiki/Release_notes_1.1.html)
- Typed, named parameter sets creatable from the expression field — [Std VarSet](https://reqrefusion.github.io/FreeCAD-Documentation-html/wiki/Std_VarSet.html)
- "First, do no harm": flag a broken reference rather than guess — [Topological naming problem](https://reqrefusion.github.io/FreeCAD-Documentation-html/wiki/Topological_naming_problem.html)
- Dune 3D: Space menu listing every action with its shortcut; hover-then-act selection; long-click pick list that works inside tools; constraint preview on hover; red canvas on solver error; per-group degrees-of-freedom number; popup listing what a delete removed; key hints bar — [Dune 3D usage](https://docs.dune3d.org/en/latest/usage.html); [Dune 3D releases](https://github.com/dune3d/dune3d/releases)
- SolveSpace: productive "in like 2 hours"; one megabyte in the browser with local storage only ("We don't want your data") — [HN, SolveSpace web thread](https://news.ycombinator.com/item?id=47586614)
- FreeCAD's durable strengths per users: offline, free, Linux, Python-scriptable, STEP in and out, addons for maker needs (Gridfinity) — [HN, 1.1 thread](https://news.ycombinator.com/item?id=47521945); [wejn.org](https://wejn.org/2026/05/freecad-1.1-killed-fusion-360-for-me/)
- Anti-patterns with sources: silent failure and crash-without-explanation — [PartDesign Thickness](https://reqrefusion.github.io/FreeCAD-Documentation-html/wiki/PartDesign_Thickness.html), [PartDesign Fillet](https://reqrefusion.github.io/FreeCAD-Documentation-html/wiki/PartDesign_Fillet.html); documented-as-broken filters and listed-but-unimplemented modes — [Sketcher Dialog](https://reqrefusion.github.io/FreeCAD-Documentation-html/wiki/Sketcher_Dialog.html), [PartDesign Thickness](https://reqrefusion.github.io/FreeCAD-Documentation-html/wiki/PartDesign_Thickness.html); deleting a broken reference destroys its constraints — [FreeCAD issue #27546](https://github.com/FreeCAD/FreeCAD/issues/27546); rollback hidden behind "Set Tip" — [HN, 17 February 2026](https://news.ycombinator.com/item?id=47047010); modal dialog on constraint deletion (SolveSpace) — [HN, SolveSpace web thread](https://news.ycombinator.com/item?id=47586614); a solver that deleted unsatisfiable constraints (SolveSpace 3.2 regression) — [SolveSpace releases](https://github.com/solvespace/solvespace/releases)

### Inferences
- Copy list, in rough order of value for makers: (1) legible, actionable failure messages; (2) a searchable command menu with shortcuts shown; (3) pick-list disambiguation; (4) in-view numeric entry with the lock-on-type rule; (5) previews and draggers; (6) solver state always visible and clickable; (7) history you step through with later steps hidden; (8) status-bar measurement; (9) safe mode.
- Avoid list: workbench-style mode switching for core modelling; any state that changes click behaviour without a prominent indicator; more than one concept per everyday word; shipping options that do nothing; file changes that older versions cannot open without saying so; tutorials as the only route to competence.
- A small tool can win approval on approachability alone (Dune 3D), but lack of fillets, shells or a second maintainer is named as a reason not to invest time. Breadth thresholds for 3D print design appear to be: fillet, chamfer, shell, STEP import/export, text, patterns, threads.

### Gaps
- No controlled usability study of any of the three tools was found; the copy and avoid lists rest on documentation and self-selected commentary.
