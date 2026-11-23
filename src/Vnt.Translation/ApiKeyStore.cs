using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using Vnt.Core;

namespace Vnt.Translation;

/// <summary>Where an API key came from.</summary>
public enum ApiKeySource
{
    /// <summary>An environment variable, such as <c>ANTHROPIC_API_KEY</c>.</summary>
    Environment,

    /// <summary>Saved with <c>vnt config api-key</c>.</summary>
    Saved,
}

/// <summary>An API key and where it came from.</summary>
public sealed record ApiKey(string Value, ApiKeySource Source, string? Variable)
{
    /// <summary>The last 4 characters, for showing which key is in use without revealing it.</summary>
    public string Masked => Value.Length <= 4 ? "…" : "…" + Value[^4..];
}

/// <summary>
/// API keys for cloud providers, kept in <c>%LOCALAPPDATA%\vnt\keys.json</c>, each encrypted with Windows' per-user
/// data protection (DPAPI), so a copy of the file is useless on another account or PC. Environment variables win
/// over saved keys. Keys are never written anywhere else.
/// </summary>
public sealed class ApiKeyStore
{
    public const string FileName = "keys.json";

    private readonly string _path;
    private readonly Func<string, string?> _environment;

    /// <param name="directory">The folder for keys.json, normally <c>%LOCALAPPDATA%\vnt</c>.</param>
    /// <param name="environment">Reads environment variables; replaceable for tests.</param>
    public ApiKeyStore(string directory, Func<string, string?>? environment = null)
    {
        _path = Path.Combine(directory, FileName);
        _environment = environment ?? Environment.GetEnvironmentVariable;
    }

    /// <summary>
    /// The key to use: the environment variable (<paramref name="variable"/>) first, then the saved key for the
    /// provider. Null when there's neither.
    /// </summary>
    public ApiKey? Find(string providerId, string? variable)
    {
        if (variable is not null && _environment(variable) is { Length: > 0 } fromEnvironment)
        {
            return new ApiKey(fromEnvironment.Trim(), ApiKeySource.Environment, variable);
        }

        return Load().TryGetValue(providerId, out string? saved) ? new ApiKey(saved, ApiKeySource.Saved, null) : null;
    }

    /// <summary>Saves a provider's key, encrypted for the current Windows user.</summary>
    public void Save(string providerId, string key)
    {
        key = key.Trim();
        if (key.Length == 0)
        {
            throw new VntException("The key is empty, so nothing was saved.");
        }

        using var lease = Vnt.Core.Storage.OperationLock.Acquire(Path.GetDirectoryName(_path)!, ".vnt-keys.lock");
        Dictionary<string, string> keys = Load();
        keys[providerId] = key;
        Write(keys);
    }

    /// <summary>Deletes a provider's saved key. Returns false when there was none.</summary>
    public bool Remove(string providerId)
    {
        using var lease = Vnt.Core.Storage.OperationLock.Acquire(Path.GetDirectoryName(_path)!, ".vnt-keys.lock");
        Dictionary<string, string> keys = Load();
        if (!keys.Remove(providerId))
        {
            return false;
        }

        Write(keys);
        return true;
    }

    /// <summary>The providers with a saved key.</summary>
    public IReadOnlyDictionary<string, ApiKey> Saved() =>
        Load().ToDictionary(k => k.Key, k => new ApiKey(k.Value, ApiKeySource.Saved, null), StringComparer.OrdinalIgnoreCase);

    private Dictionary<string, string> Load()
    {
        var keys = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (!File.Exists(_path))
        {
            return keys;
        }

        try
        {
            using JsonDocument document = JsonDocument.Parse(File.ReadAllBytes(_path));
            foreach (JsonProperty property in document.RootElement.EnumerateObject())
            {
                if (property.Value.ValueKind == JsonValueKind.String && property.Value.GetString() is { } blob)
                {
                    keys[property.Name] = Encoding.UTF8.GetString(Dpapi.Unprotect(Convert.FromBase64String(blob)));
                }
            }
        }
        catch (Exception ex) when (ex is JsonException or FormatException or CryptographicFailure)
        {
            throw new VntException(
                $"The saved API keys in {_path} can't be read (they only work for the Windows account that saved them). " +
                "Save the key again with 'vnt config api-key <provider>'.", ex);
        }

        return keys;
    }

    private void Write(Dictionary<string, string> keys)
    {
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer, new JsonWriterOptions { Indented = true }))
        {
            writer.WriteStartObject();
            foreach ((string provider, string key) in keys.OrderBy(k => k.Key, StringComparer.Ordinal))
            {
                writer.WriteString(provider, Convert.ToBase64String(Dpapi.Protect(Encoding.UTF8.GetBytes(key))));
            }

            writer.WriteEndObject();
        }

        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        string temporary = _path + ".tmp";
        File.WriteAllBytes(temporary, buffer.ToArray());
        File.Move(temporary, _path, overwrite: true);
    }
}

/// <summary>Windows' data protection API (DPAPI) for the current user, called directly from crypt32.dll.</summary>
internal static class Dpapi
{
    /// <summary>Never show a prompt.</summary>
    private const int UiForbidden = 0x1;

    public static byte[] Protect(byte[] data) => Transform(data, protect: true);

    public static byte[] Unprotect(byte[] data) => Transform(data, protect: false);

    private static byte[] Transform(byte[] data, bool protect)
    {
        if (!OperatingSystem.IsWindows())
        {
            throw new VntException(
                "Saved API keys need Windows. Set the provider's environment variable instead, such as ANTHROPIC_API_KEY.");
        }

        GCHandle pinned = GCHandle.Alloc(data, GCHandleType.Pinned);
        try
        {
            var input = new DataBlob { Size = data.Length, Data = pinned.AddrOfPinnedObject() };
            bool ok = protect
                ? CryptProtectData(ref input, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, UiForbidden, out DataBlob output)
                : CryptUnprotectData(ref input, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, UiForbidden, out output);
            if (!ok)
            {
                throw new CryptographicFailure(Marshal.GetLastPInvokeError());
            }

            try
            {
                byte[] result = new byte[output.Size];
                Marshal.Copy(output.Data, result, 0, output.Size);
                return result;
            }
            finally
            {
                LocalFree(output.Data);
            }
        }
        finally
        {
            pinned.Free();
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DataBlob
    {
        public int Size;
        public IntPtr Data;
    }

    [DllImport("crypt32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern bool CryptProtectData(
        ref DataBlob dataIn, IntPtr description, IntPtr entropy, IntPtr reserved, IntPtr prompt, int flags, out DataBlob dataOut);

    [DllImport("crypt32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern bool CryptUnprotectData(
        ref DataBlob dataIn, IntPtr description, IntPtr entropy, IntPtr reserved, IntPtr prompt, int flags, out DataBlob dataOut);

    [DllImport("kernel32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern IntPtr LocalFree(IntPtr memory);
}

/// <summary>DPAPI refused to encrypt or decrypt, for example a key saved by another Windows account.</summary>
internal sealed class CryptographicFailure : Exception
{
    public CryptographicFailure(int errorCode)
        : base($"Windows data protection failed (error {errorCode}).")
    {
    }

    public CryptographicFailure()
    {
    }

    public CryptographicFailure(string message)
        : base(message)
    {
    }

    public CryptographicFailure(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
