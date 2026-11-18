# Expressions: a plan

*Written 18 November 2026, for release 0.2.0 (release-0.2.0.md, "Expressions"; owner, 18 November 2026). A plan for the
owner to approve or change; nothing here is built yet.*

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
1  inputs   Group: 3 properties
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

## What needs deciding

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
