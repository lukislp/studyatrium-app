using System.Globalization;
using StudyLife.App.Core;

namespace StudyLife.App.Core.Tests;

public class DynamicTypeScaleTests
{
    [Theory]
    [InlineData(ContentSizeCategory.ExtraSmall, 0.82)]
    [InlineData(ContentSizeCategory.Small, 0.88)]
    [InlineData(ContentSizeCategory.Medium, 0.94)]
    [InlineData(ContentSizeCategory.Large, 1.00)]
    [InlineData(ContentSizeCategory.ExtraLarge, 1.12)]
    [InlineData(ContentSizeCategory.ExtraExtraLarge, 1.24)]
    [InlineData(ContentSizeCategory.ExtraExtraExtraLarge, 1.35)]
    [InlineData(ContentSizeCategory.AccessibilityMedium, 1.65)]
    [InlineData(ContentSizeCategory.AccessibilityLarge, 1.94)]
    [InlineData(ContentSizeCategory.AccessibilityExtraLarge, 2.35)]
    [InlineData(ContentSizeCategory.AccessibilityExtraExtraLarge, 2.76)]
    [InlineData(ContentSizeCategory.AccessibilityExtraExtraExtraLarge, 3.00)]
    public void Each_category_has_its_documented_factor(ContentSizeCategory category, double expected) =>
        Assert.Equal(expected, DynamicTypeScale.FactorFor(category));

    [Fact]
    public void Large_the_ios_default_is_the_unit()
    {
        Assert.Equal(1.0, DynamicTypeScale.FactorFor(ContentSizeCategory.Large));
        Assert.Equal(DynamicTypeScale.Normal, DynamicTypeScale.FactorFor(ContentSizeCategory.Large));
    }

    [Theory]
    [InlineData(ContentSizeCategory.Unspecified)]
    [InlineData((ContentSizeCategory)99)]
    [InlineData((ContentSizeCategory)(-1))]
    public void An_unknown_category_leaves_the_text_at_normal_size(ContentSizeCategory category) =>
        Assert.Equal(DynamicTypeScale.Normal, DynamicTypeScale.FactorFor(category));

    [Fact]
    public void The_factors_only_grow_with_the_category_and_stay_within_what_the_client_accepts()
    {
        var ordered = Enum.GetValues<ContentSizeCategory>().Where(c => c != ContentSizeCategory.Unspecified).ToList();
        var factors = ordered.Select(DynamicTypeScale.FactorFor).ToList();

        Assert.Equal(factors.OrderBy(f => f), factors);
        Assert.All(factors, f => Assert.InRange(f, 0.75, DynamicTypeScale.Maximum)); // the client clamps to 0.75 .. 3
    }

    [Fact]
    public void The_largest_accessibility_size_reaches_at_least_double()
    {
        Assert.True(DynamicTypeScale.FactorFor(ContentSizeCategory.AccessibilityExtraExtraExtraLarge) >= 2.0);
        Assert.True(DynamicTypeScale.FactorFor(ContentSizeCategory.AccessibilityExtraLarge) >= 2.0); // AX3
    }

    [Theory]
    [InlineData("UICTContentSizeCategoryXS", ContentSizeCategory.ExtraSmall)]
    [InlineData("UICTContentSizeCategoryS", ContentSizeCategory.Small)]
    [InlineData("UICTContentSizeCategoryM", ContentSizeCategory.Medium)]
    [InlineData("UICTContentSizeCategoryL", ContentSizeCategory.Large)]
    [InlineData("UICTContentSizeCategoryXL", ContentSizeCategory.ExtraLarge)]
    [InlineData("UICTContentSizeCategoryXXL", ContentSizeCategory.ExtraExtraLarge)]
    [InlineData("UICTContentSizeCategoryXXXL", ContentSizeCategory.ExtraExtraExtraLarge)]
    [InlineData("UICTContentSizeCategoryAccessibilityM", ContentSizeCategory.AccessibilityMedium)]
    [InlineData("UICTContentSizeCategoryAccessibilityL", ContentSizeCategory.AccessibilityLarge)]
    [InlineData("UICTContentSizeCategoryAccessibilityXL", ContentSizeCategory.AccessibilityExtraLarge)]
    [InlineData("UICTContentSizeCategoryAccessibilityXXL", ContentSizeCategory.AccessibilityExtraExtraLarge)]
    [InlineData("UICTContentSizeCategoryAccessibilityXXXL", ContentSizeCategory.AccessibilityExtraExtraExtraLarge)]
    public void The_uikit_identifiers_are_understood(string identifier, ContentSizeCategory expected) =>
        Assert.Equal(expected, DynamicTypeScale.Parse(identifier));

    [Fact]
    public void The_dotnet_enum_names_are_understood_for_every_category()
    {
        foreach (var category in Enum.GetValues<ContentSizeCategory>().Where(c => c != ContentSizeCategory.Unspecified))
        {
            Assert.Equal(category, DynamicTypeScale.Parse(category.ToString()));
            Assert.Equal(category, DynamicTypeScale.Parse(category.ToString().ToUpperInvariant()));
        }
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("_UICTContentSizeCategoryUnspecified")]
    [InlineData("UICTContentSizeCategoryUnknownFuture")]
    [InlineData("Unspecified")]
    public void Anything_else_is_unspecified_and_so_normal_size(string? name)
    {
        Assert.Equal(ContentSizeCategory.Unspecified, DynamicTypeScale.Parse(name));
        Assert.Equal(DynamicTypeScale.Normal, DynamicTypeScale.FactorFor(DynamicTypeScale.Parse(name)));
    }

    [Fact]
    public void The_script_calls_the_clients_contract_only_when_it_is_there()
    {
        Assert.Equal(
            "typeof setSystemTextScale === 'function' && setSystemTextScale(1.35);",
            DynamicTypeScale.ScriptFor(ContentSizeCategory.ExtraExtraExtraLarge));
    }

    [Theory]
    [InlineData(1.0, "setSystemTextScale(1);")]
    [InlineData(0.82, "setSystemTextScale(0.82);")]
    [InlineData(2.35, "setSystemTextScale(2.35);")]
    [InlineData(1.0 / 3.0, "setSystemTextScale(0.333);")]
    public void The_number_is_short_and_invariant(double factor, string expectedCall) =>
        Assert.EndsWith(expectedCall, DynamicTypeScale.ScriptFor(factor));

    [Fact]
    public void The_script_ignores_the_device_culture()
    {
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE"); // decimal comma
            Assert.EndsWith("setSystemTextScale(1.12);", DynamicTypeScale.ScriptFor(ContentSizeCategory.ExtraLarge));
        }
        finally { CultureInfo.CurrentCulture = previous; }
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(0.0)]
    [InlineData(-2.0)]
    public void An_unusable_factor_is_reported_as_normal(double factor) =>
        Assert.EndsWith("setSystemTextScale(1);", DynamicTypeScale.ScriptFor(factor));
}