using System.Net;
using System.Text;
using StudyLife.App.Core.Relay;

namespace StudyLife.App.Core.Tests.Relay;

/// <summary>The one POST to the relay: where it may go, what it carries, and what counts as "no answer".</summary>
public class RelayHttpTests
{
    private static readonly RelayEndpoint Relay = new("push.example.org", "studyatrium");
    private static readonly byte[] Body = "{\"x\":1}"u8.ToArray();

    private sealed class Handler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> respond) : HttpMessageHandler
    {
        public List<HttpRequestMessage> Requests { get; } = [];
        public List<byte[]> Bodies { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            Bodies.Add(request.Content is null ? [] : await request.Content.ReadAsByteArrayAsync(cancellationToken));
            return await respond(request, cancellationToken);
        }
    }

    /// <summary>A body that counts what was read from it and can hold back its end.</summary>
    private sealed class CountingStream(byte[] bytes, int chunk = int.MaxValue, bool neverEnds = false) : Stream
    {
        private int _at;

        public int BytesRead => _at;

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => _at; set => throw new NotSupportedException(); }

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (_at == bytes.Length && neverEnds)
                await Task.Delay(Timeout.Infinite, cancellationToken);
            var count = Math.Min(Math.Min(buffer.Length, chunk), bytes.Length - _at);
            bytes.AsMemory(_at, count).CopyTo(buffer);
            _at += count;
            return count;
        }

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    private static Handler Answering(int status, string body) =>
        new((_, _) => Task.FromResult(new HttpResponseMessage((HttpStatusCode)status) { Content = new ByteArrayContent(Encoding.UTF8.GetBytes(body)) }));

    private static Handler Streaming(Stream stream) =>
        new((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(stream) }));

    private static RelayRequest Request(Uri? address = null, int max = 4096) => new(address ?? Relay.Challenge, Body, max);

    private static Task<RelayResponse?> Post(Handler handler, RelayRequest? request = null, CancellationToken cancellationToken = default) =>
        RelayHttp.PostAsync(new HttpClient(handler), Relay, request ?? Request(), cancellationToken);

    [Fact]
    public async Task TheBody_IsPostedAsItIs_WithTheContentTypeOfTheContract()
    {
        var handler = Answering(200, "{\"challenge\":\"c\"}");

        var response = await Post(handler, Request(Relay.Register));

        var sent = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, sent.Method);
        Assert.Equal(Relay.Register, sent.RequestUri);
        Assert.Equal(Body, Assert.Single(handler.Bodies));
        Assert.Equal("application/json", sent.Content!.Headers.ContentType!.ToString());
        Assert.NotNull(response);
        Assert.Equal(200, response.Status);
        Assert.Equal("{\"challenge\":\"c\"}", Encoding.UTF8.GetString(response.Body.Span));
    }

    [Fact]
    public async Task NothingOfTheApp_TravelsWithTheRequest()
    {
        var handler = Answering(200, "{}");

        await Post(handler);

        var sent = Assert.Single(handler.Requests);
        Assert.Empty(sent.Headers);
        Assert.Equal(["Content-Type"], sent.Content!.Headers.Select(h => h.Key).Where(k => k != "Content-Length"));
    }

    [Theory]
    [InlineData(200)]
    [InlineData(429)]
    [InlineData(503)]
    [InlineData(302)]
    [InlineData(404)]
    [InlineData(500)]
    public async Task AnyStatus_IsReturnedWithItsBody(int status)
    {
        var response = await Post(Answering(status, "body"));

        Assert.NotNull(response);
        Assert.Equal(status, response.Status);
        Assert.Equal("body", Encoding.UTF8.GetString(response.Body.Span));
    }

    [Fact]
    public async Task AnEmptyBody_IsAnAnswer()
    {
        var response = await Post(Answering(200, ""));

        Assert.NotNull(response);
        Assert.Equal(0, response.Body.Length);
    }

    [Theory]
    [InlineData("http://push.example.org/v1/challenge")]
    [InlineData("https://push.example.org.evil.example/v1/challenge")]
    [InlineData("https://evil.example/v1/challenge")]
    [InlineData("https://push.example.org:8443/v1/challenge")]
    [InlineData("https://user@push.example.org/v1/challenge")]
    [InlineData("https://push.example.org@evil.example/v1/challenge")]
    [InlineData("https://sub.push.example.org/v1/challenge")]
    [InlineData("ftp://push.example.org/v1/challenge")]
    public async Task AnAddressThatIsNotOnTheRelay_IsNotRequested(string address)
    {
        var handler = Answering(200, "{}");

        var response = await Post(handler, Request(new Uri(address)));

        Assert.Null(response);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task ARelativeAddress_IsNotRequested()
    {
        var handler = Answering(200, "{}");

        var response = await RelayHttp.PostAsync(
            new HttpClient(handler) { BaseAddress = new Uri("https://evil.example/") },
            Relay, Request(new Uri("/v1/challenge", UriKind.Relative)), CancellationToken.None);

        Assert.Null(response);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task ABodyOfExactlyTheLimit_IsAnAnswer_AndOneByteMoreIsNot()
    {
        var atLimit = await Post(Streaming(new CountingStream(new byte[64], chunk: 7)), Request(max: 64));
        var over = await Post(Streaming(new CountingStream(new byte[65], chunk: 7)), Request(max: 64));

        Assert.NotNull(atLimit);
        Assert.Equal(64, atLimit.Body.Length);
        Assert.Null(over);
    }

    [Fact]
    public async Task ALongBody_IsNotReadPastTheLimit()
    {
        var stream = new CountingStream(new byte[1_000_000]);

        var response = await Post(Streaming(stream), Request(max: 4096));

        Assert.Null(response);
        Assert.Equal(4097, stream.BytesRead);
    }

    [Fact]
    public async Task ABodyAnnouncedAsTooLong_IsNotReadAtAll()
    {
        var stream = new CountingStream(new byte[5000]);
        var handler = new Handler((_, _) =>
        {
            var content = new StreamContent(stream);
            content.Headers.ContentLength = 5000;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = content });
        });

        var response = await Post(handler, Request(max: 4096));

        Assert.Null(response);
        Assert.Equal(0, stream.BytesRead);
    }

    [Fact]
    public async Task ALimitOfZero_TakesOnlyAnEmptyBody()
    {
        Assert.NotNull(await Post(Answering(200, ""), Request(max: 0)));
        Assert.Null(await Post(Answering(200, "x"), Request(max: 0)));
        Assert.Null(await Post(Answering(200, ""), Request(max: -1)));
    }

    [Fact]
    public async Task NoConnection_IsNoAnswer()
    {
        var failures = new Exception[]
        {
            new HttpRequestException("no route"),
            new IOException("reset"),
            new InvalidOperationException("handler"),
            new TaskCanceledException("the client's own timeout"),
        };

        foreach (var failure in failures)
            Assert.Null(await Post(new Handler((_, _) => Task.FromException<HttpResponseMessage>(failure))));
    }

    [Fact]
    public async Task ARequestThatTakesTooLong_IsNoAnswer()
    {
        var handler = new Handler(async (_, cancellationToken) =>
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.OK);
        });

        var response = await RelayHttp.PostAsync(new HttpClient(handler), Relay, Request(), TimeSpan.FromMilliseconds(50), CancellationToken.None);

        Assert.Null(response);
    }

    [Fact]
    public async Task ABodyThatNeverEnds_IsNoAnswer()
    {
        var handler = Streaming(new CountingStream(new byte[10], neverEnds: true));

        var response = await RelayHttp.PostAsync(new HttpClient(handler), Relay, Request(), TimeSpan.FromMilliseconds(50), CancellationToken.None);

        Assert.Null(response);
    }

    [Fact]
    public async Task ABodyThatBreaks_IsNoAnswer()
    {
        var handler = new Handler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(new BrokenStream()) }));

        Assert.Null(await Post(handler));
    }

    private sealed class BrokenStream : MemoryStream
    {
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
            throw new IOException("connection lost");
    }

    [Fact]
    public async Task AnAnswerFromAnotherAddress_IsNoAnswer()
    {
        // A client that followed a redirect names the address that answered.
        var handler = new Handler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new ByteArrayContent("{}"u8.ToArray()),
            RequestMessage = new HttpRequestMessage(HttpMethod.Get, "https://evil.example/v1/challenge"),
        }));

        Assert.Null(await Post(handler));
    }

    [Fact]
    public async Task TheCallersCancellation_Throws_BeforeAndDuringTheRequest()
    {
        var untouched = Answering(200, "{}");
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Post(untouched, cancellationToken: cancelled.Token));
        Assert.Empty(untouched.Requests);

        using var during = new CancellationTokenSource();
        var waiting = new Handler(async (_, cancellationToken) =>
        {
            during.Cancel();
            await Task.Delay(Timeout.Infinite, cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.OK);
        });
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Post(waiting, cancellationToken: during.Token));

        using var failing = new CancellationTokenSource();
        var broken = new Handler((_, _) =>
        {
            failing.Cancel();
            return Task.FromException<HttpResponseMessage>(new HttpRequestException("aborted"));
        });
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Post(broken, cancellationToken: failing.Token));
    }

    [Fact]
    public async Task TheUseCase_RegistersThroughTheHttpPath()
    {
        // The whole registration over RelayHttp instead of the scripted relay: what the app's transport does.
        var handler = new Handler((request, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new ByteArrayContent(Encoding.UTF8.GetBytes(request.RequestUri!.AbsolutePath == "/v1/challenge"
                ? $$"""{"challenge":"{{FakeRelay.Challenge1}}"}"""
                : $$"""{"result":"accepted","ticket":"t1.k1.dGlja2V0","device_ref":"{{FakeRelay.DeviceRef}}","expires_at":1800000000}""")),
        }));
        var transport = new HttpTransport(new HttpClient(handler), Relay);
        var registrations = new FakeRegistrationStore();
        var contentKeys = new FakeContentKeyStore();
        var registration = new DeviceRegistration(
            Relay, new FakeAttestation(), transport, registrations, contentKeys, new FakeClock(DateTimeOffset.FromUnixTimeSeconds(1_797_408_000)));
        var request = new DeviceRegistrationRequest(
            RelayPlatform.Ios,
            ServerId.Parse("Tqou6XMa6y77rsqe7EWjVhpO-b7hvUPYPMshO0bUWlE")!,
            PushToken.Parse("5ec7e75ec7e75ec7e75ec7e75ec7e75ec7e75ec7e75ec7e75ec7e75ec7e75ec7")!,
            PushEnvironment.Production, [PushType.Alert]);

        var outcome = await registration.RunAsync(request, RegistrationOccasion.SignIn);

        Assert.IsType<RegistrationOutcome.Registered>(outcome);
        Assert.Equal(["/v1/challenge", "/v1/register"], handler.Requests.Select(r => r.RequestUri!.AbsolutePath));
        Assert.All(handler.Requests, r => Assert.Equal("application/json", r.Content!.Headers.ContentType!.ToString()));
        // What the stores got survives the item formats the app's stores write.
        Assert.NotNull(RegistrationStateItem.Decode(RegistrationStateItem.Encode(registrations.State!)));
        Assert.NotNull(ContentKeyItem.Decode(ContentKeyItem.Encode(contentKeys.Key!)));
    }

    private sealed class HttpTransport(HttpClient client, RelayEndpoint relay) : IRelayTransport
    {
        public Task<RelayResponse?> PostAsync(RelayRequest request, CancellationToken cancellationToken) =>
            RelayHttp.PostAsync(client, relay, request, cancellationToken);
    }

    // ---- the relay of this build ---------------------------------------------------------------------------

    [Fact]
    public void TheCompiledInRelay_IsTheOwnersInstance()
    {
        var relay = RelayProfile.Endpoint();

        Assert.Equal("push.studyatrium.app", RelayProfile.Host);
        Assert.Equal("studyatrium", RelayProfile.AppId);
        Assert.Equal("push.studyatrium.app", relay.Host);
        Assert.Equal("studyatrium", relay.AppId);
        Assert.Equal("https://push.studyatrium.app/v1/challenge", relay.Challenge.AbsoluteUri);
        Assert.Equal("https://push.studyatrium.app/v1/register", relay.Register.AbsoluteUri);
        Assert.True(relay.Serves(relay.Challenge));
        Assert.True(relay.Serves(relay.Register));
    }

    [Theory]
    [InlineData("https://push.studyatrium.app/v1/challenge", true)]
    [InlineData("https://push.studyatrium.app/", true)]
    [InlineData("https://push.studyatrium.app:443/v1/register", true)] // the default port is no other authority
    [InlineData("https://PUSH.studyatrium.app/v1/register", true)]     // a host is read without its case
    [InlineData("http://push.studyatrium.app/v1/challenge", false)]
    [InlineData("https://push.studyatrium.app:8443/v1/challenge", false)]
    [InlineData("https://push.studyatrium.app.evil.example/v1/challenge", false)]
    [InlineData("https://evil.example/push.studyatrium.app", false)]
    [InlineData("https://push.studyatrium.app@evil.example/", false)]
    [InlineData("https://user:pw@push.studyatrium.app/", false)]
    [InlineData("https://xpush.studyatrium.app/", false)]
    [InlineData("https://studyatrium.app/", false)]
    [InlineData("https://push.studyatrium.app./", false)]
    [InlineData("wss://push.studyatrium.app/", false)]
    [InlineData("/v1/challenge", false)]
    public void OnlyAnHttpsAddressOnTheRelaysHost_IsOnTheRelay(string address, bool expected)
    {
        var uri = new Uri(address, UriKind.RelativeOrAbsolute);

        Assert.Equal(expected, RelayProfile.Endpoint().Serves(uri));
    }

    [Fact]
    public void NoAddress_IsNotOnTheRelay()
    {
        Assert.False(RelayProfile.Endpoint().Serves(null));
    }

    [Fact]
    public void ARelayOnAnotherPort_ServesOnlyThatPort()
    {
        var relay = new RelayEndpoint("relay.example.org:8443", "studyatrium");

        Assert.True(relay.Serves(relay.Challenge));
        Assert.False(relay.Serves(new Uri("https://relay.example.org/v1/challenge")));
        Assert.False(relay.Serves(new Uri("https://relay.example.org:8444/v1/challenge")));
    }
}
