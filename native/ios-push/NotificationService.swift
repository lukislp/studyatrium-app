import Foundation
import UserNotifications

// Notification service extension. iOS starts it for a remote notification whose payload carries
// "mutable-content": 1 and an alert, and shows whatever content the extension hands back.
//
// An alert sent through the push relay arrives with a neutral, localized fallback text and two
// top-level members next to "aps": "e", the end-to-end encrypted content, and "kid", the id of the
// content key it was sealed with (relay.v1, section 9). The extension reads the device's content
// key from the keychain (ContentKeyStore), decrypts and reads "e" (Sources/RelayContent, which is
// also what `swift test` runs) and replaces title and body. Whenever that is not possible - no "e"
// or "kid", no key, another key id, a content that does not authenticate or that the reader
// refuses, or iOS running out of patience - the notification is handed back exactly as it arrived.
//
// When the content names a destination (`dest`: a name such as "calendar", never a URL), the extension
// copies it into the user info of the notification under the key "dest". The app decides on a tap which
// page that name opens (AppEntryRouter.FromNotificationTap); the extension decides nothing.
//
// Nothing is logged, stored or sent, and nothing but the one keychain item is read. Pure Swift on
// purpose - the .NET runtime must not be loaded in an extension.
final class NotificationService: UNNotificationServiceExtension {
    private let lock = NSLock()
    private var pendingHandler: ((UNNotificationContent) -> Void)?
    private var arrived: UNNotificationContent?

    override func didReceive(
        _ request: UNNotificationRequest,
        withContentHandler contentHandler: @escaping (UNNotificationContent) -> Void
    ) {
        lock.lock()
        pendingHandler = contentHandler
        arrived = request.content
        lock.unlock()

        deliver(Self.readable(request.content))
    }

    /// iOS calls this shortly before it ends the extension: hand back the notification as it arrived.
    override func serviceExtensionTimeWillExpire() {
        deliver(nil)
    }

    /// Hands a content to iOS exactly once: the first call takes the handler, a later one finds none.
    /// `replaced` is the decrypted content; nil delivers the notification as it arrived.
    private func deliver(_ replaced: UNNotificationContent?) {
        lock.lock()
        let handler = pendingHandler
        let fallback = arrived
        pendingHandler = nil
        arrived = nil
        lock.unlock()

        guard let handler, let fallback else { return }
        handler(replaced ?? fallback)
    }

    /// The notification with the decrypted title and body, or nil when there is nothing to decrypt
    /// or decryption fails for any reason. Sound, badge, thread id, interruption level and user
    /// info stay as they arrived: the two texts are replaced and a valid destination is added to it.
    private static func readable(_ arrived: UNNotificationContent) -> UNNotificationContent? {
        guard let e = arrived.userInfo["e"] as? String,
              let kid = arrived.userInfo["kid"] as? String,
              let key = ContentKeyStore.current(),
              let alert = AlertContent.open(e: e, kid: kid, key: key),
              let content = arrived.mutableCopy() as? UNMutableNotificationContent,
              let shown = alert.text(replacing: AlertText(title: content.title, body: content.body)) else {
            return nil
        }
        content.title = shown.title
        content.body = shown.body
        if let dest = alert.dest {
            var userInfo = content.userInfo
            userInfo["dest"] = dest
            content.userInfo = userInfo
        }
        return content
    }
}
