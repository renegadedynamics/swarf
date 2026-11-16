using Anthropic.Models.Beta.Messages;

namespace Kerf.Swarf.Chat;

/// <summary>
/// A picture or a PDF the maker gives Claude with a message (owner, 16 November 2026: Claude modelling real objects from
/// text alone was inaccurate): a photo of the object, a drawing, a datasheet. Claude sees it as it is.
/// </summary>
public sealed record Attachment
{
    // The API's limits: 10 MB an image once base64-encoded (so about 7.5 MB of file), and 32 MB a request for PDFs.
    public const long MaxImageBytes = 7_500_000, MaxPdfBytes = 30_000_000;

    private Attachment(string name, string mediaType, byte[] data) => (Name, MediaType, Data) = (name, mediaType, data);

    public string Name { get; }

    /// <summary>image/jpeg, image/png, image/gif, image/webp or application/pdf.</summary>
    public string MediaType { get; }

    public byte[] Data { get; }

    public bool IsPdf => MediaType == "application/pdf";

    /// <summary>
    /// An attachment from a file's bytes, its kind told by its contents rather than its name; or why it can't be one, in
    /// words, so the panel can say so rather than send something the API will refuse.
    /// </summary>
    public static (Attachment? Attachment, string? Problem) From(string name, byte[] data)
    {
        var type = Sniff(data);
        if (type is null)
        {
            return (null, $"{name} isn't a picture (JPEG, PNG, GIF or WebP) or a PDF, so Claude can't look at it.");
        }

        var limit = type == "application/pdf" ? MaxPdfBytes : MaxImageBytes;
        if (data.Length > limit)
        {
            return (null, $"{name} is {data.Length / 1_000_000.0:0.#} MB; Claude takes {(type == "application/pdf" ? "PDFs" : "pictures")} up to " +
                          $"{limit / 1_000_000.0:0.#} MB. Make it smaller and attach it again.");
        }

        return (new Attachment(name, type, data), null);
    }

    // What the bytes are: each format starts with its own signature.
    private static string? Sniff(byte[] d)
    {
        bool Starts(params byte[] s) => d.Length >= s.Length && d.AsSpan(0, s.Length).SequenceEqual(s);
        if (Starts(0xFF, 0xD8, 0xFF)) return "image/jpeg";
        if (Starts(0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A)) return "image/png";
        if (Starts("GIF87a"u8.ToArray()) || Starts("GIF89a"u8.ToArray())) return "image/gif";
        if (Starts("RIFF"u8.ToArray()) && d.Length >= 12 && d.AsSpan(8, 4).SequenceEqual("WEBP"u8)) return "image/webp";
        if (Starts("%PDF-"u8.ToArray())) return "application/pdf";
        return null;
    }

    /// <summary>The attachment as a block of the maker's message.</summary>
    internal BetaContentBlockParam Block() => IsPdf
        ? new BetaRequestDocumentBlock { Source = new BetaBase64PdfSource { Data = Convert.ToBase64String(Data) }, Title = Name }
        : new BetaImageBlockParam
        {
            Source = new BetaBase64ImageSource
            {
                Data = Convert.ToBase64String(Data),
                MediaType = MediaType switch
                {
                    "image/jpeg" => Anthropic.Models.Beta.Messages.MediaType.ImageJpeg,
                    "image/gif" => Anthropic.Models.Beta.Messages.MediaType.ImageGif,
                    "image/webp" => Anthropic.Models.Beta.Messages.MediaType.ImageWebP,
                    _ => Anthropic.Models.Beta.Messages.MediaType.ImagePng,
                },
            },
        };
}
