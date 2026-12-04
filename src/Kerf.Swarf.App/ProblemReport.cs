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

    private ProblemReport(ReportFacts facts, DateTimeOffset at, ReportFile? document, string? documentProblem, IReadOnlyList<string> paths, int embedded,
                          IReadOnlyList<ReportFile> log, string? logProblem)
    {
        Facts = facts;
        At = at;
        Document = document;
        DocumentProblem = documentProblem;
        Paths = paths;
        Embedded = embedded;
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

    /// <summary>The paths of the files the document reads by path (an STL, a picture), as the zip's copy of the document
    /// has them, those that begin in the home folder with ~ for it: they are in it, the files themselves aren't in the zip.</summary>
    public IReadOnlyList<string> Paths { get; }

    /// <summary>How many files are embedded in the document (imported into it): they go in with it.</summary>
    public int Embedded { get; }

    /// <summary>Swarf's fault log, each file of it as the zip holds it (the older first), the home folder as ~.</summary>
    public IReadOnlyList<ReportFile> Log { get; }

    /// <summary>Why the log isn't in the zip: it couldn't be read.</summary>
    public string? LogProblem { get; }

    /// <summary>Whether the log is empty: no fault has been written (or it couldn't be read, said apart). A file of the log
    /// with nothing in it isn't in <see cref="Log"/>, so isn't in the zip either.</summary>
    public bool LogEmpty => Log.Count == 0;

    /// <summary>The zip's name: Swarf's, and when, to the second, so two reports never share one.</summary>
    public string ZipName => $"swarf-report-{At.UtcDateTime.ToString("yyyy-MM-dd-HHmmss", CultureInfo.InvariantCulture)}.zip";

    /// <summary>
    /// Gathers a report of an open graph (null with none open): its files kept by path have the home folder written as ~
    /// in the zip's copy (they aren't in the zip, so it opens with them missing either way), and their paths are said;
    /// files embedded in it go in with it. Nothing is written anywhere.
    /// </summary>
    public static ProblemReport Gather(ReportFacts facts, DateTimeOffset at, string? name, Core.Graphs.Graph? graph, Core.Operations.Registry registry,
                                       Func<IReadOnlyList<(string Name, string Text)>> log)
    {
        if (graph is null)
        {
            return Gather(facts, at, name, null, [], 0, log);
        }

        var kept = graph;
        var paths = new List<string>();
        var embedded = 0;
        foreach (var (node, parameter, file) in Core.Imports.ImportFiles.Files(graph))
        {
            if (file.IsEmbedded)
            {
                embedded++;
            }
            else if (file.Path is { } path)
            {
                var written = Private(path, facts.Home, atStart: true);
                paths.Add(written);
                if (written != path)
                {
                    kept = kept.Replace(kept[node.Id].WithArgument(parameter, new Core.Graphs.Literal(file with { Path = written })));
                }
            }
        }

        return Gather(facts, at, name, () => Core.Files.GraphFile.Write(kept, registry), paths, embedded, log);
    }

    /// <summary>
    /// Gathers a report. <paramref name="write"/> writes the open document as it stands (null with none open), and its
    /// name is <paramref name="name"/> (null for one never saved); <paramref name="paths"/> are the paths in it of files
    /// it reads, as written, and <paramref name="embedded"/> how many it holds. <paramref name="log"/> reads the fault
    /// log's files. Nothing is written anywhere.
    /// </summary>
    public static ProblemReport Gather(ReportFacts facts, DateTimeOffset at, string? name, Func<string>? write, IReadOnlyList<string> paths, int embedded,
                                       Func<IReadOnlyList<(string Name, string Text)>> log)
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
            // A file of the log with nothing in it is left out, so the zip and the preview agree that there is no log.
            files = [.. log().Where(f => f.Text.Length > 0)
                             .Select(f => new ReportFile(f.Name, Encoding.UTF8.GetBytes(Private(f.Text, facts.Home)), "Swarf's fault log, shown below in full"))];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            logProblem = "Swarf's fault log couldn't be read, so it isn't in the zip. Write in the message what happened, as fully as you can.";
        }

        return write is null || document is null
            ? new ProblemReport(facts, at, document, documentProblem, [], 0, files, logProblem)
            : new ProblemReport(facts, at, document, documentProblem, paths, embedded, files, logProblem);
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
            : $"Please attach the zip Swarf has made, {ZipName}, before you send this. It is in the reports folder in Swarf's own folder, which Swarf tried to open beside this message.";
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

    /// <summary>The whole message to copy, where the mail program didn't open or the maker writes from elsewhere: the
    /// address, the subject and the body, never cut.</summary>
    public string Message(bool includeDocument, bool downloaded) =>
        $"To: {Address}\r\nSubject: {Subject}\r\n\r\n{Body(includeDocument, downloaded)}";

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

    // The first characters of a text, never half of a pair that makes one character, nor a line's end split in two.
    private static string Start(string text, int length) =>
        length > 0 && length < text.Length && (char.IsHighSurrogate(text[length - 1]) || (text[length - 1] == '\r' && text[length] == '\n'))
            ? text[..(length - 1)]
            : text[..length];

    /// <summary>The document's name in the zip: its own, without any folder, or "untitled.swarf" for one never saved.</summary>
    internal static string DocumentName(string? name)
    {
        var plain = string.IsNullOrWhiteSpace(name) ? "untitled.swarf" : name.Replace('\\', '/').Split('/')[^1];
        plain = string.Concat(plain.Select(c => Path.GetInvalidFileNameChars().Contains(c) || c is ':' or '*' or '?' or '"' or '<' or '>' or '|' ? '_' : c));
        return plain.EndsWith(".swarf", StringComparison.OrdinalIgnoreCase) ? plain : plain + ".swarf";
    }

    /// <summary>
    /// A text with the maker's home folder written as ~: the folder names the maker (their account's name), and isn't
    /// needed to read a fault. Found as written with either separator (C:\Users\maker, C:/Users/maker) and as JSON escapes
    /// it (C:\\Users\\maker), wherever it is a whole folder: followed by a separator, the end, or anything that can't go
    /// on a folder's name (a space, a quote, a bracket, punctuation and then not a name), so a longer name that starts the
    /// same is left as it is. Ignoring case on Windows and macOS, whose disks do by default (<paramref name="ignoreCase"/>,
    /// this system's unless given).
    /// </summary>
    /// <param name="atStart">Only where the text begins with it: a path of a document's, where a relative path that passes
    /// through the home folder (<c>../../Users/maker/x.stl</c>) must stay as it is, or it would name nothing.</param>
    public static string Private(string text, string? home, bool? ignoreCase = null, bool atStart = false)
    {
        var trimmed = home?.TrimEnd('/', '\\');
        if (string.IsNullOrEmpty(trimmed) || trimmed.Length < 2)
        {
            return text;
        }

        // Each separator as itself, the other, or JSON's escaped backslash.
        var pattern = string.Concat(trimmed.Select(c => c is '/' or '\\' ? @"(?:/|\\\\|\\)" : Regex.Escape(c.ToString())));
        var options = RegexOptions.CultureInvariant | RegexOptions.Multiline;
        if (ignoreCase ?? (OperatingSystem.IsWindows() || OperatingSystem.IsMacOS()))
        {
            options |= RegexOptions.IgnoreCase;
        }

        // Not followed by a character of a name, nor by a dot or hyphen that goes on into one (maker.old is another folder).
        return Regex.Replace(text, (atStart ? @"\A" : "") + pattern + @"(?![\p{L}\p{N}_]|[.\-][\p{L}\p{N}_])", "~", options);
    }

    /// <summary>A size in the maker's words, in bytes, KB or MB, the same in every culture.</summary>
    public static string Size(long bytes) => bytes switch
    {
        < 1024 => $"{bytes} bytes",
        < 1024 * 1024 => $"{(bytes / 1024.0).ToString("0.#", CultureInfo.InvariantCulture)} KB",
        _ => $"{(bytes / (1024.0 * 1024)).ToString("0.#", CultureInfo.InvariantCulture)} MB",
    };
}
