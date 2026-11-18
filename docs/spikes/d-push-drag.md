# Spike D: dragging by pushing

*18 November 2026, branch `spike/push-drag` (not merged). For release 0.2.0's "dragging becomes pushing"
(release-0.2.0.md), tried by the owner in the desktop build to settle the feel before the real pull requests.*

## The question

0.2.0's first drag showed a line where the node would drop and moved it on release. The plan was to show the actual
movement instead: the node, and whatever must move with it, follow the pointer, and the nodes passed move the other way.
The spike was to find out whether that reads clearly, what makes it hard to follow, and what the numbers should be.

## What was built

- **Each step is a real move.** The graph shown while dragging is a preview: each step is `Moves.Step` within a block or
  `Moves.Into` across one, carrying by default, so the preview is valid at every step and release just keeps it. A step
  that's refused says why in a hint over the bottom of the graph and highlights the run in the way in red.
- **Rows slide.** After a step the rows slide from where they were drawn to their new places (a transform that eases to
  nothing, 110 to 260 ms by distance). The held run lifts as one card, with a shadow, and follows the pointer.
- **Resistance.** The held row moves freely until halfway to taking a step, then with give (a tanh curve). A step needs
  the pointer past the middle of what it passes, plus 10 px, plus 3 px for each row passed.
- **Highlights while dragging,** from `Relations.Of`: joined as "the node above" (purple), what it uses by name (blue),
  what uses it by name (green), stronger when direct, fainter when through other nodes. "The node above" wins over a
  name, and direct over indirect. Names are counted for the whole run held, since it moves together.
- **Into and past.** Pushing past an open node with blocks goes into it, its last block from below or its first from
  above. A collapsed one is passed, unless the pointer is over the output column: then it opens after 400 ms (spring
  loading), and the push goes in. A thin marker in the held row shows where the pointer is from left to right.
- **Out.** At the edge of a block, the next push takes it out, past the node holding it.
- **Edge scrolling.** Within 40 px of the top or bottom the graph scrolls, faster nearer the edge (up to 14 px a frame).
  Folding or opening that moves the held row is taken up by scrolling, so it isn't counted as a push.
- **Runs joined by "the node above".** A rail in the gutter joins each run's rows, with a cap where a block's first node
  takes what the block starts from (so it stays first). The run focused, or held, shows its rail in purple. While
  dragging, each run is drawn as one outlined card, and runs longer than four fold their middle rows to
  "⋯ n more, joined as the node above", keeping the first, the last and the node held.
- **Retracing.** Each step is remembered with its direction. Pushing back the other way undoes the last step, so what
  was collected or pushed along goes back where it came from, not to the far end.
- **Cancelling.** A strip down the graph's left edge reads "Cancel"; on it, everything slides back to where it was and
  the strip widens to "Release to cancel". Esc cancels too.

## What the owner found

- **Pushing reads much more clearly** than a drop line. "That feels a lot closer… it is already a lot easier to
  understand what's going on."
- **An empty group seemed blocked by dependencies that didn't exist.** It was the group's own first node: taking "the
  node above" from nothing, it had to stay first. The message blamed what the node uses; it now says that the first
  node takes what its block starts from, so it stays first. The rails' cap shows this before a drag starts.
- **A group couldn't be entered at the bottom.** Entering needed the pointer on the right. The owner's rule: left and
  right decide into or past only for *collapsed* nodes; an open one is entered by height alone.
- **Runs that can't be broken up need showing.** The owner liked all three ways tried: rails always, cards while
  dragging, and folding long runs once a drag starts.
- **Pushing back should put things back.** Pushing up collected a dependency; pushing down again left it at the top.
  Retracing fixed that.
- **A way to give up part way** was wanted: the left-edge strip. Its first version had a red X, which read as belonging
  to the nearest row; the word "Cancel" down the strip replaced it.
- **A refusal mustn't move the graph.** The first hint was a banner above the rows, which pushed the graph down under
  the pointer mid-drag. It's now an overlay.

## Numbers settled

| | |
|---|---|
| Start of a drag | 4 px of vertical movement |
| A step | past the middle of the rows passed, plus 10 px, plus 3 px a row |
| Give | free to half the step, then tanh |
| Slides | 110 ms plus 0.4 ms a pixel, at most 260 ms, cubic ease-out |
| Spring opening | 400 ms over the output column |
| Edge scrolling | 40 px band, up to 14 px a frame (60 a second) |
| Folding | runs longer than four, while dragging |
| Cancel strip | 20 px, widening to 150 px under the pointer |

## Not tried, for the real pull requests

- **An opened node closing again** when the push goes past it rather than in (the plan says it should).
- **Keeping two free nodes in view** beyond each end of what's held.
- **Shift as "alone, re-linking"** with amber for what would change and red for what can't. The spike only switched
  Shift to re-link, with the amber highlight; red, the confirmation and dropping Ctrl/Cmd weren't done.
- **Theme tokens for the highlights:** the spike used fixed colours.
- **A legend** for the highlight colours while dragging.
- **A change of Shift** shows only on the next pointer movement; it should show at once.

## How the work goes in

Three pull requests, each after the one before is merged:

1. **Pushing:** live movement, highlights (as theme tokens), resistance, into and past with spring opening (and
   closing again), out at a block's edge, edge scrolling, retracing, cancelling, the refusal hint. Modifiers stay as they
   are (Shift keeps, Ctrl/Cmd re-links). This joins the plan's first two, "the panel's rework" and "pushing": live
   movement without pushing would be built only to be replaced.
2. **Runs and long chains:** rails, cards, folding, two free nodes kept in view, and a legend.
3. **The new Shift:** alone and re-linking, amber and red, asked about on release; Ctrl/Cmd no longer needed to move.
