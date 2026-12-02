import AppIntents

struct ProbeResultC: IntentResult, ProvidesDialog, OpensIntent {}

struct ProbeIntent: AppIntent {
    static var title: LocalizedStringResource = "Probe"
    func probeA() -> some IntentResult & OpensIntent {
        .result(opensIntent: StudyLifeOpenAppIntent())
    }
    func probeB() -> some IntentResult & OpensIntent & ProvidesDialog {
        .result(opensIntent: StudyLifeOpenAppIntent(), dialog: "x")
    }
    func probeE() -> some IntentResult & ProvidesDialog & OpensIntent {
        .result(dialog: "x", opensIntent: StudyLifeOpenAppIntent())
    }
    func perform() async throws -> some IntentResult { .result() }
}
