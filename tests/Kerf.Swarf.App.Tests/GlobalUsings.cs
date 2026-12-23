// A selector, in Swarf, is the argument that picks edges or faces of a shape (D4 of docs/format-4.md); Kerf has a class
// of the same name, which no test here uses.
global using Selector = Kerf.Swarf.Core.Graphs.Selector;

// A row of a document's table (D18 of docs/format-4.md). Schematiq has a type of the same name, which nothing here uses.
global using TableRow = Kerf.Swarf.Core.Graphs.TableRow;

// The preferences are kept by Kerf.Swarf.State, where the command line reads them too.
global using Kerf.Swarf.State;
