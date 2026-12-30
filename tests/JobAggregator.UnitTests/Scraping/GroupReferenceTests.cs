using JobAggregator.Application.Common;
using JobAggregator.Application.Scraping;
using JobAggregator.Infrastructure.Scraping;

namespace JobAggregator.UnitTests.Scraping;

public class GroupReferenceTests
{
    [Theory]
    [InlineData("123456789", "https://www.facebook.com/groups/123456789/")]
    [InlineData("  123456789  ", "https://www.facebook.com/groups/123456789/")]
    [InlineData("https://www.facebook.com/groups/123456789/", "https://www.facebook.com/groups/123456789/")]
    [InlineData("https://m.facebook.com/groups/vieclam.hanoi", "https://www.facebook.com/groups/vieclam.hanoi/")]
    [InlineData("facebook.com/groups/vieclam_hcm/", "https://www.facebook.com/groups/vieclam_hcm/")]
    [InlineData("https://www.facebook.com/groups/123/?ref=share", "https://www.facebook.com/groups/123/")]
    [InlineData("Nhóm này nè https://www.facebook.com/groups/123/.", "https://www.facebook.com/groups/123/")]
    public void Group_links_and_ids_become_the_canonical_url(string input, string expected) =>
        Assert.Equal(expected, GroupReference.Normalize(input));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not a link")]
    [InlineData("http://www.facebook.com/groups/123/")] // only https
    [InlineData("https://evil.example/groups/123/")]
    [InlineData("https://www.facebook.com.evil.example/groups/123/")]
    [InlineData("https://user@www.facebook.com/groups/123/")]
    [InlineData("https://www.facebook.com:8443/groups/123/")]
    [InlineData("https://www.facebook.com/groups/123/posts/456/")]
    [InlineData("https://www.facebook.com/profile.php?id=1")]
    public void Anything_else_is_rejected(string? input) => Assert.Null(GroupReference.Normalize(input));

    [Fact]
    public void Share_links_get_a_specific_message()
    {
        Assert.True(GroupReference.IsShareLink("https://www.facebook.com/share/g/abc123/"));
        var error = Assert.Throws<ScrapeValidationException>(() => FacebookGroupInput.NormalizeGroupUrl("https://www.facebook.com/share/g/abc123/"));
        Assert.Contains("chia sẻ", error.Message);
    }

    [Fact]
    public void Invalid_input_explains_the_accepted_formats()
    {
        var error = Assert.Throws<ScrapeValidationException>(() => FacebookGroupInput.NormalizeGroupUrl("abc def"));
        Assert.Contains("facebook.com/groups", error.Message);
    }
}
