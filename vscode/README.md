# Swarf viewer

See the Kerf models your C# programs make, beside the code. Call `Viewer.Show` and run the program from VS Code's
terminal; the part appears in the Swarf viewer, and running it again updates it.

```csharp
#:package Kerf.Modeling@0.8.*
#:package Kerf.Swarf.Show@0.2.*
using Kerf.Modeling;
using Kerf.Swarf.Show;

Part plate = new Box(80, 50, 6);
Part boss = new Cylinder(8, 20);
Viewer.Show(("plate", plate), ("boss", boss));
```

```
dotnet run bracket.cs
```

## In the viewer

- **Each shape you show is a body,** listed by name: show or hide it, or click its name to focus on it with the
  rest see-through. A shape that couldn't be meshed is listed in red with why.
- **Orbit, pan and zoom** with the mouse, the view cube, **Fit**, **Orthographic**, a **section** across X, Y or Z or
  a **section box** with its cut faces hatched, **Hidden edges** dashed, and **Explode** to draw the bodies apart.
- **Click** a face, edge or vertex to see its number (Kerf's, for writing selectors), a face's area, an edge's
  length or a vertex's coordinates; **Shift**+click two vertices for the distance between them.

## How your program finds it

The extension listens on this computer only (port 3940, or another if that's taken) and puts the address in
`SWARF_VIEWER` for VS Code's terminals and .NET debug sessions. Terminals opened before the extension started may ask
to be relaunched. A program run elsewhere sends to port 3940; turn off **Swarf › Viewer: Accept Without Token** to
take scenes only from programs that have the address. **Swarf: Viewer address** shows and copies it.

If no viewer is listening, `Viewer.Show` writes a warning and your program carries on.

Swarf is open source: [github.com/renegadedynamics/swarf](https://github.com/renegadedynamics/swarf).
