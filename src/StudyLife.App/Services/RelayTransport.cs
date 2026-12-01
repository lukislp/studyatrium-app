#if IOS
using Foundation;
using Microsoft.Extensions.DependencyInjection;
using StudyLife.App.Core.Relay;

namespace StudyLife.App.Services;

/// <summary>
/// <see cref="IRelayTransport"/> over an <see cref="HttpClient"/> of its own. The rules of the request
/// (only the compiled-in relay's host over https, <c>Content-Type: application/json</c>, the time limit, the
/// hard cap on the answer, what is "no answer") are <see cref="RelayHttp"/> in the Core, with unit tests;
/// this type supplies the client.
/// <para>The client is <b>not</b> the one MauiProgram builds for the user's server: that one carries the
/// session header and the sign-out handlers, and none of that may reach the relay. This one has no default
/// header and no base address; its handler (<see cref="CreateHandler"/>) keeps no cookies, follows no
/// redirect, and neither reads nor fills a cache.</para>
/// </summary>
public sealed class RelayTransport(HttpClient client, RelayEndpoint relay) : IRelayTransport
{
    public Task<RelayResponse?> PostAsync(RelayRequest request, CancellationToken cancellationToken) =>
        RelayHttp.PostAsync(client, relay, request, cancellationToken);

    /// <summary>
    /// The handler of the relay's client: an <c>NSUrlSessionHandler</c> on an ephemeral session
    /// configuration (Apple: no persistent cache, cookie or credential store), with the cache switched off
    /// as in <see cref="ServerCheckHandler"/> (the shared URL cache once answered a request with Wi-Fi off),
    /// without cookies and without following redirects. TLS is the system's: the relay's certificate is
    /// checked against the device's trust store like any other. The device's proxy and VPN settings apply
    /// as they do to the rest of the app (my proposal: a proxy the user configured is the user's network
    /// path, and switching it off would cut the relay off on networks that need one).
    /// </summary>
    public static HttpMessageHandler CreateHandler() =>
        new NSUrlSessionHandler(NSUrlSessionConfiguration.EphemeralSessionConfiguration)
        {
            DisableCaching = true,
            UseCookies = false,
            AllowAutoRedirect = false,
        };
}

/// <summary>
/// The one place that puts the push relay registration together: the compiled-in relay
/// (<see cref="RelayProfile"/>: <c>push.studyatrium.app</c>, app id <c>studyatrium</c>) and the four iOS
/// adapters behind the Core's ports, into <see cref="DeviceRegistration"/> and <see cref="DeviceDeparture"/>.
/// <para><b>Registered, not used.</b> Nothing resolves any of these services yet: no page, no service and
/// no start-up code asks for them, so no adapter is constructed, the keychain is not touched and no request
/// is made. Every registration is lazy (a type or a factory, never an instance). A later change calls
/// <c>DeviceRegistration.RunAsync</c> behind a signal from the server and <c>DeviceDeparture.LeaveAsync</c>
/// at sign-out, server switch and account deletion.</para>
/// <para>iOS only. On Android, Windows and the Mac nothing is registered; code that is shared with them asks
/// with <c>GetService</c> and gets null.</para>
/// </summary>
public static class RelayRegistrationServices
{
    public static IServiceCollection AddRelayRegistration(this IServiceCollection services)
    {
        services.AddSingleton(_ => RelayProfile.Endpoint());
        services.AddSingleton<IDeviceAttestation, AppAttestDeviceAttestation>();
        services.AddSingleton<IRelayRegistrationStore, KeychainRegistrationStore>();
        services.AddSingleton<IRelayContentKeyStore, KeychainContentKeyStore>();
        // A typed client like MarketplaceClient's, with the relay's own handler and without the factory's
        // log lines (they would write the relay's address into the diagnostics log on every request).
        services.AddHttpClient<RelayTransport>()
            .ConfigurePrimaryHttpMessageHandler(RelayTransport.CreateHandler)
            .RemoveAllLoggers();
        services.AddTransient<IRelayTransport>(provider => provider.GetRequiredService<RelayTransport>());
        services.AddTransient<DeviceRegistration>();
        services.AddTransient<DeviceDeparture>();
        return services;
    }
}
#endif
