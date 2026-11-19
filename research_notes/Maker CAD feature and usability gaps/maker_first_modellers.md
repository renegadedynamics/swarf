# Maker-first and "easy" 3D modellers (state as of November 2026)

Reading notes for the report writer:

- **Source quality tags.** `[fetched]` means the page was retrieved and read during this research. `[snippet]` means the claim comes only from a search-result summary of that page (the page itself was blocked, 403/404, or not retrieved); treat these as leads, not verified facts.
- **Quotes.** Short quotes were extracted from fetched pages by an automated page reader. They are believed verbatim but should be spot-checked against the URL before being published as direct quotations.
- **Reddit was not reachable.** The fetch tool refuses reddit.com and web search returned no Reddit threads despite several targeted queries. Sentiment below comes from Hacker News, the Bambu Lab forum, the Shapr3D forum, Hackaday comments, Lemmy, the App Store, G2/Capterra snippets and one hobby forum relay of a Reddit ranking. This is the largest gap in these notes.
- **Dates.** Anything older than 2025 is marked with its date. Hacker News pages show relative dates only; absolute dates given for those threads are estimates.

---

## 1. Tinkercad: why beginners succeed in minutes, where the ceiling is, and what graduates need

### Takeaway
Tinkercad's ease comes from a tiny vocabulary (drag a primitive, resize with handles, mark it "hole", group) plus a handful of placement helpers (workplane-on-face, align, ruler, snap grid, Cruise, duplicate-and-repeat); nothing needs sketch constraints or a feature tree. The ceiling is hit at exactly one repeatable point, fillets/chamfers and anything needing real edges or later edits, and graduates then describe hitting "a wall" in Fusion, Onshape, FreeCAD or OpenSCAD; several say outright that no tool exists in the middle.

### Cited Findings

**How the interface works (documented)**
- Place a shape by picking it in the right-hand Basic Shapes panel and clicking on the workplane. Resize with on-object handles: white corner squares change length and width, black squares move one edge, a white square on the top face changes height; a straight arrow on top lifts the shape off the workplane; "bent arrows" rotate about each axis. Rotation snaps to 22.5 degree steps while the cursor is inside the rotation ring and to whole degrees outside it (two snap granularities from one gesture, chosen by cursor distance). A shape panel shows typed fields for length/width/height and shape-specific parameters such as Sides, Radius (edge rounding on that primitive only) and Steps. (Article dated 21 June 2017; core behaviour is unchanged but verify details.) — [MatterHackers, fetched](https://www.matterhackers.com/articles/how-to-use-tinkercad-3d-modeling-software)
- Booleans are expressed as a property plus grouping, not as a "boolean tool": set a shape to "Hole", then Group; "Group will take all objects that are selected and make them one"; Ungroup reverses one group at a time, which is the whole of Tinkercad's "history". — [MatterHackers, fetched, 2017](https://www.matterhackers.com/articles/how-to-use-tinkercad-3d-modeling-software)
- Workplane tool: press W or click the icon, then click any face of any shape and "a new orange workplane will stick to that surface"; new shapes then drop onto that face. The ruler shows a selected shape's dimensions and offsets from a chosen point and the values can be typed. The snap grid value (for example 1 mm) sits at the bottom right and is changed there. — [search summary of All3DP and school guides, snippet](https://all3dp.com/2/tinkercad-tutorial-easy-beginners/)
- Align: select shapes, click Align, then click one of the on-canvas handle dots to align to min/centre/max on each axis. — [search summary of All3DP tutorial, snippet](https://all3dp.com/2/tinkercad-tutorial-easy-beginners/)
- Official shortcut sheet lists "Cruise tool: C" and "Duplicate, repeat duplicate: Ctrl + D". — [Tinkercad keyboard shortcuts PDF, snippet](https://images.tinkercad.com/jl5ii4oqrdmc/24W19aTK6wTT0YydFO3xZd/ffda269b296a25b9ce3b8a19e65bf571/Tinkercad_keyboard_shortcuts_1_up.pdf)
- Duplicate-and-repeat is a pattern tool with no dialog: duplicate, transform the copy (move and/or rotate), then press Ctrl+D again and each new copy repeats the same transform ("a 3rd cube spaced the exact same distance as you moved the 2nd cube"); rotate 10 degrees and repeat to make a circular array. — [Packt, Taking Tinkercad to the Next Level, snippet](https://packtpub.com/en-cl/product/taking-tinkercad-to-the-next-level-9781835468005/chapter/chapter-7-tools-to-manipulate-and-pattern-multi-part-designs-9/section/summary-ch09lvl1sec48); [Instructables, snippet](https://instructables.com/Tinkercad-Easy-to-Circle-Array)
- Cruise slides a shape along another shape's surface so it sits on it. — [third-party guide via search, snippet](https://scil-wiki.su.edu/books/3d-modeling/page/tinkercad)
- Export: choose "Everything in the design" or "Selected shapes", then STL, OBJ, or SVG for laser cutting. — [MatterHackers, fetched, 2017](https://www.matterhackers.com/articles/how-to-use-tinkercad-3d-modeling-software)

**Recent additions (2025)**
- Sketch workspace added January 2025; All3DP says "the workspace doesn't have the complexity you'll find in professional CAD products". — [All3DP, fetched, 29 Jan 2025](https://all3dp.com/4/tinkercad-broadens-design-capabilities-with-sketch-workspace/)
- A revolve-sketch function was reported in October 2025, and the build volume grew from 1000 to 2000 units per side. — [All3DP, snippet](https://all3dp.com/6/tinkercad-continues-to-evolve-adds-a-new-revolve-sketch-function/); [All3DP, snippet](https://all3dp.com/6/new-tinkercad-update-lets-you-design-big/)
- November 2025: "intersect group" (keep only the overlap) and a "smooth curves" sketch tool alongside line and Bezier tools; Hackaday still calls it "still a pretty basic tool". — [Hackaday, fetched, 18 Nov 2025](https://hackaday.com/2025/11/18/a-quick-primer-on-tinkercads-new-features)
- A grouping update added a "bundle group". — [All3DP, snippet](https://all3dp.com/4/tinkercad-updates-change-export-behavior-adds-group-tools/)

**The ceiling (user opinion unless stated)**
- "Tinkercad is incredibly frustrating just at the point where fillets/chamfers/bevels come in." (Thinkerer, Hackaday comment, 18 Nov 2025). Another commenter argues the omission is deliberate to push users to a Fusion subscription; another points to the third-party "MetaFillet" shape generator as the workaround. — [Hackaday comments, fetched](https://hackaday.com/2025/11/18/a-quick-primer-on-tinkercads-new-features)
- Browser-only is itself a complaint: "Why not just us a native application then and remove the handicap that is the browser?" (NIK282000, 19 Nov 2025) and a request for an offline build (rthju6y5et, 19 Nov 2025). — [Hackaday comments, fetched](https://hackaday.com/2025/11/18/a-quick-primer-on-tinkercads-new-features)
- Curves are faceted because of a 64-side limit on round shapes. — [Bambu Lab forum, snippet](https://forum.bambulab.com/t/smooth-circles/62638/5)
- No evidence was found that native fillets/chamfers on arbitrary edges had been added by November 2026. — [Hackaday, fetched, Nov 2025](https://hackaday.com/2025/11/18/a-quick-primer-on-tinkercads-new-features)
- Counter-view: some never leave. "I've been getting by for years with tinkercad." (nolroz, HN, about July 2025). — [Hacker News, fetched](https://news.ycombinator.com/item?id=44576765)
- G2 reviewers rate Tinkercad 9.3 for ease of use against Fusion's 8.5. — [G2 comparison, snippet](https://www.g2.com/compare/autodesk-fusion-vs-tinkercad)

**The graduating journey**
- "Anytime I try to jump into Fusion or FreeCAD I immediately hit a wall" (jonpurdy, a Tinkercad user who finds it "fine" but missing chamfers and fillets; HN, about April 2026). — [Hacker News, fetched](https://news.ycombinator.com/item?id=47586614)
- "it doesn't seem that a CAD software with a complexity intermediate between tinkerCAD and FreeCAD" exists (poulpy123, same thread). — [Hacker News, fetched](https://news.ycombinator.com/item?id=47586614)
- A Lemmy poster with IT skills started in Tinkercad (lacking fillets), then tried Onshape, OpenSCAD and Fusion 360 and found all three a "steep hill to climb"; the accepted answer was Fusion plus a tutorial playlist, with the advice "the biggest lightbulb moment I had was really getting in the mindset of how parametric cad works" (bigredgiraffe). Thread about 2023. — [Lemmy 3DPrinting, fetched](https://lemmy.nekusoul.de/post/133998)
- A Bambu forum poster went Tinkercad, then OpenSCAD ("tediously slow, with a lot of trial and error"; "I often find myself failing to see designs through"), then an hour of Blender; replies mostly said Fusion (4 of 7), with warnings that "the free license becomes more limited every year". June 2024. — [Bambu Lab forum, fetched](https://forum.bambulab.com/t/advice-needed-my-3d-design-journey/78989)
- "TinkerCAD is like training wheels for learning to ride a bike." (Olias, Bambu forum, 3 Aug 2024). — [Bambu Lab forum, fetched](https://forum.bambulab.com/t/first-time-user-best-cad-software-is/90374?page=2)
- Autodesk's own path is a "Send to Fusion" function and a "level up from Tinkercad to Fusion 360" guide. — [Autodesk forum thread, snippet](https://forums.autodesk.com/t5/autodesk-technology-managers/autodesk-tinkercad-suggestions/td-p/11498905)

### Inferences
- The things that make Tinkercad work are all "no new concept" moves: a boolean is a colour/property of a shape, a pattern is "do that again", a sketch plane is "click the face". A next-step tool can keep each of these as a first-class gesture while backing them with real B-rep edges.
- The single most reliable trigger for leaving is wanting to round or chamfer an existing edge. A tool that lets a Tinkercad-style user select an edge and drag a fillet, without first learning sketches and constraints, removes the first wall.
- The second wall is conceptual, not mechanical: the "parametric mindset". Graduates do not fail for lack of features; they fail before the first extrude. Catching them means letting primitives-and-booleans modelling continue to work, and introducing sketches and history as optional depth.
- Local/offline operation is a differentiator against Tinkercad in its own right (two separate Hackaday commenters ask for it).

### Gaps
- Could not retrieve official Tinkercad documentation or blog pages for Codeblocks, Sim Lab, shape generators, or in-app guided lessons; no sourced findings on how Tinkercad's onboarding lessons work or on Codeblocks/Sim Lab usage by makers. (Background knowledge, unsourced: Codeblocks is a block-programming workspace and Sim Lab a physics sandbox; both exist but nothing here verifies their 2026 state.)
- No r/Tinkercad threads could be read, so there is no tally of where graduates actually go in 2025–2026.
- The 64-side limit and the "v shows hidden shapes as ghosts" shortcut (reported as a 2026 addition in a search summary, source page unidentified) were not verified on official pages.

---

## 2. Shapr3D: adaptive UI, direct manipulation, history, pricing and sentiment

### Takeaway
Shapr3D's claim to "most intuitive CAD" rests on selection-first modelling: select geometry and the relevant tools and drag handles appear, with history recorded silently behind direct edits. In September 2026 it unified tool options into "Parameter Cards" (canvas controls first, full card on demand, tap empty canvas to confirm). Users consistently praise the feel and consistently resent the price: the free tier is two projects with low-resolution STL/3MF only, and Pro is about $299 a year.

### Cited Findings

**Adaptive UI and direct manipulation (documented)**
- "Whenever you select any part of your 3D design, the app will instantly adjust the modeling menu to show you the tools and functions that you can use for that selection." Selection types named: faces, bodies, edges, sketch fillings, hidden items, construction axes and planes. Tapping empty space resets the menu. Shapr3D claimed it speeds modelling "by up to 20%". Announcement dated 10 June 2020. — [Shapr3D forum announcement, fetched](https://discourse.shapr3d.com/t/ipad-adaptive-ui-the-key-to-quick-streamlined-modeling/7942)
- Current product page: "The adaptive toolbar recommends your next move — select a sketch profile, and the Extrude tool becomes active"; selecting an edge offers Chamfer or Fillet; clicking a face suggests Offset; the interface "predicts which tool you need based on what you select". — [Shapr3D product page, fetched](https://www.shapr3d.com/product/3d-modeling)
- One drag, two tools, chosen by direction: "Angle or round edges by dragging arrows toward or away from the body." — [Shapr3D product page, fetched](https://www.shapr3d.com/product/3d-modeling)
- Help centre: selecting a face makes Offset Face active, selecting a sketch profile makes Extrude active; many adaptive tools "can be completed without selecting Done" by selecting an empty area of the grid; items can be pre-selected before choosing a tool. — [Shapr3D help centre, snippet](https://support.shapr3d.com/hc/en-us/articles/7873882619548); [Extrude with Adaptive UI, snippet](https://support.shapr3d.com/hc/en-us/articles/13079186051996)
- The Offset Face gizmo shows the resulting radius when the face is a cylinder or hole (the handle reports the quantity the user cares about, not the raw offset). April 2024. — [Shapr3D release thread, fetched](https://discourse.shapr3d.com/t/5-590-history-based-parametric-modeling-is-here/31108)
- The May 2023 UI refresh kept the adaptive UI "at the core of Shapr3D", moved Section view and Isolate out of hiding to "new, prominent places" in the toolbar, and added a Project sidebar; the stated reason was that the UI was "still most heavily optimized for touch" after desktop versions launched. — [Shapr3D blog, fetched, 24 May 2023](https://www.shapr3d.com/blog/refreshing-the-shapr3d-user-interface)
- Platforms: iPadOS, iOS, macOS, Windows, visionOS, "fully supported on Wacom tablets", native apps with offline access and cloud sync. No Linux and no browser version are listed. — [Shapr3D product page, fetched](https://www.shapr3d.com/product/3d-modeling); [pricing page, fetched](https://www.shapr3d.com/pricing)

**Parameter Cards (28 September 2026, rolling out gradually)**
- "Activate a tool and you get the essential parameters as canvas controls automatically." "Click the tool icon again to open its card and get every parameter, right where you're working." — [Shapr3D, fetched](https://www.shapr3d.com/content-library/how-parameter-cards-will-help-you-design-better)
- The card is draggable anywhere; the user chooses whether it opens never, on tool start, on history edit, or both. To finish: "tap the empty canvas. That's it." — [Shapr3D, fetched](https://www.shapr3d.com/content-library/how-parameter-cards-will-help-you-design-better)
- Icon-based segmented controls in Extrude, Revolve, Fillet, Chamfer, Offset Edge and Scale; numeric fields scrub by dragging or use +/- buttons; pressing a tool's shortcut again cycles its options (for example Extrude single-sided/symmetric); tools remember the last settings; the card lists the full selection set and a new selection adds to it. — [Shapr3D, fetched](https://www.shapr3d.com/content-library/how-parameter-cards-will-help-you-design-better)
- Shapr3D's own diagnosis of its earlier design: "Every tool in Shapr3D used to have its own logic"; the goal now is "Learn it once, and it works everywhere", and "Every parameter gets saved to history" so reopening a step shows the same card. — [Shapr3D, fetched](https://www.shapr3d.com/content-library/how-parameter-cards-will-help-you-design-better)

**History-Based Parametric Modeling**
- Left beta in version 5.590 on 15 April 2024. A History button at top right opens the list; "Each feature addition and definition you make is recorded as a step"; direct edits are recorded too ("Each of these modeling moves will show up as a history step at the bottom of your history"); "The basic interactions of Shapr3D don't change at all." — [Shapr3D blog, fetched, 15 Apr 2024](https://www.shapr3d.com/blog/shapr3d-history-based-parametric-modeling)
- Selection filters history as well as tools: "Your selection filters down not only the tools but also the history steps related to that selection." — [Shapr3D blog, fetched](https://www.shapr3d.com/blog/shapr3d-history-based-parametric-modeling)
- Breakage: when a reference, constraint or ordering breaks, "the app will let you know" with instructions; sketch steps gained a "Projection" parameter to repair broken projections. — [Shapr3D blog, fetched](https://www.shapr3d.com/blog/shapr3d-history-based-parametric-modeling); [release thread, fetched](https://discourse.shapr3d.com/t/5-590-history-based-parametric-modeling-is-here/31108)
- History cannot be switched off: "There's no way to downgrade or turn off the new functionality." (staff reply, 15 Apr 2024). — [Shapr3D forum, fetched](https://discourse.shapr3d.com/t/5-590-history-based-parametric-modeling-is-here/31108)
- Variables with expressions arrived in 5.800 (18 February 2025); 26.0 (21 January 2026) added Sweep scale/orientation/twist controls in the History sidebar. — [Shapr3D release updates, snippet](https://support.shapr3d.com/hc/en-us/articles/7770045712540)

**Pricing and free-tier limits (November 2026)**
- Basic (free): up to 2 projects; import XT, STEP, IGES, DWG, STL; export "Basic resolution 3MF, STL" only; drawings trial-only. Pro: $299 per editor per year billed annually (14-day trial); adds high-resolution 3MF/STL plus XT, STEP, IGES export, drawings and visualisation. Enterprise: contact sales. — [Shapr3D pricing page, fetched](https://www.shapr3d.com/pricing)
- Conflict: the same page's FAQ refers to "Free, Solo, and Studio" tiers; the App Store lists in-app purchases of Solo $32.99/$249.99, Pro $37.99/$299.99 and Business $59.99/$499.99; an aggregator lists Solo at $20.83/month and Studio at $37.50/month. Tier names appear to be mid-change; check before quoting. — [pricing page, fetched](https://www.shapr3d.com/pricing); [App Store, fetched](https://apps.apple.com/us/app/shapr3d-cad-modeling/id1091675654); [PricingSaaS, snippet](https://pricingsaas.com/companies/shapr3d)

**What users say (opinion)**
- Praise: "so intuitive, easy, and fast" (3Dzzy, 1 Jan 2026); "the most intuitive and polished CAD modeling software out there" (ilp23, 9 Jul 2026); "Shapr3D is often the first tool that feels right" (SuchyRAWR, 2 Jan 2026); "the best 3D modelling software for the iPad" (MrKodama, 5 Jan 2026). — [Shapr3D forum, fetched](https://discourse.shapr3d.com/t/about-pricing/40081)
- Early reaction to the adaptive UI: "The feeling is to be 'closer' to the work at hand, less distracted" (rotalumis, 11 Jun 2020). — [Shapr3D forum, fetched](https://discourse.shapr3d.com/t/ipad-adaptive-ui-the-key-to-quick-streamlined-modeling/7942)
- Price: "I'm willing to pay, but 300€ a year for a hobby is a lot to ask"; the free tier is "nothing more than a very good demo" (3Dzzy, 1 Jan 2026); wants to "export high quality STL Files without selling a kidney" (JoshB, 4 Jan 2026). Hobbyists in the thread name $10/month, £15/month or half of Pro as what they would pay, for modelling and STL export without cloud, rendering or collaboration. — [Shapr3D forum, fetched](https://discourse.shapr3d.com/t/about-pricing/40081)
- Free-tier export quality: the options "preclude using…circles" and the poster regrets not knowing "how useless shapr files would be" (_sans, 9 May 2026). — [Shapr3D forum, fetched](https://discourse.shapr3d.com/t/about-pricing/40081)
- App Store: 4.7/5 from 34K ratings. "There needs to be a pricing option between the severely limited crappy free version and the $239/annual price." (Bad Kitty, 16 May 2021; older price). — [App Store, fetched](https://apps.apple.com/us/app/shapr3d-cad-modeling/id1091675654)
- History rollout complaints (April 2024): "How can I turn off the History or downgrade?" (shape-it); "the immediate, basic functionality has changed, and I can't get past the first operation" and "deleting the sketches then deletes the subtraction" (jb7); "The parametric modeling does more harm than good for my workflow." (luiscrsousa). Counter: "a fantastic job of adding new functionality with minimal changes to older workflows" (Steve). — [Shapr3D forum, fetched](https://discourse.shapr3d.com/t/5-590-history-based-parametric-modeling-is-here/31108)
- Chaining gap reported by a user: after extruding a face the UI did not offer chamfer until they deselected all and reselected the faces (undated thread). — [Shapr3D forum, snippet](https://discourse.shapr3d.com/t/new-user-interface-not-stringing-commands/8286)
- Review sites: cost is the most repeated criticism ("300 euros per year is simply too expensive for private individuals"); some say it "cannot compete with more advanced modelling programs" for detailed work. — [G2, snippet](https://www.g2.com/products/shapr3d/reviews); [Software Advice, snippet](https://www.softwareadvice.com/product/463843-Shapr3D/reviews/)

### Inferences
- Copyable pattern: selection is the command line. Geometry type plus drag direction is enough to disambiguate the common operations (profile to extrude, face to offset, edge inward/outward to fillet/chamfer) with no toolbar visit.
- Copyable pattern: two-level disclosure of options (canvas controls by default, full card on a second press) and one universal confirm gesture (click empty space). Shapr3D only reached per-tool consistency in late 2026 and described the previous per-tool logic as a learning cost; a new tool can start consistent.
- Copyable pattern: history that is always recording but never demanded, filtered by the current selection.
- Anti-pattern: bolting dependencies onto a direct modeller surprised existing users (deleting a sketch now deletes the cut that used it; projections became locked). The dependency a step has on a sketch needs to be visible before the user deletes it.
- The market gap is explicit: users who love the interaction model and will not pay $299 a year, or who are on Linux, have nowhere to go. Export fidelity as the paywall is the most resented restriction.

### Gaps
- The Shapr3D help centre returned 403, so the full selection-to-tool mapping, on-canvas dimension badges, automatic sketch constraints, Apple Pencil gestures, and exactly how a broken step is displayed in the History sidebar could not be documented from primary pages.
- No r/Shapr3D threads could be read.
- Whether Parameter Cards had reached all users by November 2026 is unknown (the announcement describes a staged rollout).
- Precise polygon limits of "basic resolution" export were not found.

---

## 3. Plasticity: direct NURBS modelling, hotkeys, and whether history has arrived

### Takeaway
Plasticity remains a history-free direct modeller as of 2026.2 (October 2026): the new Studio-only "Constraint System" keeps surface/curve continuity relationships alive during a session but is not saved with the file, and there is no feature tree or editable dimensioned sketch. Makers who use it for printing value speed, a perpetual licence and keyboard-first flow, and accept redrawing when a dimension changes.

### Cited Findings

**Product facts**
- 2026.2 released 19 October 2026: Assets system, Curvature Analysis shaders, Edge Align options, PolySpline CV editing, plus Studio-only Constraint System and Project Align. Constraints "currently exist only during the active session and cannot be saved in the project file". The release notes describe no history tree or parametric editing. — [Digital Production, fetched, 21 Oct 2026](https://digitalproduction.com/2026/10/21/plasticity-2026-2); [Plasticity what's-new page (docs preview deployment), fetched](https://plasticity-document-revisions.vercel.app/whats-new)
- Pricing: "Indie costs $175 and Studio $299, plus local taxes"; individual perpetual licences with 12 months of updates; Indie node-locked to two machines, Studio four; 30-day non-commercial trial. Runs on Windows 10+, macOS 12+ and Ubuntu 22+; xNURBS on Windows and macOS only. — [Digital Production, fetched, Oct 2026](https://digitalproduction.com/2026/10/21/plasticity-2026-2)
- Independent descriptions: "no parametric editing, no design history, and no editable dimensioned sketches" (2023); "CAD, but not necessarily for the design of mechanical parts". — [Digital Production, snippet, Oct 2023](https://digitalproduction.com/2023/10/04/plasticity-3d-cad-for-artists/); [Fabbaloo, snippet](https://www.fabbaloo.com/news/plasticity-blends-artistry-with-cad-in-a-user-friendly-3d-modeling-tool)

**Interaction design (documented)**
- Command palette: press F in the viewport, type, "The options will narrow as you type", arrow keys or scroll to choose, Enter to run. Right-click any command to "Assign Shortcut" in place; a clash is shown: "it will highlight the conflicting shortcut in red color". Right-click to add a command to favourites, which become buttons under the search field. — [Plasticity docs, fetched](https://doc.plasticity.xyz/plasticity-essentials/plasticity-interface/command-palette)
- Selection modes on number keys: 1 control point, 2 edge/curve, 3 face/region, 4 solid/sheet, Tab for all; Shift+number toggles a mode so several can be active. — [Plasticity docs, fetched](https://doc.plasticity.xyz/plasticity-essentials/plasticity-interface/selection-mode)
- Overlapping geometry: a selection context menu resolves overlapping objects (Ctrl+Shift+click, or click while scrolling). Added 2025.2 (10 July 2025). — [Plasticity 2025.2 release notes, fetched](https://doc.plasticity.xyz/release-notes/whats-new-2025.2)
- Numeric fields accept π and unit suffixes (mm, cm, m, in, ft), converted to document units (2025.2). — [Plasticity 2025.2 release notes, fetched](https://doc.plasticity.xyz/release-notes/whats-new-2025.2)
- 2026.1 (April 2026): commands that share the gizmo (Move, Rotate, Scale, Push Face, Extrude, Thicken) accept Tab to type a precise distance; also Outliner search, construction-plane 2D snapping, a Slot command and Export Hidden Line for drawings. — [CG Channel, snippet, 17 Apr 2026](https://cgchannel.com/2026/04/plasticity-2026-1-is-out/); [Digital Production, snippet](https://digitalproduction.com/2026/04/21/plasticity-2026-1/)
- 2026.2: Move is invoked automatically when items are selected (can be turned off in Preferences); failed Boolean, Hollow and Thicken operations are highlighted in red; mesh snapping is highlighted; Isometric home view. — [Plasticity what's-new page, fetched](https://plasticity-document-revisions.vercel.app/whats-new)
- 2025.2 viewport: default perspective field of view changed from 50 to 35, ambient occlusion in shader mode, HDRI lighting, ground shadows, 34 physical materials, a topology shader and a normal checker; Loft marks guide curves that miss profiles with a red dot. — [Plasticity 2025.2 release notes, fetched](https://doc.plasticity.xyz/release-notes/whats-new-2025.2)
- Third-party tutorial (1 Aug 2026): "The keyboard is your primary input method—nearly every command has a single-letter shortcut" (L line, C circle, R rectangle, E extrude, Shift+S shell); repeated clicks escalate selection edge to face to solid; right-click gives a context menu for the selection; the dimension updates live while dragging an extrude or can be typed; booleans consume their inputs so "duplicate first"; SpaceMouse supported natively. Note this article gives F for fillet whereas the official docs give F for the command palette, so treat its key list with caution. — [Nozzle Down, fetched](https://nozzledown.com/use-plasticity-3d-printing-tutorial/)

**For 3D printing (opinion and third-party)**
- STL export is controlled by surface deviation (about 0.01 mm for smooth curves, 0.05 mm for functional parts) and angle deviation (15 degrees default). "Plasticity doesn't warn you if a section dips below printable minimums." — [Nozzle Down, fetched, Aug 2026](https://nozzledown.com/use-plasticity-3d-printing-tutorial/)
- "It's a lot like Blender, if Blender was a few degrees more usable for CAD." (timothyb89, HN, March 2024), who says the main gap is no parametrics and that a one-time price is far easier to accept than a Fusion subscription. — [Hacker News, fetched, Mar 2024](https://news.ycombinator.com/item?id=39639944)
- "You can't define persistent dimensional or relational constraints" but editing is fast enough not to miss them (onthecanposting, HN, March 2024, uses it only for printing). — [Hacker News, fetched, Mar 2024](https://news.ycombinator.com/item?id=39639944)
- Complaint: "the export quality seems to be pretty low poly, even when the detail slider is all the way to 1" (thelazyone, March 2024; predates current export settings). — [Hacker News, fetched, Mar 2024](https://news.ycombinator.com/item?id=39639944)
- "Having to worry about polygons in Blender is really annoying"; in Plasticity "I don't have to worry about polygons at all" and tolerance is chosen at export (LoganDark, HN, about Nov 2025). — [Hacker News, fetched](https://news.ycombinator.com/item?id=45973394)
- Nozzle Down frames "the lack of parametric history" as "a feature, not a bug" and recommends a hybrid: shape in Plasticity, export STEP, add mounting features in Fusion. — [Nozzle Down, fetched, Aug 2026](https://nozzledown.com/use-plasticity-3d-printing-tutorial/)

### Inferences
- Plasticity shows that B-rep precision without history is acceptable to a real group of print designers provided edits are fast; what they miss is the ability to change one dimension later and to keep relationships. A tool offering Plasticity's immediacy with optional, persistent dimensions would take the "hybrid workflow" users.
- Copyable: command palette as the universal fallback with in-place shortcut assignment and visible clash warnings; number keys for selection filters with Shift to combine; Tab-to-type during any gizmo drag; units and constants accepted in every numeric field; failed operations coloured red on the geometry rather than only reported in a dialog.
- Anti-pattern for makers: booleans that silently consume their inputs with no history force "duplicate first" habits; and no printability feedback (thin walls) at all.

### Gaps
- The official docs pages on gizmos, snapping, the radial menu and Blender-style keymaps were not retrieved; whether a Blender keymap preset is still offered in 2026 is unconfirmed.
- No r/Plasticity3D threads could be read; no 2025–2026 maker wish-list for Plasticity was found beyond the points above.
- Whether 3MF export exists is unconfirmed.
- The what's-new URL fetched is a Vercel preview of the documentation, not doc.plasticity.xyz itself; its content matched press coverage.

---

## 4. Alibre Atom3D and Alibre Design

### Takeaway
Alibre's pitch to hobbyists is ownership: Atom3D is $199 once (often discounted) for a conventional sketch-and-feature modeller. It is recommended by a minority who prefer buying to renting, and criticised as doing less than free Fusion; little 2025–2026 hobbyist discussion of it could be found.

### Cited Findings
- Prices (page showing a November 2026 sale): Atom3D lifetime $119.40 (regular $199), or $10/month, or $100/year; optional first-year updates +$36 (regular $60). Design Professional lifetime regular $1,150 ($30/month); Design Expert regular $2,300 ($50/month). A lifetime licence keeps working after the update plan lapses. — [Alibre buy page, fetched](https://www.alibre.com/buy-now/)
- Atom3D is described as "Basic modeling for 3D print and CNC" and "Easy to learn", exporting STEP, SAT, STL, OBJ, DWG, DXF and SVG; it lacks the core 2D drawing toolset, Python scripting, sheet metal, surfacing, configurations and rendering of the higher tiers. — [Alibre buy page, fetched](https://www.alibre.com/buy-now/)
- A vendor reply on Capterra says that with v29 Alibre intends to remove its Windows dependencies and consider other operating systems later. — [Capterra, snippet](https://capterra.com/p/172312/Alibre-Design/reviews/)
- Opinion, for: "Easy to jump on draw stuff up." (dean448, Bambu forum, 1 Aug 2024, uses the hobby version for simple models and Fusion for complex ones). — [Bambu Lab forum, fetched](https://forum.bambulab.com/t/first-time-user-best-cad-software-is/90374?page=2)
- Opinion, against: "for the money, Fusion 3d does more, is easier to use and is always being improved", with complaints about move and constraint behaviour on multiple selections. — [Model Engineer forum, snippet, undated](https://www.model-engineer.co.uk/forums/topic/learning-cad-with-alibre-atom3d/page/31/)
- Opinion, against: Atom3D is "too painful" and "Alibre does not have a free option" (zargon, HN, about Nov 2025; prefers FreeCAD on Linux). — [Hacker News, fetched](https://news.ycombinator.com/item?id=45973394)
- A 2022 blog on leaving Fusion lists Atom3D's downsides as proprietary file format (with STEP export), uncertain versioning, and phoning home for licence checks, while favouring pay-once. — [wejn.org, snippet, Aug 2022](https://wejn.org/2022/08/moving-away-from-fusion-360/)
- A Carbide 3D staff member lists Alibre Atom3D first among alternatives to recommend to a new printer owner (7 Aug 2025). — [Carbide 3D community, fetched](https://community.carbide3d.com/t/cadoodle-opensource-3d-cad-program/92566)

### Inferences
- Alibre's appeal is commercial (perpetual, offline, cheap), not interaction design; nothing found suggests makers praise its UI as easier than Fusion's. It is evidence that "own it, no cloud, no account" is a purchase reason on its own.

### Gaps
- No primary description of Atom3D's UI was retrieved (background knowledge, unsourced: it is a classic SolidWorks-style ribbon, feature tree and dialog-driven workflow on Windows only).
- No 2025–2026 hobbyist threads specifically about Atom3D were found; whether the v29 cross-platform work shipped is unknown.

---

## 5. Blender for printable and functional parts

### Takeaway
People use Blender for prints because it is free, already known, and good at organic shapes; it works for simple dimensioned parts but breaks down when a part must fit something real and later change. CAD Sketcher adds constraint sketches but remains self-described as experimental.

### Cited Findings
- "It's not great when you are trying to make a part that has to fit something in the real world"; in Fusion "I can just change one number and it all updates"; changing dimensions afterwards in Blender is "significantly difficult" (SchemaLoad, HN Blender 5.0 thread, about Nov 2025). — [Hacker News, fetched](https://news.ycombinator.com/item?id=45973394)
- Defenders: "Blender is a decent option for low effort 3d modeling for 3d printing in my experience" (daedrdev); "I haven't found it that bad for simple 3D printed models that need to be dimensionally accurate" given correct scene units and a CAD plug-in (ehnto); "Many people complain about it being a mesh editor but it works for me." (_carbyau_). — [Hacker News, fetched](https://news.ycombinator.com/item?id=45973394)
- Mesh consequence: "I run the 3D toolbox and often models are not manifold." (_carbyau_). — [Hacker News, fetched](https://news.ycombinator.com/item?id=45973394)
- Export trap: boolean modifiers must be applied before export or the slicer receives the un-cut mesh. — [Bambu Lab forum, snippet](https://forum.bambulab.com/t/blender-boolean-not-carrying-over/128883)
- "I use blender now permanently as it's free and I'm retired." and "seek to use Blender for everything" (Bambu forum, 3 Aug 2024); Blender is otherwise recommended there for organic work and STL editing rather than mechanical parts. — [Bambu Lab forum, fetched](https://forum.bambulab.com/t/first-time-user-best-cad-software-is/90374?page=2)
- CAD Sketcher: "Constraint-based sketcher addon for Blender that allows to create precise 2d shapes"; depends on the SolveSpace Python module; "This is still work in progress, don't use it on production files without a backup"; minimum Blender 3.3. (Read from a fork of the upstream hlorus/CAD_Sketcher repository; release dates not visible.) — [GitHub, fetched](https://github.com/VDBStudio/CAD_Sketcher)
- "Blender CadSketcher add-on" found incomplete (dotnet00, HN, March 2024). — [Hacker News, fetched, Mar 2024](https://news.ycombinator.com/item?id=39639944)

### Inferences
- Blender users are a recruiting pool: they already accept hotkeys and gizmos and their stated pain is exactly what B-rep plus editable dimensions solves (fit, later change, manifold output). Blender-like navigation and key options would lower their switching cost.
- "Always manifold, tolerance chosen at export" is a selling point worth stating plainly to this group.

### Gaps
- CAD Sketcher's 2026 release status and Blender 5.x compatibility were not established.
- No r/blender or r/functionalprint threads could be read; no sourced detail on the 3D Print Toolbox beyond the non-manifold remark.

---

## 6. Other tools and 2025–2026 entrants

### Takeaway
2025–2026 produced a cluster of new free "between Tinkercad and FreeCAD" projects (CaDoodle, Materializr, SindriCAD, SolidCraft, CADara), several openly AI-written, which confirms the gap is widely perceived; none has yet earned independent hands-on reviews. Bambu Lab has not shipped a general modeller: its design tooling is still MakerLab generators and the OpenSCAD/Fusion-driven Parametric Model Maker.

### Cited Findings

**New entrants**
- CaDoodle: "a local drag-and-drop CAD application inspired by TinkerCAD"; "Users models are stored on their own computer, and the application runs without an internet connection"; open source, Java, runs on Linux, Windows, Mac and ChromeOS; beta from April 2025. A Reddit ranking relayed in the thread placed it above Tinkercad. One reply: "something is missing, can't quite put my finger on it". — [Carbide 3D community, fetched, Aug 2025](https://community.carbide3d.com/t/cadoodle-opensource-3d-cad-program/92566)
- Materializr: "Open-source parametric 3D CAD for makers", self-described "Vibe coded"; GPL-3.0; OpenCASCADE kernel with Dear ImGui UI; Linux, Windows, macOS (Apple Silicon), iPad and Android; aims for the "middle ground between dead-simple and fully-featured"; no account. Features include constraint sketching "with snapping and opt-in dimensions", direct face editing, validated screw threads, unfolding bodies to 2D cut patterns, and a replayable history. Offers three layouts chosen on first launch (classic desktop, modern rail, near-zero-chrome touch). 406 stars when read; "expect rough edges". — [GitHub, fetched](https://github.com/materializr-cad/materializr)
- SindriCAD: free, AGPL, one-person project; public beta 2 August 2026 for Linux, Windows and macOS; parametric history; printable surface textures (knurls, honeycombs) as real geometry; STL, STEP and multi-colour 3MF export; built-in send-to-printer via OrcaSlicer; "uses the shortcuts and workflow that makers already know from mainstream parametric CAD". Presented as a step up from Tinkercad. A tester's wish: "I want it to run on a toaster tier computer, and to not crash like solidworks." and "FreeCAD is getting better but their UI is a huge part of the steep learning curve." — [All3DP, fetched, 5 Aug 2026](https://all3dp.com/4/new-free-cad-app-sindricad-beta-makes-surface-textures-real-geometry-not-just-shading/); [Product Hunt, fetched](https://www.producthunt.com/p/tinkeratlas/sindricad)
- SolidCraft: open-source Rust CAD with sketches, constraints and a parametric timeline; desktop, browser, headless CLI and an MCP server for AI agents; every action is a command with JSON parameters; early. Reader reactions: "Interface is very similar to F360 and doesn't require much adjustment."; "It's a vibe coded app so currently it's trash but soon who knows…"; "Is it going to be another piece of abandoned AI slop"; "The first thing I check with any new CAD package is STEP round-tripping."; "Hopefully it won't become top-heavy and overladen with features that are seldom used". — [Hackaday, fetched, 17 Oct 2026](https://hackaday.com/2026/10/17/solidcraft-is-parametric-automation-friendly-cad-for-desktop-and-browser/)
- SolidCraft's layout is reported as a deliberate copy of Fusion's Design workspace; star counts conflict wildly between sources (488 versus about 16,000), so popularity claims are unreliable. — [Botmonster, snippet](https://botmonster.com/ai/solidcraft-is-a-fusion-360-alternative-ai-wrote-in-10-days/); [SmartScope, snippet](https://smartscope.blog/en/blog/solidcraft-try-free-open-source-3d-cad-your-2026/)
- CADara: open-source in-browser CAD shown on HN (about May 2026); criticised for "many of the UI elements taken straight from OnShape"; author replies that "having very similar UI/UX is a feature". — [Hacker News, fetched](https://news.ycombinator.com/item?id=48070022)

**Established alternatives (only what is instructive)**
- SolveSpace: "With SolveSpace I've been productive in like 2 hours after launching it the first time." and FreeCAD "takes 10× as long to sketch in it compared to SolveSpace" (mordae); but it is "fundamentally incapable of some pretty rudimentary features (like chamfers" (MrDOS); "my biggest gripe is the modal dialogs that pop when a constraint is deleted" (somat). Dune 3D is "more like Solvespace with a few improvements and bug fixes". About April 2026. — [Hacker News, fetched](https://news.ycombinator.com/item?id=47586614)
- DesignSpark Mechanical (direct push-pull modeller from RS): the free Explorer plan exports RSDOCX, STL, OBJ and facet-only 3D PDF; STEP, IGES and DXF import/export need the paid Creator or Engineer plans. A user review says the free version "can't then save in STEP format" and imported STEP is read-only. — [RS DesignSpark FAQ, snippet](https://www.rs-online.com/designspark/which-file-formats-can-i-import-and-export-from-designspark-mechanical); [AlternativeTo, snippet](https://alternativeto.net/software/designspark-mechanical/about)
- Moment of Inspiration: described as "smooth and intuitive" for surface modelling (woah, HN, March 2024) and listed with Plasticity, Dune 3D and Alibre as a recommendation for new printer owners (Aug 2025). — [Hacker News, fetched](https://news.ycombinator.com/item?id=39639944); [Carbide 3D community, fetched](https://community.carbide3d.com/t/cadoodle-opensource-3d-cad-program/92566)
- Womp (browser, AI-assisted, sells physical prints): aggregators list a free Starter tier and Pro at $9.99/month; figures differ between aggregators. — [Toolradar, snippet](https://toolradar.com/tools/womp/pricing)
- OpenSCAD as a Tinkercad successor: "it does require a good amount of just raw-dogging the trigonometry" (Lemmy, about 2023); "I couldn't figure out how to do anything very advanced" until LLMs helped (jmpman, HN, about July 2025). — [Lemmy, fetched](https://lemmy.nekusoul.de/post/133998); [Hacker News, fetched](https://news.ycombinator.com/item?id=44576765)
- SolidWorks for Makers is now a visible hobby option on price: cited at $25 (HN, July 2025) and 48€/year (Shapr3D forum, Jan 2026), though one buyer found it not "nearly as user friendly" as Shapr3D. — [Hacker News, fetched](https://news.ycombinator.com/item?id=44576765); [Shapr3D forum, fetched](https://discourse.shapr3d.com/t/about-pricing/40081)

**Bambu Lab**
- Parametric Model Maker began (May 2024) as an OpenSCAD window on MakerWorld; v1.0.0 (August 2025) lets creators upload Fusion .f3d parametric files for others to customise; it sits under the MakerLab tab with generators such as Make My Lithophane; Bambu Studio 1.10.2 added a MakerLab tab. — [All3DP, snippet](https://all3dp.com/4/bambu-lab-and-autodesk-fusion-now-meet-halfway-with-the-parametric-model-maker-v1-0-0/); [All3DP, snippet](https://all3dp.com/4/bambu-labs-parametric-model-maker-brings-openscad-to-makerworld/); [All3DP, snippet](https://all3dp.com/6/bambustudio-1-10-2-integrates-makerlab-tools/)

### Inferences
- Several teams independently named the same position ("between Tinkercad and FreeCAD/Fusion") in 2025–2026. Most answer it by copying Fusion's or Onshape's UI for familiarity; none found copies Shapr3D's selection-first model on desktop/Linux. That is the open space.
- AI-written provenance is now a trust issue readers raise unprompted (maintenance, abandonment). Visible engineering discipline (tests, release cadence, STEP round-trip correctness) is a differentiator.
- Maker-specific features that newcomers lead with: real threads, printable textures, multi-colour 3MF, send-to-slicer, unfold to 2D, no account. These are cheap signals of "made for printing".
- MakerWorld's customiser shows demand for "change a few numbers on someone else's model" without learning CAD.

### Gaps
- No searches found a Bambu Lab-authored general CAD modeller as of November 2026; absence of evidence only.
- Materializr, SindriCAD and SolidCraft have no independent hands-on reviews; UI details are from their own descriptions.
- BricsCAD Shape, SelfCAD, Vectary and Rhino-for-hobbyists were not researched (budget); Womp's modelling interaction ("goop" blending) was not documented.
- Background knowledge, unsourced: Ondsel (recommended in 2024 threads) ceased operating in late 2024, so those recommendations are stale.

---

## 7. Cross-cutting UI lessons: copyable ideas and anti-patterns

### Takeaway
The tools users call easy share four traits: act on the selection directly, keep controls on or beside the geometry, make typing a number possible at any moment of a drag, and end commands with one trivial gesture. The tools users call hard are faulted for dialogs, unexplained errors, and too many clicks, more than for missing features.

### Cited Findings

**Copyable ideas (each is documented behaviour in a shipping product)**
1. Selection decides the tool: profile selects Extrude, face selects Offset, edge offers Fillet/Chamfer. — [Shapr3D product page](https://www.shapr3d.com/product/3d-modeling)
2. One handle, two tools by drag direction (drag an edge arrow towards or away from the body for chamfer or fillet). — [Shapr3D product page](https://www.shapr3d.com/product/3d-modeling)
3. Finish any tool by clicking empty canvas; no OK button. — [Shapr3D Parameter Cards](https://www.shapr3d.com/content-library/how-parameter-cards-will-help-you-design-better)
4. Options in two levels: essential controls on the canvas automatically, full parameter card on a second press of the tool; the card is movable and its auto-open behaviour is user-set. — [Shapr3D Parameter Cards](https://www.shapr3d.com/content-library/how-parameter-cards-will-help-you-design-better)
5. Pressing a tool's shortcut again cycles its main option; tools remember last-used settings; numeric fields scrub by dragging. — [Shapr3D Parameter Cards](https://www.shapr3d.com/content-library/how-parameter-cards-will-help-you-design-better)
6. The same control set appears when creating a feature and when reopening it from history. — [Shapr3D Parameter Cards](https://www.shapr3d.com/content-library/how-parameter-cards-will-help-you-design-better)
7. History list filtered to the steps that made the selected geometry. — [Shapr3D blog, 2024](https://www.shapr3d.com/blog/shapr3d-history-based-parametric-modeling)
8. Direct edits are recorded as history steps without the user asking. — [Shapr3D blog, 2024](https://www.shapr3d.com/blog/shapr3d-history-based-parametric-modeling)
9. Handles report the meaningful quantity (final hole radius, not offset distance). — [Shapr3D 5.590 notes](https://discourse.shapr3d.com/t/5-590-history-based-parametric-modeling-is-here/31108)
10. Tab during a gizmo drag to type an exact value, across Move/Rotate/Scale/Push Face/Extrude/Thicken. — [CG Channel on Plasticity 2026.1, snippet](https://cgchannel.com/2026/04/plasticity-2026-1-is-out/)
11. Numeric fields accept units and constants (mm, in, ft, π) and convert. — [Plasticity 2025.2 notes](https://doc.plasticity.xyz/release-notes/whats-new-2025.2)
12. Command palette on one key with type-to-filter, in-place shortcut assignment, clash shown in red, and favourites as buttons. — [Plasticity docs](https://doc.plasticity.xyz/plasticity-essentials/plasticity-interface/command-palette)
13. Selection filters on 1–4 with Shift to combine and Tab for all. — [Plasticity docs](https://doc.plasticity.xyz/plasticity-essentials/plasticity-interface/selection-mode)
14. Overlapping/hidden geometry: a pick menu on Ctrl+Shift+click or click-while-scrolling. — [Plasticity 2025.2 notes](https://doc.plasticity.xyz/release-notes/whats-new-2025.2)
15. Selecting something immediately shows the move gizmo (with a preference to turn it off). — [Plasticity 2026.2 notes](https://plasticity-document-revisions.vercel.app/whats-new)
16. Failures shown on the model: failed booleans/hollow/thicken highlighted red; loft guide curves that miss a profile get a red dot. — [Plasticity 2026.2 notes](https://plasticity-document-revisions.vercel.app/whats-new); [2025.2 notes](https://doc.plasticity.xyz/release-notes/whats-new-2025.2)
17. Broken history steps come with a notification that says how to fix them, and a dedicated parameter to re-point a broken projection. — [Shapr3D blog, 2024](https://www.shapr3d.com/blog/shapr3d-history-based-parametric-modeling); [5.590 notes](https://discourse.shapr3d.com/t/5-590-history-based-parametric-modeling-is-here/31108)
18. Rotation handle with two snap granularities selected by cursor distance (22.5 degrees inside the ring, 1 degree outside). — [MatterHackers on Tinkercad, 2017](https://www.matterhackers.com/articles/how-to-use-tinkercad-3d-modeling-software)
19. "Hole" as a property of a body and Group as the boolean; Ungroup as undo-by-structure. — [MatterHackers on Tinkercad, 2017](https://www.matterhackers.com/articles/how-to-use-tinkercad-3d-modeling-software)
20. Workplane-on-face in one key and one click (W, click a face). — [All3DP tutorial via search, snippet](https://all3dp.com/2/tinkercad-tutorial-easy-beginners/)
21. Repeat-last-transform duplication (Ctrl+D) as a dialog-free linear or circular pattern. — [Packt, snippet](https://packtpub.com/en-cl/product/taking-tinkercad-to-the-next-level-9781835468005/chapter/chapter-7-tools-to-manipulate-and-pattern-multi-part-designs-9/section/summary-ch09lvl1sec48)
22. Choice of layout at first launch (classic, modern rail, touch). — [Materializr README](https://github.com/materializr-cad/materializr)
23. Dimensions in sketches are opt-in; snapping does the first pass. — [Materializr README](https://github.com/materializr-cad/materializr)
24. Platform-specific tuning of one design: Shapr3D reworked its touch-first UI for "large screens with keyboard and mouse input" while keeping the same model. — [Shapr3D blog, 2023](https://www.shapr3d.com/blog/refreshing-the-shapr3d-user-interface)
25. Viewport defaults matter enough to ship as release items: narrower default field of view (50 to 35), ambient occlusion in the working shader, ground shadows, isometric home view. — [Plasticity 2025.2 notes](https://doc.plasticity.xyz/release-notes/whats-new-2025.2); [2026.2 notes](https://plasticity-document-revisions.vercel.app/whats-new)

**Anti-patterns (each reported by users or admitted by the vendor)**
1. Each tool having its own interaction logic: "Every tool in Shapr3D used to have its own logic". — [Shapr3D](https://www.shapr3d.com/content-library/how-parameter-cards-will-help-you-design-better)
2. Frequently used view tools buried (Section view, Isolate had to be promoted). — [Shapr3D blog, 2023](https://www.shapr3d.com/blog/refreshing-the-shapr3d-user-interface)
3. Contextual UI that drops the thread between operations (must deselect and reselect to be offered chamfer after an extrude). — [Shapr3D forum, snippet](https://discourse.shapr3d.com/t/new-user-interface-not-stringing-commands/8286)
4. Hidden dependencies introduced by history: "deleting the sketches then deletes the subtraction"; projections that become locked. — [Shapr3D forum, Apr 2024](https://discourse.shapr3d.com/t/5-590-history-based-parametric-modeling-is-here/31108)
5. Forcing a paradigm with no off switch ("How can I turn off the History or downgrade?"). — [Shapr3D forum, Apr 2024](https://discourse.shapr3d.com/t/5-590-history-based-parametric-modeling-is-here/31108)
6. Modal dialogs for routine events: "the modal dialogs that pop when a constraint is deleted". — [HN on SolveSpace](https://news.ycombinator.com/item?id=47586614)
7. Convoluted UI with unhelpful errors: FreeCAD's "UI is still very convoluted and very hard to learn", with unhelpful error messages (ur-whale); wish for "less clicks, more convenience features" (Nate, Hackaday). — [HN](https://news.ycombinator.com/item?id=47586614); [Hackaday comments](https://hackaday.com/2026/10/17/solidcraft-is-parametric-automation-friendly-cad-for-desktop-and-browser/)
8. Many navigation schemes instead of one good default: "more than dozen different viewport navigation manipulation modes" in FreeCAD. — [HN](https://news.ycombinator.com/item?id=47586614)
9. Rough rendering undermines trust: "why does the rendered in-window text use a really awful pixelated font?"; zoom that lets "the origin drift off screen". — [HN on SolveSpace web](https://news.ycombinator.com/item?id=47586614)
10. Sluggishness is a reason to leave: Fusion "felt too sluggish" (gouggoug); slow on a laptop (plonq). — [HN](https://news.ycombinator.com/item?id=47586614); [HN](https://news.ycombinator.com/item?id=44576765)
11. Export quality as the paywall (free Shapr3D gives low-resolution STL/3MF only; free DesignSpark has no STEP). — [Shapr3D pricing](https://www.shapr3d.com/pricing); [RS DesignSpark FAQ, snippet](https://www.rs-online.com/designspark/which-file-formats-can-i-import-and-export-from-designspark-mechanical)
12. Mesh output that may be non-manifold, and modifiers that silently fail to export. — [HN](https://news.ycombinator.com/item?id=45973394); [Bambu forum, snippet](https://forum.bambulab.com/t/blender-boolean-not-carrying-over/128883)
13. No printability warnings (thin walls) in a tool used for printing. — [Nozzle Down](https://nozzledown.com/use-plasticity-3d-printing-tutorial/)
14. Cloud and licence lock-in: "I'm not spending weeks to learn a proprietary, online-only software that will lock me out" (Oxodao); Onshape's public documents and online requirement called a "Major caveat"; Fusion's free licence "becomes more limited every year". — [HN](https://news.ycombinator.com/item?id=47586614); [Bambu forum](https://forum.bambulab.com/t/advice-needed-my-3d-design-journey/78989)
15. Feature bloat: "top-heavy and overladen with features that are seldom used". — [Hackaday comments](https://hackaday.com/2026/10/17/solidcraft-is-parametric-automation-friendly-cad-for-desktop-and-browser/)

**Looks and feel**
- Users tie polish to preference in their own words: "the most intuitive and polished CAD modeling software out there" (Shapr3D); a "very, very wide gap" in slickness between Fusion and FreeCAD (ur-whale); FreeCAD's "rendering side of things under developed" (bhouston). — [Shapr3D forum](https://discourse.shapr3d.com/t/about-pricing/40081); [HN](https://news.ycombinator.com/item?id=47586614)

### Inferences
- A defensible "best-in-class usability" checklist for a new maker CAD: selection-first tools; drag handles on the geometry with Tab-to-type; one confirm gesture; consistent two-level options; palette for everything else; history recorded silently, filtered by selection, with dependencies shown before deletion; failures drawn on the model with a suggested fix; always-manifold export with printability warnings; local files, no account, full-quality export for free.
- Undo was not discussed as a differentiator in any source read; the only "undo" findings are structural (Tinkercad's Ungroup) and negative (Plasticity booleans consuming inputs).

### Gaps
- No sourced comparison of touch/pen/trackpad behaviour across these tools beyond Shapr3D's platform list and Plasticity's SpaceMouse support.
- No sourced detail on onboarding flows (interactive tutorials, starter projects, empty states) for any product; Shapr3D's tutorials are only described by a user as "tailored for first time users".
- No sourced statements on undo depth/behaviour, or on matcap/outline rendering specifically.

---

## 8. User sentiment: recommendations tally and wish-lists

### Takeaway
In every general "what should a beginner with a printer use" thread read, the answer is Tinkercad to start and then Fusion (or Onshape; FreeCAD on open-source-leaning forums); Shapr3D and Plasticity are almost never recommended there despite strong satisfaction among their own users. The repeated wish is for something in between: local, free of lock-in, lighter than FreeCAD/Fusion, with fillets.

### Cited Findings

**Tallies (small samples; forum populations differ)**
- HN "Ask HN: What is the best way to learn 3D modeling for 3D printing?" (about July 2025): Fusion 5, Onshape 4, SolidWorks 3, Tinkercad 2, Blender 2, FreeCAD 1, OpenSCAD 1; Shapr3D 0, Plasticity 0. — [Hacker News, fetched](https://news.ycombinator.com/item?id=44576765)
- HN SolveSpace-in-browser thread (about April 2026; open-source-leaning): FreeCAD 7, SolveSpace 4, Onshape 3, Dune 3D 1, OpenSCAD 1, build123d 1; Fusion and Tinkercad mostly mentioned as outgrown or sluggish. — [Hacker News, fetched](https://news.ycombinator.com/item?id=47586614)
- Bambu Lab forum "First time user. Best Cad software is?" page 2 (31 Jul–3 Aug 2024, older): Tinkercad 3, Ondsel 3, Blender 2, Fusion 2, SolidWorks 2, Onshape 1, Alibre 1, ViaCAD 1. — [Bambu Lab forum, fetched](https://forum.bambulab.com/t/first-time-user-best-cad-software-is/90374?page=2)
- Bambu Lab forum "My 3D design journey" (June 2024, older): Fusion 4, Ondsel 2, FreeCAD 1, OpenSCAD 1, SolidWorks 1, Blender 1. — [Bambu Lab forum, fetched](https://forum.bambulab.com/t/advice-needed-my-3d-design-journey/78989)
- Lemmy 3DPrinting "next step after kid-friendly tools" (about 2023, older): Fusion 4, FreeCAD 4, OpenSCAD 1, Solid Edge 1, SketchUp 1. — [Lemmy, fetched](https://lemmy.nekusoul.de/post/133998)

**Reasons given**
- For Tinkercad: free, no learning curve; "Start with tinkercad, and do simple projects." (Bambu forum, Aug 2024). — [Bambu Lab forum](https://forum.bambulab.com/t/first-time-user-best-cad-software-is/90374?page=2)
- For Fusion: free personal licence, the biggest body of tutorials ("Learn Fusion 360 in 30 Days" named on HN), "I learned Fusion360 by using it." — [Hacker News](https://news.ycombinator.com/item?id=44576765)
- For Onshape: "Easiest learning curve and least burdensome on your hardware because it runs in the cloud." (Bambu forum, Jul 2024); "pretty approachable, and has lots of good tutorial videos" (HN, 2026). — [Bambu Lab forum](https://forum.bambulab.com/t/first-time-user-best-cad-software-is/90374?page=2); [Hacker News](https://news.ycombinator.com/item?id=47586614)
- For FreeCAD: no lock-in ("It's free and opensource, so I never really need to worry about licensing or losing features."), and it has improved ("Try FreeCAD one more time, if you haven't tried 1.0+"; "The new 1.1 update seems markedly easier to use."; "in 3 hours I managed to create a simple pci bracket"). — [Bambu Lab forum](https://forum.bambulab.com/t/advice-needed-my-3d-design-journey/78989); [Hacker News](https://news.ycombinator.com/item?id=47586614)
- Against FreeCAD: "I gave up due to constant crashes and terrible UX and went to Fusion." (plonq, 2025); "FreeCAD excels at nothing and does everything else very poorly." (Olias, Aug 2024); needed ChatGPT to get through the quirks (trey-jones, 2026). — [Hacker News](https://news.ycombinator.com/item?id=44576765); [Bambu Lab forum](https://forum.bambulab.com/t/first-time-user-best-cad-software-is/90374?page=2); [Hacker News](https://news.ycombinator.com/item?id=47586614)
- Tutorials and LLM help are now part of "ease": users learn Onshape and OpenSCAD with an LLM "tutor" alongside. — [Hacker News](https://news.ycombinator.com/item?id=44576765)
- The original HN asker finds the number of tools, hotkeys and principles overwhelming; another says complex objects remain hard after the basics. — [Hacker News](https://news.ycombinator.com/item?id=44576765)

**Explicit and implied wish-lists**
- A tool "with a complexity intermediate between tinkerCAD and FreeCAD" (poulpy123, 2026). — [Hacker News](https://news.ycombinator.com/item?id=47586614)
- Fillets and chamfers without leaving the easy tool (Thinkerer, Nov 2025). — [Hackaday comments](https://hackaday.com/2025/11/18/a-quick-primer-on-tinkercads-new-features)
- Native/offline app (NIK282000, rthju6y5et, Nov 2025). — [Hackaday comments](https://hackaday.com/2025/11/18/a-quick-primer-on-tinkercads-new-features)
- "run on a toaster tier computer, and to not crash" (AJ, 2026). — [Product Hunt](https://www.producthunt.com/p/tinkeratlas/sindricad)
- "less clicks, more convenience features" (Nate, Oct 2026); not "overladen with features that are seldom used" (Thinkerer, Oct 2026); reliable STEP round-tripping (James W, Oct 2026). — [Hackaday comments](https://hackaday.com/2026/10/17/solidcraft-is-parametric-automation-friendly-cad-for-desktop-and-browser/)
- Files that stay usable without a vendor licence; no online-only dependency (averynicepen, plonq, mikewarot 2025; Oxodao 2026). — [Hacker News](https://news.ycombinator.com/item?id=44576765); [Hacker News](https://news.ycombinator.com/item?id=47586614)
- A hobby price of roughly $10/month or a one-off for modelling plus full-quality STL, without cloud, rendering or collaboration (Shapr3D forum, 2026). — [Shapr3D forum](https://discourse.shapr3d.com/t/about-pricing/40081)
- Linux support as the founding reason for at least one new project (SindriCAD author) and a reason to prefer FreeCAD (zargon). — [Product Hunt](https://www.producthunt.com/p/tinkeratlas/sindricad); [Hacker News](https://news.ycombinator.com/item?id=45973394)

### Inferences
- Awareness, not satisfaction, is what keeps Shapr3D and Plasticity out of beginner threads: both are paid, and free tools dominate advice to newcomers. A free tool with their interaction quality would be recommended where they are not.
- The default advice ("Tinkercad, then Fusion") persists mainly because of tutorial volume and zero price, despite steady complaints about Fusion's licence, speed and learning curve. Tutorial availability (and being easy for an LLM to explain) is part of perceived ease.
- The 2024 enthusiasm for Ondsel ("that goldilocks zone I seek") shows the appetite for a friendlier open-source option was already present before the 2025–2026 newcomers.

### Gaps
- No Reddit data: r/3Dprinting, r/Tinkercad, r/Shapr3D, r/Plasticity3D, r/cad, r/blender, r/functionalprint and r/BambuLab could not be searched or read. The tallies above are therefore from HN, the Bambu forum and Lemmy only, and only two of the five threads are from 2025–2026.
- No YouTube commentary was summarised.
- No literal "I wish there were a CAD that…" post was found; the wish-list is assembled from comments.
- G2/Capterra figures are from search summaries, not from the review pages themselves.
