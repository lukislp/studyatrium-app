namespace StudyLife.App.Core.Relay;

/// <summary>
/// The relay this build of the app registers with: its host and the app id it serves. Both are compiled
/// into the app and given here once, at start. There is no other way to name a relay: a server tells the
/// app its <see cref="ServerId"/> and nothing about where the relay is.
/// </summary>
public sealed class RelayEndpoint
{
    /// <param name="host">The relay's public name as the contract writes it (relay.v1, section 6.1):
    /// lower case, letters, digits and <c>. - : [ ]</c> only, a port only when it is not 443.</param>
    /// <param name="appId">The app id of the relay instance.</param>
    /// <exception cref="ArgumentException">A value is not of that syntax: a mistake in the build, not
    /// something that happens to a user.</exception>
    public RelayEndpoint(string host, string appId)
    {
        if (!RelayNames.IsAppId(appId))
            throw new ArgumentException("The app id is not an app id of the relay contract.", nameof(appId));
        if (string.IsNullOrEmpty(host)
            || host.AsSpan().IndexOfAnyExcept(HostCharacters) >= 0
            || !Uri.TryCreate("https://" + host + "/", UriKind.Absolute, out var root)
            || root.Scheme != Uri.UriSchemeHttps
            || root.UserInfo.Length != 0
            || !string.Equals(root.Authority, host, StringComparison.Ordinal))
            throw new ArgumentException("The relay host is not a host of the relay contract.", nameof(host));

        Host = host;
        AppId = appId;
        Challenge = new Uri(root, "v1/challenge");
        Register = new Uri(root, "v1/register");
    }

    public string Host { get; }
    public string AppId { get; }

    /// <summary><c>POST /v1/challenge</c>.</summary>
    public Uri Challenge { get; }

    /// <summary><c>POST /v1/register</c>.</summary>
    public Uri Register { get; }

    /// <summary>True when <paramref name="address"/> is on this relay: an absolute <c>https</c> address
    /// whose authority is exactly <see cref="Host"/>, without user info. The transport sends to nothing
    /// else.</summary>
    public bool Serves(Uri? address) =>
        address is { IsAbsoluteUri: true }
        && address.Scheme == Uri.UriSchemeHttps
        && address.UserInfo.Length == 0
        && string.Equals(address.Authority, Host, StringComparison.Ordinal);

    private static readonly System.Buffers.SearchValues<char> HostCharacters =
        System.Buffers.SearchValues.Create("abcdefghijklmnopqrstuvwxyz0123456789.-:[]");
}
