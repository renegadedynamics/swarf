// A selector, in Swarf, is the argument that picks edges or faces of a shape (D4 of docs/format-4.md). Kerf has a class
// of the same name, which only the code that asks Kerf for selectors uses, by its full name.
global using Selector = Kerf.Swarf.Core.Graphs.Selector;

// A row of a document's table (D18 of docs/format-4.md). Schematiq has a type of the same name, which nothing here uses.
global using TableRow = Kerf.Swarf.Core.Graphs.TableRow;
