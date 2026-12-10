using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace StudyLife.App.Core.Relay;

/// <summary>What one call of Apple's App Attest service gave back: a value, or the error's domain and code.</summary>
public sealed record AppAttestCallResult<T>(T? Value, string? ErrorDomain, long ErrorCode) where T : class
{
    public bool Succeeded => Value is not null;

    public static AppAttestCallResult<T> Ok(T value) => new(value, null, 0);

    public static AppAttestCallResult<T> Failed(string domain, long code) => new(null, domain, code);
}

/// <summary>The calls the Mac Catalyst test makes, and the service's own flag. The app implements it over
/// <c>DCAppAttestService</c>; the Core never touches the platform.</summary>
public interface IAppAttestCalls
{
    /// <summary><c>DCAppAttestService.isSupported</c>.</summary>
    bool IsSupported { get; }

    /// <summary><c>generateKey</c>: the key identifier.</summary>
    Task<AppAttestCallResult<string>> GenerateKeyAsync();

    /// <summary><c>attestKey</c> with a 32-byte client data hash: the attestation object.</summary>
    Task<AppAttestCallResult<byte[]>> AttestKeyAsync(string keyId, ReadOnlyMemory<byte> clientDataHash);

    /// <summary><c>generateAssertion</c> with the key of an earlier run: the assertion object.</summary>
    Task<AppAttestCallResult<byte[]>> GenerateAssertionAsync(string keyId, ReadOnlyMemory<byte> clientDataHash);
}

/// <summary>Where the key identifier of the last successful run is kept between runs, so that a run after a
/// reboot can ask the service whether that key still works. The identifier is not a secret (it is a hash of the
/// key's public part), and it never leaves the Mac.</summary>
public interface IAppAttestKeyStore
{
    string? Load();

    void Save(string keyId);
}

/// <summary>What the report needs to say about where and when the test ran; the platform glue fills it.</summary>
public sealed record AppAttestProbeContext(string OsVersion, DateTimeOffset Timestamp);

/// <summary>The outcome of one step of the test.</summary>
public sealed record AppAttestStep(bool Ran, bool Succeeded, string? ErrorDomain = null, long ErrorCode = 0)
{
    public static AppAttestStep NotRun { get; } = new(false, false);

    public static AppAttestStep Success { get; } = new(true, true);

    public static AppAttestStep Failure(string? domain, long code) => new(true, false, domain, code);
}

/// <summary>Everything the test found out. <see cref="KeyIdPrefix"/> is a hash prefix, never the key identifier.</summary>
public sealed record AppAttestProbeReport(
    bool IsSupported,
    AppAttestStep GenerateKey,
    string? KeyIdPrefix,
    AppAttestStep AttestKey,
    AttestationFacts? Facts,
    string? ParseError,
    AppAttestStep Assertion = null!,
    string? PreviousKeyIdPrefix = null,
    AppAttestProbeContext? Context = null)
{
    /// <summary>The assertion made with the key of the previous run (not run when there was none).</summary>
    public AppAttestStep Assertion { get; init; } = Assertion ?? AppAttestStep.NotRun;
}

/// <summary>
/// The Mac Catalyst App Attest test (diagnostic only; it answers whether the service works in the Mac Catalyst
/// build on macOS 27): <c>isSupported</c>, <c>generateAssertion</c> with the key kept by the previous run (a
/// separate result, so a run before and one after a reboot can be compared), then <c>generateKey</c> and
/// <c>attestKey</c> over a random local 32-byte hash with a fresh key, and a read of the attestation object.
/// No server is involved. Only the identifier of the last attested key is kept (in <see cref="IAppAttestKeyStore"/>),
/// and only a short hash prefix of any identifier is reported.
/// The calls are made even when <c>isSupported</c> is false, because the error the service then gives is the
/// finding.
/// </summary>
public static class AppAttestProbe
{
    /// <summary>How many hex digits of the key identifier's SHA-256 the report shows.</summary>
    public const int KeyIdPrefixLength = 8;

    /// <summary>Runs the test. <paramref name="clientDataHash"/> is random bytes when null.</summary>
    public static async Task<AppAttestProbeReport> RunAsync(
        IAppAttestCalls calls,
        ReadOnlyMemory<byte>? clientDataHash = null,
        CancellationToken cancellationToken = default,
        IAppAttestKeyStore? keys = null,
        AppAttestProbeContext? context = null)
    {
        var hash = clientDataHash ?? RandomNumberGenerator.GetBytes(AppAttestRules.HashBytes);
        if (!AppAttestRules.IsHash(hash.Span))
            throw new ArgumentException("The client data hash must be 32 bytes.", nameof(clientDataHash));

        var supported = calls.IsSupported;

        // First the key of the previous run, before anything new is generated.
        var previousKey = keys?.Load();
        var previousPrefix = string.IsNullOrEmpty(previousKey) ? null : KeyIdPrefix(previousKey);
        var assertion = AppAttestStep.NotRun;
        if (previousPrefix is not null)
            assertion = StepOf(await GuardAsync(() => calls.GenerateAssertionAsync(previousKey!, hash), cancellationToken));

        var key = await GuardAsync(calls.GenerateKeyAsync, cancellationToken);
        if (key.Value is null || key.Value.Length == 0)
            return new AppAttestProbeReport(supported, StepOf(key), null, AppAttestStep.NotRun, null, null, assertion, previousPrefix, context);
        var keyId = key.Value;
        var prefix = KeyIdPrefix(keyId);

        var attestation = await GuardAsync(() => calls.AttestKeyAsync(keyId, hash), cancellationToken);
        if (attestation.Value is null || attestation.Value.Length == 0)
            return new AppAttestProbeReport(supported, AppAttestStep.Success, prefix, StepOf(attestation), null, null, assertion, previousPrefix, context);

        // Only an attested key can make assertions, so only that one is kept for the next run.
        keys?.Save(keyId);
        try
        {
            return new AppAttestProbeReport(
                supported, AppAttestStep.Success, prefix, AppAttestStep.Success, AttestationObject.Parse(attestation.Value), null,
                assertion, previousPrefix, context);
        }
        catch (FormatException ex)
        {
            return new AppAttestProbeReport(
                supported, AppAttestStep.Success, prefix, AppAttestStep.Success, null, ex.Message, assertion, previousPrefix, context);
        }
    }

    /// <summary>The first <see cref="KeyIdPrefixLength"/> hex digits of the key identifier's SHA-256.</summary>
    public static string KeyIdPrefix(string keyId) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(keyId)))[..KeyIdPrefixLength];

    private static AppAttestStep StepOf<T>(AppAttestCallResult<T> result) where T : class =>
        result.Succeeded && result.Value is not (string { Length: 0 } or byte[] { Length: 0 })
            ? AppAttestStep.Success
            : AppAttestStep.Failure(result.ErrorDomain ?? "empty result", result.ErrorCode);

    private static async Task<AppAttestCallResult<T>> GuardAsync<T>(Func<Task<AppAttestCallResult<T>>> call, CancellationToken cancellationToken)
        where T : class
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            return await call();
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            // The glue turns NSErrors into results; anything else is reported by its type.
            return AppAttestCallResult<T>.Failed(ex.GetType().Name, 0);
        }
    }
}

/// <summary>The plain text of an <see cref="AppAttestProbeReport"/>: technical, one fact per line, the same in
/// every language (it is diagnostic output, not interface text).</summary>
public static class AppAttestProbeText
{
    public static string Format(AppAttestProbeReport report)
    {
        var text = new StringBuilder();
        if (report.Context is { } context)
        {
            text.Append("time (UTC): ").AppendLine(context.Timestamp.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
            text.Append("macOS: ").AppendLine(context.OsVersion);
        }
        text.Append("isSupported: ").AppendLine(Bool(report.IsSupported));
        text.Append("assertion with the key of the previous run");
        if (report.PreviousKeyIdPrefix is not null)
            text.Append(" (sha256 prefix ").Append(report.PreviousKeyIdPrefix).Append(')');
        text.Append(": ").AppendLine(report.PreviousKeyIdPrefix is null ? "no previous key" : Step(report.Assertion));
        text.Append("generateKey: ").AppendLine(Step(report.GenerateKey));
        if (report.KeyIdPrefix is not null)
            text.Append("keyId sha256 prefix: ").AppendLine(report.KeyIdPrefix);
        text.Append("attestKey: ").AppendLine(Step(report.AttestKey));
        if (report.Facts is { } facts)
        {
            text.Append("attestation bytes: ").Append(facts.ObjectBytes).AppendLine();
            text.Append("fmt: ").AppendLine(facts.Format);
            text.Append("x5c certificates: ").Append(facts.CertificateCount).AppendLine();
            text.Append("leaf has ").Append(AttestationObject.AclBlobOid).Append(": ").AppendLine(Bool(facts.HasAclBlob));
            if (facts.AclBlobHex is not null)
                text.Append("aclBlob hex: ").AppendLine(facts.AclBlobHex);
            text.Append("AAGUID: ").Append(facts.Aaguid).Append(" (").Append(facts.AaguidKind switch
            {
                AaguidKind.Production => "production",
                AaguidKind.Development => "development",
                _ => "other",
            }).AppendLine(")");
        }
        if (report.ParseError is not null)
            text.Append("attestation object unreadable: ").AppendLine(report.ParseError);
        return text.ToString().TrimEnd();
    }

    private static string Bool(bool value) => value ? "yes" : "no";

    private static string Step(AppAttestStep step) =>
        !step.Ran ? "not run"
        : step.Succeeded ? "success"
        : $"error {step.ErrorDomain} code {step.ErrorCode}";
}
