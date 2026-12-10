using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using StudyLife.App.Core.Relay;

namespace StudyLife.App.Core.Tests.Relay;

/// <summary>The Mac Catalyst App Attest test: reading an attestation object, running the calls, the report text.</summary>
public class AppAttestProbeTests
{
    private const string KeyId = "dGhlLWtleS1pZGVudGlmaWVyLXRoYXQtbXVzdC1ub3QtbGVhaw==";

    // ---- the attestation object ----

    [Fact]
    public void AnObjectWithTheAclBlobExtension_IsReadWithItsValue()
    {
        var facts = AttestationObject.Parse(Attestation(aaguid: AttestationBuilder.Production, extra: [Leaf(withAclBlob: true), Leaf(false)]));

        Assert.Equal("apple-appattest", facts.Format);
        Assert.Equal(2, facts.CertificateCount);
        Assert.True(facts.HasAclBlob);
        Assert.Equal("0403aabbcc", facts.AclBlobHex);
    }

    [Fact]
    public void AnObjectWithoutTheExtension_SaysSo()
    {
        var facts = AttestationObject.Parse(Attestation(aaguid: AttestationBuilder.Production, extra: [Leaf(false)]));

        Assert.False(facts.HasAclBlob);
        Assert.Null(facts.AclBlobHex);
        Assert.Equal(1, facts.CertificateCount);
    }

    [Fact]
    public void TheExtensionOfAnotherCertificate_DoesNotCount()
    {
        // Only the leaf (the first certificate) is looked at.
        var facts = AttestationObject.Parse(Attestation(aaguid: AttestationBuilder.Production, extra: [Leaf(false), Leaf(true)]));

        Assert.False(facts.HasAclBlob);
    }

    [Fact]
    public void TheNonceExtensionOfAnIosAttestation_IsNotTheAclBlob()
    {
        var facts = AttestationObject.Parse(Attestation(aaguid: AttestationBuilder.Production, extra: [Leaf(false, oid: "1.2.840.113635.100.8.2")]));

        Assert.False(facts.HasAclBlob);
    }

    [Fact]
    public void TheAaguid_NamesTheEnvironment()
    {
        var production = AttestationObject.Parse(Attestation(AttestationBuilder.Production, [Leaf(false)]));
        var development = AttestationObject.Parse(Attestation(AttestationBuilder.Development, [Leaf(false)]));
        var other = AttestationObject.Parse(Attestation(new byte[16], [Leaf(false)]));

        Assert.Equal(AaguidKind.Production, production.AaguidKind);
        Assert.Equal("appattest\\0\\0\\0\\0\\0\\0\\0", production.Aaguid);
        Assert.Equal(AaguidKind.Development, development.AaguidKind);
        Assert.Equal("appattestdevelop", development.Aaguid);
        Assert.Equal(AaguidKind.Other, other.AaguidKind);
    }

    [Fact]
    public void TheSize_IsTheWholeObject()
    {
        var bytes = Attestation(AttestationBuilder.Production, [Leaf(false)]);

        Assert.Equal(bytes.Length, AttestationObject.Parse(bytes).ObjectBytes);
    }

    [Fact]
    public void AnObjectThatIsCutOff_IsAFormatError()
    {
        var bytes = Attestation(AttestationBuilder.Production, [Leaf(false)]);

        Assert.Throws<FormatException>(() => AttestationObject.Parse(bytes.AsSpan(0, bytes.Length - 40)));
        Assert.Throws<FormatException>(() => AttestationObject.Parse([]));
    }

    [Theory]
    [InlineData(new byte[] { 0x80 })]                  // an empty array, not a map
    [InlineData(new byte[] { 0xA0 })]                  // an empty map: nothing in it
    [InlineData(new byte[] { 0xBF, 0xFF })]            // an indefinite map
    [InlineData(new byte[] { 0x5A, 0xFF, 0xFF, 0xFF, 0xFF })] // a byte string longer than the data
    public void ShapesThatAreNotAnAttestation_AreAFormatError(byte[] bytes)
    {
        Assert.Throws<FormatException>(() => AttestationObject.Parse(bytes));
    }

    [Fact]
    public void ACertificateThatIsNotDer_IsAFormatError()
    {
        var bytes = AttestationBuilder.Object("apple-appattest", AuthData(AttestationBuilder.Production), [[1, 2, 3]]);

        Assert.Throws<FormatException>(() => AttestationObject.Parse(bytes));
    }

    // ---- the calls ----

    [Fact]
    public async Task ASuccessfulRun_ReportsEveryStep()
    {
        var calls = new FakeCalls { Attestation = Attestation(AttestationBuilder.Production, [Leaf(true)]) };

        var report = await AppAttestProbe.RunAsync(calls);

        Assert.True(report.IsSupported);
        Assert.True(report.GenerateKey.Succeeded);
        Assert.True(report.AttestKey.Succeeded);
        Assert.NotNull(report.Facts);
        Assert.True(report.Facts!.HasAclBlob);
        Assert.Null(report.ParseError);
    }

    [Fact]
    public async Task TheHash_IsRandomAnd32Bytes()
    {
        var first = new FakeCalls { Attestation = Attestation(AttestationBuilder.Production, [Leaf(false)]) };
        var second = new FakeCalls { Attestation = first.Attestation };

        await AppAttestProbe.RunAsync(first);
        await AppAttestProbe.RunAsync(second);

        Assert.Equal(32, first.HashSeen!.Length);
        Assert.NotEqual(first.HashSeen, second.HashSeen);
    }

    [Fact]
    public async Task AGivenHash_IsPassedOn()
    {
        var calls = new FakeCalls { Attestation = Attestation(AttestationBuilder.Production, [Leaf(false)]) };
        var hash = Enumerable.Range(0, 32).Select(i => (byte)i).ToArray();

        await AppAttestProbe.RunAsync(calls, hash);

        Assert.Equal(hash, calls.HashSeen);
        await Assert.ThrowsAsync<ArgumentException>(() => AppAttestProbe.RunAsync(calls, new byte[31]));
    }

    [Fact]
    public async Task AnUnsupportedService_IsStillAsked()
    {
        // The error the service gives when it is not supported is the finding, so the calls are made anyway.
        var calls = new FakeCalls { Supported = false, KeyError = ("com.apple.devicecheck.error", 1) };

        var report = await AppAttestProbe.RunAsync(calls);

        Assert.False(report.IsSupported);
        Assert.True(calls.GenerateKeyCalled);
        Assert.False(report.GenerateKey.Succeeded);
        Assert.Equal("com.apple.devicecheck.error", report.GenerateKey.ErrorDomain);
        Assert.Equal(1, report.GenerateKey.ErrorCode);
        Assert.False(report.AttestKey.Ran);
        Assert.Null(report.KeyIdPrefix);
        Assert.False(calls.AttestKeyCalled);
    }

    [Fact]
    public async Task AFailedAttestation_KeepsTheKeyStepAndTheError()
    {
        var calls = new FakeCalls { AttestError = ("com.apple.devicecheck.error", 4) };

        var report = await AppAttestProbe.RunAsync(calls);

        Assert.True(report.GenerateKey.Succeeded);
        Assert.False(report.AttestKey.Succeeded);
        Assert.Equal(4, report.AttestKey.ErrorCode);
        Assert.Null(report.Facts);
    }

    [Fact]
    public async Task ACallThatThrows_IsReportedByItsType()
    {
        var calls = new FakeCalls { ThrowOnGenerate = new InvalidOperationException("secret detail") };

        var report = await AppAttestProbe.RunAsync(calls);

        Assert.Equal(nameof(InvalidOperationException), report.GenerateKey.ErrorDomain);
        Assert.DoesNotContain("secret detail", AppAttestProbeText.Format(report));
    }

    [Fact]
    public async Task ACancellation_IsNotSwallowed()
    {
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => AppAttestProbe.RunAsync(new FakeCalls(), null, cancelled.Token));
    }

    [Fact]
    public async Task AnAttestationThatCannotBeRead_IsReportedAsTheFinding()
    {
        var calls = new FakeCalls { Attestation = [1, 2, 3] };

        var report = await AppAttestProbe.RunAsync(calls);

        Assert.True(report.AttestKey.Succeeded);
        Assert.Null(report.Facts);
        Assert.NotNull(report.ParseError);
        Assert.Contains("unreadable", AppAttestProbeText.Format(report));
    }

    // ---- the text ----

    [Fact]
    public async Task TheText_NeverContainsTheKeyIdentifier_OnlyAShortHashPrefix()
    {
        var calls = new FakeCalls { Attestation = Attestation(AttestationBuilder.Production, [Leaf(true)]) };

        var text = AppAttestProbeText.Format(await AppAttestProbe.RunAsync(calls));

        Assert.DoesNotContain(KeyId, text);
        Assert.DoesNotContain(KeyId[..12], text);
        Assert.Contains("keyId sha256 prefix: " + AppAttestProbe.KeyIdPrefix(KeyId), text);
        Assert.Equal(AppAttestProbe.KeyIdPrefixLength, AppAttestProbe.KeyIdPrefix(KeyId).Length);
    }

    [Fact]
    public async Task TheText_HasTheFactsTheOwnerLooksFor()
    {
        var calls = new FakeCalls { Attestation = Attestation(AttestationBuilder.Development, [Leaf(true), Leaf(false)]) };

        var text = AppAttestProbeText.Format(await AppAttestProbe.RunAsync(calls));

        Assert.Contains("isSupported: yes", text);
        Assert.Contains("generateKey: success", text);
        Assert.Contains("attestKey: success", text);
        Assert.Contains("x5c certificates: 2", text);
        Assert.Contains("leaf has 1.2.840.113635.100.8.6: yes", text);
        Assert.Contains("aclBlob hex: 0403aabbcc", text);
        Assert.Contains("AAGUID: appattestdevelop (development)", text);
    }

    [Fact]
    public async Task TheText_OfAnError_NamesDomainAndCode()
    {
        var calls = new FakeCalls { Supported = false, KeyError = ("com.apple.devicecheck.error", 1) };

        var text = AppAttestProbeText.Format(await AppAttestProbe.RunAsync(calls));

        Assert.Contains("isSupported: no", text);
        Assert.Contains("generateKey: error com.apple.devicecheck.error code 1", text);
        Assert.Contains("attestKey: not run", text);
    }

    [Fact]
    public async Task TheText_HasTimeAndMacOsVersion()
    {
        var calls = new FakeCalls { Attestation = Attestation(AttestationBuilder.Production, [Leaf(true)]) };
        var context = new AppAttestProbeContext("Version 27.2.1 (Build 99A1)", new DateTimeOffset(2026, 12, 10, 8, 30, 5, TimeSpan.FromHours(1)));

        var text = AppAttestProbeText.Format(await AppAttestProbe.RunAsync(calls, context: context));

        Assert.Contains("time (UTC): 2026-12-10 07:30:05", text);
        Assert.Contains("macOS: Version 27.2.1 (Build 99A1)", text);
    }

    // ---- the key of the previous run ----

    [Fact]
    public async Task WithoutAPreviousKey_NoAssertionIsMade_AndTheNewKeyIsKept()
    {
        var calls = new FakeCalls { Attestation = Attestation(AttestationBuilder.Production, [Leaf(true)]) };
        var keys = new FakeKeys();

        var report = await AppAttestProbe.RunAsync(calls, keys: keys);

        Assert.False(report.Assertion.Ran);
        Assert.Null(calls.AssertionKeySeen);
        Assert.Equal(KeyId, keys.Stored);
        Assert.Contains("assertion with the key of the previous run: no previous key", AppAttestProbeText.Format(report));
    }

    [Fact]
    public async Task WithAPreviousKey_AnAssertionIsReportedSeparately_ThenAFreshKeyIsMade()
    {
        var calls = new FakeCalls { Attestation = Attestation(AttestationBuilder.Production, [Leaf(true)]) };
        var keys = new FakeKeys { Stored = "previous-key" };

        var report = await AppAttestProbe.RunAsync(calls, keys: keys);

        Assert.Equal("previous-key", calls.AssertionKeySeen);
        Assert.True(report.Assertion.Succeeded);
        Assert.True(report.AttestKey.Succeeded);
        Assert.Equal(KeyId, keys.Stored);
        var text = AppAttestProbeText.Format(report);
        Assert.Contains($"(sha256 prefix {AppAttestProbe.KeyIdPrefix("previous-key")}): success", text);
        Assert.DoesNotContain("previous-key", text);
    }

    [Fact]
    public async Task AFailedAssertion_NamesDomainAndCode_AndDoesNotStopTheRest()
    {
        var calls = new FakeCalls { Attestation = Attestation(AttestationBuilder.Production, [Leaf(true)]), AssertionError = ("com.apple.devicecheck.error", 2) };
        var keys = new FakeKeys { Stored = "previous-key" };

        var report = await AppAttestProbe.RunAsync(calls, keys: keys);

        Assert.Contains(": error com.apple.devicecheck.error code 2", AppAttestProbeText.Format(report));
        Assert.True(report.AttestKey.Succeeded);
        Assert.Equal(KeyId, keys.Stored);
    }

    [Fact]
    public async Task AKeyThatWasNotAttested_IsNotKept()
    {
        var calls = new FakeCalls { AttestError = ("com.apple.devicecheck.error", 3) };
        var keys = new FakeKeys { Stored = "previous-key" };

        await AppAttestProbe.RunAsync(calls, keys: keys);

        Assert.Equal("previous-key", keys.Stored);
    }

    // ---- the channel ----

    [Theory]
    [InlineData("sandboxReceipt", true)]
    [InlineData("receipt", false)]
    [InlineData("SANDBOXRECEIPT", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void OnlyTheSandboxReceipt_IsTestFlight(string? receiptFileName, bool expected) =>
        Assert.Equal(expected, DistributionChannel.IsTestFlight(receiptFileName));

    // ---- helpers ----

    private sealed class FakeKeys : IAppAttestKeyStore
    {
        public string? Stored { get; set; }

        public string? Load() => Stored;

        public void Save(string keyId) => Stored = keyId;
    }

    private static byte[] AuthData(byte[] aaguid)
    {
        var data = new byte[37 + 16 + 2 + 4];
        aaguid.CopyTo(data, 37);
        return data;
    }

    private static byte[] Attestation(byte[] aaguid, byte[][] extra) =>
        AttestationBuilder.Object("apple-appattest", AuthData(aaguid), extra);

    private static byte[] Leaf(bool withAclBlob, string oid = AttestationObject.AclBlobOid)
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = new CertificateRequest("CN=test", key, HashAlgorithmName.SHA256);
        if (withAclBlob || oid != AttestationObject.AclBlobOid)
            request.CertificateExtensions.Add(new X509Extension(new Oid(oid), [0x04, 0x03, 0xAA, 0xBB, 0xCC], critical: false));
        using var certificate = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));
        return certificate.RawData;
    }

    private sealed class FakeCalls : IAppAttestCalls
    {
        public bool Supported { get; init; } = true;
        public (string Domain, long Code)? KeyError { get; init; }
        public (string Domain, long Code)? AttestError { get; init; }
        public (string Domain, long Code)? AssertionError { get; init; }
        public string? AssertionKeySeen { get; private set; }
        public Exception? ThrowOnGenerate { get; init; }
        public byte[] Attestation { get; init; } = [];
        public bool GenerateKeyCalled { get; private set; }
        public bool AttestKeyCalled { get; private set; }
        public byte[]? HashSeen { get; private set; }

        public bool IsSupported => Supported;

        public Task<AppAttestCallResult<string>> GenerateKeyAsync()
        {
            GenerateKeyCalled = true;
            if (ThrowOnGenerate is not null)
                throw ThrowOnGenerate;
            return Task.FromResult(KeyError is { } e
                ? AppAttestCallResult<string>.Failed(e.Domain, e.Code)
                : AppAttestCallResult<string>.Ok(KeyId));
        }

        public Task<AppAttestCallResult<byte[]>> GenerateAssertionAsync(string keyId, ReadOnlyMemory<byte> clientDataHash)
        {
            AssertionKeySeen = keyId;
            return Task.FromResult(AssertionError is { } e
                ? AppAttestCallResult<byte[]>.Failed(e.Domain, e.Code)
                : AppAttestCallResult<byte[]>.Ok([1, 2, 3]));
        }

        public Task<AppAttestCallResult<byte[]>> AttestKeyAsync(string keyId, ReadOnlyMemory<byte> clientDataHash)
        {
            AttestKeyCalled = true;
            Assert.Equal(KeyId, keyId);
            HashSeen = clientDataHash.ToArray();
            return Task.FromResult(AttestError is { } e
                ? AppAttestCallResult<byte[]>.Failed(e.Domain, e.Code)
                : AppAttestCallResult<byte[]>.Ok(Attestation));
        }
    }

    /// <summary>A small CBOR encoder for the attestation object's shape.</summary>
    private static class AttestationBuilder
    {
        public static readonly byte[] Production = [.. "appattest"u8, 0, 0, 0, 0, 0, 0, 0];
        public static readonly byte[] Development = "appattestdevelop"u8.ToArray();

        public static byte[] Object(string format, byte[] authData, byte[][] certificates)
        {
            var output = new List<byte>();
            Head(output, 5, 3);
            Text(output, "fmt"); Text(output, format);
            Text(output, "attStmt");
            Head(output, 5, 2);
            Text(output, "x5c");
            Head(output, 4, certificates.Length);
            foreach (var certificate in certificates)
                Bytes(output, certificate);
            Text(output, "receipt"); Bytes(output, [9, 9, 9]);
            Text(output, "authData"); Bytes(output, authData);
            return [.. output];
        }

        private static void Text(List<byte> output, string value)
        {
            var bytes = Encoding.UTF8.GetBytes(value);
            Head(output, 3, bytes.Length);
            output.AddRange(bytes);
        }

        private static void Bytes(List<byte> output, byte[] value)
        {
            Head(output, 2, value.Length);
            output.AddRange(value);
        }

        private static void Head(List<byte> output, int major, int length)
        {
            var type = (byte)(major << 5);
            if (length < 24) output.Add((byte)(type | length));
            else if (length < 256) { output.Add((byte)(type | 24)); output.Add((byte)length); }
            else { output.Add((byte)(type | 25)); output.Add((byte)(length >> 8)); output.Add((byte)length); }
        }
    }
}
