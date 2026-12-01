using System.Text;
using StudyLife.App.Core.Relay;

namespace StudyLife.App.Core.Tests.Relay;

/// <summary>A clock the test moves.</summary>
internal sealed class FakeClock(DateTimeOffset now) : TimeProvider
{
    public DateTimeOffset Now { get; set; } = now;

    public override DateTimeOffset GetUtcNow() => Now;
}

internal sealed class FakeAttestation : IDeviceAttestation
{
    public bool IsSupported { get; set; } = true;
    public Func<KeyAttestation>? OnAttest { get; set; }
    public Func<string, KeyAssertion>? OnAssert { get; set; }
    public List<byte[]> AttestedHashes { get; } = [];
    public List<(string KeyHandle, byte[] Hash)> AssertedHashes { get; } = [];

    public Task<KeyAttestation> AttestNewKeyAsync(ReadOnlyMemory<byte> hash, CancellationToken cancellationToken)
    {
        AttestedHashes.Add(hash.ToArray());
        return Task.FromResult(OnAttest?.Invoke() ?? KeyAttestation.Made("key-" + AttestedHashes.Count, Encoding.ASCII.GetBytes("attestation-" + AttestedHashes.Count)));
    }

    public Task<KeyAssertion> AssertAsync(string keyHandle, ReadOnlyMemory<byte> hash, CancellationToken cancellationToken)
    {
        AssertedHashes.Add((keyHandle, hash.ToArray()));
        return Task.FromResult(OnAssert?.Invoke(keyHandle) ?? KeyAssertion.Made(Encoding.ASCII.GetBytes("assertion-" + AssertedHashes.Count)));
    }
}

internal sealed class FakeRegistrationStore : IRelayRegistrationStore
{
    public DeviceRegistrationState? State { get; set; }
    public bool FailLoad { get; set; }
    public bool FailSave { get; set; }
    public bool FailClear { get; set; }
    public int Saves { get; private set; }
    public int Clears { get; private set; }

    /// <summary>Shared with the other store to see the order of calls.</summary>
    public List<string>? Log { get; set; }

    public Task<DeviceRegistrationState?> LoadAsync(CancellationToken cancellationToken) =>
        FailLoad ? throw new InvalidOperationException("locked") : Task.FromResult(State);

    public Task SaveAsync(DeviceRegistrationState state, CancellationToken cancellationToken)
    {
        if (FailSave)
            throw new InvalidOperationException("locked");
        State = state;
        Saves++;
        return Task.CompletedTask;
    }

    public Task ClearAsync(CancellationToken cancellationToken)
    {
        Log?.Add("ticket.clear");
        if (FailClear)
            throw new InvalidOperationException("locked");
        State = null;
        Clears++;
        return Task.CompletedTask;
    }
}

internal sealed class FakeContentKeyStore : IRelayContentKeyStore
{
    public ContentKey? Key { get; set; }
    public bool FailSave { get; set; }
    public bool FailClear { get; set; }
    public int Saves { get; private set; }
    public int Clears { get; private set; }

    /// <summary>Shared with the other store to see the order of calls.</summary>
    public List<string>? Log { get; set; }

    public Task<ContentKey?> LoadAsync(CancellationToken cancellationToken) => Task.FromResult(Key);

    public Task ClearAsync(CancellationToken cancellationToken)
    {
        Log?.Add("key.clear");
        if (FailClear)
            throw new InvalidOperationException("locked");
        Key = null;
        Clears++;
        return Task.CompletedTask;
    }

    public Task SaveAsync(ContentKey key, CancellationToken cancellationToken)
    {
        if (FailSave)
            throw new InvalidOperationException("locked");
        Key = key;
        Saves++;
        return Task.CompletedTask;
    }
}

/// <summary>A relay that answers from a script: one function per path, each request recorded.</summary>
internal sealed class FakeRelay : IRelayTransport
{
    public const string Challenge1 = "c1.k1.RzEQs0QBRgrEqdXDhxmDBAAAAABrBKgk.p0noKls58F8Ll0IjilQ73-5dDVI1zYaYw7xmtN7vnqc";
    public const string DeviceRef = "Tqou6XMa6y77rsqe7EWjVhpO-b7hvUPYPMshO0bUWlE";

    public List<RelayRequest> Requests { get; } = [];
    public Func<int, RelayResponse?> OnChallenge { get; set; } = _ => Json(200, $$"""{"challenge":"{{Challenge1}}"}""");
    public Func<int, RelayResponse?> OnRegister { get; set; } = n => Accepted("t1.k1.dGlja2V0" + n, 1_800_000_000);

    public IEnumerable<RelayRequest> Sent(string path) => Requests.Where(r => r.Address.AbsolutePath == path);

    public Task<RelayResponse?> PostAsync(RelayRequest request, CancellationToken cancellationToken)
    {
        Requests.Add(request);
        var count = Sent(request.Address.AbsolutePath).Count();
        return Task.FromResult(request.Address.AbsolutePath switch
        {
            "/v1/challenge" => OnChallenge(count),
            "/v1/register" => OnRegister(count),
            _ => new RelayResponse(404, default),
        });
    }

    public static RelayResponse Json(int status, string body) => new(status, Encoding.UTF8.GetBytes(body));

    public static RelayResponse Accepted(string ticket, long expiresAt) =>
        Json(200, $$"""{"result":"accepted","ticket":"{{ticket}}","device_ref":"{{DeviceRef}}","expires_at":{{expiresAt}}}""");
}
