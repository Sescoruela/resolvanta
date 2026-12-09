namespace Resolvanta.Web.Incidents;

internal sealed class IncidentAttachmentStorage
{
    private const int Mebibyte = 1024 * 1024;
    private const int NameLimit = 200;
    private static readonly byte[] PngSignature = [137, 80, 78, 71, 13, 10, 26, 10];
    private static readonly byte[] JpegSignature = [0xff, 0xd8, 0xff];
    private readonly string root;

    public IncidentAttachmentStorage(IConfiguration configuration, IWebHostEnvironment environment)
    {
        var path = configuration["IncidentAttachments:Directory"];
        root = Path.GetFullPath(string.IsNullOrWhiteSpace(path) ? "private/attachments" : path,
            environment.ContentRootPath);
        var webRoot = environment.WebRootPath ?? Path.Combine(environment.ContentRootPath, "wwwroot");
        var relative = Path.GetRelativePath(webRoot, root);
        if (relative != ".." && !relative.StartsWith($"..{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
            && !Path.IsPathRooted(relative))
            throw new InvalidOperationException("El directorio de adjuntos debe estar fuera de wwwroot.");

        MaxBytes = configuration.GetValue("IncidentAttachments:MaxBytes", 10 * Mebibyte);
        MaxFiles = configuration.GetValue("IncidentAttachments:MaxFiles", 5);
        if (MaxBytes is <= 0 or > 25 * Mebibyte || MaxFiles is <= 0 or > 100)
            throw new InvalidOperationException("Los límites de adjuntos están fuera del rango admitido.");
    }

    public int MaxBytes { get; }
    public int MaxFiles { get; }

    public static string? ReadName(string encoded)
    {
        var name = Uri.UnescapeDataString(encoded).Trim();
        if (name.Length is 0 or > NameLimit || name.Any(character =>
            char.IsControl(character) || character is '/' or '\\' or ':' or '\u202e'))
            return null;
        return name;
    }

    public async Task<(int Error, long Size, string? MediaType)> StageAsync(Guid id, string name, Stream body,
        CancellationToken cancellationToken)
    {
        var buffer = new byte[64 * 1024];
        var headerLength = await body.ReadAtLeastAsync(buffer.AsMemory(0, 8), 8, false, cancellationToken);
        var mediaType = Identify(name, buffer.AsSpan(0, headerLength));
        if (mediaType is null)
            return (StatusCodes.Status415UnsupportedMediaType, 0, null);

        long size = headerLength;
        if (size > MaxBytes)
            return (StatusCodes.Status413PayloadTooLarge, 0, null);

        Directory.CreateDirectory(root);
        await using var target = new FileStream(TemporaryPath(id), FileMode.CreateNew, FileAccess.Write,
            FileShare.None, buffer.Length, useAsync: true);
        await target.WriteAsync(buffer.AsMemory(0, headerLength), cancellationToken);
        int read;
        while ((read = await body.ReadAsync(buffer, cancellationToken)) > 0)
        {
            size += read;
            if (size > MaxBytes)
                return (StatusCodes.Status413PayloadTooLarge, 0, null);
            await target.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
        }
        await target.FlushAsync(cancellationToken);
        target.Flush(flushToDisk: true);
        return (0, size, mediaType);
    }

    public void Publish(Guid id) => File.Move(TemporaryPath(id), FinalPath(id));

    public FileStream? Open(Guid id)
    {
        try
        {
            return new FileStream(FinalPath(id), FileMode.Open, FileAccess.Read,
                FileShare.Read | FileShare.Delete, 64 * 1024, useAsync: true);
        }
        catch (FileNotFoundException)
        {
            return null;
        }
        catch (DirectoryNotFoundException)
        {
            return null;
        }
    }

    public bool Delete(Guid id, ILogger logger, bool temporary = false)
    {
        try
        {
            File.Delete(temporary ? TemporaryPath(id) : FinalPath(id));
            return true;
        }
        catch (DirectoryNotFoundException)
        {
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(exception, "No se pudo borrar el archivo privado del adjunto {AttachmentId}", id);
            return false;
        }
    }

    private string FinalPath(Guid id) => Path.Combine(root, id.ToString("N"));
    private string TemporaryPath(Guid id) => FinalPath(id) + ".part";

    private static string? Identify(string name, ReadOnlySpan<byte> prefix) =>
        Path.GetExtension(name).ToLowerInvariant() switch
        {
            ".png" when prefix.StartsWith(PngSignature) => "image/png",
            ".jpg" or ".jpeg" when prefix.StartsWith(JpegSignature) => "image/jpeg",
            ".pdf" when prefix.StartsWith("%PDF-"u8) => "application/pdf",
            _ => null
        };
}
