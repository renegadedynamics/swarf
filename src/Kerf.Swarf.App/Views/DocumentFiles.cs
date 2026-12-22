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

    /// <summary>Asks for a file to import (STEP, STL, SVG, DXF): its name, where it is on a disk if it is on one (never in
    /// the browser), and its content, read off the UI thread; null if the maker cancels. Only that file is read.</summary>
    Task<(string Name, string? Path, byte[] Data)?> ChooseImportAsync() => Task.FromResult<(string, string?, byte[])?>(null);

    /// <summary>Asks for a picture to draw over (PNG, JPEG), as <see cref="ChooseImportAsync"/> asks for any import.</summary>
    Task<(string Name, string? Path, byte[] Data)?> ChoosePictureAsync() => ChooseImportAsync();
}

/// <summary>Avalonia's storage provider: file dialogs on the desktop, the browser's file pickers in the browser.</summary>
public sealed class StorageFiles(Func<TopLevel?> top) : IDocumentFiles
{
    private static readonly FilePickerFileType SwarfFiles = new("Swarf graphs") { Patterns = ["*.swarf"], MimeTypes = ["application/json"] };
    private IStorageFile? _current;

    /// <summary>
    /// Set by the browser head where the browser has no save picker (Firefox, Safari): saves and exports are downloads
    /// of the file, named as suggested. Avalonia's own fallback there (a polyfill) wrote "[object Object]" into the file
    /// in place of its contents.
    /// </summary>
    public static Func<byte[], string, Task>? Download { get; set; }

    private IStorageProvider Storage => top()?.StorageProvider ?? throw new InvalidOperationException("No window to show a file dialog in.");

    public async Task<(string Name, byte[] Data)?> OpenAsync()
    {
        var files = await Storage.OpenFilePickerAsync(new FilePickerOpenOptions { Title = "Open a graph", FileTypeFilter = [SwarfFiles, FilePickerFileTypes.All] });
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
        if (Download is { } download)
        {
            await download(data, suggestedName);
            return suggestedName;
        }

        var file = ask || _current is null
            ? await Storage.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "Save the graph", SuggestedFileName = suggestedName, DefaultExtension = "swarf", FileTypeChoices = [SwarfFiles],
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
        if (Download is { } download)
        {
            await download(data, suggestedName);
            return suggestedName;
        }

        var file = await Storage.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Export", SuggestedFileName = suggestedName, DefaultExtension = extension,
            FileTypeChoices = [new FilePickerFileType(typeName) { Patterns = [$"*.{extension}"] }],
        });
        if (file is null)
        {
            return null;
        }

        // On a disk, written whole beside it and moved into place, so a slicer watching it never reads half a file
        // (Core.Export.WholeFiles); elsewhere (a browser's file), as the platform writes it.
        if (!OperatingSystem.IsBrowser() && file.TryGetLocalPath() is { } local)
        {
            await Core.Export.WholeFiles.WriteAsync(local, data);
            return file.Name;
        }

        await Write(file, data);
        return file.Name;
    }

    private static readonly FilePickerFileType ImportFiles = new("STEP, FreeCAD, BREP, STL, 3MF, glTF, SVG and DXF files, pictures and fonts")
    {
        Patterns = ["*.step", "*.stp", "*.FCStd", "*.fcstd", "*.FCSTD", "*.stl", "*.3mf", "*.glb", "*.gltf", "*.brep", "*.brp", "*.GLB", "*.GLTF", "*.BREP", "*.BRP", "*.svg", "*.dxf", "*.png", "*.jpg", "*.jpeg", "*.STEP", "*.STP", "*.STL", "*.3MF", "*.SVG", "*.DXF", "*.PNG", "*.JPG", "*.JPEG",
                    "*.ttf", "*.otf", "*.ttc", "*.otc", "*.TTF", "*.OTF", "*.TTC", "*.OTC"],
        MimeTypes = ["model/step", "model/stl", "model/3mf", "model/gltf-binary", "model/gltf+json", "image/svg+xml", "image/vnd.dxf", "image/png", "image/jpeg", "font/ttf", "font/otf", "font/collection", "application/octet-stream"],
    };

    private static readonly FilePickerFileType PictureFiles = new("Pictures (PNG, JPEG)")
    {
        Patterns = ["*.png", "*.jpg", "*.jpeg", "*.PNG", "*.JPG", "*.JPEG"],
        MimeTypes = ["image/png", "image/jpeg"],
    };

    public async Task<(string Name, string? Path, byte[] Data)?> ChoosePictureAsync()
    {
        var files = await Storage.OpenFilePickerAsync(new FilePickerOpenOptions { Title = "A picture to draw over", FileTypeFilter = [PictureFiles, FilePickerFileTypes.All] });
        return files.Count == 0 ? null : await Read(files[0]);
    }

    public async Task<(string Name, string? Path, byte[] Data)?> ChooseImportAsync()
    {
        var files = await Storage.OpenFilePickerAsync(new FilePickerOpenOptions { Title = "Import a file", FileTypeFilter = [ImportFiles, FilePickerFileTypes.All] });
        return files.Count == 0 ? null : await Read(files[0]);
    }

    /// <summary>A file the maker chose or dropped, read whole (within Swarf's limit for an import) off the UI thread.</summary>
    public static async Task<(string Name, string? Path, byte[] Data)?> Read(IStorageFile file)
    {
        var path = OperatingSystem.IsBrowser() ? null : file.TryGetLocalPath();
        await using var stream = await file.OpenReadAsync();
        using var buffer = new MemoryStream();
        var chunk = new byte[1 << 20];
        int n;
        while ((n = await stream.ReadAsync(chunk)) > 0)
        {
            if (buffer.Length + n > Core.Imports.ImportFiles.MaxBytes)
            {
                throw new Core.Imports.ImportException("swarf.import-too-large",
                    $"{file.Name} is larger than the {Core.Values.FileValue.Bytes(Core.Imports.ImportFiles.MaxBytes)} Swarf imports.", null);
            }

            buffer.Write(chunk, 0, n);
        }

        return (file.Name, path, buffer.ToArray());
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
        // A shorter save mustn't leave the old end behind. Not in the browser: there the file starts empty, and the
        // download Firefox and Safari save through (Avalonia's polyfill) wrote the truncation into the file as text.
        if (stream.CanSeek && !OperatingSystem.IsBrowser())
        {
            stream.SetLength(0);
        }

        await stream.WriteAsync(data);
    }
}
