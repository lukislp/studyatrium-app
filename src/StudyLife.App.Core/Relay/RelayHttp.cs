using System.Net.Http.Headers;

namespace StudyLife.App.Core.Relay;

/// <summary>
/// The relay this build of the app is made for. Compiled in (owner decision 2026-11-30): no server and no
/// answer of the relay can name another.
/// <para><b>Both values must equal the relay's profile</b> (<c>profiles/studyatrium.json</c> in
/// <c>lukislp/push-relay</c>: <c>app_id</c>, and the public name the instance is served under). The
/// notification service extension compiles the same app id in (<c>RelayApp.id</c> in
/// <c>native/ios-push</c>).</para>
/// </summary>
public static class RelayProfile
{
    /// <summary>The relay's public name (relay.v1, section 6.1): no scheme, no port (443).</summary>
    public const string Host = "push.studyatrium.app";

    /// <summary>The app id of the relay instance.</summary>
    public const string AppId = "studyatrium";

    /// <summary>The endpoint of that relay.</summary>
    public static RelayEndpoint Endpoint() => new(Host, AppId);
}

/// <summary>
/// One <c>POST</c> to the relay over an <see cref="HttpClient"/>, as <see cref="IRelayTransport"/> defines
/// it. The rules that need no device are here; the app supplies the client (its own, never the one bound
/// to the user's server: no session header, no cookies, no redirects followed, no cache).
/// <list type="bullet">
/// <item>An address that is not on the relay of this build (<see cref="RelayEndpoint.Serves"/>: https, the
/// compiled-in host, no user info) is not requested: "no answer".</item>
/// <item>The body is sent as it is, with <c>Content-Type: application/json</c> and nothing else of the
/// app's: no header is added here.</item>
/// <item>The whole exchange, the body included, has <see cref="Timeout"/>. A timeout, no connection and
/// any other failure of the client are "no answer".</item>
/// <item>The answer's body is read up to <see cref="RelayRequest.MaxResponseBytes"/> and not past it: a
/// longer one (by its <c>Content-Length</c>, or by what arrives) is "no answer".</item>
/// <item>An answer that came from another address than the one asked (a client that followed a redirect
/// after all) is "no answer". A redirect itself is returned as its status; the reader takes nothing from it.</item>
/// <item>Only the caller's own cancellation throws.</item>
/// </list>
/// </summary>
public static class RelayHttp
{
    /// <summary>How long one request may take, from sending to the last byte of the answer.</summary>
    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(15);

    public static Task<RelayResponse?> PostAsync(
        HttpClient client, RelayEndpoint relay, RelayRequest request, CancellationToken cancellationToken) =>
        PostAsync(client, relay, request, Timeout, cancellationToken);

    /// <summary>The same with another time limit (the tests use a short one).</summary>
    public static async Task<RelayResponse?> PostAsync(
        HttpClient client, RelayEndpoint relay, RelayRequest request, TimeSpan timeout, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!relay.Serves(request.Address) || request.MaxResponseBytes < 0)
            return null;

        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(timeout);
        try
        {
            using var message = new HttpRequestMessage(HttpMethod.Post, request.Address)
            {
                Content = new ReadOnlyMemoryContent(request.Body),
            };
            message.Content.Headers.ContentType = new MediaTypeHeaderValue(RelayRequest.ContentType);

            using var response = await client.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, limit.Token);
            if (response.RequestMessage?.RequestUri is { } answeredBy && answeredBy != request.Address)
                return null;
            if (response.Content.Headers.ContentLength > request.MaxResponseBytes)
                return null;

            await using var stream = await response.Content.ReadAsStreamAsync(limit.Token);
            return await ReadAtMostAsync(stream, request.MaxResponseBytes, limit.Token) is { } body
                ? new RelayResponse((int)response.StatusCode, body)
                : null;
        }
        catch (Exception) when (!cancellationToken.IsCancellationRequested)
        {
            // A timeout, no connection, a broken stream: the contract's "no answer".
            return null;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // The caller cancelled while the client was failing: the cancellation is what passes.
            throw new OperationCanceledException(cancellationToken);
        }
    }

    /// <summary>The stream's bytes when there are at most <paramref name="maxBytes"/>; null when there are
    /// more. At most one byte past the limit is read.</summary>
    public static async Task<byte[]?> ReadAtMostAsync(Stream stream, int maxBytes, CancellationToken cancellationToken)
    {
        using var body = new MemoryStream();
        var chunk = new byte[4096];
        while (body.Length <= maxBytes)
        {
            var wanted = (int)Math.Min(chunk.Length, maxBytes - body.Length + 1);
            var read = await stream.ReadAsync(chunk.AsMemory(0, wanted), cancellationToken);
            if (read == 0)
                return body.ToArray();
            body.Write(chunk, 0, read);
        }
        return null;
    }
}
