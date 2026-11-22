using System.Globalization;

namespace Kerf.Swarf.Core.Imports;

/// <summary>
/// SVG's path data (the <c>d</c> of a path): every command, absolute and relative (M L H V C S Q T A Z), as pieces of a
/// drawing transformed by the matrix they are under. Béziers stay Béziers (an affine transform keeps one), and an elliptical
/// arc stays an arc of an ellipse (so does its transform's image), worked out from SVG's end-point form to its centre and
/// axes.
/// </summary>
public static class SvgPath
{
    /// <summary>Reads path data into the drawing's paths. Data that stops making sense ends the path there, as SVG says a
    /// renderer should, and that is said.</summary>
    public static void Read(string data, Matrix m, DrawingData drawing)
    {
        var s = new Scanner(data);
        var pieces = new List<Piece>();
        P2 at = default, start = default;
        P2? lastCubic = null, lastQuad = null;
        var command = ' ';

        void Finish(bool closed)
        {
            if (pieces.Count > 0)
            {
                drawing.Paths.Add(new DrawnPath([.. pieces], closed));
                pieces.Clear();
            }
        }

        try
        {
            while (s.More())
            {
                if (s.Command() is { } c)
                {
                    command = c;
                }
                else if (command == ' ')
                {
                    throw new FormatException();
                }

                var relative = char.IsLower(command);
                P2 Point() => s.Pair() + (relative ? at : default);
                switch (char.ToUpperInvariant(command))
                {
                    case 'M':
                        Finish(false);
                        at = start = Point();
                        // Pairs after a move are lines.
                        command = relative ? 'l' : 'L';
                        lastCubic = lastQuad = null;
                        continue;
                    case 'Z':
                        if (pieces.Count > 0 && (at - start).Length > 0)
                        {
                            pieces.Add(new LinePiece(m.Apply(at), m.Apply(start)));
                        }

                        Finish(true);
                        at = start;
                        command = ' ';
                        lastCubic = lastQuad = null;
                        // Z takes no numbers; what follows must be a command.
                        continue;
                    case 'L':
                    {
                        var to = Point();
                        Line(to);
                        break;
                    }

                    case 'H':
                    {
                        var x = s.Number() + (relative ? at.X : 0);
                        Line(new P2(x, at.Y));
                        break;
                    }

                    case 'V':
                    {
                        var y = s.Number() + (relative ? at.Y : 0);
                        Line(new P2(at.X, y));
                        break;
                    }

                    case 'C':
                    {
                        var (c1, c2, to) = (Point(), Point(), Point());
                        Cubic(c1, c2, to);
                        break;
                    }

                    case 'S':
                    {
                        var c1 = lastCubic is { } prior ? (2 * at) - prior : at;
                        var (c2, to) = (Point(), Point());
                        Cubic(c1, c2, to);
                        break;
                    }

                    case 'Q':
                    {
                        var (c1, to) = (Point(), Point());
                        Quad(c1, to);
                        break;
                    }

                    case 'T':
                    {
                        var c1 = lastQuad is { } prior ? (2 * at) - prior : at;
                        Quad(c1, Point());
                        break;
                    }

                    case 'A':
                    {
                        var (rx, ry, rotation) = (s.Number(), s.Number(), s.Number());
                        var (large, sweep) = (s.Flag(), s.Flag());
                        var to = Point();
                        Arc(rx, ry, rotation, large, sweep, to);
                        break;
                    }

                    default:
                        throw new FormatException();
                }
            }
        }
        catch (FormatException)
        {
            drawing.Notes.RemoveAll(n => n.Code == "swarf.import-svg-path-broken");
            drawing.Notes.Add(new Values.Notice("swarf.import-svg-path-broken",
                "A path's data stops making sense part of the way along; it is imported as far as it makes sense, as a browser draws it.")
            {
                Try = "Save the drawing again from the program that made it.",
            });
        }

        Finish(false);

        void Line(P2 to)
        {
            if ((to - at).Length > 0)
            {
                pieces.Add(new LinePiece(m.Apply(at), m.Apply(to)));
            }

            at = to;
            lastCubic = lastQuad = null;
        }

        void Cubic(P2 c1, P2 c2, P2 to)
        {
            pieces.Add(new BezierPiece([m.Apply(at), m.Apply(c1), m.Apply(c2), m.Apply(to)]));
            (at, lastCubic, lastQuad) = (to, c2, null);
        }

        void Quad(P2 c1, P2 to)
        {
            pieces.Add(new BezierPiece([m.Apply(at), m.Apply(c1), m.Apply(to)]));
            (at, lastQuad, lastCubic) = (to, c1, null);
        }

        void Arc(double rx, double ry, double rotation, bool large, bool sweep, P2 to)
        {
            // SVG 1.1's appendix F.6: an arc to the same point is nothing; with a radius of nothing it is a line.
            if ((to - at).Length == 0)
            {
                return;
            }

            (rx, ry) = (Math.Abs(rx), Math.Abs(ry));
            if (rx == 0 || ry == 0)
            {
                Line(to);
                return;
            }

            var phi = rotation * Math.PI / 180;
            var (cos, sin) = (Math.Cos(phi), Math.Sin(phi));
            var half = 0.5 * (at - to);
            var x1 = (cos * half.X) + (sin * half.Y);
            var y1 = (-sin * half.X) + (cos * half.Y);
            // Radii too small to reach are scaled up just enough.
            var lambda = (x1 * x1 / (rx * rx)) + (y1 * y1 / (ry * ry));
            if (lambda > 1)
            {
                var k = Math.Sqrt(lambda);
                (rx, ry) = (rx * k, ry * k);
            }

            var num = (rx * rx * ry * ry) - (rx * rx * y1 * y1) - (ry * ry * x1 * x1);
            var den = (rx * rx * y1 * y1) + (ry * ry * x1 * x1);
            var root = Math.Sqrt(Math.Max(0, num / den)) * (large == sweep ? -1 : 1);
            var cx1 = root * rx * y1 / ry;
            var cy1 = -root * ry * x1 / rx;
            var mid = 0.5 * (at + to);
            var centre = new P2((cos * cx1) - (sin * cy1) + mid.X, (sin * cx1) + (cos * cy1) + mid.Y);
            static double Angle(double ux, double uy, double vx, double vy) => Math.Atan2((ux * vy) - (uy * vx), (ux * vx) + (uy * vy));
            var theta = Angle(1, 0, (x1 - cx1) / rx, (y1 - cy1) / ry);
            var delta = Angle((x1 - cx1) / rx, (y1 - cy1) / ry, (-x1 - cx1) / rx, (-y1 - cy1) / ry);
            if (!sweep && delta > 0)
            {
                delta -= 2 * Math.PI;
            }
            else if (sweep && delta < 0)
            {
                delta += 2 * Math.PI;
            }

            if (Conic(centre, rx, ry, phi, theta, theta + delta, m) is { } piece)
            {
                // Its ends exactly where the path is, so the next piece meets it.
                pieces.Add(piece);
            }

            at = to;
            lastCubic = lastQuad = null;
        }
    }

    /// <summary>
    /// An arc of an ellipse in user units (its centre, radii, the rotation of its X radius in radians, and the angles of
    /// its parameter it runs from and to, either way) under a transform, as an arc of the ellipse it is the image of: the
    /// image's axes found from the transformed conjugate radii.
    /// </summary>
    public static ConicPiece? Conic(P2 centre, double rx, double ry, double phi, double from, double to, Matrix m)
    {
        var u = m.Turn(new P2(rx * Math.Cos(phi), rx * Math.Sin(phi)));
        var v = m.Turn(new P2(-ry * Math.Sin(phi), ry * Math.Cos(phi)));
        var c = m.Apply(centre);
        // P(t) = c + u cos t + v sin t. Its axes are at t0, where |P(t) − c| is greatest.
        var t0 = 0.5 * Math.Atan2(2 * ((u.X * v.X) + (u.Y * v.Y)), ((u.X * u.X) + (u.Y * u.Y)) - ((v.X * v.X) + (v.Y * v.Y)));
        var major = (Math.Cos(t0) * u) + (Math.Sin(t0) * v);
        var minor = (-Math.Sin(t0) * u) + (Math.Cos(t0) * v);
        if (minor.Length > major.Length)
        {
            // The longer is the major axis: shift the parameter a quarter turn.
            (major, minor) = (minor, -1 * major);
            t0 += Math.PI / 2;
        }

        var (a, b) = (major.Length, minor.Length);
        if (a == 0 || b == 0 || !double.IsFinite(a + b))
        {
            return null;
        }

        var axis = (1 / a) * major;
        // Which way the image turns: with its frame, or against it (a mirrored transform).
        var sigma = ((-axis.Y * minor.X) + (axis.X * minor.Y)) >= 0 ? 1 : -1;
        var (p1, p2) = (sigma * (from - t0), sigma * (to - t0));
        var whole = Math.Abs(to - from) >= (2 * Math.PI) - 1e-12;
        if (whole)
        {
            return new ConicPiece(c, axis, a, b, 0, 2 * Math.PI);
        }

        return p2 >= p1 ? new ConicPiece(c, axis, a, b, p1, p2) : new ConicPiece(c, axis, a, b, p2, p1, Backwards: true);
    }

    /// <summary>The numbers in text, as SVG writes them: signs, decimals, exponents, separated by spaces, commas or
    /// nothing where a sign or a second point begins the next ("1.5.5-2" is 1.5, 0.5 and −2).</summary>
    public static List<double> Numbers(string text)
    {
        var s = new Scanner(text);
        var numbers = new List<double>();
        try
        {
            while (s.More())
            {
                numbers.Add(s.Number());
            }
        }
        catch (FormatException)
        {
            // What follows isn't a number: those before it stand.
        }

        return numbers;
    }

    private sealed class Scanner(string text)
    {
        private int _at;

        private void Skip()
        {
            while (_at < text.Length && (char.IsWhiteSpace(text[_at]) || text[_at] == ','))
            {
                _at++;
            }
        }

        public bool More()
        {
            Skip();
            return _at < text.Length;
        }

        public char? Command()
        {
            Skip();
            if (_at < text.Length && "MmLlHhVvCcSsQqTtAaZz".Contains(text[_at], StringComparison.Ordinal))
            {
                return text[_at++];
            }

            return null;
        }

        public P2 Pair() => new(Number(), Number());

        public bool Flag()
        {
            Skip();
            if (_at < text.Length && text[_at] is '0' or '1')
            {
                return text[_at++] == '1';
            }

            throw new FormatException();
        }

        public double Number()
        {
            Skip();
            var start = _at;
            if (_at < text.Length && text[_at] is '+' or '-')
            {
                _at++;
            }

            var digits = false;
            while (_at < text.Length && char.IsAsciiDigit(text[_at]))
            {
                _at++;
                digits = true;
            }

            if (_at < text.Length && text[_at] == '.')
            {
                _at++;
                while (_at < text.Length && char.IsAsciiDigit(text[_at]))
                {
                    _at++;
                    digits = true;
                }
            }

            if (digits && _at < text.Length && text[_at] is 'e' or 'E' && _at + 1 < text.Length &&
                (char.IsAsciiDigit(text[_at + 1]) || text[_at + 1] is '+' or '-' && _at + 2 < text.Length && char.IsAsciiDigit(text[_at + 2])))
            {
                _at += 2;
                while (_at < text.Length && char.IsAsciiDigit(text[_at]))
                {
                    _at++;
                }
            }

            if (!digits || !double.TryParse(text.AsSpan(start, _at - start), NumberStyles.Float, CultureInfo.InvariantCulture, out var n) || !double.IsFinite(n))
            {
                _at = start;
                throw new FormatException();
            }

            return n;
        }
    }
}
