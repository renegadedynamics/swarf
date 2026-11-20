# Expressions: a plan

*Written 18 November 2026, for release 0.2.0 (release-0.2.0.md, "Expressions"; owner, 18 November 2026). Approved by
the owner the same day (#126), with all six recommendations.*

## What's agreed

From release-0.2.0.md:

- **An expression anywhere a number goes:** `width / 2`, `inputs.length - 2 * wall`. A Number node can hold a
  calculation, so **Calculate goes**, and likely Compare, And and Or too.
- **Kept as a tree of calls,** with references by id, written and read as text as references are. Units are checked,
  loudly.
- **In 0.2.0,** so no 0.2 file is ever saved with a Calculate node.
- **Expressions over geometry** (edges, faces) come later, with the syntax designed so they can.

## What it looks like

```
1  inputs   Group: 3 named nodes
2  wall     Number: 2 mm                                  2 mm
3  inner    Number: inputs.length - 2 × wall              56 mm
4  plate    Box: inner × inputs.width × 4 mm              …
5  holes    Pattern: count = floor(inner ÷ 15)            …
6           If: inputs.width > 30 mm and holes > 2
```

- **In the inspector,** a number parameter is one box. You type `40`, `40 mm`, `width`, or `width / 2 + 1 mm`, and the
  value it comes to shows beside it.
  - A mistake is shown in red under the box, saying where and why, and nothing changes until it reads.
  - This replaces the "A value / the node above / a named node" list for numbers: a bare name is a reference, and
    an expression is the rest.
  - Parameters that aren't numbers (a solid, a sketch, a selector) keep their lists.
- **In the graph,** a node reads with its expressions as written: "Number: inputs.length − 2 × wall". The output
  column shows what each expression comes to, as now.
- **Assistants and the command line** write the same text. `@width` is still accepted as a reference, and inside an
  expression a bare name is too.

## The language

- **Numbers with units:** `40`, `40 mm`, `30°`, `30 deg`, `1.5e3`.
- **Operators:** `+`, `-`, `*`, `/`, written back as Swarf shows them (`+`, `−`, `×`, `÷`), with the usual
  precedence, brackets, and unary minus.
- **Names:** a node's name as the graph writes references (`width`, `inputs.width`, `parent.width`, `holes[2]`,
  `base.bottom.length`, with C7's scoping and the `parent`/`root` rules). Also a function's inputs by name inside its
  body, and a loop's pass as `pass` (the innermost loop) or `pass(loop)`.
- **Functions:**
  - `min`, `max`, `abs`, `round`, `floor`, `ceil`;
  - `sqrt` (of a plain number);
  - `sin`, `cos`, `tan` (of an angle);
  - `asin`, `acos`, `atan`, `atan2` (giving an angle);
  - `pi`.
- **Yes or no:** comparisons `<`, `<=`, `=`, `!=`, `>=`, `>` (shown as `≤`, `≠`, `≥`), and `and`, `or`, `not`, wherever a
  yes-or-no goes: an if's or a loop's condition (decision 2).
- **Units, checked:**
  - A length plus a length is a length; a length times a plain number is a length; a length over a length is plain.
    Any other mix is an error, naming the operator and the two kinds.
  - A **bare number** next to a length in `+` or `−` is millimetres, and next to an angle, degrees (`width + 2` is
    `width + 2 mm`). Next to `×` and `÷` it's plain (decision 4).
  - The whole expression must give what the parameter takes (a length, an angle, a plain number, a yes or no), or
    it's an error before it's kept.
- **Not yet:** text, lists, vectors (`(x, y, z)` stays a parameter's own three boxes, each of which takes an
  expression), and geometry. The parser leaves room for them: names may already step into results
  (`base.bottom.length`), and functions are looked up by name, so `edges(…)` can come later.

## How it's kept

- **An expression is a tree of `Call` arguments, as inline selectors already are.**
  - Operators and functions are operations that are only ever called inline (`math.add`, `math.min`, `math.sin`, …):
    the palette never offers them, and no node is ever one.
  - Their leaves are `Literal` numbers and references (`NodeReference`, `PathReference`, `Input`, `LoopVariable`).
  - A bare reference is still a plain `NodeReference`, and a plain number a `Literal`, so most arguments don't change.
- **What already handles calls carries on working:**
  - the evaluator works out inline calls as it does selectors;
  - dependencies and the graph's highlighting follow references inside them;
  - `References.Rewrite` keeps them right through moves;
  - the C# export writes each call as its C# (`(inner - 2 * wall)`, `Math.Min(a, b)`);
  - the file saves calls as it does selectors.
- **Text both ways** (`Expressions`, in State, beside `Scopes`, since names are read and written by its rules):
  - `Parse` builds the tree from text, refusing what can't be read with the position and the reason;
  - `Write` gives the text back, adding brackets only where precedence needs them, and writing each name as
    `Scopes.Write` would from the node.
  - Parsing and writing round-trip, and are tested on every operator, function and unit.
- **Errors are values,** as everywhere: dividing by zero, a unit mismatch, or `sqrt` of a negative is the node's error,
  naming the operation.

## What goes

- **Calculate** (`math.calculate`): a Number node holds the expression instead.
- **Compare, And, Or and Not** (`math.compare`, `logic.and`, `logic.or`, `logic.not`): they're written in conditions
  (decision 2). A **Yes or no** node (`value.boolean`) takes their place where a condition is named and used more than
  once, its value an expression, as Number's is.
- **The examples, the showcase's recorded conversation, the tests and the guide** that use them are rewritten. 0.2's
  saved test files are written again. 0.2 isn't released, so nothing migrates.

## The order of work

Three pull requests, each after the one before is merged:

1. **Numbers.**
   - The parser and writer.
   - The inline arithmetic and function operations.
   - Expressions in every number parameter: in the inspector's one box, in the graph's descriptions, and for the
     assistants and command line.
   - Sketch dimensions' values, through the text form.
   - The C# export.
   - Calculate stays for now.
2. **Yes or no.**
   - Comparisons and logic in expressions.
   - Conditions take expressions.
   - The Yes or no node.
3. **What goes, and the guide.**
   - Calculate, Compare, And, Or and Not removed.
   - The examples, showcase, tests and files rewritten.
   - The guide's pages on numbers, programs and conditions, and the reference.
   - The changelog.

## Decided

*Settled* (owner, 18 November 2026): all six as recommended.

1. **Bare names in expressions** (`width / 2`), as the graph writes references, rather than `@width / 2`.
   *Recommended:* it's what a maker reads in the graph. `@` is still accepted, so assistants' habits keep working.
2. **Yes-or-no expressions too,** with Compare, And, Or and Not removed and a Yes or no node added. *Recommended:*
   otherwise those four nodes stay only for conditions, and a maker meets two ways to compare.
3. **Shown as `×`, `÷`, `−`, typed as `*`, `/`, `-`** (either is read). *Recommended:* it keeps the graph as it reads now,
   and nobody has to find `×` on a keyboard.
4. **A bare number beside a length in `+` or `−` is millimetres** (beside an angle, degrees), rather than an error.
   *Recommended:* `width + 2` is what anyone means. In `×` and `÷` a bare number stays plain, so `2 * width` is still a
   length. The alternative is strict units everywhere (`width + 2 mm`), which is safer but tiresome.
5. **The inspector's one box for numbers,** replacing the list of sources for number parameters. *Recommended:* the
   list can't show an expression, and a box with the value beside it is how CAD makes parameters work. The list stays
   for solids, sketches and the rest.
6. **The functions above,** and no more for now. *Recommended:* enough for a maker's sums and a polygon's or a hole
   pattern's trigonometry. More can come when asked for.

## As built

*Part 1, numbers (18 November 2026):*

- **The inline operations** (`BuiltIn.Expressions`, category `Expressions`, never offered as nodes, nor listed in the
  reference or to the assistants): `math.add`, `math.subtract`, `math.multiply`, `math.divide`, `math.negate`, the
  functions, `math.pi`. Add and subtract carry a `bare` argument saying which operands were written without a unit, so
  a bare number beside a length or angle takes its unit (decision 4) while a plain number from a node doesn't: `count +
  wall` is still an error.
- **`Expressions`** (State): `Parse` (names by `Scopes`, the longest run of words that names something, so names with
  spaces read; then `.steps` and `[n]`; a function's inputs by name; `pass`, `pass(loop)`; `@name` too), `Write`
  (brackets only where needed, the right side of − and ÷ bracketed as it binds tighter), and `Value`, what an argument
  comes to from the results so far, for the inspector. Calls don't compare by value, so the inspector compares written
  text to decide whether anything changed.
- **The inspector's number box** (decision 5): a plain number shows with its unit at the right as before; anything else
  shows as written, with "= 56 mm" under it; a mistake is said under it in red, naming where, and nothing changes.
  A Number node's bare number keeps the unit it has (there's no unit chooser, as before).
- **The graph** writes expressions as they read; a box's sizes are bracketed when they're sums ("Box: inner ×
  (inner ÷ 2) × 4 mm"), so its × doesn't run into theirs.
- **Assistants and the command line:** a number argument that isn't a plain number or a single `@reference` (which
  may be a place, `@3`) is an expression, read from the node it's for; a mistake says what the parameter takes.
- **Sketch dimensions:** a dimension's value can be an expression, written and read through the text form.
- **Not yet:** vector parameters' three boxes (a vector's x, y and z) stay plain numbers; a Vector node's x, y and z,
  being numbers, take expressions.

*Part 2, yes or no (18 November 2026):*

- **Inline comparisons and logic:** `math.less`, `math.at-most`, `math.equal`, `math.not-equal`, `math.at-least`,
  `math.greater` (two numbers of the same unit, a bare number taking its neighbour's, as in + and −), `math.and`,
  `math.or`, `math.not`. `=` and `≠` (and the `=` in `≤` and `≥`) allow a billionth of the numbers' size, so a sum's
  last bits don't make equal things unequal; the C# export writes the same test.
- **Reading and writing:** `or`, then `and`, then `not`, then one comparison, then sums; `yes`, `no`, `true` and `false`
  are values unless a node is called so; what `not` applies to is bracketed unless it's one value.
- **Where:** a parameter marked a `Condition` (an If's condition, the new **Yes or no** node's value, `value.boolean`)
  gets the expression box; other yes-or-nos are settings (Both ways, Ruled) and keep their tick box. Assistants write a
  condition as they write a number's expression.

*Part 3, what goes (18 November 2026):*

- **Removed:** Calculate (`math.calculate`), Compare (`math.compare`), And, Or and Not (`logic.and`, `logic.or`,
  `logic.not`). The Logic category keeps Is error. Arithmetic's unit rules live on in the inline operations.
- **A sketch** may hold Number nodes only, beside its geometry, constraints and dimensions.
- **Rewritten:** the spacer (`derived.hole_radius` is `inputs.hole ÷ 2`), the plate of holes (`pitch` and `half` are
  Number nodes, and the loop's three Calculates are one Number, `x`, `(pass + 0.5) × pitch − half`), the showcase's
  recorded conversation (its four Calculates are Number nodes), and the tests, which build Number and Yes or no nodes
  holding expressions. 0.2's saved files are written again, and the five operations' files are gone.
- **The guide:** the programs page, the names-and-groups habit, sketches, the make-it-parametric tutorial and the
  patterns-and-programs tutorial; the reference loses the five pages, as it's generated. The skill too.

*Part 4, units (20 November 2026; `docs/format-4.md`, D8 and D9, pull request F6):*

- **Decision 4 is replaced.** A bare number isn't given its unit when the expression is worked out, but when it is
  read, and is stored with it: no bare number is ever kept, and the `bare` argument of `+`, `−` and the comparisons
  goes. In an inch document, `width + 2` is stored and shown as `width + 2 in`; in a millimetre document, as
  `width + 2 mm`. Beside `×` and `÷` it is still plain, so `2 * width` is a length.
- **The rule** (`Expressions.Parse`): on its own, or in a sum of bare numbers alone, a bare number is of the field's
  kind (a length in the document's unit, an angle in degrees, a count plain); beside a number whose kind the graph
  tells (a literal, a Number node, a sketch's dimension, a function input's declared unit, a loop's pass, through
  names, paths and operators) in a sum, a comparison, `min`, `max` or `atan2`, of its kind; under `sin`, `cos` and
  `tan`, an angle; under `sqrt`, `asin`, `acos` and `atan`, plain. Beside a call's result or a list's item, which can't
  be told before it runs, it is refused: "0.5 of what?". Bare numbers alone that come to a plain number where a length
  is wanted (`10 / 2`) are refused too, naming the number that wants a unit.
- **Units:** `mm`, `cm`, `m`, `in`, `ft`, and `°`, `deg` or `degrees`, after any number; each number is written back in
  the unit it was typed in (`2 in + 3 mm`).
- **The decimal comma** (`ParseField`): read in a field of one number, with its unit or without (`2,5`, `2,5 in`);
  refused where it could be a thousands separator (`1,234`) or where it sits in an expression (`2,5 + 1`); never read
  in the tools' text. Numbers are written with a point.
- **Vectors:** a vector parameter's three boxes take expressions now (the "Not yet" of part 1), each read as a length's
  box; a vector written in is an inline `value.vector`, so `Write` gives it as `(wall × 2, 0.5 in, 3 mm)`.

*Part 4, after review (owner's rulings of 20 November 2026 on #158):* a Number says its kind, and a bare number typed
into it is of that kind; bare numbers alone worked out where a length is wanted come to one (`10 / 2` is `10 in ÷ 2`),
so that refusal goes; mixes that can only fail are refused as typed (`Units.Of` gives the reason); `round`, `floor` and
`ceil` of a length are refused, written `round(x / 1 in) × 1 in` instead; the tools, in a document not in millimetres,
refuse a bare length (`Parse`'s `bareLengths`). A list's items are split by the reader (`Items`).
