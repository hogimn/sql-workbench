namespace SqlWorkbench.Connections;

internal sealed record ConnectionProfileInput(string Name, string Host, string Port, string Service, string Username,
    string IdleDisconnectMinutes, string? ConnectionAlias, string AliasDirectory, bool TrustServerCertificate)
{
    public Profile ToProfile(IDatabaseProvider provider, IReadOnlyDictionary<string, string> options,
        IReadOnlyList<Profile> savedProfiles, Profile? selectedProfile)
    {
        if (!int.TryParse(IdleDisconnectMinutes, out int idleMinutes) || idleMinutes < 0)
        {
            throw new InvalidOperationException("Enter a whole number of minutes for idle disconnect, or 0 to keep the connection open.");
        }

        var providerOptions = provider.ConnectionOptions.ToDictionary(option => option.Key,
            option => options.GetValueOrDefault(option.Key, option.DefaultValue), StringComparer.Ordinal);
        string? alias = provider.ConnectionFields.Aliases != null ? ConnectionAlias?.Trim() : null;
        string directory = AliasDirectory.Trim();
        var candidate = new Profile(Name.Trim(), Host.Trim(), Port.Trim(), Service.Trim(), Username.Trim(),
            IdleDisconnectMinutes: idleMinutes, ConnectionAlias: alias,
            AliasDirectory: alias != null && directory.Length > 0 ? directory : null,
            Provider: provider.Id,
            TrustServerCertificate: provider.ConnectionFields.TrustServerCertificateLabel != null && TrustServerCertificate,
            ConnectionOptions: providerOptions.Count == 0 ? null : providerOptions);
        ConnectionProfileValidation.Validate(candidate, savedProfiles, selectedProfile);
        return candidate;
    }
}

internal static class ConnectionProfileValidation
{
    public static string? FindSavedPassword(Profile candidate, Profile? saved) =>
        saved != null && candidate.HasSameCredentialsTarget(saved) ? saved.ProtectedPassword : null;

    public static void Validate(Profile candidate, IReadOnlyList<Profile> profiles, Profile? selectedProfile)
    {
        if (candidate.Name.Length == 0)
        {
            throw new InvalidOperationException("Enter a profile name.");
        }
        if (profiles.Any(entry => entry != selectedProfile &&
            entry.Name.Equals(candidate.Name, StringComparison.OrdinalIgnoreCase)))
        {
            throw new InvalidOperationException("A profile with that name already exists.");
        }
    }
}
