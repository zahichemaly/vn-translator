using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace Vnt.Core.Storage;

/// <summary>A JSON file with a format version, so older versions of vnt can refuse files they don't understand.</summary>
public interface IVersionedFile
{
    int FormatVersion { get; }
}

/// <summary>Reads and writes vnt's JSON files.</summary>
public static class JsonFiles
{
    /// <summary>The newest file format this version of vnt understands.</summary>
    public const int CurrentFormatVersion = 1;

    public static async Task<T> ReadAsync<T>(string path, JsonTypeInfo<T> typeInfo, CancellationToken cancellationToken)
        where T : class
    {
        T? value;
        try
        {
            await using FileStream stream = File.OpenRead(path);
            value = await JsonSerializer.DeserializeAsync(stream, typeInfo, cancellationToken);
        }
        catch (JsonException ex)
        {
            throw new VntException($"{path} isn't valid: {ex.Message}", ex);
        }

        if (value is null)
        {
            throw new VntException($"{path} is empty.");
        }

        if (value is IVersionedFile { FormatVersion: > CurrentFormatVersion } versioned)
        {
            throw new VntException(
                $"{path} was written by a newer version of vnt (format {versioned.FormatVersion}). Update vnt to open it.");
        }

        return value;
    }

    /// <summary>Writes through a temporary file, so an interrupted write never leaves a half-written file behind.</summary>
    public static async Task WriteAsync<T>(string path, T value, JsonTypeInfo<T> typeInfo, CancellationToken cancellationToken)
    {
        string? directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        string temporary = path + ".tmp";
        await using (FileStream stream = File.Create(temporary))
        {
            await JsonSerializer.SerializeAsync(stream, value, typeInfo, cancellationToken);
            stream.WriteByte((byte)'\n');
        }

        File.Move(temporary, path, overwrite: true);
    }
}
