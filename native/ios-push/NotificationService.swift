import UserNotifications

// Notification service extension: a pass-through. iOS starts it for a remote notification whose
// payload carries "mutable-content": 1 and an alert, and shows whatever content the extension hands
// back. Today that is the content exactly as it arrived; nothing is read, changed, stored or sent.
// The bundle exists so that a later change can decrypt notification content on the device: that
// needs a separately signed and provisioned extension, and this one proves the build, embedding and
// signing first. Pure Swift on purpose - the .NET runtime must not be loaded in an extension.
final class NotificationService: UNNotificationServiceExtension {
    private var contentHandler: ((UNNotificationContent) -> Void)?
    private var content: UNMutableNotificationContent?

    override func didReceive(
        _ request: UNNotificationRequest,
        withContentHandler contentHandler: @escaping (UNNotificationContent) -> Void
    ) {
        guard let content = request.content.mutableCopy() as? UNMutableNotificationContent else {
            contentHandler(request.content)
            return
        }
        self.contentHandler = contentHandler
        self.content = content
        deliver()
    }

    /// iOS calls this shortly before it ends the extension: hand back what there is.
    override func serviceExtensionTimeWillExpire() {
        deliver()
    }

    /// Hands the content to iOS exactly once; the handler must not be called a second time.
    private func deliver() {
        guard let contentHandler, let content else { return }
        self.contentHandler = nil
        self.content = nil
        contentHandler(content)
    }
}
