#if IOS || MACCATALYST
using System.Security.Cryptography;
using Foundation;
using Security;
using StudyLife.App.Core.Relay;

namespace StudyLife.App.Services;

/// <summary>The keychain could not be read or written. Carries only the status of the Security framework
/// (an <c>OSStatus</c>), never anything that was stored. The relay's use cases report it as "storage, try
/// again" (<see cref="RetryCause.Storage"/>, <see cref="DepartureOutcome.StorageFailed"/>).</summary>
public sealed class RelayStorageException(int status)
    : Exception("The keychain answered with status " + status.ToString(System.Globalization.CultureInfo.InvariantCulture) + ".")
{
    public int Status { get; } = status;
}

/// <summary>
/// One generic password item of the relay's storage contract (<see cref="RelayStorageContract"/>): service
/// <c>app.studylife.mobile.relay</c>, the given account, not synchronizable, accessible after the first
/// unlock on this device only (so the notification service extension can read the content key while the
/// device is locked, and nothing travels in a backup to another device). With an access group the item is
/// in that group; without one it is in the app's default access group, which no extension shares.
/// <para>Exactly one item per account: writing replaces the value in place (update first, add when there
/// is none), so a failed write never leaves the account empty. What a status means is decided in
/// <see cref="SecureStoreStatus"/>: only "item not found" is "nothing stored", every other failure throws
/// <see cref="RelayStorageException"/>. Nothing is logged.</para>
/// <para>Not verified on a device: that the App Group serves as the keychain access group without a
/// <c>keychain-access-groups</c> entitlement (Apple's documentation says an app group can), and that the
/// extension reads what the app wrote.</para>
/// </summary>
internal sealed class RelayKeychainItem(string account, string? accessGroup = null)
{
    private const SecAccessible Accessibility = SecAccessible.AfterFirstUnlockThisDeviceOnly;

    /// <summary>The stored value, or null when there is no item. The array holds a secret: the caller
    /// clears it after use.</summary>
    public byte[]? Read()
    {
        using var query = Query();
        using var data = SecKeyChain.QueryAsData(query, false, out var status);
        return SecureStoreStatus.Read((int)status) switch
        {
            SecureStoreAnswer.Done when data is not null => data.ToArray(),
            SecureStoreAnswer.NothingStored => null,
            _ => throw new RelayStorageException((int)status),
        };
    }

    /// <summary>Stores the value as the one item of the account, replacing what is there.</summary>
    public void Write(byte[] value)
    {
        using var data = NSData.FromArray(value);
        var status = Update(data);
        if (SecureStoreStatus.Read((int)status) == SecureStoreAnswer.NothingStored)
        {
            status = Add(data);
            // Written by someone else in between: the item is there now, so it can be replaced.
            if (SecureStoreStatus.Read((int)status) == SecureStoreAnswer.AlreadyStored)
                status = Update(data);
        }
        if (SecureStoreStatus.Read((int)status) != SecureStoreAnswer.Done)
            throw new RelayStorageException((int)status);
    }

    /// <summary>Deletes the item. No item is not an error.</summary>
    public void Delete()
    {
        using var query = Query();
        var status = SecKeyChain.Remove(query);
        if (SecureStoreStatus.Read((int)status) is not (SecureStoreAnswer.Done or SecureStoreAnswer.NothingStored))
            throw new RelayStorageException((int)status);
    }

    private SecStatusCode Update(NSData data)
    {
        using var query = Query();
        using var changes = new SecRecord
        {
            ValueData = data,
            Accessible = Accessibility,
        };
        return SecKeyChain.Update(query, changes);
    }

    private SecStatusCode Add(NSData data)
    {
        using var item = Query();
        item.ValueData = data;
        item.Accessible = Accessibility;
        return SecKeyChain.Add(item);
    }

    private SecRecord Query()
    {
        var query = new SecRecord(SecKind.GenericPassword)
        {
            Service = RelayStorageContract.Service,
            Account = account,
            Synchronizable = false,
        };
        if (accessGroup is not null)
            query.AccessGroup = accessGroup;
        return query;
    }
}

/// <summary>
/// <see cref="IRelayContentKeyStore"/> over the keychain: the content key item of the storage contract, in
/// the App Group's access group, where the notification service extension reads it
/// (<c>native/ios-push</c>). The value's bytes are <see cref="ContentKeyItem"/>. A value of another form
/// reads as "no key"; a keychain that cannot be read or written throws <see cref="RelayStorageException"/>.
/// The arrays that held the key are cleared after use (the keychain's own copy, an <c>NSData</c>, cannot be).
/// </summary>
public sealed class KeychainContentKeyStore : IRelayContentKeyStore
{
    private readonly RelayKeychainItem _item = new(RelayStorageContract.ContentKeyAccount, RelayStorageContract.SharedAccessGroup);

    public Task<ContentKey?> LoadAsync(CancellationToken cancellationToken) => Task.Run(() =>
    {
        if (_item.Read() is not { } stored)
            return null;
        try
        {
            return ContentKeyItem.Decode(stored);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(stored);
        }
    }, cancellationToken);

    public Task SaveAsync(ContentKey key, CancellationToken cancellationToken) => Task.Run(() =>
    {
        var value = ContentKeyItem.Encode(key);
        try
        {
            _item.Write(value);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(value);
        }
    }, cancellationToken);

    public Task ClearAsync(CancellationToken cancellationToken) => Task.Run(_item.Delete, cancellationToken);
}

/// <summary>
/// <see cref="IRelayRegistrationStore"/> over the keychain: the registration item of the storage contract,
/// in the app's default access group (the extension has no business reading the ticket or the key handle).
/// The value's format is <see cref="RegistrationStateItem"/>. A value that cannot be read as a registration
/// is "no registration"; a state the format cannot hold, or a keychain that cannot be read or written,
/// throws <see cref="RelayStorageException"/>. The arrays that held the ticket are cleared after use.
/// </summary>
public sealed class KeychainRegistrationStore : IRelayRegistrationStore
{
    /// <summary><c>errSecParam</c>: what the keychain itself says to a value it does not take.</summary>
    private const int InvalidValue = -50;

    private readonly RelayKeychainItem _item = new(RelayStorageContract.RegistrationAccount);

    public Task<DeviceRegistrationState?> LoadAsync(CancellationToken cancellationToken) => Task.Run(() =>
    {
        if (_item.Read() is not { } stored)
            return null;
        try
        {
            return RegistrationStateItem.Decode(stored);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(stored);
        }
    }, cancellationToken);

    public Task SaveAsync(DeviceRegistrationState state, CancellationToken cancellationToken) => Task.Run(() =>
    {
        if (RegistrationStateItem.Encode(state) is not { } value)
            throw new RelayStorageException(InvalidValue);
        try
        {
            _item.Write(value);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(value);
        }
    }, cancellationToken);

    public Task ClearAsync(CancellationToken cancellationToken) => Task.Run(_item.Delete, cancellationToken);
}
#endif
