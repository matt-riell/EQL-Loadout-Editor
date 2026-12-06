namespace EqlLoadouts.Core.Tests;

public class ReleaseVersionTests
{
    [Theory]
    [InlineData("v1.2.0", true)]
    [InlineData("1.1.1", true)]
    [InlineData("v2.0", true)]
    [InlineData("v1.1.0", false)]
    [InlineData("1.1.0+abc123", false)]
    [InlineData("v1.0.9", false)]
    [InlineData("v1.2.0-beta", true)]
    [InlineData("latest", false)]
    [InlineData(null, false)]
    public void Compares_a_release_tag_with_the_running_version(string? tag, bool newer)
    {
        Assert.Equal(newer, ReleaseVersion.IsNewer(tag, new Version(1, 1, 0, 0)));
    }
}
