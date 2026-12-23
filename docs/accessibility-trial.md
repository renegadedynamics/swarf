# Trying Swarf with a screen reader

*Written 4 December 2026, for pick by keys (C15, C26). The owner ruled on 4 December 2026 that there should be one
session each with NVDA on Windows and VoiceOver on a Mac before 1.0. This is the script for each session. Nothing in
Swarf has yet been heard on a real screen reader: the tests check what Swarf hands to assistive technology, not what a
screen reader then says.*

## Before you start

- **Use the desktop app**, Swarf's own release build for the platform. The browser version builds no accessibility tree,
  so a screen reader hears nothing of it (C26).
- **On Windows:** NVDA, its latest release, with the default voice. Give the app its first run.
  - Answer **None, or I'm new** to "Which CAD program are you used to?".
  - Close the welcome page.
- **On a Mac:** VoiceOver (Cmd+F5), with its default settings.
  - Answer the first-run questions as you would on Windows.
  - Answer **Mouse** to "Trackpad or mouse?".
- **Open the bracket example:** in the palette (Ctrl+K, or Cmd+K on a Mac), type "Example: a bracket" and press Enter.
- **Keep a note of each step:**
  - what the screen reader says, word for word where you can;
  - anything it doesn't say that you needed;
  - anything it says twice.

  Where a step says "expect", treat it as what Swarf means to happen. If something else happens, it's worth writing
  down.

## The script

Each step takes a minute or two. Do them in order; the later steps build on the earlier ones.

1. **Find the panes.** Move between landmarks: NVDA's D key, or VoiceOver's rotor set to Landmarks.
   - Expect the sidebar, the inspector, the view (named "The view"), the view's bar, and the status line's bar.
2. **The graph.** Tab to the graph, then use Up and Down.
   - Expect each node's row read once: its number, name and operation, then what it gave or its error.
   - Expect its position, such as "3 of 7".
   - Press F2: expect the name box, read as the node's name. Press Esc to leave it.
3. **The view.** Tab to the view.
   - Expect "The view", then what it shows: the status line's words.
   - Press K: expect "Keyboard pointer out, on face …" with the face's measured words.
4. **Move the keyboard pointer.**
   - Press Right a few times: expect a new "Pointer on …" only when it lands on something new, never once per press.
   - Hold Right: expect it to speed up, and no flood of words.
   - Press J three times: expect each jump said once, with what it landed on.
5. **Pick by the pointer.**
   - Press Enter: expect "1 face picked", with what it measures.
   - Move to an edge and press Shift+Enter: expect "1 face and 1 edge picked".
6. **The list under the pointer.**
   - Press L: expect the first entry read.
   - Press Down twice: expect each entry read, such as "face 4: flat, …, 2 of 3 under the pointer".
   - Press Enter: expect what was picked said.
7. **A box by keys.**
   - Press B and move with the arrows: expect "Box from the keyboard pointer: what's wholly inside" or "… what it
     crosses" as the direction changes.
   - Press Enter: expect the picks said.
   - Press Esc: expect "Keyboard pointer away".
8. **The list of faces, edges and vertices.**
   - Press Shift+K: expect the list named "The faces, edges and vertices" and its first face read. Each row ends with its
     place among its heading's rows, such as "face 0: flat, 40 mm × 30 mm, facing up, 1 of 6". Swarf puts it in the row's
     name, as a list Swarf draws itself isn't told its rows' places. Faces, edges and vertices are numbered from 0, as Kerf
     numbers them, so face 0 is the first of 6.
   - Press Down: expect each row read once.
   - Press Right on a face: expect it read as expanded, then press Down: expect its edges read.
   - Press Enter: expect "1 … picked".
   - Press Space on another row: expect "… picked" as the picks change.
   - Press Esc: expect the focus back on the view.
9. **Choose a Fillet's edges without the mouse.**
   - Add a Fillet from the palette (Ctrl+K, "Fillet", Enter): expect the question to choose its edges.
   - Press Shift+K, go to Edges, press Right, then Enter on an edge: expect it chosen.
   - Press Esc to close the list. The keyboard pointer is away now, so press only Enter: expect the rule kept and the
     fillet's result said.
10. **The palette and the menu.**
    - Press Ctrl+K and type "fit": expect each result read as you move through them with Up and Down. Press Esc.
    - Press Shift+F10 in the view: expect the menu, each entry read with its key. Press Esc.
11. **Draw in a sketch without the mouse.** (Added for piece D, 4 December 2026.)
    - Add a sketch from the palette (Ctrl+K, "Sketch", Enter), then choose "Draw in the view" in the palette: expect sketch
      mode said.
    - Press L for the Line tool. Type 10, press Tab, type 5, press Enter: expect the line's first point placed at X 10,
      Y 5, said beside the pointer, and the box closed.
    - Type 20, press Tab, type 30, press Enter: expect a line 20 mm long at 30° drawn, and the line under the view saying
      what holds it.
    - Press K, then Right a few times: expect "Pointer at X …, Y …" each time, the figures going up by the grid's step.
    - Press J: expect "Pointer at X …, Y …, at line1's end: a click here joins it". Press Enter: expect the next line to
      start there.
    - Press Esc twice: expect the pointer put away, then the line chain ended.

## What to send back

- For each step:
  - whether it worked;
  - what was said where it differed from "expect";
  - anything you couldn't do without the mouse.
- The screen reader's name and version, the platform's version, and Swarf's version (from "About Swarf" in the
  palette).

Send it through **Report a problem…** in the palette, or write it into this file under the date of the session.
