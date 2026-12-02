import AppIntents

struct ProbeResultC: IntentResult, ProvidesDialog, OpensIntent {
    var value: String? { nil }
    var dialog: IntentDialog { "x" }
}

struct ProbeIntent: AppIntent {
    static var title: LocalizedStringResource = "Probe"
    func probeA() -> some IntentResult & OpensIntent {
        .result(opensIntent: StudyLifeOpenAppIntent())
    }
    func probeC() -> some IntentResult & ProvidesDialog & OpensIntent {
        ProbeResultC()
    }
    func perform() async throws -> some IntentResult { .result() }
}
