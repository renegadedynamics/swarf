using Kerf.Fonts;
using Kerf.Modeling;
using Kerf.Swarf.Core.Values;

namespace Kerf.Swarf.Core.Operations;

// Text: letters as a sketch, on a plane or along a path, in an installed font or one from a file.
public static partial class BuiltIn
{
    internal const string TextId = "sketch.text";
    private const string Installed = "installed", FontFile = "file", OnAPlane = "plane", OnAPath = "path";

    private static Operation Text() => new()
    {
        Id = TextId, DisplayName = "Text", Category = "Sketches", Icon = "pen-line", NameStem = "text",
        Documentation = "Text as a sketch of its letters, to extrude onto a face (emboss) or into it (engrave), on a plane or along a path. The size is " +
                        "the font's em in millimetres. Liberation Sans, which Kerf ships, is the same everywhere; another font is used if it's " +
                        "installed, or from its file, which the document can hold.",
        Parameters =
        [
            new Parameter("text", "Text", ValueKind.Text)
            {
                Default = new TextValue("Swarf"),
                Documentation = "The words; a line feed starts a new line.",
            },
            Length("size", "Size", 10) with { Documentation = "The font's em, in millimetres: about the height of a capital and a bit." },
            ChoiceOf("source", "Font from", [new(Installed, "This computer"), new(FontFile, "A file")], Installed) with
            {
                Documentation = "This computer: a font by its name, Liberation Sans always there. A file: a font file (.ttf, .otf, .ttc), which goes " +
                                "wherever the document does.",
            },
            new Parameter("font", "Font", ValueKind.Text)
            {
                Default = new TextValue("Liberation Sans"), OnlyWhen = new UsedWhen("source", [Installed]), Documentation = "A font's family name.",
            },
            ChoiceOf("style", "Style", [new("regular", "Regular"), new("bold", "Bold"), new("italic", "Italic"), new("bold-italic", "Bold italic")], "regular") with
            {
                OnlyWhen = new UsedWhen("source", [Installed]), Documentation = "Regular, bold, italic, or bold and italic.",
            },
            FileInput("a font (.ttf, .otf, or a collection, .ttc or .otc)") with { OnlyWhen = new UsedWhen("source", [FontFile]) },
            new Parameter("face", "Which font", ValueKind.Text)
            {
                Default = new TextValue(""), OnlyWhen = new UsedWhen("source", [FontFile]),
                Documentation = "Which of the file's fonts, by its full name (Helvetica Bold), where it holds several; empty for its first.",
            },
            ChoiceOf("lies", "Lies", [new(OnAPlane, "On a plane"), new(OnAPath, "Along a path")], OnAPlane) with
            {
                Documentation = "On a plane, in straight lines; or along a line or curve, each letter turned to it.",
            },
            ChoiceOf("across", "Across", [new("left", "Left"), new(Centre, "Centre"), new("right", "Right")], Centre) with
            {
                Documentation = "On a plane, where the origin is across the text. Along a path, where the text is on it: from its start, about its middle, or up " +
                                "to its end; round a closed one, from, about or up to its top, or to its Start where the path is a Curve from edges given one.",
            },
            ChoiceOf("down", "Down", [new("bottom", "Bottom"), new(Centre, "Centre"), new("top", "Top")], Centre) with
            {
                OnlyWhen = new UsedWhen("lies", [OnAPlane]), Documentation = "Where the origin is up and down the text.",
            },
            // D12's last row, built with F11: Text makes a sketch, so it takes a plane as a Sketch does.
            PlaneInput("plane", "Plane", "XY") with
            {
                Documentation = "The plane the text is on: XY, XZ or YZ, moved along its normal if need be, a plane node, or one flat face, by " +
                                "the face's frame, as a Sketch's.",
                OnlyWhen = new UsedWhen("lies", [OnAPlane]),
                PassesWarnings = true, // its warnings are the text's (OnPlane)
            },
            SketchInput("path", "Path") with
            {
                OnlyWhen = new UsedWhen("lies", [OnAPath]),
                AlsoAccepts = [ValueKind.Curve],
                Documentation = "A sketch of the line the text follows: lines, arcs and splines that join end to end, or one closed shape. The text is on its plane. " +
                                "Or a Curve from edges made from such a sketch, to choose where a closed one starts.",
                WhenMissing = "Draw the path in a Sketch above this node, and choose it.",
            },
            ChoiceOf("sits", "Sits", [new("on", "On the path"), new("astride", "Astride it"), new("under", "Under it")], "on") with
            {
                OnlyWhen = new UsedWhen("lies", [OnAPath]),
                Documentation = "On the path, as on a ruled line; astride it, half each side; or hung under it.",
            },
            SignedLength("shift", "Shift", 0) with
            {
                OnlyWhen = new UsedWhen("lies", [OnAPath]), Documentation = "How far on along the path the text is moved; less than 0 is back.",
            },
            new Parameter("reverse", "Run the other way", ValueKind.Boolean)
            {
                Default = new BooleanValue(false), OnlyWhen = new UsedWhen("lies", [OnAPath]),
                Documentation = "From the path's other end, and on its other side. Round a closed path the text runs clockwise on the outside, from the top; the " +
                                "other way, it runs anticlockwise on the inside, from the bottom, so it still reads from left to right.",
            },
        ],
        Output = ValueKind.Sketch,
        Chain = Chain.None,
        Evaluate = i => Lettered(i) is var made && made is not ErrorValue && Lettering.ReadsLeftward(i.Text("text"))
            ? made with { Warnings = [new Notice(Lettering.RightToLeft, Lettering.RightToLeftSaid) { Try = Lettering.RightToLeftTry }, .. made.Warnings] }
            : made,
        Export = e =>
        {
            // Text known to read from left to right is written as it is; any other is asked as the program runs, as the node asks.
            var text = e.Literal("text") is TextValue { Text: var words } && !Lettering.ReadsLeftward(words) ? e["text"] : $"Lettering.Read({e["text"]})";
            string Chosen(string name, string usual) => (e.Literal(name) as ChoiceValue)?.Choice ?? usual;
            var across = $"Kerf.Fonts.TextAlign.{AlignOf(Chosen("across", Centre))}";
            var style = $"Kerf.Fonts.FontStyle.{StyleOf(Chosen("style", "regular"))}";
            var fromFile = Chosen("source", Installed) == FontFile;
            var font = fromFile ? $"Lettering.OfFile({e["file"]}, {e["face"]})" : $"Lettering.Installed({e["font"]}, {style})";
            if (Chosen("lies", OnAPlane) == OnAPath)
            {
                return $"Lettering.OnPath({font}, {text}, {e["size"]}, {e["path"]}, {e.Frame("path") ?? "null"}, {across}, Kerf.Fonts.TextAlign.{SitsOf(Chosen("sits", "on"))}, " +
                       $"{e["shift"]}, reverse: {e["reverse"]})";
            }

            var down = $"Kerf.Fonts.TextAlign.{AlignOf(Chosen("down", Centre))}";
            return OnPlane(e, fromFile
                ? $"Lettering.Flat({font}, {text}, {e["size"]}, {across}, {down})"
                : $"Warned.Kept(Text.Make({text}, {e["size"]}, new ModelTextOptions {{ Font = {e["font"]}, " +
                  $"FontStyle = {style}, HorizontalAlignment = {across}, VerticalAlignment = {down} }})).Value");
        },
    };

    // The letters, however they lie and wherever their font is from.
    private static Value Lettered(Inputs i) => i.Choice("source") == FontFile
        ? Imported(i, TextId, (_, bytes) =>
        {
            var (font, warning) = Lettering.FromFile(bytes.ToArray(), i.Text("face"));
            var made = Written(i, font, 0);
            return warning is null || made is ErrorValue ? made : made with { Warnings = [new Notice(Lettering.Several, warning), .. made.Warnings] };
        })
        : i.Choice("lies") == OnAPath
            ? Lettering.Installed(i.Text("font"), StyleOf(i.Choice("style"))) is var (font, slant) ? Written(i, font, slant) : null!
            : OnItsPlane(i);

    // Text on a plane in an installed font: Kerf's own Text.
    private static Value OnItsPlane(Inputs i)
    {
        var result = global::Kerf.Modeling.Text.Make(i.Text("text"), i.Number("size"), new global::Kerf.Modeling.ModelTextOptions
        {
            Font = i.Text("font"), FontStyle = StyleOf(i.Choice("style")),
            HorizontalAlignment = AlignOf(i.Choice("across")), VerticalAlignment = AlignOf(i.Choice("down")),
        });
        if (!result.TryGetValue(out var sketch))
        {
            return ErrorValue.From(result);
        }

        // A font replaced by Liberation Sans: right, but not what was asked (loud, not wrong). The plane's warnings (a
        // face whose selection changed, a plane node's own) are the text's too, as a Sketch's are.
        return OnPlane(new SketchValue(sketch) { Warnings = Notice.Of(result.Diagnostics) }, (PlaneValue)i["plane"]);
    }

    // Text in a font already found: along its path, or on its plane.
    private static Value Written(Inputs i, Font font, double slant)
    {
        try
        {
            if (i.Choice("lies") != OnAPath)
            {
                return OnPlane(new SketchValue(Lettering.Flat(font, slant, i.Text("text"), i.Number("size"), AlignOf(i.Choice("across")), AlignOf(i.Choice("down")))), (PlaneValue)i["plane"]);
            }

            var (path, frame) = i["path"] switch
            {
                CurveValue c => ((object)c.Segments, c.Frame),
                var drawn => (((SketchValue)drawn).Sketch, ((SketchValue)drawn).Frame),
            };
            var (sketch, warning) = Lettering.Along(font, slant, i.Text("text"), i.Number("size"), path, frame, AlignOf(i.Choice("across")),
                SitsOf(i.Choice("sits")), i.Number("shift"), ((BooleanValue)i["reverse"]).Boolean);
            return new SketchValue(sketch) { Frame = frame, Warnings = warning is null ? [] : [new Notice(Lettering.Overlap, warning)] };
        }
        catch (Refused refused)
        {
            return ErrorValue.Of(refused);
        }
    }

    private static TextAlign SitsOf(string sits) => sits switch { "under" => TextAlign.Top, "astride" => TextAlign.Center, _ => TextAlign.Bottom };
}
