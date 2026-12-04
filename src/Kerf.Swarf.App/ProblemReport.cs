using System.Globalization;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace Kerf.Swarf.App;

/// <summary>What this Swarf is and runs on, as a report carries it: the versions, the head, the system and the runtime,
/// and the maker's home folder, which is written as ~ wherever it appears.</summary>
public sealed record ReportFacts(AboutInfo About, string Head, string System, string Runtime, string? Home)
{
    /// <summary>The desktop app's name for itself in a report.</summary>
    public const string Desktop = "the desktop app";

    /// <summary>The web app's.</summary>
    public const string Browser = "the web app";

    /// <summary>This run's facts.</summary>
    public static ReportFacts Current() => new(
        App.About.Current, OperatingSystem.IsBrowser() ? Browser : Desktop,
        $"{RuntimeInformation.OSDescription} ({RuntimeInformation.ProcessArchitecture})", RuntimeInformation.FrameworkDescription,
        OperatingSystem.IsBrowser() ? null : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
}

/// <summary>One file of a report's zip: its name there, its bytes, and what it is in the maker's words.</summary>
public sealed record ReportFile(string Name, byte[] Data, string What)
{
    /// <summary>Its size, as the preview shows it.</summary>
    public string Size => ProblemReport.Size(Data.Length);

    /// <summary>Its text, for one that is text (the log, the versions).</summary>
    public string Text => Encoding.UTF8.GetString(Data);
}

/// <summary>
/// Report a problem (C23, the owner's rulings of 1 and 2 December 2026): what a report needs, gathered and shown before
/// anything is written, and nothing sent. A zip of the open document as it stands (left out where the maker unticks it),
/// Swarf's fault log as Swarf keeps it, and the versions; and a mail link to <see cref="Address"/> with the subject and
/// body filled in, which the maker's own mail program opens, for them to attach the zip and send. Pure: what writes the
/// zip, opens the mail program and shows the folder is the head's (<see cref="IReportOutlet"/>), so every step is tested
/// without opening a program.
/// </summary>
/// <remarks>
/// When GitHub is back an issue comes first (the owner, 2 December 2026): a new issue opened in the browser with the
/// versions and the log as text, the email route kept for a document the maker would rather not make public. That is a
/// second route beside <see cref="Mail"/>, from the same report, chosen in the preview; nothing here is built for it yet.
/// </remarks>
public sealed class ProblemReport
{
    /// <summary>Where reports go, until GitHub is back and after for private documents.</summary>
    public const string Address = "swarf@renegadedynamics.co.uk";

    /// <summary>
    /// The longest mail link made, in characters. Windows hands a link to the mail program through ShellExecute, which
    /// stops at 2,048, and some mail programs (Outlook among them) cut a link near there; browsers allow more. A body that
    /// would make it longer is cut short, saying so, never refused.
    /// </summary>
    public const int MailLimit = 2000;

    /// <summary>The versions file's name in the zip.</summary>
    public const string VersionsName = "versions.txt";

    /// <summary>Said at the end of a body cut short to fit a mail link.</summary>
    public const string CutShort = "\r\n\r\n[Cut short to fit a mail link: the zip holds everything.]";

    private ProblemReport(ReportFacts facts, DateTimeOffset at, ReportFile? document, string? documentProblem, int reads, IReadOnlyList<ReportFile> log, string? logProblem)
    {
        Facts = facts;
        At = at;
        Document = document;
        DocumentProblem = documentProblem;
        Reads = reads;
        Log = log;
        LogProblem = logProblem;
    }

    public ReportFacts Facts { get; }

    /// <summary>When it was gathered: the zip's name and its files' times.</summary>
    public DateTimeOffset At { get; }

    /// <summary>The open document as it stands, unsaved changes too, written afresh into the zip (never the maker's file,
    /// which is neither read nor touched); null with no document open, or one that couldn't be written.</summary>
    public ReportFile? Document { get; }

    /// <summary>Why the document isn't in the zip though one is open: Swarf couldn't write it as it stands.</summary>
    public string? DocumentProblem { get; }

    /// <summary>How many files the document reads by path (an STL, a picture): named in it, not in the zip.</summary>
    public int Reads { get; }

    /// <summary>Swarf's fault log, each file of it as the zip holds it (the older first), the home folder as ~.</summary>
    public IReadOnlyList<ReportFile> Log { get; }

    /// <summary>Why the log isn't in the zip: it couldn't be read.</summary>
    public string? LogProblem { get; }

    /// <summary>Whether the log is empty: no fault has been written (or it couldn't be read, said apart).</summary>
    public bool LogEmpty => Log.All(f => f.Data.Length == 0);

    /// <summary>The zip's name: Swarf's, and when, to the second, so two reports never share one.</summary>
    public string ZipName => $"swarf-report-{At.UtcDateTime.ToString("yyyy-MM-dd-HHmmss", CultureInfo.InvariantCulture)}.zip";

    /// <summary>
    /// Gathers a report. <paramref name="write"/> writes the open document as it stands (null with none open), and its
    /// name is <paramref name="name"/> (null for one never saved). <paramref name="log"/> reads the fault log's files.
    /// Nothing is written anywhere.
    /// </summary>
    public static ProblemReport Gather(ReportFacts facts, DateTimeOffset at, string? name, Func<string>? write, int reads, Func<IReadOnlyList<(string Name, string Text)>> log)
    {
        ReportFile? document = null;
        string? documentProblem = null;
        if (write is not null)
        {
            try
            {
                document = new ReportFile(DocumentName(name), Encoding.UTF8.GetBytes(write()), "your graph as it stands, with any unsaved changes");
            }
            catch (Core.Files.GraphFileException e)
            {
                // The file's own checks refused it (C23): said, and the report made without it, as the log matters more.
                documentProblem = $"Swarf couldn't write your graph as it stands, so it isn't in the zip. {e.Message}";
            }
        }

        IReadOnlyList<ReportFile> files = [];
        string? logProblem = null;
        try
        {
            files = [.. log().Select(f => new ReportFile(f.Name, Encoding.UTF8.GetBytes(Private(f.Text, facts.Home)), "Swarf's fault log, shown below in full"))];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            logProblem = "Swarf's fault log couldn't be read, so it isn't in the zip. Write in the message what happened, as fully as you can.";
        }

        return new ProblemReport(facts, at, document, documentProblem, write is null ? 0 : reads, files, logProblem);
    }

    /// <summary>The versions file: Swarf's version and commit, Kerf's, the head, the system, the runtime, and when.</summary>
    public string Versions(bool includeDocument)
    {
        var about = Facts.About;
        var document = Document is null
            ? DocumentProblem is null ? "none open" : "open, but it couldn't be written"
            : includeDocument ? $"{Document.Name}, as it stands" : "left out by the maker";
        var lines = new[]
        {
            $"Swarf {about.SwarfVersion}{(about.Commit is { } commit ? $", commit {commit}" : ", commit not recorded")}",
            $"Kerf {about.KerfVersion}",
            $"Head: {Facts.Head}",
            $"System: {Facts.System}",
            $"Runtime: {Facts.Runtime}",
            $"Gathered: {At.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss'Z'", CultureInfo.InvariantCulture)}",
            $"Document: {document}",
        };
        return Private(string.Join("\n", lines) + "\n", Facts.Home);
    }

    /// <summary>What the zip holds, in its order: the document (if it's included), the log's files, the versions.</summary>
    public IReadOnlyList<ReportFile> Files(bool includeDocument) =>
    [
        .. includeDocument && Document is not null ? [Document] : Array.Empty<ReportFile>(),
        .. Log,
        new ReportFile(VersionsName, Encoding.UTF8.GetBytes(Versions(includeDocument)), "the versions of Swarf and Kerf, your system, and which app"),
    ];

    /// <summary>The zip, holding exactly <see cref="Files"/>: each file's time is when the report was gathered, so the
    /// same report makes the same zip.</summary>
    public byte[] Zip(bool includeDocument)
    {
        using var buffer = new MemoryStream();
        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var file in Files(includeDocument))
            {
                var entry = zip.CreateEntry(file.Name, CompressionLevel.Optimal);
                entry.LastWriteTime = At;
                using var stream = entry.Open();
                stream.Write(file.Data);
            }
        }

        return buffer.ToArray();
    }

    /// <summary>The mail's subject: what it is, and which Swarf.</summary>
    public string Subject => $"A problem in Swarf {Facts.About.Version}";

    /// <summary>The mail's body: where the zip is to attach, headings for the maker to write under, and the versions.
    /// Lines end CRLF, as a mail link's must (RFC 6068).</summary>
    public string Body(bool includeDocument, bool downloaded)
    {
        var attach = downloaded
            ? $"Please attach the zip your browser has downloaded, {ZipName}, before you send this."
            : $"Please attach the zip Swarf has made, {ZipName}, before you send this: Swarf has opened its folder.";
        var lines = new List<string>
        {
            attach,
            "",
            "What I did, one step a line:",
            "",
            "",
            "What I expected:",
            "",
            "",
            "What happened instead:",
            "",
            "",
        };
        if (!includeDocument && Document is not null)
        {
            lines.Add("I left my document out of the zip. If you can, attach a smaller graph that shows the problem: delete nodes until it only just still happens.");
            lines.Add("");
        }

        var about = Facts.About;
        lines.Add("--");
        lines.Add($"Swarf {about.Version} on Kerf {about.KerfVersion}, {Facts.Head}, {Facts.System}, {Facts.Runtime}");
        return Private(string.Join("\r\n", lines), Facts.Home);
    }

    /// <summary>
    /// The mail link: to <see cref="Address"/>, its subject and body encoded, no longer than <paramref name="limit"/>
    /// characters. A body that won't fit is cut short at a whole character, and says so; a link is always made.
    /// </summary>
    public Uri Mail(bool includeDocument, bool downloaded, int limit = MailLimit)
    {
        var head = $"mailto:{Address}?subject={Uri.EscapeDataString(Subject)}&body=";
        var body = Body(includeDocument, downloaded);
        var link = head + Uri.EscapeDataString(body);
        if (link.Length > limit)
        {
            // The longest start of the body that fits with the note, found by halving: encoding makes each character 1 to
            // 12 long, so the length can't be worked out from the characters.
            var (fits, over) = (0, body.Length);
            while (over - fits > 1)
            {
                var mid = (fits + over) / 2;
                if ((head + Uri.EscapeDataString(Start(body, mid) + CutShort)).Length <= limit)
                {
                    fits = mid;
                }
                else
                {
                    over = mid;
                }
            }

            link = head + Uri.EscapeDataString(Start(body, fits) + CutShort);
        }

        return new Uri(link);
    }

    // The first characters of a text, never half of a pair that makes one character.
    private static string Start(string text, int length) =>
        length > 0 && length < text.Length && char.IsHighSurrogate(text[length - 1]) ? text[..(length - 1)] : text[..length];

    /// <summary>The document's name in the zip: its own, without any folder, or "untitled.swarf" for one never saved.</summary>
    internal static string DocumentName(string? name)
    {
        var plain = string.IsNullOrWhiteSpace(name) ? "untitled.swarf" : name.Replace('\\', '/').Split('/')[^1];
        plain = string.Concat(plain.Select(c => Path.GetInvalidFileNameChars().Contains(c) || c is ':' or '*' or '?' or '"' or '<' or '>' or '|' ? '_' : c));
        return plain.EndsWith(".swarf", StringComparison.OrdinalIgnoreCase) ? plain : plain + ".swarf";
    }

    /// <summary>
    /// A text with the maker's home folder written as ~: the folder names the maker (their account's name), and isn't
    /// needed to read a fault. Only where it is a whole folder (followed by a separator, a quote, a space or the end), so a
    /// longer name that starts the same is left as it is. Ignoring case on Windows, whose paths do.
    /// </summary>
    public static string Private(string text, string? home)
    {
        if (string.IsNullOrEmpty(home) || home.Length < 2)
        {
            return text;
        }

        var options = OperatingSystem.IsWindows() ? RegexOptions.IgnoreCase | RegexOptions.CultureInvariant : RegexOptions.CultureInvariant;
        return Regex.Replace(text, Regex.Escape(home.TrimEnd('/', '\\')) + @"(?=[/\\\s""':]|$)", "~", options | RegexOptions.Multiline);
    }

    /// <summary>A size in the maker's words, in bytes, KB or MB, the same in every culture.</summary>
    public static string Size(long bytes) => bytes switch
    {
        < 1024 => $"{bytes} bytes",
        < 1024 * 1024 => $"{(bytes / 1024.0).ToString("0.#", CultureInfo.InvariantCulture)} KB",
        _ => $"{(bytes / (1024.0 * 1024)).ToString("0.#", CultureInfo.InvariantCulture)} MB",
    };
}
