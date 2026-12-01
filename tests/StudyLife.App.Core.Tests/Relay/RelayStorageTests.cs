using System.Text;
using System.Text.Json;
using StudyLife.App.Core.Relay;

namespace StudyLife.App.Core.Tests.Relay;

/// <summary>
/// The two values the device keeps in its keychain. The content key item is read by the notification
/// service extension too, so its bytes are pinned by a file both sides test against
/// (Relay/Fixtures/content-key-item.json).
/// </summary>
public class RelayStorageTests
{
    private static readonly string FixtureFile =
        Path.Combine(AppContext.BaseDirectory, "Relay", "Fixtures", "content-key-item.json");

    private static JsonElement Fixture()
    {
        using var document = JsonDocument.Parse(File.ReadAllBytes(FixtureFile));
        return document.RootElement.Clone();
    }

    public static TheoryData<string> ValidItems() => [.. Fixture().GetProperty("valid").EnumerateArray().Select(c => c.Text("name"))];

    public static TheoryData<string> InvalidItems() => [.. Fixture().GetProperty("invalid").EnumerateArray().Select(c => c.Text("name"))];

    private static JsonElement Item(string list, string name) =>
        Fixture().GetProperty(list).EnumerateArray().Single(c => c.Text("name") == name);

    [Fact]
    public void TheStorageNames_AreTheOnesTheExtensionReads()
    {
        var storage = Fixture().GetProperty("storage");

        Assert.Equal("app.studylife.mobile.relay", RelayStorageContract.Service);
        Assert.Equal("content-key", RelayStorageContract.ContentKeyAccount);
        Assert.Equal("registration", RelayStorageContract.RegistrationAccount);
        Assert.Equal("group.app.studylife.mobile", RelayStorageContract.SharedAccessGroup);
        Assert.Equal(RelayStorageContract.Service, storage.Text("service"));
        Assert.Equal(RelayStorageContract.ContentKeyAccount, storage.Text("account"));
        Assert.Equal(RelayStorageContract.SharedAccessGroup, storage.Text("access_group"));
        Assert.NotEqual(RelayStorageContract.ContentKeyAccount, RelayStorageContract.RegistrationAccount);
    }

    [Fact]
    public void TheFixture_HoldsValidAndInvalidItems()
    {
        Assert.Equal("content-key-item.v1", Fixture().Text("format"));
        Assert.NotEmpty(ValidItems());
        Assert.NotEmpty(InvalidItems());
    }

    [Theory]
    [MemberData(nameof(ValidItems))]
    public void AContentKeyItem_IsReadAndWrittenByteForByte(string name)
    {
        var item = Item("valid", name);
        var stored = Convert.FromHexString(item.Text("stored_hex"));

        var key = ContentKeyItem.Decode(stored);

        Assert.NotNull(key);
        Assert.Equal(item.Text("key_id"), key.KeyId);
        Assert.Equal(item.Text("key_hex"), Convert.ToHexStringLower(key.Key.Span));
        Assert.Equal(stored, ContentKeyItem.Encode(key));
        Assert.Equal(stored, ContentKeyItem.Encode(ContentKey.From(Convert.FromHexString(item.Text("key_hex")), item.Text("key_id"))!));
    }

    [Theory]
    [MemberData(nameof(InvalidItems))]
    public void AValueOfAnyOtherForm_IsNoContentKey(string name)
    {
        var stored = Convert.FromHexString(Item("invalid", name).Text("stored_hex"));

        Assert.Null(ContentKeyItem.Decode(stored));
    }

    [Fact]
    public void AContentKeyItem_HasTheLayoutOfTheStorageContract()
    {
        var keyBytes = Enumerable.Range(0x40, 32).Select(i => (byte)i).ToArray();

        var stored = ContentKeyItem.Encode(ContentKey.From(keyBytes, "kid_-9")!);

        Assert.Equal(0x01, stored[0]);
        Assert.Equal(6, stored[1]);
        Assert.Equal("kid_-9", Encoding.ASCII.GetString(stored, 2, 6));
        Assert.Equal(keyBytes, stored[8..]);
        Assert.Equal(2 + 6 + 32, stored.Length);
    }

    [Fact]
    public void ANewContentKey_RoundTrips_AndNeverExceedsTheLongestItem()
    {
        for (var i = 0; i < 50; i++)
        {
            var key = ContentKey.Create();
            var stored = ContentKeyItem.Encode(key);

            Assert.True(stored.Length <= ContentKeyItem.MaxBytes);
            var read = ContentKeyItem.Decode(stored);
            Assert.NotNull(read);
            Assert.Equal(key.KeyId, read.KeyId);
            Assert.True(key.Key.Span.SequenceEqual(read.Key.Span));
        }
    }

    [Fact]
    public void EveryTruncationAndEveryExtension_OfAContentKeyItem_IsNoKey()
    {
        var stored = ContentKeyItem.Encode(ContentKey.From(new byte[32], "c1")!);

        for (var length = 0; length < stored.Length; length++)
            Assert.Null(ContentKeyItem.Decode(stored.AsSpan(0, length)));
        Assert.Null(ContentKeyItem.Decode([.. stored, 0x00]));
    }

    // ---- the registration item -------------------------------------------------------------------------

    private const string TicketText = "t1.k1.dGlja2V0";
    private const string TokenText = "5ec7e75ec7e75ec7e75ec7e75ec7e75ec7e75ec7e75ec7e75ec7e75ec7e75ec7";
    private const string ServerText = "Tqou6XMa6y77rsqe7EWjVhpO-b7hvUPYPMshO0bUWlE";
    private const string KeyHandle = "q83vEjRWeJCrze8SNFZ4kKvN7xI0VniQq83vEjRWeJA=";

    private static DeviceRegistrationState State(
        string keyHandle = KeyHandle,
        string deviceRef = FakeRelay.DeviceRef,
        PushEnvironment environment = PushEnvironment.Production,
        params PushType[] types) =>
        new(
            Ticket.Parse(TicketText)!,
            DateTimeOffset.FromUnixTimeSeconds(1_800_000_000),
            DateTimeOffset.FromUnixTimeMilliseconds(1_797_408_000_123),
            deviceRef,
            keyHandle,
            ServerId.Parse(ServerText)!,
            PushToken.Parse(TokenText)!,
            environment,
            types.Length == 0 ? [PushType.Alert, PushType.LiveActivity] : types);

    private static string Json(
        string v = "1",
        string ticket = TicketText,
        string expiresAt = "1800000000000",
        string obtainedAt = "1797408000123",
        string deviceRef = FakeRelay.DeviceRef,
        string keyHandle = KeyHandle,
        string serverId = ServerText,
        string token = TokenText,
        string env = "production",
        string types = "alert,liveactivity") =>
        $$"""{"v":{{v}},"ticket":"{{ticket}}","expires_at_ms":{{expiresAt}},"obtained_at_ms":{{obtainedAt}},"device_ref":"{{deviceRef}}","key_handle":"{{keyHandle}}","server_id":"{{serverId}}","token":"{{token}}","env":"{{env}}","types":"{{types}}"}""";

    private static void AssertSame(DeviceRegistrationState expected, DeviceRegistrationState? actual)
    {
        Assert.NotNull(actual);
        Assert.Equal(expected.Ticket, actual.Ticket);
        Assert.Equal(expected.ExpiresAt, actual.ExpiresAt);
        Assert.Equal(expected.ObtainedAt, actual.ObtainedAt);
        Assert.Equal(expected.DeviceRef, actual.DeviceRef);
        Assert.Equal(expected.KeyHandle, actual.KeyHandle);
        Assert.Equal(expected.ServerId, actual.ServerId);
        Assert.Equal(expected.PushToken, actual.PushToken);
        Assert.Equal(expected.Environment, actual.Environment);
        Assert.Equal(expected.Types, actual.Types);
    }

    [Fact]
    public void ARegistration_IsWrittenAsTheDocumentedObject()
    {
        var stored = RegistrationStateItem.Encode(State());

        Assert.NotNull(stored);
        Assert.Equal(Json(), Encoding.UTF8.GetString(stored));
    }

    [Fact]
    public void ARegistration_RoundTrips()
    {
        foreach (var environment in Enum.GetValues<PushEnvironment>())
        {
            foreach (PushType[] types in new PushType[][]
                     {
                         [PushType.Alert],
                         [PushType.Background, PushType.Alert],
                         [PushType.LiveActivity, PushType.Background, PushType.Alert],
                     })
            {
                var state = State(environment: environment, types: types);

                AssertSame(state, RegistrationStateItem.Decode(RegistrationStateItem.Encode(state)));
            }
        }
    }

    [Fact]
    public void ARegistration_KeepsItsTimesToTheMillisecond()
    {
        var state = State() with
        {
            ExpiresAt = new DateTimeOffset(2027, 1, 15, 8, 0, 0, 250, TimeSpan.FromHours(2)).AddTicks(7),
            ObtainedAt = DateTimeOffset.UnixEpoch.AddMilliseconds(-1),
        };

        var read = RegistrationStateItem.Decode(RegistrationStateItem.Encode(state));

        Assert.NotNull(read);
        Assert.Equal(state.ExpiresAt.ToUnixTimeMilliseconds(), read.ExpiresAt.ToUnixTimeMilliseconds());
        Assert.Equal(-1, read.ObtainedAt.ToUnixTimeMilliseconds());
    }

    [Fact]
    public void TheLongestRegistration_FitsTheItem()
    {
        var state = State(keyHandle: new string('A', RegistrationStateItem.MaxKeyHandleLength)) with
        {
            Ticket = Ticket.Parse("t1.k1." + new string('A', Ticket.MaxLength - 6))!,
            PushToken = PushToken.Parse(new string('a', 200))!,
            Types = [PushType.LiveActivity, PushType.Background, PushType.Alert],
            Environment = PushEnvironment.Development,
            ExpiresAt = DateTimeOffset.MaxValue,
            ObtainedAt = DateTimeOffset.MinValue,
        };

        var stored = RegistrationStateItem.Encode(state);

        Assert.NotNull(stored);
        Assert.True(stored.Length <= RegistrationStateItem.MaxBytes);
        AssertSame(state with { ExpiresAt = DateTimeOffset.FromUnixTimeMilliseconds(DateTimeOffset.MaxValue.ToUnixTimeMilliseconds()) },
            RegistrationStateItem.Decode(stored));
    }

    [Theory]
    [InlineData("")]
    [InlineData("has space")]
    [InlineData("quote\"")]
    [InlineData("back\\slash")]
    [InlineData("line\nfeed")]
    [InlineData("umlaut-ä")]
    public void AKeyHandleTheItemCannotHold_IsNotWritten(string keyHandle)
    {
        Assert.False(RegistrationStateItem.IsKeyHandle(keyHandle));
        Assert.Null(RegistrationStateItem.Encode(State(keyHandle: keyHandle)));
    }

    [Fact]
    public void AStateTheFormatCannotWrite_IsNotWritten()
    {
        Assert.Null(RegistrationStateItem.Encode(State(keyHandle: new string('A', RegistrationStateItem.MaxKeyHandleLength + 1))));
        Assert.Null(RegistrationStateItem.Encode(State(deviceRef: "not-a-device-ref")));
        Assert.Null(RegistrationStateItem.Encode(State(environment: (PushEnvironment)9)));
        Assert.Null(RegistrationStateItem.Encode(State(types: [(PushType)9])));
        Assert.Null(RegistrationStateItem.Encode(State(types: [PushType.Alert, PushType.Alert])));
        Assert.Null(RegistrationStateItem.Encode(State() with { Types = [] }));
    }

    [Theory]
    [InlineData("AAAA")]
    [InlineData("q83vEjRWeJCrze8SNFZ4kKvN7xI0VniQq83vEjRWeJA=")]
    [InlineData("base64url_-")]
    [InlineData("a+b/c==")]
    public void AKeyHandleInBase64_IsOne(string keyHandle)
    {
        Assert.True(RegistrationStateItem.IsKeyHandle(keyHandle));
        AssertSame(State(keyHandle: keyHandle), RegistrationStateItem.Decode(RegistrationStateItem.Encode(State(keyHandle: keyHandle))));
    }

    [Fact]
    public void TheDocumentedObject_IsRead()
    {
        AssertSame(State(), RegistrationStateItem.Decode(Json().Utf8()));
    }

    public static TheoryData<string, string> UnreadableRegistrations() => new()
    {
        { "empty", "" },
        { "not JSON", "registration" },
        { "an array", "[1]" },
        { "an empty object", "{}" },
        { "version 0", Json(v: "0") },
        { "version 2", Json(v: "2") },
        { "version as text", Json(v: "\"1\"") },
        { "version with a fraction", Json(v: "1.0") },
        { "a ticket of another syntax", Json(ticket: "t2.k1.dGlja2V0") },
        { "an empty ticket", Json(ticket: "") },
        { "an expiry as text", Json(expiresAt: "\"1800000000000\"") },
        { "an expiry with a fraction", Json(expiresAt: "1800000000000.5") },
        { "an expiry no calendar holds", Json(expiresAt: "253402300800000") },
        { "an obtained time no calendar holds", Json(obtainedAt: "-62135596800001") },
        { "a null time", Json(obtainedAt: "null") },
        { "a device reference of another length", Json(deviceRef: "Tqou6XMa6y77rsqe7EWjVhpO") },
        { "an empty key handle", Json(keyHandle: "") },
        { "a key handle with a space", Json(keyHandle: "a b") },
        { "a key handle that is too long", Json(keyHandle: new string('A', 257)) },
        { "a server id of another length", Json(serverId: "Tqou6XMa") },
        { "a token that is not hexadecimal", Json(token: new string('g', 64)) },
        { "a token in upper case", Json(token: TokenText.ToUpperInvariant()) },
        { "an unknown environment", Json(env: "sandbox") },
        { "an environment in another case", Json(env: "Production") },
        { "no type", Json(types: "") },
        { "an unknown type", Json(types: "alert,voip") },
        { "a type twice", Json(types: "alert,alert") },
        { "four types", Json(types: "alert,background,liveactivity,alert") },
        { "a trailing comma", Json(types: "alert,") },
        { "a space in the types", Json(types: "alert, background") },
        { "a member missing", Json().Replace(",\"env\":\"production\"", "") },
        { "an unknown member", Json().Replace("{\"v\":1,", "{\"v\":1,\"extra\":true,") },
        { "an unknown member instead of a known one", Json().Replace("\"env\":", "\"environment\":") },
        { "a member twice", Json().Replace("{\"v\":1,", "{\"v\":1,\"v\":1,") },
        { "a member in another case", Json().Replace("\"ticket\":", "\"Ticket\":") },
        { "something after the object", Json() + "{}" },
        { "the object in an array", "[" + Json() + "]" },
        { "the content key item", "0102633141414141" },
    };

    [Theory]
    [MemberData(nameof(UnreadableRegistrations))]
    public void AnythingUnreadable_IsNoRegistration(string name, string stored)
    {
        Assert.True(RegistrationStateItem.Decode(stored.Utf8()) is null, name);
    }

    [Fact]
    public void BytesThatAreNoText_AreNoRegistration()
    {
        Assert.Null(RegistrationStateItem.Decode([0xFF, 0xFE, 0x00]));
        Assert.Null(RegistrationStateItem.Decode([0x01, 0x02, 0x63, 0x31]));
        Assert.Null(RegistrationStateItem.Decode([.. Json().Utf8(), 0xC3]));
    }

    [Fact]
    public void AValueLongerThanTheItem_IsNoRegistration()
    {
        // Valid JSON of the right members, padded with white space past the limit.
        var padded = Json() + new string(' ', RegistrationStateItem.MaxBytes);

        Assert.Null(RegistrationStateItem.Decode(padded.Utf8()));
        AssertSame(State(), RegistrationStateItem.Decode((Json() + "  ").Utf8()));
    }

    [Fact]
    public void EveryTruncation_OfARegistration_IsNoRegistration()
    {
        var stored = RegistrationStateItem.Encode(State())!;

        for (var length = 0; length < stored.Length; length++)
            Assert.Null(RegistrationStateItem.Decode(stored.AsSpan(0, length)));
    }

    // ---- the status of a keychain call ---------------------------------------------------------------------

    [Theory]
    [InlineData(0, SecureStoreAnswer.Done)]
    [InlineData(-25300, SecureStoreAnswer.NothingStored)]
    [InlineData(-25299, SecureStoreAnswer.AlreadyStored)]
    [InlineData(-25308, SecureStoreAnswer.Failed)] // errSecInteractionNotAllowed: locked before the first unlock
    [InlineData(-34018, SecureStoreAnswer.Failed)] // errSecMissingEntitlement
    [InlineData(-25291, SecureStoreAnswer.Failed)] // errSecNotAvailable
    [InlineData(-25293, SecureStoreAnswer.Failed)] // errSecAuthFailed
    [InlineData(-50, SecureStoreAnswer.Failed)]    // errSecParam
    [InlineData(1, SecureStoreAnswer.Failed)]
    [InlineData(int.MinValue, SecureStoreAnswer.Failed)]
    public void AKeychainStatus_IsReadAsWhatTheStoresActOn(int status, SecureStoreAnswer expected)
    {
        Assert.Equal(expected, SecureStoreStatus.Read(status));
    }

    [Fact]
    public void OnlyItemNotFound_IsNothingStored()
    {
        for (var status = -40000; status <= 10; status++)
        {
            if (status != SecureStoreStatus.ItemNotFound)
                Assert.NotEqual(SecureStoreAnswer.NothingStored, SecureStoreStatus.Read(status));
        }
    }
}
