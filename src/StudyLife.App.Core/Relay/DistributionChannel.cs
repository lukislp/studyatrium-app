namespace StudyLife.App.Core.Relay;

/// <summary>Which channel a Mac Catalyst build came from, read from the file name of its App Store receipt
/// (<c>NSBundle.appStoreReceiptURL</c>): TestFlight builds carry <c>sandboxReceipt</c>, App Store builds
/// <c>receipt</c>, and a Developer ID build has none.</summary>
public static class DistributionChannel
{
    public const string TestFlightReceiptName = "sandboxReceipt";

    public static bool IsTestFlight(string? receiptFileName) =>
        string.Equals(receiptFileName, TestFlightReceiptName, StringComparison.Ordinal);
}
