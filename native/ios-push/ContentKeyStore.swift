import Foundation
import Security

/// Reads the device's current content key from the keychain (the storage contract is described at
/// `ContentKeyStorage`). Read only: the app writes the item, this bundle never adds, changes or
/// deletes one. The App Group both bundles carry serves as the keychain access group, so the
/// extension needs no entitlement beyond the one it has.
enum ContentKeyStore {
    /// The stored key, or nil when there is none, when it cannot be read (before the first unlock
    /// after a restart, for example) or when the stored value has another format.
    static func current() -> ContentKey? {
        let query: [String: Any] = [
            kSecClass as String: kSecClassGenericPassword,
            kSecAttrService as String: ContentKeyStorage.service,
            kSecAttrAccount as String: ContentKeyStorage.account,
            kSecAttrAccessGroup as String: ContentKeyStorage.accessGroup,
            kSecAttrSynchronizable as String: false,
            kSecMatchLimit as String: kSecMatchLimitOne,
            kSecReturnData as String: true,
        ]
        var item: CFTypeRef?
        guard SecItemCopyMatching(query as CFDictionary, &item) == errSecSuccess,
              let stored = item as? Data else {
            return nil
        }
        return ContentKey(stored: Array(stored))
    }
}
