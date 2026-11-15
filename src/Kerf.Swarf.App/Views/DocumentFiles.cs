using Avalonia.Controls;
using Avalonia.Platform.Storage;

namespace Kerf.Swarf.App.Views;

/// <summary>Where documents are opened from and saved to: the platform's file dialogs in the app, a stand-in in tests.</summary>
public interface IDocumentFiles
{
    /// <summary>Asks for a file to open; null if the user cancels.</summary>
    Task<(string Name, byte[] Data)?> OpenAsync();

    /// <summary>Saves, to the file last opened or saved unless <paramref name="ask"/> or there is none; returns the
    /// file's name, or null if the user cancels.</summary>
    Task<string?> SaveAsync(byte[] data, string suggestedName, bool ask);

    /// <summary>Saves something else (exported C#) to a file the user chooses; returns its name, or null.</summary>
    Task<string?> ExportAsync(byte[] data, string suggestedName, string typeName, string extension);

    /// <summary>Forgets the current file (a new document).</summary>
    void Forget();

    /// <summary>Opens a file by its path (one given on the desktop's command line, as a double-click on a .swarf file
    /// gives); null if there's no such file.</summary>
    Task<(string Name, byte[] Data)?> OpenPathAsync(string path);

    /// <summary>Where the current file is on disk, if it is on a disk (not in the browser): watched for changes made
    /// outside Swarf, such as by the swarf command line (C21).</summary>
    string? CurrentPath { get; }
}

/// <summary>Avalonia's storage provider: file dialogs on the desktop, the browser's file pickers in the browser.</summary>
public sealed class StorageFiles(Func<TopLevel?> top) : IDocumentFiles
{
    private static readonly FilePickerFileType SwarfFiles = new("Swarf sheets") { Patterns = ["*.swarf"], MimeTypes = ["application/json"] };
    private IStorageFile? _current;

    private IStorageProvider Storage => top()?.StorageProvider ?? throw new InvalidOperationException("No window to show a file dialog in.");

    public async Task<(string Name, byte[] Data)?> OpenAsync()
    {
        var files = await Storage.OpenFilePickerAsync(new FilePickerOpenOptions { Title = "Open a sheet", FileTypeFilter = [SwarfFiles, FilePickerFileTypes.All] });
        if (files.Count == 0)
        {
            return null;
        }

        await using var stream = await files[0].OpenReadAsync();
        using var buffer = new MemoryStream();
        await stream.CopyToAsync(buffer);
        _current = files[0];
        return (files[0].Name, buffer.ToArray());
    }

    public async Task<string?> SaveAsync(byte[] data, string suggestedName, bool ask)
    {
        var file = ask || _current is null
            ? await Storage.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "Save the sheet", SuggestedFileName = suggestedName, DefaultExtension = "swarf", FileTypeChoices = [SwarfFiles],
            })
            : _current;
        if (file is null)
        {
            return null;
        }

        await Write(file, data);
        _current = file;
        return file.Name;
    }

    public async Task<string?> ExportAsync(byte[] data, string suggestedName, string typeName, string extension)
    {
        var file = await Storage.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Export", SuggestedFileName = suggestedName, DefaultExtension = extension,
            FileTypeChoices = [new FilePickerFileType(typeName) { Patterns = [$"*.{extension}"] }],
        });
        if (file is null)
        {
            return null;
        }

        await Write(file, data);
        return file.Name;
    }

    public void Forget() => _current = null;

    public string? CurrentPath => _current?.TryGetLocalPath();

    public async Task<(string Name, byte[] Data)?> OpenPathAsync(string path)
    {
        if (await Storage.TryGetFileFromPathAsync(path) is not { } file)
        {
            return null;
        }

        await using var stream = await file.OpenReadAsync();
        using var buffer = new MemoryStream();
        await stream.CopyToAsync(buffer);
        _current = file;
        return (file.Name, buffer.ToArray());
    }

    private static async Task Write(IStorageFile file, byte[] data)
    {
        await using var stream = await file.OpenWriteAsync();
        if (stream.CanSeek)
        {
            stream.SetLength(0); // a shorter save mustn't leave the old end behind
        }

        await stream.WriteAsync(data);
    }
}
