using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Windows.Security.Credentials.UI;

namespace MarkdownMkII.Services;

/// <summary>Device-only key wrapping. The consent dialog alone is never an unlock credential.</summary>
internal static class WindowsHelloProtection
{
    private static readonly CngProvider Provider = new("Microsoft Passport Key Storage Provider");
    private static string FilePath => Path.Combine(AppPaths.Root, "windows-hello.json");
    private sealed record DeviceCredential(string ArchiveId, string KeyName, byte[] WrappedKey);

    private static Task<bool>? availability;
    private static DateTimeOffset availabilityTime;
    internal static Task<bool> AvailableAsync()
    {
        if (availability is null || DateTimeOffset.UtcNow - availabilityTime > TimeSpan.FromMinutes(1))
        {
            availabilityTime = DateTimeOffset.UtcNow;
            availability = CheckAvailabilityAsync();
        }
        return availability;
    }
    private static async Task<bool> CheckAvailabilityAsync()
    {
        try { return await UserConsentVerifier.CheckAvailabilityAsync() == UserConsentVerifierAvailability.Available; }
        catch { return false; }
    }

    /// <summary>False also when the key cannot be checked (PIN removed, TPM reset, provider disabled), so the password stays usable.</summary>
    internal static async Task<bool> IsEnabledAsync()
    {
        var archive = await NoteArchive.Database.ArchiveIdentityAsync();
        return await Task.Run(() =>
        {
            if (Read() is not { } credential || credential.ArchiveId != archive) return false;
            try { return CngKey.Exists(credential.KeyName, Provider); }
            catch (CryptographicException ex)
            {
                DiagnosticsService.LogError("Security", "Windows Hello key could not be checked", ex);
                return false;
            }
        });
    }

    /// <summary>Whether this archive has an enrollment file, whatever the state of its key.</summary>
    internal static async Task<bool> IsEnrolledAsync()
    {
        var archive = await NoteArchive.Database.ArchiveIdentityAsync();
        return await Task.Run(() => Read()?.ArchiveId == archive);
    }

    // Windows Hello prompts run outside the archive's serialization, so an open prompt never holds up saves
    // or a lock: the archive is entered only for the password check and the wrapping, which show no UI.
    internal static async Task<bool> EnableAsync(string password, nint window)
    {
        // Checked first, so a wrong password never leads to a Windows Hello prompt.
        if (await NoteArchive.Database.TryWrapForDeviceAsync(password, _ => []) is null) return false;
        var archive = await NoteArchive.Database.ArchiveIdentityAsync();
        var name = System.Security.Principal.WindowsIdentity.GetCurrent().User!.Value + "//MarkdownMkII/" + archive + "/" + Guid.NewGuid().ToString("N");
        try
        {
            byte[]? wrapped;
            using (var rsa = await Task.Run(() => CreateKey(name, window)))
                wrapped = await NoteArchive.Database.TryWrapForDeviceAsync(password, bytes => rsa.Encrypt(bytes, RSAEncryptionPadding.OaepSHA256));
            if (wrapped is null)
            {
                await Task.Run(() => DeleteKey(name));
                return false;
            }
            await Task.Run(() =>
            {
                var previous = Read();
                var temporary = FilePath + ".tmp";
                File.WriteAllText(temporary, JsonSerializer.Serialize(new DeviceCredential(archive, name, wrapped)));
                File.Move(temporary, FilePath, true);
                DeleteKey(previous?.KeyName);
            });
            return true;
        }
        catch { await Task.Run(() => DeleteKey(name)); throw; }
    }

    // Creates the device key and proves a full round trip, which needs the Hello gesture.
    private static RSACng CreateKey(string name, nint window)
    {
        var parameters = new CngKeyCreationParameters
        {
            Provider = Provider, ExportPolicy = CngExportPolicies.None,
            KeyUsage = CngKeyUsages.Decryption, ParentWindowHandle = window
        };
        parameters.Parameters.Add(new CngProperty("Length", BitConverter.GetBytes(2048), CngPropertyOptions.None));
        parameters.Parameters.Add(new CngProperty("NgcCacheType", BitConverter.GetBytes(1), CngPropertyOptions.None));
        using var key = CngKey.Create(CngAlgorithm.Rsa, name, parameters);
        RequireProtectedKey(key, window);
        var rsa = new RSACng(key);
        try
        {
            // Enrollment must establish that this exact provider supports OAEP and user verification.
            var probe = RandomNumberGenerator.GetBytes(32);
            var unwrapped = DecryptPinned(rsa, rsa.Encrypt(probe, RSAEncryptionPadding.OaepSHA256));
            try
            {
                if (!CryptographicOperations.FixedTimeEquals(probe, unwrapped)) throw new CryptographicException();
            }
            finally { CryptographicOperations.ZeroMemory(unwrapped); }
            return rsa;
        }
        catch { rsa.Dispose(); throw; }
    }

    internal static async Task UnlockAsync(nint window)
    {
        var archive = await NoteArchive.Database.ArchiveIdentityAsync();
        var key = await Task.Run(() =>
        {
            var credential = Read();
            if (credential is null || credential.ArchiveId != archive) throw new CryptographicException();
            using var cng = CngKey.Open(credential.KeyName, Provider);
            RequireProtectedKey(cng, window);
            using var rsa = new RSACng(cng);
            return DecryptPinned(rsa, credential.WrappedKey);
        });
        // The archive adopts and wipes the key; the final wipe covers a failure before it does.
        try { await NoteArchive.Database.UnlockWithDeviceAsync(() => key); }
        finally { CryptographicOperations.ZeroMemory(key); }
    }

    // The plaintext is written straight into pinned buffers, so the GC never leaves an unwiped copy of the key.
    private static byte[] DecryptPinned(RSA rsa, byte[] cipher)
    {
        var buffer = GC.AllocateArray<byte>(rsa.KeySize / 8, pinned: true);
        try
        {
            if (!rsa.TryDecrypt(cipher, buffer, RSAEncryptionPadding.OaepSHA256, out var written)) throw new CryptographicException();
            var result = GC.AllocateArray<byte>(written, pinned: true);
            buffer.AsSpan(0, written).CopyTo(result);
            return result;
        }
        finally { CryptographicOperations.ZeroMemory(buffer); }
    }

    private static void RequireProtectedKey(CngKey key, nint window)
    {
        var policy = key.GetProperty("NgcCacheType", CngPropertyOptions.None).GetValue();
        if (policy is null || policy.Length < 4 || !Equals(key.Provider, Provider) || key.ExportPolicy != CngExportPolicies.None || !Equals(key.Algorithm, CngAlgorithm.Rsa) || key.KeyUsage != CngKeyUsages.Decryption ||
            BitConverter.ToInt32(policy) != 1)
            throw new CryptographicException("Windows Hello key policy is unavailable.");
        key.ParentWindowHandle = window;
        key.SetProperty(new("PinCacheIsGestureRequired", BitConverter.GetBytes(1), CngPropertyOptions.None));
        key.SetProperty(new("Use Context", Encoding.Unicode.GetBytes("Markdown MkII\0"), CngPropertyOptions.None));
    }

    internal static Task DisableAsync() => Task.Run(() =>
    {
        var credential = Read();
        if (File.Exists(FilePath)) File.Delete(FilePath);
        DeleteKey(credential?.KeyName);
    });

    private static DeviceCredential? Read()
    {
        try { return File.Exists(FilePath) ? JsonSerializer.Deserialize<DeviceCredential>(File.ReadAllText(FilePath)) : null; }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) { return null; }
    }

    private static void DeleteKey(string? name)
    {
        if (name is null) return;
        try
        {
            if (!CngKey.Exists(name, Provider)) return;
            using var key = CngKey.Open(name, Provider);
            key.Delete();
        }
        catch (CryptographicException) { /* Never remove or fall back to a less protected provider. */ }
    }
}
