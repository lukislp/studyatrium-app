#if IOS || MACCATALYST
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
/// (<see cref="RelayProfile"/>: <c>push.studyatrium.app</c>, app id <c>studyatrium</c>), the four Apple
/// adapters behind the Core's relay ports, and the adapters to the user's server, into
/// <see cref="RelayEnrollment"/> (register and hand over, behind the server's signal) and
/// <see cref="RelayLeaving"/> (leave a server).
/// <para>Who resolves them: <see cref="NativePush.RegisterAsync"/> runs <see cref="RelayEnrollment"/> once
/// the device has its token; <see cref="NativePush.GetRelayStatusAsync"/> reads <see cref="RelayRuns"/> and the marker store; <see cref="NativeLocalCopies"/> runs <see cref="RelayLeaving.LeaveAsync"/> on
/// every logged-out path; MauiProgram puts <see cref="RelayLeaving.CreateServerDeletion"/> into the
/// before-sign-out chain. Every registration is lazy (a type or a factory, never an instance): nothing is
/// constructed, and the keychain is not touched, before one of those asks.</para>
/// <para><see cref="RelayRuns"/>, the marker store and <see cref="RelayLeaving"/> are one per process (what a
/// run and leaving share). <see cref="RelayEnrollment"/> is made per run: its server adapters use the scope's
/// session client, and <see cref="DeviceRegistration"/> gets a fresh relay client from the factory.</para>
/// <para>iOS and the Mac (Mac Catalyst, <see cref="RelayPlatformInfo"/>). On Android and Windows nothing is registered; code that is shared with them asks
/// with <c>GetService</c> and gets null.</para>
/// </summary>
public static class RelayRegistrationServices
{
    public static IServiceCollection AddRelayRegistration(this IServiceCollection services)
    {
        services.AddSingleton<RelayRuns>();
        services.AddSingleton<IRelayHandOverMarkerStore, PreferencesHandOverMarkerStore>();
        services.AddSingleton<RelayLeaving>();
        services.AddTransient<IRelayOfferSource, ServerRelayOffers>();
        services.AddTransient<IServerRelayRegistration, ServerRelayRegistration>();
        services.AddSingleton<IPushTokenSource, ApnsPushTokenSource>();
        services.AddSingleton(typeof(RelayPlatform), RelayPlatformInfo.Current);
        services.AddTransient<RelayEnrollment>();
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
