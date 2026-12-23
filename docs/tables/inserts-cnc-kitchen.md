# The insert table's figures: CNC Kitchen's standard heat-set inserts

The owner's ruling (24 November 2026): Swarf's insert table (`inserts` in `src/Kerf.Swarf.Core/Tables/tables.json`)
ships CNC Kitchen's standard heat-set inserts' published figures, each checked against CNC Kitchen's own pages, never
secondhand guidance. Other brands are one edit away: a document's rows are its own, and a maker changes a row's figures
(or keeps their own row for later documents) as for any table.

## Where each figure came from

All read on **24 November 2026**; the datasheet read again on **26 November 2026** for M8, M10 and the unified (inch)
inserts, its SHA-256 the same.

- **The datasheet:** *Heat-Set Insert Dimensions & Design Guidelines*, CNC Kitchen (TwoChefs GmbH), a two-page PDF at
  <https://www.cnckitchen.com/s/CNCKitchen_Heat-Set-Insert-Dimensions-and-Design-Guidelines.pdf>. Its metadata dates it
  27 to 30 June 2025 (SHA-256 of the copy read: `899ae9ae86921f6e5214883fea252cb536b8158b7c51968a4f447a202c91c706`). Its
  metric table and its UN table give each insert's length **L**, outside diameter **D1**, hole diameter **D2** and
  least wall **W** ("min. wall thickness"), all in millimetres (the UN table's too), and its drawing gives a blind hole's
  depth as "min. L+1mm" and a through hole's as L.
- **Tips & Tricks for Heat-Set Inserts**, CNC Kitchen's blog, 1 October 2021
  (<https://www.cnckitchen.com/blog/tips-and-tricks-for-heat-set-inserts>): "Holes should be straight (not tapered)",
  "Normally, no chamfer is required at the hole edge", a blind hole "slightly deeper than the length of the insert
  (approx. 1 mm)", and "Through holes do not need to be longer than the insert".
- **Are Our Heat-Set Insert Datasheets Wrong?**, CNC Kitchen's blog, 28 March 2026
  (<https://www.cnckitchen.com/blog/are-our-heat-set-insert-datasheets-wrong>): the datasheet's holes are kept as the
  nominal size; printed holes "typically shrink a few tenths of a millimeter", and on the one printer measured (a CORE
  One L with PolySonic PLA) "every hole measured about 0.25 mm smaller than designed"; and "for smaller inserts, I
  simply add about 0.2 to 0.3 mm to my diameters". It gives no other printer's measurement. Swarf ships the datasheet's nominal figure and says so in each
  row's source; the maker opens the row for their printer.
- **The store** (<https://cnckitchen.store/collections/threaded-inserts>) names the parts (M2 × 3, M2.5 × 4, M3 × 5.7
  "Standard", M3 × 3 short, M3 × 5 × 4 made for Voron, M4 × 8.1, M5 × 9.5 and others), as its search listing shows. Its
  product pages refused automated reading (HTTP 429) on the day, so no figure here is taken from them; every figure is
  the datasheet's.

## The rows

| Size | The standard insert | Hole (D2) | Depth (L + 1) | Least wall (W) | Was (hole, depth, wall) | The other lengths |
|------|---------------------|-----------|---------------|----------------|-------------------------|-------------------|
| M2   | M2 × 3              | 3.2 mm    | 4.0 mm        | 1.3 mm         | 3.2, 5.0, 1.6           | none made |
| M2.5 | M2.5 × 4            | 4.0 mm    | 5.0 mm        | 1.6 mm         | 3.6, 6.7, 1.8           | none made |
| M3   | M3 × 5.7            | 4.0 mm    | 6.7 mm        | 1.6 mm         | 4.0, 6.7, 2.0           | M3 × 3: same hole and wall, 4.0 mm deep; M3 × 5 × 4 (Voron): 4.4 mm hole, 5.0 mm deep, same wall |
| M4   | M4 × 8.1            | 5.7 mm    | 9.1 mm        | 2.1 mm         | 5.6, 9.1, 2.8           | M4 × 4: same hole and wall, 5.0 mm deep |
| M5   | M5 × 9.5            | 6.5 mm    | 10.5 mm       | 2.6 mm         | 6.4, 10.5, 3.2          | M5 × 5.8: same hole and wall, 6.8 mm deep |
| M6   | M6 × 12.7           | 8.1 mm    | 13.7 mm       | 3.3 mm         | 8.0, 13.7, 4.0          | none made |
| M8   | M8 × 12.7           | 9.7 mm    | 13.7 mm       | 4.5 mm         | new, 26 November 2026   | none made |
| M10  | M10 × 12.7          | 12.0 mm   | 13.7 mm       | 6.0 mm         | new, 26 November 2026   | none made |

The unified (inch) inserts, added on 26 November 2026. The datasheet names them by thread and length ("#6-32 UNC × 7.1",
"1/4"-20 × 12.7"); each row's key is the thread table's (`#6-32`, `1/4-20`), so a maker who taps a size finds the
insert of the same name. The figures stay in millimetres, as the datasheet gives them.

| Size    | The standard insert (the datasheet's name) | Hole (D2) | Depth (L + 1) | Least wall (W) | The other lengths |
|---------|--------------------------------------------|-----------|---------------|----------------|-------------------|
| #4-40   | #4-40 UNC × 5.7                            | 4.0 mm    | 6.7 mm        | 1.6 mm         | #4-40 × 3.6: same hole and wall, 4.6 mm deep |
| #6-32   | #6-32 UNC × 7.1                            | 4.8 mm    | 8.1 mm        | 1.8 mm         | #6-32 × 3.8: same hole and wall, 4.8 mm deep |
| #8-32   | #8-32 UNC × 8.2                            | 5.7 mm    | 9.2 mm        | 2.1 mm         | #8-32 × 4.7: same hole and wall, 5.7 mm deep |
| #10-24  | #10-24 UNC × 9.5                           | 6.5 mm    | 10.5 mm       | 2.6 mm         | none made |
| #10-32  | #10-32 UNF × 9.5                           | 6.5 mm    | 10.5 mm       | 2.6 mm         | none made |
| 1/4-20  | 1/4"-20 × 12.7                             | 8.1 mm    | 13.7 mm       | 3.3 mm         | 1/4-20 × 6.4: same hole and wall, 7.4 mm deep |
| 5/16-18 | 5/16"-18 × 12.7                            | 9.7 mm    | 13.7 mm       | 4.5 mm         | none made |
| 3/8-16  | 3/8"-16 × 12.7                             | 12.0 mm   | 13.7 mm       | 6.0 mm         | none made |

- **Left out:** the datasheet's #2-56 UNC × 3.2 (hole 3.2 mm, wall 1.3 mm) and G1/8"-28 × 12.7 (hole 12.0 mm, wall
  6.0 mm), because Swarf's thread table has neither #2-56 nor the G1/8 pipe thread, so no thread of Swarf's names them.
  Each is a row to add with its thread.

- **Which length is standard:** where CNC Kitchen makes one size in two lengths, the table takes the long one, which its
  store calls Standard (M3 × 5.7) and its datasheet lists first; the short one has the same hole and wall. A maker
  using a short insert edits the row's depth to its length and 1 mm (4.0 mm for M3 × 3), so `swarf.insert-shallow`
  warns at the short insert's depth; a shallower Hole on the standard row warns, rightly, for the standard insert.
- **The wall** is the datasheet's W for every size, so no fallback is needed: Swarf's old rule (half the hole) is gone.
  It stays a warning (`swarf.insert-wall`), since a stronger plastic or more perimeters can hold an insert in less.
- **Not taken from the datasheet:** nothing. Every figure in the table is the datasheet's, and the table holds every
  standard insert the datasheet lists but the two left out above.

## What changes for documents

A document reads only its own rows (conventions, F12, "the document's settings and tables"), copied in by the edit that
first names a size and never replaced but by an edit to it. So:

- **A document saved before this change keeps the figures it was saved with**: its pockets are the same size and it
  warns at the same wall. Its row's source still says where those figures came from. The kept file
  `tests/files/4/holes/insert-m3.swarf` holds the old M3 row (wall 2 mm) and gives its recorded results unchanged; its
  hole and depth are CNC Kitchen's too, so its result would be the same with the new row.
- **A new pocket, or a size a document hasn't used before**, takes CNC Kitchen's row.
- **To move an old document to the new figures**, edit the row (its figures are under the Insert) to the figures above;
  the row then says it was edited and from what. (A row a Hole names can't be removed from the document's table, so
  editing is the way.) One side effect: an old row no longer matches Swarf's figure for figure, so it isn't taken out of
  the document by itself when nothing uses it any more, as an unedited row is; it stays until removed, as a maker's own
  row does.
