using PlayVia.Domain.Validations;

namespace PlayVia.Tests;

public sealed class GameVersionTagPolicyTests
{
    [Theory]
    [InlineData("1.20.1", true, "1.20.1")]
    [InlineData("v1.21.4", true, "1.21.4")]
    [InlineData(" 1.21 ", true, "1.21")]
    [InlineData("1.20.1-rc.2", true, "1.20.1-rc.2")]
    [InlineData("24w14a", true, "24w14a")]
    [InlineData("Minecraft", false, "")]
    [InlineData("stable", false, "")]
    [InlineData("version 1.20.1", false, "")]
    [InlineData("1.20", true, "1.20")]
    public void RecognizesVersionTagsWithoutClassifyingDescriptiveTags(
        string tag,
        bool expected,
        string normalizedVersion)
    {
        var isVersion = GameVersionTagPolicy.TryNormalizeGameVersion(
            tag,
            out var actualVersion);

        Assert.Equal(expected, isVersion);
        Assert.Equal(normalizedVersion, actualVersion);
    }

    [Fact]
    public void NormalizesAndDeduplicatesTagsAndSortsExtractedVersions()
    {
        var tags = GameVersionTagPolicy.NormalizeTags(
            ["  Java  ", "v1.21.4", "1.21.4", "", "24W14A", "Survival"]);

        Assert.Equal(["Java", "1.21.4", "24w14a", "Survival"], tags);
        Assert.Equal(
            ["1.21.4", "24w14a"],
            GameVersionTagPolicy.ExtractGameVersions(tags));
        Assert.Equal(
            ["Java", "Survival"],
            GameVersionTagPolicy.ExtractOtherTags(tags));
    }
}
