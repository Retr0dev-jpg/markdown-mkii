namespace MarkdownMkII.Storage.Tests;

/// <summary>Test shorthands for the credential flows, built only on the entry points the app calls.</summary>
internal static class ProtectionTestExtensions
{
    public static async Task<string> ConfigureProtectionAsync(this NoteDatabase db, string password)
        => await CommitAsync(db, await db.PrepareCredentialsAsync(CredentialChange.Configure, "", password));

    public static async Task<string> RecoverAsync(this NoteDatabase db, string recoveryCode, string password)
        => await CommitAsync(db, await db.PrepareCredentialsAsync(CredentialChange.Recover, recoveryCode, password));

    public static async Task<string> RenewRecoveryCodeAsync(this NoteDatabase db, string password)
        => await CommitAsync(db, await db.PrepareCredentialsAsync(CredentialChange.RenewRecovery, password));

    public static async Task UnlockAsync(this NoteDatabase db, string password)
    {
        if (!await db.TryUnlockAsync(password)) throw new ProtectionAuthenticationException();
    }

    public static async Task ChangePasswordAsync(this NoteDatabase db, string current, string replacement)
    {
        if (!await db.TryChangePasswordAsync(current, replacement)) throw new ProtectionAuthenticationException();
    }

    public static async Task<byte[]> WrapForDeviceAsync(this NoteDatabase db, string password, Func<byte[], byte[]> wrap)
        => await db.TryWrapForDeviceAsync(password, wrap) ?? throw new ProtectionAuthenticationException();

    // The commit disposes the preparation, which clears its recovery code.
    private static async Task<string> CommitAsync(NoteDatabase db, PreparedCredentials? prepared)
    {
        using (prepared ?? throw new ProtectionAuthenticationException())
        {
            var code = prepared.RecoveryCode;
            await db.CommitCredentialsAsync(prepared);
            return code;
        }
    }
}
