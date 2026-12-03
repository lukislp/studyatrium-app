import SwiftUI

// Lightweight watch-only equivalent of the iPhone's text reflection prompt (typing on a
// watch is impractical) - a tap sends the rating to the phone (sendSessionRating), which
// stores it as a short Note (WatchTimerCoordinator.cs), reusing the existing Notes
// infrastructure rather than a new schema/endpoint.
struct RatingPromptView: View {
    @Environment(\.dismiss) private var dismiss

    var body: some View {
        VStack(spacing: 12) {
            Text("How did the session go?").font(.headline).multilineTextAlignment(.center)
            // Three targets of 44 pt side by side where the watch is wide enough, stacked where it is not
            // (small watch, large text).
            ViewThatFits(in: .horizontal) {
                HStack(spacing: 4) { ratingButtons }
                VStack(spacing: 0) { ratingButtons }
            }
        }
        .padding()
    }

    @ViewBuilder
    private var ratingButtons: some View {
        ratingButton(rating: 0, name: String(localized: "Not good")) { Text(verbatim: "👎").decorativeGlyph() }
        ratingButton(rating: 1, name: String(localized: "Okay")) { Text(verbatim: "😐").decorativeGlyph() }
        ratingButton(rating: 2, name: String(localized: "Good")) { Text(verbatim: "👍").decorativeGlyph() }
    }

    /// The emoji is the picture; the spoken name (and what Voice Control and Switch Control offer) is `name`.
    private func ratingButton<Glyph: View>(rating: Int, name: String, @ViewBuilder glyph: () -> Glyph) -> some View {
        Button {
            sendSessionRating(rating)
            dismiss()
        } label: {
            glyph().font(.title2).minimumTapTarget()
        }
        .buttonStyle(.plain)
        .accessibilityLabel(name)
        .accessibilityInputLabels([name])
    }
}
