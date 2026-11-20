// A selector, in Swarf, is the argument that picks edges or faces of a shape (D4 of docs/format-4.md). Kerf has a class
// of the same name, which the app never uses.
global using Selector = Kerf.Swarf.Core.Graphs.Selector;

// A row of a document's table (D18 of docs/format-4.md). Schematiq has a type of the same name, which nothing here uses.
global using TableRow = Kerf.Swarf.Core.Graphs.TableRow;

// The preferences (IPreferences and its kinds) are kept by Kerf.Swarf.State, so the command line reads the same ones.
global using Kerf.Swarf.State;
